using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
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
        ),
        CancelAfter(TestTimeout)
    ]
    [Obsolete]
    public async Task ShouldLoadAnUnloadedTabViaTargetLoadTargetAndReturnItsPage()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        h.Transport.OnCommand = (method, _) =>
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
        Assert.That(
            h.Transport.SentMessages.Where(m => m.Method == "Target.loadTarget").ToArray(),
            Has.Length.EqualTo(1)
        );
        Assert.That(
            h.Transport.SentMessages.Single(m => m.Method == "Target.loadTarget").TargetId,
            Is.EqualTo("tab-main")
        );
        Assert.That(page.Target, Is.SameAs(h.FindTarget("page-main")));
        Assert.That(await tabTarget.PageAsync(), Is.SameAs(page));
        Assert.That(h.ListenerCount("TargetCreated"), Is.Zero);
        Assert.That(h.ListenerCount("TargetChanged"), Is.Zero);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should return the existing page for an already loaded or crashed tab without calling Target.loadTarget"
        ),
        CancelAfter(TestTimeout)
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

        Assert.That(h.Transport.SentMessages.Where(m => m.Method == "Target.loadTarget"), Is.Empty);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() for non-tab targets and closed tab targets"
        ),
        CancelAfter(TestTimeout)
    ]
    public async Task ShouldRejectLoadForNonTabTargetsAndClosedTabTargets()
    {
        await using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();

        var pageTarget = h.FindTarget("page-main");
        var exception = Assert.ThrowsAsync<PuppeteerException>(() => pageTarget.LoadAsync());
        Assert.That(exception!.Message, Does.Contain("Only tab targets can be loaded."));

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
        ),
        CancelAfter(TestTimeout)
    ]
    public async Task ShouldRejectLoadWhenTargetLoadTargetFailsWithoutLeakingListeners()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        h.Transport.ErrorFor = method => method == "Target.loadTarget" ? "Invalid target id" : null;

        var tabTarget = h.FindTarget("tab-main");
        var exception = Assert.ThrowsAsync<MessageException>(() => tabTarget.LoadAsync());
        Assert.That(exception!.Message, Does.Contain("Invalid target id"));
        Assert.That(h.ListenerCount("TargetCreated"), Is.Zero);
        Assert.That(h.ListenerCount("TargetChanged"), Is.Zero);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() if the tab closes while loading"
        ),
        CancelAfter(TestTimeout)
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
        Assert.That(h.ListenerCount("TargetCreated"), Is.Zero);
        Assert.That(h.ListenerCount("TargetChanged"), Is.Zero);
        Assert.That(h.ListenerCount("Disconnected"), Is.Zero);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() if the browser disconnects while loading"
        ),
        CancelAfter(TestTimeout)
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
        Assert.That(h.ListenerCount("TargetCreated"), Is.Zero);
        Assert.That(h.ListenerCount("TargetChanged"), Is.Zero);
        Assert.That(h.ListenerCount("Disconnected"), Is.Zero);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() after the browser has disconnected"
        ),
        CancelAfter(TestTimeout)
    ]
    public async Task ShouldRejectLoadAfterTheBrowserHasDisconnected()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTab("loaded");
        h.AttachTabWithoutPage("unloaded", subtype: "unloaded");
        await h.FlushAsync();

        var loadedTab = h.FindTarget("tab-loaded");
        var unloadedTab = h.FindTarget("tab-unloaded");
        // Populate the page of the loaded tab before disconnecting.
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
        ),
        CancelAfter(TestTimeout)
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
        Assert.That(h.ListenerCount("TargetCreated"), Is.Zero);
        Assert.That(h.ListenerCount("TargetChanged"), Is.Zero);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should reject load() on AbortSignal abort without leaking listeners"
        ),
        CancelAfter(TestTimeout)
    ]
    public async Task ShouldRejectLoadOnAbortSignalAbortWithoutLeakingListeners()
    {
        await using var h = await Harness.CreateAsync();
        h.AttachTabWithoutPage("main", subtype: "unloaded");
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");

        // Already-cancelled token should reject without sending Target.loadTarget.
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Assert.CatchAsync<OperationCanceledException>(() =>
            tabTarget.LoadAsync(new LoadTargetOptions { CancellationToken = cancelled.Token })
        );
        Assert.That(h.Transport.SentMessages.Where(m => m.Method == "Target.loadTarget"), Is.Empty);

        // Token cancelled while waiting.
        using var controller = new CancellationTokenSource();
        var loadTask = tabTarget.LoadAsync(
            new LoadTargetOptions { CancellationToken = controller.Token }
        );
        await h.FlushAsync();
        await controller.CancelAsync();

        Assert.CatchAsync<OperationCanceledException>(() => loadTask);
        Assert.That(h.ListenerCount("TargetCreated"), Is.Zero);
        Assert.That(h.ListenerCount("TargetChanged"), Is.Zero);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget unloaded tabs",
            "should handle concurrent load() calls cleanly"
        ),
        CancelAfter(TestTimeout)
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
        Assert.That(h.ListenerCount("TargetCreated"), Is.Zero);
        Assert.That(h.ListenerCount("TargetChanged"), Is.Zero);
    }

    private sealed class TargetHandle(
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

    private sealed class TabHandle(Harness harness, string tabSessionId, TargetInfo info)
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

    private sealed class Harness : IAsyncDisposable
    {
        private readonly Connection _connection;
        private CdpBrowser _browser;

        private Harness()
        {
            Transport = new MockTransport();
            _connection = Connection.CreateFromTransport(Transport, new ConnectOptions());
        }

        public MockTransport Transport { get; }

        public CdpBrowser Browser => _browser;

        public static async Task<Harness> CreateAsync(bool attach = true)
        {
            var harness = new Harness();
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

        // Number of handlers subscribed to an event of the browser.
        public int ListenerCount(string eventName) =>
            (
                typeof(Browser)
                    .GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(_browser) as Delegate
            )
                ?.GetInvocationList()
                .Length ?? 0;

        public string[] TargetIds() =>
            _browser.Targets().Select(t => ((CdpTarget)t).TargetId).ToArray();

        public ITarget FindTarget(string id) =>
            _browser.Targets().FirstOrDefault(t => ((CdpTarget)t).TargetId == id)
            ?? throw new InvalidOperationException($"Missing target {id}");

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

    private sealed record SentMessage(string Method, string TargetId);

    private sealed class MockTransport : IConnectionTransport
    {
        private static readonly string _frame =
            """{"id":"main-frame","loaderId":"loader-1","url":"https://example.com/","domainAndRegistry":"example.com","securityOrigin":"https://example.com","mimeType":"text/html","secureContextType":"Secure","crossOriginIsolatedContextType":"NotIsolated","gatedAPIFeatures":[]}""";

        public event EventHandler<TransportClosedEventArgs> Closed;

        public event EventHandler<MessageReceivedEventArgs> MessageReceived;

        public Action OnBrowserAutoAttach { get; set; }

        // Called before the response to `Target.setAutoAttach` for a session. The browser attaches
        // the existing children of a target at this time.
        public Action<string> OnSessionAutoAttach { get; set; }

        // Called before the response to a command is sent.
        public Action<string, string> OnCommand { get; set; }

        // Returns an error message to make the command fail.
        public Func<string, string> ErrorFor { get; set; }

        public List<SentMessage> SentMessages { get; } = [];

        public bool IsClosed { get; private set; }

        public void StopReading() { }

        public Task SendAsync(byte[] message)
        {
            using var doc = JsonDocument.Parse(message);
            var root = doc.RootElement;
            var id = root.GetProperty("id").GetInt32();
            var method = root.GetProperty("method").GetString();
            var sessionId = root.TryGetProperty("sessionId", out var s) ? s.GetString() : null;

            var targetId =
                root.TryGetProperty("params", out var p) && p.TryGetProperty("targetId", out var t)
                    ? t.GetString()
                    : null;
            lock (SentMessages)
            {
                SentMessages.Add(new SentMessage(method, targetId));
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

                OnCommand?.Invoke(method, sessionId);
                var error = ErrorFor?.Invoke(method);
                if (error != null)
                {
                    var errorSession =
                        sessionId == null ? string.Empty : $",\"sessionId\":\"{sessionId}\"";
                    Receive(
                        $$$"""{"id":{{{id}}}{{{errorSession}}},"error":{"code":-32000,"message":"{{{error}}}"}}"""
                    );
                    return;
                }

                var result = method switch
                {
                    "Page.getFrameTree" => $$$"""{"frameTree":{"frame":{{{_frame}}}}}""",
                    "Runtime.createIsolatedWorld" => """{"executionContextId":1}""",
                    _ => "{}",
                };
                var session = sessionId == null ? string.Empty : $",\"sessionId\":\"{sessionId}\"";
                Receive($$$"""{"id":{{{id}}}{{{session}}},"result":{{{result}}}}""");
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
