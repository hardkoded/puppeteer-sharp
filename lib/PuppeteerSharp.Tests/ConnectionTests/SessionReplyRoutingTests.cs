using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;

namespace PuppeteerSharp.Tests.ConnectionTests;

// .NET-only: upstream has no test for this. It shares one id generator per connection.
public class SessionReplyRoutingTests
{
    [Test]
    public async Task ShouldGiveAReplyWithoutSessionIdOnlyToTheSessionThatSentTheCommand()
    {
        using var transport = new RecordingTransport();
        using var connection = Connection.CreateFromTransport(transport, new ConnectOptions());
        var live = await AttachAsync(transport, connection, "live-session");
        var gone = await AttachAsync(transport, connection, "gone-session");

        var outstanding = live.SendAsync("Runtime.evaluate");
        var late = gone.SendAsync("Runtime.releaseObject");

        Assert.That(transport.Sent, Is.Unique);

        transport.EmitMessage(
            $$$"""{"id":{{{transport.Sent[1]}}},"error":{"code":-32001,"message":"Session with given id not found."}}"""
        );
        Assert.ThrowsAsync<TargetClosedException>(() => late);
        Assert.That(outstanding.IsCompleted, Is.False);

        transport.EmitMessage($$$"""{"id":{{{transport.Sent[0]}}},"result":{"value":7}}""");
        var result = await outstanding;
        Assert.That(result!.Value.GetProperty("value").GetInt32(), Is.EqualTo(7));
    }

    private static async Task<CdpCDPSession> AttachAsync(
        RecordingTransport transport,
        Connection connection,
        string sessionId
    )
    {
        transport.EmitMessage(
            $$$"""{"method":"Target.attachedToTarget","params":{"sessionId":"{{{sessionId}}}","targetInfo":{"targetId":"{{{sessionId}}}","type":"page"},"waitingForDebugger":false}}"""
        );
        return await connection.GetSessionAsync(sessionId);
    }

    private sealed class RecordingTransport : TestConnectionTransport
    {
        public List<int> Sent { get; } = [];

        public override Task SendAsync(byte[] message)
        {
            using var document = JsonDocument.Parse(message);
            Sent.Add(document.RootElement.GetProperty("id").GetInt32());
            return Task.CompletedTask;
        }
    }
}
