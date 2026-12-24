using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;

namespace PuppeteerSharp.Tests.CdpTests;

public class CdpPageChildSessionTests
{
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
}
