using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.DiscardedTabsTests;

public class DiscardedTabsTests : PuppeteerBaseTest
{
    private static readonly string _extensionPath = Path.Combine(
        AppContext.BaseDirectory,
        "Assets",
        "tab-discard-extension"
    );

    private readonly List<IPage> _openPages = [];
    private readonly List<string> _discardedUrls = [];
    private IBrowser _browser;
    private WebWorker _extensionWorker;

    [SetUp]
    public async Task SetUpBrowserAsync()
    {
        _browser = await Puppeteer.LaunchAsync(
            new LaunchOptions { EnableExtensions = true },
            TestConstants.LoggerFactory
        );
        var extensionIdExtension = await _browser.InstallExtensionAsync(_extensionPath);
        var extensionId = extensionIdExtension.Id;
        var workerTarget = await _browser.WaitForTargetAsync(t =>
            t.Type == TargetType.ServiceWorker && t.Url.Contains(extensionId)
        );
        _extensionWorker = await workerTarget.WorkerAsync();
    }

    [TearDown]
    public async Task TearDownBrowserAsync()
    {
        if (_browser == null)
        {
            return;
        }

        try
        {
            foreach (var page in _openPages.Where(p => !p.IsClosed))
            {
                await page.CloseAsync();
            }

            // Close the tabs that are still discarded. They have no page to close.
            foreach (var url in _discardedUrls)
            {
                await _extensionWorker.EvaluateFunctionAsync(
                    "url => globalThis.closeTabs(url)",
                    url
                );
            }
        }
        finally
        {
            await _browser.DisposeAsync();
        }
    }

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should report a discarded tab as unloaded"
        )
    ]
    [Obsolete]
    public async Task ShouldReportADiscardedTabAsUnloaded()
    {
        var url = $"{TestConstants.EmptyPage}?discard";
        var (page, _, tabTarget) = await OpenBackgroundTabAsync(url);
        Assert.That(tabTarget.IsUnloaded, Is.False);
        Assert.That(page.Target.IsUnloaded, Is.False);

        var pageClosed = WaitForCloseAsync(page);
        await DiscardAsync(tabTarget, url);
        await pageClosed;

        Assert.That(tabTarget.IsUnloaded, Is.True);
        Assert.That(tabTarget.Subtype, Is.EqualTo("unloaded"));
        Assert.That(tabTarget.Url, Is.EqualTo(url));
        Assert.That(_browser.Targets(), Does.Contain(tabTarget));
        Assert.That(await tabTarget.PageAsync(), Is.Null);
        var exception = Assert.ThrowsAsync<PuppeteerException>(() => tabTarget.AsPageAsync());
        Assert.That(exception!.Message, Does.Contain("The tab target has no page."));
        var pages = await _browser.PagesAsync();
        Assert.That(pages, Does.Not.Contain(page));
        Assert.That(pages.Select(p => p.Url), Does.Not.Contain(url));
    }

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should connect to a browser with a discarded tab"
        )
    ]
    [Obsolete]
    public async Task ShouldConnectToABrowserWithADiscardedTab()
    {
        var url = $"{TestConstants.EmptyPage}?connect";
        var (_, _, tabTarget) = await OpenBackgroundTabAsync(url);
        await DiscardAsync(tabTarget, url);

        await using var remoteBrowser = await Puppeteer.ConnectAsync(
            new ConnectOptions { BrowserWSEndpoint = _browser.WebSocketEndpoint },
            TestConstants.LoggerFactory
        );
        var remoteTab = remoteBrowser.Targets().FirstOrDefault(t => t.IsUnloaded);
        Assert.That(remoteTab?.Type, Is.EqualTo(TargetType.Tab));
        Assert.That(remoteTab?.Url, Is.EqualTo(url));
        Assert.That(await remoteTab!.PageAsync(), Is.Null);
    }

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should give a new page to a discarded tab that loads again"
        )
    ]
    [Obsolete]
    public async Task ShouldGiveANewPageToADiscardedTabThatLoadsAgain()
    {
        var url = $"{TestConstants.EmptyPage}?reload";
        var (page, _, tabTarget) = await OpenBackgroundTabAsync(url);
        await DiscardAsync(tabTarget, url);

        var changed = WaitForTargetChangedAsync(tabTarget, t => !t.IsUnloaded);
        var pageTargetTask = _browser.WaitForTargetAsync(t =>
            t.Parent == tabTarget && t.Subtype == null
        );
        await _extensionWorker.EvaluateFunctionAsync("url => globalThis.reloadTab(url)", url);
        await changed;
        var pageTarget = await pageTargetTask;

        Assert.That(tabTarget.IsUnloaded, Is.False);
        var newPage = await tabTarget.PageAsync();
        _openPages.Add(newPage);
        Assert.That(newPage, Is.Not.Null);
        Assert.That(newPage, Is.Not.SameAs(page));
        Assert.That(newPage.Target, Is.SameAs(pageTarget));
        Assert.That(await _browser.PagesAsync(), Does.Contain(newPage));
    }

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should load a discarded tab without focusing it"
        )
    ]
    [Obsolete]
    public async Task ShouldLoadADiscardedTabWithoutFocusingIt()
    {
        var url = $"{TestConstants.EmptyPage}?load";
        var (page, activePage, tabTarget) = await OpenBackgroundTabAsync(url);
        await DiscardAsync(tabTarget, url);

        var changed = WaitForTargetChangedAsync(tabTarget, t => !t.IsUnloaded);
        var newPage = await tabTarget.LoadAsync();
        await changed;
        _openPages.Add(newPage);

        Assert.That(tabTarget.IsUnloaded, Is.False);
        Assert.That(newPage, Is.Not.SameAs(page));
        Assert.That(await tabTarget.PageAsync(), Is.SameAs(newPage));
        Assert.That(await _browser.PagesAsync(), Does.Contain(newPage));
        Assert.That(
            await activePage.EvaluateFunctionAsync<string>("() => document.visibilityState"),
            Is.EqualTo("visible")
        );
        Assert.That(
            await newPage.EvaluateFunctionAsync<string>("() => document.visibilityState"),
            Is.EqualTo("hidden")
        );
    }

    private static Task WaitForCloseAsync(IPage page)
    {
        var tcs = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        page.Close += (_, _) => tcs.TrySetResult(true);
        return tcs.Task.WithTimeout(10_000);
    }

    private async Task<IPage> NewPageAsync(string url)
    {
        var page = await _browser.NewPageAsync();
        _openPages.Add(page);
        await page.GoToAsync(url);
        return page;
    }

    // Opens a page in a tab, and opens a second tab, because Chrome does not discard the
    // active tab. Returns the page and its tab target.
    [Obsolete]
    private async Task<(IPage Page, IPage ActivePage, ITarget TabTarget)> OpenBackgroundTabAsync(
        string url
    )
    {
        var page = await NewPageAsync(url);
        var activePage = await NewPageAsync(TestConstants.EmptyPage);
        return (page, activePage, page.Target.Parent);
    }

    private Task<ITarget> WaitForTargetChangedAsync(ITarget target, Func<ITarget, bool> predicate)
    {
        var tcs = new TaskCompletionSource<ITarget>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        _browser.TargetChanged += (_, e) =>
        {
            if (e.Target == target && predicate(e.Target))
            {
                tcs.TrySetResult(e.Target);
            }
        };
        return tcs.Task.WithTimeout(10_000);
    }

    private async Task DiscardAsync(ITarget tabTarget, string url)
    {
        _discardedUrls.Add(url);
        var changed = WaitForTargetChangedAsync(tabTarget, t => t.IsUnloaded);
        await _extensionWorker.EvaluateFunctionAsync("url => globalThis.discardTab(url)", url);
        await changed;
    }
}
