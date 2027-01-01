using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Input;
using PuppeteerSharp.PageAccessibility;
using PuppeteerSharp.QueryHandlers;

namespace PuppeteerSharp
{
    /// <inheritdoc cref="PuppeteerSharp.IFrame" />
    public abstract class Frame : IFrame, IEnvironment
    {
        private Task<ElementHandle> _documentTask;

        /// <inheritdoc />
        public event EventHandler FrameSwappedByActivation;

        internal event EventHandler FrameDetached;

        internal event EventHandler<FrameNavigatedEventArgs> FrameNavigated;

        internal event EventHandler FrameNavigatedWithinDocument;

        internal event EventHandler LifecycleEvent;

        internal event EventHandler FrameSwapped;

        /// <inheritdoc/>
        public abstract IReadOnlyCollection<IFrame> ChildFrames { get; }

        /// <inheritdoc/>
        public string Name { get; private set; }

        /// <inheritdoc/>
        public virtual string Url { get; private set; } = string.Empty;

        /// <inheritdoc/>
        public virtual bool Detached { get; private set; }

        /// <inheritdoc/>
        public abstract IPage Page { get; }

        /// <inheritdoc/>
        IFrame IFrame.ParentFrame => ParentFrame;

        /// <inheritdoc/>
        public string Id { get; internal set; }

        /// <inheritdoc/>
        public abstract ICDPSession Client { get; protected set; }

        /// <inheritdoc/>
        Realm IEnvironment.MainRealm => MainRealm;

        internal string ParentId { get; init; }

        internal string LoaderId { get; private set; } = string.Empty;

        internal List<string> LifecycleEvents { get; } = new();

        internal virtual Realm MainRealm { get; set; }

        internal virtual Realm IsolatedRealm { get; set; }

        internal IsolatedWorld MainWorld => MainRealm as IsolatedWorld;

        internal IsolatedWorld PuppeteerWorld => IsolatedRealm as IsolatedWorld;

        internal bool HasStartedLoading { get; private set; }

        internal abstract Accessibility Accessibility { get; }

        internal abstract Frame ParentFrame { get; }

        /// <summary>
        /// Logger.
        /// </summary>
        protected ILogger Logger { get; init; } = NullLogger.Instance;

        /// <inheritdoc/>
        public abstract Task<IResponse> GoToAsync(string url, NavigationOptions options);

        /// <inheritdoc/>
        public Task<IResponse> GoToAsync(
            string url,
            int? timeout = null,
            WaitUntilNavigation[] waitUntil = null
        ) => GoToAsync(url, new NavigationOptions { Timeout = timeout, WaitUntil = waitUntil });

        /// <inheritdoc/>
        public abstract Task<IResponse> WaitForNavigationAsync(NavigationOptions options = null);

        /// <inheritdoc/>
        public async Task EvaluateExpressionAsync(string script)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            ThrowIfDetached();
            await MainRealm.EvaluateExpressionAsync(script).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<T> EvaluateExpressionAsync<T>(string script)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            ThrowIfDetached();
            return await MainRealm.EvaluateExpressionAsync<T>(script).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task EvaluateFunctionAsync(string script, params object[] args)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            ThrowIfDetached();
            await MainRealm.EvaluateFunctionAsync(script, args).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<T> EvaluateFunctionAsync<T>(string script, params object[] args)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            ThrowIfDetached();
            return await MainRealm.EvaluateFunctionAsync<T>(script, args).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<IJSHandle> EvaluateExpressionHandleAsync(string script)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            ThrowIfDetached();
            return await MainRealm.EvaluateExpressionHandleAsync(script).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<IJSHandle> EvaluateFunctionHandleAsync(
            string function,
            params object[] args
        )
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(function);
            ThrowIfDetached();
            return await MainRealm
                .EvaluateFunctionHandleAsync(function, args)
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<IElementHandle> WaitForSelectorAsync(
            string selector,
            WaitForSelectorOptions options = null
        )
        {
            ThrowIfDetached();
            if (string.IsNullOrEmpty(selector))
            {
                throw new ArgumentNullException(nameof(selector));
            }

            var (updatedSelector, queryHandler, polling) =
                CustomQuerySelectorRegistry.Default.GetQueryHandlerAndSelector(selector);
            return await queryHandler
                .WaitForAsync(this, null, updatedSelector, options, polling)
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Locators.Locator Locator(string selector)
        {
            ThrowIfDetached();
            return Locators.NodeLocator.Create(this, selector);
        }

        /// <inheritdoc/>
        public Locators.Locator LocatorFunction(string func)
        {
            ThrowIfDetached();
            return Locators.FunctionLocator.Create(this, func);
        }

        /// <inheritdoc/>
        public Task<IElementHandle> WaitForXPathAsync(
            string xpath,
            WaitForSelectorOptions options = null
        )
        {
            ThrowIfDetached();
            if (string.IsNullOrEmpty(xpath))
            {
                throw new ArgumentNullException(nameof(xpath));
            }

            if (xpath.StartsWith("//", StringComparison.OrdinalIgnoreCase))
            {
                xpath = $".{xpath}";
            }

            // Not an "xpath/" selector: a custom handler named "xpath" takes precedence over the built-in one.
            return CustomQuerySelectorRegistry
                .Default.InternalQueryHandlers["xpath"]
                .WaitForAsync(this, null, xpath, options, WaitForFunctionPollingOption.Mutation);
        }

        /// <inheritdoc/>
        public Task<IJSHandle> WaitForFunctionAsync(
            string script,
            WaitForFunctionOptions options,
            params object[] args
        )
        {
            ThrowIfDetached();
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return MainRealm.WaitForFunctionAsync(script, options, args);
        }

        /// <inheritdoc/>
        public Task<IJSHandle> WaitForExpressionAsync(string script, WaitForFunctionOptions options)
        {
            ThrowIfDetached();
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return MainRealm.WaitForExpressionAsync(script, options);
        }

        /// <inheritdoc/>
        public async Task<string[]> SelectAsync(string selector, params string[] values)
        {
            ThrowIfDetached();
            var handle = await QuerySelectorAsync(selector).ConfigureAwait(false);

            if (handle == null)
            {
                throw new SelectorException($"No node found for selector: {selector}", selector);
            }

            await using (handle.ConfigureAwait(false))
            {
                return await handle.SelectAsync(values).ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public async Task<IJSHandle> QuerySelectorAllHandleAsync(string selector)
        {
            ThrowIfDetached();
            var document = await GetDocumentAsync().ConfigureAwait(false);
            return await document.QuerySelectorAllHandleAsync(selector).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<IElementHandle> QuerySelectorAsync(string selector)
        {
            ThrowIfDetached();
            var document = await GetDocumentAsync().ConfigureAwait(false);
            return await document.QuerySelectorAsync(selector).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<IElementHandle[]> QuerySelectorAllAsync(string selector)
        {
            ThrowIfDetached();
            var document = await GetDocumentAsync().ConfigureAwait(false);
            return await document.QuerySelectorAllAsync(selector).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<IElementHandle[]> QuerySelectorAllAsync(
            string selector,
            QueryOptions options
        )
        {
            ThrowIfDetached();
            var document = await GetDocumentAsync().ConfigureAwait(false);
            return await document.QuerySelectorAllAsync(selector, options).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<IElementHandle[]> XPathAsync(string expression)
        {
            ThrowIfDetached();
            var document = await GetDocumentAsync().ConfigureAwait(false);
            return await document.XPathAsync(expression).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<DeviceRequestPrompt> WaitForDevicePromptAsync(
            WaitForOptions options = null
        )
        {
            ThrowIfDetached();
            return await GetDeviceRequestPromptManager()
                .WaitForDevicePromptAsync(options)
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public abstract Task<IElementHandle> AddStyleTagAsync(AddTagOptions options);

        /// <inheritdoc/>
        public async Task<IElementHandle> AddScriptTagAsync(AddTagOptions options)
        {
            ThrowIfDetached();
            EnsureExactlyOneTagSource(options);

            var content = options.Content;

            if (!string.IsNullOrEmpty(options.Path))
            {
                content = await AsyncFileHelper.ReadAllText(options.Path).ConfigureAwait(false);
                content += "//# sourceURL=" + options.Path.Replace("\n", string.Empty);
            }

            var handle = await IsolatedRealm
                .EvaluateFunctionHandleAsync(
                    @"async (url, id, type, content) => {
                      return await new Promise((resolve, reject) => {
                        const script = document.createElement('script');
                        script.type = type;
                        script.text = content;
                        script.addEventListener(
                          'error',
                          event => {
                            reject(new Error(event.message ?? 'Could not load script'));
                          },
                          {once: true}
                        );
                        if (id) {
                          script.id = id;
                        }
                        if (url) {
                          script.src = url;
                          script.addEventListener(
                            'load',
                            () => {
                              resolve(script);
                            },
                            {once: true}
                          );
                          document.head.appendChild(script);
                        } else {
                          const abortController = new AbortController();
                          const onViolation = event => {
                            if (event.disposition !== 'enforce') {
                              return;
                            }
                            abortController.abort();
                            reject(
                              new Error(
                                `Could not add script tag: the Content Security Policy blocked it (${event.effectiveDirective})`
                              )
                            );
                          };
                          script.addEventListener('securitypolicyviolation', onViolation, {
                            signal: abortController.signal
                          });
                          document.head.appendChild(script);
                          // A posted message runs after the CSP violation task in Chrome
                          // and Firefox; timers may not run when JavaScript is disabled.
                          const {port1, port2} = new MessageChannel();
                          port1.onmessage = () => {
                            port1.close();
                            abortController.abort();
                            resolve(script);
                          };
                          port2.postMessage(undefined);
                        }
                      });
                    }",
                    options.Url,
                    options.Id,
                    options.Type,
                    content
                )
                .ConfigureAwait(false);

            return (await MainRealm.TransferHandleAsync(handle).ConfigureAwait(false))
                as IElementHandle;
        }

        /// <inheritdoc/>
        public Task<string> GetContentAsync(GetContentOptions options = null) =>
            EvaluateFunctionAsync<string>(
                @"(replaceLoneSurrogates) => {
                    let content = '';
                    for (const node of document.childNodes) {
                        switch (node) {
                        case document.documentElement:
                            content += document.documentElement.outerHTML;
                            break;
                        default:
                            content += new XMLSerializer().serializeToString(node);
                            break;
                        }
                    }

                    return replaceLoneSurrogates ? content.toWellFormed() : content;
                }",
                options?.ReplaceLoneSurrogates ?? false
            );

        /// <inheritdoc/>
        [System.Obsolete(
            "Use SetContentAsync(string, SetContentOptions) instead. The networkidle0 and networkidle2 wait conditions never worked reliably with SetContent."
        )]
        public abstract Task SetContentAsync(string html, NavigationOptions options);

        /// <inheritdoc/>
        public Task SetContentAsync(string html, SetContentOptions options = null)
#pragma warning disable CS0618 // Type or member is obsolete
            =>
            SetContentAsync(html, options?.ToNavigationOptions());
#pragma warning restore CS0618

        /// <inheritdoc/>
        public async Task<string> GetTitleAsync()
        {
            ThrowIfDetached();
            return await IsolatedRealm
                .EvaluateExpressionAsync<string>("document.title")
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task ClickAsync(string selector, ClickOptions options = null)
        {
            ThrowIfDetached();
            var handle = await QuerySelectorAsync(selector).ConfigureAwait(false);

            if (handle == null)
            {
                throw new SelectorException($"No node found for selector: {selector}", selector);
            }

            await using (handle.ConfigureAwait(false))
            {
                await handle.ClickAsync(options).ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public async Task HoverAsync(string selector)
        {
            ThrowIfDetached();
            var handle = await QuerySelectorAsync(selector).ConfigureAwait(false);

            if (handle == null)
            {
                throw new SelectorException($"No node found for selector: {selector}", selector);
            }

            await using (handle.ConfigureAwait(false))
            {
                await handle.HoverAsync().ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public async Task FocusAsync(string selector)
        {
            ThrowIfDetached();
            var handle = await QuerySelectorAsync(selector).ConfigureAwait(false);

            if (handle == null)
            {
                throw new SelectorException($"No node found for selector: {selector}", selector);
            }

            await using (handle.ConfigureAwait(false))
            {
                await handle.FocusAsync().ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public async Task TapAsync(string selector)
        {
            ThrowIfDetached();
            var handle = await QuerySelectorAsync(selector).ConfigureAwait(false);
            if (handle == null)
            {
                throw new SelectorException($"No node found for selector: {selector}", selector);
            }

            await using (handle.ConfigureAwait(false))
            {
                await handle.TapAsync().ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public async Task TypeAsync(string selector, string text, TypeOptions options = null)
        {
            ThrowIfDetached();
            var handle = await QuerySelectorAsync(selector).ConfigureAwait(false);

            if (handle == null)
            {
                throw new SelectorException($"No node found for selector: {selector}", selector);
            }

            await using (handle.ConfigureAwait(false))
            {
                await handle.TypeAsync(text, options).ConfigureAwait(false);
            }
        }

        /// <inheritdoc />
        public virtual async Task<ElementHandle> FrameElementAsync()
        {
            ThrowIfDetached();
            var parentFrame = ParentFrame;
            if (parentFrame == null)
            {
                return null;
            }

            var list = await parentFrame
                .IsolatedRealm.EvaluateFunctionHandleAsync(
                    @"() => {
                return document.querySelectorAll('iframe, frame');
            }"
                )
                .ConfigureAwait(false);

            await foreach (var iframe in list.TransposeIterableHandleAsync().ConfigureAwait(false))
            {
                var frame = await iframe.ContentFrameAsync().ConfigureAwait(false);
                if (frame?.Id == Id)
                {
                    return await parentFrame
                            .MainRealm.AdoptHandleAsync(iframe)
                            .ConfigureAwait(false) as ElementHandle;
                }

                try
                {
                    await iframe.DisposeAsync().ConfigureAwait(false);
                }
                catch
                {
                    Logger.ErrorDisposingIframe();
                }
            }

            return null;
        }

        /// <summary>
        /// Retrieves the list of extension realms within this frame.
        /// </summary>
        /// <returns>A list of <see cref="Realm"/> instances representing extension execution contexts.</returns>
        public abstract IReadOnlyList<Realm> ExtensionRealms();

        internal static void EnsureExactlyOneTagSource(AddTagOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var sources =
                (string.IsNullOrEmpty(options.Url) ? 0 : 1)
                + (string.IsNullOrEmpty(options.Path) ? 0 : 1)
                + (string.IsNullOrEmpty(options.Content) ? 0 : 1);

            if (sources != 1)
            {
                throw new ArgumentException(
                    "Exactly one of `Url`, `Path`, or `Content` must be specified."
                );
            }
        }

        /// <summary>
        /// Upstream's <c>throwIfDetached</c> decorator.
        /// </summary>
        internal void ThrowIfDetached()
        {
            if (Detached)
            {
                throw new PuppeteerException($"Attempted to use detached Frame '{Id}'.");
            }
        }

        internal void ClearDocumentHandle() => _documentTask = null;

        internal void OnLoadingStarted() => HasStartedLoading = true;

        internal void OnLoadingStopped()
        {
            LifecycleEvents.Add("DOMContentLoaded");
            LifecycleEvents.Add("load");
            LifecycleEvent?.Invoke(this, EventArgs.Empty);
        }

        internal void OnLifecycleEvent(string loaderId, string name)
        {
            if (name == "init")
            {
                LoaderId = loaderId;
                LifecycleEvents.Clear();
            }

            LifecycleEvents.Add(name);
            LifecycleEvent?.Invoke(this, EventArgs.Empty);
        }

        internal virtual void Navigated(FramePayload framePayload)
        {
            Name = framePayload.Name ?? string.Empty;
            Url = framePayload.Url + framePayload.UrlFragment;
        }

        internal void OnFrameNavigated(FrameNavigatedEventArgs e) =>
            FrameNavigated?.Invoke(this, e);

        internal void OnSwapped() => FrameSwapped?.Invoke(this, EventArgs.Empty);

        internal void NavigatedWithinDocument(string url)
        {
            Url = url;
            FrameNavigatedWithinDocument?.Invoke(this, EventArgs.Empty);
        }

        internal void Detach()
        {
            Detached = true;
            MainWorld.Detach();
            PuppeteerWorld.Detach();
            OnDetach();
            FrameDetached?.Invoke(this, EventArgs.Empty);
        }

        internal void OnFrameSwappedByActivation() =>
            FrameSwappedByActivation?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// Called when this frame is being detached. Subclasses can override to perform additional cleanup.
        /// </summary>
        protected internal virtual void OnDetach() { }

        /// <summary>
        /// Gets the prompts manager for the current client.
        /// </summary>
        /// <returns>The <see cref="DeviceRequestPromptManager"/>.</returns>
        protected internal abstract DeviceRequestPromptManager GetDeviceRequestPromptManager();

        private Task<ElementHandle> GetDocumentAsync()
        {
            if (_documentTask != null)
            {
                return _documentTask;
            }

            async Task<ElementHandle> EvaluateDocumentInContext()
            {
                var document = await IsolatedRealm
                    .EvaluateFunctionHandleAsync("() => document")
                    .ConfigureAwait(false);

                if (document is not ElementHandle)
                {
                    throw new PuppeteerException("Document is null");
                }

                return await MainRealm.TransferHandleAsync(document).ConfigureAwait(false)
                    as ElementHandle;
            }

            _documentTask = EvaluateDocumentInContext();

            return _documentTask;
        }
    }
}
