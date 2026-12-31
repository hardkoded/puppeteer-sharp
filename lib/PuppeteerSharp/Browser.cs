using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.QueryHandlers;
using ReactiveExtensionsSharp;
using ReactiveExtensionsSharp.Extras;
using ReactiveExtensionsSharp.Operators;
using RxSharp = ReactiveExtensionsSharp;
#if !CDP_ONLY
using PuppeteerSharp.Bidi;
#endif

namespace PuppeteerSharp
{
    // We won't change the name just because WebDriver has a namespace with the same name.
#pragma warning disable CA1724
    /// <inheritdoc/>
    public abstract class Browser : IBrowser
#pragma warning disable CA1724
    {
        private readonly ScreenshotMutex _pageScreenshotMutex = new();
        private int _screenshotOperationsCount;

        /// <inheritdoc/>
        public event EventHandler Closed;

        /// <inheritdoc/>
        public event EventHandler<ConsoleEventArgs> Console;

        /// <inheritdoc/>
        public event EventHandler Disconnected;

        /// <inheritdoc/>
        public event EventHandler<TargetChangedArgs> TargetChanged;

        /// <inheritdoc/>
        public event EventHandler<TargetChangedArgs> TargetCreated;

        /// <inheritdoc/>
        public event EventHandler<TargetChangedArgs> TargetDestroyed;

        /// <inheritdoc/>
        public event EventHandler<TargetChangedArgs> TargetDiscovered;

        /// <inheritdoc cref="IBrowser.RequestServedFromCache"/>
        public event EventHandler<RequestEventArgs> RequestServedFromCache;

        /// <inheritdoc cref="IBrowser.Response"/>
        public event EventHandler<ResponseCreatedEventArgs> Response;

        /// <inheritdoc cref="IBrowser.RequestFailed"/>
        public event EventHandler<RequestEventArgs> RequestFailed;

        /// <inheritdoc cref="IBrowser.RequestFinished"/>
        public event EventHandler<RequestEventArgs> RequestFinished;

        /// <inheritdoc/>
        public event EventHandler<RequestEventArgs> Request;

        /// <inheritdoc/>
        public virtual string WebSocketEndpoint => Connection.Url;

        /// <inheritdoc/>
        public SupportedBrowser BrowserType { get; protected init; }

        /// <inheritdoc/>
        public Process Process => Launcher?.Process;

        /// <inheritdoc/>
        public abstract bool IsClosed { get; }

        /// <inheritdoc/>
        public virtual IBrowserContext DefaultContext { get; protected set; }

        /// <inheritdoc/>
        public int DefaultWaitForTimeout { get; set; } = Puppeteer.DefaultTimeout;

        /// <inheritdoc/>
        public virtual bool IsConnected => !Connection.IsClosed;

        /// <inheritdoc/>
        public abstract DebugInfo DebugInfo { get; }

        /// <inheritdoc/>
        public virtual ITarget Target =>
            Targets().FirstOrDefault(t => t.Type == TargetType.Browser);

        internal bool HasConsoleListeners => Console != null;

        internal Connection Connection { get; init; }

        internal ViewPortOptions DefaultViewport { get; init; }

        internal LauncherBase Launcher { get; init; }

        internal Func<Task> CloseCallback { get; init; }

        internal Func<Target, bool> IsPageTargetFunc { get; init; }

        internal abstract ProtocolType Protocol { get; }

        /// <inheritdoc/>
        public abstract Task<IPage> NewPageAsync(CreatePageOptions options = null);

        /// <inheritdoc/>
        public abstract ITarget[] Targets();

        /// <inheritdoc/>
        public abstract Task<IBrowserContext> CreateBrowserContextAsync(
            BrowserContextOptions options = null
        );

        /// <inheritdoc/>
        public abstract IBrowserContext[] BrowserContexts();

        /// <inheritdoc/>
        public abstract Task<ScreenInfo[]> ScreensAsync();

        /// <inheritdoc/>
        public abstract Task<ScreenInfo> AddScreenAsync(AddScreenParams @params);

        /// <inheritdoc/>
        public abstract Task RemoveScreenAsync(string screenId);

        /// <inheritdoc/>
        public abstract Task<Extension> InstallExtensionAsync(
            string path,
            ExtensionInstallOptions options = null
        );

        /// <inheritdoc/>
        public abstract Task UninstallExtensionAsync(Extension extension);

        /// <inheritdoc/>
        public abstract Task UninstallExtensionAsync(string id);

        /// <inheritdoc/>
        public abstract Task<IReadOnlyDictionary<string, Extension>> ExtensionsAsync();

        /// <inheritdoc/>
        public abstract Task<string> InstallPWAAsync(InstallPWAOptions options);

        /// <inheritdoc/>
        public abstract Task UninstallPWAAsync(UninstallPWAOptions options);

        /// <inheritdoc/>
        public abstract Task<IPage> LaunchPWAAsync(LaunchPWAOptions options);

        /// <inheritdoc/>
        public abstract Task<PWAState> GetPWAStateAsync(GetPWAStateOptions options);

        /// <inheritdoc/>
        public virtual Task RestrictNetworkAsync(NetworkRestrictions restrictions = null) =>
            throw new NotSupportedException(
                "RestrictNetwork is only supported with Chrome and the CDP protocol."
            );

        /// <inheritdoc/>
        public virtual Task VisualizeInputAsync(InputVisualizationOptions options) =>
            throw new NotSupportedException(
                "VisualizeInput is only supported with Chrome and the CDP protocol."
            );

        /// <inheritdoc/>
        public virtual async Task<IPage[]> PagesAsync(bool includeAll = false) =>
            (
                await Task.WhenAll(BrowserContexts().Select(t => t.PagesAsync(includeAll)))
                    .ConfigureAwait(false)
            )
                .SelectMany(p => p)
                .ToArray();

        /// <inheritdoc/>
        public abstract Task<string> GetVersionAsync();

        /// <inheritdoc/>
        public abstract Task<string> GetUserAgentAsync();

        /// <inheritdoc/>
        public abstract void Disconnect();

        /// <inheritdoc/>
        public abstract Task CloseAsync();

        /// <inheritdoc/>
        public async Task<ITarget> WaitForTargetAsync(
            Func<ITarget, bool> predicate,
            WaitForOptions options = null
        )
        {
            if (predicate == null)
            {
                throw new ArgumentNullException(nameof(predicate));
            }

            var timeout = options?.Timeout ?? DefaultWaitForTimeout;
            var cancellationToken = options?.CancellationToken ?? default;

            using var created = RxExtensions.FromEventBuffered<TargetChangedArgs>(
                h => TargetCreated += h,
                h => TargetCreated -= h
            );
            using var changed = RxExtensions.FromEventBuffered<TargetChangedArgs>(
                h => TargetChanged += h,
                h => TargetChanged -= h
            );

            try
            {
                // causeFactory: null (the default) so cancellation and timeout keep their own distinct
                // exception types below - RaceWithSignalAndTimer would otherwise use one factory for both.
                return await created
                    .AsObservable()
                    .MergeWith(changed.AsObservable())
                    .Map(e => (ITarget)e.Target)
                    .MergeWith(Observable.From(Targets()))
                    .Filter(predicate)
                    .RaceWithSignalAndTimer(TimeSpan.FromMilliseconds(timeout), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException($"Timeout of {timeout} ms exceeded");
            }
            catch (OperationCanceledException ex)
            {
                // TaskCanceledException, not the plain OperationCanceledException the timeout/cancellation
                // race defaults to: existing callers (and tests) rely on the exact pre-ReactiveExtensionsSharp cancellation type.
                // With the caller's token, as upstream rejects with the caller's signal.reason.
                throw new TaskCanceledException("A task was canceled.", ex, cancellationToken);
            }
        }

        /// <inheritdoc/>
        public void RegisterCustomQueryHandler(string name, CustomQueryHandler queryHandler)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException(
                    "Custom query handler name must not be empty",
                    nameof(name)
                );
            }

            if (queryHandler == null)
            {
                throw new ArgumentNullException(nameof(queryHandler));
            }

            CustomQuerySelectorRegistry.Default.RegisterCustomQueryHandler(name, queryHandler);
        }

        /// <inheritdoc/>
        public void UnregisterCustomQueryHandler(string name) =>
            CustomQuerySelectorRegistry.Default.UnregisterCustomQueryHandler(name);

        /// <inheritdoc/>
        public string[] GetCustomQueryHandlerNames() =>
            CustomQuerySelectorRegistry.Default.GetCustomQueryHandlerNames();

        /// <inheritdoc/>
        public void ClearCustomQueryHandlers() =>
            CustomQuerySelectorRegistry.Default.ClearCustomQueryHandlers();

        /// <inheritdoc/>
        public Task SetPermissionAsync(string origin, params PermissionEntry[] permissions) =>
            DefaultContext.SetPermissionAsync(origin, permissions);

        /// <inheritdoc/>
        public Task<CookieParam[]> GetCookiesAsync() => DefaultContext.GetCookiesAsync();

        /// <inheritdoc/>
        public Task SetCookieAsync(params CookieData[] cookies) =>
            DefaultContext.SetCookieAsync(cookies);

        /// <inheritdoc/>
        public Task DeleteCookieAsync(params CookieParam[] cookies) =>
            DefaultContext.DeleteCookieAsync(cookies);

        /// <inheritdoc/>
        public Task DeleteMatchingCookiesAsync(params DeleteCookiesRequest[] filters) =>
            DefaultContext.DeleteMatchingCookiesAsync(filters);

        /// <inheritdoc/>
        public Task<ICDPSession> CreateCDPSessionAsync() => Target.CreateCDPSessionAsync();

        /// <inheritdoc/>
        public abstract Task<WindowBounds> GetWindowBoundsAsync(string windowId);

        /// <inheritdoc/>
        public abstract Task SetWindowBoundsAsync(string windowId, WindowBounds windowBounds);

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Closes a browser launched by Puppeteer. Disconnects from any other browser.
        /// </summary>
        /// <returns>ValueTask.</returns>
        public async ValueTask DisposeAsync()
        {
            // As upstream, only a browser we launched is closed on disposal. Any other one is
            // disconnected, even when it has a callback to close it on request.
            if (CloseCallback == null || Launcher == null)
            {
                Disconnect();
            }
            else
            {
                await CloseAsync().ConfigureAwait(false);
            }

            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Starts a screenshot operation. Screenshot operations are serialized across all the browser contexts.
        /// </summary>
        /// <returns>A guard that must be disposed when the screenshot operation completes.</returns>
        internal Task<IDisposable> StartScreenshotAsync()
        {
            Interlocked.Increment(ref _screenshotOperationsCount);
            return _pageScreenshotMutex.AcquireAsync(() =>
                Interlocked.Decrement(ref _screenshotOperationsCount)
            );
        }

        /// <summary>
        /// Waits for the ongoing screenshot operations, in any browser context, to complete.
        /// </summary>
        /// <returns>
        /// A guard that blocks new screenshot operations until it is disposed,
        /// or <c>null</c> if no screenshot operations are in progress.
        /// </returns>
        internal async Task<IDisposable> WaitForScreenshotOperationsAsync()
        {
            if (Volatile.Read(ref _screenshotOperationsCount) == 0)
            {
                return null;
            }

            return await _pageScreenshotMutex.AcquireAsync().ConfigureAwait(false);
        }

        internal virtual bool IsNetworkEnabled() => true;

        internal virtual bool IsIssuesEnabled() => true;

        /// <summary>
        /// Emits <see cref="Request"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        internal void OnRequest(RequestEventArgs e) => Request?.Invoke(this, e);

        /// <summary>
        /// Emits <see cref="RequestServedFromCache"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        internal void OnRequestServedFromCache(RequestEventArgs e) =>
            RequestServedFromCache?.Invoke(this, e);

        /// <summary>
        /// Emits <see cref="Response"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        internal void OnResponse(ResponseCreatedEventArgs e) => Response?.Invoke(this, e);

        /// <summary>
        /// Emits <see cref="RequestFailed"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        internal void OnRequestFailed(RequestEventArgs e) => RequestFailed?.Invoke(this, e);

        /// <summary>
        /// Emits <see cref="RequestFinished"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        internal void OnRequestFinished(RequestEventArgs e) => RequestFinished?.Invoke(this, e);

        /// <summary>
        /// Emits <see cref="Console"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        internal void OnConsole(ConsoleEventArgs e) => Console?.Invoke(this, e);

        /// <summary>
        /// Closes a browser launched by Puppeteer. Disconnects from any other browser.
        /// </summary>
        /// <param name="disposing">Indicates whether disposal was initiated by <see cref="Dispose()"/> operation.</param>
        protected virtual void Dispose(bool disposing) => _ = DisposeAsync().AsTask();

        /// <summary>
        /// Emits <see cref="Closed"/> event.
        /// </summary>
        protected void OnClosed() => Closed?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// Emits <see cref="Disconnected"/> event.
        /// </summary>
        protected void OnDisconnected() => Disconnected?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// Emits <see cref="TargetChanged"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        protected void OnTargetChanged(TargetChangedArgs e) => TargetChanged?.Invoke(this, e);

        /// <summary>
        /// Emits <see cref="TargetCreated"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        protected void OnTargetCreated(TargetChangedArgs e) => TargetCreated?.Invoke(this, e);

        /// <summary>
        /// Emits <see cref="TargetDestroyed"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        protected void OnTargetDestroyed(TargetChangedArgs e) => TargetDestroyed?.Invoke(this, e);

        /// <summary>
        /// Emits <see cref="TargetDiscovered"/> event.
        /// </summary>
        /// <param name="e">The event arguments.</param>
        protected void OnTargetDiscovered(TargetChangedArgs e) => TargetDiscovered?.Invoke(this, e);
    }
}
