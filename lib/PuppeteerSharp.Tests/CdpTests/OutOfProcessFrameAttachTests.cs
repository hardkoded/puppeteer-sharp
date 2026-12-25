using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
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
        var released = false;
        h.Transport.FrameFor = sessionId =>
        {
            if (sessionId != "session-child")
            {
                return null;
            }

            requested.TrySetResult();
            released = release.Wait(_timeout);
            return UnloadedTabsTests
                .MockTransport.FrameJson("loader-2", "https://example.com/child")
                .Replace("\"main-frame\"", "\"child\",\"parentId\":\"main-frame\"");
        };
        h.AttachChild(tab.Page.SessionId, "child", "iframe");

        try
        {
            // The script has been sent to the iframe once its frame tree is requested.
            await requested.Task.WaitAsync(_timeout);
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

        Assert.That(released, Is.True);
        Assert.That(
            RemovalSessions(),
            Is.EquivalentTo(new[] { tab.Page.SessionId, "session-child" })
        );

        List<string> RemovalSessions() =>
            h.Transport.SessionsOf("Page.removeScriptToEvaluateOnNewDocument");
    }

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
}
