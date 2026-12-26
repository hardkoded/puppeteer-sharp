using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.TestServer;

namespace PuppeteerSharp.Tests
{
    [SetUpFixture]
    public class TestServerSetup
    {
        private const int WarmUpTimeout = 120_000;

        public static SimpleServer Server { get; private set; }
        public static SimpleServer HttpsServer { get; private set; }

        [OneTimeSetUp]
        public async Task InitAllAsync()
        {
            if (OperatingSystem.IsLinux())
            {
                DisableCoreDumps();
            }

            var browserFetcher = new BrowserFetcher(
                TestConstants.IsChrome ? SupportedBrowser.Chrome : SupportedBrowser.Firefox
            );
            var downloaderTask = browserFetcher.DownloadAsync();

            Server = SimpleServer.Create(
                0,
                TestUtils.FindParentDirectory("PuppeteerSharp.TestServer")
            );
            HttpsServer = SimpleServer.CreateHttps(
                0,
                TestUtils.FindParentDirectory("PuppeteerSharp.TestServer")
            );

            var serverStart = Server.StartAsync();
            var httpsServerStart = HttpsServer.StartAsync();

            await Task.WhenAll(downloaderTask, serverStart, httpsServerStart);

            TestConstants.Initialize(Server, HttpsServer);

            await WarmUpBrowserAsync();
        }

        [OneTimeTearDown]
        public Task ShutDownAsync() =>
            Task.WhenAll(
                Server.StopAsync(),
                HttpsServer.StopAsync(),
                PuppeteerBrowserBaseTest.CloseSharedBrowserAsync()
            );

        // The first launch on a new CI runner can take longer than the launch timeout of the tests
        // (e.g. Firefox on a cold disk cache). This launch loads the browser files into the OS
        // cache, so that the launches in the test hooks are fast.
        private static async Task WarmUpBrowserAsync()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.Timeout = WarmUpTimeout;
            options.ProtocolTimeout = WarmUpTimeout;
            options.WsOptions = new WsOptions { HandshakeTimeout = WarmUpTimeout };
            var start = Stopwatch.StartNew();

            try
            {
                await using var browser = await Puppeteer.LaunchAsync(options);
                await browser.CloseAsync();
                TestContext.Progress.WriteLine(
                    $"Browser warm-up finished in {start.ElapsedMilliseconds}ms"
                );
            }
            catch (Exception ex)
            {
                // Do not fail here. The test hooks report launch errors.
                TestContext.Progress.WriteLine($"Browser warm-up failed: {ex}");
            }
        }

        private static void DisableCoreDumps()
        {
            try
            {
                // Prevent systemd-coredump / apport from compressing multi-GB renderer
                // core dumps during intentional crash tests (e.g. chrome://crash).
                // The browsers launched by this process inherit the limit.
                using var process = Process.Start(
                    "prlimit",
                    ["--core=0:", $"--pid={Environment.ProcessId}"]
                );
                process.WaitForExit();
            }
            catch (Win32Exception)
            {
                // Ignore if prlimit is unavailable.
            }
        }
    }
}
