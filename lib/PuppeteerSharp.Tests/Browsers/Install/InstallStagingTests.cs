using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.Install
{
    public sealed class InstallStagingTests : IDisposable
    {
        private const string BuildId = "139.0.7258.66";
        private const string ExpectedUrlPath = "/" + BuildId + "/linux64/chrome-linux64.zip";
        private const string ChromeContent = "#!/bin/sh\necho chrome\n";

        private string _tmpDir;

        [System.Diagnostics.CodeAnalysis.SuppressMessage(
            "Usage",
            "CA2213:Disposable fields should be disposed",
            Justification = "Disposed in TearDown"
        )]
        private HttpListener _listener;
        private string _baseUrl;
        private byte[] _servedBody;
        private int _chunkDelayMs;
        private byte[] _validZip;
        private int _requestCount;

        [SetUp]
        public void Setup()
        {
            _tmpDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(_tmpDir);
            _validZip = CreateTestZipBuffer();
            _servedBody = _validZip;
            _chunkDelayMs = 100;
            _requestCount = 0;

            var port = GetFreePort();
            _baseUrl = $"http://127.0.0.1:{port}";
            _listener = new HttpListener();
            _listener.Prefixes.Add(_baseUrl + "/");
            _listener.Start();
            _ = Task.Run(AcceptLoopAsync);
        }

        [TearDown]
        public void TearDown()
        {
            _listener.Close();
            ((IDisposable)_listener).Dispose();
            Directory.Delete(_tmpDir, true);
        }

        [
            Test,
            PuppeteerTest(
                "install.test",
                "install staging",
                "succeeds when concurrent installs target the same buildId",
                Timeout = 30000
            )
        ]
        public async Task SucceedsWhenConcurrentInstallsTargetTheSameBuildId()
        {
            var first = CreateFetcher().DownloadAsync(BuildId);
            await Task.Delay(30);
            var second = CreateFetcher().DownloadAsync(BuildId);
            var third = CreateFetcher().DownloadAsync(BuildId);

            var results = await Task.WhenAll(first, second, third);

            Assert.That(results[1].GetExecutablePath(), Is.EqualTo(results[0].GetExecutablePath()));
            Assert.That(results[2].GetExecutablePath(), Is.EqualTo(results[0].GetExecutablePath()));
            Assert.That(File.Exists(results[0].GetExecutablePath()), Is.True);
            Assert.That(
                File.ReadAllText(results[0].GetExecutablePath()),
                Is.EqualTo(ChromeContent)
            );

            var installed = CreateFetcher().GetInstalledBrowsers().ToList();
            Assert.That(installed, Has.Count.EqualTo(1));
            Assert.That(installed[0].BuildId, Is.EqualTo(BuildId));

            // No staging directories or stray archives should remain in browserRoot.
            var entries = Directory
                .GetFileSystemEntries(Path.Combine(_tmpDir, "Chrome"))
                .Select(Path.GetFileName);
            Assert.That(entries, Is.EqualTo(new[] { $"{Platform.Linux}-{BuildId}" }));
        }

        [
            Test,
            PuppeteerTest(
                "install.test",
                "install staging",
                "succeeds when concurrent archive-only installs target the same buildId",
                Timeout = 30000
            )
        ]
        public async Task SucceedsWhenConcurrentArchiveOnlyInstallsTargetTheSameBuildId()
        {
            var first = DownloadAndCheckArchiveAsync();
            await Task.Delay(30);
            // The returned archive must already be complete when the task resolves,
            // not a partially written file from the in-flight first download.
            var second = DownloadAndCheckArchiveAsync();

            var archivePaths = await Task.WhenAll(first, second);
            Assert.That(archivePaths[1], Is.EqualTo(archivePaths[0]));
            Assert.That(File.ReadAllBytes(archivePaths[0]), Is.EqualTo(_validZip));

            var entries = Directory
                .GetFileSystemEntries(Path.Combine(_tmpDir, "Chrome"))
                .Select(Path.GetFileName);
            Assert.That(entries, Is.EqualTo(new[] { $"{BuildId}-chrome-linux64.zip" }));
        }

        [
            Test,
            PuppeteerTest(
                "install.test",
                "install staging",
                "does not leave a partial installation directory when extraction fails",
                Timeout = 30000
            )
        ]
        public async Task DoesNotLeaveAPartialInstallationDirectoryWhenExtractionFails()
        {
            _servedBody = System.Text.Encoding.UTF8.GetBytes("not a valid zip archive");
            _chunkDelayMs = 0;

            var error = Assert.ThrowsAsync<PuppeteerException>(() =>
                CreateFetcher().DownloadAsync(BuildId)
            );
            Assert.That(error.Message, Does.Contain("All providers failed"));

            var outputPath = Path.Combine(_tmpDir, "Chrome", $"{Platform.Linux}-{BuildId}");
            Assert.That(Directory.Exists(outputPath), Is.False);
            Assert.That(Directory.GetFileSystemEntries(Path.Combine(_tmpDir, "Chrome")), Is.Empty);

            // A subsequent install with a valid archive should succeed cleanly.
            _servedBody = _validZip;
            var browser = await CreateFetcher().DownloadAsync(BuildId);
            Assert.That(File.Exists(browser.GetExecutablePath()), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "install.test",
                "install staging",
                "ignores leftover staging directories in getInstalledBrowsers",
                Timeout = 30000
            )
        ]
        public async Task IgnoresLeftoverStagingDirectoriesInGetInstalledBrowsers()
        {
            _chunkDelayMs = 0;
            Directory.CreateDirectory(Path.Combine(_tmpDir, "Chrome", ".install-tmp-ab12cd"));

            Assert.That(CreateFetcher().GetInstalledBrowsers(), Is.Empty);

            var browser = await CreateFetcher().DownloadAsync(BuildId);
            Assert.That(File.Exists(browser.GetExecutablePath()), Is.True);

            var installedAfter = CreateFetcher().GetInstalledBrowsers().ToList();
            Assert.That(installedAfter, Has.Count.EqualTo(1));
            Assert.That(installedAfter[0].BuildId, Is.EqualTo(BuildId));
        }

        [
            Test,
            PuppeteerTest(
                "install.test",
                "install staging",
                "reuses and cleans up an existing archive downloaded with unpack: false",
                Timeout = 30000
            )
        ]
        public async Task ReusesAndCleansUpAnExistingArchiveDownloadedWithUnpackFalse()
        {
            _chunkDelayMs = 0;

            var archivePath = await CreateFetcher().DownloadArchiveAsync(BuildId);
            Assert.That(_requestCount, Is.EqualTo(1));
            Assert.That(File.Exists(archivePath), Is.True);

            var browser = await CreateFetcher().DownloadAsync(BuildId);
            Assert.That(_requestCount, Is.EqualTo(1));
            Assert.That(File.Exists(browser.GetExecutablePath()), Is.True);
            Assert.That(File.Exists(archivePath), Is.False);
        }

        private async Task<string> DownloadAndCheckArchiveAsync()
        {
            var archivePath = await CreateFetcher().DownloadArchiveAsync(BuildId);
            Assert.That(File.ReadAllBytes(archivePath), Is.EqualTo(_validZip));
            return archivePath;
        }

        private static int GetFreePort()
        {
            using var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            l.Start();
            var port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        private static byte[] CreateTestZipBuffer()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                var chrome = zip.CreateEntry("chrome-linux64/chrome");
                using (var w = new StreamWriter(chrome.Open()))
                {
                    w.Write(ChromeContent);
                }

                var payload = zip.CreateEntry("chrome-linux64/payload.bin");
                using var ps = payload.Open();
                var data = Enumerable.Repeat((byte)0x41, 64 * 1024).ToArray();
                ps.Write(data, 0, data.Length);
            }

            return ms.ToArray();
        }

        private BrowserFetcher CreateFetcher() =>
            new(
                new BrowserFetcherOptions
                {
                    Browser = SupportedBrowser.Chrome,
                    Path = _tmpDir,
                    Platform = Platform.Linux,
                    SkipChromeHeadlessShellDownload = true,
                }
            )
            {
                BaseUrl = _baseUrl,
            };

        private async Task AcceptLoopAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await _listener.GetContextAsync();
                }
                catch (Exception)
                {
                    return;
                }

                _ = Task.Run(async () =>
                {
                    try
                    {
                        if (ctx.Request.Url.AbsolutePath != ExpectedUrlPath)
                        {
                            ctx.Response.StatusCode = 404;
                            ctx.Response.Close();
                            return;
                        }

                        Interlocked.Increment(ref _requestCount);
                        var body = _servedBody;
                        ctx.Response.ContentLength64 = body.Length;
                        if (_chunkDelayMs > 0 && body.Length > 1)
                        {
                            var mid = body.Length / 2;
                            await ctx.Response.OutputStream.WriteAsync(body, 0, mid);
                            await ctx.Response.OutputStream.FlushAsync();
                            await Task.Delay(_chunkDelayMs);
                            await ctx.Response.OutputStream.WriteAsync(
                                body,
                                mid,
                                body.Length - mid
                            );
                        }
                        else
                        {
                            await ctx.Response.OutputStream.WriteAsync(body, 0, body.Length);
                        }

                        ctx.Response.Close();
                    }
                    catch (Exception)
                    {
                        // client went away
                    }
                });
            }
        }

        public void Dispose()
        {
            throw new NotImplementedException();
        }
    }
}
