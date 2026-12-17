using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Tests.TransportTests
{
    [TestFixture]
    public class WebSocketTransportResponseHeadersTests
    {
        private const string TokenHeader = "X-DevTools-Auth-Token";

        [
            Test,
            PuppeteerTest(
                "NodeWebSocketTransport.test",
                "NodeWebSocketTransport onResponseHeaders",
                "captures response headers from the 101 upgrade and passes token back on reconnect"
            )
        ]
        public async Task ShouldCaptureResponseHeadersAndPassTokenBackOnReconnect()
        {
            var receivedAuthTokens = new List<string>();
            using var server = StartServer(
                async context =>
                {
                    var token = context.Request.Headers[TokenHeader];
                    receivedAuthTokens.Add(token);
                    if (token == null)
                    {
                        context.Response.Headers.Add(TokenHeader, "issued-token-123");
                    }

                    await context.AcceptWebSocketAsync(null).ConfigureAwait(false);
                },
                out var url
            );

            string capturedToken = null;
            var options = new ConnectOptions
            {
                WsOptions = new WsOptions
                {
                    OnResponseHeaders = headers =>
                        capturedToken = headers["x-devtools-auth-token"][0],
                },
            };

            using (await ConnectAsync(url, options).ConfigureAwait(false))
            {
                Assert.That(capturedToken, Is.EqualTo("issued-token-123"));
            }

            IReadOnlyDictionary<string, string[]> secondResponseHeaders = null;
            options.WsOptions = new WsOptions
            {
                Headers = new Dictionary<string, string> { [TokenHeader] = capturedToken },
                OnResponseHeaders = headers => secondResponseHeaders = headers,
            };

            using (await ConnectAsync(url, options).ConfigureAwait(false))
            {
                Assert.That(secondResponseHeaders, Is.Not.Null);
                Assert.That(secondResponseHeaders.ContainsKey("x-devtools-auth-token"), Is.False);
                Assert.That(
                    secondResponseHeaders.Keys,
                    Has.All.Matches<string>(key => key == key.ToLowerInvariant())
                );
                Assert.That(receivedAuthTokens, Is.EqualTo(new[] { null, "issued-token-123" }));
            }
        }

        [
            Test,
            PuppeteerTest(
                "NodeWebSocketTransport.test",
                "NodeWebSocketTransport onResponseHeaders",
                "does not invoke onResponseHeaders when the handshake is rejected with 403"
            )
        ]
        public void ShouldNotInvokeOnResponseHeadersWhenTheHandshakeIsRejected()
        {
            using var server = StartServer(
                context =>
                {
                    context.Response.StatusCode = 403;
                    context.Response.Close();
                    return Task.CompletedTask;
                },
                out var url
            );

            var called = false;
            var options = new ConnectOptions
            {
                WsOptions = new WsOptions
                {
                    Headers = new Dictionary<string, string> { [TokenHeader] = "stale-token" },
                    OnResponseHeaders = _ => called = true,
                },
            };

            var exception = Assert.ThrowsAsync<WebSocketException>(() =>
                ConnectAsync(url, options)
            );
            Assert.That(exception.Message, Does.Contain("403"));
            Assert.That(called, Is.False);
        }

        [
            Test,
            PuppeteerTest(
                "NodeWebSocketTransport.test",
                "NodeWebSocketTransport onResponseHeaders",
                "rejects and closes the socket if onResponseHeaders throws"
            )
        ]
        public async Task ShouldRejectAndCloseTheSocketIfOnResponseHeadersThrows()
        {
            var socketClosed = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            using var server = StartServer(
                async context =>
                {
                    var webSocketContext = await context
                        .AcceptWebSocketAsync(null)
                        .ConfigureAwait(false);
                    try
                    {
                        await webSocketContext
                            .WebSocket.ReceiveAsync(
                                new ArraySegment<byte>(new byte[128]),
                                CancellationToken.None
                            )
                            .ConfigureAwait(false);
                    }
                    finally
                    {
                        socketClosed.TrySetResult(true);
                    }
                },
                out var url
            );

            var boom = new InvalidOperationException("callback failed");
            var options = new ConnectOptions
            {
                WsOptions = new WsOptions { OnResponseHeaders = _ => throw boom },
            };

            var exception = Assert.ThrowsAsync<InvalidOperationException>(() =>
                ConnectAsync(url, options)
            );
            Assert.That(exception, Is.SameAs(boom));
            await socketClosed.Task.WithTimeout(5000).ConfigureAwait(false);
        }

#if !CDP_ONLY
        // Port-only: the .NET WebDriver BiDi driver has its own socket, so the callback needs its own routing.
        [Test]
        public void ShouldInvokeOnResponseHeadersForWebDriverBiDiConnections()
        {
            using var server = StartServer(
                async context =>
                {
                    context.Response.Headers.Add(TokenHeader, "issued-token-123");
                    var webSocketContext = await context
                        .AcceptWebSocketAsync(null)
                        .ConfigureAwait(false);
                    await webSocketContext
                        .WebSocket.CloseAsync(
                            WebSocketCloseStatus.NormalClosure,
                            null,
                            CancellationToken.None
                        )
                        .ConfigureAwait(false);
                },
                out var url
            );

            string capturedToken = null;
            var options = new ConnectOptions
            {
                BrowserWSEndpoint = url,
                Protocol = ProtocolType.WebdriverBiDi,
                ProtocolTimeout = 1000,
                WsOptions = new WsOptions
                {
                    OnResponseHeaders = headers =>
                        capturedToken = headers["x-devtools-auth-token"][0],
                },
            };

            Assert.ThrowsAsync<ProcessException>(() => Puppeteer.ConnectAsync(options));
            Assert.That(capturedToken, Is.EqualTo("issued-token-123"));
        }

        // Port-only: the routing above must not lose the handshake limit of the driver's own socket.
        [Test]
        public void ShouldTimeOutAStalledWebDriverBiDiHandshake()
        {
            // The connection is accepted by the OS, but the upgrade request is never answered.
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();

            var options = new ConnectOptions
            {
                BrowserWSEndpoint = $"ws://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}/",
                Protocol = ProtocolType.WebdriverBiDi,
                WsOptions = new WsOptions { OnResponseHeaders = _ => { } },
            };

            Assert.ThrowsAsync<ProcessException>(() =>
                Puppeteer.ConnectAsync(options).WithTimeout(20_000)
            );
        }
#endif

        private static Task<IConnectionTransport> ConnectAsync(
            string url,
            ConnectOptions options
        ) =>
            WebSocketTransport.DefaultTransportFactory(
                new Uri(url),
                options,
                CancellationToken.None
            );

        private static HttpListener StartServer(
            Func<HttpListenerContext, Task> handler,
            out string url
        )
        {
            int port;
            using (var portFinder = new TcpListener(IPAddress.Loopback, 0))
            {
                portFinder.Start();
                port = ((IPEndPoint)portFinder.LocalEndpoint).Port;
            }

            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();
            url = $"ws://127.0.0.1:{port}/";

            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = await listener.GetContextAsync().ConfigureAwait(false);
                    }
                    catch (Exception ex)
                        when (ex is HttpListenerException or ObjectDisposedException)
                    {
                        return;
                    }

                    _ = handler(context);
                }
            });

            return listener;
        }
    }
}
