using System;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.ExtensionsTests
{
    public class ExtensionsLaunchOptionTests : PuppeteerBaseTest
    {
        private static readonly string _extensionPath = Path.Combine(
            AppContext.BaseDirectory,
            "Assets",
            "simple-extension"
        );

        [
            Test,
            PuppeteerTest(
                "extensions.spec",
                "extensions launch option",
                "should finish installing extensions before launch resolves"
            )
        ]
        public async Task ShouldFinishInstallingExtensionsBeforeLaunchResolves()
        {
            await using var browser = await Puppeteer.LaunchAsync(
                new LaunchOptions { EnableExtensions = new[] { _extensionPath } },
                TestConstants.LoggerFactory
            );
            var extensions = await browser.ExtensionsAsync();
            Assert.That(extensions, Has.Count.EqualTo(1));
        }

        [
            Test,
            PuppeteerTest(
                "extensions.spec",
                "extensions launch option",
                "should reject when installing an invalid extension"
            )
        ]
        public void ShouldRejectWhenInstallingAnInvalidExtension()
        {
            var invalidPath = Path.Combine(_extensionPath, "non-existent");
            Assert.ThrowsAsync<ProcessException>(async () =>
            {
                await using var browser = await Puppeteer.LaunchAsync(
                    new LaunchOptions { EnableExtensions = new[] { invalidPath } },
                    TestConstants.LoggerFactory
                );
            });
        }
    }
}
