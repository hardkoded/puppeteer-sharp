using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers.Json;
using PuppeteerSharp.Nunit;

#pragma warning disable CA2000 // The mock page holds no resources, and disposing the partial mock would run the real Dispose.

namespace PuppeteerSharp.Tests.CdpScreenRecordingTests;

public class CdpScreenRecordingTests
{
    private static Page CreateMockPage(MockCdpSession client)
    {
        var page = Substitute.ForPartsOf<Page>();
        page.Client.Returns(client);
        page.CreateScreenRecording(Arg.Any<RecordOptions>())
            .Returns(call => new CdpScreenRecording(
                page,
                call.Arg<RecordOptions>(),
                NullLogger.Instance
            ));
        return page;
    }

    [
        Test,
        PuppeteerTest(
            "cdp/ScreenRecording.test",
            "ScreenRecording",
            "should send captureArea when browserWindow is true"
        )
    ]
    public async Task ShouldSendCaptureAreaWhenBrowserWindowIsTrue()
    {
        var client = new MockCdpSession();
        var page = CreateMockPage(client);
        await using var recording = await page.RecordAsync(
            new RecordOptions { BrowserWindow = true, MaxWidth = 1280 }
        );

        Assert.That(client.Commands[0].Method, Is.EqualTo("Page.startScreenRecording"));
        var request = (PageStartScreenRecordingRequest)client.Commands[0].Params;
        Assert.That(request.Audio, Is.Null);
        Assert.That(request.MaxWidth, Is.EqualTo(1280));
        Assert.That(request.MaxHeight, Is.Null);
        Assert.That(request.FrameRate, Is.Null);
        Assert.That(request.CaptureArea, Is.EqualTo("browserWindow"));

        await recording.StopAsync();
    }

    [
        PuppeteerTest(
            "cdp/ScreenRecording.test",
            "ScreenRecording",
            "should not send captureArea when browserWindow is undefined"
        ),
        PuppeteerTest(
            "cdp/ScreenRecording.test",
            "ScreenRecording",
            "should not send captureArea when browserWindow is false"
        ),
        TestCase(null),
        TestCase(false)
    ]
    public async Task ShouldNotSendCaptureAreaWhenBrowserWindowIsUndefinedOrFalse(
        bool? browserWindow
    )
    {
        var client = new MockCdpSession();
        var page = CreateMockPage(client);
        await using var recording = await page.RecordAsync(
            new RecordOptions { BrowserWindow = browserWindow }
        );

        Assert.That(client.Commands[0].Method, Is.EqualTo("Page.startScreenRecording"));
        var json = JsonSerializer.Serialize(
            client.Commands[0].Params,
            JsonHelper.DefaultJsonSerializerSettings.Value
        );
        Assert.That(json, Does.Not.Contain("captureArea"));

        await recording.StopAsync();
    }

    [
        Test,
        PuppeteerTest(
            "cdp/ScreenRecording.test",
            "ScreenRecording",
            "should propagate the start error for browserWindow"
        )
    ]
    public void ShouldPropagateTheStartErrorForBrowserWindow()
    {
        var client = new MockCdpSession();
        var methods = new System.Collections.Generic.List<string>();
        client.SendOverride = (method, args) =>
        {
            methods.Add(method);
            if (method == "Page.startScreenRecording")
            {
                throw new PuppeteerException("Protocol error: Screen capture is not allowed");
            }

            return Task.FromResult<JsonElement?>(JsonDocument.Parse("{}").RootElement);
        };

        var page = CreateMockPage(client);
        var exception = Assert.ThrowsAsync<PuppeteerException>(() =>
            page.RecordAsync(new RecordOptions { BrowserWindow = true })
        );

        Assert.That(exception.Message, Is.EqualTo("Protocol error: Screen capture is not allowed"));

        // No recording was started, so nothing should be stopped or read.
        Assert.That(methods, Is.EqualTo(new[] { "Page.startScreenRecording" }));
    }
}
