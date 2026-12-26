using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.CdpTests;

public class OutOfProcessFrameAttachTests : PuppeteerPageBaseTest
{
    private const int FrameCount = 8;
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    public OutOfProcessFrameAttachTests()
    {
        DefaultOptions = TestConstants.DefaultBrowserOptions();
        DefaultOptions.Args = ["--site-per-process"];
    }

    // Adding the frames at once makes some of their targets attach before their frame is known.
    [Test]
    public async Task ShouldAddPreloadScriptsAndExposedFunctionsToFramesThatAreNotKnownYet()
    {
        if (!PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("The test waits for a CDP binding.");
        }

        await Page.GoToAsync(TestConstants.EmptyPage);
        var script = await Page.EvaluateExpressionOnNewDocumentAsync("window.__preload = 1");
        await Page.ExposeFunctionAsync("exposed", () => 2);

        for (var i = 0; i < 3; i++)
        {
            await Page.EvaluateFunctionAsync(
                @"async (url, count) => {
                    document.body.textContent = '';
                    await Promise.all(Array.from({length: count}, () => new Promise(resolve => {
                        const frame = document.createElement('iframe');
                        frame.onload = resolve;
                        frame.src = url;
                        document.body.appendChild(frame);
                    })));
                }",
                TestConstants.CrossProcessHttpPrefix + "/empty.html",
                FrameCount
            );

            var frames = await WaitForChildFramesAsync();
            var values = await Task.WhenAll(frames.Select(CallExposedFunctionAsync));
            Assert.That(values, Is.All.EqualTo(3));
        }

        await Page.RemoveScriptToEvaluateOnNewDocumentAsync(script.Identifier);

        foreach (var frame in await WaitForChildFramesAsync())
        {
            await frame.GoToAsync(TestConstants.CrossProcessHttpPrefix + "/empty.html");
            Assert.That(
                await frame.EvaluateExpressionAsync<string>("typeof window.__preload"),
                Is.EqualTo("undefined")
            );
        }
    }

    [Test]
    public async Task ShouldCallAnExposedFunctionWhileTheFrameLoads()
    {
        await Page.GoToAsync(TestConstants.EmptyPage);
        await Page.ExposeFunctionAsync("exposed", () => 2);
        Server.SetRoute("/exposed-on-load.html", context =>
        {
            context.Response.ContentType = "text/html";
            return context.Response.WriteAsync(
                "<script>window.result = window.exposed();</script>"
            );
        });

        await FrameUtils.AttachFrameAsync(
            Page,
            "frame",
            TestConstants.CrossProcessHttpPrefix + "/exposed-on-load.html"
        );
        var frame = (await WaitForChildFramesAsync(1))[0];

        Assert.That(await frame.EvaluateExpressionAsync<int>("window.result"), Is.EqualTo(2));
    }

    [Test]
    public async Task ShouldSendBindingsBeforeTheFrameTreeIsReceived()
    {
        await using var h = await UnloadedTabsTests.Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        await page.ExposeFunctionAsync("exposed", () => 2);

        // Holds the frame tree of the iframe.
        using var release = new ManualResetEventSlim();
        var requested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var timedOut = false;
        h.Transport.FrameFor = sessionId =>
        {
            if (sessionId != "session-child")
            {
                return null;
            }

            requested.TrySetResult();
            timedOut = !release.Wait(_timeout);
            return UnloadedTabsTests
                .MockTransport.FrameJson("loader-2", "https://example.com/child")
                .Replace("\"main-frame\"", "\"child\",\"parentId\":\"main-frame\"");
        };
        h.AttachChild(tab.Page.SessionId, "child", "iframe");

        try
        {
            await requested.Task.WaitAsync(_timeout);

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (
                !h.Transport.SessionsOf("Runtime.addBinding").Contains("session-child")
                && DateTime.UtcNow < deadline
            )
            {
                await Task.Delay(20);
            }

            Assert.That(h.Transport.SessionsOf("Runtime.enable"), Does.Contain("session-child"));
            Assert.That(
                h.Transport.SessionsOf("Runtime.addBinding"),
                Does.Contain("session-child")
            );

            // Otherwise the frame tree was received before the assertions.
            Assert.That(timedOut, Is.False);
        }
        finally
        {
            release.Set();
        }
    }

    // The session that logs is the one of the page, or the one of another out-of-process frame.
    [TestCase(null)]
    [TestCase("other")]
    public async Task ShouldNotHoldConsoleMessagesBehindTheEventsOfAnotherSession(string frameId)
    {
        await using var h = await UnloadedTabsTests.Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var messages = new List<string>();
        page.Console += (_, e) =>
        {
            lock (messages)
            {
                messages.Add(e.Message.Text);
            }
        };

        using var release = new ManualResetEventSlim();
        var requested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var timedOut = false;
        h.Transport.FrameFor = sessionId =>
        {
            if (sessionId == tab.Page.SessionId)
            {
                return null;
            }

            var id = sessionId.Substring("session-".Length);

            if (id == "held")
            {
                requested.TrySetResult();
                timedOut = !release.Wait(_timeout);
            }

            return UnloadedTabsTests
                .MockTransport.FrameJson("loader-2", "https://example.com/child")
                .Replace("\"main-frame\"", $"\"{id}\",\"parentId\":\"main-frame\"");
        };

        var session = tab.Page.SessionId;
        if (frameId != null)
        {
            session = h.AttachChild(session, frameId, "iframe").SessionId;
            await h.FlushAsync();
        }

        h.Transport.EmitEvent(
            "Runtime.executionContextCreated",
            new
            {
                context = new
                {
                    id = 7,
                    origin = "https://example.com",
                    name = string.Empty,
                    auxData = new { frameId = frameId ?? "main-frame", isDefault = true },
                },
            },
            session
        );
        await h.FlushAsync();

        h.AttachChild(tab.Page.SessionId, "held", "iframe");

        try
        {
            await requested.Task.WaitAsync(_timeout);

            // The frame event waits for the frame tree, and the message of its unknown context
            // waits for the frame event.
            h.Transport.EmitEvent(
                "Page.frameStartedLoading",
                new { frameId = "held" },
                "session-held"
            );
            LogFrom("session-held", 8, "held");
            LogFrom(session, 7, "known");

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (Messages().Length == 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }

            Assert.That(Messages(), Is.EqualTo(new[] { "known" }));
            Assert.That(timedOut, Is.False);
        }
        finally
        {
            release.Set();
        }

        void LogFrom(string sessionId, int contextId, string text) =>
            h.Transport.EmitEvent(
                "Runtime.consoleAPICalled",
                new
                {
                    type = "log",
                    args = new[] { new { type = "string", value = text } },
                    executionContextId = contextId,
                    timestamp = 1,
                },
                sessionId
            );

        string[] Messages()
        {
            lock (messages)
            {
                return [.. messages];
            }
        }
    }

    [Test]
    public async Task ShouldRemoveAScriptThatWasRemovedWhileAnUnknownFrameAttached()
    {
        await using var h = await UnloadedTabsTests.Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var script = await page.EvaluateExpressionOnNewDocumentAsync("1");

        // Holds the frame tree of the iframe, so its frame stays unknown.
        using var release = new ManualResetEventSlim();
        var requested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var released = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        h.Transport.FrameFor = sessionId =>
        {
            if (sessionId != "session-child")
            {
                return null;
            }

            requested.TrySetResult();
            released.TrySetResult(release.Wait(_timeout));
            return UnloadedTabsTests
                .MockTransport.FrameJson("loader-2", "https://example.com/child")
                .Replace("\"main-frame\"", "\"child\",\"parentId\":\"main-frame\"");
        };
        h.AttachChild(tab.Page.SessionId, "child", "iframe");

        try
        {
            await requested.Task.WaitAsync(_timeout);
            await WaitForScriptSentToChildAsync(h);
            await page.RemoveScriptToEvaluateOnNewDocumentAsync(script.Identifier);
        }
        finally
        {
            release.Set();
        }

        // Once for the main frame and once for the iframe.
        var deadline = DateTime.UtcNow + _timeout;
        while (RemovalSessions().Count < 2 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        // The removal does not wait for the frame tree, so this can finish after it.
        Assert.That(await released.Task.WaitAsync(_timeout), Is.True);
        Assert.That(
            RemovalSessions(),
            Is.EquivalentTo(new[] { tab.Page.SessionId, "session-child" })
        );

        List<string> RemovalSessions() =>
            h.Transport.SessionsOf("Page.removeScriptToEvaluateOnNewDocument");
    }

    [Test]
    public async Task ShouldRemoveAScriptFromAFrameThatStayedUnknown()
    {
        await using var h = await UnloadedTabsTests.Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var script = await page.EvaluateExpressionOnNewDocumentAsync("1");

        // The iframe fails to initialize, so its frame stays unknown.
        h.Transport.ErrorFor = method => method == "Page.getFrameTree" ? "failed" : null;
        h.AttachChild(tab.Page.SessionId, "child", "iframe");

        await WaitForScriptSentToChildAsync(h);

        await page.RemoveScriptToEvaluateOnNewDocumentAsync(script.Identifier);

        Assert.That(
            h.Transport.SessionsOf("Page.removeScriptToEvaluateOnNewDocument"),
            Is.EquivalentTo(new[] { tab.Page.SessionId, "session-child" })
        );
    }

    [Test]
    public async Task ShouldRegisterAScriptOnceInAFrameNestedInAnOutOfProcessFrame()
    {
        if (!PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("The test covers how CDP sessions are tracked.");
        }

        await Page.GoToAsync(TestConstants.EmptyPage);
        var frame = await FrameUtils.AttachFrameAsync(
            Page,
            "child",
            TestConstants.CrossProcessHttpPrefix + "/empty.html"
        );
        await FrameUtils.AttachFrameAsync(
            frame,
            "nested",
            TestConstants.CrossProcessHttpPrefix + "/empty.html"
        );

        var script = await Page.EvaluateExpressionOnNewDocumentAsync(
            "window.__count = (window.__count || 0) + 1"
        );
        await frame.GoToAsync(TestConstants.CrossProcessHttpPrefix + "/empty.html");
        Assert.That(await frame.EvaluateExpressionAsync<int>("window.__count"), Is.EqualTo(1));

        await Page.RemoveScriptToEvaluateOnNewDocumentAsync(script.Identifier);
        await frame.GoToAsync(TestConstants.CrossProcessHttpPrefix + "/empty.html");
        Assert.That(
            await frame.EvaluateExpressionAsync<string>("typeof window.__count"),
            Is.EqualTo("undefined")
        );
    }

    [Test]
    public async Task ShouldAddAScriptToAFrameThatMovesOutOfProcessAgain()
    {
        if (!PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("The test covers how CDP sessions are tracked.");
        }

        await Page.GoToAsync(TestConstants.EmptyPage);
        await Page.EvaluateExpressionOnNewDocumentAsync("window.__preload = 1");
        var frame = await FrameUtils.AttachFrameAsync(
            Page,
            "child",
            TestConstants.CrossProcessHttpPrefix + "/empty.html"
        );

        // The parent navigates the frame, so the navigation survives the change of process.
        await NavigateChildAsync(TestConstants.EmptyPage);
        await NavigateChildAsync(TestConstants.CrossProcessHttpPrefix + "/empty.html");

        Assert.That(await frame.EvaluateExpressionAsync<int>("window.__preload"), Is.EqualTo(1));
    }

    [Test]
    public async Task ShouldSendAScriptOnceToASessionWhileItsRegistrationIsPending()
    {
        if (!PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("The test covers how CDP sessions are tracked.");
        }

        var session = (CDPSession)await Page.CreateCDPSessionAsync();
        var script = new CdpPreloadScript(((CdpFrame)Page.MainFrame).CdpCDPSession, "main", "1");

        var first = script.AddToSessionAsync(session);
        var second = script.AddToSessionAsync(session);

        Assert.That(second, Is.SameAs(first));
        Assert.That(script.GetIdForSession(session), Is.SameAs(first));
        Assert.That(await first, Is.Not.Empty);
    }

    [Test]
    public async Task ShouldNotSendAScriptThatWasRemoved()
    {
        if (!PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("The test covers how CDP sessions are tracked.");
        }

        var session = (CDPSession)await Page.CreateCDPSessionAsync();
        var script = new CdpPreloadScript(((CdpFrame)Page.MainFrame).CdpCDPSession, "main", "1");

        script.MarkRemoved();

        Assert.That(await script.AddToSessionAsync(session), Is.Null);
        Assert.That(script.GetIdForSession(session), Is.Null);
    }

    [Test]
    public async Task ShouldSendANewScriptToAFrameThatIsNotKnownYet()
    {
        await using var h = await UnloadedTabsTests.Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();

        // Holds the frame tree of the iframe, so its frame stays unknown.
        using var release = new ManualResetEventSlim();
        var requested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var timedOut = false;
        h.Transport.FrameFor = sessionId =>
        {
            if (sessionId != "session-child")
            {
                return null;
            }

            requested.TrySetResult();
            timedOut = !release.Wait(_timeout);
            return ChildFrameJson("child");
        };
        h.AttachChild(tab.Page.SessionId, "child", "iframe");

        try
        {
            await requested.Task.WaitAsync(_timeout);
            await page.EvaluateExpressionOnNewDocumentAsync("1").WaitAsync(_timeout);

            Assert.That(
                h.Transport.SessionsOf("Page.addScriptToEvaluateOnNewDocument"),
                Does.Contain("session-child")
            );

            // Otherwise the frame tree was received before the assertion.
            Assert.That(timedOut, Is.False);
        }
        finally
        {
            release.Set();
        }
    }

    [Test]
    public async Task ShouldUseTheTargetSessionWhenTheTargetAttachesWhileTheFrameIsAdded()
    {
        using var loggerFactory = new HookLoggerFactory();
        await using var h = await UnloadedTabsTests.Harness.CreateAsync(
            loggerFactory: loggerFactory
        );
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();

        // Holds the frame tree of another iframe, so the events wait and are then handled off
        // the thread of the connection.
        using var releaseEvents = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var requested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        h.Transport.FrameFor = sessionId =>
        {
            if (sessionId == "session-held")
            {
                requested.TrySetResult();
                releaseEvents.Wait(_timeout);
                return ChildFrameJson("held");
            }

            if (sessionId != "session-child")
            {
                return null;
            }

            release.Wait(_timeout);
            return ChildFrameJson("child");
        };

        var attached = new TaskCompletionSource<IFrame>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        page.FrameAttached += (_, e) =>
        {
            if (((CdpFrame)e.Frame).Id == "child")
            {
                attached.TrySetResult(e.Frame);
                return;
            }

            // A frame creates its logger after its session is chosen and before it is added.
            // The next frame is the child.
            loggerFactory.OnCreateLogger = category =>
            {
                if (category != typeof(Frame).FullName)
                {
                    return;
                }

                loggerFactory.OnCreateLogger = null;
                h.AttachChild(tab.Page.SessionId, "child", "iframe");
                SpinWait.SpinUntil(
                    () => h.Transport.SessionsOf("Page.enable").Contains("session-child"),
                    _timeout
                );
            };
        };

        try
        {
            h.AttachChild(tab.Page.SessionId, "held", "iframe");
            await requested.Task.WaitAsync(_timeout);
            h.Transport.EmitEvent(
                "Page.frameAttached",
                new { frameId = "child", parentFrameId = "main-frame" },
                tab.Page.SessionId
            );
            releaseEvents.Set();
            var frame = (CdpFrame)await attached.Task.WaitAsync(_timeout);

            Assert.That(frame.Client.Id, Is.EqualTo("session-child"));
        }
        finally
        {
            releaseEvents.Set();
            release.Set();
        }
    }

    // The frame tree is requested before the script is sent, so its request is not enough.
    private static async Task WaitForScriptSentToChildAsync(UnloadedTabsTests.Harness h)
    {
        var deadline = DateTime.UtcNow + _timeout;
        while (!IsSent() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        Assert.That(IsSent(), Is.True);

        bool IsSent() =>
            h
                .Transport.SessionsOf("Page.addScriptToEvaluateOnNewDocument")
                .Contains("session-child");
    }

    private static string ChildFrameJson(string id) =>
        UnloadedTabsTests
            .MockTransport.FrameJson("loader-2", "https://example.com/child")
            .Replace("\"main-frame\"", $"\"{id}\",\"parentId\":\"main-frame\"");

    private static async Task<int> CallExposedFunctionAsync(IFrame frame)
    {
        // The CDP binding is added after the frame has loaded.
        await frame.WaitForFunctionAsync(
            "() => window.puppeteer_exposed !== undefined",
            new WaitForFunctionOptions { Timeout = 5000 }
        );
        return await frame.EvaluateFunctionAsync<int>(
            "async () => window.__preload + await window.exposed()"
        );
    }

    private Task NavigateChildAsync(string url) =>
        Page.EvaluateFunctionAsync(
            @"url => new Promise(resolve => {
                const frame = document.getElementById('child');
                frame.onload = () => resolve();
                frame.src = url;
            })",
            url
        );

    private async Task<IFrame[]> WaitForChildFramesAsync(int count = FrameCount)
    {
        IFrame[] frames = [];

        for (var i = 0; i < 100; i++)
        {
            frames = Page.Frames.Where(frame => frame != Page.MainFrame).ToArray();

            if (
                frames.Length == count
                && frames.All(frame => frame.Url.StartsWith(TestConstants.CrossProcessHttpPrefix))
            )
            {
                break;
            }

            await Task.Delay(50);
        }

        Assert.That(frames, Has.Length.EqualTo(count));
        return frames;
    }

    private sealed class HookLoggerFactory : ILoggerFactory
    {
        public Action<string> OnCreateLogger { get; set; }

        public ILogger CreateLogger(string categoryName)
        {
            OnCreateLogger?.Invoke(categoryName);
            return NullLogger.Instance;
        }

        public void AddProvider(ILoggerProvider provider) { }

        public void Dispose() { }
    }
}
