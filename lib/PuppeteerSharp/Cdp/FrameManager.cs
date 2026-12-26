using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Contracts;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.Cdp
{
    internal class FrameManager : IDisposable, IAsyncDisposable, IFrameProvider
    {
        private const string ChromeExtensionPrefix = "chrome-extension://";
        private static readonly string UtilityWorldName =
            "__puppeteer_utility_world__"
            + typeof(FrameManager).Assembly.GetName().Version.ToString();

        private readonly ConcurrentDictionary<string, ExecutionContext> _contextIdToContext = new();
        private readonly ILogger _logger;
        private readonly List<string> _isolatedWorlds = [];
        private readonly ConditionalWeakTable<CDPSession, HashSet<string>> _frameNavigatedReceived =
            new();
        private readonly ConditionalWeakTable<CDPSession, StrongBox<int>> _waitingHandlers = new();
        private readonly TaskQueue _eventsQueue = new();
        private readonly ConcurrentDictionary<
            CDPSession,
            DeviceRequestPromptManager
        > _deviceRequestPromptManagerMap = new();
        private readonly ConcurrentDictionary<
            string,
            CdpPreloadScript
        > _scriptsToEvaluateOnNewDocument = new();
        private readonly HashSet<Binding> _bindings = new();

        // Sessions that got preload scripts before their frame was known, so GetFrames lacks them.
        private readonly ConcurrentDictionary<CDPSession, bool> _sessionsOfUnknownFrames = new();
        private TaskCompletionSource<bool> _frameTreeHandled = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private long _messageSequence;
        private InputVisualizationOptions _inputVisualization;

        internal FrameManager(
            CDPSession client,
            Page page,
            TimeoutSettings timeoutSettings,
            bool networkEnabled = true,
            bool issuesEnabled = true,
            InputVisualizationOptions inputVisualization = null
        )
        {
            _inputVisualization = new InputVisualizationOptions
            {
                Clicks = inputVisualization?.Clicks ?? false,
            };
            Client = client;
            Page = page;
            _logger = Client.Connection.LoggerFactory.CreateLogger<FrameManager>();
            NetworkManager = new NetworkManager(
                this,
                client.Connection.LoggerFactory,
                networkEnabled
            );
            TimeoutSettings = timeoutSettings;
            IssuesEnabled = issuesEnabled;

            Client.MessageReceived += Client_MessageReceived;
            Client.Disconnected += (sender, e) => _ = OnClientDisconnectAsync(client);
        }

        internal event EventHandler<FrameEventArgs> FrameAttached;

        internal event EventHandler<FrameEventArgs> FrameDetached;

        internal event EventHandler<FrameEventArgs> FrameSwapped;

        internal event EventHandler<FrameNavigatedEventArgs> FrameNavigated;

        internal event EventHandler<FrameEventArgs> FrameNavigatedWithinDocument;

        internal event EventHandler<FrameEventArgs> FrameNavigatedNewDocument;

        internal event EventHandler<FrameEventArgs> LifecycleEvent;

        IBrowser IFrameProvider.Browser => ((IPage)Page).Browser;

        internal CDPSession Client { get; private set; }

        /// <summary>
        /// Gets the number of frame messages that have arrived so far. Messages are handled later
        /// from a queue, so this tells whether a message arrived before something else happened.
        /// </summary>
        internal long MessageSequence => Interlocked.Read(ref _messageSequence);
        internal NetworkManager NetworkManager { get; }

        internal Page Page { get; }

        internal TimeoutSettings TimeoutSettings { get; }

        internal bool IssuesEnabled { get; }

        internal FrameTree FrameTree { get; } = new();

        internal Frame MainFrame => FrameTree.MainFrame;

        public void Dispose() => _eventsQueue?.Dispose();

        public async ValueTask DisposeAsync()
        {
            if (_eventsQueue != null)
            {
                await _eventsQueue.DisposeAsync().ConfigureAwait(false);
            }
        }

        public Task<CdpFrame> GetFrameAsync(string frameId) => FrameTree.TryGetFrameAsync(frameId);

        /// <inheritdoc/>
        public WebWorker Worker(CDPSession client) => (Page as CdpPage)?.GetWorker(client);

        internal ExecutionContext ExecutionContextById(int contextId, CDPSession session = null)
        {
            session ??= Client;
            var key = $"{session.Id}:{contextId}";
            _contextIdToContext.TryGetValue(key, out var context);

            if (context == null)
            {
                _logger.MissingContext(contextId);
            }

            return context;
        }

        /// <summary>
        /// Runs the handler of an event that refers to an execution context. It runs immediately,
        /// unless the context is not registered yet or an earlier event of its session is still
        /// waiting: then it waits for the frame events that arrived before it. Upstream does not
        /// need this: its handlers run in the order of the messages.
        /// </summary>
        /// <param name="contextId">The id of the execution context of the event.</param>
        /// <param name="session">The session of the event.</param>
        /// <param name="handler">The handler.</param>
        /// <returns>A task that resolves when the handler completes.</returns>
        internal async Task RunWithExecutionContextAsync(
            int contextId,
            CDPSession session,
            Func<Task> handler
        )
        {
            // An event must not overtake an earlier one of its session that is still waiting, even
            // one of another context: the frames of a process share a session.
            var waiting = _waitingHandlers.GetValue(session, _ => new StrongBox<int>());
            if (
                Volatile.Read(ref waiting.Value) == 0
                && GetExecutionContextById(contextId, session) != null
            )
            {
                await handler().ConfigureAwait(false);
                return;
            }

            Interlocked.Increment(ref waiting.Value);
            var task = Task.CompletedTask;

            // Only the synchronous part of the handler holds the queue.
            await _eventsQueue
                .Enqueue(() =>
                {
                    try
                    {
                        task = handler();
                    }
                    finally
                    {
                        Interlocked.Decrement(ref waiting.Value);
                    }

                    return Task.CompletedTask;
                })
                .ConfigureAwait(false);
            await task.ConfigureAwait(false);
        }

        internal async Task<NewDocumentScriptEvaluation> EvaluateOnNewDocumentAsync(string source)
        {
            var mainSession = (CDPSession)MainFrame.Client;
            var response = await mainSession
                .SendAsync<PageAddScriptToEvaluateOnNewDocumentResponse>(
                    "Page.addScriptToEvaluateOnNewDocument",
                    new PageAddScriptToEvaluateOnNewDocumentRequest { Source = source }
                )
                .ConfigureAwait(false);

            var preloadScript = new CdpPreloadScript(mainSession, response.Identifier, source);

            // Chrome counts identifiers per session, and activating a prerendered page replaces the
            // session of the main frame, so an older script can have this identifier. Deliberately
            // unlike upstream, which replaces the older script.
            var identifier = response.Identifier;
            for (
                var suffix = 2;
                !_scriptsToEvaluateOnNewDocument.TryAdd(identifier, preloadScript);
                suffix++
            )
            {
                identifier = $"{response.Identifier}-{suffix}";
            }

            // Read before the frames: a session leaves this list only after its frame is known.
            var unknownSessions = _sessionsOfUnknownFrames.Keys;

            await Task.WhenAll(
                    unknownSessions
                        .Select(client => AddScriptToUnknownSessionAsync(client, preloadScript))
                        .Append(
                            ForEachFrameAsync(frame => frame.AddPreloadScriptAsync(preloadScript))
                        )
                )
                .ConfigureAwait(false);

            return new NewDocumentScriptEvaluation(identifier);
        }

        internal async Task RemoveScriptToEvaluateOnNewDocumentAsync(string identifier)
        {
            if (!_scriptsToEvaluateOnNewDocument.TryRemove(identifier, out var preloadScript))
            {
                throw new PuppeteerException(
                    $"Script to evaluate on new document with id {identifier} not found"
                );
            }

            preloadScript.MarkRemoved();

            // Read before the frames: a session leaves this list only after its frame is known.
            var unknownSessions = _sessionsOfUnknownFrames.Keys;

            await Task.WhenAll(
                    GetFrames()
                        .Select(frame => (CDPSession)((CdpFrame)frame).Client)
                        .Concat(unknownSessions)
                        .Distinct()
                        .Select(client => RemoveScriptFromSessionAsync(client, preloadScript))
                )
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Sends the input visualization configuration to the session of the main frame and to the session
        /// of each out-of-process frame, and stores it for frames of this page that attach later.
        /// </summary>
        /// <param name="options">The options, or <c>null</c> to disable.</param>
        /// <returns>A task that resolves when the configuration was applied.</returns>
        internal async Task SetInputVisualizationAsync(InputVisualizationOptions options)
        {
            _inputVisualization = new InputVisualizationOptions
            {
                Clicks = options?.Clicks ?? false,
            };
            var request = new PageSetInputVisualizationRequest
            {
                Clicks = _inputVisualization.Clicks,
            };
            var clients = GetFrames().Select(frame => ((CdpFrame)frame).CdpCDPSession).Distinct();
            await Task.WhenAll(
                    clients.Select(async client =>
                    {
                        try
                        {
                            await client
                                .SendAsync("Page.setInputVisualization", request)
                                .ConfigureAwait(false);
                        }
                        catch (Exception ex) when (client != Client && IsSessionGoneError(ex))
                        {
                            // Only an out-of-process frame has a session of its own to lose.
                        }
                    })
                )
                .ConfigureAwait(false);
        }

        internal async Task AddExposedFunctionBindingAsync(Binding binding)
        {
            _bindings.Add(binding);
            await ForEachFrameAsync(frame => frame.AddExposedFunctionBindingAsync(binding))
                .ConfigureAwait(false);
        }

        internal async Task RemoveExposedFunctionBindingAsync(Binding binding)
        {
            _bindings.Remove(binding);
            await ForEachFrameAsync(frame => frame.RemoveExposedFunctionBindingAsync(binding))
                .ConfigureAwait(false);
        }

        internal void OnAttachedToTarget(CdpTarget target)
        {
            if (target.TargetInfo.Type != TargetType.IFrame)
            {
                return;
            }

            var frame = GetFrame(target.TargetInfo.TargetId);
            frame?.UpdateClient(target.Session);

            target.Session.MessageReceived += Client_MessageReceived;
            _ = InitializeAsync(target.Session, frame);
        }

        internal void OnDetachedFromTarget(CdpTarget target)
        {
            if (target.TargetInfo.Type != TargetType.IFrame)
            {
                return;
            }

            _sessionsOfUnknownFrames.TryRemove(target.Session, out _);

            var frame = GetFrame(target.TargetInfo.TargetId);
            if (frame != null)
            {
                // The frame is in the same process as its parent frame again or it is
                // about to be removed.
                //
                // If an OOP iframe becomes a normal iframe again, Chrome removes the
                // target when the navigation is ready to commit. The session of the
                // parent frame reports Page.frameAttached, Page.frameNavigated and
                // Runtime.executionContextCreated for the frame after the commit.
                // Thus, the frame must belong to the session of the parent frame
                // before these events arrive. The events that the session of the
                // parent frame reports for the frame while the target is attached are
                // not handled.
                //
                // If an OOP iframe is removed, Page.frameDetached arrives before the
                // target is gone, and the frame is not known here.
                UpdateClients(frame);
            }
        }

        internal ExecutionContext GetExecutionContextById(int contextId, CDPSession session)
        {
            _contextIdToContext.TryGetValue($"{session.Id}:{contextId}", out var context);
            return context;
        }

        internal DeviceRequestPromptManager GetDeviceRequestPromptManager(CDPSession client) =>
            _deviceRequestPromptManagerMap.GetOrAdd(
                client,
                client => new CdpDeviceRequestPromptManager(client, TimeoutSettings)
            );

        internal Frame[] GetFrames() => FrameTree.Frames;

        internal async Task InitializeAsync(CDPSession client, CdpFrame frame = null)
        {
            try
            {
                _frameTreeHandled.TrySetResult(true);
                _frameTreeHandled = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                // The target manager resumes the target as soon as this method yields, so every
                // command the target needs before it runs has to be sent before the first await.
                // Events are not processed until the frame tree has been handled.
                var networkInitTask = NetworkManager.AddClientAsync(client);
                var autoAttachTask =
                    client != Client
                        ? client.SendAsync(
                            "Target.setAutoAttach",
                            new TargetSetAutoAttachRequest
                            {
                                AutoAttach = true,
                                WaitForDebuggerOnStart = false,
                                Flatten = true,
                            }
                        )
                        : Task.CompletedTask;

                // Page.enable must be sent before Page.getFrameTree to ensure frame events are received
                var pageEnableTask = client.SendAsync("Page.enable");
                var getFrameTreeTask = client.SendAsync<PageGetFrameTreeResponse>(
                    "Page.getFrameTree"
                );
                var lifecycleEventsTask = client.SendAsync(
                    "Page.setLifecycleEventsEnabled",
                    new PageSetLifecycleEventsEnabledRequest { Enabled = true }
                );
                var runtimeEnableTask = client.SendAsync("Runtime.enable");

                var preloadScriptTasks =
                    frame != null
                        ? _scriptsToEvaluateOnNewDocument
                            .Values.Select(script => frame.AddPreloadScriptAsync(script))
                            .ToArray()
                        : Array.Empty<Task>();

                // The target of an out-of-process frame can attach before the frame is known,
                // for example while the events of the parent session wait for the frame tree of
                // another out-of-process frame. The scripts and bindings cannot wait for the
                // frame, so they are sent to the session of the target. Deliberately unlike
                // upstream, which skips them.
                var isFrameUnknown = frame == null && client != Client;
                if (isFrameUnknown)
                {
                    _sessionsOfUnknownFrames.TryAdd(client, true);
                }

                var earlyScripts = isFrameUnknown
                    ? _scriptsToEvaluateOnNewDocument.Values.ToArray()
                    : [];
                var earlyScriptTasks = earlyScripts
                    .Select(script => (Task)script.AddToSessionAsync(client))
                    .ToArray();

                var bindingsTask =
                    frame != null || isFrameUnknown
                        ? AddExposedFunctionBindingsAsync(client, frame)
                        : Task.CompletedTask;

                var auditsTask = IssuesEnabled
                    ? client.SendAsync("Audits.enable")
                    : Task.CompletedTask;

                var inputVisualizationTask = _inputVisualization.Clicks
                    ? client.SendAsync(
                        "Page.setInputVisualization",
                        new PageSetInputVisualizationRequest { Clicks = _inputVisualization.Clicks }
                    )
                    : Task.CompletedTask;

                var frameTreeTask = HandleFrameTreeResponseAsync(client, getFrameTreeTask);

                await Task.WhenAll(
                        new[]
                        {
                            networkInitTask,
                            autoAttachTask,
                            pageEnableTask,
                            frameTreeTask,
                            lifecycleEventsTask,
                            CreateUtilityWorldAsync(),
                            bindingsTask,
                            auditsTask,
                            inputVisualizationTask,
                            isFrameUnknown ? SetUpUnknownFrameAsync() : Task.CompletedTask,
                        }.Concat(preloadScriptTasks)
                    )
                    .ConfigureAwait(false);

                async Task CreateUtilityWorldAsync()
                {
                    await runtimeEnableTask.ConfigureAwait(false);
                    await frameTreeTask.ConfigureAwait(false);
                    await CreateIsolatedWorldAsync(client, UtilityWorldName).ConfigureAwait(false);
                }

                async Task SetUpUnknownFrameAsync()
                {
                    await Task.WhenAll(earlyScriptTasks).ConfigureAwait(false);
                    await frameTreeTask.ConfigureAwait(false);

                    // The frame tree of the target has made the frame known.
                    var knownFrame = GetFrame(getFrameTreeTask.Result.FrameTree.Frame.Id);

                    if (knownFrame == null)
                    {
                        return;
                    }

                    // The frames cover this session from now on, if the frame uses it.
                    if (knownFrame.Client == client)
                    {
                        _sessionsOfUnknownFrames.TryRemove(client, out _);
                    }

                    // Adds the scripts and bindings that were registered after the target attached.
                    await Task.WhenAll(
                            _scriptsToEvaluateOnNewDocument.Values.Select(script =>
                                knownFrame.AddPreloadScriptAsync(script)
                            )
                        )
                        .ConfigureAwait(false);
                    await AddExposedFunctionBindingsAsync(client, knownFrame).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                _frameTreeHandled.TrySetResult(true);

                // The target might have been closed before the initialization finished.
                if (ex.Message.Contains("Target closed") || ex.Message.Contains("Session closed"))
                {
                    return;
                }

                throw;
            }
        }

        /// <summary>
        /// When the main frame is replaced by another main frame
        /// we maintain the main frame object identity while updating
        /// its frame tree and ID.
        /// </summary>
        /// <param name="client">New session.</param>
        internal async Task SwapFrameTreeAsync(CDPSession client)
        {
            OnExecutionContextsCleared(Client);

            Client = client;

            var frame = FrameTree.MainFrame;
            if (frame != null)
            {
                FrameTree.RemoveFrame(frame);
                frame.Id = Client.Target.TargetId;
                frame.MainWorld.ClearContext();
                frame.PuppeteerWorld.ClearContext();
                FrameTree.AddFrame(frame);
                frame.UpdateClient(client);

                // The events of the previous document must not complete a navigation to the new
                // one. Chrome reports those of the new document, including the ones it already
                // passed, once lifecycle events are enabled on the new session.
                // Deliberately unlike upstream, which emulates DOMContentLoaded and load here even
                // if the activated document is still loading.
                frame.LifecycleEvents.Clear();
            }

            Client.MessageReceived += Client_MessageReceived;
            Client.Disconnected += (sender, e) => _ = OnClientDisconnectAsync(client);

            await InitializeAsync(client, frame).ConfigureAwait(false);
            await NetworkManager.AddClientAsync(client).ConfigureAwait(false);

            frame?.OnFrameSwappedByActivation();
        }

        internal Task RegisterSpeculativeSessionAsync(CDPSession client) =>
            NetworkManager.AddClientAsync(client);

        private static bool IsExtensionOrigin(string origin) =>
            !string.IsNullOrEmpty(origin)
            && origin.StartsWith(ChromeExtensionPrefix, StringComparison.Ordinal);

        private static string ExtractExtensionId(string origin)
        {
            if (!IsExtensionOrigin(origin))
            {
                return null;
            }

            var pathPart = origin.Substring(ChromeExtensionPrefix.Length);
            var slashIndex = pathPart.IndexOf('/');
            return slashIndex == -1 ? pathPart : pathPart.Substring(0, slashIndex);
        }

        /// <summary>
        /// Whether an exception means the frame's own CDP session is gone.
        /// Upstream only has to check for <c>TargetCloseError</c> because the JS session rejects
        /// pending calls locally. Here the command can still reach the browser before we notice the
        /// detach, so Chrome answers with a session/frame lookup error instead.
        /// </summary>
        /// <param name="ex">The exception raised by the per-frame call.</param>
        /// <returns>Whether the error is caused by the session going away.</returns>
        private static bool IsSessionGoneError(Exception ex) =>
            ex is TargetClosedException
            || ex.Message.Contains("Target closed", StringComparison.Ordinal)
            || ex.Message.Contains("Session closed", StringComparison.Ordinal)
            || ex.Message.Contains("Session detached", StringComparison.Ordinal)
            || ex.Message.Contains("Session with given id not found", StringComparison.Ordinal)
            || ex.Message.Contains("No frame with given id", StringComparison.Ordinal);

        private CdpFrame GetFrame(string frameId) => FrameTree.GetById(frameId);

        /// <summary>
        /// For each session, the IDs of the frames that have received a frameNavigated event on
        /// that session. The frame tree response of the session is ignored for these frames because
        /// the frameNavigated event usually contains the latest information.
        /// Callers must hold the <c>_frameNavigatedReceived</c> lock.
        /// </summary>
        /// <param name="session">The session.</param>
        /// <returns>The set of frame IDs.</returns>
        private HashSet<string> NavigatedFrames(CDPSession session) =>
            _frameNavigatedReceived.GetValue(session, _ => []);

        /// <summary>
        /// Returns the session of the iframe target that has the frame as its root frame, if the
        /// target manager reported such a target.
        /// </summary>
        /// <param name="frameId">Frame id.</param>
        /// <returns>The session, or null.</returns>
        private CDPSession TargetSession(string frameId) =>
            Client.Target?.TargetManager.GetFrameTarget(frameId)?.Session;

        /// <summary>
        /// Returns the session that the frame belongs to: the session of the nearest iframe target
        /// in the ancestor chain, or the session of the page. Only the target manager defines the
        /// targets, the events of a session do not change the result.
        /// </summary>
        /// <param name="frame">The frame.</param>
        /// <returns>The session.</returns>
        private CDPSession SessionOf(CdpFrame frame)
        {
            var current = frame;
            while (current != null)
            {
                if (string.IsNullOrEmpty(current.ParentId))
                {
                    return Client;
                }

                var session = TargetSession(current.Id);
                if (session != null)
                {
                    return session;
                }

                current = GetFrame(current.ParentId);
            }

            // A part of the ancestor chain is not known yet.
            return (CDPSession)frame.Client;
        }

        private bool BelongsTo(CdpFrame frame, CDPSession session) => SessionOf(frame) == session;

        /// <summary>
        /// Returns the frame if its events are expected on the given session.
        /// </summary>
        /// <param name="session">The session.</param>
        /// <param name="frameId">Frame id.</param>
        /// <returns>The frame, or null.</returns>
        private CdpFrame FrameOf(CDPSession session, string frameId)
        {
            var frame = GetFrame(frameId);
            return frame == null || !BelongsTo(frame, session) ? null : frame;
        }

        /// <summary>
        /// Sets the client of the frame and of the descendants that do not have a target of
        /// their own.
        /// </summary>
        /// <param name="frame">The frame.</param>
        private void UpdateClients(CdpFrame frame)
        {
            frame.UpdateClient(SessionOf(frame));
            foreach (var child in frame.ChildFrames.OfType<CdpFrame>().ToArray())
            {
                if (TargetSession(child.Id) == null)
                {
                    UpdateClients(child);
                }
            }
        }

        /// <summary>
        /// For the root frame of an iframe target, the target info provides the parent frame.
        /// </summary>
        /// <param name="session">The session.</param>
        /// <param name="frameId">Frame id.</param>
        /// <param name="parentFrameId">Parent frame id reported by the frame tree.</param>
        /// <returns>The parent frame id.</returns>
        private string GetParentFrameId(CDPSession session, string frameId, string parentFrameId)
        {
            var target = Client.Target?.TargetManager.GetFrameTarget(frameId);
            return target?.Session == session
                ? target.TargetInfo.ParentFrameId ?? parentFrameId
                : parentFrameId;
        }

        private void Client_MessageReceived(object sender, MessageEventArgs e)
        {
            var sequence = Interlocked.Increment(ref _messageSequence);
            if (e.MessageID == "Page.frameNavigated" && sender is CDPSession navigatedSession)
            {
                // Upstream records this in the event handler itself, before waiting for the
                // frame tree. It has to happen when the event arrives, not when it is dequeued,
                // otherwise the frame tree of the session emits a second navigation for the frame.
                // A malformed payload must not escape to the connection, which would close it.
                // The queued handler below reports the same failure.
                try
                {
                    var frameId = e.MessageData.ToObject<PageFrameNavigatedResponse>()?.Frame?.Id;
                    if (frameId != null)
                    {
                        lock (_frameNavigatedReceived)
                        {
                            NavigatedFrames(navigatedSession).Add(frameId);
                        }
                    }
                }
                catch (Exception ex)
                    when (ex is System.Text.Json.JsonException or InvalidOperationException)
                {
                    // Ignored on purpose, see above.
                }
            }

            _ = _eventsQueue.Enqueue(async () =>
            {
                try
                {
                    await _frameTreeHandled
                        .Task.WithTimeout(Puppeteer.DefaultTimeout)
                        .ConfigureAwait(false);
                    var session = sender as CDPSession;
                    switch (e.MessageID)
                    {
                        case "Page.frameAttached":
                            OnFrameAttached(
                                session,
                                e.MessageData.ToObject<PageFrameAttachedResponse>()
                            );
                            break;

                        case "Page.frameNavigated":
                            var response = e.MessageData.ToObject<PageFrameNavigatedResponse>();
                            await OnFrameNavigatedAsync(session, response.Frame, response.Type)
                                .ConfigureAwait(false);
                            break;

                        case "Page.navigatedWithinDocument":
                            OnFrameNavigatedWithinDocument(
                                session,
                                e.MessageData.ToObject<NavigatedWithinDocumentResponse>()
                            );
                            break;

                        case "Page.frameDetached":
                            OnFrameDetached(
                                session,
                                e.MessageData.ToObject<PageFrameDetachedResponse>(),
                                sequence
                            );
                            break;

                        case "Page.frameStartedLoading":
                            OnFrameStartedLoading(
                                session,
                                e.MessageData.ToObject<BasicFrameResponse>()
                            );
                            break;

                        case "Page.frameStoppedLoading":
                            OnFrameStoppedLoading(
                                session,
                                e.MessageData.ToObject<BasicFrameResponse>()
                            );
                            break;

                        case "Runtime.executionContextCreated":
                            await OnExecutionContextCreatedAsync(
                                    e.MessageData.ToObject<RuntimeExecutionContextCreatedResponse>().Context,
                                    sender as CDPSession
                                )
                                .ConfigureAwait(false);
                            break;

                        case "Runtime.executionContextDestroyed":
                            OnExecutionContextDestroyed(
                                e.MessageData.ToObject<RuntimeExecutionContextDestroyedResponse>().ExecutionContextId,
                                sender as CDPSession
                            );
                            break;
                        case "Runtime.executionContextsCleared":
                            OnExecutionContextsCleared(sender as CDPSession);
                            break;
                        case "Page.lifecycleEvent":
                            OnLifeCycleEvent(
                                session,
                                e.MessageData.ToObject<LifecycleEventResponse>()
                            );
                            break;
                        case "Audits.issueAdded":
                            OnIssueAdded(e.MessageData.ToObject<AuditsIssueAddedResponse>());
                            break;
                    }
                }
                catch (Exception ex)
                {
                    var message =
                        $"Connection failed to process {e.MessageID}. {ex.Message}. {ex.StackTrace}";
                    _logger.ErrorWithException(ex, message);
                    Client.Close(message);
                }
            });
        }

        private void OnFrameStartedLoading(CDPSession session, BasicFrameResponse e)
        {
            var frame = FrameOf(session, e.FrameId);
            frame?.OnLoadingStarted();
        }

        private void OnFrameStoppedLoading(CDPSession session, BasicFrameResponse e)
        {
            var frame = FrameOf(session, e.FrameId);
            if (frame != null)
            {
                frame.OnLoadingStopped();
                LifecycleEvent?.Invoke(this, new FrameEventArgs(frame));
            }
        }

        private void OnLifeCycleEvent(CDPSession session, LifecycleEventResponse e)
        {
            var frame = FrameOf(session, e.FrameId);
            if (frame != null)
            {
                frame.OnLifecycleEvent(e.LoaderId, e.Name);
                LifecycleEvent?.Invoke(this, new FrameEventArgs(frame));
            }
        }

        private void OnIssueAdded(AuditsIssueAddedResponse e)
        {
            if (e?.Issue == null)
            {
                return;
            }

            var issue = new Issue { Code = e.Issue.Code, Details = e.Issue.Details };

            Page.OnIssue(new IssueEventArgs(issue));
        }

        private void OnExecutionContextsCleared(CDPSession session)
        {
            foreach (var key in _contextIdToContext.Keys)
            {
                var context = _contextIdToContext[key];
                if (context.Client != session)
                {
                    continue;
                }

                context.World?.ClearContext(context);

                _contextIdToContext.TryRemove(key, out var _);
            }
        }

        private void OnExecutionContextDestroyed(int contextId, CDPSession session)
        {
            var key = $"{session.Id}:{contextId}";
#pragma warning disable CA2000
            if (_contextIdToContext.TryRemove(key, out var context))
#pragma warning restore CA2000
            {
                context.World?.ClearContext(context);
            }
        }

        private async Task OnExecutionContextCreatedAsync(
            ContextPayload contextPayload,
            ICDPSession session
        )
        {
            var frameId = contextPayload.AuxData?.FrameId;
            var frame = !string.IsNullOrEmpty(frameId)
                ? await FrameTree.GetFrameAsync(frameId).ConfigureAwait(false)
                : null;
            IsolatedWorld world = null;

            if (frame != null)
            {
                if (frame.Client != session || !BelongsTo(frame, (CDPSession)session))
                {
                    return;
                }

                if (contextPayload.AuxData?.IsDefault == true)
                {
                    world = frame.MainWorld;
                }
                else if (contextPayload.Name == UtilityWorldName)
                {
                    // In case of multiple sessions to the same target, there's a race between
                    // connections so we might end up creating multiple isolated worlds.
                    // We can use either.
                    world = frame.PuppeteerWorld;
                }
                else if (IsExtensionOrigin(contextPayload.Origin))
                {
                    var extId = ExtractExtensionId(contextPayload.Origin);

                    if (extId == null)
                    {
                        _logger.ErrorParsingExtensionId(contextPayload.Origin);
                        return;
                    }

                    if (!frame.ExtensionWorlds.TryGetValue(extId, out world))
                    {
                        world = new IsolatedWorld(frame, null, TimeoutSettings, false);
                        world.SetWorldId(extId);
                        world.SetOrigin(contextPayload.Origin);
                        frame.ExtensionWorlds[extId] = world;
                    }

                    // Populate the browser's extension cache so GetExtension() can resolve
                    // synchronously for extensions not installed via PuppeteerSharp.
                    ((CdpBrowser)((IPage)Page).Browser).PrefetchExtension(extId);
                }
            }

            // If there is no world, the context is not meant to be handled by us.
            if (world == null)
            {
                return;
            }

            // The session of the event, not the one of the frame, which can change meanwhile.
            var context = new ExecutionContext((CDPSession)session, contextPayload, world);
            if (!world.SetContext(context))
            {
                await context.DisposeAsync().ConfigureAwait(false);
                return;
            }

            var key = $"{session.Id}:{contextPayload.Id}";
            _contextIdToContext[key] = context;
        }

        private void OnFrameDetached(CDPSession session, PageFrameDetachedResponse e, long sequence)
        {
            var frame = GetFrame(e.FrameId);
            if (frame == null)
            {
                return;
            }

            // The detachment is reported on the session of the frame or on the
            // session of one of its ancestors.
            var ancestor = frame;
            while (ancestor != null && !BelongsTo(ancestor, session))
            {
                ancestor = ancestor.ParentFrame as CdpFrame;
            }

            if (ancestor == null)
            {
                return;
            }

            if (e.Reason == FrameDetachedReason.Remove)
            {
                RemoveFramesRecursively(frame);
            }
            else if (e.Reason == FrameDetachedReason.Swap)
            {
                frame.SwapSequence = sequence;
                FrameSwapped?.Invoke(frame, new FrameEventArgs(frame));
                frame.OnSwapped();
            }
        }

        private async Task OnFrameNavigatedAsync(
            CDPSession session,
            FramePayload framePayload,
            NavigationType type
        )
        {
            var isMainFrame = string.IsNullOrEmpty(framePayload.ParentId);
            var knownFrame = GetFrame(framePayload.Id);

            // A frame navigation is reported on the session of the frame. A new main
            // frame is reported on the session of the page.
            if (
                knownFrame != null
                    ? !BelongsTo(knownFrame, session)
                    : isMainFrame && session != Client
            )
            {
                return;
            }

            var frame = isMainFrame
                ? MainFrame
                : await FrameTree.GetFrameAsync(framePayload.Id).ConfigureAwait(false);

            if (!isMainFrame && !BelongsTo((CdpFrame)frame, session))
            {
                return;
            }

            Contract.Assert(
                isMainFrame || frame != null,
                "We either navigate top level or have old version of the navigated frame"
            );

            // The frame has committed a new document.
            NetworkManager.FrameNavigated(
                framePayload.Id,
                framePayload.LoaderId,
                framePayload.Url,
                isMainFrame
            );

            // Detach all child frames first.
            if (frame != null)
            {
                while (frame.ChildFrames.Count > 0)
                {
                    RemoveFramesRecursively(frame.ChildFrames.First() as Frame);
                }
            }

            // Update or create main frame.
            if (isMainFrame)
            {
                if (frame != null)
                {
                    FrameTree.RemoveFrame(frame);
                    frame.Id = framePayload.Id;
                }
                else
                {
                    // Initial main frame navigation.
                    frame = new CdpFrame(this, framePayload.Id, null, Client);
                }

                FrameTree.AddFrame((CdpFrame)frame);
            }

            // Update frame payload.
            frame.Navigated(framePayload);
            frame.OnFrameNavigated(new FrameNavigatedEventArgs(frame, type));
            FrameNavigated?.Invoke(this, new FrameNavigatedEventArgs(frame, type));
            FrameNavigatedNewDocument?.Invoke(this, new FrameEventArgs(frame));
        }

        private void OnFrameNavigatedWithinDocument(
            CDPSession session,
            NavigatedWithinDocumentResponse e
        )
        {
            var frame = FrameOf(session, e.FrameId);
            if (frame != null)
            {
                frame.NavigatedWithinDocument(e.Url);

                frame.OnFrameNavigated(
                    new FrameNavigatedEventArgs(
                        frame,
                        NavigationType.Navigation,
                        navigatedWithinDocument: true
                    )
                );
                FrameNavigated?.Invoke(
                    this,
                    new FrameNavigatedEventArgs(
                        frame,
                        NavigationType.Navigation,
                        navigatedWithinDocument: true
                    )
                );
                FrameNavigatedWithinDocument?.Invoke(this, new FrameEventArgs(frame));
            }
        }

        private void RemoveFramesRecursively(Frame frame)
        {
            while (frame.ChildFrames.Count != 0)
            {
                RemoveFramesRecursively(frame.ChildFrames.First() as Frame);
            }

            FrameTree.RemoveFrame(frame);
            NetworkManager.FrameDetached(frame.Id);
            FrameDetached?.Invoke(this, new FrameEventArgs(frame));

            // Needs to be last to ensure events are dispatched before
            // any per-frame cleanup runs. Mirrors upstream PR #14430.
            frame.Detach();
        }

        private void OnFrameAttached(CDPSession session, PageFrameAttachedResponse frameAttached) =>
            OnFrameAttached(session, frameAttached.FrameId, frameAttached.ParentFrameId);

        private void OnFrameAttached(CDPSession session, string frameId, string parentFrameId)
        {
            var frame = GetFrame(frameId);
            if (frame != null)
            {
                // The session of a known frame only changes when the target manager
                // reports that the target of the frame is attached or gone. If an OOP
                // iframe becomes a normal iframe again, its target is gone before this
                // event arrives (see OnDetachedFromTarget).
                return;
            }

            var parentFrame = GetFrame(parentFrameId);
            var targetSession = TargetSession(frameId);
            if (targetSession != session && parentFrame != null && !BelongsTo(parentFrame, session))
            {
                // A frame is reported on the session of its target or on the session
                // of its parent frame.
                return;
            }

            frame = new CdpFrame(this, frameId, parentFrameId, targetSession ?? session);
            FrameTree.AddFrame(frame);

            // OnAttachedToTarget runs on another thread. It misses the frame if it looks for it
            // before AddFrame, even if its target was published after TargetSession was read
            // above. Upstream cannot interleave the two.
            var attachedSession = TargetSession(frameId);
            if (attachedSession != null && attachedSession != frame.Client)
            {
                frame.UpdateClient(attachedSession);
            }

            FrameAttached?.Invoke(this, new FrameEventArgs(frame));
        }

        private async Task HandleFrameTreeResponseAsync(
            CDPSession session,
            Task<PageGetFrameTreeResponse> getFrameTreeTask
        )
        {
            try
            {
                var response = await getFrameTreeTask.ConfigureAwait(false);
                await HandleFrameTreeAsync(session, response.FrameTree).ConfigureAwait(false);
            }
            finally
            {
                _frameTreeHandled.TrySetResult(true);
            }
        }

        private Task AddExposedFunctionBindingsAsync(CDPSession session, CdpFrame frame) =>
            Task.WhenAll(
                _bindings
                    .Select(binding =>
                        // AddExposedFunctionBindingAsync skips a frame that has not reported that
                        // it started loading. An out-of-process frame has a document to load, and
                        // its preload scripts define the functions, so only the CDP bindings are
                        // missing. Deliberately unlike upstream, which skips the bindings too.
                        frame != null
                        && (session == Client || frame.HasStartedLoading)
                            ? frame.AddExposedFunctionBindingAsync(binding)
                            : session.SendAsync(
                                "Runtime.addBinding",
                                new RuntimeAddBindingRequest
                                {
                                    Name = BindingUtils.CdpBindingPrefix + binding.Name,
                                }
                            )
                    )
                    .ToArray()
            );

        private async Task HandleFrameTreeAsync(CDPSession session, PageGetFrameTree frameTree)
        {
            var parentId = GetParentFrameId(session, frameTree.Frame.Id, frameTree.Frame.ParentId);
            if (!string.IsNullOrEmpty(parentId))
            {
                OnFrameAttached(session, frameTree.Frame.Id, parentId);
            }

            bool navigatedReceived;
            lock (_frameNavigatedReceived)
            {
                navigatedReceived = NavigatedFrames(session).Remove(frameTree.Frame.Id);
            }

            // A child frame that was not attached above belongs to another session. Upstream
            // asserts there. Waiting for it here would block the events that could add it.
            if (
                !navigatedReceived
                && (
                    string.IsNullOrEmpty(frameTree.Frame.ParentId)
                    || GetFrame(frameTree.Frame.Id) != null
                )
            )
            {
                await OnFrameNavigatedAsync(session, frameTree.Frame, NavigationType.Navigation)
                    .ConfigureAwait(false);
            }

            if (frameTree.ChildFrames != null)
            {
                foreach (var child in frameTree.ChildFrames)
                {
                    await HandleFrameTreeAsync(session, child).ConfigureAwait(false);
                }
            }
        }

        private async Task ForEachFrameAsync(Func<CdpFrame, Task> action)
        {
            await Task.WhenAll(
                    GetFrames()
                        .Select(async frame =>
                        {
                            var cdpFrame = (CdpFrame)frame;

                            // The client can change while the action is in progress.
                            var isOopFrame = cdpFrame.IsOopFrame();
                            try
                            {
                                await action(cdpFrame).ConfigureAwait(false);
                            }
                            catch (Exception ex)
                                when (cdpFrame.Detached || (isOopFrame && IsSessionGoneError(ex)))
                            {
                                // Only an out-of-process frame has a session of its own to lose.
                                // Losing it mid-call, or detaching the frame after GetFrames()
                                // listed it, must not fail the whole fan-out.
                            }
                        })
                )
                .ConfigureAwait(false);
        }

        private async Task AddScriptToUnknownSessionAsync(
            CDPSession client,
            CdpPreloadScript preloadScript
        )
        {
            try
            {
                await preloadScript.AddToSessionAsync(client).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsSessionGoneError(ex))
            {
                // Only an out-of-process frame has a session of its own to lose.
            }
        }

        private async Task RemoveScriptFromSessionAsync(
            CDPSession client,
            CdpPreloadScript preloadScript
        )
        {
            var registration = preloadScript.GetIdForSession(client);
            if (registration == null)
            {
                return;
            }

            try
            {
                var identifier = await registration.ConfigureAwait(false);
                await client
                    .SendAsync(
                        "Page.removeScriptToEvaluateOnNewDocument",
                        new PageRemoveScriptToEvaluateOnNewDocumentRequest
                        {
                            Identifier = identifier,
                        }
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.ErrorMessage(ex.ToString());
            }
        }

        private async Task CreateIsolatedWorldAsync(CDPSession session, string name)
        {
            var key = $"{session.Id}:{name}";
            if (_isolatedWorlds.Contains(key))
            {
                return;
            }

            _isolatedWorlds.Add(key);
            await session
                .SendAsync(
                    "Page.addScriptToEvaluateOnNewDocument",
                    new PageAddScriptToEvaluateOnNewDocumentRequest
                    {
                        Source = $"//# sourceURL={ExecutionContext.EvaluationScriptUrl}",
                        WorldName = name,
                    }
                )
                .ConfigureAwait(false);

            try
            {
                await Task.WhenAll(
                        GetFrames()
                            .Where(frame => frame.Client == session)
                            .Select(frame =>
                                session.SendAsync(
                                    "Page.createIsolatedWorld",
                                    new PageCreateIsolatedWorldRequest
                                    {
                                        FrameId = frame.Id,
                                        GrantUniveralAccess = true,
                                        WorldName = name,
                                    }
                                )
                            )
                    )
                    .ConfigureAwait(false);
            }
            catch (PuppeteerException ex)
            {
                _logger.ErrorMessage(ex.ToString());
            }
        }

        private async Task OnClientDisconnectAsync(CDPSession client)
        {
            try
            {
                var mainFrame = FrameTree.MainFrame;
                if (mainFrame == null)
                {
                    return;
                }

                // If the disconnected client is not the current one, it means a swap
                // has already happened.
                if (Client != client)
                {
                    return;
                }

                if (Client.Connection.IsClosed || Page.IsClosed)
                {
                    // On connection disconnected or the page closed, we know
                    // that activation will not happen.
                    RemoveFramesRecursively(mainFrame);
                    return;
                }

                foreach (var child in mainFrame.ChildFrames)
                {
                    RemoveFramesRecursively(child as Frame);
                }

                var swappedTcs = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );

                void OnFrameSwapped(object sender, EventArgs e) => swappedTcs.TrySetResult(true);
                void OnPageClosed(object sender, EventArgs e) =>
                    swappedTcs.TrySetException(new PuppeteerException("Page closed"));

                using var subscriptions = new DisposableActionsStack();
                mainFrame.FrameSwappedByActivation += OnFrameSwapped;
                subscriptions.Defer(() => mainFrame.FrameSwappedByActivation -= OnFrameSwapped);
                Page.Close += OnPageClosed;
                subscriptions.Defer(() => Page.Close -= OnPageClosed);

                try
                {
                    await swappedTcs.Task.ConfigureAwait(false);
                }
                catch
                {
                    RemoveFramesRecursively(mainFrame);
                }
            }
            catch (Exception e)
            {
                _logger.ErrorWhileDisconnecting(e);
            }
        }
    }
}
