using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.ChromeDriver
{
    public class CliTests
    {
        private const string TestChromeDriverBuildId = "127.0.6533.72";

        private readonly string _cacheDir = Path.Combine(
            Path.GetTempPath(),
            Path.GetRandomFileName()
        );

        [SetUp]
        public void CreateDir() => new DirectoryInfo(_cacheDir).Create();

        [TearDown]
        public void DeleteDir() => new BrowserData.Cache(_cacheDir).Clear();

        [
            Test,
            PuppeteerTest(
                "cli.test",
                "ChromeDriver CLI",
                "should download ChromeDriver binaries",
                Timeout = 90000
            )
        ]
        public async Task ShouldDownloadChromeDriverBinaries()
        {
            var fetcher = new BrowserFetcher(SupportedBrowser.ChromeDriver)
            {
                CacheDir = _cacheDir,
                Platform = Platform.Linux,
            };
            await fetcher.DownloadAsync(TestChromeDriverBuildId);

            Assert.That(
                new FileInfo(
                    Path.Combine(
                        _cacheDir,
                        "ChromeDriver",
                        $"Linux-{TestChromeDriverBuildId}",
                        "chromedriver-linux64",
                        "chromedriver"
                    )
                ).Exists,
                Is.True
            );
        }
    }
}
