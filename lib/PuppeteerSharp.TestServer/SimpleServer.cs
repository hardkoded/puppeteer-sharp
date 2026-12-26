using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace PuppeteerSharp.TestServer
{
    public class SimpleServer
    {
        private readonly IDictionary<string, Action<HttpRequest>> _requestSubscribers;
        private readonly IDictionary<string, RequestDelegate> _routes;
        private readonly IDictionary<string, (string username, string password)> _auths;
        private readonly IDictionary<string, string> _csp;
        private readonly IWebHost _webHost;
        private readonly bool _isHttps;

        public int Port { get; private set; }
        public string Prefix { get; private set; }
        public string IpPrefix { get; private set; }

        internal IList<string> GzipRoutes { get; }

        public static SimpleServer Create(int port, string contentRoot) =>
            new SimpleServer(port, contentRoot, isHttps: false);

        public static SimpleServer CreateHttps(int port, string contentRoot) =>
            new SimpleServer(port, contentRoot, isHttps: true);

        private SimpleServer(int port, string contentRoot, bool isHttps)
        {
            _isHttps = isHttps;
            _requestSubscribers = new ConcurrentDictionary<string, Action<HttpRequest>>();
            _routes = new ConcurrentDictionary<string, RequestDelegate>();
            _auths = new ConcurrentDictionary<string, (string username, string password)>();
            _csp = new ConcurrentDictionary<string, string>();
            GzipRoutes = new List<string>();

            _webHost = new WebHostBuilder()
                .ConfigureAppConfiguration(
                    (context, builder) =>
                        builder
                            .SetBasePath(context.HostingEnvironment.ContentRootPath)
                            .AddEnvironmentVariables()
                )
                .Configure(app =>
                    app.UseWebSockets()
                        .Use(
                            async (context, next) =>
                            {
                                if (!context.WebSockets.IsWebSocketRequest)
                                {
                                    await next();
                                    return;
                                }

                                // Like upstream's test server: every WebSocket client gets an "opened" message.
                                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                                await socket.SendAsync(
                                    new ArraySegment<byte>(Encoding.UTF8.GetBytes("opened")),
                                    WebSocketMessageType.Text,
                                    true,
                                    CancellationToken.None
                                );
                                var buffer = new byte[256];
                                try
                                {
                                    while (socket.State == WebSocketState.Open)
                                    {
                                        var result = await socket.ReceiveAsync(
                                            new ArraySegment<byte>(buffer),
                                            CancellationToken.None
                                        );
                                        if (result.MessageType == WebSocketMessageType.Close)
                                        {
                                            break;
                                        }
                                    }
                                }
                                catch (WebSocketException)
                                {
                                    // The client went away without a closing handshake.
                                }
                            }
                        )
                        .Use(
                            (context, next) =>
                            {
                                if (
                                    _auths.TryGetValue(context.Request.Path, out var auth)
                                    && !Authenticate(auth.username, auth.password, context)
                                )
                                {
                                    context.Response.Headers.Add(
                                        "WWW-Authenticate",
                                        "Basic realm=\"Secure Area\""
                                    );
                                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                                    return context.Response.WriteAsync(
                                        "HTTP Error 401 Unauthorized: Access is denied"
                                    );
                                }
                                if (
                                    _requestSubscribers.TryGetValue(
                                        context.Request.Path,
                                        out var subscriber
                                    )
                                )
                                {
                                    subscriber(context.Request);
                                }
                                if (
                                    _routes.TryGetValue(
                                        context.Request.Path + context.Request.QueryString,
                                        out var handler
                                    )
                                )
                                {
                                    return handler(context);
                                }

                                return next();
                            }
                        )
                        .UseMiddleware<SimpleCompressionMiddleware>(this)
                        .UseStaticFiles(
                            new StaticFileOptions
                            {
                                OnPrepareResponse = fileResponseContext =>
                                {
                                    AddCharset(fileResponseContext.Context.Response);

                                    if (
                                        _csp.TryGetValue(
                                            fileResponseContext.Context.Request.Path,
                                            out var csp
                                        )
                                    )
                                    {
                                        fileResponseContext.Context.Response.Headers[
                                            "Content-Security-Policy"
                                        ] = csp;
                                    }

                                    if (
                                        fileResponseContext.Context.Request.Path.Value != null
                                        && !fileResponseContext.Context.Request.Path.Value.StartsWith(
                                            "/cached/"
                                        )
                                    )
                                    {
                                        fileResponseContext.Context.Response.Headers[
                                            "Cache-Control"
                                        ] = "no-cache, no-store";
                                        fileResponseContext.Context.Response.Headers["Expires"] =
                                            "-1";
                                    }
                                },
                            }
                        )
                )
                .UseKestrel(options =>
                {
                    options.ConfigureEndpointDefaults(lo =>
                        lo.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1
                    );
                    if (isHttps)
                    {
                        options.Listen(IPAddress.Loopback, port, listenOptions =>
                            listenOptions.UseHttps("testCert.cer")
                        );
                    }
                    else
                    {
                        options.Listen(IPAddress.Loopback, port);
                    }
                })
                .UseContentRoot(contentRoot)
                .Build();
        }

        public void SetAuth(string path, string username, string password) =>
            _auths.Add(path, (username, password));

        public void SetCSP(string path, string csp) => _csp.Add(path, csp);

        public async Task StartAsync()
        {
            await _webHost.StartAsync();
            var address = _webHost.ServerFeatures.Get<IServerAddressesFeature>().Addresses.First();
            var uri = new Uri(address);
            Port = uri.Port;
            var scheme = _isHttps ? "https" : "http";
            Prefix = $"{scheme}://localhost:{Port}";
            IpPrefix = $"{scheme}://127.0.0.1:{Port}";
        }

        public async Task StopAsync()
        {
            Reset();

            await _webHost.StopAsync();
        }

        public void Reset()
        {
            _routes.Clear();
            _auths.Clear();
            _csp.Clear();
            GzipRoutes.Clear();
            // As upstream, a reset rejects the pending waits. A test which timed out leaves them.
            foreach (var subscriber in _requestSubscribers.Values.ToArray())
            {
                subscriber(null);
            }
            _requestSubscribers.Clear();
        }

        public void EnableGzip(string path) => GzipRoutes.Add(path);

        public void SetRoute(string path, RequestDelegate handler) => _routes.Add(path, handler);

        public void SetRedirect(string from, string to) => SetRoute(from, context =>
            {
                context.Response.Redirect(to);
                return Task.CompletedTask;
            });

        public async Task<T> WaitForRequest<T>(string path, Func<HttpRequest, T> selector)
        {
            var taskCompletion = new TaskCompletionSource<T>();
            Action<HttpRequest> subscriber = (httpRequest) =>
            {
                if (httpRequest == null)
                {
                    taskCompletion.TrySetException(
                        new InvalidOperationException("Static Server has been reset")
                    );
                    return;
                }

                taskCompletion.TrySetResult(selector(httpRequest));
            };
            _requestSubscribers.Add(path, subscriber);

            var request = await taskCompletion.Task;

            // A test which timed out can get here after a reset. It must not remove the
            // subscriber of a later test.
            _requestSubscribers.Remove(
                new KeyValuePair<string, Action<HttpRequest>>(path, subscriber)
            );

            return request;
        }

        public Task WaitForRequest(string path) => WaitForRequest(path, _ => true);

        // Like upstream's test server. Without a charset, Firefox requests a page's stylesheets twice.
        private static void AddCharset(HttpResponse response)
        {
            var contentType = response.ContentType;
            if (
                contentType != null
                && (
                    contentType.StartsWith("text/", StringComparison.Ordinal)
                    || contentType.StartsWith("application/javascript", StringComparison.Ordinal)
                    || contentType.StartsWith("application/json", StringComparison.Ordinal)
                )
                && !contentType.Contains("charset")
            )
            {
                response.ContentType = contentType + "; charset=utf-8";
            }
        }

        private static bool Authenticate(string username, string password, HttpContext context)
        {
            string authHeader = context.Request.Headers["Authorization"];
            if (authHeader != null && authHeader.StartsWith("Basic", StringComparison.Ordinal))
            {
                var encodedUsernamePassword = authHeader.Substring("Basic ".Length).Trim();
                var encoding = Encoding.GetEncoding("iso-8859-1");
                var auth = encoding.GetString(Convert.FromBase64String(encodedUsernamePassword));

                return auth == $"{username}:{password}";
            }
            return false;
        }
    }
}
