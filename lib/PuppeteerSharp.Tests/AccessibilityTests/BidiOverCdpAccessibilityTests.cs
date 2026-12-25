using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.PageAccessibility;

namespace PuppeteerSharp.Tests.AccessibilityTests
{
    public class BidiOverCdpAccessibilityTests : PuppeteerBaseTest
    {
        // The CI matrix has no Chrome over WebDriver BiDi run, so this test launches one itself.
        [
            Test,
            PuppeteerTest("puppeteer-sharp", "Accessibility over BiDi", "should work in Chrome")
        ]
        public async Task ShouldWorkInChrome()
        {
            if (!TestConstants.IsChrome)
            {
                Assert.Ignore("Only Chrome offers CDP over WebDriver BiDi.");
            }

            var options = TestConstants.DefaultBrowserOptions();
            options.Protocol = ProtocolType.WebdriverBiDi;
            options.Pipe = false;

            await using var browser = await Puppeteer.LaunchAsync(
                options,
                TestConstants.LoggerFactory
            );
            await using var page = await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.EmptyPage);
            var frameTask = page.WaitForFrameAsync(frame => frame.Url.Contains("button.html"));
            await page.SetContentAsync(
                $"<button>Save</button><iframe src='{TestConstants.CrossProcessHttpPrefix}/input/button.html'></iframe>"
            );
            var frame = await frameTask;
            await frame.WaitForSelectorAsync("button");

            var snapshot = await page.Accessibility.SnapshotAsync(
                new AccessibilitySnapshotOptions { IncludeIframes = true }
            );
            Assert.That(JsonSerializer.Serialize(snapshot), Does.Contain("Click target"));

            var button = snapshot.Children.First(node => node.Role == "button");
            await using var handle = await button.ElementHandleAsync();
            Assert.That(
                await handle.EvaluateFunctionAsync<string>("node => node.textContent"),
                Is.EqualTo("Save")
            );

            var response = await ((Frame)page.MainFrame).Client.SendAsync<JsonElement>(
                "Runtime.evaluate",
                new { expression = "1 + 2", returnByValue = true }
            );
            Assert.That(
                response.GetProperty("result").GetProperty("value").GetInt32(),
                Is.EqualTo(3)
            );
        }
    }
}
