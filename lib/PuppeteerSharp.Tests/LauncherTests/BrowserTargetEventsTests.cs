using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.LauncherTests
{
    public class BrowserTargetEventsTests : PuppeteerBrowserBaseTest
    {
        public BrowserTargetEventsTests()
            : base() { }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Browser target events",
                "should work",
                Timeout = 30_000
            )
        ]
        public async Task ShouldWork()
        {
            await using var browser = await Puppeteer.LaunchAsync(
                TestConstants.DefaultBrowserOptions()
            );
            var events = new List<string>();

            // With CDP, each tab also has a "tab" target. Check the page target.
            Browser.TargetCreated += (_, e) =>
            {
                if (e.Target.Type == TargetType.Page)
                {
                    events.Add("CREATED");
                }
            };
            Browser.TargetChanged += (_, e) =>
            {
                if (e.Target.Type == TargetType.Page)
                {
                    events.Add("CHANGED");
                }
            };
            Browser.TargetDestroyed += (_, e) =>
            {
                if (e.Target.Type == TargetType.Page)
                {
                    events.Add("DESTROYED");
                }
            };
            var page = await Browser.NewPageAsync();
            await page.GoToAsync(TestConstants.EmptyPage);
            await page.CloseAsync();
            // Wait for half a second to ensure that all events have been processed
            await Task.Delay(500);
            Assert.That(events, Is.EqualTo(new[] { "CREATED", "CHANGED", "DESTROYED" }));
        }
    }
}
