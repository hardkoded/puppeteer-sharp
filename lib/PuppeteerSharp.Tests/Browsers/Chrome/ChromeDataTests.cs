using System;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.Chrome
{
    public class ChromeDataTests
    {
        private static readonly string[] _userDataDirVariables =
        [
            "LOCALAPPDATA",
            "CHROME_CONFIG_HOME",
            "XDG_CONFIG_HOME",
        ];

        private string[] _userDataDirValues;

        [SetUp]
        public void SaveUserDataDirVariables() =>
            _userDataDirValues = Array.ConvertAll(
                _userDataDirVariables,
                Environment.GetEnvironmentVariable
            );

        [TearDown]
        public void RestoreUserDataDirVariables()
        {
            for (var i = 0; i < _userDataDirVariables.Length; i++)
            {
                Environment.SetEnvironmentVariable(_userDataDirVariables[i], _userDataDirValues[i]);
            }
        }

        public async Task ReuseChromeExample()
        {
            #region reusechrome_example
            var downloadPath = "/Users/dario/chrome";
            var browserFetcherOptions = new BrowserFetcherOptions { Path = downloadPath };
            var browserFetcher = new BrowserFetcher(browserFetcherOptions);
            var installedBrowser = await browserFetcher.DownloadAsync();
            #endregion
        }

        public async Task Usage()
        {
            #region customversions_example
            Console.WriteLine("Downloading browsers");

            var browserFetcher = new BrowserFetcher(SupportedBrowser.Chrome);
            var chrome118 = await browserFetcher.DownloadAsync("118.0.5993.70");
            var chrome119 = await browserFetcher.DownloadAsync("119.0.5997.0");

            Console.WriteLine("Navigating");
            await using (
                var browser = await Puppeteer.LaunchAsync(
                    new() { ExecutablePath = chrome118.GetExecutablePath() }
                )
            )
            {
                await using var page = await browser.NewPageAsync();
                await page.GoToAsync("https://www.whatismybrowser.com/");

                Console.WriteLine("Generating PDF");
                await page.PdfAsync(Path.Combine(Directory.GetCurrentDirectory(), "118.pdf"));

                Console.WriteLine("Export completed");
            }

            await using (
                var browser = await Puppeteer.LaunchAsync(
                    new() { ExecutablePath = chrome119.GetExecutablePath() }
                )
            )
            {
                await using var page = await browser.NewPageAsync();
                await page.GoToAsync("https://www.whatismybrowser.com/");

                Console.WriteLine("Generating PDF");
                await page.PdfAsync(Path.Combine(Directory.GetCurrentDirectory(), "119.pdf"));

                Console.WriteLine("Export completed");
            }
            #endregion
        }

        [Test, PuppeteerTest("chrome-data.spec", "Chrome", "should resolve download URLs")]
        public void ShouldResolveDownloadUrls()
        {
            Assert.That(
                BrowserData.Chrome.ResolveDownloadUrl(Platform.Linux, "113.0.5672.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/113.0.5672.0/linux64/chrome-linux64.zip"
                )
            );
            Assert.That(
                BrowserData.Chrome.ResolveDownloadUrl(Platform.LinuxArm64, "153.0.8001.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/153.0.8001.0/linux-arm64/chrome-linux-arm64.zip"
                )
            );
            Assert.That(
                BrowserData.Chrome.ResolveDownloadUrl(Platform.MacOS, "113.0.5672.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/113.0.5672.0/mac-x64/chrome-mac-x64.zip"
                )
            );
            Assert.That(
                BrowserData.Chrome.ResolveDownloadUrl(Platform.MacOSArm64, "113.0.5672.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/113.0.5672.0/mac-arm64/chrome-mac-arm64.zip"
                )
            );
            Assert.That(
                BrowserData.Chrome.ResolveDownloadUrl(Platform.Win32, "113.0.5672.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/113.0.5672.0/win32/chrome-win32.zip"
                )
            );
            Assert.That(
                BrowserData.Chrome.ResolveDownloadUrl(Platform.Win64, "113.0.5672.0", null),
                Is.EqualTo(
                    "https://storage.googleapis.com/chrome-for-testing-public/113.0.5672.0/win64/chrome-win64.zip"
                )
            );
        }

        [Test, PuppeteerTest("chrome-data.spec", "Chrome", "should resolve executable paths")]
        public void ShouldResolveExecutablePath()
        {
            Assert.That(
                BrowserData.Chrome.RelativeExecutablePath(Platform.Linux, "12372323"),
                Is.EqualTo(Path.Combine("chrome-linux64", "chrome"))
            );

            Assert.That(
                BrowserData.Chrome.RelativeExecutablePath(Platform.LinuxArm64, "12372323"),
                Is.EqualTo(Path.Combine("chrome-linux-arm64", "chrome"))
            );

            Assert.That(
                BrowserData.Chrome.RelativeExecutablePath(Platform.MacOS, "12372323"),
                Is.EqualTo(
                    Path.Combine(
                        "chrome-mac-x64",
                        "Google Chrome for Testing.app",
                        "Contents",
                        "MacOS",
                        "Google Chrome for Testing"
                    )
                )
            );

            Assert.That(
                BrowserData.Chrome.RelativeExecutablePath(Platform.MacOSArm64, "12372323"),
                Is.EqualTo(
                    Path.Combine(
                        "chrome-mac-arm64",
                        "Google Chrome for Testing.app",
                        "Contents",
                        "MacOS",
                        "Google Chrome for Testing"
                    )
                )
            );

            Assert.That(
                BrowserData.Chrome.RelativeExecutablePath(Platform.Win32, "12372323"),
                Is.EqualTo(Path.Combine("chrome-win32", "chrome.exe"))
            );

            Assert.That(
                Path.Combine("chrome-win64", "chrome.exe"),
                Is.EqualTo(BrowserData.Chrome.RelativeExecutablePath(Platform.Win64, "12372323"))
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome",
                "should resolve system executable path (windows)"
            )
        ]
        public void ShouldResolveSystemExecutablePathWindows()
        {
            var paths = BrowserData.Chrome.ResolveSystemExecutablePaths(
                Platform.Win32,
                ChromeReleaseChannel.Dev
            );
            // Should include env-based paths plus fallback paths
            Assert.That(paths, Has.Length.GreaterThanOrEqualTo(5));
            var suffix = Path.Combine("Google", "Chrome Dev", "Application", "chrome.exe");
            Assert.That(paths, Has.All.EndsWith(suffix));
        }

        [Test, PuppeteerTest("chrome-data.spec", "Chrome", "should resolve system executable path")]
        public void ShouldResolveSystemExecutablePath()
        {
            Assert.That(
                BrowserData.Chrome.ResolveSystemExecutablePaths(
                    Platform.MacOS,
                    ChromeReleaseChannel.Beta
                ),
                Is.EqualTo(
                    new[]
                    {
                        "/Applications/Google Chrome Beta.app/Contents/MacOS/Google Chrome Beta",
                    }
                )
            );

            Assert.That(
                BrowserData.Chrome.ResolveSystemExecutablePaths(
                    Platform.Linux,
                    ChromeReleaseChannel.Canary
                ),
                Is.EqualTo(new[] { "/opt/google/chrome-canary/chrome" })
            );
        }

        [Test]
        public void ComputeSystemExecutablePathShouldHonorValidatePath()
        {
            const string macOsBetaPath =
                "/Applications/Google Chrome Beta.app/Contents/MacOS/Google Chrome Beta";

            Assert.That(
                BrowserData.Chrome.ResolveSystemExecutablePaths(
                    Platform.MacOS,
                    ChromeReleaseChannel.Beta
                ),
                Is.EqualTo(new[] { macOsBetaPath })
            );

            var unresolvedPath = Launcher.ComputeSystemExecutablePath(
                SupportedBrowser.Chrome,
                ChromeReleaseChannel.Beta,
                validatePath: false,
                platform: Platform.MacOS
            );

            Assert.That(unresolvedPath, Is.EqualTo(macOsBetaPath));
            Assert.That(File.Exists(unresolvedPath), Is.False);

            var exception = Assert.Throws<PuppeteerException>(() =>
                Launcher.ComputeSystemExecutablePath(
                    SupportedBrowser.Chrome,
                    ChromeReleaseChannel.Beta,
                    validatePath: true,
                    platform: Platform.MacOS
                )
            );

            Assert.That(exception!.Message, Does.Contain(macOsBetaPath));
        }

        [Test]
        [Retry(2)]
        public async Task ShouldReturnLatestVersion() =>
            await BrowserData.Chrome.ResolveBuildIdAsync(ChromeReleaseChannel.Stable);

        [Test, PuppeteerTest("chrome-data.spec", "Chrome", "should compare versions")]
        public void ShouldCompareVersions()
        {
            // 3-part comparison (like '115.0.5789')
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5790", "115.0.5789"),
                Is.EqualTo(1)
            );
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5789", "115.0.5790"),
                Is.EqualTo(-1)
            );
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5789", "115.0.5789"),
                Is.EqualTo(0)
            );

            // 4-part comparison
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5790.170", "115.0.5790.169"),
                Is.EqualTo(1)
            );
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5790.169", "115.0.5790.170"),
                Is.EqualTo(-1)
            );
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5790.170", "115.0.5790.170"),
                Is.EqualTo(0)
            );

            // Major version difference
            Assert.That(
                BrowserData.Chrome.CompareVersions("116.0.0.0", "115.100.1000.10000"),
                Is.EqualTo(1)
            );
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.100.1000.10000", "116.0.0.0"),
                Is.EqualTo(-1)
            );

            // Minor/build/patch differences
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.1.5790.170", "115.0.5790.170"),
                Is.EqualTo(1)
            );
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5791.170", "115.0.5790.170"),
                Is.EqualTo(1)
            );

            // Different number of parts (missing parts treated as 0)
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5790", "115.0.5790.0"),
                Is.EqualTo(0)
            );
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5790.1", "115.0.5790"),
                Is.EqualTo(1)
            );
            Assert.That(
                BrowserData.Chrome.CompareVersions("115.0.5790", "115.0.5790.1"),
                Is.EqualTo(-1)
            );
            Assert.That(BrowserData.Chrome.CompareVersions("115", "115.0.0.0"), Is.EqualTo(0));

            // Leading/trailing whitespace
            Assert.That(
                BrowserData.Chrome.CompareVersions(" 115.0.5790.170 ", "115.0.5790.170"),
                Is.EqualTo(0)
            );

            // Invalid formats should throw
            Assert.Throws<PuppeteerException>(() =>
                BrowserData.Chrome.CompareVersions("invalid", "115.0.5790")
            );
            Assert.Throws<PuppeteerException>(() =>
                BrowserData.Chrome.CompareVersions("115.0.5790", "115.a.5790")
            );
            Assert.Throws<PuppeteerException>(() =>
                BrowserData.Chrome.CompareVersions("115.0.5790.170.5", "115.0.5790")
            );
            Assert.Throws<PuppeteerException>(() =>
                BrowserData.Chrome.CompareVersions("115.0.5790.", "115.0.5790")
            );
            Assert.Throws<PuppeteerException>(() =>
                BrowserData.Chrome.CompareVersions(".115", "115.0.5790")
            );
            Assert.Throws<PuppeteerException>(() =>
                BrowserData.Chrome.CompareVersions("-115", "115.0.5790")
            );
            Assert.Throws<PuppeteerException>(() =>
                BrowserData.Chrome.CompareVersions("115.-1.0", "115.0.5790")
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Windows",
                "should resolve for WIN32 STABLE"
            )
        ]
        public void ShouldResolveDefaultUserDataDirForWin32Stable()
        {
            var configDir = Path.Combine("C:", "Users", "Test", "AppData", "Local");
            Environment.SetEnvironmentVariable("LOCALAPPDATA", configDir);

            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.Win32,
                    ChromeReleaseChannel.Stable
                ),
                Is.EqualTo(Path.Combine(configDir, "Google", "Chrome", "User Data"))
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Windows",
                "should resolve for WIN64 BETA"
            )
        ]
        public void ShouldResolveDefaultUserDataDirForWin64Beta()
        {
            var configDir = Path.Combine("C:", "Users", "Test", "AppData", "Local");
            Environment.SetEnvironmentVariable("LOCALAPPDATA", configDir);

            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.Win64,
                    ChromeReleaseChannel.Beta
                ),
                Is.EqualTo(Path.Combine(configDir, "Google", "Chrome Beta", "User Data"))
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Windows",
                "should resolve for WIN32 CANARY"
            )
        ]
        public void ShouldResolveDefaultUserDataDirForWin32Canary()
        {
            var configDir = Path.Combine("C:", "Users", "Test", "AppData", "Local");
            Environment.SetEnvironmentVariable("LOCALAPPDATA", configDir);

            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.Win32,
                    ChromeReleaseChannel.Canary
                ),
                Is.EqualTo(Path.Combine(configDir, "Google", "Chrome SxS", "User Data"))
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Windows",
                "should resolve for WIN64 DEV"
            )
        ]
        public void ShouldResolveDefaultUserDataDirForWin64Dev()
        {
            var configDir = Path.Combine("C:", "Users", "Test", "AppData", "Local");
            Environment.SetEnvironmentVariable("LOCALAPPDATA", configDir);

            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.Win64,
                    ChromeReleaseChannel.Dev
                ),
                Is.EqualTo(Path.Combine(configDir, "Google", "Chrome Dev", "User Data"))
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Windows",
                "should resolve to homedir if LOCALAPPDATA is not set"
            )
        ]
        public void ShouldResolveDefaultUserDataDirToHomedirIfLocalAppDataIsNotSet()
        {
            Environment.SetEnvironmentVariable("LOCALAPPDATA", null);
            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.Win32,
                    ChromeReleaseChannel.Stable
                ),
                Is.EqualTo(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        "AppData",
                        "Local",
                        "Google",
                        "Chrome",
                        "User Data"
                    )
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on macOS",
                "should resolve for MAC STABLE"
            )
        ]
        public void ShouldResolveDefaultUserDataDirForMacOSStable()
        {
            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.MacOS,
                    ChromeReleaseChannel.Stable
                ),
                Is.EqualTo(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        "Library",
                        "Application Support",
                        "Google",
                        "Chrome"
                    )
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on macOS",
                "should resolve for MAC_ARM BETA"
            )
        ]
        public void ShouldResolveDefaultUserDataDirForMacOSArm64Beta()
        {
            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.MacOSArm64,
                    ChromeReleaseChannel.Beta
                ),
                Is.EqualTo(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        "Library",
                        "Application Support",
                        "Google",
                        "Chrome Beta"
                    )
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on macOS",
                "should resolve for MAC CANARY"
            )
        ]
        public void ShouldResolveDefaultUserDataDirForMacOSCanary()
        {
            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.MacOS,
                    ChromeReleaseChannel.Canary
                ),
                Is.EqualTo(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        "Library",
                        "Application Support",
                        "Google",
                        "Chrome Canary"
                    )
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on macOS",
                "should resolve for MAC_ARM DEV"
            )
        ]
        public void ShouldResolveDefaultUserDataDirForMacOSArm64Dev()
        {
            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.MacOSArm64,
                    ChromeReleaseChannel.Dev
                ),
                Is.EqualTo(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        "Library",
                        "Application Support",
                        "Google",
                        "Chrome Dev"
                    )
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Linux",
                "should resolve with CHROME_CONFIG_HOME set"
            )
        ]
        public void ShouldResolveDefaultUserDataDirWithChromeConfigHomeSet()
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", null);
            var configDir = Path.Combine("home", "test", ".config", "chrome");
            Environment.SetEnvironmentVariable("CHROME_CONFIG_HOME", configDir);

            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.Linux,
                    ChromeReleaseChannel.Stable
                ),
                Is.EqualTo(Path.Combine(configDir, "google-chrome"))
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Linux",
                "should resolve with XDG_CONFIG_HOME set"
            )
        ]
        public void ShouldResolveDefaultUserDataDirWithXdgConfigHomeSet()
        {
            Environment.SetEnvironmentVariable("CHROME_CONFIG_HOME", null);
            var configDir = Path.Combine("home", "test", ".config", "xdg");
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", configDir);

            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.LinuxArm64,
                    ChromeReleaseChannel.Beta
                ),
                Is.EqualTo(Path.Combine(configDir, "google-chrome-beta"))
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Linux",
                "should resolve to homedir fallback for CANARY"
            )
        ]
        public void ShouldResolveDefaultUserDataDirToHomedirFallbackForCanary()
        {
            Environment.SetEnvironmentVariable("CHROME_CONFIG_HOME", null);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", null);
            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.Linux,
                    ChromeReleaseChannel.Canary
                ),
                Is.EqualTo(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".config",
                        "google-chrome-canary"
                    )
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Linux",
                "should resolve to homedir fallback for DEV"
            )
        ]
        public void ShouldResolveDefaultUserDataDirToHomedirFallbackForDev()
        {
            Environment.SetEnvironmentVariable("CHROME_CONFIG_HOME", null);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", null);
            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.LinuxArm64,
                    ChromeReleaseChannel.Dev
                ),
                Is.EqualTo(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".config",
                        "google-chrome-unstable"
                    )
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "chrome-data.spec",
                "Chrome should resolve default user data dir on Linux",
                "should resolve to homedir fallback for STABLE"
            )
        ]
        public void ShouldResolveDefaultUserDataDirToHomedirFallbackForStable()
        {
            Environment.SetEnvironmentVariable("CHROME_CONFIG_HOME", null);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", null);
            Assert.That(
                BrowserData.Chrome.ResolveDefaultUserDataDir(
                    Platform.Linux,
                    ChromeReleaseChannel.Stable
                ),
                Is.EqualTo(
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".config",
                        "google-chrome"
                    )
                )
            );
        }
    }
}
