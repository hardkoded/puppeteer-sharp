using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.DevtoolsTests
{
    public class DevtoolsTests : PuppeteerBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "devtools.spec",
                "DevTools",
                "should open devtools when \"devtools: true\" option is given",
                Timeout = 20_000
            )
        ]
        public async Task ShouldOpenDevtoolsWhenDevtoolsTrueOptionIsGiven()
        {
            var headfulOptions = TestConstants.DefaultBrowserOptions();
            headfulOptions.Devtools = true;
            await using var browser = await Puppeteer.LaunchAsync(headfulOptions);
            var context = await browser.CreateBrowserContextAsync();
            await Task.WhenAll(
                context.NewPageAsync(),
                browser.WaitForTargetAsync(target => target.Url.Contains("devtools://"))
            );
        }

        [
            Test,
            PuppeteerTest(
                "devtools.spec",
                "DevTools",
                "should expose DevTools as a page",
                Timeout = 20_000
            )
        ]
        public async Task ShouldExposeDevToolsAsAPage()
        {
            var headfulOptions = TestConstants.DefaultBrowserOptions();
            headfulOptions.Devtools = true;
            await using var browser = await Puppeteer.LaunchAsync(headfulOptions);
            var context = await browser.CreateBrowserContextAsync();
            var targetTask = browser.WaitForTargetAsync(target =>
                target.Url.Contains("devtools://")
            );
            await Task.WhenAll(context.NewPageAsync(), targetTask);

            var target = await targetTask;
            var page = await target.PageAsync();
            Assert.That(await page.EvaluateExpressionAsync<bool>("Boolean(DevToolsAPI)"), Is.True);
        }

        [
            Test,
            Retry(2),
            PuppeteerTest(
                "devtools.spec",
                "DevTools",
                "target.page() should return a DevTools page if custom isPageTarget is provided",
                Timeout = 20_000
            )
        ]
        public async Task TargetPageShouldReturnADevToolsPageIfCustomIsPageTargetIsProvided()
        {
            var headfulOptions = TestConstants.DefaultBrowserOptions();
            headfulOptions.Devtools = true;

            await using var originalBrowser = await Puppeteer.LaunchAsync(
                headfulOptions,
                TestConstants.LoggerFactory
            );
            var browserWSEndpoint = originalBrowser.WebSocketEndpoint;
            await using var browser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = browserWSEndpoint,
                    IsPageTarget = target =>
                        target.Type == TargetType.Other && target.Url.StartsWith("devtools://"),
                },
                TestConstants.LoggerFactory
            );
            var devtoolsTargetTask = browser.WaitForTargetAsync(t => t.Type == TargetType.Other);
            var devtoolsTarget = await devtoolsTargetTask;
            await using var page = await devtoolsTarget.PageAsync();
            Assert.That(await page.EvaluateFunctionAsync<int>("() => 2 * 3"), Is.EqualTo(6));
            var pages = await browser.PagesAsync();
            Assert.That(pages, Does.Contain(page));
        }

        [
            Test,
            Retry(2),
            PuppeteerTest(
                "devtools.spec",
                "DevTools",
                "browser.pages() should return a DevTools page if handleDevToolsAsPage is provided in connect()",
                Timeout = 20_000
            )
        ]
        public async Task BrowserPagesShouldReturnADevToolsPageIfHandleDevToolsAsPageIsProvidedInConnect()
        {
            var headfulOptions = TestConstants.DefaultBrowserOptions();
            headfulOptions.Devtools = true;

            await using var originalBrowser = await Puppeteer.LaunchAsync(
                headfulOptions,
                TestConstants.LoggerFactory
            );
            var browserWSEndpoint = originalBrowser.WebSocketEndpoint;
            await using var browser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = browserWSEndpoint,
                    HandleDevToolsAsPage = true,
                },
                TestConstants.LoggerFactory
            );
            var devtoolsPageTarget = await browser.WaitForTargetAsync(t =>
                t.Type == TargetType.Other && t.Url.StartsWith("devtools")
            );
            await using var page = await devtoolsPageTarget.PageAsync();

            // The target can be reported before the DevTools front end has defined its globals.
            await page.WaitForFunctionAsync("() => Boolean(window.DevToolsAPI)");
            var pages = await browser.PagesAsync();
            Assert.That(pages, Does.Contain(page));
        }

        [
            Test,
            Retry(2),
            PuppeteerTest(
                "devtools.spec",
                "DevTools",
                "browser.pages() should return a DevTools page if handleDevToolsAsPage is provided in launch()",
                Timeout = 20_000
            )
        ]
        public async Task BrowserPagesShouldReturnADevToolsPageIfHandleDevToolsAsPageIsProvidedInLaunch()
        {
            var headfulOptions = TestConstants.DefaultBrowserOptions();
            headfulOptions.Devtools = true;
            headfulOptions.HandleDevToolsAsPage = true;

            await using var browser = await Puppeteer.LaunchAsync(
                headfulOptions,
                TestConstants.LoggerFactory
            );
            var devtoolsPageTarget = await browser.WaitForTargetAsync(t =>
                t.Type == TargetType.Other && t.Url.StartsWith("devtools")
            );
            await using var page = await devtoolsPageTarget.PageAsync();

            // The target can be reported before the DevTools front end has defined its globals.
            await page.WaitForFunctionAsync("() => Boolean(window.DevToolsAPI)");
            var pages = await browser.PagesAsync();
            Assert.That(pages, Does.Contain(page));
        }

        [
            Test,
            PuppeteerTest(
                "devtools.spec",
                "DevTools",
                "target.page() should return Page when calling asPage on DevTools target",
                Timeout = 20_000
            )
        ]
        public async Task TargetPageShouldReturnADevToolsPageIfAsPageIsUsed()
        {
            var headfulOptions = TestConstants.DefaultBrowserOptions();
            headfulOptions.Devtools = true;
            await using var originalBrowser = await Puppeteer.LaunchAsync(
                headfulOptions,
                TestConstants.LoggerFactory
            );
            var browserWSEndpoint = originalBrowser.WebSocketEndpoint;
            await using var browser = await Puppeteer.ConnectAsync(
                new ConnectOptions { BrowserWSEndpoint = browserWSEndpoint },
                TestConstants.LoggerFactory
            );
            var devtoolsTargetTask = browser.WaitForTargetAsync(t => t.Type == TargetType.Other);
            await browser.NewPageAsync();
            var devtoolsTarget = await devtoolsTargetTask;
            await using var page = await devtoolsTarget.AsPageAsync();
            Assert.That(await page.EvaluateFunctionAsync<int>("() => 2 * 3"), Is.EqualTo(6));
            Assert.That((await browser.PagesAsync()), Does.Not.Contain(page));
        }

        [
            Test,
            PuppeteerTest(
                "devtools.spec",
                "DevTools",
                "should support opening DevTools on a page",
                Timeout = 20_000
            )
        ]
        public async Task ShouldSupportOpeningDevToolsOnAPage()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.Devtools = false;
            await using var browser = await Puppeteer.LaunchAsync(options);
            var page = await browser.NewPageAsync();
            await page.GoToAsync("about:blank");
            var devtoolsPage = await page.OpenDevToolsAsync();
            await devtoolsPage.WaitForFunctionAsync("() => Boolean(window.DevToolsAPI)");
            await browser.CloseAsync();
        }

        [
            Test,
            PuppeteerTest(
                "devtools.spec",
                "DevTools",
                "should retrun same object when calling openDevTools twice",
                Timeout = 20_000
            )
        ]
        public async Task ShouldReturnSameObjectWhenCallingOpenDevToolsTwice()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.Devtools = false;
            await using var browser = await Puppeteer.LaunchAsync(options);
            var page = await browser.NewPageAsync();
            await page.GoToAsync("about:blank");
            var devtoolsPage = await page.OpenDevToolsAsync();
            var devtoolsPage2 = await page.OpenDevToolsAsync();
            Assert.That(devtoolsPage, Is.SameAs(devtoolsPage2));
            await browser.CloseAsync();
        }

        [
            Test,
            PuppeteerTest(
                "devtools.spec",
                "DevTools > hasDevTools",
                "should report correctly after DevTools is opened",
                Timeout = 20_000
            )
        ]
        public async Task HasDevToolsShouldReportCorrectlyAfterDevToolsIsOpened()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.Devtools = false;
            await using var browser = await Puppeteer.LaunchAsync(options);
            var page = await browser.NewPageAsync();
            await page.GoToAsync("about:blank");
            Assert.That(await page.HasDevToolsAsync(), Is.False);
            await page.OpenDevToolsAsync();
            Assert.That(await page.HasDevToolsAsync(), Is.True);
            await browser.CloseAsync();
        }

        [
            Test,
            PuppeteerTest(
                "devtools.spec",
                "DevTools > hasDevTools",
                "should report when DevTools is attached by default",
                Timeout = 20_000
            )
        ]
        public async Task HasDevToolsShouldReportWhenDevToolsIsAttachedByDefault()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.Devtools = true;
            await using var browser = await Puppeteer.LaunchAsync(options);
            var page = await browser.NewPageAsync();
            await page.GoToAsync("about:blank");
            Assert.That(await page.HasDevToolsAsync(), Is.True);
            await browser.CloseAsync();
        }

        [
            Test,
            PuppeteerTest(
                "devtools.spec",
                "DevTools > hasDevTools",
                "should report when DevTools has been attached to a page with devtools:false",
                Timeout = 20_000
            )
        ]
        public async Task HasDevToolsShouldReportWhenDevToolsHasBeenAttachedToAPageWithDevtoolsFalse()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.Devtools = false;
            await using var browser = await Puppeteer.LaunchAsync(options);
            var page = await browser.NewPageAsync();
            await page.GoToAsync("about:blank");
            await page.OpenDevToolsAsync();
            Assert.That(await page.HasDevToolsAsync(), Is.True);
            await browser.CloseAsync();
        }
    }
}
