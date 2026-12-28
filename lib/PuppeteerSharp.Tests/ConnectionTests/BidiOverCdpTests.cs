using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using PuppeteerSharp.Bidi;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;
using WebDriverBiDi;
using WebDriverBiDi.Session;

namespace PuppeteerSharp.Tests.ConnectionTests;

public class BidiOverCdpTests
{
    [
        Test,
        PuppeteerTest(
            "BidiOverCdp.test",
            "connectBidiOverCdp",
            "closes BidiServer and BiDi connection if CDP disconnects during startup"
        )
    ]
    public async Task ShouldCloseTheBidiConnectionIfCdpDisconnectsDuringStartup()
    {
        using var cdpTransport = new TestCdpTransport { CloseAfterMapperStarts = true };

        var transport = await CreateBidiOverCdpTransportAsync(cdpTransport);
        await using var connection = TestConnectionTransport.CreateBidiConnection(transport);
        await connection.StartAsync("bidi-over-cdp://local");

        Assert.That(transport.IsClosed, Is.True);
        Assert.That(connection.IsClosed, Is.True);
        Assert.ThrowsAsync<WebDriverBiDiConnectionException>(() =>
            connection.Session.StatusAsync(new StatusCommandParameters())
        );
    }

    [
        Test,
        PuppeteerTest(
            "BidiOverCdp.test",
            "connectBidiOverCdp",
            "delivers queued bidiResponse messages before closing on CDP disconnect"
        )
    ]
    public async Task ShouldDeliverQueuedBidiResponseMessagesBeforeClosingOnCdpDisconnect()
    {
        using var cdpTransport = new TestCdpTransport();
        var transport = await CreateBidiOverCdpTransportAsync(cdpTransport);
        await using var connection = TestConnectionTransport.CreateBidiConnection(transport);

        var events = new ConcurrentQueue<string>();
        var closed = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        connection.Log.OnEntryAdded.AddObserver(_ => events.Enqueue("log.entryAdded"));
        await connection.StartAsync("bidi-over-cdp://local");
        connection.Closed += (_, _) =>
        {
            events.Enqueue("closed");
            closed.TrySetResult(true);
        };

        // Emit a BiDi event and disconnect CDP in the same tick.
        cdpTransport.EmitBidiMessage(
            JsonSerializer.Serialize(
                new
                {
                    type = "event",
                    method = "log.entryAdded",
                    @params = new
                    {
                        type = "console",
                        level = "info",
                        source = new { realm = "realm" },
                        text = "text",
                        timestamp = 0,
                        method = "log",
                        args = Array.Empty<object>(),
                    },
                }
            )
        );
        cdpTransport.Close();

        await closed.Task.WithTimeout(5_000);
        Assert.That(events, Is.EqualTo(new[] { "log.entryAdded", "closed" }));
    }

    [
        Test,
        PuppeteerTest(
            "BidiOverCdp.test",
            "connectBidiOverCdp",
            "handles already-closed CDP connection without starting BidiServer"
        )
    ]
    public async Task ShouldHandleAnAlreadyClosedCdpConnectionWithoutStartingTheMapper()
    {
        using var cdpTransport = new TestCdpTransport();
        using var cdpConnection = await CreateCdpConnectionAsync(cdpTransport);
        cdpTransport.Close();

        var transport = await BidiOverCdpTransport.CreateAsync(
            cdpConnection,
            NullLoggerFactory.Instance
        );
        await using var connection = TestConnectionTransport.CreateBidiConnection(transport);
        await connection.StartAsync("bidi-over-cdp://local");

        Assert.That(cdpTransport.SentMethods, Is.Empty);
        Assert.That(connection.IsClosed, Is.True);
        Assert.That(CountDisconnectedListeners(cdpConnection), Is.Zero);

        // The transport owns the CDP connection, so disposing it releases the connection.
        transport.Dispose();
        Assert.That(cdpTransport.IsDisposed, Is.True);
    }

    [
        Test,
        PuppeteerTest(
            "BidiOverCdp.test",
            "connectBidiOverCdp",
            "removes the CDP disconnect listener when createAndStart fails"
        )
    ]
    public async Task ShouldNotKeepACdpDisconnectListenerWhenTheMapperFailsToStart()
    {
        using var cdpTransport = new TestCdpTransport { FailMapperStart = true };
        using var cdpConnection = await CreateCdpConnectionAsync(cdpTransport);

        var exception = Assert.CatchAsync<PuppeteerException>(() =>
            BidiOverCdpTransport.CreateAsync(cdpConnection, NullLoggerFactory.Instance)
        );

        Assert.That(exception!.Message, Does.Contain("startup failed"));
        Assert.That(cdpTransport.SentMethods, Does.Contain("Target.closeTarget"));
        Assert.That(cdpConnection.IsClosed, Is.True);
        Assert.That(CountDisconnectedListeners(cdpConnection), Is.Zero);
    }

    [
        Test,
        PuppeteerTest("PuppeteerSharp", "connectBidiOverCdp", "adds the debug binding only to log")
    ]
    public async Task ShouldAddTheDebugBindingOnlyWhenMapperMessagesAreLogged()
    {
        using var cdpTransport = new TestCdpTransport();
        using var transport = await CreateBidiOverCdpTransportAsync(cdpTransport);

        Assert.That(cdpTransport.Bindings, Is.EqualTo(new[] { "sendBidiResponse" }));
    }

    private static Task<Connection> CreateCdpConnectionAsync(TestCdpTransport cdpTransport) =>
        Connection.Create(
            "ws://127.0.0.1",
            new ConnectOptions
            {
                TransportFactory = (_, _, _) => Task.FromResult<IConnectionTransport>(cdpTransport),
            },
            NullLoggerFactory.Instance
        );

    private static int CountDisconnectedListeners(Connection connection) =>
        (
            (Delegate)
                typeof(Connection)
                    .GetField(
                        nameof(Connection.Disconnected),
                        BindingFlags.Instance | BindingFlags.NonPublic
                    )!
                    .GetValue(connection)
        )
            ?.GetInvocationList()
            .Length ?? 0;

    private static Task<BidiOverCdpTransport> CreateBidiOverCdpTransportAsync(
        TestCdpTransport cdpTransport
    ) =>
        BidiOverCdpTransport.CreateAsync(
            "ws://127.0.0.1",
            new ConnectOptions
            {
                TransportFactory = (_, _, _) => Task.FromResult<IConnectionTransport>(cdpTransport),
            },
            NullLoggerFactory.Instance
        );

    /// <summary>
    /// A CDP endpoint which answers the commands needed to start the BiDi mapper.
    /// </summary>
    private sealed class TestCdpTransport : TestConnectionTransport
    {
        private const string MapperSessionId = "mapper-session";
        private const string MapperTargetId = "mapper-target";

        public bool CloseAfterMapperStarts { get; init; }

        public bool FailMapperStart { get; init; }

        public ConcurrentQueue<string> SentMethods { get; } = new();

        public ConcurrentQueue<string> Bindings { get; } = new();

        public void EmitBidiMessage(string message) =>
            Emit(
                new
                {
                    sessionId = MapperSessionId,
                    method = "Runtime.bindingCalled",
                    @params = new { name = "sendBidiResponse", payload = message },
                }
            );

        public override Task SendAsync(byte[] message)
        {
            using var request = JsonDocument.Parse(Encoding.UTF8.GetString(message));
            var root = request.RootElement;
            var id = root.GetProperty("id").GetInt32();
            var method = root.GetProperty("method").GetString();
            SentMethods.Enqueue(method);

            if (method == "Runtime.addBinding")
            {
                Bindings.Enqueue(root.GetProperty("params").GetProperty("name").GetString());
            }

            if (root.TryGetProperty("sessionId", out var sessionId))
            {
                var startsMapper =
                    method == "Runtime.evaluate"
                    && root.GetProperty("params")
                        .GetProperty("expression")
                        .GetString()!
                        .StartsWith("window.runMapperInstance", StringComparison.Ordinal);

                if (startsMapper && FailMapperStart)
                {
                    Emit(
                        new
                        {
                            id,
                            sessionId = sessionId.GetString(),
                            error = new { message = "startup failed" },
                        }
                    );
                    return Task.CompletedTask;
                }

                Emit(
                    new
                    {
                        id,
                        sessionId = sessionId.GetString(),
                        result = new { },
                    }
                );

                if (startsMapper && CloseAfterMapperStarts)
                {
                    Close();
                }

                return Task.CompletedTask;
            }

            if (method == "Target.attachToTarget")
            {
                Emit(
                    new
                    {
                        method = "Target.attachedToTarget",
                        @params = new
                        {
                            sessionId = MapperSessionId,
                            targetInfo = new { type = "page", targetId = MapperTargetId },
                        },
                    }
                );
                Emit(new { id, result = new { sessionId = MapperSessionId } });
            }
            else
            {
                Emit(new { id, result = new { targetId = MapperTargetId } });
            }

            return Task.CompletedTask;
        }

        private void Emit(object message) => EmitMessage(JsonSerializer.Serialize(message));
    }
}
