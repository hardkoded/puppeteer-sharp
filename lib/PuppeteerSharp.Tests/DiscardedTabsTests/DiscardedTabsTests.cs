using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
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
    public Task SetUpBrowserAsync()
    {
        var options = new LaunchOptions { EnableExtensions = true };
        var hookTimeout = AdjustBrowserLaunchTimeout(options);

        return RunHookAsync(
            async () =>
            {
                _browser = await LaunchAsync(options, TestConstants.LoggerFactory);
                var extensionIdExtension = await _browser.InstallExtensionAsync(_extensionPath);
                var extensionId = extensionIdExtension.Id;
                var workerTarget = await _browser.WaitForTargetAsync(t =>
                    t.Type == TargetType.ServiceWorker && t.Url.Contains(extensionId)
                );
                _extensionWorker = await workerTarget.WorkerAsync();
            },
            hookTimeout
        );
    }

    [TearDown]
    public Task TearDownBrowserAsync()
    {
        // A teardown which times out still runs, after the next SetUp replaced the fields.
        var browser = _browser;
        var extensionWorker = _extensionWorker;

        return RunHookAsync(async () =>
        {
            if (browser == null)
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
                    await extensionWorker.EvaluateFunctionAsync(
                        "url => globalThis.closeTabs(url)",
                        url
                    );
                }
            }
            finally
            {
                await browser.DisposeAsync();
            }
        });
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
        _openPages.Add(newPage);
        await changed;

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

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should wait for the restored navigation to finish before resolving load()"
        )
    ]
    [Obsolete]
    public async Task ShouldWaitForTheRestoredNavigationToFinishBeforeResolvingLoad()
    {
        HoldSecondRequest(
            "/slow-restore.html",
            "<title>Restored</title><script>window.__restored = true;</script><img src=\"/slow-restore.png\">",
            "text/html",
            release => _ = Task.Delay(150).ContinueWith(_ => release())
        );
        HoldSecondRequest("/slow-restore.png", string.Empty, "image/png", release =>
            _ = Task.Delay(100).ContinueWith(_ => release())
        );

        var url = $"{TestConstants.ServerUrl}/slow-restore.html";
        var (_, _, tabTarget) = await OpenBackgroundTabAsync(url);
        await DiscardAsync(tabTarget, url);

        var newPage = await tabTarget.LoadAsync();
        _openPages.Add(newPage);

        Assert.That(newPage.Url, Is.EqualTo(url));
        var state = await newPage.EvaluateFunctionAsync<System.Text.Json.JsonElement>(
            "() => ({ title: document.title, restored: window.__restored, readyState: document.readyState })"
        );
        Assert.That(state.GetProperty("title").GetString(), Is.EqualTo("Restored"));
        Assert.That(state.GetProperty("restored").GetBoolean(), Is.True);
        Assert.That(state.GetProperty("readyState").GetString(), Is.EqualTo("complete"));
    }

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should not hang when loading a fast cached discarded tab"
        )
    ]
    [Obsolete]
    public async Task ShouldNotHangWhenLoadingAFastCachedDiscardedTab()
    {
        Server.SetRoute("/cached-restore.html", async context =>
        {
            context.Response.ContentType = "text/html";
            context.Response.Headers["Cache-Control"] = "public, max-age=3600";
            await context.Response.WriteAsync("<title>Cached</title>");
        });

        var url = $"{TestConstants.ServerUrl}/cached-restore.html";
        var (_, _, tabTarget) = await OpenBackgroundTabAsync(url);
        await DiscardAsync(tabTarget, url);

        var newPage = await tabTarget.LoadAsync();
        _openPages.Add(newPage);

        Assert.That(newPage.Url, Is.EqualTo(url));
        Assert.That(
            await newPage.EvaluateFunctionAsync<string>("() => document.title"),
            Is.EqualTo("Cached")
        );
    }

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should resolve load() immediately for an already-loaded tab"
        )
    ]
    [Obsolete]
    public async Task ShouldResolveLoadImmediatelyForAnAlreadyLoadedTab()
    {
        var page = await NewPageAsync(TestConstants.EmptyPage);
        var tabTarget = page.Target.Parent;

        var loadedPage = await tabTarget.LoadAsync();
        Assert.That(loadedPage, Is.SameAs(page));
        Assert.That(loadedPage.Url, Is.EqualTo(TestConstants.EmptyPage));
    }

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should respect waitUntil option in load()"
        )
    ]
    [Obsolete]
    public async Task ShouldRespectWaitUntilOptionInLoad()
    {
        Server.SetRoute("/wait-until-restore.html", async context =>
        {
            context.Response.ContentType = "text/html";
            context.Response.Headers["Cache-Control"] = "no-store";
            await context.Response.WriteAsync(
                "<title>DCL</title><img src=\"/wait-until-restore.png\">"
            );
        });
        var releaseImg = HoldSecondRequest("/wait-until-restore.png", string.Empty, "image/png");

        var url = $"{TestConstants.ServerUrl}/wait-until-restore.html";
        var (_, _, tabTarget) = await OpenBackgroundTabAsync(url);
        await DiscardAsync(tabTarget, url);

        try
        {
            var newPage = await tabTarget.LoadAsync(
                new LoadTargetOptions { WaitUntil = [WaitUntilNavigation.DOMContentLoaded] }
            );
            _openPages.Add(newPage);

            Assert.That(newPage.Url, Is.EqualTo(url));
            Assert.That(
                await newPage.EvaluateFunctionAsync<string>("() => document.title"),
                Is.EqualTo("DCL")
            );
        }
        finally
        {
            releaseImg();
        }
    }

    [
        Test,
        PuppeteerTest(
            "discardedTabs.test",
            "Discarded tabs",
            "should respect timeout and signal options in load()"
        )
    ]
    [Obsolete]
    public async Task ShouldRespectTimeoutAndSignalOptionsInLoad()
    {
        var held = false;
        var releaseTimeout = HoldSecondRequest(
            "/timeout-restore.html",
            "<title>Timeout</title>",
            "text/html",
            _ => held = true
        );
        var timeoutUrl = $"{TestConstants.ServerUrl}/timeout-restore.html";
        var (_, _, timeoutTab) = await OpenBackgroundTabAsync(timeoutUrl);
        await DiscardAsync(timeoutTab, timeoutUrl);

        try
        {
            Assert.ThrowsAsync<TimeoutException>(() =>
                timeoutTab.LoadAsync(new LoadTargetOptions { Timeout = 500 })
            );
            Assert.That(held, Is.True);
        }
        finally
        {
            releaseTimeout();
            var page = await timeoutTab.PageAsync();
            if (page != null)
            {
                _openPages.Add(page);
            }
        }

        using var cts = new System.Threading.CancellationTokenSource();
        var releaseAbort = HoldSecondRequest(
            "/abort-restore.html",
            "<title>Abort</title>",
            "text/html",
            _ => cts.Cancel()
        );
        var abortUrl = $"{TestConstants.ServerUrl}/abort-restore.html";
        var (_, _, abortTab) = await OpenBackgroundTabAsync(abortUrl);
        await DiscardAsync(abortTab, abortUrl);

        try
        {
            Assert.CatchAsync<OperationCanceledException>(() =>
                abortTab.LoadAsync(new LoadTargetOptions { CancellationToken = cts.Token })
            );
        }
        finally
        {
            releaseAbort();
            var page = await abortTab.PageAsync();
            if (page != null)
            {
                _openPages.Add(page);
            }
        }
    }

    // Serves the first request to the route right away and holds the following ones until the
    // returned action is called. `onHold` is called with the action that releases the request.
    private Action HoldSecondRequest(
        string route,
        string body,
        string contentType = "text/html",
        Action<Action> onHold = null
    )
    {
        var gate = new object();
        var count = 0;
        var released = false;
        Action release = null;
        Server.SetRoute(route, async context =>
        {
            async Task SendAsync()
            {
                context.Response.ContentType = contentType;
                context.Response.Headers["Cache-Control"] = "no-store";
                await context.Response.WriteAsync(body);
            }

            bool sendNow;
            TaskCompletionSource<bool> done = null;
            Action currentRelease = null;
            lock (gate)
            {
                sendNow = ++count == 1 || released;
                if (!sendNow)
                {
                    done = new TaskCompletionSource<bool>(
                        TaskCreationOptions.RunContinuationsAsynchronously
                    );
                    release = () => done.TrySetResult(true);
                    currentRelease = release;
                }
            }

            if (sendNow)
            {
                await SendAsync();
                return;
            }

            onHold?.Invoke(currentRelease);
            await done.Task;
            await SendAsync();
        });
        return () =>
        {
            lock (gate)
            {
                released = true;
                release?.Invoke();
                release = null;
            }
        };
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
