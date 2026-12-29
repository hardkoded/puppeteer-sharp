using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Bidi;
using WebDriverBiDi.Chromium.Cdp;

namespace PuppeteerSharp.Tests.ConnectionTests;

public class BidiConnectionCdpTests
{
    [Test]
    public async Task ShouldSendTheCdpArguments()
    {
        using var transport = new RespondingTransport("{}");
        await using var connection = TestConnectionTransport.CreateBidiConnection(transport);
        await connection.StartAsync("ws://test");

        var parameters = new SendCommandCommandParameters("DOM.getDocument")
        {
            SessionId = "session-1",
        };
        parameters.CdpParameters["depth"] = BidiCdpSession.ParseCdpJson(
            Encoding.UTF8.GetBytes("18446744073709551615")
        );
        await connection.Cdp.SendCommandAsync(parameters);

        using var sent = JsonDocument.Parse(transport.LastMessage);
        using var expected = JsonDocument.Parse(
            """
            {"method":"DOM.getDocument","params":{"depth":18446744073709551615},"session":"session-1"}
            """
        );
        Assert.That(
            sent.RootElement.GetProperty("method").GetString(),
            Is.EqualTo("goog:cdp.sendCommand")
        );
        Assert.That(
            JsonElement.DeepEquals(sent.RootElement.GetProperty("params"), expected.RootElement),
            Is.True,
            transport.LastMessage
        );
    }

    [Test]
    public async Task ShouldKeepTheTextOfTheCdpResult()
    {
        // A full DOM tree can be deeper than the default limit of System.Text.Json, which is 64.
        const int depth = 200;
        var nested =
            string.Concat(Enumerable.Repeat("[", depth))
            + string.Concat(Enumerable.Repeat("]", depth));
        var json = $"{{\"large\":18446744073709551615,\"nested\":{nested}}}";

        using var transport = new RespondingTransport(json);
        await using var connection = TestConnectionTransport.CreateBidiConnection(transport);
        await connection.StartAsync("ws://test");

        var result = await connection.Cdp.SendCommandAsync(
            new SendCommandCommandParameters("DOM.getDocument")
        );

        Assert.That(BidiCdpSession.ParseCdpJson(result.ResultJson).GetRawText(), Is.EqualTo(json));
    }

    private sealed class RespondingTransport(string cdpResult) : TestConnectionTransport
    {
        public string LastMessage { get; private set; }

        public override Task SendAsync(byte[] message)
        {
            LastMessage = Encoding.UTF8.GetString(message);
            using var document = JsonDocument.Parse(message);
            var id = document.RootElement.GetProperty("id").GetInt64();
            EmitMessage(
                $"{{\"type\":\"success\",\"id\":{id},\"result\":{{\"result\":{cdpResult}}}}}"
            );
            return Task.CompletedTask;
        }
    }
}
