#if !CDP_ONLY

using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NUnit.Framework;
using PuppeteerSharp.Bidi;

namespace PuppeteerSharp.Tests.BidiScreenRecordingTests;

public class BidiScreenRecordingTests
{
    [Test, Retry(2)]
    public async Task ShouldRejectBrowserWindowAsUnsupported()
    {
        var context = Substitute.For<IScreencastBrowsingContext>();
        context.Id.Returns("mock-id");

        // Upstream's MockBidiPage.record() starts the recording; here StartAsync is invoked directly.
        await using var recording = new BidiScreenRecording(
            null,
            context,
            new RecordOptions { BrowserWindow = true },
            NullLogger<ScreenRecording>.Instance
        );

        Assert.ThrowsAsync<NotSupportedException>(() => recording.StartAsync());
        // upstream: expect(context.commands).toEqual([])
        await context.DidNotReceiveWithAnyArgs().StartScreencastAsync(null);
        await context.DidNotReceiveWithAnyArgs().StopScreencastAsync(null);
    }
}

#endif
