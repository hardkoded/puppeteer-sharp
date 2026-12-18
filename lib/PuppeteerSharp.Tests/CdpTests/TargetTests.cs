using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using NSubstitute;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Tests.CdpTests;

public class TargetTests
{
    private const string SessionId = "session-id";
    private const string TargetId = "target-id";
    private const int TestTimeout = 10_000;

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "WorkerTarget close",
            "should detach from a service worker after worker() failed"
        )
    ]
    public async Task ShouldDetachFromAServiceWorkerAfterWorkerFailed()
    {
        using var fixture = new ServiceWorkerTargetFixture();
        var exception = Assert.CatchAsync(() => fixture.Target.WorkerAsync());
        Assert.That(exception.Message, Does.Contain("Attach failed"));

        var closed = fixture.Target.CloseAsync();
        fixture.Target.CloseTaskWrapper.TrySetResult(true);
        await closed.WithTimeout(TestTimeout);

        Assert.That(fixture.Transport.ClosedTargetIds, Is.EqualTo(new[] { TargetId }));
        Assert.That(fixture.Transport.DetachedSessionIds, Is.EqualTo(new[] { SessionId }));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "WorkerTarget close",
            "should not throw if Chrome detached a session while closing"
        )
    ]
    public async Task ShouldNotThrowIfChromeDetachedASessionWhileClosing()
    {
        using var fixture = new ServiceWorkerTargetFixture();

        // Chrome sends `Target.detachedFromTarget` before the error response.
        fixture.Transport.OnDetach = id =>
        {
            fixture.Transport.EmitDetachedFromTarget(SessionId);
            fixture.Transport.Reject(id, "No session with given id");
        };

        var closed = fixture.Target.CloseAsync();
        fixture.Target.CloseTaskWrapper.TrySetResult(true);
        await closed.WithTimeout(TestTimeout);

        Assert.That(fixture.Transport.DetachedSessionIds, Has.Count.EqualTo(1));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "WorkerTarget close",
            "should throw if detaching a session fails"
        )
    ]
    public void ShouldThrowIfDetachingASessionFails()
    {
        using var fixture = new ServiceWorkerTargetFixture();
        fixture.Transport.OnDetach = id => fixture.Transport.Reject(id, "Detach failed");

        var exception = Assert.ThrowsAsync<MessageException>(() =>
            fixture.Target.CloseAsync().WithTimeout(TestTimeout)
        );

        Assert.That(exception.Message, Does.Contain("Detach failed"));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "WorkerTarget close",
            "should reject worker() after the sessions to detach were collected"
        )
    ]
    public async Task ShouldRejectWorkerAfterTheSessionsToDetachWereCollected()
    {
        using var fixture = new ServiceWorkerTargetFixture();
        Task<WebWorker> worker = null;

        // `CloseAsync()` would not detach a session that `WorkerAsync()` attached now.
        fixture.Transport.OnDetach = id =>
        {
            worker = fixture.Target.WorkerAsync();
            fixture.Transport.Accept(id);
        };

        var closed = fixture.Target.CloseAsync();
        fixture.Target.CloseTaskWrapper.TrySetResult(true);
        await closed.WithTimeout(TestTimeout);

        Assert.ThrowsAsync<TargetClosedException>(() => worker);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should report tab targets and their page targets"
        )
    ]
    public async Task ShouldReportTabTargetsAndTheirPageTargets()
    {
        using var h = await Harness.CreateAsync();
        var events = h.RecordTargetEvents();

        h.AttachTab("main");
        await h.FlushAsync();

        Assert.That(
            events,
            Is.EqualTo(new[] { "targetcreated:tab-main", "targetcreated:page-main" })
        );
        Assert.That(h.TargetIds(), Is.EquivalentTo(new[] { "tab-main", "page-main" }));

        var tab = h.FindTarget("tab-main");
        var pageTarget = h.FindTarget("page-main");
        Assert.That(tab.Type, Is.EqualTo(TargetType.Tab));
        Assert.That(tab.Parent, Is.Null);
        Assert.That(tab.Subtype, Is.Null);
        Assert.That(pageTarget.Type, Is.EqualTo(TargetType.Page));
        Assert.That(pageTarget.Parent, Is.SameAs(tab));
        Assert.That(pageTarget.Subtype, Is.Null);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should not treat a tab target with a DevTools URL as a page target"
        )
    ]
    public async Task ShouldNotTreatATabTargetWithADevToolsUrlAsAPageTarget()
    {
        using var h = await Harness.CreateAsync();
        h.AttachTab("devtools", "devtools://devtools/bundled/devtools_app.html");
        await h.FlushAsync();

        var tab = h.FindTarget("tab-devtools");
        Assert.That(tab, Is.InstanceOf<CdpOtherTarget>());
        var page = await h.FindTarget("page-devtools").PageAsync();
        Assert.That(page, Is.Not.Null);
        Assert.That(await tab.PageAsync(), Is.SameAs(page));
    }

    [Test, PuppeteerTest("Target.test", "CdpTarget", "should return one page for each tab")]
    [Obsolete]
    public async Task ShouldReturnOnePageForEachTab()
    {
        using var h = await Harness.CreateAsync();
        h.AttachTab("main");
        await h.FlushAsync();

        var tab = h.FindTarget("tab-main");
        var pageTarget = h.FindTarget("page-main");
        var page = await pageTarget.PageAsync();
        Assert.That(page, Is.Not.Null);
        Assert.That(await tab.PageAsync(), Is.SameAs(page));
        Assert.That(await tab.AsPageAsync(), Is.SameAs(page));
        Assert.That(await h.Browser.PagesAsync(), Is.EqualTo(new[] { page }));
        Assert.That(page.Target, Is.SameAs(pageTarget));
        Assert.That(page.Target.Parent, Is.SameAs(tab));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should report prerender targets without creating a page for them"
        )
    ]
    public async Task ShouldReportPrerenderTargetsWithoutCreatingAPageForThem()
    {
        using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var events = h.RecordTargetEvents();

        h.AttachChild(
            tab.TabSessionId,
            "page-prerender",
            "page",
            new() { ["subtype"] = "prerender", ["url"] = "https://example.com/prerender" }
        );
        await h.FlushAsync();

        Assert.That(events, Is.EqualTo(new[] { "targetcreated:page-prerender" }));
        var prerenderTarget = h.FindTarget("page-prerender");
        Assert.That(prerenderTarget.Subtype, Is.EqualTo("prerender"));
        Assert.That(prerenderTarget.Parent, Is.SameAs(h.FindTarget("tab-main")));
        Assert.That(await prerenderTarget.PageAsync(), Is.Null);
        var exception = Assert.ThrowsAsync<PuppeteerException>(() => prerenderTarget.AsPageAsync());
        Assert.That(
            exception.Message,
            Does.Contain("Cannot create a page for a prerender target.")
        );
        Assert.That(await h.FindTarget("tab-main").PageAsync(), Is.SameAs(page));
        Assert.That(await h.Browser.PagesAsync(), Is.EqualTo(new[] { page }));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should keep the page when a prerendered target activates"
        )
    ]
    [Obsolete]
    public async Task ShouldKeepThePageWhenAPrerenderedTargetActivates()
    {
        using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var prerender = h.AttachChild(
            tab.TabSessionId,
            "page-prerender",
            "page",
            new() { ["subtype"] = "prerender", ["url"] = "https://example.com/prerender" }
        );
        await h.FlushAsync();
        var events = h.RecordTargetEvents();

        // Chrome detaches the old primary target before it activates the
        // prerendered target. The transport handles each CDP message fully
        // before the next one.
        tab.Page.Detach();
        await h.FlushAsync();
        prerender.Update(new() { ["subtype"] = null });
        await h.FlushAsync();

        Assert.That(
            events,
            Is.EqualTo(new[] { "targetdestroyed:page-main", "targetchanged:page-prerender" })
        );
        var activatedTarget = h.FindTarget("page-prerender");
        Assert.That(activatedTarget.Subtype, Is.Null);
        Assert.That(h.FindTarget("tab-main").Url, Is.EqualTo("https://example.com/prerender"));
        Assert.That(page.Target, Is.SameAs(activatedTarget));
        Assert.That(await activatedTarget.PageAsync(), Is.SameAs(page));
        Assert.That(await activatedTarget.AsPageAsync(), Is.SameAs(page));
        Assert.That(await h.FindTarget("tab-main").PageAsync(), Is.SameAs(page));
        Assert.That(await h.Browser.PagesAsync(), Is.EqualTo(new[] { page }));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should return the live URL of the primary child target for a tab target"
        )
    ]
    public async Task ShouldReturnTheLiveUrlOfThePrimaryChildTargetForATabTarget()
    {
        using var h = await Harness.CreateAsync();
        var tab = h.AttachTabWithoutPage("main", new() { ["url"] = string.Empty });
        var page = h.AttachChild(
            tab.TabSessionId,
            "page-main",
            "page",
            new() { ["url"] = "about:blank" }
        );
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        Assert.That(tabTarget.Url, Is.EqualTo("about:blank"));

        // Chrome does not emit Target.targetInfoChanged for tab targets on normal
        // navigations; only the primary page target updates.
        page.Update(new() { ["url"] = "https://example.com/navigated" });
        await h.FlushAsync();
        Assert.That(tabTarget.Url, Is.EqualTo("https://example.com/navigated"));

        // A prerender child must not override the primary child's URL.
        h.AttachChild(
            tab.TabSessionId,
            "page-prerender",
            "page",
            new() { ["subtype"] = "prerender", ["url"] = "https://example.com/prerender" }
        );
        await h.FlushAsync();
        Assert.That(tabTarget.Url, Is.EqualTo("https://example.com/navigated"));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should fall back to the tab target URL when no primary child has a URL"
        )
    ]
    public async Task ShouldFallBackToTheTabTargetUrlWhenNoPrimaryChildHasAUrl()
    {
        using var h = await Harness.CreateAsync();
        var tab = h.AttachTabWithoutPage("main", new() { ["url"] = "https://example.com/tab" });
        await h.FlushAsync();

        var tabTarget = h.FindTarget("tab-main");
        Assert.That(tabTarget.Url, Is.EqualTo("https://example.com/tab"));

        // A tab with only a prerender child still falls back to its own URL.
        h.AttachChild(
            tab.TabSessionId,
            "page-prerender",
            "page",
            new() { ["subtype"] = "prerender", ["url"] = "https://example.com/prerender" }
        );
        await h.FlushAsync();
        Assert.That(tabTarget.Url, Is.EqualTo("https://example.com/tab"));

        // A primary child with an empty URL also falls back to the tab's own URL.
        var page = h.AttachChild(
            tab.TabSessionId,
            "page-main",
            "page",
            new() { ["url"] = string.Empty }
        );
        await h.FlushAsync();
        Assert.That(tabTarget.Url, Is.EqualTo("https://example.com/tab"));

        page.Update(new() { ["url"] = "https://example.com/live" });
        await h.FlushAsync();
        Assert.That(tabTarget.Url, Is.EqualTo("https://example.com/live"));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should emit targetchanged for tab and page targets when the URL changes"
        )
    ]
    public async Task ShouldEmitTargetchangedForTabAndPageTargetsWhenTheUrlChanges()
    {
        using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var events = h.RecordTargetEvents();

        tab.Update(new() { ["url"] = "https://example.com/next" });
        tab.Page.Update(new() { ["url"] = "https://example.com/next" });
        await h.FlushAsync();

        Assert.That(
            events,
            Is.EqualTo(new[] { "targetchanged:tab-main", "targetchanged:page-main" })
        );
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should not emit targetchanged when only the title changes"
        )
    ]
    public async Task ShouldNotEmitTargetchangedWhenOnlyTheTitleChanges()
    {
        using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var events = h.RecordTargetEvents();

        tab.Page.Update(new() { ["title"] = "New title" });
        await h.FlushAsync();

        Assert.That(events, Is.Empty);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should emit targetdestroyed for prerender targets that never activate"
        )
    ]
    public async Task ShouldEmitTargetdestroyedForPrerenderTargetsThatNeverActivate()
    {
        using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        var prerender = h.AttachChild(
            tab.TabSessionId,
            "page-prerender",
            "page",
            new() { ["subtype"] = "prerender", ["url"] = "https://example.com/prerender" }
        );
        await h.FlushAsync();
        var events = h.RecordTargetEvents();

        prerender.Detach();
        await h.FlushAsync();

        Assert.That(events, Is.EqualTo(new[] { "targetdestroyed:page-prerender" }));
        Assert.That(h.TargetIds(), Is.EquivalentTo(new[] { "tab-main", "page-main" }));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should emit targetdestroyed for the page and the tab when a tab closes"
        )
    ]
    public async Task ShouldEmitTargetdestroyedForThePageAndTheTabWhenATabCloses()
    {
        using var h = await Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var events = h.RecordTargetEvents();

        tab.Page.Detach();
        tab.Close();
        await h.FlushAsync();

        Assert.That(
            events,
            Is.EqualTo(new[] { "targetdestroyed:page-main", "targetdestroyed:tab-main" })
        );
        Assert.That(h.Browser.Targets(), Is.Empty);
        // The page closes when the close task of its tab completes, on another thread.
        await h.WaitForAsync(() => page.IsClosed);
        Assert.That(page.IsClosed, Is.True);
        Assert.That(await h.Browser.PagesAsync(), Is.Empty);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should force a page with asPage() for a tab whose content is not a page target"
        )
    ]
    [Obsolete]
    public async Task ShouldForceAPageWithAsPageForATabWhoseContentIsNotAPageTarget()
    {
        using var h = await Harness.CreateAsync(isPageTarget: _ => false);
        h.AttachTab("main");
        await h.FlushAsync();

        var tab = h.FindTarget("tab-main");
        Assert.That(await tab.PageAsync(), Is.Null);
        Assert.That(await h.Browser.PagesAsync(), Is.Empty);
        var page = await tab.AsPageAsync();
        Assert.That(page, Is.Not.Null);
        Assert.That(page.Target, Is.SameAs(h.FindTarget("page-main")));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget",
            "should not give a page that failed to set its viewport to an activated target"
        )
    ]
    public async Task ShouldNotGiveAPageThatFailedToSetItsViewportToAnActivatedTarget()
    {
        var viewport = new ViewPortOptions { Width = 800, Height = 600 };
        using var h = await Harness.CreateAsync(defaultViewport: viewport);
        var tab = h.AttachTab("main");
        var prerender = h.AttachChild(
            tab.TabSessionId,
            "page-prerender",
            "page",
            new() { ["subtype"] = "prerender", ["url"] = "https://example.com/prerender" }
        );
        await h.FlushAsync();

        // The first viewport command fails with an error that is not a
        // closed-target error.
        var failed = false;
        h.Transport.ErrorFor = (method, sessionId) =>
        {
            if (
                !failed
                && method == "Emulation.setDeviceMetricsOverride"
                && sessionId == tab.Page.SessionId
            )
            {
                failed = true;
                return "Viewport failure";
            }

            // The page tries to close its target after the failure. Without an error, it
            // waits for a close event that the mock never sends.
            if (method == "Target.closeTarget")
            {
                return "Target close rejected";
            }

            return null;
        };
        var exception = Assert.CatchAsync(() => h.FindTarget("page-main").PageAsync());
        Assert.That(exception.Message, Does.Contain("Viewport failure"));

        tab.Page.Detach();
        await h.FlushAsync();
        prerender.Update(new() { ["subtype"] = null });
        await h.FlushAsync();

        // The activated target creates a new page instead of the broken one.
        var page = await h.FindTarget("page-prerender").PageAsync();
        Assert.That(page.Viewport.Width, Is.EqualTo(viewport.Width));
        Assert.That(page.Viewport.Height, Is.EqualTo(viewport.Height));
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget initial connect with network restrictions",
            "should keep disallowed pre-existing service worker sessions attached with network restrictions on connect"
        )
    ]
    public async Task ShouldKeepDisallowedPreExistingServiceWorkerSessionsAttachedWithNetworkRestrictionsOnConnect()
    {
        using var h = await Harness.CreateAsync(
            blockList: ["*://example.com/sw.js", "*://example.com/secret"],
            onBrowserAutoAttach: transport =>
            {
                var swInfo = Harness.MakeTargetInfo(
                    "sw-1",
                    "service_worker",
                    new() { ["url"] = "https://example.com/sw.js" }
                );
                transport.EmitEvent(
                    "Target.targetCreated",
                    new JsonObject { ["targetInfo"] = swInfo.DeepClone() }
                );
                transport.EmitEvent(
                    "Target.attachedToTarget",
                    new JsonObject
                    {
                        ["sessionId"] = "session-sw-1",
                        ["targetInfo"] = swInfo.DeepClone(),
                        ["waitingForDebugger"] = true,
                    }
                );
                transport.AttachTabWithoutPage(
                    "blocked",
                    new() { ["url"] = "https://example.com/secret" }
                );
            }
        );
        await h.FlushAsync();

        var swMessages = h
            .Transport.SentMessages.Where(m => m.SessionId == "session-sw-1")
            .ToList();
        Assert.That(swMessages.Any(m => m.Method == "Network.enable"), Is.True);
        Assert.That(
            swMessages.Any(m =>
                m.Method == "Network.emulateNetworkConditionsByRule"
                && m.Params?["offline"]?.GetValue<bool>() == true
            ),
            Is.True
        );
        Assert.That(swMessages.Any(m => m.Method == "Runtime.runIfWaitingForDebugger"), Is.True);

        var detached = h.Transport.DetachedSessionIds;
        Assert.That(detached, Does.Not.Contain("session-sw-1"));
        Assert.That(detached, Does.Contain("session-tab-blocked"));

        Assert.That(h.TargetIds(), Does.Not.Contain("sw-1"));
        Assert.That(h.TargetIds(), Does.Not.Contain("tab-blocked"));

        await h.Browser.RestrictNetworkAsync(null);
        var cleared = h.Transport.SentMessages.Any(m =>
            m.SessionId == "session-sw-1"
            && m.Method == "Network.emulateNetworkConditionsByRule"
            && m.Params?["offline"]?.GetValue<bool>() == false
            && m.Params["matchedNetworkConditions"] is JsonArray { Count: 0 }
        );
        Assert.That(cleared, Is.True);
    }

    [
        Test,
        PuppeteerTest(
            "Target.test",
            "CdpTarget initial connect with network restrictions",
            "should keep pre-existing service worker sessions outside the allowlist attached with network restrictions on connect"
        )
    ]
    public async Task ShouldKeepPreExistingServiceWorkerSessionsOutsideTheAllowlistAttachedWithNetworkRestrictionsOnConnect()
    {
        using var h = await Harness.CreateAsync(
            allowList: ["*://example.com/app.html"],
            onBrowserAutoAttach: transport =>
            {
                var swInfo = Harness.MakeTargetInfo(
                    "sw-1",
                    "service_worker",
                    new() { ["url"] = "https://example.com/sw.js" }
                );
                transport.EmitEvent(
                    "Target.targetCreated",
                    new JsonObject { ["targetInfo"] = swInfo.DeepClone() }
                );
                transport.EmitEvent(
                    "Target.attachedToTarget",
                    new JsonObject
                    {
                        ["sessionId"] = "session-sw-1",
                        ["targetInfo"] = swInfo.DeepClone(),
                        ["waitingForDebugger"] = true,
                    }
                );
            }
        );
        await h.FlushAsync();

        var swMessages = h
            .Transport.SentMessages.Where(m => m.SessionId == "session-sw-1")
            .ToList();
        Assert.That(swMessages.Any(m => m.Method == "Network.enable"), Is.True);
        Assert.That(
            swMessages.Any(m =>
            {
                if (
                    m.Method != "Network.emulateNetworkConditionsByRule"
                    || m.Params?["offline"] != null
                )
                {
                    return false;
                }

                var rules = m.Params?["matchedNetworkConditions"]?.AsArray();
                return rules != null
                    && rules.Any(r =>
                        r["urlPattern"]?.GetValue<string>() == "*://example.com/app.html"
                        && r["offline"]?.GetValue<bool>() == false
                    )
                    && rules.Any(r =>
                        r["urlPattern"]?.GetValue<string>() == ""
                        && r["offline"]?.GetValue<bool>() == true
                    );
            }),
            Is.True
        );

        Assert.That(h.Transport.DetachedSessionIds, Does.Not.Contain("session-sw-1"));
        Assert.That(h.TargetIds(), Does.Not.Contain("sw-1"));
    }

    /// <summary>
    /// A service worker target with one session that the target manager keeps for it. The session
    /// is attached through the connection, so the connection is its parent.
    /// </summary>
    private sealed class ServiceWorkerTargetFixture : IDisposable
    {
        private readonly Connection _connection;

        public ServiceWorkerTargetFixture()
        {
            Transport = new MockTransport();
            _connection = Connection.CreateFromTransport(Transport, new ConnectOptions());

            // The session is created before the browser, so that the browser's own target
            // manager does not handle it.
            Transport.EmitAttachedToTarget(SessionId, TargetId);
            var session = _connection.GetSession(SessionId);

            // There is no browser process to close, so disposing the connection is enough.
#pragma warning disable CA2000 // Dispose objects before losing scope
            var browser = new CdpBrowser(SupportedBrowser.Chrome, _connection, [], null, null);
#pragma warning restore CA2000 // Dispose objects before losing scope
            var targetManager = Substitute.For<ITargetManager>();
            targetManager.GetAttachedSessions(TargetId).Returns([session]);

            Target = new CdpWorkerTarget(
                new TargetInfo { TargetId = TargetId, Type = TargetType.ServiceWorker },
                null,
                (BrowserContext)browser.DefaultContext,
                targetManager,
                _ => Task.FromException<CDPSession>(new PuppeteerException("Attach failed"))
            );
        }

        public CdpWorkerTarget Target { get; }

        public MockTransport Transport { get; }

        public void Dispose()
        {
            _connection.Dispose();
            Transport.Dispose();
        }
    }

    /// <summary>
    /// A <see cref="CdpBrowser"/> on a <see cref="MockTransport"/> that answers the commands of
    /// the browser, its tabs and their pages.
    /// </summary>
    private sealed class Harness : IDisposable
    {
        private readonly Connection _connection;

        private Harness(MockTransport transport, Connection connection, CdpBrowser browser)
        {
            Transport = transport;
            _connection = connection;
            Browser = browser;
        }

        public MockTransport Transport { get; }

        public CdpBrowser Browser { get; }

        public static async Task<Harness> CreateAsync(
            Func<Target, bool> isPageTarget = null,
            ViewPortOptions defaultViewport = null,
            string[] blockList = null,
            string[] allowList = null,
            Action<MockTransport> onBrowserAutoAttach = null
        )
        {
            var transport = new MockTransport { AutoReply = true };
            if (onBrowserAutoAttach != null)
            {
                transport.OnBrowserAutoAttach = () => onBrowserAutoAttach(transport);
            }

            var connection = Connection.CreateFromTransport(transport, new ConnectOptions());
            try
            {
                var browser = await CdpBrowser.CreateAsync(
                    SupportedBrowser.Chrome,
                    connection,
                    [],
                    false,
                    defaultViewport,
                    null,
                    isPageTargetCallback: isPageTarget,
                    blockList: blockList,
                    allowList: allowList
                );
                var harness = new Harness(transport, connection, browser);
                await harness.FlushAsync();
                return harness;
            }
            catch
            {
                connection.Dispose();
                transport.Dispose();
                throw;
            }
        }

        public async Task FlushAsync()
        {
            // The connection handles the messages in order, so the answer to a command comes
            // after every event that was sent before it.
            for (var i = 0; i < 3; i++)
            {
                await _connection.SendAsync("Test.flush").WithTimeout(TestTimeout);
                await Task.Delay(10);
            }
        }

        public AttachedTab AttachTab(string id, string url = "https://example.com/")
        {
            var tab = AttachTabWithoutPage(id, new() { ["url"] = url });
            var page = AttachChild(tab.TabSessionId, $"page-{id}", "page", new() { ["url"] = url });
            tab.Page = page;
            return tab;
        }

        public AttachedTab AttachTabWithoutPage(string id, JsonObject overrides = null)
        {
            var tabId = $"tab-{id}";
            var tabSessionId = $"session-{tabId}";
            var info = MakeTargetInfo(tabId, "tab", overrides);
            Transport.EmitEvent(
                "Target.targetCreated",
                new JsonObject { ["targetInfo"] = info.DeepClone() }
            );
            Transport.EmitEvent(
                "Target.attachedToTarget",
                new JsonObject
                {
                    ["sessionId"] = tabSessionId,
                    ["targetInfo"] = info.DeepClone(),
                    ["waitingForDebugger"] = false,
                }
            );
            return new AttachedTab(Transport, tabSessionId, info);
        }

        public AttachedChild AttachChild(
            string parentSessionId,
            string targetId,
            string type,
            JsonObject overrides = null
        )
        {
            var sessionId = $"session-{targetId}";
            var info = MakeTargetInfo(targetId, type, overrides);
            Transport.EmitEvent(
                "Target.targetCreated",
                new JsonObject { ["targetInfo"] = info.DeepClone() }
            );
            Transport.EmitEvent(
                "Target.attachedToTarget",
                new JsonObject
                {
                    ["sessionId"] = sessionId,
                    ["targetInfo"] = info.DeepClone(),
                    ["waitingForDebugger"] = false,
                },
                parentSessionId
            );
            return new AttachedChild(Transport, parentSessionId, sessionId, info);
        }

        public async Task WaitForAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(TestTimeout);
            while (!condition() && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }
        }

        public List<string> RecordTargetEvents()
        {
            var events = new List<string>();
            Browser.TargetCreated += (_, e) => events.Add($"targetcreated:{IdOf(e.Target)}");
            Browser.TargetChanged += (_, e) => events.Add($"targetchanged:{IdOf(e.Target)}");
            Browser.TargetDestroyed += (_, e) => events.Add($"targetdestroyed:{IdOf(e.Target)}");
            return events;
        }

        public string[] TargetIds() => Browser.Targets().Select(IdOf).ToArray();

        public ITarget FindTarget(string id) =>
            Browser.Targets().FirstOrDefault(target => IdOf(target) == id)
            ?? throw new InvalidOperationException($"Missing target {id}");

        public void Dispose()
        {
            _connection.Dispose();
            Transport.Dispose();
        }

        internal static string IdOf(ITarget target) => ((CdpTarget)target).TargetId;

        internal static JsonObject MakeTargetInfo(
            string targetId,
            string type,
            JsonObject overrides = null
        )
        {
            var info = new JsonObject
            {
                ["targetId"] = targetId,
                ["type"] = type,
                ["title"] = "Example",
                ["url"] = "https://example.com/",
                ["attached"] = true,
                ["canAccessOpener"] = false,
            };
            foreach (var (key, value) in overrides ?? [])
            {
                info[key] = value?.DeepClone();
            }

            return info;
        }
    }

    private sealed record SentMessage(string Method, string SessionId, JsonNode Params);

    private sealed class AttachedTab(MockTransport transport, string tabSessionId, JsonObject info)
    {
        public string TabSessionId { get; } = tabSessionId;

        public AttachedChild Page { get; set; }

        public void Update(JsonObject changes)
        {
            foreach (var (key, value) in changes)
            {
                info[key] = value?.DeepClone();
            }

            transport.EmitEvent(
                "Target.targetInfoChanged",
                new JsonObject { ["targetInfo"] = info.DeepClone() }
            );
        }

        public void Close() =>
            transport.EmitEvent(
                "Target.detachedFromTarget",
                new JsonObject { ["sessionId"] = TabSessionId }
            );
    }

    private sealed class AttachedChild(
        MockTransport transport,
        string parentSessionId,
        string sessionId,
        JsonObject info
    )
    {
        public string SessionId { get; } = sessionId;

        public void Update(JsonObject changes)
        {
            foreach (var (key, value) in changes)
            {
                info[key] = value?.DeepClone();
            }

            transport.EmitEvent(
                "Target.targetInfoChanged",
                new JsonObject { ["targetInfo"] = info.DeepClone() }
            );
        }

        public void Detach() =>
            transport.EmitEvent(
                "Target.detachedFromTarget",
                new JsonObject { ["sessionId"] = SessionId },
                parentSessionId
            );
    }

    /// <summary>
    /// Records the commands a connection sends and replies to them in place of the browser.
    /// </summary>
    private sealed class MockTransport : IConnectionTransport
    {
        public MockTransport() => OnDetach = Accept;

        public event EventHandler<TransportClosedEventArgs> Closed;

        public event EventHandler<MessageReceivedEventArgs> MessageReceived;

        public List<string> ClosedTargetIds { get; } = [];

        public List<string> DetachedSessionIds { get; } = [];

        public Action<int> OnDetach { get; set; }

        public List<SentMessage> SentMessages { get; } = [];

        /// <summary>
        /// Gets or sets a function called before the response to the browser's
        /// <c>Target.setAutoAttach</c>. The browser attaches its existing targets at this time.
        /// </summary>
        public Action OnBrowserAutoAttach { get; set; }

        /// <summary>
        /// Gets or sets whether the transport answers every command that it has no special
        /// answer for with an empty result.
        /// </summary>
        public bool AutoReply { get; set; }

        /// <summary>
        /// Gets or sets a function that returns an error message to make a command fail. It
        /// receives the method and the session id of the command.
        /// </summary>
        public Func<string, string, string> ErrorFor { get; set; }

        public bool IsClosed { get; private set; }

        public void StopReading() { }

        public Task SendAsync(byte[] message)
        {
            using var doc = JsonDocument.Parse(message);
            var id = doc.RootElement.GetProperty("id").GetInt32();
            var method = doc.RootElement.GetProperty("method").GetString();
            var parameters = doc.RootElement.TryGetProperty("params", out var p) ? p : default;
            var sessionId = doc.RootElement.TryGetProperty("sessionId", out var sid)
                ? sid.GetString()
                : null;

            SentMessages.Add(
                new SentMessage(
                    method,
                    sessionId,
                    parameters.ValueKind == JsonValueKind.Undefined
                        ? null
                        : JsonNode.Parse(parameters.GetRawText())
                )
            );
            if (method == "Target.setAutoAttach" && sessionId == null)
            {
                OnBrowserAutoAttach?.Invoke();
            }

            if (AutoReply && method == "Target.detachFromTarget")
            {
                DetachedSessionIds.Add(parameters.GetProperty("sessionId").GetString());
            }

            var error = AutoReply ? ErrorFor?.Invoke(method, sessionId) : null;
            if (error != null)
            {
                var errorMessage = new JsonObject
                {
                    ["id"] = id,
                    ["error"] = new JsonObject { ["code"] = -32000, ["message"] = error },
                };
                if (sessionId != null)
                {
                    errorMessage["sessionId"] = sessionId;
                }

                Receive(errorMessage.ToJsonString());
            }
            else if (AutoReply)
            {
                var result = method switch
                {
                    "Page.getFrameTree" => new JsonObject
                    {
                        ["frameTree"] = new JsonObject
                        {
                            ["frame"] = new JsonObject
                            {
                                ["id"] = "main-frame",
                                ["loaderId"] = "loader-1",
                                ["url"] = "https://example.com/",
                                ["domainAndRegistry"] = "example.com",
                                ["securityOrigin"] = "https://example.com",
                                ["mimeType"] = "text/html",
                                ["secureContextType"] = "Secure",
                                ["crossOriginIsolatedContextType"] = "NotIsolated",
                                ["gatedAPIFeatures"] = new JsonArray(),
                            },
                        },
                    },
                    "Runtime.createIsolatedWorld" => new JsonObject { ["executionContextId"] = 1 },
                    _ => new JsonObject(),
                };
                var reply = new JsonObject { ["id"] = id, ["result"] = result };
                if (sessionId != null)
                {
                    reply["sessionId"] = sessionId;
                }

                Receive(reply.ToJsonString());
            }
            else if (method == "Target.closeTarget")
            {
                ClosedTargetIds.Add(parameters.GetProperty("targetId").GetString());
                Receive($$$"""{"id":{{{id}}},"result":{"success":true}}""");
            }
            else if (method == "Target.detachFromTarget")
            {
                DetachedSessionIds.Add(parameters.GetProperty("sessionId").GetString());
                OnDetach(id);
            }

            return Task.CompletedTask;
        }

        public void EmitEvent(string method, JsonObject parameters, string sessionId = null)
        {
            var message = new JsonObject { ["method"] = method, ["params"] = parameters };
            if (sessionId != null)
            {
                message["sessionId"] = sessionId;
            }

            Receive(message.ToJsonString());
        }

        public void AttachTabWithoutPage(string id, JsonObject overrides = null)
        {
            var tabId = $"tab-{id}";
            var info = Harness.MakeTargetInfo(tabId, "tab", overrides);
            EmitEvent("Target.targetCreated", new JsonObject { ["targetInfo"] = info.DeepClone() });
            EmitEvent(
                "Target.attachedToTarget",
                new JsonObject
                {
                    ["sessionId"] = $"session-{tabId}",
                    ["targetInfo"] = info.DeepClone(),
                    ["waitingForDebugger"] = false,
                }
            );
        }

        public void Accept(int id) => Receive($$$"""{"id":{{{id}}},"result":{}}""");

        public void Reject(int id, string error) =>
            Receive($$$"""{"id":{{{id}}},"error":{"code":-32602,"message":"{{{error}}}"}}""");

        public void EmitAttachedToTarget(string sessionId, string targetId) =>
            Receive(
                $$$"""{"method":"Target.attachedToTarget","params":{"sessionId":"{{{sessionId}}}","targetInfo":{"targetId":"{{{targetId}}}","type":"service_worker"},"waitingForDebugger":false}}"""
            );

        public void EmitDetachedFromTarget(string sessionId) =>
            Receive(
                $$$"""{"method":"Target.detachedFromTarget","params":{"sessionId":"{{{sessionId}}}"}}"""
            );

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
