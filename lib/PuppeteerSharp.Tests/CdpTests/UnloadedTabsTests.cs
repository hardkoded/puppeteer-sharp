using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Tests.CdpTests;

public class UnloadedTabsTests
{
    private const int TestTimeout = 5_000;

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should not report targets as unloaded by default"
        )
    ]
    public async Task ShouldNotReportTargetsAsUnloadedByDefault()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTab("main");
        await h.FlushAsync();

        Assert.That(h.FindTarget("tab-main").IsUnloaded, Is.False);
        Assert.That(h.FindTarget("page-main").IsUnloaded, Is.False);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should only report tab targets as unloaded"
        )
    ]
    public async Task ShouldOnlyReportTabTargetsAsUnloaded()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();

        tab.Page.Update(subtype: "unloaded");
        await h.FlushAsync();

        Assert.That(h.FindTarget("page-main").IsUnloaded, Is.False);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should report a tab as unloaded and close its page when Chrome discards it"
        )
    ]
    public async Task ShouldReportATabAsUnloadedAndCloseItsPageWhenChromeDiscardsIt()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var events = h.RecordTargetEvents();

        tab.Page.Detach();
        tab.Update(subtype: "unloaded");
        await h.FlushAsync();

        // The order of the events is not defined.
        Assert.That(
            events.OrderBy(e => e, StringComparer.Ordinal),
            Is.EqualTo(new[] { "targetchanged:tab-main", "targetdestroyed:page-main" })
        );
        var tabTarget = h.FindTarget("tab-main");
        Assert.That(tabTarget.IsUnloaded, Is.True);
        Assert.That(tabTarget.Subtype, Is.EqualTo("unloaded"));
        Assert.That(page.IsClosed, Is.True);
        Assert.That(await tabTarget.PageAsync(), Is.Null);
        var exception = Assert.ThrowsAsync<PuppeteerException>(() => tabTarget.AsPageAsync());
        Assert.That(exception!.Message, Does.Contain("The tab target has no page."));
        Assert.That(await h.Browser.PagesAsync(), Is.Empty);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should close the page when the tab becomes unloaded before its page target detaches"
        )
    ]
    public async Task ShouldCloseThePageWhenTheTabBecomesUnloadedBeforeItsPageTargetDetaches()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var closeEvents = 0;
        page.Close += (_, _) => closeEvents++;

        // While the page target is still attached (for example, on a renderer
        // crash), the page stays open.
        tab.Update(subtype: "unloaded");
        await h.FlushAsync();

        Assert.That(h.FindTarget("tab-main").IsUnloaded, Is.True);
        Assert.That(page.IsClosed, Is.False);
        Assert.That(await h.FindTarget("tab-main").PageAsync(), Is.SameAs(page));
        Assert.That(await h.Browser.PagesAsync(), Is.EqualTo(new[] { page }));

        // Once the page target detaches (in-place discard), the page closes.
        tab.Page.Detach();
        await h.FlushAsync();

        Assert.That(page.IsClosed, Is.True);
        Assert.That(closeEvents, Is.EqualTo(1));
        Assert.That(await h.FindTarget("tab-main").PageAsync(), Is.Null);
        Assert.That(await h.Browser.PagesAsync(), Is.Empty);

        tab.Close();
        await h.FlushAsync();
        Assert.That(closeEvents, Is.EqualTo(1));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should connect to a browser with an unloaded tab"
        ),
        CancelAfter(TestTimeout)
    ]
    public async Task ShouldConnectToABrowserWithAnUnloadedTab()
    {
        await using var h = await Harness.CreateAsync(attach: false);

        // An unloaded tab without a page attaches no child.
        h.Transport.OnBrowserAutoAttach = () => h.AttachTabWithoutPage("main", subtype: "unloaded");

        await h.AttachAsync().WaitAsync(TimeSpan.FromMilliseconds(TestTimeout));

        Assert.That(h.TargetIds(), Is.EqualTo(new[] { "tab-main" }));
        Assert.That(h.FindTarget("tab-main").IsUnloaded, Is.True);
        Assert.That(await h.Browser.PagesAsync(), Is.Empty);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should wait for the page of a loaded tab when Puppeteer connects"
        ),
        CancelAfter(TestTimeout)
    ]
    public async Task ShouldWaitForThePageOfALoadedTabWhenPuppeteerConnects()
    {
        await using var h = await Harness.CreateAsync(attach: false);
        h.Transport.OnBrowserAutoAttach = () => h.AttachTabWithoutPage("main");
        h.Transport.OnSessionAutoAttach = sessionId =>
        {
            if (sessionId == "session-tab-main")
            {
                h.AttachChild(sessionId, "page-main", "page");
            }
        };

        await h.AttachAsync().WaitAsync(TimeSpan.FromMilliseconds(TestTimeout));

        Assert.That(h.TargetIds(), Is.EqualTo(new[] { "tab-main", "page-main" }));
        var page = await h.FindTarget("tab-main").PageAsync();
        Assert.That(page, Is.Not.Null);
        Assert.That(await h.Browser.PagesAsync(), Is.EqualTo(new[] { page }));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should report a tab that is unloaded when Puppeteer attaches"
        )
    ]
    public async Task ShouldReportATabThatIsUnloadedWhenPuppeteerAttaches()
    {
        await using var h = await Harness.CreateAsync();
        var events = h.RecordTargetEvents();

        h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        Assert.That(events, Is.EqualTo(new[] { "targetcreated:tab-main" }));
        var tabTarget = h.FindTarget("tab-main");
        Assert.That(tabTarget.IsUnloaded, Is.True);
        Assert.That(tabTarget.Url, Is.EqualTo("https://example.com/"));
        Assert.That(await tabTarget.PageAsync(), Is.Null);
        Assert.That(await h.Browser.PagesAsync(), Is.Empty);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should give a new page to an unloaded tab that loads again"
        )
    ]
    [Obsolete]
    public async Task ShouldGiveANewPageToAnUnloadedTabThatLoadsAgain()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();
        var events = h.RecordTargetEvents();

        h.AttachChild(tab.TabSessionId, "page-main", "page");
        tab.Update(subtype: null);
        await h.FlushAsync();

        // The order of the events is not defined.
        Assert.That(
            events.OrderBy(e => e, StringComparer.Ordinal),
            Is.EqualTo(new[] { "targetchanged:tab-main", "targetcreated:page-main" })
        );
        var tabTarget = h.FindTarget("tab-main");
        Assert.That(tabTarget.IsUnloaded, Is.False);
        var page = await tabTarget.PageAsync();
        Assert.That(page, Is.Not.Null);
        Assert.That(page.Target, Is.SameAs(h.FindTarget("page-main")));
        Assert.That(await h.Browser.PagesAsync(), Is.EqualTo(new[] { page }));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should load an unloaded tab via Target.loadTarget and return its page"
        )
    ]
    [Obsolete]
    public async Task ShouldLoadAnUnloadedTabViaTargetLoadTargetAndReturnItsPage()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        h.Transport.OnCommand = method =>
        {
            if (method == "Target.loadTarget")
            {
                // Prerender children must be ignored; only the primary child resolves LoadAsync().
                h.AttachChild(tab.TabSessionId, "page-prerender", "page", subtype: "prerender");
                h.AttachChild(tab.TabSessionId, "page-main", "page");
                tab.Update(subtype: null);
            }
        };

        var page = await tabTarget.LoadAsync();

        Assert.That(h.Transport.SentMethods.Count(m => m == "Target.loadTarget"), Is.EqualTo(1));
        Assert.That(page.Target, Is.SameAs(h.FindTarget("page-main")));
        Assert.That(await tabTarget.PageAsync(), Is.SameAs(page));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should return the existing page for an already loaded or crashed tab without calling Target.loadTarget"
        )
    ]
    public async Task ShouldReturnTheExistingPageForAnAlreadyLoadedOrCrashedTabWithoutCallingTargetLoadTarget()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        var existingPage = await tabTarget.PageAsync();

        // Already loaded tab.
        Assert.That(await tabTarget.LoadAsync(), Is.SameAs(existingPage));

        // Crashed tab: subtype is 'unloaded' while the primary child target stays attached.
        tab.Update(subtype: "unloaded");
        await h.FlushAsync();
        Assert.That(tabTarget.IsUnloaded, Is.True);
        Assert.That(await tabTarget.LoadAsync(), Is.SameAs(existingPage));

        Assert.That(h.Transport.SentMethods, Does.Not.Contain("Target.loadTarget"));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() for non-tab targets and closed tab targets"
        )
    ]
    public async Task ShouldRejectLoadForNonTabTargetsAndClosedTabTargets()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();

        var pageTarget = h.FindTarget("page-main");
        var ex = Assert.ThrowsAsync<PuppeteerException>(() => pageTarget.LoadAsync());
        Assert.That(ex!.Message, Does.Contain("Only tab targets can be loaded."));

        var tabTarget = h.FindTarget("tab-main");
        tab.Page.Detach();
        tab.Close();
        await h.FlushAsync();

        Assert.ThrowsAsync<TargetClosedException>(() => tabTarget.LoadAsync());
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() when Target.loadTarget fails without leaking listeners"
        )
    ]
    public async Task ShouldRejectLoadWhenTargetLoadTargetFailsWithoutLeakingListeners()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        h.Transport.ErrorFor = method => method == "Target.loadTarget" ? "Invalid target id" : null;

        var tabTarget = h.FindTarget("tab-main");
        var ex = Assert.ThrowsAsync<MessageException>(() => tabTarget.LoadAsync());
        Assert.That(ex!.Message, Does.Contain("Invalid target id"));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() if the tab closes while loading"
        )
    ]
    public async Task ShouldRejectLoadIfTheTabClosesWhileLoading()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        var loadTask = tabTarget.LoadAsync();
        await h.FlushAsync();
        tab.Close();

        Assert.ThrowsAsync<TargetClosedException>(() => loadTask);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() if the browser disconnects while loading"
        )
    ]
    public async Task ShouldRejectLoadIfTheBrowserDisconnectsWhileLoading()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        var loadTask = tabTarget.LoadAsync(new LoadTargetOptions { Timeout = 0 });
        await h.FlushAsync();
        h.Browser.Disconnect();

        Assert.ThrowsAsync<TargetClosedException>(() => loadTask);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() after the browser has disconnected"
        )
    ]
    public async Task ShouldRejectLoadAfterTheBrowserHasDisconnected()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTab("loaded");
        h.AttachTabWithoutPage("unloaded", subtype: "unloaded");
        await h.FlushAsync();

        var loadedTab = h.FindTarget("tab-loaded");
        var unloadedTab = h.FindTarget("tab-unloaded");
        // Populate the cached page on the loaded tab before disconnecting.
        await loadedTab.PageAsync();

        h.Browser.Disconnect();

        Assert.ThrowsAsync<TargetClosedException>(() => loadedTab.LoadAsync());
        Assert.ThrowsAsync<TargetClosedException>(() => unloadedTab.LoadAsync());
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() on timeout without leaking listeners"
        )
    ]
    public async Task ShouldRejectLoadOnTimeoutWithoutLeakingListeners()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        Assert.ThrowsAsync<TimeoutException>(() =>
            tabTarget.LoadAsync(new LoadTargetOptions { Timeout = 10 })
        );
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() on AbortSignal abort without leaking listeners"
        )
    ]
    public async Task ShouldRejectLoadOnAbortSignalAbortWithoutLeakingListeners()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");

        // Already-canceled token should reject without sending Target.loadTarget.
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.CatchAsync<OperationCanceledException>(() =>
            tabTarget.LoadAsync(new LoadTargetOptions { CancellationToken = canceled.Token })
        );
        Assert.That(h.Transport.SentMethods, Does.Not.Contain("Target.loadTarget"));

        // Token canceled while waiting.
        using var cts = new CancellationTokenSource();
        var loadTask = tabTarget.LoadAsync(new LoadTargetOptions { CancellationToken = cts.Token });
        await h.FlushAsync();
        cts.Cancel();

        Assert.CatchAsync<OperationCanceledException>(() => loadTask);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should handle concurrent load() calls cleanly"
        )
    ]
    [Obsolete]
    public async Task ShouldHandleConcurrentLoadCallsCleanly()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        var load1 = tabTarget.LoadAsync();
        var load2 = tabTarget.LoadAsync();
        await h.FlushAsync();

        h.AttachChild(tab.TabSessionId, "page-main", "page");
        tab.Update(subtype: null);

        var pages = await Task.WhenAll(load1, load2);
        Assert.That(pages[0], Is.SameAs(pages[1]));
        Assert.That(pages[0].Target, Is.SameAs(h.FindTarget("page-main")));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should wait for the restored navigation from the initial empty document"
        )
    ]
    public async Task ShouldWaitForTheRestoredNavigationFromTheInitialEmptyDocument()
    {
        // Chrome emits commit/DOMContentLoaded/load without 'init' on the
        // initial empty document while the restored URL is still in flight.
        await using var h = await Harness.CreateAsync();
        h.Transport.Frame = MockTransport.FrameJson("", "https://example.com/restored");
        h.Transport.FrameLoaderId = "";
        h.Transport.InitialLifecycleEvents =
        [
            "commit",
            "DOMContentLoaded",
            "load",
            "networkAlmostIdle",
            "networkIdle",
        ];
        var tabTarget = await SetupDeferredLoadAsync(h, "https://example.com/restored");

        var loadTask = tabTarget.LoadAsync();
        await h.FlushAsync();
        Assert.That(loadTask.IsCompleted, Is.False);

        h.Transport.EmitEvent(
            "Page.frameNavigated",
            new
            {
                frame = new
                {
                    id = "main-frame",
                    loaderId = "loader-restored",
                    url = "https://example.com/restored",
                    domainAndRegistry = "example.com",
                    securityOrigin = "https://example.com",
                    mimeType = "text/html",
                    secureContextType = "Secure",
                    crossOriginIsolatedContextType = "NotIsolated",
                    gatedAPIFeatures = Array.Empty<string>(),
                },
                type = "Navigation",
            },
            "session-page-main"
        );
        EmitLifecycle(h, "loader-restored", "init", "DOMContentLoaded");
        await h.FlushAsync();
        Assert.That(loadTask.IsCompleted, Is.False);

        EmitLifecycle(h, "loader-restored", "load");
        var page = await loadTask;
        Assert.That(page.Url, Is.EqualTo("https://example.com/restored"));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should respect waitUntil options when loading an unloaded tab"
        )
    ]
    [Obsolete]
    public async Task ShouldRespectWaitUntilOptionsWhenLoadingAnUnloadedTab()
    {
        await using var h = await Harness.CreateAsync();
        h.Transport.InitialLifecycleEvents = ["init"];
        var tabTarget = await SetupDeferredLoadAsync(h);

        h.ChildGate.Reset();
        var dclTask = tabTarget.LoadAsync(
            new LoadTargetOptions { WaitUntil = [WaitUntilNavigation.DOMContentLoaded] }
        );
        var idleTask = tabTarget.LoadAsync(
            new LoadTargetOptions
            {
                WaitUntil =
                [
                    WaitUntilNavigation.DOMContentLoaded,
                    WaitUntilNavigation.Networkidle0,
                ],
            }
        );
        h.ChildGate.Set();
        await h.FlushAsync();
        await (await h.WaitForTargetAsync("page-main")).PageAsync().WithTimeout(TestTimeout);
        Assert.That(dclTask.IsCompleted, Is.False);
        Assert.That(idleTask.IsCompleted, Is.False);

        EmitLifecycle(h, "loader-1", "DOMContentLoaded");
        await dclTask;
        await h.FlushAsync();
        Assert.That(idleTask.IsCompleted, Is.False);

        EmitLifecycle(h, "loader-1", "networkIdle");
        var page = await idleTask;
        Assert.That(page.Target, Is.SameAs(h.FindTarget("page-main")));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() on timeout, abort, target close, or browser disconnect while waiting for lifecycle"
        )
    ]
    public async Task ShouldRejectLoadOnTimeoutAbortTargetCloseOrBrowserDisconnectWhileWaitingForLifecycle()
    {
        {
            await using var h = await Harness.CreateAsync();
            h.Transport.InitialLifecycleEvents = ["init"];
            var tabTarget = await SetupDeferredLoadAsync(h);
            var ex = Assert.ThrowsAsync<TimeoutException>(() =>
                tabTarget.LoadAsync(new LoadTargetOptions { Timeout = 1_500 })
            );
            Assert.That(ex!.Message, Does.Contain("Navigation timeout"));
        }

        {
            await using var h = await Harness.CreateAsync();
            h.Transport.InitialLifecycleEvents = ["init"];
            var tabTarget = await SetupDeferredLoadAsync(h);
            using var cts = new CancellationTokenSource();
            var loadTask = tabTarget.LoadAsync(
                new LoadTargetOptions { CancellationToken = cts.Token }
            );
            await h.FlushAsync();
            await (await h.WaitForTargetAsync("page-main")).PageAsync().WithTimeout(TestTimeout);
            cts.Cancel();
            var exception = Assert.CatchAsync<OperationCanceledException>(() => loadTask);
            Assert.That(exception.CancellationToken, Is.EqualTo(cts.Token));
        }

        {
            await using var h = await Harness.CreateAsync();
            h.Transport.InitialLifecycleEvents = ["init"];
            var tabTarget = await SetupDeferredLoadAsync(h);
            var loadTask = tabTarget.LoadAsync();
            await h.FlushAsync();
            await (await h.WaitForTargetAsync("page-main")).PageAsync().WithTimeout(TestTimeout);
            h.Child.Detach();
            h.Tab.Close();
            Assert.ThrowsAsync<TargetClosedException>(() => loadTask);
        }

        {
            await using var h = await Harness.CreateAsync();
            h.Transport.InitialLifecycleEvents = ["init"];
            var tabTarget = await SetupDeferredLoadAsync(h);
            var loadTask = tabTarget.LoadAsync();
            await h.FlushAsync();
            await (await h.WaitForTargetAsync("page-main")).PageAsync().WithTimeout(TestTimeout);
            h.Browser.Disconnect();
            Assert.ThrowsAsync<TargetClosedException>(() => loadTask);
        }
    }

    private static async Task<ITarget> SetupDeferredLoadAsync(Harness h, string url = null)
    {
        h.Tab =
            url == null
                ? h.AttachTabWithoutPage("main", subtype: "unloaded")
                : h.AttachTabWithoutPage("main", subtype: "unloaded", url: url);
        await h.FlushAsync();
        var gate = new object();
        h.Transport.OnCommand = method =>
        {
            // The mock handles commands concurrently, but the browser creates the child once.
            if (method == "Target.loadTarget")
            {
                h.ChildGate.Wait();
            }

            lock (gate)
            {
                if (method != "Target.loadTarget" || h.Child != null)
                {
                    return;
                }

                h.Child =
                    url == null
                        ? h.AttachChild(h.Tab.TabSessionId, "page-main", "page")
                        : h.AttachChild(h.Tab.TabSessionId, "page-main", "page", url);
                h.Tab.Update(subtype: null);
            }
        };
        return h.FindTarget("tab-main");
    }

    private static void EmitLifecycle(Harness h, string loaderId, params string[] names)
    {
        foreach (var name in names)
        {
            h.Transport.EmitEvent(
                "Page.lifecycleEvent",
                new
                {
                    frameId = "main-frame",
                    loaderId,
                    name,
                    timestamp = 2,
                },
                "session-page-main"
            );
        }
    }

    internal sealed class TargetHandle(
        Harness harness,
        string sessionId,
        string parentSessionId,
        TargetInfo info
    )
    {
        public string SessionId => sessionId;

        public void Update(string subtype = null)
        {
            info = new TargetInfo
            {
                TargetId = info.TargetId,
                Type = info.Type,
                Url = info.Url,
                Attached = true,
                Subtype = subtype,
            };
            harness.Transport.EmitEvent(
                "Target.targetInfoChanged",
                new { targetInfo = Harness.Describe(info) }
            );
        }

        public void Detach() =>
            harness.Transport.EmitEvent(
                "Target.detachedFromTarget",
                new { sessionId },
                parentSessionId
            );
    }

    internal sealed class TabHandle(Harness harness, string tabSessionId, TargetInfo info)
    {
        private TargetInfo _info = info;

        public string TabSessionId => tabSessionId;

        public TargetHandle Page { get; set; }

        public void Update(string subtype)
        {
            _info = new TargetInfo
            {
                TargetId = _info.TargetId,
                Type = _info.Type,
                Url = _info.Url,
                Attached = true,
                Subtype = subtype,
            };
            harness.Transport.EmitEvent(
                "Target.targetInfoChanged",
                new { targetInfo = Harness.Describe(_info) }
            );
        }

        public void Close() =>
            harness.Transport.EmitEvent(
                "Target.detachedFromTarget",
                new { sessionId = tabSessionId }
            );
    }

    internal sealed class Harness : IAsyncDisposable
    {
        private readonly Connection _connection;
        private CdpBrowser _browser;

        private Harness(ILoggerFactory loggerFactory)
        {
            Transport = new MockTransport();
            _connection = Connection.CreateFromTransport(
                Transport,
                new ConnectOptions(),
                loggerFactory
            );
        }

        public MockTransport Transport { get; }

        // Set by `SetupDeferredLoadAsync`.
        public TabHandle Tab { get; set; }

        public TargetHandle Child { get; set; }

        // Holds the attachment of the child target while it is not set.
        public ManualResetEventSlim ChildGate { get; } = new(true);

        public CdpBrowser Browser => _browser;

        public static async Task<Harness> CreateAsync(
            bool attach = true,
            ILoggerFactory loggerFactory = null
        )
        {
            var harness = new Harness(loggerFactory);
            if (attach)
            {
                await harness.AttachAsync();
            }

            return harness;
        }

        public static object Describe(TargetInfo info) =>
            new
            {
                targetId = info.TargetId,
                type = info.Type.ToString().ToLowerInvariant(),
                url = info.Url,
                attached = true,
                canAccessOpener = false,
                subtype = info.Subtype,
            };

        public async Task AttachAsync()
        {
            _browser = await CdpBrowser.CreateAsync(
                SupportedBrowser.Chrome,
                _connection,
                [],
                false,
                null,
                null
            );
            await FlushAsync();
        }

        public Task FlushAsync() => Task.Delay(200);

        public TargetHandle AttachChild(
            string parentSessionId,
            string targetId,
            string type,
            string url = "https://example.com/",
            string subtype = null
        )
        {
            var sessionId = $"session-{targetId}";
            var info = MakeInfo(targetId, type, url, subtype);
            Transport.EmitEvent("Target.targetCreated", new { targetInfo = Describe(info) });
            Transport.EmitEvent(
                "Target.attachedToTarget",
                new
                {
                    sessionId,
                    targetInfo = Describe(info),
                    waitingForDebugger = false,
                },
                parentSessionId
            );
            return new TargetHandle(this, sessionId, parentSessionId, info);
        }

        public TabHandle AttachTab(string id, string url = "https://example.com/")
        {
            var tab = AttachTabWithoutPage(id, url: url);
            tab.Page = AttachChild(tab.TabSessionId, $"page-{id}", "page", url);
            return tab;
        }

        // Attaches a tab target without a page target, like Chrome does for a discarded tab.
        public TabHandle AttachTabWithoutPage(
            string id,
            string subtype = null,
            string url = "https://example.com/"
        )
        {
            var tabId = $"tab-{id}";
            var tabSessionId = $"session-{tabId}";
            var info = MakeInfo(tabId, "tab", url, subtype);
            Transport.EmitEvent("Target.targetCreated", new { targetInfo = Describe(info) });
            Transport.EmitEvent(
                "Target.attachedToTarget",
                new
                {
                    sessionId = tabSessionId,
                    targetInfo = Describe(info),
                    waitingForDebugger = false,
                }
            );
            return new TabHandle(this, tabSessionId, info);
        }

        public string[] TargetIds() =>
            _browser.Targets().Select(t => ((CdpTarget)t).TargetId).ToArray();

        public ITarget FindTarget(string id) =>
            _browser.Targets().FirstOrDefault(t => ((CdpTarget)t).TargetId == id)
            ?? throw new InvalidOperationException($"Missing target {id}");

        public async Task<ITarget> WaitForTargetAsync(string id)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(TestTimeout);
            while (!TargetIds().Contains(id))
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new TimeoutException($"Target {id} did not appear");
                }

                await Task.Delay(20);
            }

            return FindTarget(id);
        }

        public List<string> RecordTargetEvents()
        {
            var events = new List<string>();
            void Record(string name, TargetChangedArgs e)
            {
                lock (events)
                {
                    events.Add($"{name}:{((CdpTarget)e.Target).TargetId}");
                }
            }

            _browser.TargetCreated += (_, e) => Record("targetcreated", e);
            _browser.TargetChanged += (_, e) => Record("targetchanged", e);
            _browser.TargetDestroyed += (_, e) => Record("targetdestroyed", e);
            return events;
        }

        public async ValueTask DisposeAsync()
        {
            if (_browser != null)
            {
                await _browser.DisposeAsync();
            }

            _connection.Dispose();
            Transport.Dispose();
        }

        private static TargetInfo MakeInfo(
            string targetId,
            string type,
            string url,
            string subtype
        ) =>
            new()
            {
                TargetId = targetId,
                Type = Enum.Parse<TargetType>(type, true),
                Url = url,
                Attached = true,
                Subtype = subtype,
            };
    }

    internal sealed class MockTransport : IConnectionTransport
    {
        private static readonly string _defaultFrame = FrameJson(
            "loader-1",
            "https://example.com/"
        );

        private readonly List<string> _sentMethods = [];
        private readonly List<(string Method, string SessionId)> _sentSessions = [];

        public event EventHandler<TransportClosedEventArgs> Closed;

        public static string FrameJson(string loaderId, string url) =>
            $$"""{"id":"main-frame","loaderId":"{{loaderId}}","url":"{{url}}","domainAndRegistry":"example.com","securityOrigin":"https://example.com","mimeType":"text/html","secureContextType":"Secure","crossOriginIsolatedContextType":"NotIsolated","gatedAPIFeatures":[]}""";

        public event EventHandler<MessageReceivedEventArgs> MessageReceived;

        // Frame returned by `Page.getFrameTree`, as JSON.
        public string Frame { get; set; } = _defaultFrame;

        // Loader id of `Frame`, used by the lifecycle events.
        public string FrameLoaderId { get; set; } = "loader-1";

        // Lifecycle events emitted when `Page.setLifecycleEventsEnabled` is called.
        public string[] InitialLifecycleEvents { get; set; } = ["init", "DOMContentLoaded", "load"];

        public Action OnBrowserAutoAttach { get; set; }

        // Called before the response to `Target.setAutoAttach` for a session. The browser attaches
        // the existing children of a target at this time.
        public Action<string> OnSessionAutoAttach { get; set; }

        // Called before the response to a command is sent.
        public Action<string> OnCommand { get; set; }

        // Returns an error message to make a command fail.
        public Func<string, string> ErrorFor { get; set; }

        // Returns the frame of `Page.getFrameTree` for a session, as JSON, or null for `Frame`.
        public Func<string, string> FrameFor { get; set; }

        public bool IsClosed { get; private set; }

        public List<string> SentMethods
        {
            get
            {
                lock (_sentMethods)
                {
                    return [.. _sentMethods];
                }
            }
        }

        // Sessions that sent the given command, in order.
        public List<string> SessionsOf(string method)
        {
            lock (_sentMethods)
            {
                return
                [
                    .. _sentSessions
                        .Where(sent => sent.Method == method)
                        .Select(sent => sent.SessionId),
                ];
            }
        }

        public void StopReading() { }

        public Task SendAsync(byte[] message)
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            var id = root.GetProperty("id").GetInt32();
            var method = root.GetProperty("method").GetString();
            var sessionId = root.TryGetProperty("sessionId", out var s) ? s.GetString() : null;
            var lifecycleEnabled =
                method == "Page.setLifecycleEventsEnabled"
                && root.TryGetProperty("params", out var p)
                && p.TryGetProperty("enabled", out var enabled)
                && enabled.ValueKind == JsonValueKind.True;

            lock (_sentMethods)
            {
                _sentMethods.Add(method);
                _sentSessions.Add((method, sessionId));
            }

            _ = Task.Run(() =>
            {
                if (method == "Target.setAutoAttach" && sessionId == null)
                {
                    OnBrowserAutoAttach?.Invoke();
                }
                else if (method == "Target.setAutoAttach")
                {
                    OnSessionAutoAttach?.Invoke(sessionId);
                }

                OnCommand?.Invoke(method);
                var session = sessionId == null ? string.Empty : $",\"sessionId\":\"{sessionId}\"";
                var error = ErrorFor?.Invoke(method);
                if (error != null)
                {
                    Receive(
                        JsonSerializer.Serialize(
                            new
                            {
                                id,
                                sessionId,
                                error = new { code = -32000, message = error },
                            }
                        )
                    );
                    return;
                }

                var result = method switch
                {
                    "Page.getFrameTree" =>
                        $$$"""{"frameTree":{"frame":{{{FrameFor?.Invoke(sessionId) ?? Frame}}}}}""",
                    "Page.addScriptToEvaluateOnNewDocument" => """{"identifier":"1"}""",
                    "Runtime.createIsolatedWorld" => """{"executionContextId":1}""",
                    _ => "{}",
                };
                Receive($$$"""{"id":{{{id}}}{{{session}}},"result":{{{result}}}}""");
                if (lifecycleEnabled)
                {
                    foreach (var name in InitialLifecycleEvents)
                    {
                        EmitEvent(
                            "Page.lifecycleEvent",
                            new
                            {
                                frameId = "main-frame",
                                loaderId = FrameLoaderId,
                                name,
                                timestamp = 1,
                            },
                            sessionId
                        );
                    }
                }
            });
            return Task.CompletedTask;
        }

        public void EmitEvent(string method, object parameters, string sessionId = null)
        {
            var message = new Dictionary<string, object>
            {
                ["method"] = method,
                ["params"] = parameters,
            };
            if (sessionId != null)
            {
                message["sessionId"] = sessionId;
            }

            Receive(JsonSerializer.Serialize(message));
        }

        public void Dispose()
        {
            if (IsClosed)
            {
                return;
            }

            IsClosed = true;
            Closed?.Invoke(this, new TransportClosedEventArgs("disposed"));
        }

        private void Receive(string message) =>
            MessageReceived?.Invoke(
                this,
                new MessageReceivedEventArgs(Encoding.UTF8.GetBytes(message))
            );
    }
}
