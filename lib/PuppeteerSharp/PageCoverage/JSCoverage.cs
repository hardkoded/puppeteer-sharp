using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.PageCoverage
{
    internal class JSCoverage
    {
        private readonly ConcurrentDictionary<string, string> _scriptURLs = new();
        private readonly ConcurrentDictionary<string, string> _scriptSources = new();
        private readonly ILogger _logger;
        private readonly object _stateLock = new();

        private ConcurrentQueue<Task> _scriptParsedTasks = new();
        private CDPSession _client;
        private int _generation;
        private EventHandler<MessageEventArgs> _subscriptions;
        private CDPSession _subscribedClient;
        private bool _enabled;
        private bool _resetOnNavigation;
        private bool _reportAnonymousScripts;
        private bool _includeRawScriptCoverage;
        private bool _useBlockCoverage;
        private bool _includeScriptSource = true;

        public JSCoverage(CDPSession client)
        {
            _client = client;
            _enabled = false;
            _logger = _client.LoggerFactory.CreateLogger<JSCoverage>();

            _resetOnNavigation = false;
        }

        internal void UpdateClient(CDPSession client) => _client = client;

        internal async Task StartAsync(CoverageStartOptions options)
        {
            EventHandler<MessageEventArgs> subscriptions;
            CDPSession client;
            lock (_stateLock)
            {
                if (_enabled)
                {
                    throw new InvalidOperationException("JSCoverage is already enabled");
                }

                _resetOnNavigation = options.ResetOnNavigation;
                _reportAnonymousScripts = options.ReportAnonymousScripts;
                _includeRawScriptCoverage = options.IncludeRawScriptCoverage;
                _useBlockCoverage = options.UseBlockCoverage;
                _includeScriptSource = options.IncludeScriptSource;
                _enabled = true;
                Interlocked.Increment(ref _generation);
                _scriptURLs.Clear();
                _scriptSources.Clear();

                // A new queue per session, so a stop() of an earlier session never waits for this one.
                _scriptParsedTasks = new ConcurrentQueue<Task>();

                if (_subscriptions != null)
                {
                    _subscribedClient.MessageReceived -= _subscriptions;
                }

                subscriptions = new EventHandler<MessageEventArgs>(
                    new Subscription(this).OnMessage
                );
                client = _client;
                _subscriptions = subscriptions;
                _subscribedClient = client;
                client.MessageReceived += subscriptions;
            }

            try
            {
                await Task.WhenAll(
                        _client.SendAsync("Profiler.enable"),
                        _client.SendAsync(
                            "Profiler.startPreciseCoverage",
                            new ProfilerStartPreciseCoverageRequest
                            {
                                CallCount = _includeRawScriptCoverage,
                                Detailed = _useBlockCoverage,
                            }
                        ),
                        _client.SendAsync("Debugger.enable"),
                        _client.SendAsync(
                            "Debugger.setSkipAllPauses",
                            new DebuggerSetSkipAllPausesRequest { Skip = true }
                        )
                    )
                    .ConfigureAwait(false);
            }
            catch
            {
                client.MessageReceived -= subscriptions;
                lock (_stateLock)
                {
                    if (ReferenceEquals(_subscriptions, subscriptions))
                    {
                        _enabled = false;
                        Interlocked.Increment(ref _generation);
                        _subscriptions = null;
                    }
                }

                throw;
            }
        }

        internal async Task<JSCoverageEntry[]> StopAsync()
        {
            EventHandler<MessageEventArgs> subscriptions;
            CDPSession subscribedClient;
            ConcurrentQueue<Task> scriptParsedTasks;
            lock (_stateLock)
            {
                if (!_enabled)
                {
                    throw new InvalidOperationException("JSCoverage is not enabled");
                }

                // Capture the session together with the transition, so a start() cannot replace it first.
                _enabled = false;
                subscriptions = _subscriptions;
                subscribedClient = _subscribedClient;
                scriptParsedTasks = _scriptParsedTasks;
            }

            var isCurrentSession = false;
            var stoppedGeneration = 0;
            Task<ProfilerTakePreciseCoverageResponse> profileResponseTask;
            try
            {
                profileResponseTask = _client.SendAsync<ProfilerTakePreciseCoverageResponse>(
                    "Profiler.takePreciseCoverage"
                );
                await Task.WhenAll(
                        profileResponseTask,
                        _client.SendAsync("Profiler.stopPreciseCoverage"),
                        _client.SendAsync("Profiler.disable"),
                        _client.SendAsync("Debugger.disable")
                    )
                    .ConfigureAwait(false);
            }
            finally
            {
                if (subscriptions != null)
                {
                    subscribedClient.MessageReceived -= subscriptions;
                }

                lock (_stateLock)
                {
                    if (ReferenceEquals(_subscriptions, subscriptions))
                    {
                        isCurrentSession = true;
                        stoppedGeneration = Volatile.Read(ref _generation);
                        _subscriptions = null;
                    }
                }
            }

            // Chrome sends the script sources before the replies above, but the code that stores them
            // can still be waiting to run.
            await Task.WhenAll(scriptParsedTasks.ToArray()).ConfigureAwait(false);

            // Responses that arrive from now on belong to a stopped session.
            if (isCurrentSession)
            {
                // Only when no later session (or navigation reset) has changed the generation meanwhile.
                Interlocked.CompareExchange(
                    ref _generation,
                    stoppedGeneration + 1,
                    stoppedGeneration
                );
            }

            var coverage = new List<JSCoverageEntry>();
            foreach (var entry in profileResponseTask.Result.Result)
            {
                _scriptURLs.TryGetValue(entry.ScriptId, out var url);
                if (string.IsNullOrEmpty(url) && _reportAnonymousScripts)
                {
                    url = "debugger://VM" + entry.ScriptId;
                }

                if (
                    string.IsNullOrEmpty(url)
                    || !_scriptSources.TryGetValue(entry.ScriptId, out var text)
                )
                {
                    continue;
                }

                var flattenRanges = entry.Functions.SelectMany(f => f.Ranges);
                var ranges = Coverage.ConvertToDisjointRanges(flattenRanges);
                coverage.Add(
                    new JSCoverageEntry
                    {
                        Url = url,
                        Ranges = ranges,
                        Text = text,
                        RawScriptCoverage = _includeRawScriptCoverage ? entry : null,
                    }
                );
            }

            return [.. coverage];
        }

        private async void Client_MessageReceived(object sender, MessageEventArgs e)
        {
            try
            {
                switch (e.MessageID)
                {
                    case "Debugger.scriptParsed":
                        var scriptParsedTask = OnScriptParsedAsync(
                            e.MessageData.ToObject<DebuggerScriptParsedResponse>()
                        );
                        _scriptParsedTasks.Enqueue(scriptParsedTask);
                        await scriptParsedTask.ConfigureAwait(false);
                        break;
                    case "Runtime.executionContextsCleared":
                        OnExecutionContextsCleared();
                        break;
                }
            }
            catch (Exception ex)
            {
                var message =
                    $"JSCoverage failed to process {e.MessageID}. {ex.Message}. {ex.StackTrace}";
                _logger.ErrorWithException(ex, message);
                _client.Close(message);
            }
        }

        private async Task OnScriptParsedAsync(DebuggerScriptParsedResponse scriptParseResponse)
        {
            if (
                scriptParseResponse.Url == ExecutionContext.EvaluationScriptUrl
                || PuppeteerUrl.IsPuppeteerUrl(scriptParseResponse.Url)
                || (string.IsNullOrEmpty(scriptParseResponse.Url) && !_reportAnonymousScripts)
            )
            {
                return;
            }

            var generation = Volatile.Read(ref _generation);
            if (!_includeScriptSource)
            {
                lock (_stateLock)
                {
                    if (generation != Volatile.Read(ref _generation))
                    {
                        return;
                    }

                    _scriptURLs.TryAdd(scriptParseResponse.ScriptId, scriptParseResponse.Url);
                    _scriptSources.TryAdd(scriptParseResponse.ScriptId, string.Empty);
                }

                return;
            }

            try
            {
                var response = await _client
                    .SendAsync<DebuggerGetScriptSourceResponse>(
                        "Debugger.getScriptSource",
                        new DebuggerGetScriptSourceRequest
                        {
                            ScriptId = scriptParseResponse.ScriptId,
                        }
                    )
                    .ConfigureAwait(false);
                lock (_stateLock)
                {
                    if (generation != Volatile.Read(ref _generation))
                    {
                        return;
                    }

                    _scriptURLs.TryAdd(scriptParseResponse.ScriptId, scriptParseResponse.Url);
                    _scriptSources.TryAdd(scriptParseResponse.ScriptId, response.ScriptSource);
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
                _scriptURLs.Clear();
                _scriptSources.Clear();
            }
        }

        // Each start() needs its own delegate identity, so that removing a stale one never removes the
        // handler of a later start().
        private sealed class Subscription(JSCoverage owner)
        {
            public void OnMessage(object sender, MessageEventArgs e) =>
                owner.Client_MessageReceived(sender, e);
        }
    }
}
