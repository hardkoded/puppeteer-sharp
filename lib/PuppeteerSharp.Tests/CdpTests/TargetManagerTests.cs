using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

#pragma warning disable CA2000 // The connection and the target manager use a mock transport and hold no resources.

namespace PuppeteerSharp.Tests.CdpTests;

public class TargetManagerTests
{
    private const string SessionId = "session-1";
    private const string Method = "Network.emulateNetworkConditionsByRule";

    private const string BlockListParams = """
        {
            "offline": true,
            "matchedNetworkConditions": [
                {
                    "urlPattern": "*://blocked.example/*",
                    "offline": true,
                    "latency": 0,
                    "downloadThroughput": -1,
                    "uploadThroughput": -1
                }
            ],
            "blockP2P": true
        }
        """;

    private const string AllowListParams = """
        {
            "matchedNetworkConditions": [
                {
                    "urlPattern": "*://allowed.example/*",
                    "offline": false,
                    "latency": 0,
                    "downloadThroughput": -1,
                    "uploadThroughput": -1
                },
                {
                    "urlPattern": "",
                    "offline": true,
                    "latency": 0,
                    "downloadThroughput": -1,
                    "uploadThroughput": -1
                }
            ],
            "blockP2P": true
        }
        """;

    [
        Test,
        PuppeteerTest(
            "cdp/TargetManager.test",
            "TargetManager network restrictions",
            "sends blockP2P: true when a blocklist is configured"
        )
    ]
    public async Task ShouldSendBlockP2PWhenABlocklistIsConfigured()
    {
        var (_, transport) = await CreateTargetManagerAsync(blockList: ["*://blocked.example/*"]);

        Assert.That(transport.SessionCommands, Has.Count.EqualTo(1));
        AssertCommand(transport.SessionCommands[0], BlockListParams);
    }

    [
        Test,
        PuppeteerTest(
            "cdp/TargetManager.test",
            "TargetManager network restrictions",
            "sends blockP2P: true when an allowlist is configured"
        )
    ]
    public async Task ShouldSendBlockP2PWhenAnAllowlistIsConfigured()
    {
        var (_, transport) = await CreateTargetManagerAsync(allowList: ["*://allowed.example/*"]);

        Assert.That(transport.SessionCommands, Has.Count.EqualTo(1));
        AssertCommand(transport.SessionCommands[0], AllowListParams);
    }

    [
        Test,
        PuppeteerTest(
            "cdp/TargetManager.test",
            "TargetManager network restrictions",
            "toggles blockP2P via setNetworkConditions"
        )
    ]
    public async Task ShouldToggleBlockP2PViaSetNetworkConditions()
    {
        var (targetManager, transport) = await CreateTargetManagerAsync();

        Assert.That(transport.SessionCommands, Is.Empty);

        await targetManager.SetNetworkConditionsAsync(
            new NetworkRestrictions { BlockList = ["*://blocked.example/*"] }
        );
        AssertCommand(transport.SessionCommands.Last(), BlockListParams);

        await targetManager.SetNetworkConditionsAsync(
            new NetworkRestrictions { Allowlist = ["*://allowed.example/*"] }
        );
        AssertCommand(transport.SessionCommands.Last(), AllowListParams);

        await targetManager.SetNetworkConditionsAsync(null);
        AssertCommand(
            transport.SessionCommands.Last(),
            """{"offline": false, "matchedNetworkConditions": [], "blockP2P": false}"""
        );
    }

    private static void AssertCommand((string Method, string Params) command, string expected)
    {
        Assert.That(command.Method, Is.EqualTo(Method));
        Assert.That(
            JsonNode.DeepEquals(JsonNode.Parse(command.Params), JsonNode.Parse(expected)),
            Is.True,
            command.Params
        );
    }

    private static async Task<(
        ChromeTargetManager TargetManager,
        MockTransport Transport
    )> CreateTargetManagerAsync(string[] blockList = null, string[] allowList = null)
    {
        var transport = new MockTransport();
        var connection = Connection.CreateFromTransport(
            transport,
            new ConnectOptions(),
            TestConstants.LoggerFactory
        );
        var targetManager = new ChromeTargetManager(
            connection,
            (_, _, _) => null,
            null,
            blockList,
            allowList
        );

        // A manually attached session only gets the network conditions, so no target is needed.
        await connection.CreateSessionAsync(new TargetInfo { TargetId = "target-1" }, false);

        return (targetManager, transport);
    }

    /// <summary>
    /// Records the commands sent to the session and replies to every command.
    /// </summary>
    private sealed class MockTransport : IConnectionTransport
    {
#pragma warning disable CS0067 // The mock never closes.
        public event EventHandler<TransportClosedEventArgs> Closed;
#pragma warning restore CS0067

        public event EventHandler<MessageReceivedEventArgs> MessageReceived;

        public List<(string Method, string Params)> SessionCommands { get; } = [];

        public bool IsClosed => false;

        public void StopReading()
        {
        }

        public Task SendAsync(byte[] message)
        {
            using var doc = JsonDocument.Parse(message);
            var id = doc.RootElement.GetProperty("id").GetInt32();
            var method = doc.RootElement.GetProperty("method").GetString();
            var reply = new JsonObject { ["id"] = id, ["result"] = new JsonObject() };

            if (doc.RootElement.TryGetProperty("sessionId", out var sessionId))
            {
                SessionCommands.Add((method, doc.RootElement.GetProperty("params").GetRawText()));
                reply["sessionId"] = sessionId.GetString();
            }
            else if (method == "Target.attachToTarget")
            {
                Receive(
                    new JsonObject
                    {
                        ["method"] = "Target.attachedToTarget",
                        ["params"] = new JsonObject
                        {
                            ["sessionId"] = SessionId,
                            ["targetInfo"] = new JsonObject
                            {
                                ["targetId"] = "target-1",
                                ["type"] = "page",
                                ["title"] = string.Empty,
                                ["url"] = "https://example.com/",
                                ["attached"] = true,
                                ["canAccessOpener"] = false,
                            },
                            ["waitingForDebugger"] = false,
                        },
                    }
                );
                reply["result"] = new JsonObject { ["sessionId"] = SessionId };
            }

            Receive(reply);

            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }

        private void Receive(JsonObject message) =>
            MessageReceived?.Invoke(
                this,
                new MessageReceivedEventArgs(Encoding.UTF8.GetBytes(message.ToJsonString()))
            );
    }
}
