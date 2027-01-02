using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.ChromeDriver
{
    public class ChromeDriverDataTests
    {
        [
            Test,
            PuppeteerTest("chromedriver-data.test", "ChromeDriver", "should resolve download URLs")
        ]
        public void ShouldResolveDownloadUrls()
        {
            Assert.That(
                BrowserData.ChromeDriver.ResolveDownloadUrl(Platform.Linux, "115.0.5763.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/115.0.5763.0/linux64/chromedriver-linux64.zip"
                )
            );
            Assert.That(
                BrowserData.ChromeDriver.ResolveDownloadUrl(
                    Platform.LinuxArm64,
                    "153.0.8001.0",
                    null
                ),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/153.0.8001.0/linux-arm64/chromedriver-linux-arm64.zip"
                )
            );
            Assert.That(
                BrowserData.ChromeDriver.ResolveDownloadUrl(Platform.MacOS, "115.0.5763.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/115.0.5763.0/mac-x64/chromedriver-mac-x64.zip"
                )
            );
            Assert.That(
                BrowserData.ChromeDriver.ResolveDownloadUrl(
                    Platform.MacOSArm64,
                    "115.0.5763.0",
                    null
                ),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/115.0.5763.0/mac-arm64/chromedriver-mac-arm64.zip"
                )
            );
            Assert.That(
                BrowserData.ChromeDriver.ResolveDownloadUrl(Platform.Win32, "115.0.5763.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/115.0.5763.0/win32/chromedriver-win32.zip"
                )
            );
            Assert.That(
                BrowserData.ChromeDriver.ResolveDownloadUrl(Platform.Win64, "115.0.5763.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/115.0.5763.0/win64/chromedriver-win64.zip"
                )
            );
        }

        [Test, PuppeteerTest("chromedriver-data.test", "ChromeDriver", "should resolve milestones")]
        public async Task ShouldResolveMilestones() =>
            Assert.That(
                await BrowserData.ChromeDriver.ResolveBuildIdAsync("115"),
                Is.EqualTo("115.0.5790.170")
            );

        [
            Test,
            PuppeteerTest("chromedriver-data.test", "ChromeDriver", "should resolve build prefix")
        ]
        public async Task ShouldResolveBuildPrefix() =>
            Assert.That(
                await BrowserData.ChromeDriver.ResolveBuildIdAsync("115.0.5790"),
                Is.EqualTo("115.0.5790.170")
            );

        [
            Test,
            PuppeteerTest(
                "chromedriver-data.test",
                "ChromeDriver",
                "should resolve executable paths"
            )
        ]
        public void ShouldResolveExecutablePaths()
        {
            Assert.That(
                BrowserData.ChromeDriver.RelativeExecutablePath(Platform.Linux, "12372323"),
                Is.EqualTo(Path.Combine("chromedriver-linux64", "chromedriver"))
            );
            Assert.That(
                BrowserData.ChromeDriver.RelativeExecutablePath(Platform.LinuxArm64, "12372323"),
                Is.EqualTo(Path.Combine("chromedriver-linux-arm64", "chromedriver"))
            );
            Assert.That(
                BrowserData.ChromeDriver.RelativeExecutablePath(Platform.MacOS, "12372323"),
                Is.EqualTo(Path.Combine("chromedriver-mac-x64", "chromedriver"))
            );
            Assert.That(
                BrowserData.ChromeDriver.RelativeExecutablePath(Platform.MacOSArm64, "12372323"),
                Is.EqualTo(Path.Combine("chromedriver-mac-arm64", "chromedriver"))
            );
            Assert.That(
                BrowserData.ChromeDriver.RelativeExecutablePath(Platform.Win32, "12372323"),
                Is.EqualTo(Path.Combine("chromedriver-win32", "chromedriver.exe"))
            );
            Assert.That(
                BrowserData.ChromeDriver.RelativeExecutablePath(Platform.Win64, "12372323"),
                Is.EqualTo(Path.Combine("chromedriver-win64", "chromedriver.exe"))
            );
        }
    }
}
