using System;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.Browsers.DefaultProvider
{
    public class DefaultProviderTests
    {
        private readonly BrowserData.DefaultProvider _provider = new();

        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider constructor",
                "should create provider with default base URL"
            )
        ]
        public void ShouldCreateProviderWithDefaultBaseUrl() =>
            Assert.That(
                new BrowserData.DefaultProvider(),
                Is.InstanceOf<BrowserData.DefaultProvider>()
            );

        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider constructor",
                "should create provider with custom base URL"
            )
        ]
        public void ShouldCreateProviderWithCustomBaseUrl() =>
            Assert.That(
                new BrowserData.DefaultProvider("https://custom.example.com/"),
                Is.InstanceOf<BrowserData.DefaultProvider>()
            );

        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider BrowserProvider interface compliance",
                "should implement supports method"
            )
        ]
        public void ShouldImplementSupportsMethod() =>
            AssertImplements(nameof(IBrowserProvider.SupportsAsync));

        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider BrowserProvider interface compliance",
                "should implement getDownloadUrl method"
            )
        ]
        public void ShouldImplementGetDownloadUrlMethod() =>
            AssertImplements(nameof(IBrowserProvider.GetDownloadUrlAsync));

        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider BrowserProvider interface compliance",
                "should implement getExecutablePath method"
            )
        ]
        public void ShouldImplementGetExecutablePathMethod() =>
            AssertImplements(nameof(IBrowserProvider.GetExecutablePathAsync));

        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider basic functionality",
                "should handle different browsers"
            )
        ]
        public async Task ShouldHandleDifferentBrowsers()
        {
            // Test with a known build ID that should exist
            var result = await _provider.SupportsAsync(
                CreateOptions(SupportedBrowser.Chrome, Platform.Linux)
            );

            // Chrome for Testing supports all browsers
            Assert.That(result, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider basic functionality",
                "should handle different platforms"
            )
        ]
        public async Task ShouldHandleDifferentPlatforms()
        {
            var result = await _provider.SupportsAsync(
                CreateOptions(SupportedBrowser.Chrome, Platform.MacOS)
            );

            // Chrome for Testing supports all platforms
            Assert.That(result, Is.True);
        }

        // Upstream's ChromeDriver case: PuppeteerSharp has no ChromeDriver, so headless shell stands in.
        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider basic functionality",
                "should handle ChromeDriver"
            )
        ]
        public async Task ShouldHandleChromeDriver()
        {
            var result = await _provider.SupportsAsync(
                CreateOptions(SupportedBrowser.ChromeHeadlessShell, Platform.Linux)
            );

            // Chrome for Testing supports all browsers
            Assert.That(result, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "DefaultProvider.test",
                "DefaultProvider basic functionality",
                "should return URL for valid build"
            )
        ]
        public async Task ShouldReturnUrlForValidBuild()
        {
            var result = await _provider.GetDownloadUrlAsync(
                CreateOptions(SupportedBrowser.Chrome, Platform.Linux)
            );

            Assert.That(result, Is.InstanceOf<Uri>());
            Assert.That(result.ToString(), Does.Contain("120.0.6099.109"));
        }

        private static void AssertImplements(string method) =>
            Assert.That(
                typeof(BrowserData.DefaultProvider).GetMethod(
                    method,
                    BindingFlags.Public | BindingFlags.Instance
                ),
                Is.Not.Null
            );

        private static DownloadOptions CreateOptions(SupportedBrowser browser, Platform platform) =>
            new()
            {
                Browser = browser,
                Platform = platform,
                BuildId = "120.0.6099.109",
            };
    }
}
