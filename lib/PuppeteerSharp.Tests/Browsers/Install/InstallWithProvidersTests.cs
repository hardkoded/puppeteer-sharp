using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.Install
{
    public sealed class InstallWithProvidersTests : IDisposable
    {
        private const string TestChromeBuildId = "139.0.7258.66";

        private string _tmpDir;
        private BrowsersTestServer _server;

        [SetUp]
        public void Setup()
        {
            _tmpDir = Path.Combine(Path.GetTempPath(), "puppeteer-test" + Path.GetRandomFileName());
            Directory.CreateDirectory(_tmpDir);
            _server = new BrowsersTestServer();
        }

        [TearDown]
        public void TearDown()
        {
            Dispose();
            new BrowserData.Cache(_tmpDir).Clear();
        }

        public void Dispose() => _server?.Dispose();

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers with test fixtures",
                "should handle custom provider with test archive",
                Timeout = 30000
            )
        ]
        public async Task ShouldHandleCustomProviderWithTestArchive()
        {
            // Use a file as a mock download
            var archivePath = CreateArchiveFile();

            var customProvider = new MockProvider(
                supports: true,
                getDownloadUrlResult: new Uri(archivePath),
                getExecutablePath: Path.Combine(_tmpDir, "test-executable")
            );

            // Will likely fail since a file URL cannot be downloaded.
            // The important thing is that the custom downloader flow is exercised.
            try
            {
                await CreateFetcher(Platform.Linux, _server.Url, customProvider)
                    .DownloadAsync("test-build");

                // If it succeeds with the fixture, that's unexpected but not wrong
            }
            catch (Exception error)
            {
                // Expected to fail, but not due to provider interface issues.
                Assert.That(error.Message, Does.Not.Contain("supports"));

                // Allow 'download' related messages since they indicate the provider worked.
                Assert.That(error.Message, Does.Contain("All providers failed"));

                // Verify the provider name appears in the error message
                Assert.That(error.Message, Does.Contain("MockProvider"));
            }
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers provider chaining with real downloads",
                "should fall back from custom provider to default provider",
                Timeout = 60000
            )
        ]
        public async Task ShouldFallBackFromCustomProviderToDefaultProvider()
        {
            // Custom provider that fails
            var failingProvider = new MockProvider(
                supports: true,
                getDownloadUrlError: new PuppeteerException("Custom source unavailable")
            );

            // Should fall back to default provider and succeed
            var fetcher = CreateFetcher(Platform.Linux, _server.Url, failingProvider);
            var result = await fetcher.DownloadAsync(TestChromeBuildId);

            Assert.That(result, Is.Not.Null);
            Assert.That(
                Directory.Exists(
                    new BrowserData.Cache(_tmpDir).GetInstallationDir(
                        result.Browser,
                        result.Platform,
                        result.BuildId
                    )
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers provider chaining with real downloads",
                "should use first successful provider in chain",
                Timeout = 60000
            )
        ]
        public async Task ShouldUseFirstSuccessfulProviderInChain()
        {
            // First provider fails
            var failingProvider = new MockProvider(
                supports: true,
                getDownloadUrlError: new PuppeteerException("First source failed")
            );

            // Second provider also fails (will fall back to default provider)
            var secondFailingProvider = new MockProvider(
                supports: true,
                getDownloadUrlError: new PuppeteerException("Second source failed")
            );

            // Should eventually succeed with default provider
            var result = await CreateFetcher(
                    Platform.Linux,
                    null,
                    failingProvider,
                    secondFailingProvider
                )
                .DownloadAsync(TestChromeBuildId);

            Assert.That(result, Is.Not.Null);
            Assert.That(result.GetExecutablePath(), Is.Not.Empty);
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers provider chaining with real downloads",
                "should include provider names in error message when all providers fail",
                Timeout = 60000
            )
        ]
        public void ShouldIncludeProviderNamesInErrorMessageWhenAllProvidersFail()
        {
            // All providers fail
            var provider1 = new MockProvider(
                supports: true,
                getDownloadUrlError: new PuppeteerException("Network error")
            );
            var provider2 = new MockProvider(
                supports: true,
                getDownloadUrlError: new PuppeteerException("Server error")
            );

            var error = Assert.ThrowsAsync<PuppeteerException>(() =>
                CreateFetcher(Platform.Linux, _server.Url, provider1, provider2)
                    .DownloadAsync("non-existent-build")
            );

            Assert.That(error.Message, Does.Contain("All providers failed"));

            // Verify provider names appear in error message
            Assert.That(error.Message, Does.Contain("MockProvider"));

            // Verify both provider errors are included
            Assert.That(error.Message, Does.Contain("Network error"));
            Assert.That(error.Message, Does.Contain("Server error"));
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers getExecutablePath integration",
                "should use custom getExecutablePath when provided",
                Timeout = 60000
            )
        ]
        public async Task ShouldUseCustomGetExecutablePathWhenProvided()
        {
            const string customExecutablePath = "/custom/executable/path";

            // Use an unsupporting custom provider so it falls back to default provider
            var providerWithCustomPath = new MockProvider(
                supports: false,
                getExecutablePath: customExecutablePath
            );

            var result = await CreateFetcher(Platform.Linux, _server.Url, providerWithCustomPath)
                .DownloadAsync(TestChromeBuildId);

            // Since default provider is used, we get the real executable path
            Assert.That(result, Is.Not.Null);
            Assert.That(result.GetExecutablePath(), Is.Not.EqualTo(customExecutablePath));
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers persistence",
                "should persist executable path in metadata for custom providers",
                Timeout = 60000
            )
        ]
        public async Task ShouldPersistExecutablePathInMetadataForCustomProviders()
        {
            // Create a custom provider that uses a file URL
            var customProvider = new MockProvider(
                supports: true,
                getDownloadUrlResult: new Uri(CreateArchiveFile()),
                getExecutablePath: "chrome-linux/chrome"
            );

            // Install using custom provider
            var result = await CreateFetcher(Platform.Linux, _server.Url, customProvider)
                .DownloadAsync(TestChromeBuildId);

            // Verify .metadata exists at browser root and contains the executable path
            var metadataPath = Path.Combine(_tmpDir, "Chrome", ".metadata");
            Assert.That(
                File.Exists(metadataPath),
                Is.True,
                ".metadata should be created for custom provider installations"
            );
            AssertExecutablePathInMetadata(
                metadataPath,
                "Metadata should contain the executable path"
            );

            // Verify GetInstalledBrowsers uses the persisted path
            var found = CreateFetcher(Platform.Linux, _server.Url)
                .GetInstalledBrowsers()
                .FirstOrDefault(b => b.BuildId == TestChromeBuildId);
            Assert.That(found, Is.Not.Null, "Should find the installed browser");
            Assert.That(found.GetExecutablePath(), Is.EqualTo(result.GetExecutablePath()));
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers persistence",
                "should not write metadata for default provider installations",
                Timeout = 60000
            )
        ]
        public async Task ShouldNotWriteMetadataForDefaultProviderInstallations()
        {
            var customProvider = new MockProvider(
                supports: true,
                getDownloadUrlResult: new Uri(CreateArchiveFile()),
                getExecutablePath: "chrome-linux/chrome"
            );

            // Install using custom provider first
            await CreateFetcher(Platform.Linux, _server.Url, customProvider)
                .DownloadAsync(TestChromeBuildId);

            // Verify .metadata was created by custom provider
            var metadataPath = Path.Combine(_tmpDir, "Chrome", ".metadata");
            Assert.That(
                File.Exists(metadataPath),
                Is.True,
                ".metadata should exist after custom provider install"
            );

            // First, clean up the installation but keep the metadata
            Directory.Delete(
                Path.Combine(_tmpDir, "Chrome", $"{Platform.Linux}-{TestChromeBuildId}"),
                true
            );

            // Install using default provider
            await CreateFetcher(Platform.Linux, _server.Url).DownloadAsync(TestChromeBuildId);

            // The default provider should not have added/modified executablePaths
            AssertExecutablePathInMetadata(
                metadataPath,
                "Executable path should still be in metadata from custom provider"
            );
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers persistence",
                "should read custom executable path from metadata"
            )
        ]
        public void ShouldReadCustomExecutablePathFromMetadata()
        {
            // Use a unique buildId that won't conflict with other tests
            const string buildId = "999.0.9999.999";
            var installDir = Path.Combine(_tmpDir, "Chrome", $"{Platform.Linux}-{buildId}");
            const string customExecutablePath = "custom/path/to/chrome";

            // Create the directory structure
            Directory.CreateDirectory(installDir);

            // Write .metadata at browser root with custom executable path
            File.WriteAllText(
                Path.Combine(_tmpDir, "Chrome", ".metadata"),
                JsonSerializer.Serialize(
                    new
                    {
                        aliases = new Dictionary<string, string>(),
                        executablePaths = new Dictionary<string, string>
                        {
                            [$"{Platform.Linux}-{buildId}"] = customExecutablePath,
                        },
                    }
                )
            );

            // Create a dummy executable file so it exists
            var executableFullPath = Path.Combine(installDir, customExecutablePath);
            Directory.CreateDirectory(Path.GetDirectoryName(executableFullPath));
            File.WriteAllText(executableFullPath, string.Empty);

            // Verify GetInstalledBrowsers picks up the custom path
            var found = CreateFetcher(Platform.Linux, _server.Url)
                .GetInstalledBrowsers()
                .FirstOrDefault(b => b.BuildId == buildId);

            Assert.That(found, Is.Not.Null, "Should find the installed browser");
            Assert.That(
                found.GetExecutablePath(),
                Is.EqualTo(executableFullPath),
                "Should use custom executable path from .metadata"
            );
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers platform-specific behavior",
                "should work across different platforms",
                Timeout = 60000
            )
        ]
        public async Task ShouldWorkAcrossDifferentPlatforms()
        {
            foreach (var platform in new[] { Platform.Linux, Platform.MacOS, Platform.Win64 })
            {
                // Use default provider
                var result = await CreateFetcher(platform, _server.Url)
                    .DownloadAsync(TestChromeBuildId);

                Assert.That(result, Is.Not.Null);
                Assert.That(result.Platform, Is.EqualTo(platform));
            }
        }

        [
            Test,
            PuppeteerTest(
                "installWithProviders.test",
                "Install with providers platform-specific behavior",
                "rejects invalid retry option values"
            )
        ]
        public void RejectsInvalidRetryOptionValues()
        {
            // Retry is an int here, so upstream's NaN case cannot be written.
            var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
                _ = new BrowserFetcher(new BrowserFetcherOptions { Path = _tmpDir, Retry = -1 })
            );
            Assert.That(
                error.Message,
                Does.Contain("Invalid retry value: must be a non-negative integer")
            );
        }

        // Port-only: upstream has no test for the malformed URL assertion of installUrl.
        [Test]
        public void ShouldRejectAMalformedDownloadUrl()
        {
            var provider = new MockProvider(getDownloadUrlResult: new Uri(_server.Url + "/"));

            var error = Assert.ThrowsAsync<PuppeteerException>(() =>
                CreateFetcher(Platform.Linux, _server.Url, provider)
                    .DownloadArchiveAsync("non-existent-build")
            );

            Assert.That(error.Message, Does.Contain("A malformed download URL was found"));
        }

        // Port-only: upstream has no test for the unsupported format error of unpackArchive.
        // As upstream, only the end of the file name selects the format.
        [TestCase("chrome-linux64.rar")]
        [TestCase("browser.tar.bz2?token=abc")]
        [TestCase("browser.tar.xz.sig")]
        [TestCase("browser.tar.gz")]
        [TestCase("chrome-linux64.ZIP")]
        public void ShouldRejectAnUnsupportedArchiveFormat(string fileName)
        {
            var provider = new MockProvider(
                getDownloadUrlResult: new Uri($"{_server.Url}/{fileName}")
            );
            _server.ServeEveryRequest = true;

            var error = Assert.ThrowsAsync<PuppeteerException>(() =>
                CreateFetcher(Platform.Linux, _server.Url + "/non-existent-build", provider)
                    .DownloadAsync("non-existent-build")
            );

            Assert.That(error.Message, Does.Contain("Unsupported archive format"));
        }

        // Port-only: upstream has no test for buildArchiveFilename.
        [Test]
        public void ShouldBuildAnArchiveFilenameWithUpstreamNames() =>
            Assert.That(
                BrowserData.BrowserProvider.BuildArchiveFilename(
                    SupportedBrowser.ChromeHeadlessShell,
                    Platform.MacOSArm64,
                    TestChromeBuildId
                ),
                Is.EqualTo($"chrome-headless-shell-mac_arm-{TestChromeBuildId}.zip")
            );

        private static void AssertExecutablePathInMetadata(string metadataPath, string message)
        {
            using var metadata = JsonDocument.Parse(File.ReadAllText(metadataPath));
            Assert.That(
                metadata
                    .RootElement.GetProperty("executablePaths")
                    .TryGetProperty($"{Platform.Linux}-{TestChromeBuildId}", out _),
                Is.True,
                message
            );
        }

        private string CreateArchiveFile()
        {
            var archivePath = Path.Combine(_tmpDir, "test-archive.tar.bz2");
            File.WriteAllText(archivePath, "test");
            return archivePath;
        }

        private BrowserFetcher CreateFetcher(
            Platform platform,
            string baseUrl,
            params IBrowserProvider[] providers
        ) =>
            new(
                new BrowserFetcherOptions
                {
                    Path = _tmpDir,
                    Platform = platform,
                    SkipChromeHeadlessShellDownload = true,
                    Providers = providers,
                }
            )
            {
                BaseUrl = baseUrl,
            };

        /// <summary>
        /// Simple inline mock provider for testing.
        /// </summary>
        private sealed class MockProvider(
            bool supports = true,
            Uri getDownloadUrlResult = null,
            Exception getDownloadUrlError = null,
            string getExecutablePath = "/mock/executable/path",
            string name = "MockProvider"
        ) : IBrowserProvider
        {
            public Task<bool> SupportsAsync(DownloadOptions options) => Task.FromResult(supports);

            public Task<Uri> GetDownloadUrlAsync(DownloadOptions options) =>
                getDownloadUrlError != null
                    ? Task.FromException<Uri>(getDownloadUrlError)
                    : Task.FromResult(getDownloadUrlResult);

            public Task<string> GetExecutablePathAsync(DownloadOptions options) =>
                Task.FromResult(getExecutablePath);

            public string GetName() => name;
        }
    }
}
