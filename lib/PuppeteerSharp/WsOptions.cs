using System;
using System.Collections.Generic;

namespace PuppeteerSharp
{
    /// <summary>
    /// Options for the WebSocket connection to the browser.
    /// </summary>
    public class WsOptions
    {
        /// <summary>
        /// Default ping period in milliseconds when <see cref="KeepAlive"/> is enabled.
        /// </summary>
        public const int DefaultKeepAliveIntervalMs = 30_000;

        /// <summary>
        /// Headers to use for the web socket connection.
        /// </summary>
        public Dictionary<string, string> Headers { get; set; }

        /// <summary>
        /// Whether to send WebSocket pings and drop the connection when a pong does
        /// not come back within the same interval. Detects a connection that died
        /// without a close frame, which otherwise leaves calls hanging until
        /// <see cref="IConnectionOptions.ProtocolTimeout"/>.
        /// </summary>
        /// <remarks>
        /// Dead-connection detection requires .NET 9 or later. On earlier runtimes,
        /// enabling keep-alive only configures the WebSocket keep-alive interval.
        /// </remarks>
        public bool KeepAlive { get; set; }

        /// <summary>
        /// Ping period in milliseconds. Only used when <see cref="KeepAlive"/> is set.
        /// Defaults to <see cref="DefaultKeepAliveIntervalMs"/>.
        /// </summary>
        public int? KeepAliveIntervalMs { get; set; }

        /// <summary>
        /// Time in milliseconds to wait for the WebSocket opening handshake before failing.
        /// Without it, connecting to a host that accepts the TCP connection but never answers
        /// the upgrade request waits until the operating system gives up.
        /// </summary>
        public int? HandshakeTimeout { get; set; }

        /// <summary>
        /// Called with the HTTP response headers from the WebSocket upgrade handshake
        /// (<c>101 Switching Protocols</c>) before the connection resolves. Header names are
        /// lowercased. If the callback throws, the socket is closed and the connection
        /// attempt fails.
        /// </summary>
        /// <remarks>
        /// Requires .NET 8 or later: the <c>netstandard2.0</c> build never calls it. It is
        /// called by <see cref="Transport.WebSocketTransport.DefaultWebSocketFactory"/>, so a
        /// custom <see cref="IConnectionOptions.WebSocketFactory"/> or
        /// <see cref="IConnectionOptions.TransportFactory"/> that doesn't use it never calls
        /// this callback.
        /// </remarks>
        public Action<IReadOnlyDictionary<string, string[]>> OnResponseHeaders { get; set; }
    }
}
