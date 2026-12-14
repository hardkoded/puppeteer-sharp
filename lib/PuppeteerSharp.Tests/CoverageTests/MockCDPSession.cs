using System;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PuppeteerSharp.Cdp.Messaging;

namespace PuppeteerSharp.Tests.CoverageTests;

/// <summary>
/// Mirrors upstream's <c>MockCDPSession</c> in <c>cdp/Coverage.test.ts</c>.
/// </summary>
internal sealed class MockCDPSession : CDPSession
{
    public Func<string, object, Task<object>> OnSend { get; set; }

    public override bool Detached => false;

    public override ILoggerFactory LoggerFactory => NullLoggerFactory.Instance;

    internal override CDPSession ParentSession => null;

    public override async Task<JsonElement?> SendAsync(
        string method,
        object args = null,
        bool waitForCallback = true,
        CommandOptions options = null
    )
    {
        var result = OnSend != null ? await OnSend(method, args).ConfigureAwait(false) : new { };
        return JsonSerializer.SerializeToElement(result ?? new { });
    }

    public override Task DetachAsync() => Task.CompletedTask;

    public override void Close(string closeReason) { }

    /// <summary>
    /// The port has a single <c>MessageReceived</c> event instead of one emitter per method,
    /// so this counts every subscriber.
    /// </summary>
    public int ListenerCount()
    {
        var field = typeof(CDPSession).GetField(
            "_messageReceived",
            BindingFlags.Instance | BindingFlags.NonPublic
        );
        var handler = (Delegate)field.GetValue(this);
        return handler?.GetInvocationList().Length ?? 0;
    }

    public void Emit(string method, object data) =>
        OnMessageReceived(
            new MessageEventArgs
            {
                MessageID = method,
                MessageData = JsonSerializer.SerializeToElement(data),
            }
        );
}
