using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace PuppeteerSharp.Tests.Browsers
{
    /// <summary>
    /// Serves a small zip archive for any Chrome download URL, as upstream's <c>setupTestServer</c> serves its cache.
    /// </summary>
    internal sealed class BrowsersTestServer : IDisposable
    {
        private readonly HttpListener _listener = new();

        public BrowsersTestServer()
        {
            using (var tcp = new TcpListener(IPAddress.Loopback, 0))
            {
                tcp.Start();
                Url = $"http://127.0.0.1:{((IPEndPoint)tcp.LocalEndpoint).Port}";
                tcp.Stop();
            }

            _listener.Prefixes.Add(Url + "/");
            _listener.Start();
            _ = AcceptLoopAsync();
        }

        public string Url { get; }

        /// <summary>
        /// Serves an archive for any path, also one that doesn't end in <c>.zip</c>.
        /// </summary>
        public bool ServeEveryRequest { get; set; }

        public void Dispose() => _listener.Close();

        private static byte[] CreateZip(string folder)
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                var executable = folder switch
                {
                    "chromedriver-win32" or "chromedriver-win64" => "chromedriver.exe",
                    _ when folder.StartsWith("chromedriver-", StringComparison.Ordinal) =>
                        "chromedriver",
                    "chrome-win64" => "chrome.exe",
                    "chrome-mac-x64" =>
                        "Google Chrome for Testing.app/Contents/MacOS/Google Chrome for Testing",
                    _ => "chrome",
                };
                using var writer = new StreamWriter(
                    zip.CreateEntry($"{folder}/{executable}").Open()
                );
                writer.Write("#!/bin/sh\n");
            }

            return stream.ToArray();
        }

        private async Task AcceptLoopAsync()
        {
            while (_listener.IsListening)
            {
                try
                {
                    var context = await _listener.GetContextAsync();
                    var path = context.Request.Url.AbsolutePath;
                    if (
                        (ServeEveryRequest || path.EndsWith(".zip", StringComparison.Ordinal))
                        && !path.Contains("non-existent-build")
                        && !path.Contains("/unknown/")
                    )
                    {
                        var body = CreateZip(Path.GetFileNameWithoutExtension(path));
                        context.Response.ContentLength64 = body.Length;

                        // Windows rejects a body in the response to a HEAD request, and the request then hangs.
                        if (context.Request.HttpMethod != "HEAD")
                        {
                            await context.Response.OutputStream.WriteAsync(body, 0, body.Length);
                        }
                    }
                    else
                    {
                        context.Response.StatusCode = 404;
                    }

                    context.Response.Close();
                }
                catch (Exception ex)
                    when (ex
                            is HttpListenerException
                                or ObjectDisposedException
                                or InvalidOperationException
                    )
                {
                    // The server was closed or the client went away.
                }
            }
        }
    }
}
