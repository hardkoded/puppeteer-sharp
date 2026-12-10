using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;

namespace PuppeteerSharp.Tests.CdpScreenRecordingTests;

/// <summary>
/// Mirrors upstream's <c>MockCDPSession</c> in <c>cdp/ScreenRecording.test.ts</c>.
/// </summary>
internal sealed class MockCdpSession : CDPSession
{
    public List<(string Method, object Params)> Commands { get; } = [];

    public Func<string, object, Task<JsonElement?>> SendOverride { get; set; }

    public override bool Detached => false;

    internal override CDPSession ParentSession => null;

    public override Task<JsonElement?> SendAsync(
        string method,
        object args = null,
        bool waitForCallback = true,
        CommandOptions options = null
    )
    {
        if (SendOverride != null)
        {
            return SendOverride(method, args);
        }

        Commands.Add((method, args));
        return Task.FromResult<JsonElement?>(
            method switch
            {
                "Page.startScreenRecording" => JsonDocument
                    .Parse("""{"stream":"stream-1"}""")
                    .RootElement,
                "IO.read" => JsonDocument
                    .Parse("""{"data":"","base64Encoded":false,"eof":true}""")
                    .RootElement,
                _ => JsonDocument.Parse("{}").RootElement,
            }
        );
    }

    public override Task DetachAsync() => Task.CompletedTask;

    public override void Close(string closeReason) { }
}
