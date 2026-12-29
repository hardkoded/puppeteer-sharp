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
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WebDriverBiDi;
using WebDriverBiDi.Protocol;
using BidiTransport = WebDriverBiDi.Protocol.Transport;

namespace PuppeteerSharp.Bidi;

/// <summary>
/// A <see cref="BiDiDriver"/> which notifies when its connection is closed.
/// </summary>
internal sealed class BidiConnection : BiDiDriver
{
    private const string CdpEventPrefix = "goog:cdp.";

    private readonly ClosableTransport _transport;

    private BidiConnection(TimeSpan commandTimeout, ClosableTransport transport)
        : base(commandTimeout, transport)
    {
        _transport = transport;

        // The driver's own context only knows the commands of WebDriverBiDi.NET.
        RegisterTypeInfoResolver(BidiJsonSerializerContext.Default);

        // CDP events are not part of WebDriver BiDi, so the driver reports them as unknown messages.
        OnUnknownMessageReceived.AddObserver(e => DispatchCdpEvent(e.Message));
    }

    /// <summary>
    /// Occurs once, when the connection is closed by the remote end or the driver is stopped.
    /// It is raised after all the messages received before closing have been dispatched, unless
    /// stopping the driver fails or times out first.
    /// </summary>
    public event EventHandler Closed
    {
        add => _transport.Closed += value;
        remove => _transport.Closed -= value;
    }

    /// <summary>
    /// Gets a value indicating whether the connection is closed.
    /// </summary>
    public bool IsClosed => _transport.IsClosed;

    /// <summary>
    /// Creates a new <see cref="BidiConnection"/>.
    /// </summary>
    /// <param name="commandTimeout">Default timeout for commands.</param>
    /// <param name="connection">Connection to the remote end. The returned driver takes ownership of it.</param>
    /// <returns>A driver which has not been started yet.</returns>
    public static BidiConnection Create(TimeSpan commandTimeout, Connection connection) =>
#pragma warning disable CA2000 // Ownership is transferred to the driver
        new(commandTimeout, new ClosableTransport(connection));
#pragma warning restore CA2000

    private static void DispatchCdpEvent(string message)
    {
        using var document = JsonDocument.Parse(message);
        var root = document.RootElement;

        if (
            !root.TryGetProperty("method", out var method)
            || method.GetString()?.StartsWith(CdpEventPrefix, StringComparison.Ordinal) != true
            || !root.TryGetProperty("params", out var parameters)
            || !parameters.TryGetProperty("session", out var session)
            || !parameters.TryGetProperty("event", out var cdpEvent)
            || !BidiCdpSession.TryGetSession(session.GetString(), out var cdpSession)
        )
        {
            return;
        }

        cdpSession.Emit(
            cdpEvent.GetString(),
            parameters.TryGetProperty("params", out var eventParameters)
                ? eventParameters.Clone()
                : default
        );
    }

    private sealed class ClosableTransport : BidiTransport
    {
        private readonly TaskCompletionSource<bool> _closed = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        private int _closeReported;
        private volatile bool _isClosed;

        public ClosableTransport(Connection connection)
            : base(connection)
        {
            // Raised after the messages received before the loss have been dispatched,
            // but not when the client stops the transport: DisconnectAsync covers that.
            OnConnectionLost.AddObserver(_ => ReportClosed());
        }

        public event EventHandler Closed;

        public bool IsClosed => _isClosed;

        public override async Task ConnectAsync(
            string connectionString,
            CancellationToken cancellationToken = default
        )
        {
            await base.ConnectAsync(connectionString, cancellationToken).ConfigureAwait(false);

            // A connection whose transport was closed before this point has to be returned
            // already closed, because nothing else is going to close it.
            if (
                Connection is PuppeteerConnection puppeteerConnection
                && await puppeteerConnection.ReportIfTransportClosedAsync().ConfigureAwait(false)
            )
            {
                await _closed.Task.ConfigureAwait(false);
            }
        }

        protected override async Task DisconnectAsync(
            bool throwCollectedExceptions,
            CancellationToken cancellationToken = default
        )
        {
            // A connection already lost is reported by OnConnectionLost, once its messages are dispatched.
            var stopping = State == TransportState.Connected;

            try
            {
                await base.DisconnectAsync(throwCollectedExceptions, cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                if (stopping && State != TransportState.Connected)
                {
                    ReportClosed();
                }
            }
        }

        private void ReportClosed()
        {
            if (Interlocked.Exchange(ref _closeReported, 1) != 0)
            {
                return;
            }

            _isClosed = true;
            _closed.TrySetResult(true);
            Closed?.Invoke(this, EventArgs.Empty);
        }
    }
}

#endif
