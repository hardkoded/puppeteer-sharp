using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;
using PuppeteerSharp.QueryHandlers;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Cdp
{
    /// <summary>
    /// A connection handles the communication with a Chromium browser.
    /// </summary>
    public sealed class Connection : IDisposable, ICDPConnection
    {
        internal const int DefaultCommandTimeout = 180_000;
        private readonly ILogger _logger;
        private readonly TaskQueue _callbackQueue = new();

        private readonly ConcurrentDictionary<int, MessageTask> _callbacks = new();
        private readonly object _closeLock = new();
        private readonly AsyncDictionaryHelper<string, CdpCDPSession> _sessions = new(
            "Session {0} not found"
        );

        // Number of in-flight manual attaches per target. A target can have several at once
        // (e.g. concurrent page.CreateCDPSessionAsync() calls), and it must stay marked until
        // the last one resolves, or a later Target.attachedToTarget is mistaken for the
        // target's auto-attached session.
        private readonly Dictionary<string, int> _manuallyAttached = [];
        private int _lastId;

        private Connection(
            string url,
            int delay,
            bool enqueueAsyncMessages,
            IConnectionTransport transport,
            ILoggerFactory loggerFactory = null,
            int protocolTimeout = DefaultCommandTimeout
        )
        {
            LoggerFactory = loggerFactory ?? new LoggerFactory();
            Url = url;
            Delay = delay;
            Transport = transport;

            _logger = LoggerFactory.CreateLogger<Connection>();
            ProtocolTimeout = protocolTimeout;
            MessageQueue = new AsyncMessageQueue(enqueueAsyncMessages, _logger);

            Transport.MessageReceived += Transport_MessageReceived;
            Transport.Closed += Transport_Closed;
        }

        /// <summary>
        /// Occurs when the connection is closed.
        /// </summary>
        public event EventHandler Disconnected;

        /// <summary>
        /// Occurs when a message from chromium is received.
        /// </summary>
        public event EventHandler<MessageEventArgs> MessageReceived;

        internal event EventHandler<SessionEventArgs> SessionAttached;

        internal event EventHandler<SessionEventArgs> SessionDetached;

        /// <summary>
        /// Gets the WebSocket URL.
        /// </summary>
        /// <value>The URL.</value>
        public string Url { get; }

        /// <summary>
        /// Gets the sleep time when a message is received.
        /// </summary>
        /// <value>The delay.</value>
        public int Delay { get; }

        /// <summary>
        /// Gets the Connection transport.
        /// </summary>
        /// <value>Connection transport.</value>
        public IConnectionTransport Transport { get; }

        /// <summary>
        /// Gets a value indicating whether this <see cref="Connection"/> is closed.
        /// </summary>
        /// <value><c>true</c> if is closed; otherwise, <c>false</c>.</value>
        public bool IsClosed { get; internal set; }

        /// <summary>
        /// Connection close reason.
        /// </summary>
        public string CloseReason { get; private set; }

        /// <summary>
        /// Gets the logger factory.
        /// </summary>
        /// <value>The logger factory.</value>
        public ILoggerFactory LoggerFactory { get; }

        internal AsyncMessageQueue MessageQueue { get; }

        internal ScriptInjector ScriptInjector => ScriptInjector.Default;

        internal int ProtocolTimeout { get; }

        internal bool RejectEmulateNetworkConditionsCalls { get; set; }

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc/>
        public async Task<JsonElement?> SendAsync(
            string method,
            object args = null,
            bool waitForCallback = true,
            CommandOptions options = null
        )
        {
            if (IsClosed)
            {
                throw new TargetClosedException(
                    $"Protocol error({method}): Target closed.",
                    CloseReason
                );
            }

            if (method == "Network.emulateNetworkConditions" && RejectEmulateNetworkConditionsCalls)
            {
                throw new PuppeteerException(
                    "Cannot reset network conditions: rule-based emulation is enabled."
                );
            }

            var id = GetMessageId();
            var message = GetMessage(id, method, args);

            MessageTask callback = null;
            if (waitForCallback)
            {
                callback = new MessageTask
                {
                    TaskWrapper = new TaskCompletionSource<JsonElement?>(
                        TaskCreationOptions.RunContinuationsAsynchronously
                    ),
                    Method = method,
                    Message = message,
                };

                // Close runs on another thread, so it can run after the check above.
                // A callback added after Close has failed the pending ones would never complete.
                lock (_closeLock)
                {
                    if (IsClosed)
                    {
                        throw new TargetClosedException(
                            $"Protocol error({method}): Target closed.",
                            CloseReason
                        );
                    }

                    _callbacks[id] = callback;
                }
            }

            try
            {
                await RawSendAsync(message, options).ConfigureAwait(false);
            }
            catch (System.Net.WebSockets.WebSocketException)
            {
                // The WebSocket was aborted (e.g. Chrome exited) between the IsClosed check and the send.
                // Treat this as a closed connection so callers get TargetClosedException instead.
                Close("WebSocket error");
                throw new TargetClosedException(
                    $"Protocol error({method}): Target closed.",
                    CloseReason
                );
            }

            return waitForCallback
                ? await callback.TaskWrapper.Task.WithTimeout(ProtocolTimeout).ConfigureAwait(false)
                : null;
        }

        /// <inheritdoc/>
        public async Task<T> SendAsync<T>(
            string method,
            object args = null,
            CommandOptions options = null
        )
        {
            var response = await SendAsync(method, args, true, options).ConfigureAwait(false);
            return response!.Value.ToObject<T>();
        }

        internal static async Task<Connection> Create(
            string url,
            IConnectionOptions connectionOptions,
            ILoggerFactory loggerFactory = null,
            CancellationToken cancellationToken = default
        )
        {
            var transportFactory = connectionOptions.TransportFactory
                ?? WebSocketTransport.DefaultTransportFactory;
            var transport = await transportFactory(
                    new Uri(url),
                    connectionOptions,
                    cancellationToken
                )
                .ConfigureAwait(false);

            return new Connection(
                url,
                connectionOptions.SlowMo,
                connectionOptions.EnqueueAsyncMessages,
                transport,
                loggerFactory,
                connectionOptions.ProtocolTimeout
            );
        }

        internal static Connection CreateFromTransport(
            IConnectionTransport transport,
            IConnectionOptions connectionOptions,
            ILoggerFactory loggerFactory = null,
            string url = ""
        )
        {
            return new Connection(
                url,
                connectionOptions.SlowMo,
                connectionOptions.EnqueueAsyncMessages,
                transport,
                loggerFactory,
                connectionOptions.ProtocolTimeout
            );
        }

        internal static Connection FromSession(CdpCDPSession session) => session.Connection;

        internal int GetMessageId() => Interlocked.Increment(ref _lastId);

        internal Task RawSendAsync(byte[] message, CommandOptions options = null)
        {
            if (_logger.IsEnabled(LogLevel.Trace))
            {
                _logger.TraceSend(Encoding.UTF8.GetString(message));
            }

            return Transport.SendAsync(message);
        }

        internal byte[] GetMessage(int id, string method, object args, string sessionId = null) =>
            JsonHelper.SerializeToUtf8Bytes(
                new ConnectionRequest
                {
                    Id = id,
                    Method = method,
                    Params = args,
                    SessionId = sessionId,
                },
                JsonHelper.DefaultJsonSerializerSettings.Value
            );

        internal bool IsAutoAttached(string targetId)
        {
            lock (_manuallyAttached)
            {
                return !_manuallyAttached.ContainsKey(targetId);
            }
        }

        internal async Task<CDPSession> CreateSessionAsync(
            TargetInfo targetInfo,
            bool isAutoAttachEmulated
        )
        {
            var targetId = targetInfo.TargetId;
            if (!isAutoAttachEmulated)
            {
                lock (_manuallyAttached)
                {
                    _manuallyAttached.TryGetValue(targetId, out var current);
                    _manuallyAttached[targetId] = current + 1;
                }
            }

            string sessionId;
            try
            {
                sessionId = (
                    await SendAsync<TargetAttachToTargetResponse>(
                            "Target.attachToTarget",
                            new TargetAttachToTargetRequest { TargetId = targetId, Flatten = true }
                        )
                        .ConfigureAwait(false)
                ).SessionId;
            }
            finally
            {
                if (!isAutoAttachEmulated)
                {
                    lock (_manuallyAttached)
                    {
                        var pending =
                            (_manuallyAttached.TryGetValue(targetId, out var count) ? count : 1)
                            - 1;
                        if (pending > 0)
                        {
                            _manuallyAttached[targetId] = pending;
                        }
                        else
                        {
                            _manuallyAttached.Remove(targetId);
                        }
                    }
                }
            }

            return await GetSessionAsync(sessionId).ConfigureAwait(false);
        }

        internal bool HasPendingCallbacks() => !_callbacks.IsEmpty;

        internal List<string> GetPendingProtocolErrors()
        {
            var result = new List<string>();

            foreach (var callback in _callbacks.Values)
            {
                result.Add($"{callback.Method} timed out.");
            }

            foreach (var session in _sessions.Values)
            {
                result.AddRange(session.GetPendingProtocolErrors());
            }

            return result;
        }

        internal void Close(string closeReason)
        {
            if (IsClosed)
            {
                return;
            }

            lock (_closeLock)
            {
                CloseReason = closeReason;
                IsClosed = true;
            }

            Transport.StopReading();
            Disconnected?.Invoke(this, EventArgs.Empty);

            foreach (var session in _sessions.Values)
            {
                session.Close(closeReason);
            }

            _sessions.Clear();

            foreach (var response in _callbacks.Values)
            {
                response.TaskWrapper.TrySetException(
                    new TargetClosedException(
                        $"Protocol error({response.Method}): Target closed.",
                        closeReason
                    )
                );
            }

            _callbacks.Clear();
            MessageQueue.Dispose();
        }

        internal CdpCDPSession GetSession(string sessionId) =>
            _sessions.GetValueOrDefault(sessionId);

        internal Task<CdpCDPSession> GetSessionAsync(string sessionId) =>
            _sessions.GetItemAsync(sessionId);

        /// <summary>
        /// Releases all resource used by the <see cref="Connection"/> object.
        /// It will raise the <see cref="Disconnected"/> event and dispose <see cref="Transport"/>.
        /// </summary>
        /// <remarks>Call <see cref="Dispose()"/> when you are finished using the <see cref="Connection"/>. The
        /// <see cref="Dispose()"/> method leaves the <see cref="Connection"/> in an unusable state.
        /// After calling <see cref="Dispose()"/>, you must release all references to the
        /// <see cref="Connection"/> so the garbage collector can reclaim the memory that the
        /// <see cref="Connection"/> was occupying.</remarks>
        /// <param name="disposing">Indicates whether disposal was initiated by <see cref="Dispose()"/> operation.</param>
        private void Dispose(bool disposing)
        {
            Close("Connection disposed");
            Transport.MessageReceived -= Transport_MessageReceived;
            Transport.Closed -= Transport_Closed;
            Transport.Dispose();
            _callbackQueue.Dispose();
        }

        private async void Transport_MessageReceived(object sender, MessageReceivedEventArgs e)
        {
            try
            {
                // Apply SlowMo delay before entering the serialized queue.
                // In upstream Puppeteer (JS), the delay runs independently per message.
                // If we delay inside the serialized queue, delays accumulate and cause
                // timeouts on busy pages (see #2659).
                if (e.Message.Length > 0 && Delay > 0)
                {
                    await Task.Delay(Delay).ConfigureAwait(false);
                }

                await _callbackQueue.Enqueue(() => ProcessMessage(e)).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // We could just catch ObjectDisposedException but as this is an event listener
                // we don't want to crash the whole process.
                _logger.FailedToProcessMessage(exception, $"{e.Message.Length} bytes");
            }
        }

        private async Task ProcessMessage(MessageReceivedEventArgs e)
        {
            try
            {
                var response = e.Message;
                ConnectionResponse obj;

                try
                {
                    obj = JsonHelper.Deserialize<ConnectionResponse>(
                        response,
                        JsonHelper.DefaultJsonSerializerSettings.Value
                    );
                }
                catch (JsonException exc)
                {
                    _logger.FailedToDeserializeResponse(exc);
                    return;
                }

                if (_logger.IsEnabled(LogLevel.Trace))
                {
                    _logger.TraceReceive(Encoding.UTF8.GetString(response));
                }

                ProcessIncomingMessage(obj);
            }
            catch (Exception ex)
            {
                var message =
                    $"Connection failed to process {e.Message}. {ex.Message}. {ex.StackTrace}";
                _logger.ErrorWithException(ex, message);
                Close(message);
            }
        }

        private void ProcessIncomingMessage(ConnectionResponse obj)
        {
            var method = obj.Method;

            if (method == "Target.attachedToTarget")
            {
                var param = obj.Params?.ToObject<ConnectionResponseParams>();
                var sessionId = param.SessionId;
                var session = new CdpCDPSession(
                    this,
                    param.TargetInfo.Type,
                    sessionId,
                    obj.SessionId
                );
                _sessions.AddItem(sessionId, session);

                SessionAttached?.Invoke(this, new SessionEventArgs(session));

                if (
                    obj.SessionId != null
                    && _sessions.TryGetValue(obj.SessionId, out var parentSession)
                )
                {
                    parentSession.OnSessionAttached(session);
                }
            }
            else if (method == "Target.detachedFromTarget")
            {
                var param = obj.Params?.ToObject<ConnectionResponseParams>();
                var sessionId = param.SessionId;
                if (_sessions.TryRemove(sessionId, out var session) && !session.IsClosed)
                {
                    session.Close("Target.detachedFromTarget");
                    SessionDetached?.Invoke(this, new SessionEventArgs(session));

                    if (_sessions.TryGetValue(sessionId, out var parentSession))
                    {
                        parentSession.OnSessionDetached(session);
                    }
                }
            }

            if (!string.IsNullOrEmpty(obj.SessionId))
            {
                var session = GetSession(obj.SessionId);
                session?.OnMessage(obj);
            }
            else if (obj.Id.HasValue)
            {
                // If we get the object we are waiting for we return it.
                // If not we add this to the list, sooner or later someone will come for it
                if (_callbacks.TryRemove(obj.Id.Value, out var callback))
                {
                    MessageQueue.Enqueue(callback, obj);
                }
                else
                {
                    // Chrome can occasionally omit the sessionId on responses. Fall back
                    // to a per-session callback lookup so the response is routed to the
                    // session that originally issued the command (upstream #14975).
                    foreach (var session in _sessions.Values)
                    {
                        if (session.HasCallback(obj.Id.Value))
                        {
                            session.OnMessage(obj);
                            break;
                        }
                    }
                }
            }
            else
            {
                MessageReceived?.Invoke(
                    this,
                    new MessageEventArgs
                    {
                        MessageID = method,
                        MessageData = (JsonElement)obj.Params,
                    }
                );
            }
        }

        private void Transport_Closed(object sender, TransportClosedEventArgs e) =>
            Close(e.CloseReason);
    }
}
