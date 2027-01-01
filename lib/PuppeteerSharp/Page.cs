using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.IO;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Input;
using PuppeteerSharp.Media;
using PuppeteerSharp.Mobile;
using PuppeteerSharp.PageAccessibility;
using PuppeteerSharp.PageCoverage;
using ReactiveExtensionsSharp;
using ReactiveExtensionsSharp.Extras;
using ReactiveExtensionsSharp.Operators;
using ReactiveExtensionsSharp.Subjects;

namespace PuppeteerSharp
{
    /// <inheritdoc/>
    [DebuggerDisplay("Page {Url}")]
    public abstract class Page : IPage
    {
        /// <summary>
        /// List of supported metrics.
        /// </summary>
        public static readonly IEnumerable<string> SupportedMetrics = new List<string>
        {
            "Timestamp",
            "Documents",
            "Frames",
            "JSEventListeners",
            "Nodes",
            "LayoutCount",
            "RecalcStyleCount",
            "LayoutDuration",
            "RecalcStyleDuration",
            "ScriptDuration",
            "TaskDuration",
            "JSHeapUsedSize",
            "JSHeapTotalSize",
            "DomContentLoaded",
            "NavigationStart",
        };

        private static readonly RecyclableMemoryStreamManager _memoryStreamManager = new();

        // A list, not a set: interceptors are awaited in the order they were added, as upstream does.
        private readonly List<Func<IRequest, Task>> _requestInterceptionTask = [];

        // Tracks in-flight requests for the page's whole lifetime, not just while something is waiting on
        // it - mirrors upstream's own #inflight$, which is wired up once in Page.ts's constructor for the
        // same reason: a WaitForNetworkIdleAsync call needs to see requests that were already in flight
        // before it was called, not just ones that start afterward.
        private readonly HashSet<string> _inFlightRequestIds = new();
        private readonly object _inFlightRequestLock = new();
        private readonly BehaviorSubject<int> _inFlightRequestCount = new(0);
        private int _screencastSessionCount;
        private Task _startScreencastTask;
        private Func<Task> _restoreBurstModeViewport;

        internal Page()
        {
            TrackNetworkActivity();
        }

        /// <inheritdoc/>
        public event EventHandler Load;

        /// <inheritdoc/>
        public event EventHandler<ErrorEventArgs> Error;

        /// <inheritdoc/>
        public event EventHandler<MetricEventArgs> Metrics;

        /// <inheritdoc/>
        public event EventHandler<DialogEventArgs> Dialog;

        /// <inheritdoc/>
        public event EventHandler DOMContentLoaded;

        /// <inheritdoc/>
        public event EventHandler<ConsoleEventArgs> Console;

        /// <inheritdoc/>
        public event EventHandler<FrameEventArgs> FrameAttached;

        /// <inheritdoc/>
        public event EventHandler<FrameEventArgs> FrameDetached;

        /// <inheritdoc/>
        public event EventHandler<FrameNavigatedEventArgs> FrameNavigated;

        /// <inheritdoc/>
        public event EventHandler<FrameEventArgs> FrameNavigatedSameDocument;

        /// <inheritdoc/>
        public event EventHandler<FrameEventArgs> FrameNavigatedNewDocument;

        /// <inheritdoc/>
        public event EventHandler<ResponseCreatedEventArgs> Response;

        /// <inheritdoc/>
        public event EventHandler<RequestEventArgs> Request;

        /// <inheritdoc/>
        public event EventHandler<RequestEventArgs> RequestFinished;

        /// <inheritdoc/>
        public event EventHandler<RequestEventArgs> RequestFailed;

        /// <inheritdoc/>
        public event EventHandler<RequestEventArgs> RequestServedFromCache;

        /// <inheritdoc/>
        public event EventHandler<IssueEventArgs> Issue;

        /// <inheritdoc/>
        public event EventHandler<PageErrorEventArgs> PageError;

        /// <inheritdoc/>
        public event EventHandler<RemoteExceptionEventArgs> ExceptionThrown;

        /// <inheritdoc/>
        public event EventHandler<WorkerEventArgs> WorkerCreated;

        /// <inheritdoc/>
        public event EventHandler<WorkerEventArgs> WorkerDestroyed;

        /// <inheritdoc/>
        public event EventHandler Close;

        /// <inheritdoc/>
        public event EventHandler<PopupEventArgs> Popup;

        /// <inheritdoc cref="ICDPSession"/>
        ICDPSession IPage.Client => Client;

        /// <inheritdoc cref="CDPSession"/>
        public abstract CDPSession Client { get; }

        /// <inheritdoc/>
        public int DefaultNavigationTimeout
        {
            get => TimeoutSettings.NavigationTimeout;
            set => TimeoutSettings.NavigationTimeout = value;
        }

        /// <inheritdoc/>
        public int DefaultTimeout
        {
            get => TimeoutSettings.Timeout;
            set => TimeoutSettings.Timeout = value;
        }

        /// <inheritdoc/>
        public abstract IFrame MainFrame { get; }

        /// <inheritdoc/>
        public abstract IFrame[] Frames { get; }

        /// <inheritdoc/>
        public abstract WebWorker[] Workers { get; }

        /// <summary>
        /// Experimental API for WebMCP. Requires Chrome 149+ with
        /// --enable-features=WebMCPTesting,DevToolsWebMCPSupport flags enabled.
        /// Only supported with CDP protocol.
        /// </summary>
        /// <exception cref="PuppeteerException">Thrown when not supported by the current browser/protocol.</exception>
        public virtual Cdp.CdpWebMcp WebMcp =>
            throw new PuppeteerException("WebMCP is only supported with Chrome DevTools Protocol.");

        /// <inheritdoc/>
        public bool IsServiceWorkerBypassed { get; protected set; }

        /// <inheritdoc/>
        public string Url => MainFrame.Url;

        /// <inheritdoc/>
        ITarget IPage.Target => Target;

        /// <inheritdoc cref="CDPSession"/>
        public abstract Target Target { get; }

        /// <inheritdoc/>
        IKeyboard IPage.Keyboard => Keyboard;

        /// <inheritdoc/>
        ITouchscreen IPage.Touchscreen => Touchscreen;

        /// <inheritdoc/>
        ICoverage IPage.Coverage => Coverage;

        /// <inheritdoc/>
        ITracing IPage.Tracing => Tracing;

        /// <inheritdoc/>
        IBluetoothEmulation IPage.Bluetooth => Bluetooth;

        /// <inheritdoc/>
        IMouse IPage.Mouse => Mouse;

        /// <inheritdoc/>
        public ViewPortOptions Viewport
        {
            get => field is null ? null : field with { };
            protected set;
        }

        /// <inheritdoc/>
        IBrowser IPage.Browser => Browser;

        /// <inheritdoc/>
        public abstract IBrowserContext BrowserContext { get; }

        /// <summary>
        /// Get an indication that the page has been closed.
        /// </summary>
        public bool IsClosed { get; protected set; }

        /// <summary>
        /// Gets the accessibility.
        /// </summary>
        IAccessibility IPage.Accessibility => Accessibility;

        /// <inheritdoc/>
        public abstract bool IsJavaScriptEnabled { get; }

        /// <summary>
        /// Timeout settings.
        /// </summary>
        public TimeoutSettings TimeoutSettings { get; set; } = new();

        /// <inheritdoc/>
        public bool IsDragInterceptionEnabled { get; protected set; }

        internal bool HasConsoleListeners => Console != null;

        /// <summary>
        /// Whether the console messages of this page are observed by anyone: the page, its browser context or its browser.
        /// </summary>
        internal bool HasAnyConsoleListeners =>
            HasConsoleListeners
            || ((BrowserContext)BrowserContext).HasConsoleListeners
            || ((Browser)Browser).HasConsoleListeners;

        internal Accessibility Accessibility => ((Frame)MainFrame)?.Accessibility;

        internal Keyboard Keyboard { get; init; }

        internal Touchscreen Touchscreen { get; init; }

        internal Coverage Coverage { get; init; }

        internal Tracing Tracing { get; init; }

        internal Mouse Mouse { get; init; }

        internal IBluetoothEmulation Bluetooth { get; init; }

        internal string TabId { get; set; } = string.Empty;

        internal bool IsDragging { get; set; }

        internal bool HasExceptionThrownListeners => ExceptionThrown != null;

        internal bool HasPopupEventListeners => Popup?.GetInvocationList().Length > 0;

        internal bool HasErrorEventListeners => Error?.GetInvocationList().Length > 0;

        /// <summary>
        /// Browser.
        /// </summary>
        protected abstract Browser Browser { get; }

        /// <summary>
        /// Whether burst mode is on.
        /// </summary>
        protected bool ScreenshotBurstModeOn { get; set; }

        /// <summary>
        /// Screenshot burst mode options.
        /// </summary>
        protected ScreenshotOptions ScreenshotBurstModeOptions { get; set; }

        /// <summary>
        /// Logger for errors that must not replace the result of an operation.
        /// </summary>
        private protected abstract ILogger Logger { get; }

        /// <inheritdoc/>
        public abstract Task SetGeolocationAsync(GeolocationOption options);

        /// <inheritdoc/>
        public abstract Task SetDragInterceptionAsync(bool enabled);

        /// <inheritdoc/>
        public abstract Task<Dictionary<string, decimal>> MetricsAsync();

        /// <inheritdoc/>
        public abstract Task CaptureHeapSnapshotAsync(HeapSnapshotOptions options);

        /// <inheritdoc/>
        public Task TapAsync(string selector) => MainFrame.TapAsync(selector);

        /// <inheritdoc/>
        public Task<IElementHandle> QuerySelectorAsync(string selector) =>
            MainFrame.QuerySelectorAsync(selector);

        /// <inheritdoc/>
        public Task<IElementHandle[]> QuerySelectorAllAsync(string selector) =>
            MainFrame.QuerySelectorAllAsync(selector);

        /// <inheritdoc/>
        public Task<IElementHandle[]> QuerySelectorAllAsync(
            string selector,
            QueryOptions options
        ) => MainFrame.QuerySelectorAllAsync(selector, options);

        /// <inheritdoc/>
        public Task<IJSHandle> QuerySelectorAllHandleAsync(string selector) =>
            MainFrame.QuerySelectorAllHandleAsync(selector);

        /// <inheritdoc/>
#pragma warning disable CS0618 // Using obsolete
        public Task<IElementHandle[]> XPathAsync(string expression) =>
            MainFrame.XPathAsync(expression);
#pragma warning restore CS0618

        /// <inheritdoc/>
        public Task<DeviceRequestPrompt> WaitForDevicePromptAsync(
            WaitForOptions options = default(WaitForOptions)
        ) => MainFrame.WaitForDevicePromptAsync(options);

        /// <inheritdoc/>
        public abstract Task ResizeAsync(int contentWidth, int contentHeight);

        /// <inheritdoc/>
        public abstract Task<string> WindowIdAsync();

        /// <inheritdoc/>
        public abstract Task<TabInfo> TabInfoAsync();

        /// <inheritdoc/>
        public virtual Task VisualizeInputAsync(InputVisualizationOptions options) =>
            throw new NotSupportedException(
                "VisualizeInput is only supported with Chrome and the CDP protocol."
            );

        /// <inheritdoc/>
        public Task<IJSHandle> EvaluateExpressionHandleAsync(string script)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return MainFrame.EvaluateExpressionHandleAsync(script);
        }

        /// <inheritdoc/>
        public Task<IJSHandle> EvaluateFunctionHandleAsync(
            string pageFunction,
            params object[] args
        )
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(pageFunction);
            return MainFrame.EvaluateFunctionHandleAsync(pageFunction, args);
        }

        /// <inheritdoc/>
        public abstract Task<NewDocumentScriptEvaluation> EvaluateFunctionOnNewDocumentAsync(
            string pageFunction,
            params object[] args
        );

        /// <inheritdoc/>
        public abstract Task RemoveScriptToEvaluateOnNewDocumentAsync(string identifier);

        /// <inheritdoc/>
        public abstract Task<NewDocumentScriptEvaluation> EvaluateExpressionOnNewDocumentAsync(
            string expression
        );

        /// <inheritdoc/>
        public abstract Task<IJSHandle> QueryObjectsAsync(IJSHandle prototypeHandle);

        /// <inheritdoc/>
        public abstract Task SetRequestInterceptionAsync(bool value);

        /// <inheritdoc/>
        public abstract Task SetOfflineModeAsync(bool value);

        /// <inheritdoc/>
        public abstract Task EmulateNetworkConditionsAsync(NetworkConditions networkConditions);

        /// <inheritdoc/>
        public abstract Task<CookieParam[]> GetCookiesAsync(params string[] urls);

        /// <inheritdoc/>
        public abstract Task SetCookieAsync(params CookieParam[] cookies);

        /// <inheritdoc/>
        public abstract Task DeleteCookieAsync(params CookieParam[] cookies);

        /// <inheritdoc/>
        public Task<IElementHandle> AddScriptTagAsync(AddTagOptions options) =>
            MainFrame.AddScriptTagAsync(options);

        /// <inheritdoc/>
        public Task<IElementHandle> AddScriptTagAsync(string url) =>
            AddScriptTagAsync(new AddTagOptions { Url = url });

        /// <inheritdoc/>
        public Task<IElementHandle> AddStyleTagAsync(AddTagOptions options) =>
            MainFrame.AddStyleTagAsync(options);

        /// <inheritdoc/>
        public Task<IElementHandle> AddStyleTagAsync(string url) =>
            AddStyleTagAsync(new AddTagOptions { Url = url });

        /// <inheritdoc/>
        public Task ExposeFunctionAsync(string name, Action puppeteerFunction) =>
            ExposeFunctionAsync(name, (Delegate)puppeteerFunction);

        /// <inheritdoc/>
        public Task ExposeFunctionAsync<TResult>(string name, Func<TResult> puppeteerFunction) =>
            ExposeFunctionAsync(name, (Delegate)puppeteerFunction);

        /// <inheritdoc/>
        public Task ExposeFunctionAsync<T, TResult>(
            string name,
            Func<T, TResult> puppeteerFunction
        ) => ExposeFunctionAsync(name, (Delegate)puppeteerFunction);

        /// <inheritdoc/>
        public Task ExposeFunctionAsync<T1, T2, TResult>(
            string name,
            Func<T1, T2, TResult> puppeteerFunction
        ) => ExposeFunctionAsync(name, (Delegate)puppeteerFunction);

        /// <inheritdoc/>
        public Task ExposeFunctionAsync<T1, T2, T3, TResult>(
            string name,
            Func<T1, T2, T3, TResult> puppeteerFunction
        ) => ExposeFunctionAsync(name, (Delegate)puppeteerFunction);

        /// <inheritdoc/>
        public Task ExposeFunctionAsync<T1, T2, T3, T4, TResult>(
            string name,
            Func<T1, T2, T3, T4, TResult> puppeteerFunction
        ) => ExposeFunctionAsync(name, (Delegate)puppeteerFunction);

        /// <inheritdoc/>
        public abstract Task RemoveExposedFunctionAsync(string name);

        /// <inheritdoc/>
        public Task<string> GetContentAsync(GetContentOptions options = null) =>
            MainFrame.GetContentAsync(options);

        /// <inheritdoc/>
        [System.Obsolete(
            "Use SetContentAsync(string, SetContentOptions) instead. The networkidle0 and networkidle2 wait conditions never worked reliably with SetContent."
        )]
        public Task SetContentAsync(string html, NavigationOptions options)
#pragma warning disable CS0618 // Type or member is obsolete
            =>
            MainFrame.SetContentAsync(html, options);
#pragma warning restore CS0618

        /// <inheritdoc/>
        public Task SetContentAsync(string html, SetContentOptions options = null) =>
            MainFrame.SetContentAsync(html, options);

        /// <inheritdoc/>
        public Task<IResponse> GoToAsync(string url, NavigationOptions options) =>
            MainFrame.GoToAsync(url, options);

        /// <inheritdoc/>
        public Task<IResponse> GoToAsync(
            string url,
            int? timeout = null,
            WaitUntilNavigation[] waitUntil = null
        ) => GoToAsync(url, new NavigationOptions { Timeout = timeout, WaitUntil = waitUntil });

        /// <inheritdoc/>
        public Task<IResponse> GoToAsync(string url, WaitUntilNavigation waitUntil) =>
            GoToAsync(url, new NavigationOptions { WaitUntil = new[] { waitUntil } });

        /// <inheritdoc/>
        public Task PdfAsync(string file) => PdfAsync(file, new PdfOptions());

        /// <inheritdoc/>
        public async Task PdfAsync(string file, PdfOptions options)
        {
            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (string.IsNullOrEmpty(file))
            {
                throw new ArgumentNullException(nameof(file));
            }

            using var outputStream = AsyncFileHelper.CreateStream(file, FileMode.Create);
            await PdfInternalAsync(outputStream, options).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task<Stream> PdfStreamAsync() => PdfStreamAsync(new PdfOptions());

        /// <inheritdoc/>
        public async Task<Stream> PdfStreamAsync(PdfOptions options)
        {
            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            // The consumer will dispose the stream
            var outputStream = _memoryStreamManager.GetStream();
            await PdfInternalAsync(outputStream, options).ConfigureAwait(false);
            outputStream.Position = 0;
            return outputStream;
        }

        /// <inheritdoc/>
        public Task<byte[]> PdfDataAsync() => PdfDataAsync(new PdfOptions());

        /// <inheritdoc/>
        public async Task<byte[]> PdfDataAsync(PdfOptions options)
        {
            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            using var outputStream = _memoryStreamManager.GetStream();
            await PdfInternalAsync(outputStream, options).ConfigureAwait(false);
            outputStream.Position = 0;

            // We have to return a copy here because the underlying stream will be returned to the pool and cleared after this method returns.
            return outputStream.ToArray();
        }

        /// <inheritdoc/>
        public abstract Task SetJavaScriptEnabledAsync(bool enabled);

        /// <inheritdoc/>
        public abstract Task SetBypassCSPAsync(bool enabled);

        /// <inheritdoc/>
        public abstract Task EmulateMediaTypeAsync(MediaType type);

        /// <inheritdoc/>
        public abstract Task EmulateMediaFeaturesAsync(IEnumerable<MediaFeatureValue> features);

        /// <inheritdoc/>
        public abstract Task SetViewportAsync(ViewPortOptions viewport);

        /// <inheritdoc/>
        public Task EmulateAsync(DeviceDescriptor options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return Task.WhenAll(
                SetViewportAsync(options.ViewPort),
                SetUserAgentAsync(options.UserAgent)
            );
        }

        /// <summary>
        /// Records this <see cref="IPage"/> using the Chrome DevTools Protocol
        /// <see href="https://chromedevtools.github.io/devtools-protocol/tot/Page/#method-startScreenRecording">Page.startScreenRecording</see> API.
        /// </summary>
        /// <remarks>
        /// Outputs mp4 video stream.
        /// To record the entire browser window instead of only the page, set
        /// <see cref="RecordOptions.BrowserWindow"/> to <c>true</c> (Chrome 159+).
        /// </remarks>
        /// <param name="options">Recording options.</param>
        /// <returns>A task which resolves to a <see cref="ScreenRecording"/> that can be used to stop the recording.</returns>
        [SuppressMessage(
            "Microsoft.Reliability",
            "CA2000:Dispose objects before losing scope",
            Justification = "The caller is responsible for disposing the returned recording."
        )]
        public async Task<ScreenRecording> RecordAsync(RecordOptions options = null)
        {
            options ??= new RecordOptions();

            if (options.MaxWidth is <= 0)
            {
                throw new PuppeteerException("`maxWidth` must be greater than 0.");
            }

            if (options.MaxHeight is <= 0)
            {
                throw new PuppeteerException("`maxHeight` must be greater than 0.");
            }

            if (options.FrameRate is <= 0)
            {
                throw new PuppeteerException("`frameRate` must be greater than 0.");
            }

            if (options.Fps is <= 0)
            {
                throw new PuppeteerException("`fps` must be greater than 0.");
            }

            Stream outputStream = null;
            try
            {
                outputStream = CreateRecordingOutputStream(options);
                var recording = CreateScreenRecording(options);

                try
                {
                    await recording.StartAsync().ConfigureAwait(false);
                }
                catch
                {
                    try
                    {
                        await recording.StopAsync().ConfigureAwait(false);
                    }
                    catch
                    {
                        // Let the original start error propagate.
                    }

                    throw;
                }

                if (outputStream != null)
                {
                    await recording.PipeAsync(outputStream).ConfigureAwait(false);
                    outputStream = null;
                }

                return recording;
            }
            finally
            {
                outputStream?.Dispose();
            }
        }

        /// <inheritdoc/>
        [Obsolete("Use RecordAsync instead.")]
        [SuppressMessage(
            "Microsoft.Reliability",
            "CA2000:Dispose objects before losing scope",
            Justification = "The caller is responsible for disposing the returned recorder."
        )]
        public async Task<ScreenRecorder> ScreencastAsync(ScreencastOptions options = null)
        {
            options ??= new ScreencastOptions();

            var dimensions = await GetNativePixelDimensionsAsync().ConfigureAwait(false);
            var viewportWidth = dimensions.Width / dimensions.DevicePixelRatio;
            var viewportHeight = dimensions.Height / dimensions.DevicePixelRatio;

            BoundingBox crop = null;
            if (options.Crop != null)
            {
                var rectangle = RoundRectangle(NormalizeRectangle(options.Crop.ToClip()));
                var (cropX, cropY) = (rectangle.X, rectangle.Y);
                var (cropWidth, cropHeight) = (rectangle.Width, rectangle.Height);

                if (cropX < 0 || cropY < 0)
                {
                    throw new PuppeteerException(
                        "`crop.x` and `crop.y` must be greater than or equal to 0."
                    );
                }

                if (cropWidth <= 0 || cropHeight <= 0)
                {
                    throw new PuppeteerException(
                        "`crop.height` and `crop.width` must be greater than or equal to 0."
                    );
                }

                if (cropX + cropWidth > (decimal)viewportWidth)
                {
                    throw new PuppeteerException(
                        $"`crop.width` cannot be larger than the viewport width ({viewportWidth})."
                    );
                }

                if (cropY + cropHeight > (decimal)viewportHeight)
                {
                    throw new PuppeteerException(
                        $"`crop.height` cannot be larger than the viewport height ({viewportHeight})."
                    );
                }

                var devicePixelRatio = (decimal)dimensions.DevicePixelRatio;
                crop = new BoundingBox(
                    cropX * devicePixelRatio,
                    cropY * devicePixelRatio,
                    cropWidth * devicePixelRatio,
                    cropHeight * devicePixelRatio
                );
            }

            if (options.Speed is not null && options.Speed <= 0)
            {
                throw new PuppeteerException("`speed` must be greater than 0.");
            }

            if (options.Scale is not null && options.Scale <= 0)
            {
                throw new PuppeteerException("`scale` must be greater than 0.");
            }

            var width = (int)Math.Round(dimensions.Width);
            var height = (int)Math.Round(dimensions.Height);

            // Open the output file before starting ffmpeg so overwrite / create
            // failures do not leave a recorder running. Matches upstream Page.screencast.
            Stream outputStream = null;
            try
            {
                outputStream = CreateScreencastOutputStream(options);
                var recorder = new ScreenRecorder(this, width, height, options, crop, outputStream);
                outputStream = null;

                try
                {
                    await StartScreencastAsync().ConfigureAwait(false);
                }
                catch
                {
                    await recorder.StopAsync().ConfigureAwait(false);
                    throw;
                }

                return recorder;
            }
            finally
            {
                outputStream?.Dispose();
            }
        }

        /// <inheritdoc/>
        public Task ScreenshotAsync(string file) => ScreenshotAsync(file, new ScreenshotOptions());

        /// <inheritdoc/>
        public async Task ScreenshotAsync(string file, ScreenshotOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var fileOptions = options.Copy();
            fileOptions.Type ??= ScreenshotOptions.GetScreenshotTypeFromFile(file);

            var data = await ScreenshotDataAsync(fileOptions).ConfigureAwait(false);

            using var fs = AsyncFileHelper.CreateStream(file, FileMode.Create);
            await fs.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task<Stream> ScreenshotStreamAsync() =>
            ScreenshotStreamAsync(new ScreenshotOptions());

        /// <inheritdoc/>
        public async Task<Stream> ScreenshotStreamAsync(ScreenshotOptions options) =>
            new MemoryStream(await ScreenshotDataAsync(options).ConfigureAwait(false));

        /// <inheritdoc/>
        public Task<string> ScreenshotBase64Async() =>
            ScreenshotBase64Async(new ScreenshotOptions());

        /// <inheritdoc/>
        public async Task<string> ScreenshotBase64Async(ScreenshotOptions options)
        {
            using var guard = await ((BrowserContext)BrowserContext)
                .StartScreenshotAsync()
                .ConfigureAwait(false);

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            options = options.Copy();
            var screenshotType = options.Type ?? ScreenshotType.Png;

            if (options.Quality.HasValue)
            {
                if (options.Quality < 0 || options.Quality > 100)
                {
                    throw new ArgumentException(
                        $"Expected 'quality' ({options.Quality}) to be between 0 and 100, inclusive."
                    );
                }

                if (screenshotType is not (ScreenshotType.Jpeg or ScreenshotType.Webp))
                {
                    throw new ArgumentException(
                        $"{screenshotType.ToString().ToLowerInvariant()} screenshots do not support 'quality'."
                    );
                }
            }

            if (options.Clip != null)
            {
                if (options.Clip.Width <= 0)
                {
                    throw new PuppeteerException("'width' in 'clip' must be positive.");
                }

                if (options.Clip.Height <= 0)
                {
                    throw new PuppeteerException("'height' in 'clip' must be positive.");
                }
            }

            options.Type = screenshotType;

            Func<Task> restoreViewport = null;
            var stack = new DisposableTasksStack();
            await using (stack.ConfigureAwait(false))
            {
                if (options.Clip != null && options.FullPage)
                {
                    throw new NotSupportedException("'clip' and 'fullPage' are mutually exclusive");
                }

                var clip =
                    options.Clip != null ? RoundRectangle(NormalizeRectangle(options.Clip)) : null;
                var captureBeyondViewport = options.CaptureBeyondViewport;

                if (options.Clip == null)
                {
                    if (options.FullPage)
                    {
                        // Overwrite clip for full page at all times.
                        clip = null;

                        // Burst mode sets the page up only before its first screenshot.
                        if (!captureBeyondViewport && !ScreenshotBurstModeOn)
                        {
                            var scrollDimensions = await ((Frame)MainFrame)
                                .IsolatedRealm.EvaluateFunctionAsync<BoundingBox>(
                                    @"() => {
                                    const element = document.documentElement;
                                    return {
                                        width: element.scrollWidth,
                                        height: element.scrollHeight,
                                    };
                                }"
                                )
                                .ConfigureAwait(false);

                            var viewport = Viewport;
                            restoreViewport = () => SetViewportAsync(viewport);

                            await SetViewportAsync(
                                    (viewport ?? new ViewPortOptions()) with
                                    {
                                        Width = Convert.ToInt32(scrollDimensions.Width),
                                        Height = Convert.ToInt32(scrollDimensions.Height),
                                    }
                                )
                                .ConfigureAwait(false);

                            stack.Defer(async () =>
                            {
                                // Burst mode keeps the expanded viewport until it is turned off.
                                if (restoreViewport == null)
                                {
                                    return;
                                }

                                try
                                {
                                    await restoreViewport().ConfigureAwait(false);
                                }
                                catch (Exception ex)
                                {
                                    Logger?.ErrorWithException(ex, ex.ToString());
                                }
                            });
                        }
                    }
                    else
                    {
                        captureBeyondViewport = false;
                    }
                }

                options.Clip = clip;
                options.CaptureBeyondViewport = captureBeyondViewport;
                var result = await PerformScreenshotAsync(screenshotType, options)
                    .ConfigureAwait(false);

                if (options.BurstMode)
                {
                    ScreenshotBurstModeOptions = options;
                    ScreenshotBurstModeOn = true;

                    // Only the first screenshot of a burst expands the viewport.
                    _restoreBurstModeViewport ??= restoreViewport;
                    restoreViewport = null;
                }

                return result;
            }
        }

        /// <inheritdoc/>
        public Task<byte[]> ScreenshotDataAsync() => ScreenshotDataAsync(new ScreenshotOptions());

        /// <inheritdoc/>
        public async Task<byte[]> ScreenshotDataAsync(ScreenshotOptions options) =>
            Convert.FromBase64String(await ScreenshotBase64Async(options).ConfigureAwait(false));

        /// <inheritdoc/>
        public Task<string> GetTitleAsync() => MainFrame.GetTitleAsync();

        /// <inheritdoc/>
        public abstract Task CloseAsync(PageCloseOptions options = null);

        /// <inheritdoc/>
        public abstract Task<IPage> OpenDevToolsAsync();

        /// <inheritdoc/>
        public abstract Task<bool> HasDevToolsAsync();

        /// <inheritdoc/>
        public abstract Task SetCacheEnabledAsync(bool enabled = true);

        /// <inheritdoc/>
        public Task ClickAsync(string selector, ClickOptions options = null) =>
            MainFrame.ClickAsync(selector, options);

        /// <inheritdoc/>
        public Task HoverAsync(string selector) => MainFrame.HoverAsync(selector);

        /// <inheritdoc/>
        public Task FocusAsync(string selector) => MainFrame.FocusAsync(selector);

        /// <inheritdoc/>
        public Task TypeAsync(string selector, string text, TypeOptions options = null) =>
            MainFrame.TypeAsync(selector, text, options);

        /// <inheritdoc/>
        public Task EvaluateExpressionAsync(string script)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return MainFrame.EvaluateExpressionAsync(script);
        }

        /// <inheritdoc/>
        public Task<T> EvaluateExpressionAsync<T>(string script)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return MainFrame.EvaluateExpressionAsync<T>(script);
        }

        /// <inheritdoc/>
        public Task EvaluateFunctionAsync(string script, params object[] args)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return MainFrame.EvaluateFunctionAsync(script, args);
        }

        /// <inheritdoc/>
        public Task<T> EvaluateFunctionAsync<T>(string script, params object[] args)
        {
            using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script);
            return MainFrame.EvaluateFunctionAsync<T>(script, args);
        }

        /// <inheritdoc/>
        public abstract Task SetUserAgentAsync(
            string userAgent,
            UserAgentMetadata userAgentMetadata = null
        );

        /// <inheritdoc/>
        public abstract Task SetUserAgentAsync(SetUserAgentOptions options);

        /// <inheritdoc/>
        public abstract Task SetExtraHttpHeadersAsync(Dictionary<string, string> headers);

        /// <inheritdoc/>
        public abstract Task AuthenticateAsync(Credentials credentials);

        /// <inheritdoc/>
        public abstract Task<IResponse> ReloadAsync(ReloadOptions options);

        /// <inheritdoc/>
        public Task<IResponse> ReloadAsync(
            int? timeout = null,
            WaitUntilNavigation[] waitUntil = null
        ) => ReloadAsync(new ReloadOptions { Timeout = timeout, WaitUntil = waitUntil });

        /// <inheritdoc/>
        public Task<string[]> SelectAsync(string selector, params string[] values) =>
            MainFrame.SelectAsync(selector, values);

        /// <inheritdoc/>
        public Task<IJSHandle> WaitForFunctionAsync(
            string script,
            WaitForFunctionOptions options = null,
            params object[] args
        ) => MainFrame.WaitForFunctionAsync(script, options ?? new WaitForFunctionOptions(), args);

        /// <inheritdoc/>
        public Task<IJSHandle> WaitForFunctionAsync(string script, params object[] args) =>
            WaitForFunctionAsync(script, null, args);

        /// <inheritdoc/>
        public Task<IJSHandle> WaitForExpressionAsync(
            string script,
            WaitForFunctionOptions options = null
        ) => MainFrame.WaitForExpressionAsync(script, options ?? new WaitForFunctionOptions());

        /// <inheritdoc/>
        public Task<IElementHandle> WaitForSelectorAsync(
            string selector,
            WaitForSelectorOptions options = null
        ) => MainFrame.WaitForSelectorAsync(selector, options ?? new WaitForSelectorOptions());

        /// <inheritdoc/>
        public Locators.Locator Locator(string selector) =>
            Locators.NodeLocator.Create(this, selector);

        /// <inheritdoc/>
        public Locators.Locator LocatorFunction(string func) =>
            Locators.FunctionLocator.Create(this, func);

        /// <inheritdoc/>
#pragma warning disable CS0618 // WaitForXPathAsync is obsolete
        public Task<IElementHandle> WaitForXPathAsync(
            string xpath,
            WaitForSelectorOptions options = null
        ) => MainFrame.WaitForXPathAsync(xpath, options ?? new WaitForSelectorOptions());
#pragma warning restore CS0618

        /// <inheritdoc/>
        public Task<IResponse> WaitForNavigationAsync(NavigationOptions options = null) =>
            MainFrame.WaitForNavigationAsync(options);

        /// <inheritdoc/>
        public async Task WaitForNetworkIdleAsync(WaitForNetworkIdleOptions options = null)
        {
            var timeout = options?.Timeout ?? DefaultTimeout;
            var idleTime = options?.IdleTime ?? 500;
            var concurrency = options?.Concurrency ?? 0;
            var cancellationToken = options?.CancellationToken ?? default;

            try
            {
                // _inFlightRequestCount is a page-lifetime BehaviorSubject (see TrackNetworkActivity), not
                // something built fresh here - it already reflects any requests that were in flight before
                // this call, not just ones that start afterward.
                var idleReached = _inFlightRequestCount
                    .AsObservable()
                    .Map(count => count <= concurrency)
                    .DistinctUntilChanged()
                    .SwitchMap(idle =>
                        idle
                            ? Observable.Timer(TimeSpan.FromMilliseconds(idleTime))
                            : Observable.Never<long>()
                    )
                    .Map(_ => Unit.Default);

                await idleReached
                    .RaceWith(CloseSignal<Unit>())
                    .RaceWithSignalAndTimer(TimeSpan.FromMilliseconds(timeout), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException($"Timeout of {timeout} ms exceeded");
            }
            catch (OperationCanceledException)
            {
                // With the caller's token, as upstream rejects with the caller's signal.reason.
                throw TaskHelper.CreateTaskCanceledException(cancellationToken);
            }
        }

        /// <inheritdoc/>
        public Task<IRequest> WaitForRequestAsync(string url, WaitForOptions options = null) =>
            WaitForRequestAsync(request => request.Url == url, options);

        /// <inheritdoc/>
        public async Task<IRequest> WaitForRequestAsync(
            Func<IRequest, bool> predicate,
            WaitForOptions options = null
        )
        {
            var timeout = options?.Timeout ?? DefaultTimeout;
            var cancellationToken = options?.CancellationToken ?? default;

            var requestReceived = Observable
                .FromEvent<RequestEventArgs>(h => Request += h, h => Request -= h)
                .Map(e => e.Request)
                .Filter(predicate);

            try
            {
                return await requestReceived
                    .RaceWith(CloseSignal<IRequest>())
                    .RaceWithSignalAndTimer(TimeSpan.FromMilliseconds(timeout), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException($"Timeout of {timeout} ms exceeded");
            }
            catch (OperationCanceledException)
            {
                // With the caller's token, as upstream rejects with the caller's signal.reason.
                throw TaskHelper.CreateTaskCanceledException(cancellationToken);
            }
        }

        /// <inheritdoc/>
        public Task<IFrame> WaitForFrameAsync(string url, WaitForOptions options = null) =>
            WaitForFrameAsync((frame) => frame.Url == url, options);

        /// <inheritdoc/>
        public async Task<IFrame> WaitForFrameAsync(
            Func<IFrame, bool> predicate,
            WaitForOptions options = null
        )
        {
            if (predicate == null)
            {
                throw new ArgumentNullException(nameof(predicate));
            }

            var timeout = options?.Timeout ?? DefaultTimeout;
            var cancellationToken = options?.CancellationToken ?? default;

            using var attached = RxExtensions.FromEventBuffered<FrameEventArgs>(
                h => FrameAttached += h,
                h => FrameAttached -= h
            );
            using var navigated = RxExtensions.FromEventBuffered<FrameNavigatedEventArgs>(
                h => FrameNavigated += h,
                h => FrameNavigated -= h
            );

            try
            {
                return await attached
                    .AsObservable()
                    .Map(e => e.Frame)
                    .MergeWith(navigated.AsObservable().Map(e => e.Frame))
                    .MergeWith(Observable.From(Frames))
                    .Filter(predicate)
                    .RaceWith(CloseSignal<IFrame>())
                    .RaceWithSignalAndTimer(TimeSpan.FromMilliseconds(timeout), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException($"Timeout of {timeout} ms exceeded");
            }
            catch (OperationCanceledException)
            {
                // With the caller's token, as upstream rejects with the caller's signal.reason.
                throw TaskHelper.CreateTaskCanceledException(cancellationToken);
            }
        }

        /// <inheritdoc/>
        public Task<IResponse> WaitForResponseAsync(string url, WaitForOptions options = null) =>
            WaitForResponseAsync(response => response.Url == url, options);

        /// <inheritdoc/>
        public Task<IResponse> WaitForResponseAsync(
            Func<IResponse, bool> predicate,
            WaitForOptions options = null
        ) => WaitForResponseAsync((response) => Task.FromResult(predicate(response)), options);

        /// <inheritdoc/>
        public async Task<IResponse> WaitForResponseAsync(
            Func<IResponse, Task<bool>> predicate,
            WaitForOptions options = null
        )
        {
            var timeout = options?.Timeout ?? DefaultTimeout;
            var cancellationToken = options?.CancellationToken ?? default;

            var responseReceived = Observable
                .FromEvent<ResponseCreatedEventArgs>(h => Response += h, h => Response -= h)
                .Map(e => e.Response)
                .FilterAsync(predicate);

            try
            {
                return await responseReceived
                    .RaceWith(CloseSignal<IResponse>())
                    .RaceWithSignalAndTimer(TimeSpan.FromMilliseconds(timeout), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException($"Timeout of {timeout} ms exceeded");
            }
            catch (OperationCanceledException)
            {
                // With the caller's token, as upstream rejects with the caller's signal.reason.
                throw TaskHelper.CreateTaskCanceledException(cancellationToken);
            }
        }

        /// <inheritdoc/>
        public abstract Task<FileChooser> WaitForFileChooserAsync(WaitForOptions options = null);

        /// <inheritdoc/>
        public abstract Task<IResponse> GoBackAsync(NavigationOptions options = null);

        /// <inheritdoc/>
        public abstract Task<IResponse> GoForwardAsync(NavigationOptions options = null);

        /// <inheritdoc/>
        public virtual async Task SetBurstModeOffAsync()
        {
            ScreenshotBurstModeOn = false;

            if (_restoreBurstModeViewport != null)
            {
                // Kept until it succeeds, so that a failed restore can be tried again.
                await _restoreBurstModeViewport().ConfigureAwait(false);
                _restoreBurstModeViewport = null;
            }
        }

        /// <inheritdoc/>
        public abstract Task BringToFrontAsync();

        /// <inheritdoc/>
        public abstract Task EmulateVisionDeficiencyAsync(VisionDeficiency type);

        /// <inheritdoc/>
        public abstract Task EmulateTimezoneAsync(string timezoneId);

        /// <inheritdoc/>
        public abstract Task EmulateLocaleAsync(string locale = null);

        /// <inheritdoc/>
        public abstract Task EmulateIdleStateAsync(EmulateIdleOverrides idleOverrides = null);

        /// <inheritdoc/>
        public abstract Task EmulateCPUThrottlingAsync(decimal? factor = null);

        /// <inheritdoc/>
        public abstract Task EmulateFocusedPageAsync(bool enabled);

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            try
            {
                await CloseAsync().ConfigureAwait(false);
            }
            catch
            {
                // Closing on dispose might not be bulletproof.
                // If the user didn't close the page explicitly, we won't fail.
            }

            GC.SuppressFinalize(this);
        }

        /// <inheritdoc />
        public void AddRequestInterceptor(Func<IRequest, Task> interceptionTask)
        {
            if (interceptionTask is null)
            {
                throw new ArgumentNullException(nameof(interceptionTask));
            }

            lock (_requestInterceptionTask)
            {
                if (!_requestInterceptionTask.Contains(interceptionTask))
                {
                    _requestInterceptionTask.Add(interceptionTask);
                }
            }
        }

        /// <inheritdoc />
        public void RemoveRequestInterceptor(Func<IRequest, Task> interceptionTask)
        {
            if (interceptionTask is null)
            {
                throw new ArgumentNullException(nameof(interceptionTask));
            }

            lock (_requestInterceptionTask)
            {
                _requestInterceptionTask.Remove(interceptionTask);
            }
        }

        /// <inheritdoc />
        public Task<ICDPSession> CreateCDPSessionAsync() => Target.CreateCDPSessionAsync();

        /// <inheritdoc />
        public abstract Task SetBypassServiceWorkerAsync(bool bypass);

        /// <inheritdoc />
        public abstract Task TriggerExtensionActionAsync(Extension extension);

        /// <summary>
        /// Retrieves the list of extension realms inside the main frame of this page.
        /// Shortcut for <c>MainFrame.ExtensionRealms()</c>.
        /// </summary>
        /// <returns>A list of <see cref="Realm"/> instances representing extension execution contexts.</returns>
        public abstract IReadOnlyList<Realm> ExtensionRealms();

        internal void OnIssue(IssueEventArgs e) => Issue?.Invoke(this, e);

        internal void OnPopup(IPage popupPage) =>
            Popup?.Invoke(this, new PopupEventArgs { PopupPage = popupPage });

        /// <summary>
        /// Raises the <see cref="Dialog"/> event.
        /// </summary>
        /// <param name="message">Dialog message.</param>
        internal void OnDialog(PageJavascriptDialogOpeningResponse message)
        {
            var dialog = new CdpDialog(
                Client,
                message.Type,
                message.Message,
                message.DefaultPrompt
            );
            Dialog?.Invoke(this, new DialogEventArgs(dialog));
        }

        /// <summary>
        /// Raises the <see cref="Dialog"/> event.
        /// </summary>
        /// <param name="e">Dialog event args.</param>
        internal void OnDialog(DialogEventArgs e)
        {
            Dialog?.Invoke(this, e);
        }

        /// <summary>
        /// Raises the <see cref="FrameAttached"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnFrameAttached(FrameEventArgs e) => FrameAttached?.Invoke(this, e);

        /// <summary>
        /// Raises the <see cref="FrameDetached"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnFrameDetached(FrameEventArgs e) => FrameDetached?.Invoke(this, e);

        /// <summary>
        /// Raises the <see cref="RequestFinished"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnRequestFinished(RequestEventArgs e)
        {
            RequestFinished?.Invoke(this, e);
            (BrowserContext as PuppeteerSharp.BrowserContext)?.OnRequestFinished(e);
            Browser?.OnRequestFinished(e);
        }

        /// <summary>
        /// Raises the <see cref="RequestFailed"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnRequestFailed(RequestEventArgs e)
        {
            RequestFailed?.Invoke(this, e);
            (BrowserContext as PuppeteerSharp.BrowserContext)?.OnRequestFailed(e);
            Browser?.OnRequestFailed(e);
        }

        /// <summary>
        /// Raises the <see cref="RequestServedFromCache"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnRequestServedFromCache(RequestEventArgs e)
        {
            RequestServedFromCache?.Invoke(this, e);
            (BrowserContext as PuppeteerSharp.BrowserContext)?.OnRequestServedFromCache(e);
            Browser?.OnRequestServedFromCache(e);
        }

        /// <summary>
        /// Raises the <see cref="Response"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnResponse(ResponseCreatedEventArgs e)
        {
            Response?.Invoke(this, e);
            (BrowserContext as PuppeteerSharp.BrowserContext)?.OnResponse(e);
            Browser?.OnResponse(e);
        }

        /// <summary>
        /// Raises the <see cref="Request"/> event.
        /// </summary>
        /// <param name="request">Request object.</param>
        internal void OnRequest(IRequest request)
        {
            if (request == null)
            {
                return;
            }

            EnqueueInterceptorHandlers(request);
            Request?.Invoke(this, new RequestEventArgs(request));
        }

        /// <summary>
        /// Enqueues registered interceptor handlers for the request without firing the Request event.
        /// This is used for duplicate requests (e.g., Firefox BiDi speculative loading) where we need
        /// to run the handlers but don't want to notify the user multiple times.
        /// </summary>
        /// <param name="request">Request object.</param>
        internal void EnqueueInterceptorHandlers(IRequest request)
        {
            if (request == null)
            {
                return;
            }

            if (request is IInterceptableRequest interceptableRequest)
            {
                lock (_requestInterceptionTask)
                {
                    foreach (var subscriber in _requestInterceptionTask)
                    {
                        interceptableRequest.EnqueueInterceptionAction(subscriber);
                    }
                }
            }
        }

        /// <summary>
        /// Starts a CDP screencast session.
        /// </summary>
        /// <remarks>
        /// Registers the screencast frame listener before starting screencast so the first frame is not missed
        /// while <c>Page.startScreencast</c> is in flight (upstream puppeteer/puppeteer#15389).
        /// </remarks>
        /// <returns>A <see cref="Task"/> that completes when the screencast has started.</returns>
        internal async Task StartScreencastAsync()
        {
            _screencastSessionCount++;
            if (_startScreencastTask == null)
            {
                var tcs = new TaskCompletionSource<bool>();
                void OnScreencastFrame(object sender, MessageEventArgs e)
                {
                    if (e.MessageID == "Page.screencastFrame")
                    {
                        Client.MessageReceived -= OnScreencastFrame;
                        tcs.TrySetResult(true);
                    }
                }

                Client.MessageReceived += OnScreencastFrame;
                _startScreencastTask = Client
                    .SendAsync("Page.startScreencast", new { format = "png" })
                    .ContinueWith(_ => tcs.Task, TaskScheduler.Default)
                    .Unwrap();
            }

            await _startScreencastTask.ConfigureAwait(false);
        }

        /// <summary>
        /// Stops a CDP screencast session.
        /// </summary>
        /// <returns>A <see cref="Task"/> that completes when the screencast has stopped.</returns>
        internal async Task StopScreencastAsync()
        {
            _screencastSessionCount--;
            if (_startScreencastTask == null)
            {
                return;
            }

            _startScreencastTask = null;
            if (_screencastSessionCount == 0)
            {
                await Client.SendAsync("Page.stopScreencast").ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Raises the <see cref="Request"/> event without enqueueing handlers.
        /// Used when handlers have already been enqueued separately.
        /// </summary>
        /// <param name="e">Request event arguments.</param>
        internal void OnRequest(RequestEventArgs e) => Request?.Invoke(this, e);

        /// <summary>
        /// Raises the <see cref="DOMContentLoaded"/> event.
        /// </summary>
        internal void OnDOMContentLoaded() => DOMContentLoaded?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// Raises the <see cref="Load"/> event.
        /// </summary>
        internal void OnLoad() => Load?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// Raises the <see cref="FrameNavigated"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnFrameNavigated(FrameNavigatedEventArgs e) =>
            FrameNavigated?.Invoke(this, e);

        /// <summary>
        /// Raises the <see cref="FrameNavigatedSameDocument"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnFrameNavigatedSameDocument(FrameEventArgs e) =>
            FrameNavigatedSameDocument?.Invoke(this, e);

        /// <summary>
        /// Raises the <see cref="FrameNavigatedNewDocument"/> event.
        /// </summary>
        /// <param name="e">Event arguments.</param>
        internal void OnFrameNavigatedNewDocument(FrameEventArgs e) =>
            FrameNavigatedNewDocument?.Invoke(this, e);

        /// <summary>
        /// Creates a protocol-specific screen recording instance.
        /// </summary>
        /// <param name="options">Recording options.</param>
        /// <returns>A screen recording instance.</returns>
        protected internal abstract ScreenRecording CreateScreenRecording(RecordOptions options);

        /// <summary>
        /// Dispose resources.
        /// </summary>
        /// <param name="disposing">Indicates whether disposal was initiated by <see cref="Dispose()"/> operation.</param>
        protected virtual void Dispose(bool disposing)
        {
            Mouse.Dispose();
            _inFlightRequestCount.Dispose();
            _ = DisposeAsync();
        }

        /// <summary>
        /// Raises the <see cref="WorkerDestroyed"/> event.
        /// </summary>
        /// <param name="worker">Worker.</param>
        protected void OnWorkerDestroyed(WebWorker worker) =>
            WorkerDestroyed?.Invoke(this, new WorkerEventArgs(worker));

        /// <summary>
        /// Raises the <see cref="WorkerCreated"/> event.
        /// </summary>
        /// <param name="worker">Worker.</param>
        protected void OnWorkerCreated(WebWorker worker) =>
            WorkerCreated?.Invoke(this, new WorkerEventArgs(worker));

        /// <summary>
        /// Raises the <see cref="Close"/> event.
        /// </summary>
        protected void OnClose() => Close?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// Raises the <see cref="Console"/> event.
        /// </summary>
        /// <param name="e">Event args.</param>
        protected void OnConsole(ConsoleEventArgs e)
        {
            Console?.Invoke(this, e);
            ((BrowserContext)BrowserContext).OnConsole(e);
            ((Browser)Browser).OnConsole(e);
        }

        /// <summary>
        /// Raises the <see cref="Metrics"/> event.
        /// </summary>
        /// <param name="e">Event args.</param>
        protected void OnMetrics(MetricEventArgs e) => Metrics?.Invoke(this, e);

        /// <summary>
        /// Raises the <see cref="PageError"/> event.
        /// </summary>
        /// <param name="e">Event args.</param>
        protected void OnPageError(PageErrorEventArgs e) => PageError?.Invoke(this, e);

        /// <summary>
        /// Raises the <see cref="ExceptionThrown"/> event.
        /// </summary>
        /// <param name="e">Event args.</param>
        protected void OnExceptionThrown(RemoteExceptionEventArgs e) =>
            ExceptionThrown?.Invoke(this, e);

        /// <summary>
        /// Raises the <see cref="Error"/> event.
        /// </summary>
        /// <param name="e">Event args.</param>
        protected void OnError(ErrorEventArgs e) => Error?.Invoke(this, e);

        /// <summary>
        /// PDF implementation.
        /// </summary>
        /// <param name="outputStream">Where to write the PDF bytes.</param>
        /// <param name="options">PDF options.</param>
        /// <returns>PDF data.</returns>
        protected abstract Task PdfInternalAsync(Stream outputStream, PdfOptions options);

        /// <summary>
        /// Screenshot implementation.
        /// </summary>
        /// <param name="type">Screenshot type.</param>
        /// <param name="options">Options.</param>
        /// <returns>The screenshot as a base64 string.</returns>
        protected abstract Task<string> PerformScreenshotAsync(
            ScreenshotType type,
            ScreenshotOptions options
        );

        /// <summary>
        /// Internal add exposed functions.
        /// </summary>
        /// <param name="name">Function name.</param>
        /// <param name="puppeteerFunction">Puppeteer function.</param>
        /// <returns>A <see cref="Task"/> that completes when the function has been added.</returns>
        protected abstract Task ExposeFunctionAsync(string name, Delegate puppeteerFunction);

        private static Stream CreateScreencastOutputStream(ScreencastOptions options) =>
            CreateRecordingOutputStream(options.Path, options.Overwrite);

        private static Stream CreateRecordingOutputStream(RecordOptions options) =>
            CreateRecordingOutputStream(options.Path, options.Overwrite);

        private static Stream CreateRecordingOutputStream(string path, bool? overwrite)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            var directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
            {
                // Upstream mkdir uses {recursive: overwrite ?? true}. .NET's
                // Directory.CreateDirectory is always recursive and is a no-op
                // when the directory already exists.
                Directory.CreateDirectory(directory);
            }

            var fileMode = (overwrite ?? true) ? FileMode.Create : FileMode.CreateNew;
            return AsyncFileHelper.CreateStream(path, fileMode);
        }

        private Clip RoundRectangle(Clip clip)
        {
            var x = MathHelper.RoundHalfUp(clip.X);
            var y = MathHelper.RoundHalfUp(clip.Y);

            return new Clip
            {
                X = x,
                Y = y,
                Width = MathHelper.RoundHalfUp(clip.Width + clip.X - x),
                Height = MathHelper.RoundHalfUp(clip.Height + clip.Y - y),
                Scale = clip.Scale,
            };
        }

        private Clip NormalizeRectangle(Clip clip)
        {
            return new Clip()
            {
                Scale = clip.Scale,
                X = clip.Width < 0 ? clip.X + clip.Width : clip.X,
                Y = clip.Height < 0 ? clip.Y + clip.Height : clip.Y,
                Width = Math.Abs(clip.Width),
                Height = Math.Abs(clip.Height),
            };
        }

        private async Task<NativePixelDimensions> GetNativePixelDimensionsAsync()
        {
            var result = await MainFrame
                .EvaluateFunctionAsync<decimal[]>(
                    @"() => {
                    // Frames are whole pixels, so round off any floating-point error
                    // (e.g. 800 * 1.15 = 919.99...) that would make ffmpeg's pad filter
                    // one pixel smaller than the frames.
                    return [
                        Math.round(window.visualViewport.width * window.devicePixelRatio),
                        Math.round(window.visualViewport.height * window.devicePixelRatio),
                        window.devicePixelRatio,
                    ];
                }"
                )
                .ConfigureAwait(false);

            return new NativePixelDimensions
            {
                Width = (double)result[0],
                Height = (double)result[1],
                DevicePixelRatio = (double)result[2],
            };
        }

        private Observable<T> CloseSignal<T>() =>
            Observable
                .FromEvent<EventHandler, EventArgs>(
                    h => Close += h,
                    h => Close -= h,
                    onNext => (_, args) => onNext(args)
                )
                .Map<EventArgs, T>(_ =>
                    throw new TargetClosedException("Target closed", "Page closed")
                );

        // Wires up _inFlightRequestCount for the page's whole life - called once from the constructor, not
        // per WaitForNetworkIdleAsync call - so it already reflects reality by the time anything waits on
        // it. Only fires OnNext when the set actually changes, so a request that fires both Response and
        // RequestFinished (common - Response is headers-received, RequestFinished is body-complete, and not
        // every request gets both) only counts as one net change, not two.
        private void TrackNetworkActivity()
        {
            void Add(string id)
            {
                lock (_inFlightRequestLock)
                {
                    if (_inFlightRequestIds.Add(id))
                    {
                        _inFlightRequestCount.OnNext(_inFlightRequestIds.Count);
                    }
                }
            }

            void Remove(string id)
            {
                lock (_inFlightRequestLock)
                {
                    if (_inFlightRequestIds.Remove(id))
                    {
                        _inFlightRequestCount.OnNext(_inFlightRequestIds.Count);
                    }
                }
            }

            Request += (_, e) => Add(e.Request.Id);
            Response += (_, e) => Remove(e.Response.Request.Id);
            RequestFinished += (_, e) => Remove(e.Request.Id);
            RequestFailed += (_, e) => Remove(e.Request.Id);
        }

        private struct NativePixelDimensions
        {
            public double Width { get; set; }

            public double Height { get; set; }

            public double DevicePixelRatio { get; set; }
        }
    }
}
