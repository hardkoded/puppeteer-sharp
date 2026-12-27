using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.ScreenshotTests
{
    public class BidiPageScreenshotTests : PuppeteerPageBaseTest
    {
        [Test, PuppeteerTest("page.spec", "PuppeteerSharp", "should apply the screenshot quality")]
        public async Task ShouldApplyQuality()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");

            var low = await Page.ScreenshotDataAsync(
                new ScreenshotOptions { Type = ScreenshotType.Jpeg, Quality = 10 }
            );
            var high = await Page.ScreenshotDataAsync(
                new ScreenshotOptions { Type = ScreenshotType.Jpeg, Quality = 90 }
            );

            // Both are JPEG files, and the quality changes their size.
            Assert.That(low[0], Is.EqualTo(0xFF));
            Assert.That(low[1], Is.EqualTo(0xD8));
            Assert.That(high.Length, Is.GreaterThan(low.Length));
        }

        [
            Test,
            PuppeteerTest("page.spec", "PuppeteerSharp", "should take a screenshot from surface")
        ]
        public async Task ShouldWorkWithFromSurfaceTrue()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");

            var screenshot = await Page.ScreenshotBase64Async(
                new ScreenshotOptions { FromSurface = true }
            );

            Assert.That(screenshot, Is.Not.Empty);
        }
    }
}
