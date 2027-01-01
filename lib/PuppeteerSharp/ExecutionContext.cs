using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.QueryHandlers;

namespace PuppeteerSharp
{
    /// <inheritdoc cref="IExecutionContext"/>
    public sealed partial class ExecutionContext
        : IExecutionContext,
            IDisposable,
            IAsyncDisposable,
            IPuppeteerUtilWrapper
    {
        private const string DefaultEvaluationScriptUrl = "__puppeteer_evaluation_script__";

#if NETSTANDARD2_0
        private static readonly Regex _sourceUrlRegex = new(
            @"^[\040\t]*\/\/[@#] sourceURL=\s*\S*?\s*$",
            RegexOptions.Multiline
        );
#endif

        private static string _evaluationScriptUrl = DefaultEvaluationScriptUrl;

        private readonly TaskQueue _puppeteerUtilQueue = new();
        private IJSHandle _puppeteerUtil;
        private int _puppeteerUtilVersion;

        internal ExecutionContext(
            CDPSession client,
            ContextPayload contextPayload,
            IsolatedWorld world
        )
        {
            Client = client;
            ContextId = contextPayload.Id;
            ContextName = contextPayload.Name;
            World = world;
            client.Disconnected += OnSessionDisconnected;
        }

        /// <summary>
        /// Gets or sets the URL used to identify evaluation scripts.
        /// This can be changed to avoid bot detection by services that look for known automation markers.
        /// </summary>
        /// <remarks>
        /// While it has its default value, the scripts passed to the evaluation methods are named
        /// with a <c>pptr:</c> URL that holds the method and the .NET call site, which the page can
        /// see in its stack traces. With any other value, every script has that value as its URL.
        /// </remarks>
        public static string EvaluationScriptUrl
        {
            get => _evaluationScriptUrl;
            set => _evaluationScriptUrl = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <inheritdoc/>
        IFrame IExecutionContext.Frame => World?.Frame;

        internal static bool IsDefaultEvaluationScriptUrl =>
            EvaluationScriptUrl == DefaultEvaluationScriptUrl;

        internal int ContextId { get; }

        internal string ContextName { get; }

        internal CDPSession Client { get; }

        internal IsolatedWorld World { get; }

        /// <summary>
        /// Gets the names of the bindings installed in this context.
        /// </summary>
        internal HashSet<string> Bindings { get; } = new();

        private Frame Frame => World?.Frame;

        /// <inheritdoc/>
        public Task<JsonElement?> EvaluateExpressionAsync(string script) =>
            EvaluateExpressionAsync<JsonElement?>(script);

        /// <inheritdoc/>
        public Task<T> EvaluateExpressionAsync<T>(string script)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return RemoteObjectTaskToObject<T>(EvaluateExpressionInternalAsync(true, script));
        }

        /// <inheritdoc/>
        public async Task<IJSHandle> EvaluateExpressionHandleAsync(string script)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return CreateJSHandle(
                await EvaluateExpressionInternalAsync(false, script).ConfigureAwait(false)
            );
        }

        /// <inheritdoc/>
        public async Task<IJSHandle> EvaluateFunctionHandleAsync(
            string script,
            params object[] args
        )
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return CreateJSHandle(
                await EvaluateFunctionInternalAsync(false, script, args).ConfigureAwait(false)
            );
        }

        /// <inheritdoc/>
        public Task<JsonElement?> EvaluateFunctionAsync(string script, params object[] args) =>
            EvaluateFunctionAsync<JsonElement?>(script, args);

        /// <inheritdoc/>
        public Task<T> EvaluateFunctionAsync<T>(string script, params object[] args)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return RemoteObjectTaskToObject<T>(EvaluateFunctionInternalAsync(true, script, args));
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            Client.Disconnected -= OnSessionDisconnected;

            if (_puppeteerUtilQueue != null)
            {
                await _puppeteerUtilQueue.DisposeAsync().ConfigureAwait(false);
            }

            if (_puppeteerUtil != null)
            {
                await _puppeteerUtil.DisposeAsync().ConfigureAwait(false);
            }

            GC.SuppressFinalize(this);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc />
        public async Task<IJSHandle> GetPuppeteerUtilAsync()
        {
            await _puppeteerUtilQueue
                .Enqueue(async () =>
                {
                    _puppeteerUtilVersion = await Client
                        .Connection.ScriptInjector.InjectAsync(
                            async (script) =>
                            {
                                var ariaHandler = (QueryHandlers.AriaQueryHandler)
                                    CustomQuerySelectorRegistry.Default.InternalQueryHandlers[
                                        "aria"
                                    ];

                                await InstallGlobalBindingAsync(
                                        new Binding(
                                            "__ariaQuerySelector",
                                            (Func<IElementHandle, string, Task<IElementHandle>>)
                                                ariaHandler.QueryOneAsync,
                                            string.Empty,
                                            ownsArguments: true,
                                            ownsResult: true
                                        )
                                    )
                                    .ConfigureAwait(false);

                                await InstallGlobalBindingAsync(
                                        new Binding(
                                            "__ariaQuerySelectorAll",
                                            (Func<IElementHandle, string, Task<IJSHandle>>)
                                                ariaHandler.QueryAllAsJSArrayAsync,
                                            string.Empty,
                                            ownsArguments: true,
                                            ownsResult: true
                                        )
                                    )
                                    .ConfigureAwait(false);

                                var previous = _puppeteerUtil;
                                _puppeteerUtil = await EvaluateExpressionHandleAsync(script)
                                    .ConfigureAwait(false);

                                if (previous != null)
                                {
                                    await previous.DisposeAsync().ConfigureAwait(false);
                                }
                            },
                            _puppeteerUtil == null ? null : _puppeteerUtilVersion
                        )
                        .ConfigureAwait(false);
                })
                .ConfigureAwait(false);
            return _puppeteerUtil;
        }

        internal IJSHandle CreateJSHandle(RemoteObject remoteObject) =>
            remoteObject.Subtype == RemoteObjectSubtype.Node && Frame != null
                ? new CdpElementHandle(World, remoteObject)
                : new CdpJSHandle(World, remoteObject);

#if NET8_0_OR_GREATER
        [GeneratedRegex(@"^[\040\t]*\/\/[@#] sourceURL=\s*\S*?\s*$", RegexOptions.Multiline)]
        private static partial Regex GetSourceUrlRegex();
#else
        private static Regex GetSourceUrlRegex() => _sourceUrlRegex;
#endif

        private static string GetSourceUrl(string script) =>
            PuppeteerUrl.GetSourcePuppeteerUrlIfAvailable(script)?.ToString()
            ?? EvaluationScriptUrl;

        private static string GetExceptionMessage(EvaluateExceptionResponseDetails exceptionDetails)
        {
            var message = exceptionDetails.Text;
            var callFrames = exceptionDetails.StackTrace?.CallFrames;

            if (exceptionDetails.Exception != null)
            {
                var description = exceptionDetails.Exception.Description;

                if (description == null)
                {
                    return exceptionDetails.Exception.Value;
                }

                // As upstream, only a thrown primitive has no stack.
                if (
                    exceptionDetails.Exception.Subtype != RemoteObjectSubtype.Error
                    && exceptionDetails.Exception.ObjectId == null
                )
                {
                    return description;
                }

                // As upstream, the frames come from the call frames, which can name the call site.
                message = description.Split(["\n    at "], StringSplitOptions.None)[0];
            }

            var stackLines = EvaluationStackHelper.GetEvaluationStackLines(
                callFrames?.Select(frame => new ConsoleMessageLocation
                {
                    URL = frame.Url,
                    LineNumber = frame.LineNumber,
                    ColumnNumber = frame.ColumnNumber,
                    FunctionName = frame.FunctionName,
                })
            );

            return string.Join("\n", new[] { message }.Concat(stackLines));
        }

        private void OnSessionDisconnected(object sender, EventArgs e)
        {
            Client.Disconnected -= OnSessionDisconnected;

            // As upstream, the context is disposed with its session. The world owns it, so the
            // world drops it and disposes it.
            World?.ClearContext(this);
        }

        private async Task InstallGlobalBindingAsync(Binding binding)
        {
            try
            {
                if (World != null)
                {
                    World.Bindings.TryAdd(binding.Name, binding);
                    await World.AddBindingToContextAsync(this, binding.Name).ConfigureAwait(false);
                }
            }
            catch
            {
                // If the binding cannot be added, then either the browser doesn't support
                // bindings (e.g. Firefox) or the context is broken. Either breakage is
                // okay, so we ignore the error.
            }
        }

        /// <inheritdoc cref="IDisposable.Dispose" />
        private void Dispose(bool disposing) => _ = DisposeAsync();

        private async Task<T> RemoteObjectTaskToObject<T>(Task<RemoteObject> remote)
        {
            var response = await remote.ConfigureAwait(false);
            return response == null
                ? default
                : (T)RemoteObjectHelper.ValueFromRemoteObject<T>(response);
        }

        private Task<RemoteObject> EvaluateExpressionInternalAsync(
            bool returnByValue,
            string script
        ) =>
            ExecuteEvaluationAsync(
                "Runtime.evaluate",
                new Dictionary<string, object>
                {
                    ["expression"] = GetSourceUrlRegex().IsMatch(script)
                        ? script
                        : $"{script}\n//# sourceURL={GetSourceUrl(script)}",
                    ["contextId"] = ContextId,
                    ["returnByValue"] = returnByValue,
                    ["awaitPromise"] = true,
                    ["userGesture"] = true,
                }
            );

        private async Task<RemoteObject> EvaluateFunctionInternalAsync(
            bool returnByValue,
            string script,
            params object[] args
        ) =>
            await ExecuteEvaluationAsync(
                    "Runtime.callFunctionOn",
                    new RuntimeCallFunctionOnRequest
                    {
                        FunctionDeclaration = $"{script}\n//# sourceURL={GetSourceUrl(script)}\n",
                        ExecutionContextId = ContextId,
                        Arguments = await Task.WhenAll(args.Select(FormatArgumentAsync).ToArray())
                            .ConfigureAwait(false),
                        ReturnByValue = returnByValue,
                        AwaitPromise = true,
                        UserGesture = true,
                    }
                )
                .ConfigureAwait(false);

        private async Task<RemoteObject> ExecuteEvaluationAsync(string method, object args)
        {
            try
            {
                var response = await Client
                    .SendAsync<EvaluateHandleResponse>(method, args)
                    .ConfigureAwait(false);

                if (response.ExceptionDetails != null)
                {
                    throw new EvaluationFailedException(
                        "Evaluation failed: " + GetExceptionMessage(response.ExceptionDetails)
                    );
                }

                return response.Result;
            }
            catch (MessageException ex)
            {
                if (
                    ex.Message.Contains("Object reference chain is too long")
                    || ex.Message.Contains("Object couldn't be returned by value")
                )
                {
                    return default;
                }

                if (
                    ex.Message.Contains("Cannot find context with specified id")
                    || ex.Message.Contains("Inspected target navigated or closed")
                )
                {
                    throw new EvaluationFailedException(
                        "Execution context was destroyed, most likely because of a navigation.",
                        ex
                    );
                }

                throw new EvaluationFailedException(ex.Message, ex);
            }
        }

        private async Task<object> FormatArgumentAsync(object arg)
        {
            if (arg is TaskCompletionSource<object> tcs)
            {
                arg = await tcs.Task.ConfigureAwait(false);
            }

            if (arg is LazyArg lazyArg)
            {
                arg = await lazyArg(this).ConfigureAwait(false);
            }

            switch (arg)
            {
                case BigInteger big:
                    return new RuntimeCallFunctionOnRequestArgumentValue()
                    {
                        UnserializableValue = $"{big}n",
                    };

                case int integer when integer == -0:
                    return new RuntimeCallFunctionOnRequestArgumentValue()
                    {
                        UnserializableValue = "-0",
                    };

                case double d:
                    if (double.IsPositiveInfinity(d))
                    {
                        return new RuntimeCallFunctionOnRequestArgumentValue()
                        {
                            UnserializableValue = "Infinity",
                        };
                    }

                    if (double.IsNegativeInfinity(d))
                    {
                        return new RuntimeCallFunctionOnRequestArgumentValue()
                        {
                            UnserializableValue = "-Infinity",
                        };
                    }

                    if (double.IsNaN(d))
                    {
                        return new { unserializableValue = "NaN" };
                    }

                    break;

                case ICdpHandle objectHandle:
                    return objectHandle.FormatArgument(this);
            }

            return new RuntimeCallFunctionOnRequestArgument { Value = arg };
        }
    }
}
