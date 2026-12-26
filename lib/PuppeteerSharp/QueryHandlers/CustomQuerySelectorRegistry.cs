using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.QueryHandlers
{
    internal class CustomQuerySelectorRegistry
    {
        private static readonly string[] _customQuerySeparators = new[] { "=", "/" };

        private readonly object _lock = new();
        private readonly Dictionary<
            string,
            (string RegisterScript, QueryHandler Handler)
        > _queryHandlers = new();

        // Upstream's Map keeps the registration order, which Dictionary loses after a removal.
        private readonly List<string> _queryHandlerNames = new();

        private readonly Regex _customQueryHandlerNameRegex = new(
            @"^[a-zA-Z]+\z",
            RegexOptions.Compiled
        );
        private readonly QueryHandler _defaultHandler = new CssQueryHandler();

        // The connection is a good place to keep the state of custom queries and injectors.
        // Although I consider that the Browser class would be a better place for this,
        // The connection is being shared between all the components involved in one browser instance
        internal static CustomQuerySelectorRegistry Default { get; } = new();

        internal Dictionary<string, QueryHandler> InternalQueryHandlers =>
            new()
            {
                ["aria"] = new AriaQueryHandler(),
                ["pierce"] = new PierceQueryHandler(),
                ["text"] = new TextQueryHandler(),
                ["xpath"] = new XPathQueryHandler(),
            };

        internal void RegisterCustomQueryHandler(string name, CustomQueryHandler queryHandler)
        {
            lock (_lock)
            {
                if (_queryHandlers.ContainsKey(name))
                {
                    throw new PuppeteerException($"Cannot register over existing handler: {name}");
                }

                if (!_customQueryHandlerNameRegex.IsMatch(name))
                {
                    throw new PuppeteerException(
                        "Custom query handler names may only contain [a-zA-Z]"
                    );
                }

                if (
                    string.IsNullOrEmpty(queryHandler.QueryAll)
                    && string.IsNullOrEmpty(queryHandler.QueryOne)
                )
                {
                    throw new PuppeteerException("At least one query method must be implemented.");
                }

                // Create a QueryHandler that calls into PuppeteerUtil.customQuerySelectors
                var jsonName = JsonHelper.Serialize(name);
                var internalHandler = new QueryHandler
                {
                    QuerySelector =
                        $@"(node, selector, PuppeteerUtil) => {{
                    return PuppeteerUtil.customQuerySelectors
                        .get({jsonName})
                        .querySelector(node, selector);
                }}",
                    QuerySelectorAll =
                        $@"(node, selector, PuppeteerUtil) => {{
                    return PuppeteerUtil.customQuerySelectors
                        .get({jsonName})
                        .querySelectorAll(node, selector);
                }}",
                };

                // Generate the registration script that will be injected
                var queryAll = string.IsNullOrEmpty(queryHandler.QueryAll)
                    ? "undefined"
                    : queryHandler.QueryAll;
                var queryOne = string.IsNullOrEmpty(queryHandler.QueryOne)
                    ? "undefined"
                    : queryHandler.QueryOne;

                var registerScript =
                    $@"(PuppeteerUtil) => {{
                PuppeteerUtil.customQuerySelectors.register({jsonName}, {{
                    queryAll: {queryAll},
                    queryOne: {queryOne},
                }});
            }}";

                _queryHandlers.Add(name, (registerScript, internalHandler));
                _queryHandlerNames.Add(name);

                // Upstream is single-threaded. Here the registry and the injector have to change
                // together, or a concurrent unregister can leave the amendment behind.
                ScriptInjector.Default.Append(registerScript);
            }
        }

        internal (
            string UpdatedSelector,
            QueryHandler QueryHandler,
            WaitForFunctionPollingOption Polling
        ) GetQueryHandlerAndSelector(string selector)
        {
            // Take a snapshot of custom handlers to avoid holding lock during iteration
            KeyValuePair<string, (string RegisterScript, QueryHandler Handler)>[] customHandlers;
            lock (_lock)
            {
                customHandlers = _queryHandlers.ToArray();
            }

            // Check custom handlers first, then internal handlers (matching upstream order)
            foreach (var kv in customHandlers)
            {
                foreach (var separator in _customQuerySeparators)
                {
                    var prefix = $"{kv.Key}{separator}";

                    if (selector.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        selector = selector.Substring(prefix.Length);
                        return (selector, kv.Value.Handler, GetPrefixPolling(kv.Key));
                    }
                }
            }

            foreach (var kv in InternalQueryHandlers)
            {
                foreach (var separator in _customQuerySeparators)
                {
                    var prefix = $"{kv.Key}{separator}";

                    if (selector.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        selector = selector.Substring(prefix.Length);
                        return (selector, kv.Value, GetPrefixPolling(kv.Key));
                    }
                }
            }

            try
            {
                var (jsonSelector, isPureCSS, hasPseudoClasses, hasAria) = PSelectorParser.Parse(
                    selector
                );

                if (isPureCSS)
                {
                    return (
                        selector,
                        _defaultHandler,
                        hasPseudoClasses
                            ? WaitForFunctionPollingOption.Raf
                            : WaitForFunctionPollingOption.Mutation
                    );
                }

                return (
                    jsonSelector,
                    new PQueryHandler(),
                    hasAria || hasPseudoClasses
                        ? WaitForFunctionPollingOption.Raf
                        : WaitForFunctionPollingOption.Mutation
                );
            }
            catch
            {
                return (selector, _defaultHandler, WaitForFunctionPollingOption.Mutation);
            }
        }

        internal string[] GetCustomQueryHandlerNames()
        {
            lock (_lock)
            {
                return _queryHandlerNames.ToArray();
            }
        }

        internal void UnregisterCustomQueryHandler(string name)
        {
            lock (_lock)
            {
                if (!_queryHandlers.TryGetValue(name, out var handler))
                {
                    throw new PuppeteerException($"Cannot unregister unknown handler: {name}");
                }

                ScriptInjector.Default.Pop(handler.RegisterScript);
                _queryHandlers.Remove(name);
                _queryHandlerNames.Remove(name);
            }
        }

        internal void ClearCustomQueryHandlers()
        {
            lock (_lock)
            {
                foreach (var (registerScript, _) in _queryHandlers.Values)
                {
                    ScriptInjector.Default.Pop(registerScript);
                }

                _queryHandlers.Clear();
                _queryHandlerNames.Clear();
            }
        }

        // Upstream's polling choice for a prefixed selector. It goes by the name, so a custom
        // handler named "aria" polls on RAF too.
        private static WaitForFunctionPollingOption GetPrefixPolling(string name) =>
            name == "aria"
                ? WaitForFunctionPollingOption.Raf
                : WaitForFunctionPollingOption.Mutation;
    }
}
