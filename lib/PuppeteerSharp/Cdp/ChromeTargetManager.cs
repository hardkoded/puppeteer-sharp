using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.Cdp
{
    internal class ChromeTargetManager : ITargetManager, IDisposable
    {
        private readonly List<string> _ignoredTargets = new();

        // Upstream runs on one thread. Here the attach handlers continue after an await on any
        // thread, so checking and changing the service worker targets must be one step.
        private readonly object _serviceWorkerTargetsLock = new();
        private readonly Connection _connection;
        private readonly Func<TargetInfo, CDPSession, CDPSession, CdpTarget> _targetFactoryFunc;
        private readonly Func<Target, bool> _targetFilterFunc;
        private readonly ILogger<ChromeTargetManager> _logger;
        private readonly AsyncDictionaryHelper<string, CdpTarget> _attachedTargetsByTargetId = new(
            "Target {0} not found"
        );
        private readonly ConcurrentDictionary<string, CdpTarget> _attachedTargetsBySessionId =
            new();
        private readonly ConcurrentDictionary<string, TargetInfo> _discoveredTargetsByTargetId =
            new();
        private readonly TaskCompletionSource<bool> _initializeCompletionSource = new();
        private readonly DisposableActionsStack _subscriptions = new();
        private readonly ConcurrentDictionary<
            ICDPSession,
            DisposableActionsStack
        > _attachmentSubscriptions = new();

        // IDs of tab targets detected while running the initial Target.setAutoAttach
        // request. These are the targets whose initialization we want to await for
        // before resolving puppeteer.connect() or launch() to avoid flakiness.
        // Whenever a sub-target whose parent is a tab target is attached, we remove
        // the tab target from this list. Once the list is empty, we resolve the
        // initializeDeferred.
        private readonly ConcurrentSet<string> _targetsIdsForInit = [];

        private readonly ConcurrentDictionary<CDPSession, TargetInfo> _networkConditionsSessions =
            new();

        private string[] _blockList;
        private string[] _allowList;

        // This is false until the connection-level Target.setAutoAttach request is
        // done. It indicates whether we are running the initial auto-attach step or
        // if we are handling targets after that.
        private bool _initialAttachDone;

        public ChromeTargetManager(
            Connection connection,
            Func<TargetInfo, CDPSession, CDPSession, CdpTarget> targetFactoryFunc,
            Func<Target, bool> targetFilterFunc,
            string[] blockList = null,
            string[] allowList = null
        )
        {
            if (blockList is { Length: > 0 } && allowList is { Length: > 0 })
            {
                throw new PuppeteerException("Cannot specify both blocklist and allowlist");
            }

            ValidateUrlPatterns(blockList);
            ValidateUrlPatterns(allowList);

            _connection = connection;
            _targetFilterFunc = targetFilterFunc;
            _targetFactoryFunc = targetFactoryFunc;
            _blockList = blockList;
            _allowList = allowList;
            _logger = _connection.LoggerFactory.CreateLogger<ChromeTargetManager>();
            _connection.MessageReceived += OnMessageReceived;
            _subscriptions.Defer(() => _connection.MessageReceived -= OnMessageReceived);
            _connection.SessionDetached += Connection_SessionDetached;
            _subscriptions.Defer(() => _connection.SessionDetached -= Connection_SessionDetached);
        }

        public event EventHandler<TargetChangedArgs> TargetAvailable;

        public event EventHandler<TargetChangedArgs> TargetGone;

        public event EventHandler<TargetChangedArgs> TargetChanged;

        public event EventHandler<TargetChangedArgs> TargetDiscovered;

        public AsyncDictionaryHelper<string, CdpTarget> GetAvailableTargets() =>
            _attachedTargetsByTargetId;

        public IReadOnlyCollection<CdpCDPSession> GetAttachedSessions(string targetId) =>
            _attachedTargetsBySessionId
                .Where(pair => pair.Value.TargetId == targetId)
                .Select(pair => _connection.GetSession(pair.Key))
                .Where(session => session != null)
                .ToArray();

        public CdpTarget GetFrameTarget(string frameId)
        {
            if (
                !_attachedTargetsByTargetId.TryGetValue(frameId, out var target)
                || target.TargetInfo.Type != TargetType.IFrame
                || target.Session == null
            )
            {
                return null;
            }

            return target;
        }

        public async Task InitializeAsync()
        {
            await _connection
                .SendAsync(
                    "Target.setDiscoverTargets",
                    new TargetSetDiscoverTargetsRequest
                    {
                        Discover = true,
                        Filter =
                        [
                            new TargetSetDiscoverTargetsRequest.DiscoverFilter()
                            {
                                Type = "tab",
                                Exclude = true,
                            },
                            new TargetSetDiscoverTargetsRequest.DiscoverFilter(),
                        ],
                    }
                )
                .ConfigureAwait(false);

            // Exclude page targets from connection-level auto-attach so we attach to the
            // owning tab first. The tab session then auto-attaches to its page child via
            // the session-level setAutoAttach below, establishing the browser -> tab ->
            // page session hierarchy. Page._tabId depends on this hierarchy (and Chrome's
            // Extensions.triggerAction rejects targetIds that are not tab targets).
            await _connection
                .SendAsync(
                    "Target.setAutoAttach",
                    new TargetSetAutoAttachRequest()
                    {
                        WaitForDebuggerOnStart = true,
                        Flatten = true,
                        AutoAttach = true,
                        Filter = new[]
                        {
                            new TargetSetDiscoverTargetsRequest.DiscoverFilter()
                            {
                                Type = "page",
                                Exclude = true,
                            },
                            new TargetSetDiscoverTargetsRequest.DiscoverFilter(),
                        },
                    }
                )
                .ConfigureAwait(false);

            _initialAttachDone = true;
            FinishInitializationIfReady();

            await _initializeCompletionSource.Task.ConfigureAwait(false);
        }

        public IReadOnlyCollection<string> GetDiscoveredTargetIds() =>
            _discoveredTargetsByTargetId.Keys.ToArray();

        public async Task DestroyExtensionServiceWorkerTargetsAsync(
            string extensionId,
            IReadOnlyCollection<string> existingTargetIds = null
        )
        {
            var targetIds = _discoveredTargetsByTargetId
                .Where(kvp =>
                    (existingTargetIds == null || existingTargetIds.Contains(kvp.Key))
                    && kvp.Value.Type == TargetType.ServiceWorker
                    && kvp.Value.Url.Contains(extensionId)
                )
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var targetId in targetIds)
            {
                _ignoredTargets.Add(targetId);
            }

            await Task.WhenAll(
                    targetIds.Select(targetId =>
                        OnTargetDestroyedAsync(
                            "Target.targetDestroyed",
                            new TargetDestroyedResponse { TargetId = targetId }
                        )
                    )
                )
                .ConfigureAwait(false);
        }

        public IEnumerable<ITarget> GetChildTargets(ITarget target) => target.ChildTargets;

        public bool IsUrlAllowed(string url)
        {
            var blockList = _blockList;
            var allowList = _allowList;
            var hasBlockList = blockList is { Length: > 0 };
            var hasAllowList = allowList is { Length: > 0 };

            if (!hasBlockList && !hasAllowList)
            {
                return true;
            }

            // Always allow internal or setup pages
            if (string.IsNullOrEmpty(url) || url == "about:blank")
            {
                return true;
            }

            if (hasBlockList)
            {
                foreach (var pattern in blockList)
                {
                    if (MatchesUrlPattern(url, pattern))
                    {
                        return false;
                    }
                }
            }

            if (hasAllowList)
            {
                foreach (var pattern in allowList)
                {
                    if (MatchesUrlPattern(url, pattern))
                    {
                        return true;
                    }
                }

                return false;
            }

            return true;
        }

        public async Task SetNetworkConditionsAsync(NetworkRestrictions restrictions)
        {
            var blockList = restrictions?.BlockList;
            var allowList = restrictions?.Allowlist;

            if (blockList is { Length: > 0 } && allowList is { Length: > 0 })
            {
                throw new PuppeteerException("Cannot specify both blocklist and allowlist");
            }

            ValidateUrlPatterns(blockList);
            ValidateUrlPatterns(allowList);

            var wasActive = HasNetworkRules();
            _blockList = blockList;
            _allowList = allowList;
            var isActive = HasNetworkRules();

            if (isActive && !wasActive)
            {
                await AttachToServiceWorkersAsync().ConfigureAwait(false);
            }

            if (isActive || wasActive)
            {
                await ReapplyNetworkConditionsAsync(wasActive && !isActive).ConfigureAwait(false);
            }
        }

        public void Dispose()
        {
            _subscriptions.Dispose();
            foreach (var subscriptions in _attachmentSubscriptions.Values)
            {
                subscriptions.Dispose();
            }

            _attachmentSubscriptions.Clear();
        }

        private static void ValidateUrlPatterns(string[] patterns)
        {
            if (patterns == null)
            {
                return;
            }

            foreach (var pattern in patterns)
            {
                // Basic validation to catch common URLPattern syntax errors (e.g., unbalanced parentheses).
                // .NET has no native URLPattern API, so this only checks a subset of URLPattern invariants.
                // The URLPattern spec rejects patterns with unbalanced parentheses.
                var depth = 0;
                foreach (var c in pattern)
                {
                    if (c == '(')
                    {
                        depth++;
                    }
                    else if (c == ')')
                    {
                        depth--;
                        if (depth < 0)
                        {
                            throw new PuppeteerException(
                                $"Invalid URLPattern: '{pattern}'. Unbalanced parentheses."
                            );
                        }
                    }
                }

                if (depth != 0)
                {
                    throw new PuppeteerException(
                        $"Invalid URLPattern: '{pattern}'. Unbalanced parentheses."
                    );
                }
            }
        }

        private static bool MatchesUrlPattern(string url, string pattern)
        {
            // Convert URLPattern glob syntax to a regex pattern.
            // Supported wildcards: * matches any sequence of characters (within segment),
            // and the leading *:// matches any scheme.
            // This is a simplified implementation covering the common cases used in tests.
            var regexPattern = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$";
            return Regex.IsMatch(url, regexPattern, RegexOptions.IgnoreCase);
        }

        private void OnMessageReceived(object sender, MessageEventArgs e)
        {
            try
            {
                switch (e.MessageID)
                {
                    case "Target.attachedToTarget":
                        _ = OnAttachedToTargetHandlingExceptionsAsync(
                            sender,
                            e.MessageID,
                            e.MessageData.ToObject<TargetAttachedToTargetResponse>()
                        );
                        return;

                    case "Target.detachedFromTarget":
                        OnDetachedFromTarget(
                            sender,
                            e.MessageData.ToObject<TargetDetachedFromTargetResponse>()
                        );
                        return;

                    case "Target.targetCreated":
                        OnTargetCreated(e.MessageData.ToObject<TargetCreatedResponse>());
                        return;

                    case "Target.targetDestroyed":
                        _ = OnTargetDestroyedAsync(
                            e.MessageID,
                            e.MessageData.ToObject<TargetDestroyedResponse>()
                        );
                        return;

                    case "Target.targetInfoChanged":
                        OnTargetInfoChanged(e.MessageData.ToObject<TargetCreatedResponse>());
                        return;
                }
            }
            catch (Exception ex)
            {
                HandleExceptionOnMessageReceived(e.MessageID, ex);
            }
        }

        private void Connection_SessionDetached(object sender, SessionEventArgs e)
        {
            RemoveAttachmentListeners(e.Session);
            if (e.Session is CDPSession cdpSession)
            {
                _networkConditionsSessions.TryRemove(cdpSession, out _);
            }
        }

        private void SetupAttachmentListeners(ICDPSession session)
        {
            var subscriptions = new DisposableActionsStack();
            session.MessageReceived += OnMessageReceived;
            subscriptions.Defer(() => session.MessageReceived -= OnMessageReceived);
            if (!_attachmentSubscriptions.TryAdd(session, subscriptions))
            {
                subscriptions.Dispose();
                throw new PuppeteerException(
                    "Attachment listeners already set up for this session."
                );
            }
        }

        private void RemoveAttachmentListeners(ICDPSession session)
        {
            if (
                session != null
                && _attachmentSubscriptions.TryRemove(session, out var subscriptions)
            )
            {
                subscriptions.Dispose();
            }
        }

        private void OnTargetCreated(TargetCreatedResponse e)
        {
            _discoveredTargetsByTargetId[e.TargetInfo.TargetId] = e.TargetInfo;

            TargetDiscovered?.Invoke(this, new TargetChangedArgs { TargetInfo = e.TargetInfo });

            if (e.TargetInfo.Type == TargetType.Browser && e.TargetInfo.Attached)
            {
                if (_attachedTargetsByTargetId.ContainsKey(e.TargetInfo.TargetId))
                {
                    return;
                }

                var target = _targetFactoryFunc(e.TargetInfo, null, null);
                target.Initialize();
                _attachedTargetsByTargetId.AddItem(e.TargetInfo.TargetId, target);
            }
        }

        private async Task OnTargetDestroyedAsync(string messageId, TargetDestroyedResponse e)
        {
            try
            {
                TargetInfo targetInfo;
                CdpTarget target = null;

                lock (_serviceWorkerTargetsLock)
                {
                    _discoveredTargetsByTargetId.TryRemove(e.TargetId, out targetInfo);

                    if (targetInfo?.Type == TargetType.ServiceWorker)
                    {
                        _attachedTargetsByTargetId.TryRemove(e.TargetId, out target);
                    }
                }

                FinishInitializationIfReady(e.TargetId);

                // Special case for service workers: report TargetGone event when
                // the worker is destroyed.
                if (target != null)
                {
                    TargetGone?.Invoke(
                        this,
                        new TargetChangedArgs { Target = target, TargetInfo = targetInfo }
                    );
                }
            }
            catch (Exception ex)
            {
                HandleExceptionOnMessageReceived(messageId, ex);
            }
        }

        private void OnTargetInfoChanged(TargetCreatedResponse e)
        {
            _discoveredTargetsByTargetId[e.TargetInfo.TargetId] = e.TargetInfo;

            if (
                _ignoredTargets.Contains(e.TargetInfo.TargetId)
                || !_attachedTargetsByTargetId.TryGetValue(e.TargetInfo.TargetId, out var target)
                || !e.TargetInfo.Attached
            )
            {
                return;
            }

            var previousURL = target.TargetInfo.Url;
            var previousSubtype = target.Subtype;
            var wasInitialized = target.IsInitialized;

            if (IsPageTargetBecomingPrimary(target, e.TargetInfo))
            {
                var session = target.Session;
                session.ParentSession?.OnSwapped(session);
            }

            target.TargetInfoChanged(e.TargetInfo);

            if (
                wasInitialized
                && (previousURL != target.TargetInfo.Url || previousSubtype != target.Subtype)
            )
            {
                TargetChanged?.Invoke(
                    this,
                    new TargetChangedArgs { Target = target, TargetInfo = e.TargetInfo }
                );
            }
        }

        private bool IsPageTargetBecomingPrimary(CdpTarget target, TargetInfo newTargetInfo) =>
            target.Type == TargetType.Page
            && !string.IsNullOrEmpty(target.TargetInfo.Subtype)
            && string.IsNullOrEmpty(newTargetInfo.Subtype);

        private bool HasNetworkRules() =>
            (_blockList != null && _blockList.Length > 0)
            || (_allowList != null && _allowList.Length > 0);

        // Registers a service worker session that is kept open so that the session is visible to the
        // manager's bookkeeping and the worker target reuses it instead of opening a second one.
        private void AttachServiceWorkerTarget(
            TargetInfo targetInfo,
            CDPSession session,
            CDPSession parentSession
        )
        {
            bool isExistingTarget;
            CdpTarget target;

            lock (_serviceWorkerTargetsLock)
            {
                // Chrome might have destroyed the worker while the caller awaited.
                if (!_discoveredTargetsByTargetId.ContainsKey(targetInfo.TargetId))
                {
                    session.FlushEarlyMessages();
                    return;
                }

                isExistingTarget = _attachedTargetsByTargetId.TryGetValue(
                    targetInfo.TargetId,
                    out target
                );

                if (!isExistingTarget)
                {
                    target = _targetFactoryFunc(targetInfo, session, parentSession);
                }

                SetupAttachmentListeners(session);

                if (isExistingTarget)
                {
                    target.SetSession((CdpCDPSession)session);
                }
                else
                {
                    target.Initialize();
                    _attachedTargetsByTargetId.AddItem(targetInfo.TargetId, target);
                }
            }

            _attachedTargetsBySessionId.TryAdd(session.Id, target);
            GetParentTarget(parentSession)?.AddChildTarget(target);

            if (!isExistingTarget)
            {
                TargetAvailable?.Invoke(this, new TargetChangedArgs { Target = target });
            }
        }

        private async Task SilentDetachAsync(CDPSession session, ICDPConnection parentConnection)
        {
            try
            {
                await session.SendAsync("Runtime.runIfWaitingForDebugger").ConfigureAwait(false);

                // We don't use session.Detach() because that dispatches all commands on
                // the connection instead of the parent session.
                await parentConnection
                    .SendAsync(
                        "Target.detachFromTarget",
                        new TargetDetachFromTargetRequest { SessionId = session.Id }
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.SilentDetachFailed(ex);
            }
        }

        private CdpTarget GetParentTarget(ICDPConnection parentConnection) =>
            parentConnection is CdpCDPSession parentSession
                ? parentSession.Target as CdpTarget
                : null;

        private async Task OnAttachedToTargetAsync(object sender, TargetAttachedToTargetResponse e)
        {
            var parentConnection = sender as ICDPConnection;
            var parentSession = sender as CDPSession;

            var targetInfo = e.TargetInfo;
            var session = _connection.GetSession(e.SessionId)
                ?? throw new PuppeteerException($"Session {e.SessionId} was not created.");

            if (!_connection.IsAutoAttached(targetInfo.TargetId))
            {
                _networkConditionsSessions[session] = targetInfo;
                await MaybeSetupNetworkBlockListAsync(session, targetInfo).ConfigureAwait(false);
                return;
            }

            // If we connect to a browser that is already open,
            // immediately detach from any non-service-worker target that violates
            // the blocklist/allowlist. Service workers are handled below so that
            // network restrictions stay attached for requests they issue or forward
            // on behalf of controlled pages without exposing disallowed worker targets.
            if (
                !_initialAttachDone
                && targetInfo.Type != TargetType.ServiceWorker
                && !IsUrlAllowed(targetInfo.Url)
            )
            {
                await SilentDetachAsync(session, parentConnection).ConfigureAwait(false);
                return;
            }

            if (targetInfo.Type == TargetType.ServiceWorker)
            {
                // A disallowed worker keeps its session when it already exists: it is either an
                // already exposed target or, while connecting, a pre-existing worker. Network
                // restrictions stay attached for requests it issues or forwards on behalf of
                // controlled pages. A disallowed worker registered later is blocked.
                if (
                    !IsUrlAllowed(targetInfo.Url)
                    && !(
                        HasNetworkRules()
                        && (
                            !_initialAttachDone
                            || _attachedTargetsByTargetId.ContainsKey(targetInfo.TargetId)
                        )
                    )
                )
                {
                    await BlockServiceWorkerRegistrationAsync(session).ConfigureAwait(false);
                    return;
                }

                // When a blocklist/allowlist is configured, we stay attached to every service worker:
                // network conditions are reset when the session that set them detaches. Staying attached
                // keeps the rules enforced for requests the worker issues, including the ones it forwards
                // on behalf of controlled pages. As a consequence, the browser never idle-terminates
                // service workers while rules are configured.
                if (HasNetworkRules())
                {
                    _networkConditionsSessions[session] = targetInfo;

                    // The rules are dispatched before the worker is resumed so that requests made during
                    // install are covered as well. They are only acknowledged once the worker runs,
                    // so they are awaited after resuming it.
                    var networkConditionsSetUp = MaybeSetupNetworkBlockListAsync(
                        session,
                        targetInfo
                    );
                    try
                    {
                        await session
                            .SendAsync("Runtime.runIfWaitingForDebugger")
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        _logger.FailedToResumeServiceWorker(ex);
                    }

                    await networkConditionsSetUp.ConfigureAwait(false);

                    // An already exposed WorkerTarget proceeds to AttachServiceWorkerTarget even
                    // when its script URL is now disallowed, so the target receives the kept
                    // session. A disallowed pre-existing worker is not exposed.
                    if (
                        (
                            !IsUrlAllowed(targetInfo.Url)
                            && !_attachedTargetsByTargetId.ContainsKey(targetInfo.TargetId)
                        )
                        || _ignoredTargets.Contains(targetInfo.TargetId)
                        || !_discoveredTargetsByTargetId.ContainsKey(targetInfo.TargetId)
                    )
                    {
                        // The session is kept without a CdpWebWorker, so nothing would consume the
                        // events that worker sessions buffer. Flush to avoid unbounded growth.
                        session.FlushEarlyMessages();
                        return;
                    }

                    AttachServiceWorkerTarget(targetInfo, session, parentSession);
                    return;
                }

                await SilentDetachAsync(session, parentConnection).ConfigureAwait(false);

                CdpTarget workerTarget;
                lock (_serviceWorkerTargetsLock)
                {
                    if (
                        _attachedTargetsByTargetId.ContainsKey(targetInfo.TargetId)
                        || _ignoredTargets.Contains(targetInfo.TargetId)
                        || !_discoveredTargetsByTargetId.ContainsKey(targetInfo.TargetId)
                    )
                    {
                        return;
                    }

                    workerTarget = _targetFactoryFunc(targetInfo, null, null);
                    workerTarget.Initialize();
                    _attachedTargetsByTargetId.AddItem(targetInfo.TargetId, workerTarget);
                }

                TargetAvailable?.Invoke(this, new TargetChangedArgs { Target = workerTarget });
                return;
            }

            var isExistingTarget = _attachedTargetsByTargetId.TryGetValue(
                targetInfo.TargetId,
                out var target
            );
            if (!isExistingTarget)
            {
                target = _targetFactoryFunc(targetInfo, session, parentSession);
            }

            var parentTarget = GetParentTarget(parentConnection);

            if (_targetFilterFunc?.Invoke(target) == false)
            {
                _ignoredTargets.Add(targetInfo.TargetId);
                if (parentTarget?.TargetInfo.Type == TargetType.Tab)
                {
                    FinishInitializationIfReady(parentTarget.TargetId);
                }

                await SilentDetachAsync(session, parentConnection).ConfigureAwait(false);
                return;
            }

            if (targetInfo.Type == TargetType.Tab && !_initialAttachDone)
            {
                _targetsIdsForInit.Add(targetInfo.TargetId);
            }

            SetupAttachmentListeners(session);

            if (isExistingTarget)
            {
                session.Target = target;
                _attachedTargetsBySessionId.TryAdd(session.Id, target);
            }
            else
            {
                target.Initialize();

                _attachedTargetsByTargetId.AddItem(targetInfo.TargetId, target);
                _attachedTargetsBySessionId.TryAdd(session.Id, target);
            }

            parentTarget?.AddChildTarget(target);
            (parentSession ?? parentConnection as CDPSession)?.OnSessionReady(session);

            if (!isExistingTarget)
            {
                TargetAvailable?.Invoke(this, new TargetChangedArgs { Target = target });
            }

            if (parentTarget?.TargetInfo.Type == TargetType.Tab)
            {
                FinishInitializationIfReady(parentTarget.TargetId);
            }

            _networkConditionsSessions[session] = targetInfo;

            // The browser might be shutting down here, so we ignore potential errors.
            try
            {
                await Task.WhenAll(
                        SetAutoAttachAsync(session, targetInfo),
                        MaybeSetupNetworkBlockListAsync(session, targetInfo),
                        session.SendAsync("Runtime.runIfWaitingForDebugger")
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.FailedToSetAutoAttach(ex);
            }
        }

        private async Task SetAutoAttachAsync(CDPSession session, TargetInfo targetInfo)
        {
            try
            {
                await session
                    .SendAsync(
                        "Target.setAutoAttach",
                        new TargetSetAutoAttachRequest
                        {
                            WaitForDebuggerOnStart = true,
                            Flatten = true,
                            AutoAttach = true,
                        }
                    )
                    .ConfigureAwait(false);
            }
            finally
            {
                // The browser attaches the existing children of the target before it responds.
                // A tab without a page, such as a discarded tab or a tab that session restore
                // did not load yet, has no child to wait for.
                if (targetInfo.Type == TargetType.Tab)
                {
                    FinishInitializationIfReady(targetInfo.TargetId);
                }
            }
        }

        private async Task OnAttachedToTargetHandlingExceptionsAsync(
            object sender,
            string messageId,
            TargetAttachedToTargetResponse e
        )
        {
            try
            {
                await OnAttachedToTargetAsync(sender, e).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                HandleExceptionOnMessageReceived(messageId, ex);
            }
        }

        private void HandleExceptionOnMessageReceived(string messageId, Exception ex)
        {
            var message = $"Browser failed to process {messageId}. {ex.Message}. {ex.StackTrace}";
            _logger.ErrorWithException(ex, message);
            _connection.Close(message);
        }

        private void FinishInitializationIfReady(string targetId = null)
        {
            if (targetId != null)
            {
                _targetsIdsForInit.Remove(targetId);
            }

            // If we are still initializing it might be that we have not learned about
            // some targets yet.
            if (!_initialAttachDone)
            {
                return;
            }

            if (_targetsIdsForInit.Count == 0)
            {
                _initializeCompletionSource.TrySetResult(true);
            }
        }

        private void OnDetachedFromTarget(object sender, TargetDetachedFromTargetResponse e)
        {
            if (!_attachedTargetsBySessionId.TryRemove(e.SessionId, out var target))
            {
                return;
            }

            if (sender is CdpCDPSession parentSession)
            {
                parentSession.Target.RemoveChildTarget(target);
            }

            // A target can have several sessions, for example a service worker when
            // network rules are set, so it might already be gone or replaced.
            if (
                !_attachedTargetsByTargetId.TryGetValue(target.TargetId, out var current)
                || current != target
            )
            {
                return;
            }

            if (_attachedTargetsByTargetId.TryRemove(target.TargetId, out _))
            {
                TargetGone?.Invoke(this, new TargetChangedArgs { Target = target });
            }
        }

        // Blocks the registration of a disallowed service worker by failing every request it makes
        // (including its own main script fetch) at the Fetch layer. Using Fetch interception rather
        // than Network.emulateNetworkConditions is deliberate: a paused worker (waitForDebuggerOnStart)
        // answers no CDP command until it is resumed, so we cannot await any setup before resuming;
        // and offline emulation only sets a connectivity state that races the script fetch (and on some
        // transports stalls it instead of failing it). Fetch.enable is queued ahead of
        // runIfWaitingForDebugger on the same session (FIFO), so interception is active before the
        // worker can fetch anything, and Fetch holds each request until we fail it — no race, no stall,
        // deterministic across transports. This diverges from upstream (which uses offline emulation and
        // only exercises headless+websocket in CI, so it never hits the race/stall).
        private async Task BlockServiceWorkerRegistrationAsync(CDPSession session)
        {
            async void OnRequestPaused(object sender, MessageEventArgs e)
            {
                if (e.MessageID != "Fetch.requestPaused")
                {
                    return;
                }

                var paused = e.MessageData.ToObject<FetchRequestPausedResponse>();
                try
                {
                    await session
                        .SendAsync(
                            "Fetch.failRequest",
                            new FetchFailRequest
                            {
                                RequestId = paused.RequestId,
                                ErrorReason = "BlockedByClient",
                            }
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.FailedToFailBlockedServiceWorkerRequest(ex);
                }
            }

            session.MessageReceived += OnRequestPaused;

            // Worker sessions buffer their method-events until a consumer flushes them (so a
            // CdpWebWorker doesn't miss its init events). A blocked worker never becomes a
            // CdpWebWorker, so nothing would ever flush — and the Fetch.requestPaused event we
            // rely on here would stay buffered, leaving the worker's script fetch paused forever
            // (registration hangs). Flush now that our listener is attached so requestPaused is
            // delivered live.
            session.FlushEarlyMessages();

            try
            {
                await Task.WhenAll(
                        session.SendAsync(
                            "Fetch.enable",
                            new FetchEnableRequest
                            {
                                Patterns = [new FetchEnableRequest.Pattern("*")],
                            }
                        ),
                        session.SendAsync("Runtime.runIfWaitingForDebugger")
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.FailedToBlockServiceWorkerRegistration(ex);
            }
        }

        private async Task AttachToServiceWorkersAsync()
        {
            var trackedTargetIds = new HashSet<string>();
            foreach (var pair in _networkConditionsSessions)
            {
                if (!pair.Key.Detached)
                {
                    trackedTargetIds.Add(pair.Value.TargetId);
                }
            }

            var tasks = new List<Task>();
            foreach (var targetInfo in _discoveredTargetsByTargetId.Values)
            {
                if (
                    targetInfo.Type != TargetType.ServiceWorker
                    || trackedTargetIds.Contains(targetInfo.TargetId)
                    || _ignoredTargets.Contains(targetInfo.TargetId)
                )
                {
                    continue;
                }

                tasks.Add(CreateServiceWorkerSessionAsync(targetInfo));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
        }

        private async Task CreateServiceWorkerSessionAsync(TargetInfo targetInfo)
        {
            try
            {
                await _connection.CreateSessionAsync(targetInfo, true).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.FailedToAttachToServiceWorker(ex);
            }
        }

        private async Task ReapplyNetworkConditionsAsync(bool forceClear)
        {
            // Iterate every tracked session: workers and manually attached targets have no auto-attached session.
            var tasks = new List<Task>();
            foreach (var pair in _networkConditionsSessions)
            {
                var session = pair.Key;
                var targetInfo = pair.Value;
                if (session.Detached)
                {
                    _networkConditionsSessions.TryRemove(session, out _);
                    continue;
                }

                tasks.Add(MaybeSetupNetworkBlockListAsync(session, targetInfo, forceClear));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);
        }

        private async Task MaybeSetupNetworkBlockListAsync(
            CDPSession session,
            TargetInfo targetInfo,
            bool forceClear = false
        )
        {
            var blockList = _blockList;
            var allowList = _allowList;
            var hasBlockList = blockList is { Length: > 0 };
            var hasAllowList = allowList is { Length: > 0 };

            if (!hasBlockList && !hasAllowList && !forceClear)
            {
                return;
            }

            var matchedNetworkConditions = new List<MatchedNetworkCondition>();

            if (hasBlockList)
            {
                foreach (var pattern in blockList)
                {
                    matchedNetworkConditions.Add(
                        new MatchedNetworkCondition
                        {
                            UrlPattern = pattern,
                            Offline = true,
                            Latency = 0,
                            DownloadThroughput = -1,
                            UploadThroughput = -1,
                        }
                    );
                }
            }

            if (hasAllowList)
            {
                foreach (var pattern in allowList)
                {
                    matchedNetworkConditions.Add(
                        new MatchedNetworkCondition
                        {
                            UrlPattern = pattern,
                            Offline = false,
                            Latency = 0,
                            DownloadThroughput = -1,
                            UploadThroughput = -1,
                        }
                    );
                }

                // Block everything else
                matchedNetworkConditions.Add(
                    new MatchedNetworkCondition
                    {
                        UrlPattern = string.Empty,
                        Offline = true,
                        Latency = 0,
                        DownloadThroughput = -1,
                        UploadThroughput = -1,
                    }
                );
            }

            // Workers do not have Network enabled by default; enable it before applying rules.
            var needsNetwork =
                targetInfo.Type == TargetType.Worker
                || targetInfo.Type == TargetType.ServiceWorker
                || targetInfo.Type == TargetType.SharedWorker;

            var tasks = new List<Task>();
            if (needsNetwork)
            {
                tasks.Add(session.SendAsync("Network.enable"));
            }

            tasks.Add(
                session.SendAsync(
                    "Network.emulateNetworkConditionsByRule",
                    new NetworkEmulateNetworkConditionsByRuleRequest
                    {
                        // 'Offline' at the request level is for legacy blocklist compatibility (deprecated in Chrome 149).
                        // Blocklist: true. Allowlist: null, so the catch-all offline rule is not overridden.
                        // No rules: false, to clear any previously applied global offline state.
                        Offline = hasBlockList ? true : (hasAllowList ? null : false),
                        MatchedNetworkConditions = matchedNetworkConditions.ToArray(),

                        // URL patterns cannot match WebRTC and other P2P traffic (Chrome 161+).
                        BlockP2P = hasBlockList || hasAllowList,
                    }
                )
            );

            try
            {
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.FailedToSetupNetworkBlockList(ex);
            }
        }
    }
}
