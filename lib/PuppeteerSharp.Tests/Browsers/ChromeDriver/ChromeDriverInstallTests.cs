using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.ChromeDriver
{
    public class ChromeDriverInstallTests
    {
        private const string TestChromeDriverBuildId = "127.0.6533.72";

        private string _tmpDir;

        [SetUp]
        public void CreateDir()
        {
            _tmpDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(_tmpDir);
        }

        [TearDown]
        public void DeleteDir() => new BrowserData.Cache(_tmpDir).Clear();

        [
            Test,
            PuppeteerTest(
                "install.test",
                "ChromeDriver install",
                "should check if a buildId can be downloaded"
            )
        ]
        public async Task ShouldCheckIfABuildIdCanBeDownloaded()
        {
            using var server = new BrowsersTestServer();

            Assert.That(
                await CreateFetcher(server).CanDownloadAsync(TestChromeDriverBuildId),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "install.test",
                "ChromeDriver install",
                "should report if a buildId is not downloadable"
            )
        ]
        public async Task ShouldReportIfABuildIdIsNotDownloadable()
        {
            using var server = new BrowsersTestServer();

            Assert.That(await CreateFetcher(server).CanDownloadAsync("unknown"), Is.False);
        }

        [
            Test,
            PuppeteerTest(
                "install.test",
                "ChromeDriver install",
                "should download and unpack the binary",
                Timeout = 60000
            )
        ]
        public async Task ShouldDownloadAndUnpackTheBinary()
        {
            var expectedOutputPath = Path.Combine(
                _tmpDir,
                "ChromeDriver",
                $"{Platform.Linux}-{TestChromeDriverBuildId}"
            );
            Assert.That(Directory.Exists(expectedOutputPath), Is.False);

            using var server = new BrowsersTestServer();
            var fetcher = CreateFetcher(server);
            var browser = await fetcher.DownloadAsync(TestChromeDriverBuildId);

            Assert.That(
                browser.GetExecutablePath(),
                Does.StartWith(expectedOutputPath + Path.DirectorySeparatorChar)
            );
            Assert.That(Directory.Exists(expectedOutputPath), Is.True);

            // Second iteration should be no-op.
            browser = await fetcher.DownloadAsync(TestChromeDriverBuildId);

            Assert.That(
                browser.GetExecutablePath(),
                Does.StartWith(expectedOutputPath + Path.DirectorySeparatorChar)
            );
            Assert.That(Directory.Exists(expectedOutputPath), Is.True);
            Assert.That(File.Exists(browser.GetExecutablePath()), Is.True);
        }

        private BrowserFetcher CreateFetcher(BrowsersTestServer server) =>
            new(
                new BrowserFetcherOptions
                {
                    Browser = SupportedBrowser.ChromeDriver,
                    Path = _tmpDir,
                    Platform = Platform.Linux,
                }
            )
            {
                BaseUrl = server.Url,
            };
    }
}
