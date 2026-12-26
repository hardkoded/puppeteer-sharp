using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp
{
    /// <summary>
    /// A LazyArg is an evaluation argument that will be resolved when the CDP call is built.
    /// </summary>
    /// <param name="context">Execution context.</param>
    /// <returns>Resolved argument.</returns>
    public delegate Task<object> LazyArg(IPuppeteerUtilWrapper context);

    internal class IsolatedWorld : Realm, IDisposable, IAsyncDisposable
    {
        internal const string MainWorldId = "__main_world__";
        internal const string PuppeteerWorldId = "__puppeteer_utility_world__";

        private readonly ILogger _logger;
        private readonly List<string> _contextBindings = new();
        private readonly TaskQueue _bindingQueue = new();
        private bool _detached;
        private TaskCompletionSource<ExecutionContext> _contextResolveTaskWrapper = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private ExecutionContext _context;
        private string _worldId;
        private string _origin;

        public IsolatedWorld(
            Frame frame,
            WebWorker worker,
            TimeoutSettings timeoutSettings,
            bool isMainWorld
        )
            : base(timeoutSettings)
        {
            Frame = frame;
            Worker = worker;
            IsMainWorld = isMainWorld;
            _worldId = isMainWorld ? MainWorldId : PuppeteerWorldId;
            _logger = Client.LoggerFactory.CreateLogger<IsolatedWorld>();

            _detached = false;
            FrameUpdated();
        }

        internal event EventHandler ContextCleared;

        /// <inheritdoc/>
        public override string Origin => _origin;

        /// <summary>
        /// This property is not upstream. It's helpful for debugging.
        /// </summary>
        internal bool IsMainWorld { get; }

        internal Frame Frame { get; }

        internal ICDPSession Client => Frame?.Client ?? Worker?.Client;

        internal CdpCDPSession CdpCDPSession => (CdpCDPSession)Client;

        internal bool HasContext => _contextResolveTaskWrapper?.Task.IsCompleted == true;

        internal ConcurrentDictionary<string, Binding> Bindings { get; } = new();

        internal override IEnvironment Environment => (IEnvironment)Frame ?? Worker;

        private WebWorker Worker { get; }

        public void Dispose()
        {
            _bindingQueue.Dispose();
            var context = _context;
            _context = null;
            context?.Dispose();
        }

        public async ValueTask DisposeAsync()
        {
            await _bindingQueue.DisposeAsync().ConfigureAwait(false);
            var context = _context;
            _context = null;
            if (context != null)
            {
                await context.DisposeAsync().ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public override Extension GetExtension()
        {
            if (Worker != null)
            {
                throw new PuppeteerException("Unable to get extension from a worker Realm.");
            }

            if (_worldId == MainWorldId || _worldId == PuppeteerWorldId)
            {
                return null;
            }

            // _worldId is the extension ID for extension worlds
            var browser = (CdpBrowser)((IPage)((CdpFrame)Frame).FrameManager.Page).Browser;
            return browser.GetCachedExtension(_worldId);
        }

        internal void FrameUpdated() => Client.MessageReceived += Client_MessageReceived;

        internal void SetOrigin(string origin) => _origin = origin;

        internal void SetWorldId(string worldId) => _worldId = worldId;

        internal async Task AddBindingToContextAsync(ExecutionContext context, string name)
        {
            // Previous operation added the binding so we are done.
            if (_contextBindings.Contains(name))
            {
                return;
            }

            await _bindingQueue
                .Enqueue(async () =>
                {
                    var expression = BindingUtils.PageBindingInitString("internal", name);
                    try
                    {
                        // TODO: In theory, it would be enough to call this just once
                        await context
                            .Client.SendAsync(
                                "Runtime.addBinding",
                                new RuntimeAddBindingRequest
                                {
                                    Name = BindingUtils.CdpBindingPrefix + name,
                                    ExecutionContextName = !string.IsNullOrEmpty(
                                        context.ContextName
                                    )
                                        ? context.ContextName
                                        : null,
                                    ExecutionContextId = string.IsNullOrEmpty(context.ContextName)
                                        ? context.ContextId
                                        : null,
                                }
                            )
                            .ConfigureAwait(false);

                        await context.EvaluateExpressionAsync(expression).ConfigureAwait(false);
                        _contextBindings.Add(name);
                    }
                    catch (Exception ex)
                    {
                        var ctxDestroyed = ex.Message.Contains("Execution context was destroyed");
                        var ctxNotFound = ex.Message.Contains(
                            "Cannot find context with specified id"
                        );
                        if (ctxDestroyed || ctxNotFound)
                        {
                            return;
                        }

                        _logger.ErrorMessage(ex.ToString());
                    }
                })
                .ConfigureAwait(false);
        }

        internal override async Task<IElementHandle> AdoptBackendNodeAsync(object backendNodeId)
        {
            var context = await GetExecutionContextAsync().ConfigureAwait(false);
            var obj = await Client
                .SendAsync<DomResolveNodeResponse>(
                    "DOM.resolveNode",
                    new DomResolveNodeRequest
                    {
                        BackendNodeId = backendNodeId,
                        ExecutionContextId = context.ContextId,
                    }
                )
                .ConfigureAwait(false);

            return context.CreateJSHandle(obj.Object) as IElementHandle;
        }

        internal override async Task<IJSHandle> TransferHandleAsync(IJSHandle handle)
        {
            var cdpHandle = (ICdpHandle)handle;
            if (((JSHandle)cdpHandle).Realm == this)
            {
                return handle;
            }

            if (cdpHandle.RemoteObject.ObjectId == null)
            {
                return handle;
            }

            var info = await Client
                .SendAsync<DomDescribeNodeResponse>(
                    "DOM.describeNode",
                    new DomDescribeNodeRequest { ObjectId = cdpHandle.RemoteObject.ObjectId }
                )
                .ConfigureAwait(false);

            var newHandle = await AdoptBackendNodeAsync(info.Node.BackendNodeId)
                .ConfigureAwait(false);
            await handle.DisposeAsync().ConfigureAwait(false);
            return newHandle;
        }

        internal override async Task<IJSHandle> AdoptHandleAsync(IJSHandle handle)
        {
            var cdpHandle = (ICdpHandle)handle;
            if (((JSHandle)cdpHandle).Realm == this)
            {
                return handle;
            }

            var nodeInfo = await Client
                .SendAsync<DomDescribeNodeResponse>(
                    "DOM.describeNode",
                    new DomDescribeNodeRequest { ObjectId = cdpHandle.RemoteObject.ObjectId }
                )
                .ConfigureAwait(false);
            return await AdoptBackendNodeAsync(nodeInfo.Node.BackendNodeId).ConfigureAwait(false);
        }

        internal void Detach()
        {
            _detached = true;
            Client.MessageReceived -= Client_MessageReceived;

            // Fails the callers that wait for the next context, which a detached frame never gets.
            // The message matches the one that WaitTask expects.
            _contextResolveTaskWrapper.TrySetException(
                new PuppeteerException("Execution context was destroyed")
            );
            _ = _contextResolveTaskWrapper.Task.Exception;
            TaskManager.TerminateAll(
                new PuppeteerException("waitForFunction failed: frame got detached.")
            );
        }

        internal async Task<ExecutionContext> GetExecutionContextAsync()
        {
            // Read before the check, so a Detach that runs in between fails this task.
            var contextTask = _contextResolveTaskWrapper.Task;

            if (_detached)
            {
                throw new PuppeteerException(
                    $"Execution Context is not available in detached frame \"{Frame.Url}\" (are you trying to evaluate?)"
                );
            }

            return await contextTask.WithTimeout(TimeoutSettings.Timeout).ConfigureAwait(false);
        }

        internal override async Task<IJSHandle> EvaluateExpressionHandleAsync(string script)
        {
            var context = await GetExecutionContextAsync().ConfigureAwait(false);
            return await context.EvaluateExpressionHandleAsync(script).ConfigureAwait(false);
        }

        internal override async Task<IJSHandle> EvaluateFunctionHandleAsync(
            string script,
            params object[] args
        )
        {
            var context = await GetExecutionContextAsync().ConfigureAwait(false);
            return await context.EvaluateFunctionHandleAsync(script, args).ConfigureAwait(false);
        }

        internal override async Task<T> EvaluateExpressionAsync<T>(string script)
        {
            var context = await GetExecutionContextAsync().ConfigureAwait(false);
            return await context.EvaluateExpressionAsync<T>(script).ConfigureAwait(false);
        }

        internal override async Task EvaluateExpressionAsync(string script)
        {
            var context = await GetExecutionContextAsync().ConfigureAwait(false);
            await context.EvaluateExpressionAsync(script).ConfigureAwait(false);
        }

        internal override async Task<T> EvaluateFunctionAsync<T>(
            string script,
            params object[] args
        )
        {
            var context = await GetExecutionContextAsync().ConfigureAwait(false);
            return await context.EvaluateFunctionAsync<T>(script, args).ConfigureAwait(false);
        }

        internal override async Task EvaluateFunctionAsync(string script, params object[] args)
        {
            var context = await GetExecutionContextAsync().ConfigureAwait(false);
            await context.EvaluateFunctionAsync(script, args).ConfigureAwait(false);
        }

        internal void ClearContext()
        {
            _contextResolveTaskWrapper.TrySetException(
                new PuppeteerException("Execution Context was destroyed")
            );

            // Nobody awaits the pending context task unless a caller is waiting for the context, and a faulted
            // task nobody awaits raises TaskScheduler.UnobservedTaskException when it is collected. Reading the
            // exception marks it observed; a caller awaiting the task still gets it.
            _ = _contextResolveTaskWrapper.Task.Exception;

            _contextResolveTaskWrapper = new TaskCompletionSource<ExecutionContext>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            _context?.Dispose();
            _context = null;
            Frame?.ClearDocumentHandle();
            ContextCleared?.Invoke(this, EventArgs.Empty);
        }

        internal void SetNewContext(
            CDPSession client,
            ContextPayload contextPayload,
            IsolatedWorld world
        )
        {
            _context = new ExecutionContext(client, contextPayload, world);

            SetContext(_context);
        }

        internal void SetContext(ExecutionContext context)
        {
            if (context is null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            _context = context;
            _contextBindings.Clear();
            _contextResolveTaskWrapper.TrySetResult(context);
            TaskManager.RerunAll();
        }

        private async void Client_MessageReceived(object sender, MessageEventArgs e)
        {
            try
            {
                switch (e.MessageID)
                {
                    case "Runtime.bindingCalled":
                        await OnBindingCalledAsync(e.MessageData.ToObject<BindingCalledResponse>())
                            .ConfigureAwait(false);
                        break;
                }
            }
            catch (Exception ex)
            {
                var message =
                    $"IsolatedWorld failed to process {e.MessageID}. {ex.Message}. {ex.StackTrace}";
                _logger.ErrorWithException(ex, message);
                Client.Close(message);
            }
        }

        private async Task OnBindingCalledAsync(BindingCalledResponse e)
        {
            if (e.ExecutionContextId != _context?.ContextId)
            {
                return;
            }

            var payload = e.BindingPayload;

            if (payload.Type != "internal")
            {
                return;
            }

            if (!_contextBindings.Contains(payload.Name))
            {
                return;
            }

            try
            {
                var context = await GetExecutionContextAsync().ConfigureAwait(false);

                if (Bindings.TryGetValue(payload.Name, out var binding))
                {
                    await binding
                        .RunAsync(
                            context,
                            payload.Seq,
                            payload.Args.Cast<object>().ToArray(),
                            payload.IsTrivial
                        )
                        .ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                if (ex.Message.Contains("Protocol error"))
                {
                    return;
                }

                _logger.ErrorMessage(ex.ToString());
            }
        }
    }
}
