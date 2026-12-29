// * MIT License
//  *
//  * Copyright (c) Darío Kondratiuk
//  *
//  * Permission is hereby granted, free of charge, to any person obtaining a copy
//  * of this software and associated documentation files (the "Software"), to deal
//  * in the Software without restriction, including without limitation the rights
//  * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
//  * copies of the Software, and to permit persons to whom the Software is
//  * furnished to do so, subject to the following conditions:
//  *
//  * The above copyright notice and this permission notice shall be included in all
//  * copies or substantial portions of the Software.
//  *
//  * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
//  * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
//  * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
//  * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
//  * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
//  * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
//  * SOFTWARE.

#if !CDP_ONLY

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers.Json;
using WebDriverBiDi;
using WebDriverBiDi.Chromium.Cdp;

namespace PuppeteerSharp.Bidi;

/// <inheritdoc />
public class BidiCdpSession : CDPSession
{
    private const string CdpNotSupportedMessage =
        "CDP support is required for this feature. The current browser does not support CDP.";

    // I don't like the idea of having this static field. But this is the original implementation.
    private static readonly ConcurrentDictionary<string, BidiCdpSession> _sessions = new();

    private readonly object _sessionIdLock = new();
    private Task<string> _sessionIdTask;
    private string _sessionId = string.Empty;
    private volatile bool _detached;

    internal BidiCdpSession(BidiFrame bidiFrame, ILoggerFactory loggerFactory)
    {
        Frame = bidiFrame;
        LoggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
    }

    /// <inheritdoc />
    public override ILoggerFactory LoggerFactory { get; }

    /// <inheritdoc />
    public override bool Detached => _detached;

    /// <inheritdoc />
    public override string Id => Volatile.Read(ref _sessionId);

    internal static IEnumerable<BidiCdpSession> Sessions => _sessions.Values;

    internal override CDPSession ParentSession => null;

    internal BidiFrame Frame { get; set; }

    private bool CdpSupported => Frame.BidiPage.BidiBrowser.CdpConnection != null;

    /// <inheritdoc />
    public override async Task<JsonElement?> SendAsync(
        string method,
        object args = null,
        bool waitForCallback = true,
        CommandOptions options = null
    )
    {
        if (!CdpSupported)
        {
            throw new PuppeteerException(CdpNotSupportedMessage);
        }

        if (Detached)
        {
            throw new TargetClosedException(
                $"Protocol error ({method}): Session closed. Most likely the page has been closed.",
                CloseReason
            );
        }

        var task = SendCommandAsync(method, args, options);

        if (!waitForCallback)
        {
            _ = task.ContinueWith(
                t => _ = t.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            return null;
        }

        return await task.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task DetachAsync()
    {
        if (
            !CdpSupported
            || Frame.BidiPage.BidiBrowser.BrowserCore.Session.Driver.IsClosed
            || Detached
        )
        {
            return;
        }

        try
        {
            var sessionId = await GetSessionIdAsync().ConfigureAwait(false);
            await Frame
                .Client.SendAsync(
                    "Target.detachFromTarget",
                    new TargetDetachFromTargetRequest { SessionId = sessionId }
                )
                .ConfigureAwait(false);
        }
        finally
        {
            OnClose();
        }
    }

    /// <inheritdoc />
    public override void Close(string reason = null)
    {
        CloseReason = reason;
        OnClose();
    }

    internal static bool TryGetSession(string sessionId, out BidiCdpSession session) =>
        _sessions.TryGetValue(sessionId, out session);

    /// <summary>
    /// Parses JSON sent or received as CDP. The default depth limit of 64 is too low for a full DOM
    /// tree, so this uses the limit of the BiDi transport.
    /// </summary>
    internal static JsonElement ParseCdpJson(ReadOnlyMemory<byte> json) =>
        JsonElement.Parse(json.Span, new JsonDocumentOptions { MaxDepth = 512 });

    internal void OnClose()
    {
        bool wasDetached;
        lock (_sessionIdLock)
        {
            wasDetached = _detached;
            _detached = true;
            _sessions.TryRemove(_sessionId, out _);
        }

        // Tracing waits for this event if its target closes before the trace is delivered.
        if (!wasDetached)
        {
            OnDisconnected();
        }
    }

    internal void Emit(string method, JsonElement parameters) =>
        OnMessageReceived(new MessageEventArgs { MessageID = method, MessageData = parameters });

    private Task<string> GetSessionIdAsync()
    {
        lock (_sessionIdLock)
        {
            // A failed request is not cached, so the next command asks again.
            if (_sessionIdTask is null || _sessionIdTask.IsFaulted || _sessionIdTask.IsCanceled)
            {
                _sessionIdTask = RequestSessionIdAsync();
            }

            return _sessionIdTask;
        }
    }

    private async Task<string> RequestSessionIdAsync()
    {
        var result = await Frame
            .BidiPage.BidiBrowser.Driver.Cdp.GetSessionAsync(
                new GetSessionCommandParameters(Frame.Id)
            )
            .ConfigureAwait(false);
        lock (_sessionIdLock)
        {
            Volatile.Write(ref _sessionId, result.SessionId);

            // The session can be closed, or its frame detached, while the request is pending.
            if (_detached || Frame.Detached)
            {
                _detached = true;
            }
            else
            {
                _sessions[result.SessionId] = this;
            }
        }

        return result.SessionId;
    }

    private async Task<JsonElement?> SendCommandAsync(
        string method,
        object args,
        CommandOptions options
    )
    {
        try
        {
            var sessionId = await GetSessionIdAsync().ConfigureAwait(false);
            var parameters = new SendCommandCommandParameters(method) { SessionId = sessionId };
            if (args != null)
            {
                var json = ParseCdpJson(JsonHelper.SerializeToUtf8Bytes(args));
                foreach (var property in json.EnumerateObject())
                {
                    parameters.CdpParameters[property.Name] = property.Value;
                }
            }

            var result = await Frame
                .BidiPage.BidiBrowser.Driver.Cdp.SendCommandAsync(
                    parameters,
                    options?.Timeout > 0 ? TimeSpan.FromMilliseconds(options.Timeout) : null
                )
                .ConfigureAwait(false);
            return ParseCdpJson(result.ResultJson);
        }
        catch (WebDriverBiDiException ex)
        {
            throw new PuppeteerException($"Protocol error ({method}): {ex.Message}", ex);
        }
    }
}

#endif
