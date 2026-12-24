using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;

namespace PuppeteerSharp.Tests.CdpTests;

public class CdpPageChildSessionTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    [Test]
    public async Task ShouldAttachAChildSessionOnlyOnce()
    {
        await using var h = await UnloadedTabsTests.Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        var workerCreatedEvents = 0;
        page.WorkerCreated += (_, _) => workerCreatedEvents++;

        h.AttachChild(tab.Page.SessionId, "worker", "worker");
        await h.FlushAsync();
        Assert.That(workerCreatedEvents, Is.EqualTo(1));

        // `Ready` can race the walk over the existing targets, so both report the same session.
        ((CDPSession)page.Client).OnSessionReady(((CdpTarget)h.FindTarget("worker")).Session);

        Assert.That(workerCreatedEvents, Is.EqualTo(1));
        Assert.That(page.Workers, Has.Length.EqualTo(1));
    }

    [Test]
    public async Task ShouldMakeADuplicateAttachWaitForTheFirstOne()
    {
        await using var h = await UnloadedTabsTests.Harness.CreateAsync();
        var tab = h.AttachTab("main");
        await h.FlushAsync();
        var page = await h.FindTarget("page-main").PageAsync();
        using var release = new ManualResetEventSlim();
        var raised = new TaskCompletionSource<CDPSession>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        page.WorkerCreated += (_, e) =>
        {
            raised.TrySetResult(((CdpWebWorker)e.Worker).CdpCDPSession);
            release.Wait(_timeout);
        };

        var first = Task.Run(() => h.AttachChild(tab.Page.SessionId, "worker", "worker"));
        var session = await raised.Task.WaitAsync(_timeout);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var duplicate = Task.Run(() =>
        {
            started.SetResult();
            ((CDPSession)page.Client).OnSessionReady(session);
        });
        await started.Task.WaitAsync(_timeout);

        // The target manager resumes the target once `Ready` returns.
        await Task.Delay(200);
        Assert.That(duplicate.IsCompleted, Is.False);

        release.Set();
        await Task.WhenAll(first, duplicate).WaitAsync(_timeout);
    }
}
