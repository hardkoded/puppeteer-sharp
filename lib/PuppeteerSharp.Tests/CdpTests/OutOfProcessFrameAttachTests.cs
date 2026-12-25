using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

        var deadline = DateTime.UtcNow + _timeout;
        while (
            !h.Transport.SessionsOf("Page.getFrameTree").Contains("session-child")
            && DateTime.UtcNow < deadline
        )
        {
            await Task.Delay(20);
        }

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

    private Task NavigateChildAsync(string url) =>
        Page.EvaluateFunctionAsync(
            @"url => new Promise(resolve => {
                const frame = document.getElementById('child');
                frame.onload = () => resolve();
                frame.src = url;
            })",
            url
        );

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

    private async Task<IFrame[]> WaitForChildFramesAsync()
    {
        IFrame[] frames = [];

        for (var i = 0; i < 100; i++)
        {
            frames = Page.Frames.Where(frame => frame != Page.MainFrame).ToArray();

            if (
                frames.Length == FrameCount
                && frames.All(frame => frame.Url.StartsWith(TestConstants.CrossProcessHttpPrefix))
            )
            {
                break;
            }

            await Task.Delay(50);
        }

        Assert.That(frames, Has.Length.EqualTo(FrameCount));
        return frames;
    }
}
