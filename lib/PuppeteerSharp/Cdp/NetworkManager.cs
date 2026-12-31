using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.Cdp
{
    internal class NetworkManager
    {
        private readonly NetworkEventManager _networkEventManager = new();
        private readonly ILogger _logger;
        private readonly ConcurrentSet<string> _attemptedAuthentications = [];
        private readonly ConcurrentDictionary<ICDPSession, DisposableActionsStack> _clients = new();
        private readonly IFrameProvider _frameManager;
        private readonly ILoggerFactory _loggerFactory;
        private readonly bool _networkEnabled;

        // Document, script and stylesheet requests of the current document of each frame, by frame id and then
        // by URL without fragment. The first request for a URL wins, as in the DevTools Network panel. Used to
        // find a request's initiator. A frame's entry is replaced when the frame commits a navigation and
        // dropped when the frame detaches.
        private readonly Dictionary<
            string,
            Dictionary<string, CdpHttpRequest>
        > _initiatorCandidates = [];

        // The navigation request of each frame that has not committed yet, with its redirect hops, by frame id.
        // A navigation that never commits, such as a download, a 204 response or an aborted request, leaves the
        // frame's current document and its candidates in place.
        private readonly Dictionary<string, List<CdpHttpRequest>> _pendingNavigations = [];
        private readonly object _initiatorLock = new();

        private InternalNetworkConditions _emulatedNetworkConditions;
        private Dictionary<string, string> _extraHTTPHeaders;
        private Credentials _credentials;
        private bool _userRequestInterceptionEnabled;
        private bool _protocolRequestInterceptionEnabled;
        private bool? _userCacheDisabled;
        private string _userAgent;
        private UserAgentMetadata _userAgentMetadata;
        private string _platform;
        private string _acceptLanguage;
        private bool _userAgentOverrideApplied;

        /// <summary>
        /// Initializes a new instance of the <see cref="NetworkManager"/> class.
        /// </summary>
        /// <param name="frameManager">Frame manager.</param>
        /// <param name="loggerFactory">Logger factory.</param>
        /// <param name="networkEnabled">Whether network events are enabled.</param>
        internal NetworkManager(
            IFrameProvider frameManager,
            ILoggerFactory loggerFactory,
            bool networkEnabled = true
        )
        {
            _frameManager = frameManager;
            _loggerFactory = loggerFactory;
            _logger = loggerFactory.CreateLogger<NetworkManager>();
            _networkEnabled = networkEnabled;
        }

        internal event EventHandler<ResponseCreatedEventArgs> Response;

        internal event EventHandler<RequestEventArgs> Request;

        internal event EventHandler<RequestEventArgs> RequestFinished;

        internal event EventHandler<RequestEventArgs> RequestFailed;

        internal event EventHandler<RequestEventArgs> RequestServedFromCache;

        internal Dictionary<string, string> ExtraHTTPHeaders => _extraHTTPHeaders?.Clone();

        internal int NumRequestsInProgress => _networkEventManager.NumRequestsInProgress;

        internal async Task AddClientAsync(ICDPSession client)
        {
            if (!_networkEnabled || _clients.ContainsKey(client))
            {
                return;
            }

            var subscriptions = new DisposableActionsStack();
            _clients[client] = subscriptions;
            client.MessageReceived += Client_MessageReceived;
            subscriptions.Defer(() => client.MessageReceived -= Client_MessageReceived);
            client.Disconnected += Client_Disconnected;
            subscriptions.Defer(() => client.Disconnected -= Client_Disconnected);

            try
            {
                await Task.WhenAll(
                        client.SendAsync("Network.enable"),
                        ApplyExtraHTTPHeadersAsync(client),
                        ApplyNetworkConditionsAsync(client),
                        ApplyProtocolCacheDisabledAsync(client),
                        ApplyProtocolRequestInterceptionAsync(client),
                        ApplyUserAgentAsync(client)
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (CanIgnoreError(ex))
            {
                // Ignore errors for targets that don't support network operations (e.g., workers).
            }
        }

        internal void RemoveClient(CDPSession client)
        {
            if (!_clients.TryRemove(client, out var subscriptions))
            {
                return;
            }

            subscriptions.Dispose();

            // Settle pending response bodies of the session, as it no longer receives
            // loadingFinished or loadingFailed for them. A navigation can still finish
            // on another session (e.g. an OOP iframe navigating back to its parent's
            // process), unless no session remains.
            foreach (var request in _networkEventManager.Requests())
            {
                if (_clients.IsEmpty || (request.Client == client && !request.IsNavigationRequest))
                {
                    request.Response?.BodyLoadedTaskWrapper.TrySetResult(true);
                }
            }

            // Only worker sessions (dedicated workers tracked by the page, and
            // service/shared workers with their own manager) leave requests pending
            // when their session goes away. The worker is still known here: the
            // session is closed before its owner handles the target detaching.
            if (_frameManager.Worker(client) == null)
            {
                return;
            }

            foreach (var requestId in _networkEventManager.RequestIdsForClient(client))
            {
                if (client.Connection?.IsClosed == true)
                {
                    _networkEventManager.ForgetRequest(requestId);
                    _networkEventManager.Forget(requestId);
                }
                else
                {
                    AbortPendingWorkerRequest(requestId);
                }
            }
        }

        internal async Task AuthenticateAsync(Credentials credentials)
        {
            _credentials = credentials;
            var enabled = _userRequestInterceptionEnabled || _credentials != null;

            if (enabled == _protocolRequestInterceptionEnabled)
            {
                return;
            }

            _protocolRequestInterceptionEnabled = enabled;
            await ApplyToAllClientsAsync(ApplyProtocolRequestInterceptionAsync)
                .ConfigureAwait(false);
        }

        internal Task SetExtraHTTPHeadersAsync(Dictionary<string, string> extraHTTPHeaders)
        {
            _extraHTTPHeaders = [];

            foreach (var item in extraHTTPHeaders)
            {
                _extraHTTPHeaders[item.Key.ToLower(CultureInfo.CurrentCulture)] = item.Value;
            }

            return ApplyToAllClientsAsync(ApplyExtraHTTPHeadersAsync);
        }

        internal Task SetUserAgentAsync(
            string userAgent,
            UserAgentMetadata userAgentMetadata,
            string platform = null
        )
        {
            _userAgent = userAgent;
            _userAgentMetadata = userAgentMetadata;
            _platform = platform;
            return ApplyToAllClientsAsync(ApplyUserAgentAsync);
        }

        internal Task SetAcceptLanguageAsync(string acceptLanguage)
        {
            _acceptLanguage = acceptLanguage;
            return ApplyToAllClientsAsync(ApplyUserAgentAsync);
        }

        internal Task SetCacheEnabledAsync(bool enabled)
        {
            _userCacheDisabled = !enabled;
            return ApplyToAllClientsAsync(ApplyProtocolCacheDisabledAsync);
        }

        internal async Task SetRequestInterceptionAsync(bool value)
        {
            _userRequestInterceptionEnabled = value;
            var enabled = _userRequestInterceptionEnabled || _credentials != null;

            if (enabled == _protocolRequestInterceptionEnabled)
            {
                return;
            }

            _protocolRequestInterceptionEnabled = enabled;
            await ApplyToAllClientsAsync(ApplyProtocolRequestInterceptionAsync)
                .ConfigureAwait(false);
        }

        internal Task SetOfflineModeAsync(bool value)
        {
            _emulatedNetworkConditions ??= new InternalNetworkConditions();
            _emulatedNetworkConditions.Offline = value;
            return ApplyToAllClientsAsync(ApplyNetworkConditionsAsync);
        }

        internal Task EmulateNetworkConditionsAsync(NetworkConditions networkConditions)
        {
            _emulatedNetworkConditions ??= new InternalNetworkConditions();
            _emulatedNetworkConditions.Offline = networkConditions?.Offline ?? false;
            _emulatedNetworkConditions.Upload = networkConditions?.Upload ?? -1;
            _emulatedNetworkConditions.Download = networkConditions?.Download ?? -1;
            _emulatedNetworkConditions.Latency = networkConditions?.Latency ?? 0;
            return ApplyToAllClientsAsync(ApplyNetworkConditionsAsync);
        }

        /// <summary>
        /// Replaces the candidates of a frame when it commits a navigation: the requests of the previous document
        /// are dropped, and the committed navigation request, with its redirect hops, becomes the first candidate
        /// of the new document. A main frame navigation also drops the candidates of every other frame.
        /// </summary>
        /// <param name="frameId">The frame id.</param>
        /// <param name="loaderId">The loader id of the committed document.</param>
        /// <param name="url">The URL of the committed document.</param>
        /// <param name="isMainFrame">Whether the frame is the main frame.</param>
        internal void FrameNavigated(string frameId, string loaderId, string url, bool isMainFrame)
        {
            lock (_initiatorLock)
            {
                _pendingNavigations.TryGetValue(frameId, out var pending);
                if (isMainFrame)
                {
                    foreach (var id in _initiatorCandidates.Keys.ToList())
                    {
                        DropInitiatorCandidates(id);
                    }

                    _pendingNavigations.Clear();
                }
                else
                {
                    DropInitiatorCandidates(frameId);
                    _pendingNavigations.Remove(frameId);
                }

                if (
                    pending != null
                    && (
                        pending[0].Id == loaderId
                        || WithoutFragment(pending[pending.Count - 1].Url) == WithoutFragment(url)
                    )
                )
                {
                    foreach (var request in pending)
                    {
                        AddInitiatorCandidate(frameId, request);
                    }
                }
            }
        }

        /// <summary>
        /// Forgets the requests of a detached frame.
        /// </summary>
        /// <param name="frameId">The frame id.</param>
        internal void FrameDetached(string frameId)
        {
            lock (_initiatorLock)
            {
                DropInitiatorCandidates(frameId);
                _pendingNavigations.Remove(frameId);
            }
        }

        private static bool CanIgnoreError(Exception error) =>
            error is TargetClosedException
            || error.Message.Contains("Not supported")
            || error.Message.Contains("wasn't found");

        // The URL of the resource that started a request, picked as in the DevTools Network panel: the top frame
        // of the initiator stack for script initiators, otherwise the initiator URL.
        private static string InitiatorUrlOf(Initiator initiator)
        {
            if (initiator == null)
            {
                return null;
            }

            switch (initiator.Type)
            {
                case InitiatorType.Script:
                    for (var stack = initiator.Stack; stack != null; stack = stack.Parent)
                    {
                        if (stack.CallFrames is { Length: > 0 })
                        {
                            var topFrame = stack.CallFrames[0];
                            return string.IsNullOrEmpty(topFrame.Url)
                                ? null
                                : WithoutFragment(topFrame.Url);
                        }
                    }

                    return string.IsNullOrEmpty(initiator.Url)
                        ? null
                        : WithoutFragment(initiator.Url);
                case InitiatorType.Parser:
                case InitiatorType.SignedExchange:
                    return string.IsNullOrEmpty(initiator.Url)
                        ? null
                        : WithoutFragment(initiator.Url);
                default:
                    return null;
            }
        }

        private static string WithoutFragment(string url)
        {
            var index = url.IndexOf('#');
            return index == -1 ? url : url.Substring(0, index);
        }

        private void Client_Disconnected(object sender, EventArgs e)
        {
            if (sender is CDPSession client)
            {
                RemoveClient(client);
            }
        }

        /// <summary>
        /// Chrome does not send Network.loadingFailed or Network.loadingFinished for requests that are
        /// still pending when a dedicated worker is terminated. Fail them so that listeners observe the
        /// end of the request and they no longer count as in flight.
        /// </summary>
        private void AbortPendingWorkerRequest(string requestId)
        {
            var request = _networkEventManager.GetRequest(requestId);
            if (request == null)
            {
                // The request was never surfaced (e.g. still waiting for Fetch.requestPaused),
                // so only drop the buffered events.
                _networkEventManager.Forget(requestId);
                return;
            }

            request.FailureText = "net::ERR_ABORTED";
            ForgetRequest(request, true);
            RequestFailed?.Invoke(this, new RequestEventArgs(request));
        }

        private async void Client_MessageReceived(object sender, MessageEventArgs e)
        {
            try
            {
                var client = sender as CDPSession;
                switch (e.MessageID)
                {
                    case "Fetch.requestPaused":
                        await OnRequestPausedAsync(
                                client,
                                e.MessageData.ToObject<FetchRequestPausedResponse>()
                            )
                            .ConfigureAwait(false);
                        break;
                    case "Fetch.authRequired":
                        await OnAuthRequiredAsync(
                                client,
                                e.MessageData.ToObject<FetchAuthRequiredResponse>()
                            )
                            .ConfigureAwait(false);
                        break;
                    case "Network.requestWillBeSent":
                        await OnRequestWillBeSentAsync(
                                client,
                                e.MessageData.ToObject<RequestWillBeSentResponse>()
                            )
                            .ConfigureAwait(false);
                        break;
                    case "Network.requestServedFromCache":
                        OnRequestServedFromCache(
                            e.MessageData.ToObject<RequestServedFromCacheResponse>()
                        );
                        break;
                    case "Network.responseReceived":
                        OnResponseReceived(
                            client,
                            e.MessageData.ToObject<ResponseReceivedResponse>()
                        );
                        break;
                    case "Network.loadingFinished":
                        OnLoadingFinished(
                            client,
                            e.MessageData.ToObject<LoadingFinishedEventResponse>()
                        );
                        break;
                    case "Network.loadingFailed":
                        OnLoadingFailed(
                            client,
                            e.MessageData.ToObject<LoadingFailedEventResponse>()
                        );
                        break;
                    case "Network.requestWillBeSentExtraInfo":
                        OnRequestWillBeSentExtraInfo(
                            e.MessageData.ToObject<RequestWillBeSentExtraInfoResponse>()
                        );
                        break;
                    case "Network.responseReceivedExtraInfo":
                        await OnResponseReceivedExtraInfoAsync(
                                sender as CDPSession,
                                e.MessageData.ToObject<ResponseReceivedExtraInfoResponse>()
                            )
                            .ConfigureAwait(false);
                        break;
                }
            }
            catch (Exception ex)
            {
                var message =
                    $"NetworkManager failed to process {e.MessageID}. {ex.Message}. {ex.StackTrace}";
                _logger.ErrorWithException(ex, message);
                _ = ApplyToAllClientsAsync(client =>
                {
                    (client as CDPSession)?.Close(message);
                    return Task.CompletedTask;
                });
            }
        }

        private void TrackInitiator(
            CdpHttpRequest request,
            RequestWillBeSentResponse e,
            IFrame frame,
            List<IRequest> redirectChain
        )
        {
            var frameId = e.FrameId;
            if (string.IsNullOrEmpty(frameId))
            {
                return;
            }

            lock (_initiatorLock)
            {
                var previousHop =
                    e.RedirectResponse != null && redirectChain.Count > 0
                        ? redirectChain[redirectChain.Count - 1] as CdpHttpRequest
                        : null;
                if (previousHop != null)
                {
                    // A redirect hop continues the same request, so it keeps the initiator of the first hop.
                    // Looking it up again could fail: the document whose script started a navigation may
                    // already be gone.
                    request.InternalInitiatorRequest = previousHop.InternalInitiatorRequest;
                }
                else
                {
                    var initiatorUrl = InitiatorUrlOf(e.Initiator);
                    if (!string.IsNullOrEmpty(initiatorUrl))
                    {
                        request.InternalInitiatorRequest = FindInitiatorRequest(
                            frameId,
                            frame,
                            initiatorUrl
                        );
                    }
                }

                if (request.IsNavigationRequest)
                {
                    // The frame keeps its current document until the navigation commits, see FrameNavigated().
                    if (
                        previousHop != null
                        && _pendingNavigations.TryGetValue(frameId, out var pending)
                        && pending[pending.Count - 1] == previousHop
                    )
                    {
                        pending.Add(request);
                    }
                    else
                    {
                        _pendingNavigations[frameId] = [request];
                    }

                    return;
                }

                if (
                    e.Type == ResourceType.Document
                    || e.Type == ResourceType.Script
                    || e.Type == ResourceType.StyleSheet
                )
                {
                    AddInitiatorCandidate(frameId, request);
                }
            }
        }

        private void AddInitiatorCandidate(string frameId, CdpHttpRequest request)
        {
            if (!_initiatorCandidates.TryGetValue(frameId, out var candidates))
            {
                candidates = [];
                _initiatorCandidates[frameId] = candidates;
            }

            var url = WithoutFragment(request.Url);
            if (!candidates.ContainsKey(url))
            {
                candidates[url] = request;
            }
        }

        // Looks for a request for the URL in the frame, then in its parent frames, then in the other frames of
        // the page. A script of a parent frame can start a request in a child frame (creating an iframe, calling
        // the child's fetch) and a script of a child frame can start one in a parent frame (navigating top,
        // calling parent.fetch).
        private CdpHttpRequest FindInitiatorRequest(string frameId, IFrame frame, string url)
        {
            var searched = new HashSet<string>();
            CdpHttpRequest Search(string id)
            {
                searched.Add(id);
                return
                    _initiatorCandidates.TryGetValue(id, out var candidates)
                    && candidates.TryGetValue(url, out var found)
                    ? found
                    : null;
            }

            var request = Search(frameId);
            for (
                var parent = frame?.ParentFrame;
                request == null && parent != null;
                parent = parent.ParentFrame
            )
            {
                request = Search(parent.Id);
            }

            foreach (var id in _initiatorCandidates.Keys.ToList())
            {
                if (request != null)
                {
                    break;
                }

                if (!searched.Contains(id))
                {
                    request = Search(id);
                }
            }

            return request;
        }

        // Forgets the requests of the current document of a frame. The request for that document also forgets
        // its own initiator: the next document is often started by a script of this one, so without this a
        // frame that navigates itself repeatedly would keep every earlier document, and their scripts and
        // responses, reachable through the initiator links.
        private void DropInitiatorCandidates(string frameId)
        {
            if (!_initiatorCandidates.TryGetValue(frameId, out var candidates))
            {
                return;
            }

            _initiatorCandidates.Remove(frameId);
            foreach (var request in candidates.Values)
            {
                if (request.ResourceType == ResourceType.Document)
                {
                    request.InternalInitiatorRequest = null;
                }
            }
        }

        private void OnRequestWillBeSentExtraInfo(RequestWillBeSentExtraInfoResponse e)
        {
            var request = _networkEventManager.GetRequest(e.RequestId);
            if (request != null)
            {
                request.UpdateHeaders(e.Headers);
            }
            else
            {
                _networkEventManager.RequestExtraInfo(e.RequestId).Add(e);
            }
        }

        private async Task OnResponseReceivedExtraInfoAsync(
            CDPSession client,
            ResponseReceivedExtraInfoResponse e
        )
        {
            var redirectInfo = _networkEventManager.TakeQueuedRedirectInfo(e.RequestId);

            if (redirectInfo != null)
            {
                _networkEventManager.ResponseExtraInfo(e.RequestId).Add(e);
                await OnRequestAsync(
                        redirectInfo.Client,
                        redirectInfo.Event,
                        redirectInfo.FetchRequestId,
                        redirectInfo.FetchClient
                    )
                    .ConfigureAwait(false);
                return;
            }

            // We may have skipped response and loading events because we didn't have
            // this ExtraInfo event yet. If so, emit those events now.
            var queuedEvents = _networkEventManager.GetQueuedEventGroup(e.RequestId);

            if (queuedEvents != null)
            {
                _networkEventManager.ForgetQueuedEventGroup(e.RequestId);
                EmitResponseEvent(client, queuedEvents.ResponseReceivedEvent, e);

                if (queuedEvents.LoadingFinishedEvent != null)
                {
                    EmitLoadingFinished(client, queuedEvents.LoadingFinishedEvent);
                }

                if (queuedEvents.LoadingFailedEvent != null)
                {
                    EmitLoadingFailed(client, queuedEvents.LoadingFailedEvent);
                }

                return;
            }

            // Wait until we get another event that can use this ExtraInfo event.
            _networkEventManager.ResponseExtraInfo(e.RequestId).Add(e);
        }

        private void OnLoadingFailed(CDPSession client, LoadingFailedEventResponse e)
        {
            var queuedEvents = _networkEventManager.GetQueuedEventGroup(e.RequestId);

            if (queuedEvents != null)
            {
                queuedEvents.LoadingFailedEvent = e;
            }
            else
            {
                EmitLoadingFailed(client, e);
            }
        }

        private void EmitLoadingFailed(CDPSession client, LoadingFailedEventResponse e)
        {
            var request = _networkEventManager.GetRequest(e.RequestId);
            if (request == null)
            {
                // With request interception enabled, the request is only created on
                // Fetch.requestPaused, which can arrive after Network.loadingFailed.
                // Keep the failure until then so that `requestfailed` is still emitted.
                if (_userRequestInterceptionEnabled)
                {
                    _networkEventManager.StoreLoadingFailedBeforeRequest(e.RequestId, e, client);
                }

                // For certain requestIds we never receive requestWillBeSent event.
                // @see https://crbug.com/750469
                return;
            }

            MaybeReassignRequestClient(client, request);
            request.FailureText = !string.IsNullOrEmpty(e.ErrorText)
                ? e.ErrorText
                : e.BlockedReason;

            ForgetRequest(request, true);

            RequestFailed?.Invoke(this, new RequestEventArgs(request));
        }

        private void OnLoadingFinished(CDPSession client, LoadingFinishedEventResponse e)
        {
            var queuedEvents = _networkEventManager.GetQueuedEventGroup(e.RequestId);

            if (queuedEvents != null)
            {
                queuedEvents.LoadingFinishedEvent = e;
            }
            else
            {
                EmitLoadingFinished(client, e);
            }
        }

        private void EmitLoadingFinished(CDPSession client, LoadingFinishedEventResponse e)
        {
            var request = _networkEventManager.GetRequest(e.RequestId);
            if (request == null)
            {
                return;
            }

            MaybeReassignRequestClient(client, request);
            request.Response?.SetEncodedDataLength(e.EncodedDataLength);

            ForgetRequest(request, true);
            RequestFinished?.Invoke(this, new RequestEventArgs(request));
        }

        private void ForgetRequest(CdpHttpRequest request, bool events)
        {
            // Settle the body so the response content does not wait forever. Under certain
            // conditions we never get the Network.responseReceived event from protocol
            // (see https://crbug.com/883475), so the response can be missing. A body that was
            // already settled (e.g. faulted for a redirect) keeps its value.
            request.Response?.BodyLoadedTaskWrapper.TrySetResult(true);

            _networkEventManager.ForgetRequest(request.Id);

            if (request.InterceptionId != null)
            {
                _attemptedAuthentications.Remove(request.InterceptionId);
            }

            if (events)
            {
                _networkEventManager.Forget(request.Id);
            }
        }

        private void OnResponseReceived(CDPSession client, ResponseReceivedResponse e)
        {
            var request = _networkEventManager.GetRequest(e.RequestId);
            ResponseReceivedExtraInfoResponse extraInfo = null;

            if (request is { FromMemoryCache: false } && e.HasExtraInfo)
            {
                extraInfo = _networkEventManager.ShiftResponseExtraInfo(e.RequestId);

                if (extraInfo == null)
                {
                    _networkEventManager.QueuedEventGroup(
                        e.RequestId,
                        new() { ResponseReceivedEvent = e }
                    );
                    return;
                }
            }

            EmitResponseEvent(client, e, extraInfo);
        }

        private void EmitResponseEvent(
            CDPSession client,
            ResponseReceivedResponse e,
            ResponseReceivedExtraInfoResponse extraInfo
        )
        {
            var request = _networkEventManager.GetRequest(e.RequestId);

            // FileUpload sends a response without a matching request.
            if (request == null)
            {
                return;
            }

            if (e.Response.FromDiskCache)
            {
                extraInfo = null;
            }

            var response = new CdpHttpResponse(request, e.Response, extraInfo);

            request.Response = response;

            Response?.Invoke(this, new ResponseCreatedEventArgs(response));
        }

        private async Task OnAuthRequiredAsync(CDPSession client, FetchAuthRequiredResponse e)
        {
            var response = "Default";
            if (_attemptedAuthentications.Contains(e.RequestId))
            {
                response = "CancelAuth";
            }
            else if (_credentials != null)
            {
                response = "ProvideCredentials";
                _attemptedAuthentications.Add(e.RequestId);
            }

            var credentials = _credentials ?? new Credentials();
            try
            {
                await client
                    .SendAsync(
                        "Fetch.continueWithAuth",
                        new ContinueWithAuthRequest
                        {
                            RequestId = e.RequestId,
                            AuthChallengeResponse = new ContinueWithAuthRequestChallengeResponse
                            {
                                Response = response,
                                Username = credentials.Username,
                                Password = credentials.Password,
                            },
                        }
                    )
                    .ConfigureAwait(false);
            }
            catch (PuppeteerException ex)
            {
                _logger.ErrorMessage(ex.ToString());
            }
        }

        private async Task OnRequestPausedAsync(CDPSession client, FetchRequestPausedResponse e)
        {
            if (!_userRequestInterceptionEnabled)
            {
                if (_protocolRequestInterceptionEnabled)
                {
                    _ = ContinueRequestAsync();
                }

                if (!string.IsNullOrEmpty(e.NetworkId))
                {
                    var bufferedRequest = _networkEventManager.GetStoredRequestWillBeSent(
                        e.NetworkId
                    );
                    if (bufferedRequest != null)
                    {
                        await OnRequestAsync(bufferedRequest.Client, bufferedRequest.Event, null)
                            .ConfigureAwait(false);
                    }
                }

                return;
            }

            if (string.IsNullOrEmpty(e.NetworkId))
            {
                OnRequestWithoutNetworkInstrumentationAsync(client, e);
                return;
            }

            var requestWillBeSent = _networkEventManager.GetStoredRequestWillBeSent(e.NetworkId);
            if (requestWillBeSent == null)
            {
                // Chrome may restart a request and send a second Fetch.requestPaused
                // for a request we already emitted (crbug.com/1196004). Repoint
                // that request instead of emitting a duplicate that never finishes.
                var existingRequest = _networkEventManager.GetRequest(e.NetworkId);
                if (existingRequest != null && IsRestartedRequest(existingRequest, e))
                {
                    OnRequestRestarted(client, existingRequest, e.RequestId);
                    return;
                }

                _networkEventManager.StoreRequestPaused(e.NetworkId, e, client);
                return;
            }

            var requestWillBeSentEvent = requestWillBeSent.Event;
            var networkClient = requestWillBeSent.Client;

            // Redirect requests have the same `requestId`. Wait for the redirect's
            // own Network.requestWillBeSent.
            if (
                requestWillBeSentEvent.Request.Url != e.Request.Url
                || requestWillBeSentEvent.Request.Method != e.Request.Method
            )
            {
                await OnRequestAsync(networkClient, requestWillBeSentEvent, null)
                    .ConfigureAwait(false);
                _networkEventManager.StoreRequestPaused(e.NetworkId, e, client);
                return;
            }

            PatchRequestEventHeaders(requestWillBeSentEvent, e);
            await OnRequestAsync(
                    networkClient ?? client,
                    requestWillBeSentEvent,
                    e.RequestId,
                    client
                )
                .ConfigureAwait(false);

            async Task ContinueRequestAsync()
            {
                try
                {
                    await client
                        .SendAsync(
                            "Fetch.continueRequest",
                            new FetchContinueRequestRequest { RequestId = e.RequestId }
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.ErrorMessage(ex.ToString());
                }
            }
        }

        private async void OnRequestWithoutNetworkInstrumentationAsync(
            CDPSession client,
            FetchRequestPausedResponse e
        )
        {
            // If an event has no networkId it should not have any network events. We
            // still want to dispatch it for the interception by the user.
            var frame = !string.IsNullOrEmpty(e.FrameId)
                ? await _frameManager.GetFrameAsync(e.FrameId).ConfigureAwait(false)
                : null;

            var request = new CdpHttpRequest(
                client,
                frame,
                _frameManager.Worker(client),
                e.RequestId,
                _userRequestInterceptionEnabled,
                e,
                [],
                _loggerFactory
            );

            Request?.Invoke(this, new RequestEventArgs(request));
            _ = request.FinalizeInterceptionsAsync();
        }

        private async Task OnRequestAsync(
            CDPSession client,
            RequestWillBeSentResponse e,
            string fetchRequestId,
            CDPSession fetchClient = null
        )
        {
            // With request interception enabled, Network.loadingFailed may have
            // arrived before the Fetch.requestPaused that created this request.
            var storedRequestWillBeSent = _networkEventManager.GetStoredRequestWillBeSent(
                e.RequestId
            );
            StoredLoadingFailed loadingFailed = null;
            if (storedRequestWillBeSent?.Event == e)
            {
                loadingFailed = storedRequestWillBeSent.LoadingFailed;
                _networkEventManager.ForgetRequestWillBeSent(e.RequestId);
            }

            CdpHttpRequest request;
            var redirectChain = new List<IRequest>();
            if (e.RedirectResponse != null)
            {
                ResponseReceivedExtraInfoResponse redirectResponseExtraInfo = null;
                if (e.RedirectHasExtraInfo)
                {
                    redirectResponseExtraInfo = _networkEventManager.ShiftResponseExtraInfo(
                        e.RequestId
                    );
                    if (redirectResponseExtraInfo == null)
                    {
                        _networkEventManager.QueueRedirectInfo(
                            e.RequestId,
                            new()
                            {
                                Event = e,
                                FetchRequestId = fetchRequestId,
                                Client = client,
                                FetchClient = fetchClient ?? client,
                            }
                        );
                        return;
                    }
                }

                request = _networkEventManager.GetRequest(e.RequestId);

                // If we connect late to the target, we could have missed the requestWillBeSent event.
                if (request != null)
                {
                    HandleRequestRedirect(
                        client,
                        request,
                        e.RedirectResponse,
                        redirectResponseExtraInfo
                    );
                    redirectChain = request.RedirectChainList;

                    var reqExtraInfoList = _networkEventManager.RequestExtraInfo(e.RequestId);
                    if (reqExtraInfoList.Count > 0)
                    {
                        var reqExtraInfo = reqExtraInfoList[0];
                        reqExtraInfoList.RemoveAt(0);
                        request.UpdateHeaders(reqExtraInfo.Headers);
                    }
                }
            }

            var frame = !string.IsNullOrEmpty(e.FrameId)
                ? await _frameManager.GetFrameAsync(e.FrameId).ConfigureAwait(false)
                : null;

            request = new CdpHttpRequest(
                client,
                frame,
                _frameManager.Worker(client),
                fetchRequestId,
                _userRequestInterceptionEnabled,
                e,
                redirectChain,
                _loggerFactory,
                fetchClient
            );

            var requestExtraInfoList = _networkEventManager.RequestExtraInfo(e.RequestId);
            if (requestExtraInfoList.Count > 0)
            {
                var extraInfoForRequest = requestExtraInfoList[0];
                requestExtraInfoList.RemoveAt(0);
                request.UpdateHeaders(extraInfoForRequest.Headers);
            }

            TrackInitiator(request, e, frame, redirectChain);
            _networkEventManager.StoreRequest(e.RequestId, request);

            Request?.Invoke(this, new RequestEventArgs(request));

            try
            {
                await request.FinalizeInterceptionsAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.FailedToFinalizeInterceptions(ex);
            }

            if (loadingFailed != null)
            {
                // Emit the failure once the request's interception handlers have run,
                // using the session that reported it.
                EmitLoadingFailed(loadingFailed.Client, loadingFailed.Event);
            }
        }

        private void OnRequestServedFromCache(RequestServedFromCacheResponse response)
        {
            var request = _networkEventManager.GetRequest(response.RequestId);

            if (request != null)
            {
                request.FromMemoryCache = true;
            }

            RequestServedFromCache?.Invoke(this, new RequestEventArgs(request));
        }

        private void HandleRequestRedirect(
            CDPSession client,
            CdpHttpRequest request,
            ResponsePayload responseMessage,
            ResponseReceivedExtraInfoResponse extraInfo
        )
        {
            var response = new CdpHttpResponse(request, responseMessage, extraInfo);

            request.Response = response;
            request.RedirectChainList.Add(request);
            response.BodyLoadedTaskWrapper.TrySetException(
                new PuppeteerException("Response body is unavailable for redirect responses")
            );

            // Nobody awaits a redirect's body unless the user asks for it, and a faulted task nobody awaits raises
            // TaskScheduler.UnobservedTaskException when it is collected. Reading the exception marks it observed;
            // BufferAsync still throws it to a caller who asks.
            _ = response.BodyLoadedTaskWrapper.Task.Exception;

            ForgetRequest(request, false);

            Response?.Invoke(this, new ResponseCreatedEventArgs(response));
            RequestFinished?.Invoke(this, new RequestEventArgs(request));
        }

        private async Task OnRequestWillBeSentAsync(CDPSession client, RequestWillBeSentResponse e)
        {
            // Request interception doesn't happen for data URLs with Network Service.
            if (
                _userRequestInterceptionEnabled
                && !e.Request.Url.StartsWith("data:", StringComparison.InvariantCultureIgnoreCase)
            )
            {
                var previousRequestWillBeSent = _networkEventManager.GetStoredRequestWillBeSent(
                    e.RequestId
                );
                if (previousRequestWillBeSent != null && e.RedirectResponse != null)
                {
                    await OnRequestAsync(
                            previousRequestWillBeSent.Client,
                            previousRequestWillBeSent.Event,
                            null
                        )
                        .ConfigureAwait(false);
                }

                _networkEventManager.StoreRequestWillBeSent(e.RequestId, e, client);

                var requestPausedEvent = _networkEventManager.GetRequestPaused(e.RequestId);
                if (requestPausedEvent != null)
                {
                    var fetchRequestId = requestPausedEvent.RequestId;
                    PatchRequestEventHeaders(e, requestPausedEvent);

                    // Fetch commands go to the session that paused the request, which may differ
                    // from the worker session that sent Network.requestWillBeSent.
                    var fetchClient = _networkEventManager.GetRequestPausedClient(e.RequestId)
                        ?? client;
                    await OnRequestAsync(client, e, fetchRequestId, fetchClient)
                        .ConfigureAwait(false);
                    _networkEventManager.ForgetRequestPaused(e.RequestId);
                }

                return;
            }

            await OnRequestAsync(client, e, null).ConfigureAwait(false);
        }

        private bool IsRestartedRequest(CdpHttpRequest request, FetchRequestPausedResponse e)
        {
            // Only a request with no response yet can be restarted. Redirects are
            // excluded by id because in a same-URL redirect, the pause can arrive
            // before the response does.
            if (!string.IsNullOrEmpty(e.RedirectedRequestId) || request.Response != null)
            {
                return false;
            }

            // Chrome usually pauses the request the user continued to, but can pause
            // the original if it restarts before the overrides are applied.
            var overrides = request.ResolvedContinueOverrides;
            var eventUrl = e.Request.Url + (e.Request.UrlFragment ?? string.Empty);
            var urlMatches =
                eventUrl == request.Url
                || eventUrl == overrides.Url
                || e.Request.Url == overrides.Url;
            var methodMatches =
                e.Request.Method == request.Method || e.Request.Method == overrides.Method;
            return urlMatches && methodMatches;
        }

        private void OnRequestRestarted(
            CDPSession client,
            CdpHttpRequest request,
            string fetchRequestId
        )
        {
            request.InterceptionId = fetchRequestId;
            request.FetchClient = client;
            if (!_userRequestInterceptionEnabled)
            {
                return;
            }

            // If the user already resolved the interception, the restarted job needs
            // the same resolution or the request hangs.
            _ = ReplayInterceptionAsync(request);
        }

        private async Task ReplayInterceptionAsync(CdpHttpRequest request)
        {
            try
            {
                await request.ReplayInterceptionAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.FailedToReplayRequestInterception(ex);
            }
        }

        private void PatchRequestEventHeaders(
            RequestWillBeSentResponse requestWillBeSentEvent,
            FetchRequestPausedResponse requestPausedEvent
        )
        {
            foreach (var kv in requestPausedEvent.Request.Headers)
            {
                requestWillBeSentEvent.Request.Headers[kv.Key] = kv.Value;
            }
        }

        private async Task ApplyUserAgentAsync(ICDPSession client)
        {
            var nothingToEmulate =
                _userAgent == null
                && _userAgentMetadata == null
                && _acceptLanguage == null
                && _platform == null;

            // Still need to send once to reset a previously-applied override.
            if (nothingToEmulate && !_userAgentOverrideApplied)
            {
                return;
            }

            var userAgent = _userAgent
                ?? await _frameManager.Browser.GetUserAgentAsync().ConfigureAwait(false);
            if (userAgent == null)
            {
                return;
            }

            try
            {
                await client
                    .SendAsync(
                        "Network.setUserAgentOverride",
                        new NetworkSetUserAgentOverrideRequest
                        {
                            UserAgent = userAgent,
                            AcceptLanguage = _acceptLanguage,
                            UserAgentMetadata = _userAgentMetadata,
                            Platform = _platform,
                        }
                    )
                    .ConfigureAwait(false);
                _userAgentOverrideApplied = !nothingToEmulate;
            }
            catch (Exception ex) when (CanIgnoreError(ex)) { }
        }

        private async Task ApplyProtocolRequestInterceptionAsync(ICDPSession client)
        {
            _userCacheDisabled ??= false;

            try
            {
                if (_protocolRequestInterceptionEnabled)
                {
                    await Task.WhenAll(
                            ApplyProtocolCacheDisabledAsync(client),
                            client.SendAsync(
                                "Fetch.enable",
                                new FetchEnableRequest
                                {
                                    HandleAuthRequests = true,
                                    Patterns = [new FetchEnableRequest.Pattern("*")],
                                }
                            )
                        )
                        .ConfigureAwait(false);
                }
                else
                {
                    await Task.WhenAll(
                            ApplyProtocolCacheDisabledAsync(client),
                            client.SendAsync("Fetch.disable")
                        )
                        .ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (CanIgnoreError(ex)) { }
        }

        private async Task ApplyProtocolCacheDisabledAsync(ICDPSession client)
        {
            if (_userCacheDisabled == null)
            {
                return;
            }

            try
            {
                await client
                    .SendAsync(
                        "Network.setCacheDisabled",
                        new NetworkSetCacheDisabledRequest(_userCacheDisabled.Value)
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (CanIgnoreError(ex)) { }
        }

        private async Task ApplyNetworkConditionsAsync(ICDPSession client)
        {
            if (_emulatedNetworkConditions == null)
            {
                return;
            }

            if (client is CDPSession { Connection.RejectEmulateNetworkConditionsCalls: true })
            {
                throw new PuppeteerException(
                    "Cannot reset network conditions: rule-based emulation is enabled."
                );
            }

            try
            {
                // Network.emulateNetworkConditions is deprecated by Chromium in favor of
                // Network.emulateNetworkConditionsByRule. Rules only shape the network traffic,
                // so Network.overrideNetworkState is also sent to emulate the network state
                // exposed to the page via navigator.onLine and navigator.connection.
                await client
                    .SendAsync(
                        "Network.overrideNetworkState",
                        new NetworkOverrideNetworkStateRequest
                        {
                            Offline = _emulatedNetworkConditions.Offline,
                            Latency = _emulatedNetworkConditions.Latency,
                            UploadThroughput = _emulatedNetworkConditions.Upload,
                            DownloadThroughput = _emulatedNetworkConditions.Download,
                        }
                    )
                    .ConfigureAwait(false);
                await client
                    .SendAsync(
                        "Network.emulateNetworkConditionsByRule",
                        new NetworkEmulateNetworkConditionsByRuleRequest
                        {
                            MatchedNetworkConditions =
                            [
                                new MatchedNetworkCondition
                                {
                                    UrlPattern = string.Empty,
                                    Offline = _emulatedNetworkConditions.Offline,
                                    Latency = _emulatedNetworkConditions.Latency,
                                    DownloadThroughput = _emulatedNetworkConditions.Download,
                                    UploadThroughput = _emulatedNetworkConditions.Upload,
                                },
                            ],
                        }
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (CanIgnoreError(ex)) { }
        }

        private async Task ApplyExtraHTTPHeadersAsync(ICDPSession client)
        {
            if (_extraHTTPHeaders == null)
            {
                return;
            }

            try
            {
                await client
                    .SendAsync(
                        "Network.setExtraHTTPHeaders",
                        new NetworkSetExtraHTTPHeadersRequest(_extraHTTPHeaders)
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (CanIgnoreError(ex)) { }
        }

        private Task ApplyToAllClientsAsync(Func<ICDPSession, Task> func) =>
            Task.WhenAll(_clients.Keys.Select(func));

        private void MaybeReassignRequestClient(CDPSession client, CdpHttpRequest request)
        {
            // Requests may start in one session but have their completion events (loadingFinished,
            // loadingFailed) fire on a different session. This happens for OOPIF document requests
            // (adopted by child frame) and worker script requests (adopted by worker session).
            // Reassign the request CDPSession to ensure subsequent actions (e.g. retrieving response
            // body in CdpHttpResponse) use the correct session.
            if (client != request.Client)
            {
                request.Client = client;
            }
        }
    }
}
