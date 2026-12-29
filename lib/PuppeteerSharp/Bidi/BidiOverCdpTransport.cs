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
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;
using PuppeteerSharp.Transport;
using CdpConnection = PuppeteerSharp.Cdp.Connection;

namespace PuppeteerSharp.Bidi;

/// <summary>
/// A transport that bridges BiDi protocol over a CDP connection by injecting
/// the chromium-bidi mapper into a hidden Chrome tab.
/// </summary>
/// <remarks>
/// This allows Chrome to be used with WebDriver BiDi protocol. The mapper
/// JavaScript runs inside a dedicated Chrome tab and translates BiDi commands
/// to CDP commands. Communication happens via CDP Runtime.evaluate (to send
/// BiDi commands) and Runtime.bindingCalled (to receive BiDi responses).
/// </remarks>
internal sealed class BidiOverCdpTransport : IConnectionTransport
{
    private static readonly Lazy<string> MapperTabSource = new(LoadMapperTabSource);

    private readonly CdpConnection _cdpConnection;
    private readonly CDPSession _mapperSession;
    private readonly string _mapperTargetId;
    private readonly ILogger _logger;
    private int _isClosed;
    private int _isDisposed;

    private BidiOverCdpTransport(
        CdpConnection cdpConnection,
        CDPSession mapperSession,
        string mapperTargetId,
        ILogger logger
    )
    {
        _cdpConnection = cdpConnection;
        _mapperSession = mapperSession;
        _mapperTargetId = mapperTargetId;
        _logger = logger;

        // There is no mapper when the CDP connection was closed before it could start.
        // Dispose still has to release the connection.
        if (_mapperSession == null)
        {
            _isClosed = 1;
            return;
        }

        // Listen for BiDi responses from the mapper via Runtime.bindingCalled
        _mapperSession.MessageReceived += OnMapperSessionMessage;
        _cdpConnection.Disconnected += OnCdpDisconnected;

        // The CDP connection might have been closed while the mapper was starting.
        if (_cdpConnection.IsClosed)
        {
            Close();
        }
    }

    /// <inheritdoc/>
    public event EventHandler<TransportClosedEventArgs> Closed;

    /// <inheritdoc/>
    public event EventHandler<MessageReceivedEventArgs> MessageReceived;

    /// <inheritdoc/>
    public bool IsClosed => Volatile.Read(ref _isClosed) == 1;

    internal CdpConnection CdpConnection => _cdpConnection;

    /// <inheritdoc/>
    public async Task SendAsync(byte[] message)
    {
        if (IsClosed)
        {
            return;
        }

        // Send BiDi command to the mapper via Runtime.evaluate
        var messageString = Encoding.UTF8.GetString(message);
        try
        {
            await _mapperSession
                .SendAsync(
                    "Runtime.evaluate",
                    new RuntimeEvaluateRequest
                    {
                        Expression = $"onBidiMessage({JsonHelper.Serialize(messageString)})",
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.FailedToSendBidiMessageViaCdp(ex);
        }
    }

    /// <inheritdoc/>
    public void StopReading()
    {
        Close();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Close();

        if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
        {
            _ = CloseMapperTabAsync();
        }
    }

    /// <summary>
    /// Creates a new BidiOverCdpTransport by connecting to Chrome via CDP,
    /// creating a mapper tab, and injecting the chromium-bidi mapper JavaScript.
    /// </summary>
    /// <param name="cdpEndpoint">The CDP WebSocket endpoint URL.</param>
    /// <param name="options">Connection options.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    /// <returns>A configured BidiOverCdpTransport ready for BiDi communication.</returns>
    internal static async Task<BidiOverCdpTransport> CreateAsync(
        string cdpEndpoint,
        IConnectionOptions options,
        ILoggerFactory loggerFactory
    )
    {
        // 1. Establish CDP connection to Chrome
        var cdpConnection = await CdpConnection
            .Create(cdpEndpoint, options, loggerFactory)
            .ConfigureAwait(false);

        return await CreateAsync(cdpConnection, loggerFactory).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates a new BidiOverCdpTransport on an established CDP connection. The transport
    /// takes ownership of the connection.
    /// </summary>
    /// <param name="cdpConnection">The CDP connection to the browser.</param>
    /// <param name="loggerFactory">Logger factory.</param>
    /// <returns>A configured BidiOverCdpTransport ready for BiDi communication.</returns>
    internal static async Task<BidiOverCdpTransport> CreateAsync(
        CdpConnection cdpConnection,
        ILoggerFactory loggerFactory
    )
    {
        var logger = loggerFactory.CreateLogger<BidiOverCdpTransport>();

        // Like upstream, an already closed CDP connection gives a closed transport.
        if (cdpConnection.IsClosed)
        {
            return new BidiOverCdpTransport(cdpConnection, null, null, logger);
        }

        string mapperTargetId = null;
        try
        {
            // 2. Create a hidden mapper tab
            var createTargetResponse = await cdpConnection
                .SendAsync<JsonElement>(
                    "Target.createTarget",
                    new TargetCreateTargetRequest { Url = "about:blank", Background = true }
                )
                .ConfigureAwait(false);

            mapperTargetId = createTargetResponse.GetProperty("targetId").GetString();

            // 3. Attach to the mapper tab
            var attachResponse = await cdpConnection
                .SendAsync<JsonElement>(
                    "Target.attachToTarget",
                    new TargetAttachToTargetRequest { TargetId = mapperTargetId, Flatten = true }
                )
                .ConfigureAwait(false);

            var mapperSessionId = attachResponse.GetProperty("sessionId").GetString();

            // Get the CDPSession for the mapper tab
            var mapperSession = await cdpConnection
                .GetSessionAsync(mapperSessionId)
                .ConfigureAwait(false);

            // 4. Enable Runtime domain on the mapper session
            await mapperSession.SendAsync("Runtime.enable").ConfigureAwait(false);

            // 5. Expose DevTools protocol to the mapper tab
            await cdpConnection
                .SendAsync(
                    "Target.exposeDevToolsProtocol",
                    new TargetExposeDevToolsProtocolRequest
                    {
                        BindingName = "cdp",
                        TargetId = mapperTargetId,
                        InheritPermissions = true,
                    }
                )
                .ConfigureAwait(false);

            // 6. Add binding for BiDi responses
            await mapperSession
                .SendAsync(
                    "Runtime.addBinding",
                    new RuntimeAddBindingRequest { Name = "sendBidiResponse" }
                )
                .ConfigureAwait(false);

            // 7. Add binding for debug messages, only when they are logged. Upstream gives the
            // mapper a logger only then. Without the binding the mapper does not format or send
            // them, and they hold a copy of every CDP message.
            if (logger.IsEnabled(LogLevel.Trace))
            {
                await mapperSession
                    .SendAsync(
                        "Runtime.addBinding",
                        new RuntimeAddBindingRequest { Name = "sendDebugMessage" }
                    )
                    .ConfigureAwait(false);
            }

            // 8. Inject the mapper JavaScript
            var mapperSource = MapperTabSource.Value;
            await mapperSession
                .SendAsync(
                    "Runtime.evaluate",
                    new RuntimeEvaluateRequest { Expression = mapperSource }
                )
                .ConfigureAwait(false);

            // 9. Start the mapper instance
            await mapperSession
                .SendAsync(
                    "Runtime.evaluate",
                    new RuntimeEvaluateRequest
                    {
                        Expression = $"window.runMapperInstance('{mapperTargetId}')",
                        AwaitPromise = true,
                    }
                )
                .ConfigureAwait(false);

            logger.BidiMapperInitialized(mapperTargetId);

            return new BidiOverCdpTransport(cdpConnection, mapperSession, mapperTargetId, logger);
        }
        catch
        {
            if (mapperTargetId != null)
            {
                // The browser may keep running, so the tab must not stay in it.
                await CloseTargetAsync(cdpConnection, mapperTargetId, logger).ConfigureAwait(false);
            }

            cdpConnection.Dispose();
            throw;
        }
    }

    private static async Task CloseTargetAsync(
        CdpConnection cdpConnection,
        string targetId,
        ILogger logger
    )
    {
        try
        {
            if (!cdpConnection.IsClosed)
            {
                await cdpConnection
                    .SendAsync(
                        "Target.closeTarget",
                        new TargetCloseTargetRequest { TargetId = targetId }
                    )
                    .WithTimeout(5_000)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            logger.ErrorProcessingMapperBindingCall(ex);
        }
    }

    // Chrome reports line -1 for an exception without a JavaScript stack, such as a canceled
    // navigator.bluetooth.requestDevice(). The BiDi spec and WebDriverBiDi only take unsigned
    // numbers, so the response would fail to deserialize. Upstream does not validate them.
    private static string FixNegativeExceptionPosition(string payload)
    {
        const string NegativeLine = "\"lineNumber\":-1,";

        if (!payload.Contains(NegativeLine))
        {
            return payload;
        }

        using var document = JsonDocument.Parse(payload);

        // Only a script exception result. Raw CDP results keep their values.
        var isException =
            document.RootElement.TryGetProperty("result", out var result)
            && result.ValueKind == JsonValueKind.Object
            && result.TryGetProperty("type", out var type)
            && type.ValueKind == JsonValueKind.String
            && type.GetString() == "exception"
            && result.TryGetProperty("exceptionDetails", out _);

        return isException ? payload.Replace(NegativeLine, "\"lineNumber\":0,") : payload;
    }

    private static string LoadMapperTabSource()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream("PuppeteerSharp.Bidi.mapperTab.js");
        if (stream == null)
        {
            throw new PuppeteerException(
                "Could not load embedded mapperTab.js resource. BiDi-over-CDP requires the chromium-bidi mapper."
            );
        }

        using var reader = new StreamReader(stream);
        return WithoutParser(reader.ReadToEnd());
    }

    // mapperTab.js starts the mapper with a parser that validates every command. Upstream starts
    // the mapper without one (bidi/BidiOverCdp.ts), so it takes, for example, fractional wheel deltas.
    private static string WithoutParser(string mapperTabSource)
    {
        const string Parser = "selfTargetId, new BidiParser(), ";

        return mapperTabSource.Contains(Parser)
            ? mapperTabSource.Replace(Parser, "selfTargetId, undefined, ")
            : throw new PuppeteerException(
                "Could not remove the command parser from the embedded mapperTab.js resource."
            );
    }

    // A browser we disconnect from keeps running, so the mapper tab must not stay in it.
    private async Task CloseMapperTabAsync()
    {
        await CloseTargetAsync(_cdpConnection, _mapperTargetId, _logger).ConfigureAwait(false);
        _cdpConnection.Dispose();
    }

    private void OnCdpDisconnected(object sender, EventArgs e) => Close();

    private void OnMapperSessionMessage(object sender, MessageEventArgs e)
    {
        if (e.MessageID != "Runtime.bindingCalled")
        {
            return;
        }

        try
        {
            var name = e.MessageData.GetProperty("name").GetString();

            if (name == "sendBidiResponse")
            {
                var payload = e.MessageData.GetProperty("payload").GetString();
                var bytes = Encoding.UTF8.GetBytes(FixNegativeExceptionPosition(payload));
                MessageReceived?.Invoke(this, new MessageReceivedEventArgs(bytes));
            }
            else if (name == "sendDebugMessage" && _logger.IsEnabled(LogLevel.Trace))
            {
                var payload = e.MessageData.GetProperty("payload").GetString();
                _logger.BidiMapperDebug(payload);
            }
        }
        catch (Exception ex)
        {
            _logger.ErrorProcessingMapperBindingCall(ex);
        }
    }

    private void Close()
    {
        if (Interlocked.Exchange(ref _isClosed, 1) == 1)
        {
            return;
        }

        _cdpConnection.Disconnected -= OnCdpDisconnected;
        _mapperSession.MessageReceived -= OnMapperSessionMessage;
        Closed?.Invoke(this, new TransportClosedEventArgs("BidiOverCdp transport closed"));
    }
}

#endif
