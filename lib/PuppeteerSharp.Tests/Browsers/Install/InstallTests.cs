using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.Install
{
    public class InstallTests
    {
        private const string TestChromeBuildId = "139.0.7258.66";

        private string _tmpDir;

        [SetUp]
        public void Setup()
        {
            _tmpDir = Path.Combine(Path.GetTempPath(), "puppeteer-test" + Path.GetRandomFileName());
            Directory.CreateDirectory(_tmpDir);
        }

        [TearDown]
        public void TearDown() => new BrowserData.Cache(_tmpDir).Clear();

        [
            Test,
            PuppeteerTest(
                "install.test",
                "Chrome install",
                "falls back to the chrome-for-testing dashboard URLs if URL is not available",
                Timeout = 60000
            )
        ]
        public async Task FallsBackToTheChromeForTestingDashboardUrlsIfUrlIsNotAvailable()
        {
            var expectedOutputPath = new BrowserData.Cache(_tmpDir).GetInstallationDir(
                SupportedBrowser.Chrome,
                Platform.Linux,
                TestChromeBuildId
            );
            Assert.That(Directory.Exists(expectedOutputPath), Is.False);

            var fetcher = new BrowserFetcher(
                new BrowserFetcherOptions
                {
                    Path = _tmpDir,
                    Platform = Platform.Linux,
                    SkipChromeHeadlessShellDownload = true,
                }
            )
            {
                BaseUrl = "https://127.0.0.1",
                ForceFallbackForTesting = true,
            };
            await fetcher.DownloadAsync(TestChromeBuildId);

            Assert.That(Directory.Exists(expectedOutputPath), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "install.test",
                "Chrome install",
                "can detect missing executables",
                Timeout = 60000
            )
        ]
        public void CanDetectMissingExecutables()
        {
            var cache = new BrowserData.Cache(_tmpDir);
            var expectedOutputPath = cache.GetInstallationDir(
                SupportedBrowser.Chrome,
                Platform.Linux,
                TestChromeBuildId
            );
            Directory.CreateDirectory(expectedOutputPath);
            var fetcher = new BrowserFetcher(
                new BrowserFetcherOptions
                {
                    Path = _tmpDir,
                    Platform = Platform.Linux,
                    SkipChromeHeadlessShellDownload = true,
                }
            );

            var error = Assert.CatchAsync<PuppeteerException>(() =>
                fetcher.DownloadAsync(TestChromeBuildId)
            );

            var executablePath = fetcher.GetExecutablePath(TestChromeBuildId);
            Assert.That(
                error.Message,
                Does.Contain(
                    $"The browser folder ({expectedOutputPath}) exists but the executable ({executablePath}) is missing"
                )
            );
            Assert.That(error.Message, Does.Contain($"Delete {expectedOutputPath}"));
            Assert.That(error, Is.InstanceOf<IncompleteInstallationException>());
            Assert.That(Directory.Exists(expectedOutputPath), Is.True);
        }
    }
}
