using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.PageCoverage
{
    internal class CSSCoverage
    {
        private readonly ConcurrentDictionary<string, (string Url, string Source)> _stylesheets =
            new();
        private readonly ILogger _logger;
        private readonly object _stateLock = new();

        private DeferredTaskQueue _callbackQueue = new();
        private CDPSession _client;
        private int _generation;
        private EventHandler<MessageEventArgs> _eventListeners;
        private CDPSession _subscribedClient;
        private bool _enabled;
        private bool _resetOnNavigation;

        public CSSCoverage(CDPSession client)
        {
            _client = client;
            _enabled = false;
            _logger = _client.LoggerFactory.CreateLogger<CSSCoverage>();
            _resetOnNavigation = false;
        }

        internal void UpdateClient(CDPSession client) => _client = client;

        internal async Task StartAsync(CoverageStartOptions options)
        {
            EventHandler<MessageEventArgs> eventListeners;
            CDPSession client;
            lock (_stateLock)
            {
                if (_enabled)
                {
                    throw new InvalidOperationException("CSSCoverage is already enabled");
                }

                _resetOnNavigation = options.ResetOnNavigation;
                _enabled = true;
                Interlocked.Increment(ref _generation);
                _stylesheets.Clear();

                // A new queue per session, so a stop() of an earlier session never waits for this one.
                _callbackQueue = new DeferredTaskQueue();

                if (_eventListeners != null)
                {
                    _subscribedClient.MessageReceived -= _eventListeners;
                }

                eventListeners = new EventHandler<MessageEventArgs>(
                    new Subscription(this).OnMessage
                );
                client = _client;
                _eventListeners = eventListeners;
                _subscribedClient = client;
                client.MessageReceived += eventListeners;
            }

            try
            {
                await Task.WhenAll(
                        _client.SendAsync("DOM.enable"),
                        _client.SendAsync("CSS.enable"),
                        _client.SendAsync("CSS.startRuleUsageTracking")
                    )
                    .ConfigureAwait(false);
            }
            catch
            {
                client.MessageReceived -= eventListeners;
                lock (_stateLock)
                {
                    if (ReferenceEquals(_eventListeners, eventListeners))
                    {
                        _enabled = false;
                        Interlocked.Increment(ref _generation);
                        _eventListeners = null;
                    }
                }

                throw;
            }
        }

        internal async Task<CoverageEntry[]> StopAsync()
        {
            EventHandler<MessageEventArgs> eventListeners;
            CDPSession subscribedClient;
            DeferredTaskQueue callbackQueue;
            lock (_stateLock)
            {
                if (!_enabled)
                {
                    throw new InvalidOperationException("CSSCoverage is not enabled");
                }

                // Capture the session together with the transition, so a start() cannot replace it first.
                _enabled = false;
                eventListeners = _eventListeners;
                subscribedClient = _subscribedClient;
                callbackQueue = _callbackQueue;
            }

            CSSStopRuleUsageTrackingResponse trackingResponse;
            try
            {
                trackingResponse = await _client
                    .SendAsync<CSSStopRuleUsageTrackingResponse>("CSS.stopRuleUsageTracking")
                    .ConfigureAwait(false);

                // Wait until we've stopped CSS tracking before stopping listening for messages and finishing up, so that
                // any pending OnStyleSheetAddedAsync tasks can collect the remaining style sheet coverage.
                if (eventListeners != null)
                {
                    subscribedClient.MessageReceived -= eventListeners;
                }

                await callbackQueue.DrainAsync().ConfigureAwait(false);

                await Task.WhenAll(
                        _client.SendAsync("CSS.disable"),
                        _client.SendAsync("DOM.disable")
                    )
                    .ConfigureAwait(false);
            }
            finally
            {
                if (eventListeners != null)
                {
                    subscribedClient.MessageReceived -= eventListeners;
                }

                lock (_stateLock)
                {
                    if (ReferenceEquals(_eventListeners, eventListeners))
                    {
                        Interlocked.Increment(ref _generation);
                        _eventListeners = null;
                    }
                }
            }

            var styleSheetIdToCoverage = new Dictionary<string, List<CoverageRange>>();
            foreach (var entry in trackingResponse.RuleUsage)
            {
                styleSheetIdToCoverage.TryGetValue(entry.StyleSheetId, out var ranges);
                if (ranges == null)
                {
                    ranges = new List<CoverageRange>();
                    styleSheetIdToCoverage[entry.StyleSheetId] = ranges;
                }

                ranges.Add(
                    new CoverageRange
                    {
                        StartOffset = entry.StartOffset,
                        EndOffset = entry.EndOffset,
                        Count = entry.Used ? 1 : 0,
                    }
                );
            }

            var coverage = new List<CoverageEntry>();
            foreach (var kv in _stylesheets.ToArray())
            {
                var styleSheetId = kv.Key;
                var url = kv.Value.Url;
                var text = kv.Value.Source;
                styleSheetIdToCoverage.TryGetValue(styleSheetId, out var responseRanges);
                var ranges = Coverage.ConvertToDisjointRanges(responseRanges ?? []);
                coverage.Add(
                    new CoverageEntry
                    {
                        Url = url,
                        Ranges = ranges,
                        Text = text,
                    }
                );
            }

            return coverage.ToArray();
        }

        private async void Client_MessageReceived(object sender, MessageEventArgs e)
        {
            try
            {
                switch (e.MessageID)
                {
                    case "CSS.styleSheetAdded":
                        await _callbackQueue
                            .Enqueue(() =>
                                OnStyleSheetAddedAsync(
                                    e.MessageData.ToObject<CSSStyleSheetAddedResponse>()
                                )
                            )
                            .ConfigureAwait(false);
                        break;
                    case "Runtime.executionContextsCleared":
                        OnExecutionContextsCleared();
                        break;
                }
            }
            catch (Exception ex)
            {
                var message =
                    $"CSSCoverage failed to process {e.MessageID}. {ex.Message}. {ex.StackTrace}";
                _logger.ErrorWithException(ex, message);
                _client.Close(message);
            }
        }

        private async Task OnStyleSheetAddedAsync(
            CSSStyleSheetAddedResponse styleSheetAddedResponse
        )
        {
            if (string.IsNullOrEmpty(styleSheetAddedResponse.Header.SourceURL))
            {
                return;
            }

            var generation = Volatile.Read(ref _generation);
            try
            {
                var response = await _client
                    .SendAsync<CssGetStyleSheetTextResponse>(
                        "CSS.getStyleSheetText",
                        new CssGetStyleSheetTextRequest
                        {
                            StyleSheetId = styleSheetAddedResponse.Header.StyleSheetId,
                        }
                    )
                    .ConfigureAwait(false);

                lock (_stateLock)
                {
                    if (generation != Volatile.Read(ref _generation))
                    {
                        return;
                    }

                    _stylesheets.TryAdd(
                        styleSheetAddedResponse.Header.StyleSheetId,
                        (styleSheetAddedResponse.Header.SourceURL, response.Text)
                    );
                }
            }
            catch (Exception ex)
            {
                _logger.ErrorMessage(ex.ToString());
            }
        }

        private void OnExecutionContextsCleared()
        {
            if (!_resetOnNavigation)
            {
                return;
            }

            lock (_stateLock)
            {
                Interlocked.Increment(ref _generation);
                _stylesheets.Clear();
            }
        }

        // Each start() needs its own delegate identity, so that removing a stale one never removes the
        // handler of a later start().
        private sealed class Subscription(CSSCoverage owner)
        {
            public void OnMessage(object sender, MessageEventArgs e) =>
                owner.Client_MessageReceived(sender, e);
        }
    }
}
