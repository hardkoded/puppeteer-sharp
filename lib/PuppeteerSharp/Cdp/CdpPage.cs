// * MIT License
//  *
//  * Copyright (c) Darío Kondratiuk
//  *
//  * Permission is hereby granted, free of charge, to any person obtaining a copy
//  * of this software and associated documentation files (the "Software"), to deal
//  * in the Software without restriction, including without limitation the rights
//  * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
//  * copies of the Software, and to permit persons to whom the Software is
//  * furnished to do so, subject to the following conditions:
//  *
//  * The above copyright notice and this permission notice shall be included in all
//  * copies or substantial portions of the Software.
//  *
//  * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
//  * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
//  * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
//  * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
//  * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
//  * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
//  * SOFTWARE.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Cdp.Messaging.Protocol.Network;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;
using PuppeteerSharp.Media;
using PuppeteerSharp.PageAccessibility;
using PuppeteerSharp.PageCoverage;
using StackTrace = PuppeteerSharp.Cdp.Messaging.StackTrace;

namespace PuppeteerSharp.Cdp;

/// <inheritdoc />
public class CdpPage : Page
{
    private readonly ConcurrentDictionary<string, CdpWebWorker> _workers = new();
    private readonly ITargetManager _targetManager;
    private readonly CdpWebMcp _webMcp;
    private readonly CdpEmulationManager _emulationManager;
    private readonly ILogger _logger;
    private readonly Task _closedFinishedTask;
    private readonly ConcurrentDictionary<string, Binding> _bindings = new();
    private readonly ConcurrentDictionary<
        Guid,
        TaskCompletionSource<FileChooser>
    > _fileChooserInterceptors = new();
    private readonly ConcurrentDictionary<string, string> _exposedFunctions = new();
    private readonly ConditionalWeakTable<CDPSession, StrongBox<bool>> _attachedSessions = new();

    private int _markedClosed;

    private CdpPage(CdpCDPSession client, CdpTarget target)
    {
        PrimaryTargetClient = client;
        TabTargetClient = (CdpCDPSession)client.ParentSession;
        TabTarget = (CdpTarget)TabTargetClient.Target;
        TabId = TabTarget.TargetId;
        PrimaryTarget = target;
        _targetManager = target.TargetManager;
        Keyboard = new CdpKeyboard(client);
        Mouse = new CdpMouse(client, Keyboard, () => IsDragInterceptionEnabled);
        Touchscreen = new CdpTouchscreen(client, Keyboard);
        Tracing = new Tracing(client);
        Coverage = new Coverage(client);

        _emulationManager = new CdpEmulationManager(client);
        _logger = Client.Connection.LoggerFactory.CreateLogger<Page>();
        FrameManager = new FrameManager(
            client,
            this,
            TimeoutSettings,
            target.Browser.IsNetworkEnabled(),
            target.Browser.IsIssuesEnabled(),
            ((CdpBrowser)target.Browser).InputVisualization()
        );
        _webMcp = new CdpWebMcp(client, FrameManager);
        // Use browser context's connection, as current Bluetooth emulation in Chromium is
        // implemented on the browser context level, and not tied to the specific tab.
        Bluetooth = new CdpBluetoothEmulation(PrimaryTargetClient.Connection);

        FrameManager.FrameAttached += (_, e) => OnFrameAttached(e);
        FrameManager.FrameDetached += (_, e) => OnFrameDetached(e);
        FrameManager.FrameNavigated += (_, e) => OnFrameNavigated(e);
        FrameManager.FrameNavigatedWithinDocument += (_, e) => OnFrameNavigatedSameDocument(e);
        FrameManager.FrameNavigatedNewDocument += (_, e) => OnFrameNavigatedNewDocument(e);

        FrameManager.NetworkManager.Request += (_, e) =>
        {
            OnRequest(e.Request);
            ((BrowserContext)BrowserContext).OnRequest(e);
            Browser.OnRequest(e);
        };
        FrameManager.NetworkManager.RequestFailed += (_, e) => OnRequestFailed(e);
        FrameManager.NetworkManager.Response += (_, e) => OnResponse(e);
        FrameManager.NetworkManager.RequestFinished += (_, e) => OnRequestFinished(e);
        FrameManager.NetworkManager.RequestServedFromCache += (_, e) => OnRequestServedFromCache(e);

        TabTargetClient.Swapped += (sender, args) =>
            _ = OnActivationAsync(args.Session as CdpCDPSession);
        TabTargetClient.Ready += (sender, args) =>
            _ = OnSecondaryTargetAsync(args.Session as CdpCDPSession);
        _targetManager.TargetGone += OnDetachedFromTarget;
        _targetManager.TargetChanged += OnTargetChanged;

        _closedFinishedTask = TabTarget.CloseTask.ContinueWith(
            _ => MarkClosed(),
            TaskScheduler.Default
        );

        SetupPrimaryTargetListeners();
        PrimaryTargetClient.Ready += OnAttachedToTarget;
        AttachExistingTargets();
        CloseIfTabUnloadedWithoutPage();

        // Register the page once the activation listeners are set up, so it cannot miss a swap.
        TabTarget.AddTabPage(this);
    }

    /// <inheritdoc cref="CDPSession"/>
    public override CDPSession Client => PrimaryTargetClient;

    /// <inheritdoc cref="CDPSession"/>
    public override Target Target => PrimaryTarget;

    /// <inheritdoc/>
    public override IFrame MainFrame => FrameManager.MainFrame;

    /// <inheritdoc/>
    public override IFrame[] Frames => FrameManager.GetFrames();

    /// <inheritdoc/>
    public override WebWorker[] Workers => _workers.Values.ToArray();

    /// <inheritdoc/>
    public override IBrowserContext BrowserContext => PrimaryTarget.BrowserContext;

    /// <inheritdoc/>
    public override bool IsJavaScriptEnabled => _emulationManager.JavascriptEnabled;

    /// <inheritdoc/>
    public override CdpWebMcp WebMcp => _webMcp;

    /// <summary>
    /// Completes when the page is initialized, or fails with the initialization error. A target
    /// that adopts this page waits for it, because the page is registered on its tab target as
    /// soon as it is created, as upstream does.
    /// </summary>
    internal TaskCompletionSource<Page> ReadyTaskWrapper { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    protected override Browser Browser => PrimaryTarget.Browser;

    private CdpCDPSession PrimaryTargetClient { get; set; }

    private CdpTarget PrimaryTarget { get; set; }

    private CdpCDPSession TabTargetClient { get; }

    private CdpTarget TabTarget { get; }

    private FrameManager FrameManager { get; set; }

    /// <inheritdoc/>
    public override Task SetGeolocationAsync(GeolocationOption options) =>
        _emulationManager.SetGeolocationAsync(options);

    /// <inheritdoc/>
    public override Task SetDragInterceptionAsync(bool enabled)
    {
        IsDragInterceptionEnabled = enabled;
        return PrimaryTargetClient.SendAsync(
            "Input.setInterceptDrags",
            new InputSetInterceptDragsRequest { Enabled = enabled }
        );
    }

    /// <inheritdoc/>
    public override async Task<IPage> OpenDevToolsAsync()
    {
        var pageTargetId = PrimaryTarget.TargetId;
        var browser = (CdpBrowser)Browser;
        var devtoolsTargetId = await browser
            .HasDevToolsTargetAsync(pageTargetId)
            .ConfigureAwait(false);
        if (!string.IsNullOrEmpty(devtoolsTargetId))
        {
            return await browser.GetDevToolsTargetPageAsync(devtoolsTargetId).ConfigureAwait(false);
        }

        return await browser.CreateDevToolsPageAsync(pageTargetId).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task<bool> HasDevToolsAsync()
    {
        var browser = (CdpBrowser)Browser;
        var targetId = await browser
            .HasDevToolsTargetAsync(PrimaryTarget.TargetId)
            .ConfigureAwait(false);
        return !string.IsNullOrEmpty(targetId);
    }

    /// <inheritdoc/>
    public override async Task<CookieParam[]> GetCookiesAsync(params string[] urls)
    {
        if (urls == null)
        {
            throw new ArgumentNullException(nameof(urls));
        }

        return (
            await PrimaryTargetClient
                .SendAsync<NetworkGetCookiesResponse>(
                    "Network.getCookies",
                    new NetworkGetCookiesRequest { Urls = urls.Length > 0 ? urls : [Url] }
                )
                .ConfigureAwait(false)
        ).Cookies;
    }

    /// <inheritdoc/>
    public override async Task SetCookieAsync(params CookieParam[] cookies)
    {
        if (cookies == null)
        {
            throw new ArgumentNullException(nameof(cookies));
        }

        foreach (var cookie in cookies)
        {
            if (
                string.IsNullOrEmpty(cookie.Url) && Url.StartsWith("http", StringComparison.Ordinal)
            )
            {
                cookie.Url = Url;
            }

            if (cookie.Url == "about:blank")
            {
                throw new PuppeteerException($"Blank page can not have cookie \"{cookie.Name}\"");
            }
        }

        await DeleteCookieAsync(cookies).ConfigureAwait(false);

        if (cookies.Length > 0)
        {
            foreach (var cookie in cookies)
            {
                cookie.SameSite = ConvertSameSiteForCdp(cookie.SameSite);
            }

            await PrimaryTargetClient
                .SendAsync("Network.setCookies", new NetworkSetCookiesRequest { Cookies = cookies })
                .ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public override async Task RemoveExposedFunctionAsync(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw new ArgumentNullException(nameof(name));
        }

        if (!_exposedFunctions.TryRemove(name, out var exposedFun))
        {
            throw new PuppeteerException($"Function with name \"{name}\" does not exist");
        }

        // #bindings must be updated together with #exposedFunctions.
        _bindings.TryRemove(name, out var binding);

        await Task.WhenAll(
                FrameManager.RemoveScriptToEvaluateOnNewDocumentAsync(exposedFun),
                FrameManager.RemoveExposedFunctionBindingAsync(binding)
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task DeleteCookieAsync(params CookieParam[] cookies)
    {
        if (cookies == null)
        {
            throw new ArgumentNullException(nameof(cookies));
        }

        var pageURL = Url;
        foreach (var cookie in cookies)
        {
            if (
                string.IsNullOrEmpty(cookie.Url)
                && pageURL.StartsWith("http", StringComparison.Ordinal)
            )
            {
                cookie.Url = pageURL;
            }

            await PrimaryTargetClient
                .SendAsync("Network.deleteCookies", cookie)
                .ConfigureAwait(false);

            if (pageURL.StartsWith("http", StringComparison.Ordinal) && cookie.PartitionKey == null)
            {
                var url = new Uri(pageURL);
                var topLevelSite = $"{url.Scheme}://{url.Host}";

                await PrimaryTargetClient
                    .SendAsync(
                        "Network.deleteCookies",
                        new CookieParam
                        {
                            Name = cookie.Name,
                            Url = cookie.Url,
                            Domain = cookie.Domain,
                            Path = cookie.Path,
                            PartitionKey = new CookiePartitionKey
                            {
                                SourceOrigin = topLevelSite,
                                HasCrossSiteAncestor = false,
                            },
                        }
                    )
                    .ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc/>
    public override async Task<Dictionary<string, decimal>> MetricsAsync()
    {
        var response = await Client
            .SendAsync<PerformanceGetMetricsResponse>("Performance.getMetrics")
            .ConfigureAwait(false);
        return BuildMetricsObject(response.Metrics);
    }

    /// <inheritdoc/>
    public override async Task CaptureHeapSnapshotAsync(HeapSnapshotOptions options)
    {
        if (options == null)
        {
            throw new ArgumentNullException(nameof(options));
        }

        // Open the file first: if it cannot be opened, the profiler is never enabled.
        using var fileStream = new StreamWriter(
            AsyncFileHelper.CreateStream(options.Path, FileMode.Create)
        );

        var client = PrimaryTargetClient;
        await client.SendAsync("HeapProfiler.enable").ConfigureAwait(false);
        await client.SendAsync("HeapProfiler.collectGarbage").ConfigureAwait(false);

        void Handler(object sender, MessageEventArgs e)
        {
            if (e.MessageID == "HeapProfiler.addHeapSnapshotChunk")
            {
                var chunk = e.MessageData.ToObject<HeapProfilerAddHeapSnapshotChunkResponse>();
                fileStream.Write(chunk.Chunk);
            }
        }

        using var subscriptions = new DisposableActionsStack();
        client.MessageReceived += Handler;
        subscriptions.Defer(() => client.MessageReceived -= Handler);

        try
        {
            await client
                .SendAsync(
                    "HeapProfiler.takeHeapSnapshot",
                    new HeapProfilerTakeHeapSnapshotRequest { ReportProgress = false }
                )
                .ConfigureAwait(false);
        }
        finally
        {
            await client.SendAsync("HeapProfiler.disable").ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public override async Task<NewDocumentScriptEvaluation> EvaluateFunctionOnNewDocumentAsync(
        string pageFunction,
        params object[] args
    )
    {
        var source = BindingUtils.EvaluationString(pageFunction, args);
        return await FrameManager.EvaluateOnNewDocumentAsync(source).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override Task RemoveScriptToEvaluateOnNewDocumentAsync(string identifier) =>
        FrameManager.RemoveScriptToEvaluateOnNewDocumentAsync(identifier);

    /// <inheritdoc />
    public override Task SetBypassServiceWorkerAsync(bool bypass)
    {
        IsServiceWorkerBypassed = bypass;
        return Client.SendAsync(
            "Network.setBypassServiceWorker",
            new SetBypassServiceWorkerRequest { Bypass = bypass }
        );
    }

    /// <inheritdoc />
    public override Task TriggerExtensionActionAsync(Extension extension)
    {
        if (extension == null)
        {
            throw new ArgumentNullException(nameof(extension));
        }

        return extension.TriggerActionAsync(this);
    }

    /// <inheritdoc/>
    public override async Task<NewDocumentScriptEvaluation> EvaluateExpressionOnNewDocumentAsync(
        string expression
    )
    {
        return await FrameManager.EvaluateOnNewDocumentAsync(expression).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task<IJSHandle> QueryObjectsAsync(IJSHandle prototypeHandle)
    {
        var handle = (CdpJSHandle)prototypeHandle;

        if (prototypeHandle == null)
        {
            throw new ArgumentNullException(nameof(prototypeHandle));
        }

        if (handle.Disposed)
        {
            throw new PuppeteerException("Prototype JSHandle is disposed!");
        }

        if (handle.RemoteObject.ObjectId == null)
        {
            throw new PuppeteerException(
                "Prototype JSHandle must not be referencing primitive value"
            );
        }

        var response = await Client
            .SendAsync<RuntimeQueryObjectsResponse>(
                "Runtime.queryObjects",
                new RuntimeQueryObjectsRequest { PrototypeObjectId = handle.RemoteObject.ObjectId }
            )
            .ConfigureAwait(false);

        var context = await FrameManager
            .MainFrame.MainWorld.GetExecutionContextAsync()
            .ConfigureAwait(false);
        return context.CreateJSHandle(response.Objects);
    }

    /// <inheritdoc/>
    public override Task SetRequestInterceptionAsync(bool value) =>
        FrameManager.NetworkManager.SetRequestInterceptionAsync(value);

    /// <inheritdoc/>
    public override Task SetOfflineModeAsync(bool value) =>
        FrameManager.NetworkManager.SetOfflineModeAsync(value);

    /// <inheritdoc/>
    public override Task SetJavaScriptEnabledAsync(bool enabled) =>
        _emulationManager.SetJavaScriptEnabledAsync(enabled);

    /// <inheritdoc/>
    public override Task SetBypassCSPAsync(bool enabled) =>
        PrimaryTargetClient.SendAsync(
            "Page.setBypassCSP",
            new PageSetBypassCSPRequest { Enabled = enabled }
        );

    /// <inheritdoc/>
    public override Task EmulateMediaTypeAsync(MediaType type) =>
        _emulationManager.EmulateMediaTypeAsync(type);

    /// <inheritdoc/>
    public override Task EmulateMediaFeaturesAsync(IEnumerable<MediaFeatureValue> features) =>
        _emulationManager.EmulateMediaFeaturesAsync(features);

    /// <inheritdoc/>
    public override async Task SetViewportAsync(ViewPortOptions viewport)
    {
        // Keep a copy: the caller's object can be changed or shared later, for
        // example the default viewport or a device descriptor.
        viewport = viewport is null ? null : viewport with { };
        var needsReload = await _emulationManager
            .EmulateViewportAsync(viewport)
            .ConfigureAwait(false);
        Viewport = viewport;

        if (needsReload)
        {
            await ReloadAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public override async Task ResizeAsync(int contentWidth, int contentHeight)
    {
        var windowId = await WindowIdAsync().ConfigureAwait(false);

        await PrimaryTargetClient
            .SendAsync(
                "Browser.setContentsSize",
                new BrowserSetContentsSizeRequest
                {
                    WindowId = int.Parse(
                        windowId,
                        System.Globalization.CultureInfo.InvariantCulture
                    ),
                    Width = contentWidth,
                    Height = contentHeight,
                }
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task<string> WindowIdAsync()
    {
        var response = await PrimaryTargetClient
            .SendAsync<BrowserGetWindowForTargetResponse>("Browser.getWindowForTarget")
            .ConfigureAwait(false);

        return response.WindowId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public override Task VisualizeInputAsync(InputVisualizationOptions options) =>
        FrameManager.SetInputVisualizationAsync(options);

    /// <inheritdoc/>
    public override async Task<TabInfo> TabInfoAsync()
    {
        var response = await TabTargetClient
            .SendAsync<TargetGetTargetInfoResponse>("Target.getTargetInfo")
            .ConfigureAwait(false);

        var data = response.TargetInfo?.EmbedderData;
        if (data?.TabStripIndex is not int index)
        {
            return null;
        }

        return new TabInfo
        {
            Index = index,
            Active = data.TabActive ?? false,
            Pinned = data.TabPinned ?? false,
            GroupId = string.IsNullOrEmpty(data.TabGroupId) ? null : data.TabGroupId,
        };
    }

    /// <inheritdoc/>
    public override Task EmulateNetworkConditionsAsync(NetworkConditions networkConditions) =>
        FrameManager.NetworkManager.EmulateNetworkConditionsAsync(networkConditions);

    /// <inheritdoc/>
    public override Task SetCacheEnabledAsync(bool enabled = true) =>
        FrameManager.NetworkManager.SetCacheEnabledAsync(enabled);

    /// <inheritdoc/>
    public override Task SetUserAgentAsync(
        string userAgent,
        UserAgentMetadata userAgentMetadata = null
    ) => FrameManager.NetworkManager.SetUserAgentAsync(userAgent, userAgentMetadata);

    /// <inheritdoc/>
    public override async Task SetUserAgentAsync(SetUserAgentOptions options)
    {
        var userAgent = options?.UserAgent
            ?? await Browser.GetUserAgentAsync().ConfigureAwait(false);
        await FrameManager
            .NetworkManager.SetUserAgentAsync(
                userAgent,
                options?.UserAgentMetadata,
                options?.Platform
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task<IResponse> ReloadAsync(ReloadOptions options)
    {
        Debug.Assert(options != null, nameof(options) + " != null");
        options.CancellationToken?.ThrowIfCancellationRequested();
        var navigationTask = WaitForNavigationAsync(
            options with
            {
                IgnoreSameDocumentNavigation = true,
            }
        );

        await Task.WhenAll(
                navigationTask,
                PrimaryTargetClient.SendAsync(
                    "Page.reload",
                    new PageReloadRequest
                    {
                        FrameId = MainFrame.Id,
                        IgnoreCache = options.IgnoreCache,
                    }
                )
            )
            .ConfigureAwait(false);

        return navigationTask.Result;
    }

    /// <inheritdoc/>
    public override Task BringToFrontAsync() => PrimaryTargetClient.SendAsync("Page.bringToFront");

    /// <inheritdoc/>
    public override Task EmulateVisionDeficiencyAsync(VisionDeficiency type) =>
        _emulationManager.EmulateVisionDeficiencyAsync(type);

    /// <inheritdoc/>
    public override Task EmulateTimezoneAsync(string timezoneId) =>
        _emulationManager.EmulateTimezoneAsync(timezoneId);

    /// <inheritdoc/>
    public override async Task EmulateLocaleAsync(string locale = null)
    {
        await _emulationManager.EmulateLocaleAsync(locale).ConfigureAwait(false);
        await FrameManager.NetworkManager.SetAcceptLanguageAsync(locale).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override Task EmulateIdleStateAsync(EmulateIdleOverrides overrides = null) =>
        _emulationManager.EmulateIdleStateAsync(overrides);

    /// <inheritdoc/>
    public override Task EmulateCPUThrottlingAsync(decimal? factor = null) =>
        _emulationManager.EmulateCPUThrottlingAsync(factor);

    /// <inheritdoc/>
    public override Task EmulateFocusedPageAsync(bool enabled) =>
        _emulationManager.EmulateFocusAsync(enabled);

    /// <inheritdoc/>
    public override Task<IResponse> GoBackAsync(NavigationOptions options = null) =>
        GoAsync(-1, options);

    /// <inheritdoc/>
    public override Task<IResponse> GoForwardAsync(NavigationOptions options = null) =>
        GoAsync(1, options);

    /// <inheritdoc/>
    public override async Task<FileChooser> WaitForFileChooserAsync(WaitForOptions options = null)
    {
        var cancellationToken = options?.CancellationToken ?? default;
        cancellationToken.ThrowIfCancellationRequested();

        if (_fileChooserInterceptors.IsEmpty)
        {
            await PrimaryTargetClient
                .SendAsync(
                    "Page.setInterceptFileChooserDialog",
                    new PageSetInterceptFileChooserDialog { Enabled = true }
                )
                .ConfigureAwait(false);
        }

        var timeout = options?.Timeout ?? TimeoutSettings.Timeout;
        var tcs = new TaskCompletionSource<FileChooser>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var guid = Guid.NewGuid();
        _fileChooserInterceptors.TryAdd(guid, tcs);

        using var registration = cancellationToken.Register(() =>
            tcs.TrySetCanceled(cancellationToken)
        );

        try
        {
            return await tcs.Task.WithTimeout(timeout).ConfigureAwait(false);
        }
        catch (Exception)
        {
            _fileChooserInterceptors.TryRemove(guid, out _);
            throw;
        }
        finally
        {
            // Once nobody is waiting anymore, stop intercepting so that file choosers
            // opened later (e.g. by a user of a headful browser) are shown again.
            if (_fileChooserInterceptors.IsEmpty)
            {
                await DisableFileChooserInterceptionAsync().ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc/>
    public override Task SetBurstModeOffAsync()
    {
        ScreenshotBurstModeOn = false;
        if (ScreenshotBurstModeOptions != null)
        {
            return ResetBackgroundColorAndViewportAsync(ScreenshotBurstModeOptions);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task SetExtraHttpHeadersAsync(Dictionary<string, string> headers)
    {
        if (headers == null)
        {
            throw new ArgumentNullException(nameof(headers));
        }

        HttpUtils.ValidateHeaders(headers);
        return FrameManager.NetworkManager.SetExtraHTTPHeadersAsync(headers);
    }

    /// <inheritdoc/>
    public override Task AuthenticateAsync(Credentials credentials) =>
        FrameManager.NetworkManager.AuthenticateAsync(credentials);

    /// <inheritdoc/>
    public override async Task CloseAsync(PageCloseOptions options = null)
    {
        using var guard = await ((BrowserContext)BrowserContext)
            .WaitForScreenshotOperationsAsync()
            .ConfigureAwait(false);

        await CloseTargetAsync(options).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<Realm> ExtensionRealms() => ((Frame)MainFrame).ExtensionRealms();

    internal static async Task<Page> CreateAsync(
        CdpCDPSession client,
        CdpTarget target,
        ViewPortOptions defaultViewPort
    )
    {
        var page = new CdpPage(client, target);

        try
        {
            await page.InitializeAsync().ConfigureAwait(false);

            if (defaultViewPort != null)
            {
                await page.SetViewportAsync(defaultViewPort).ConfigureAwait(false);
            }

            page.ReadyTaskWrapper.TrySetResult(page);
            return page;
        }
        catch (Exception ex)
        {
            // The page cannot be used. Remove it so that the tab target does not give it to other targets.
            page.TabTarget.RemoveTabPage(page);
            page.ReadyTaskWrapper.TrySetException(ex);

            // Close the target without waiting for screenshot operations. NewPageAsync can be holding
            // the screenshot guard at this point, and a queued screenshot would be waiting for it.
            try
            {
                await page.CloseTargetAsync(null).ConfigureAwait(false);
            }
            catch
            {
                // Closing might not be bulletproof. The initialization error is the one to report.
            }

            throw;
        }
    }

    internal static PagePrintToPDFRequest ParsePDFOptions(PdfOptions options)
    {
        var paperWidth = PaperFormat.Letter.Width;
        var paperHeight = PaperFormat.Letter.Height;

        if (options.Format != null)
        {
            paperWidth = options.Format.Width;
            paperHeight = options.Format.Height;
        }
        else
        {
            if (options.Width != null)
            {
                paperWidth = ConvertPrintParameterToInches(options.Width);
            }

            if (options.Height != null)
            {
                paperHeight = ConvertPrintParameterToInches(options.Height);
            }
        }

        var marginTop = ConvertPrintParameterToInches(options.MarginOptions.Top);
        var marginLeft = ConvertPrintParameterToInches(options.MarginOptions.Left);
        var marginBottom = ConvertPrintParameterToInches(options.MarginOptions.Bottom);
        var marginRight = ConvertPrintParameterToInches(options.MarginOptions.Right);

        // Quirk https://bugs.chromium.org/p/chromium/issues/detail?id=840455#c44
        var tagged = options.Outline || options.Tagged;

        return new PagePrintToPDFRequest
        {
            TransferMode = "ReturnAsStream",
            Landscape = options.Landscape,
            DisplayHeaderFooter = options.DisplayHeaderFooter,
            HeaderTemplate = ParsePDFTemplate(options.HeaderTemplate),
            FooterTemplate = ParsePDFTemplate(options.FooterTemplate),
            PrintBackground = options.PrintBackground,
            Scale = options.Scale,
            PaperWidth = paperWidth,
            PaperHeight = paperHeight,
            MarginTop = marginTop,
            MarginBottom = marginBottom,
            MarginLeft = marginLeft,
            MarginRight = marginRight,
            PageRanges = options.PageRanges,
            PreferCSSPageSize = options.PreferCSSPageSize,
            GenerateTaggedPDF = tagged,
            GenerateDocumentOutline = options.Outline,
        };
    }

    internal static decimal ConvertPrintParameterToInches(object parameter)
    {
        if (parameter == null)
        {
            return 0;
        }

        decimal pixels;
        if (parameter is decimal or int)
        {
            pixels = Convert.ToDecimal(parameter, CultureInfo.CurrentCulture);
        }
        else
        {
            var text = parameter.ToString();
            var unit =
                text.Length > 2
                    ? text.Substring(text.Length - 2).ToLower(CultureInfo.CurrentCulture)
                    : string.Empty;
            string valueText;
            if (GetPixels(unit) is { })
            {
                valueText = text.Substring(0, text.Length - 2);
            }
            else
            {
                // In case of unknown unit try to parse the whole parameter as number of pixels.
                // This is consistent with phantom's paperSize behavior.
                unit = "px";
                valueText = text;
            }

            if (
                decimal.TryParse(
                    valueText,
                    NumberStyles.Any,
                    CultureInfo.InvariantCulture.NumberFormat,
                    out var number
                )
            )
            {
                pixels = number * GetPixels(unit).Value;
            }
            else
            {
                throw new ArgumentException(
                    $"Failed to parse parameter value: '{text}'",
                    nameof(parameter)
                );
            }
        }

        return pixels / 96;
    }

    internal bool IsUrlAllowed(string url) => _targetManager.IsUrlAllowed(url);

    internal CdpWebWorker GetWorker(CDPSession client) =>
        client != null && _workers.TryGetValue(client.Id, out var worker) ? worker : null;

    /// <inheritdoc/>
    protected internal override ScreenRecording CreateScreenRecording(RecordOptions options) =>
        new CdpScreenRecording(this, options, _logger);

    /// <inheritdoc />
    protected override async Task ExposeFunctionAsync(string name, Delegate puppeteerFunction)
    {
        var source = BindingUtils.PageBindingInitString("exposedFun", name);
        var binding = new Binding(name, puppeteerFunction, source);

        if (!_bindings.TryAdd(name, binding))
        {
            throw new PuppeteerException(
                $"Failed to add page binding with name {name}: window['{name}'] already exists!"
            );
        }

        var evaluateTask = FrameManager.EvaluateOnNewDocumentAsync(source);
        var bindingTask = FrameManager.AddExposedFunctionBindingAsync(binding);

        await Task.WhenAll(evaluateTask, bindingTask).ConfigureAwait(false);

        _exposedFunctions.TryAdd(name, evaluateTask.Result.Identifier);
    }

    /// <inheritdoc/>
    protected override async Task PdfInternalAsync(Stream outputStream, PdfOptions options)
    {
        Debug.Assert(options != null, nameof(options) + " != null");

        // Parse first, so invalid options fail before the page state changes.
        var printRequest = ParsePDFOptions(options);

        if (options.OmitBackground)
        {
            await _emulationManager.SetTransparentBackgroundColorAsync().ConfigureAwait(false);
        }

        PagePrintToPDFResponse result;
        try
        {
            var timeout = options.Timeout ?? TimeoutSettings.Timeout;

            if (options.WaitForFonts)
            {
                await FrameManager
                    .MainFrame.IsolatedRealm.EvaluateExpressionAsync("document.fonts.ready")
                    .WithTimeout(timeout)
                    .ConfigureAwait(false);
            }

            result = await PrimaryTargetClient
                .SendAsync<PagePrintToPDFResponse>("Page.printToPDF", printRequest)
                .WithTimeout(timeout)
                .ConfigureAwait(false);
        }
        finally
        {
            if (options.OmitBackground)
            {
                try
                {
                    await _emulationManager
                        .ResetDefaultBackgroundColorAsync()
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.ErrorWithException(ex, ex.ToString());
                }
            }
        }

        await ProtocolStreamReader
            .ReadProtocolBase64StreamByteAsync(Client, result.Stream, outputStream)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    protected override async Task<string> PerformScreenshotAsync(
        ScreenshotType type,
        ScreenshotOptions options
    )
    {
        var stack = new DisposableTasksStack();
        await using (stack.ConfigureAwait(false))
        {
            Debug.Assert(options != null, nameof(options) + " != null");
            options.FromSurface ??= true;
            var clip = options.Clip;
            var captureBeyondViewport = options.CaptureBeyondViewport;

            if (
                Browser.BrowserType != SupportedBrowser.Firefox
                && options.OmitBackground
                && (type == ScreenshotType.Png || type == ScreenshotType.Webp)
            )
            {
                await _emulationManager.SetTransparentBackgroundColorAsync().ConfigureAwait(false);
                stack.Defer(() => _emulationManager.ResetDefaultBackgroundColorAsync());
            }

            if (clip != null && !captureBeyondViewport)
            {
                var viewport = await FrameManager
                    .MainFrame.IsolatedRealm.EvaluateFunctionAsync<BoundingBox>(
                        @"() => {
                        const {
                            height,
                            pageLeft: x,
                            pageTop: y,
                            width,
                        } = window.visualViewport;
                        return {x, y, height, width};
                    }"
                    )
                    .ConfigureAwait(false);

                clip = GetIntersectionRect(clip, viewport);
            }

            var screenMessage = new PageCaptureScreenshotRequest
            {
                Format = type.ToString().ToLower(CultureInfo.CurrentCulture),
                CaptureBeyondViewport = captureBeyondViewport,
                FromSurface = options.FromSurface,
                OptimizeForSpeed = options.OptimizeForSpeed,
            };

            if (options.Quality.HasValue)
            {
                screenMessage.Quality = options.Quality.Value;
            }

            if (clip != null)
            {
                screenMessage.Clip = clip;
            }

            var result = await PrimaryTargetClient
                .SendAsync<PageCaptureScreenshotResponse>("Page.captureScreenshot", screenMessage)
                .ConfigureAwait(false);

            return result.Data;
        }
    }

    // Chrome uses its default template when an empty one is passed.
    private static string ParsePDFTemplate(string template) =>
        template switch
        {
            null => string.Empty,
            "" => "<span></span>",
            _ => template,
        };

    private static decimal? GetPixels(string unit) =>
        unit switch
        {
            "px" => 1,
            "in" => 96,
            "cm" => 96 / 2.54m,
            "mm" => 96 / 25.4m,
            "pt" => 96 / 72m,
            "pc" => 16,
            _ => null,
        };

    /// <summary>
    /// Converts a PuppeteerSharp SameSite value to a CDP-compatible value.
    /// CDP does not support "Default", so we map it to null (omitted).
    /// </summary>
    private static SameSite? ConvertSameSiteForCdp(SameSite? sameSite)
    {
        return sameSite switch
        {
            SameSite.Strict or SameSite.Lax or SameSite.None => sameSite,
            _ => null,
        };
    }

    private void SetupPrimaryTargetListeners()
    {
        PrimaryTargetClient.MessageReceived += Client_MessageReceived;
    }

    private void OnAttachedToTarget(object sender, SessionEventArgs e)
    {
        var session = e.Session as CDPSession;
        Debug.Assert(session != null, nameof(session) + " != null");

        // The target manager raises Ready on the connection thread, so it can race
        // AttachExistingTargets for the same session. Upstream cannot interleave the two.
        // The second caller waits for the first one: the target manager resumes the target
        // after Ready returns, and the preload scripts must be sent and WorkerCreated must be
        // raised before that.
        var attached = _attachedSessions.GetValue(session, _ => new StrongBox<bool>());

        CdpWebWorker worker = null;

        lock (attached)
        {
            if (attached.Value)
            {
                return;
            }

            FrameManager.OnAttachedToTarget(session.Target);

            if (session.Target.Type == TargetType.Worker)
            {
                worker = new CdpWebWorker(
                    session,
                    session.Target,
                    (type, values, stackTrace) =>
                        AddConsoleMessageAsync(type, values, stackTrace, Client, worker: worker),
                    HandleException,
                    FrameManager.NetworkManager,
                    () => HasExceptionThrownListeners,
                    exception => OnExceptionThrown(new RemoteExceptionEventArgs(exception))
                );
                _workers[session.Id] = worker;
            }

            if (session.Target.Type == TargetType.IFrame)
            {
                session.MessageReceived += OopifSession_MessageReceived;
            }

            session.Ready += OnAttachedToTarget;

            // Set after the setup, so a setup that throws does not stop the other caller.
            attached.Value = true;

            // Not looked up in _workers: a detach can remove the worker at any time.
            if (worker != null)
            {
                OnWorkerCreated(worker);
            }
        }
    }

    private async void OopifSession_MessageReceived(object sender, MessageEventArgs e)
    {
        try
        {
            switch (e.MessageID)
            {
                case "Runtime.bindingCalled":
                    var binding = e.MessageData.ToObject<BindingCalledResponse>();
                    await FrameManager
                        .RunWithExecutionContextAsync(
                            binding.ExecutionContextId,
                            sender as CDPSession,
                            () => OnBindingCalledAsync(binding, sender as CDPSession)
                        )
                        .ConfigureAwait(false);
                    break;
                case "Runtime.consoleAPICalled":
                    var message = e.MessageData.ToObject<PageConsoleResponse>();
                    await FrameManager
                        .RunWithExecutionContextAsync(
                            message.ExecutionContextId,
                            sender as CDPSession,
                            () => OnConsoleAPIAsync(message, sender as CDPSession)
                        )
                        .ConfigureAwait(false);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.FailedToProcessOopifMessage(ex, e.MessageID);
        }
    }

    private async void Client_MessageReceived(object sender, MessageEventArgs e)
    {
        try
        {
            switch (e.MessageID)
            {
                case "Page.domContentEventFired":
                    OnDOMContentLoaded();
                    break;
                case "Page.loadEventFired":
                    OnLoad();
                    break;
                case "Runtime.consoleAPICalled":
                    var message = e.MessageData.ToObject<PageConsoleResponse>();
                    var consoleClient = Client;
                    await FrameManager
                        .RunWithExecutionContextAsync(
                            message.ExecutionContextId,
                            consoleClient,
                            () => OnConsoleAPIAsync(message, consoleClient)
                        )
                        .ConfigureAwait(false);
                    break;
                case "Page.javascriptDialogOpening":
                    OnDialog(e.MessageData.ToObject<PageJavascriptDialogOpeningResponse>());
                    break;
                case "Runtime.exceptionThrown":
                    var exceptionDetails = e
                        .MessageData.ToObject<RuntimeExceptionThrownResponse>()
                        .ExceptionDetails;

                    // The session that raised it: an activation can replace it while the event waits.
                    var exceptionClient = Client;

                    void HandleExceptionThrown()
                    {
                        HandleException(exceptionDetails);
                        HandleMainTargetException(exceptionDetails, exceptionClient);
                    }

                    if (exceptionDetails.ExecutionContextId is not { } exceptionContextId)
                    {
                        HandleExceptionThrown();
                        break;
                    }

                    // The handle of the thrown value needs its execution context, which may not be
                    // registered yet while a prerendered page activates.
                    await FrameManager
                        .RunWithExecutionContextAsync(exceptionContextId, exceptionClient, () =>
                        {
                            HandleExceptionThrown();
                            return Task.CompletedTask;
                        })
                        .ConfigureAwait(false);
                    break;
                case "Inspector.targetCrashed":
                    OnTargetCrashed();
                    break;
                case "Performance.metrics":
                    EmitMetrics(e.MessageData.ToObject<PerformanceMetricsResponse>());
                    break;
                case "Log.entryAdded":
                    await OnLogEntryAddedAsync(e.MessageData.ToObject<LogEntryAddedResponse>())
                        .ConfigureAwait(false);
                    break;
                case "Runtime.bindingCalled":
                    var binding = e.MessageData.ToObject<BindingCalledResponse>();
                    var bindingClient = Client;
                    await FrameManager
                        .RunWithExecutionContextAsync(
                            binding.ExecutionContextId,
                            bindingClient,
                            () => OnBindingCalledAsync(binding, bindingClient)
                        )
                        .ConfigureAwait(false);
                    break;
                case "Page.fileChooserOpened":
                    await OnFileChooserAsync(
                            e.MessageData.ToObject<PageFileChooserOpenedResponse>()
                        )
                        .ConfigureAwait(false);
                    break;
            }
        }
        catch (Exception ex)
        {
            var message = $"Page failed to process {e.MessageID}. {ex.Message}. {ex.StackTrace}";
            _logger.ErrorWithException(ex, message);
            PrimaryTargetClient.Close(message);
        }
    }

    private async Task OnActivationAsync(CdpCDPSession newSession)
    {
        try
        {
            PrimaryTargetClient = newSession;
            PrimaryTarget = (CdpTarget)PrimaryTargetClient.Target;
            ((CdpKeyboard)Keyboard).UpdateClient(Client);
            ((CdpMouse)Mouse).UpdateClient(Client);
            ((CdpTouchscreen)Touchscreen).UpdateClient(Client);
            _emulationManager.UpdateClient(Client);
            Tracing.UpdateClient(Client);
            Coverage.UpdateClient(Client);
            _webMcp.UpdateClient(Client);

            // Deliberately before the swap, unlike upstream. The new document can raise events
            // while the swap initializes the session, and nothing else receives them. Upstream gets
            // the binding and console calls from its execution contexts, which exist by then.
            SetupPrimaryTargetListeners();
            await FrameManager.SwapFrameTreeAsync(Client).ConfigureAwait(false);

            // After the swap, as upstream does: a WorkerCreated listener that throws during the
            // swap would reach the target manager and close the connection.
            newSession.Ready += OnAttachedToTarget;
            AttachExistingTargets();
        }
        catch (Exception ex)
        {
            _logger.FailedToActivatePrimaryTarget(ex);
        }
    }

    private async Task OnSecondaryTargetAsync(CDPSession session)
    {
        if (session.Target.TargetInfo.Subtype != "prerender")
        {
            return;
        }

        try
        {
            await FrameManager.RegisterSpeculativeSessionAsync(session).ConfigureAwait(false);
            await _emulationManager.RegisterSpeculativeSessionAsync(session).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.FailedToRegisterSpeculativeSession(ex);
        }
    }

    private void MarkClosed()
    {
        if (Interlocked.Exchange(ref _markedClosed, 1) == 1)
        {
            return;
        }

        try
        {
            _targetManager.TargetGone -= OnDetachedFromTarget;
            _targetManager.TargetChanged -= OnTargetChanged;
            TabTarget.RemoveTabPage(this);
            try
            {
                OnClose();
            }
            catch (Exception ex)
            {
                // A throwing Close subscriber must not reach the target manager's message
                // handler, which closes the whole connection on an exception.
                _logger.ErrorWithException(ex, "A Close event handler threw an exception.");
            }
        }
        finally
        {
            IsClosed = true;
        }
    }

    // Closes the page when its tab is unloaded and its primary page target is gone, as happens
    // on an in-place discard. A detached primary target alone does not close the page, because
    // the primary target can change (for example, on prerender activation). An unloaded tab alone
    // does not close the page either, because a crashed tab is unloaded but keeps its page target
    // so that callers can reload it.
    private void CloseIfTabUnloadedWithoutPage()
    {
        if (TabTarget.IsUnloaded && !((ITarget)TabTarget).ChildTargets.Contains(PrimaryTarget))
        {
            MarkClosed();
        }
    }

    private void OnTargetChanged(object sender, TargetChangedArgs e)
    {
        if (e.Target == TabTarget)
        {
            CloseIfTabUnloadedWithoutPage();
        }
    }

    private void OnDetachedFromTarget(object sender, TargetChangedArgs e)
    {
        FrameManager.OnDetachedFromTarget((CdpTarget)e.Target);
        if (e.Target == PrimaryTarget)
        {
            CloseIfTabUnloadedWithoutPage();
            return;
        }

        var sessionId = ((CdpTarget)e.Target).Session?.Id;
        if (sessionId != null && _workers.TryRemove(sessionId, out var worker))
        {
            OnWorkerDestroyed(worker);
        }
    }

    private Task OnConsoleAPIAsync(PageConsoleResponse message, CDPSession session = null)
    {
        if (message.ExecutionContextId == 0)
        {
            return Task.CompletedTask;
        }

        session ??= Client;
        var ctx = FrameManager.ExecutionContextById(message.ExecutionContextId, session);

        if (ctx == null)
        {
            _logger.ExecutionContextNotFound();
            return Task.CompletedTask;
        }

        var values = message.Args.Select(ctx.CreateJSHandle).ToArray();

        return AddConsoleMessageAsync(
            message.Type,
            values,
            message.StackTrace,
            session,
            ctx.World?.Frame
        );
    }

    private async Task AddConsoleMessageAsync(
        ConsoleType type,
        IJSHandle[] values,
        StackTrace stackTrace,
        CDPSession session,
        IFrame frame = null,
        WebWorker worker = null
    )
    {
        if (!HasAnyConsoleListeners)
        {
            await Task.WhenAll(
                    values.Select(v =>
                        RemoteObjectHelper.ReleaseObjectAsync(
                            session,
                            ((ICdpHandle)v).RemoteObject,
                            _logger
                        )
                    )
                )
                .ConfigureAwait(false);
            return;
        }

        var tokens = values.Select(i =>
        {
            var handle = (ICdpHandle)i;
            if (
                handle.RemoteObject.Subtype == RemoteObjectSubtype.Error
                && !string.IsNullOrEmpty(handle.RemoteObject.Description)
            )
            {
                return handle.RemoteObject.Description.Split('\n')[0];
            }

            if (handle.RemoteObject.Subtype == RemoteObjectSubtype.Null)
            {
                return "null";
            }

            return handle.RemoteObject.ObjectId != null
                || handle.RemoteObject.Type == RemoteObjectType.Object
                    ? i.ToString()
                : handle.RemoteObject.Type == RemoteObjectType.Undefined ? "undefined"
                : RemoteObjectHelper.ValueFromRemoteObject<object>(handle.RemoteObject)?.ToString()
                    ?? "null";
        });
        var location = new ConsoleMessageLocation();
        var stackTraceLocations = new List<ConsoleMessageLocation>();
        if (stackTrace?.CallFrames?.Length > 0)
        {
            foreach (var callFrame in stackTrace.CallFrames)
            {
                stackTraceLocations.Add(
                    new ConsoleMessageLocation
                    {
                        URL = callFrame.URL,
                        LineNumber = callFrame.LineNumber,
                        ColumnNumber = callFrame.ColumnNumber,
                        FunctionName = callFrame.FunctionName,
                        ScriptId = callFrame.ScriptId,
                    }
                );
            }

            location = stackTraceLocations[0];
        }

        var consoleMessage = new ConsoleMessage(
            type,
            string.Join(" ", tokens),
            values,
            location,
            stackTraceLocations,
            frame,
            worker
        );
        OnConsole(new ConsoleEventArgs(consoleMessage));
    }

    private void EmitMetrics(PerformanceMetricsResponse metrics) =>
        OnMetrics(new MetricEventArgs(metrics.Title, BuildMetricsObject(metrics.Metrics)));

    private void HandleMainTargetException(
        EvaluateExceptionResponseDetails details,
        CDPSession session
    )
    {
        if (!HasExceptionThrownListeners)
        {
            // Nobody can use a handle, but the browser keeps the exception alive until it is released.
            if (details.Exception != null)
            {
                _ = RemoteObjectHelper.ReleaseObjectAsync(
                    session,
                    CdpRemoteException.ToRemoteObject(details.Exception),
                    _logger
                );
            }

            return;
        }

        var handle = CreateExceptionHandle(details, session);
        try
        {
            var exception = CdpRemoteException.Create(details, handle);
            OnExceptionThrown(new RemoteExceptionEventArgs(exception));
        }
        finally
        {
            // This is a no-op if a listener called Move() on the handle.
            if (handle != null)
            {
                _ = DisposeExceptionHandleAsync(handle);
            }
        }
    }

    private IJSHandle CreateExceptionHandle(
        EvaluateExceptionResponseDetails details,
        CDPSession session
    )
    {
        if (string.IsNullOrEmpty(details.Exception?.ObjectId))
        {
            return null;
        }

        var remoteObject = CdpRemoteException.ToRemoteObject(details.Exception);
        var context = details.ExecutionContextId.HasValue
            ? FrameManager.GetExecutionContextById(details.ExecutionContextId.Value, session)
            : null;

        if (context != null)
        {
            return context.CreateJSHandle(remoteObject);
        }

        // We cannot bind the handle to a realm, but the remote object must still be released to avoid leaking it.
        _ = RemoteObjectHelper.ReleaseObjectAsync(session, remoteObject, _logger);
        return null;
    }

    private async Task DisposeExceptionHandleAsync(IJSHandle handle)
    {
        try
        {
            await handle.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.ErrorDisposingExceptionHandle(ex);
        }
    }

    private void HandleException(EvaluateExceptionResponseDetails exceptionDetails)
    {
        var exception = exceptionDetails.Exception;
        var stackTrace = GetStackTrace(exceptionDetails.StackTrace);

        if (
            exception != null
            && (
                exception.Type != RemoteObjectType.Object
                || exception.Subtype != RemoteObjectSubtype.Error
            )
            && string.IsNullOrEmpty(exception.ObjectId)
        )
        {
            var primitiveValue = GetPrimitiveValueFromException(exception);
            OnPageError(new PageErrorEventArgs(exceptionDetails.Text, primitiveValue, stackTrace));
            return;
        }

        var message = GetExceptionMessage(exceptionDetails);
        OnPageError(new PageErrorEventArgs(message, message, stackTrace));
    }

    private IReadOnlyList<ConsoleMessageLocation> GetStackTrace(
        EvaluateExceptionResponseStackTrace stackTrace
    ) =>
        stackTrace
            ?.CallFrames?.Select(callFrame => new ConsoleMessageLocation
            {
                URL = callFrame.Url,
                LineNumber = callFrame.LineNumber,
                ColumnNumber = callFrame.ColumnNumber,
                FunctionName = callFrame.FunctionName,
            })
            .ToList()
        ?? [];

    private object GetPrimitiveValueFromException(EvaluateExceptionResponseInfo exception)
    {
        if (exception.Type == RemoteObjectType.Undefined)
        {
            return null;
        }

        return exception.Value;
    }

    private Dictionary<string, decimal> BuildMetricsObject(List<Metric> metrics)
    {
        var result = new Dictionary<string, decimal>();

        foreach (var item in metrics)
        {
            if (SupportedMetrics.Contains(item.Name))
            {
                result.Add(item.Name, item.Value);
            }
        }

        return result;
    }

    private string GetExceptionMessage(EvaluateExceptionResponseDetails exceptionDetails)
    {
        if (exceptionDetails.Exception != null)
        {
            return exceptionDetails.Exception.Description;
        }

        var message = exceptionDetails.Text;
        if (exceptionDetails.StackTrace == null)
        {
            return message;
        }

        foreach (var callFrame in exceptionDetails.StackTrace.CallFrames)
        {
            var location = $"{callFrame.Url}:{callFrame.LineNumber}:{callFrame.ColumnNumber}";
            var functionName = callFrame.FunctionName ?? "<anonymous>";
            message += $"\n at {functionName} ({location})";
        }

        return message;
    }

    private void OnTargetCrashed()
    {
        if (!HasErrorEventListeners)
        {
            throw new TargetCrashedException();
        }

        OnError(new ErrorEventArgs("Page crashed!"));
    }

    private async Task OnLogEntryAddedAsync(LogEntryAddedResponse e)
    {
        if (e.Entry.Args != null)
        {
            foreach (var arg in e.Entry.Args)
            {
                await RemoteObjectHelper
                    .ReleaseObjectAsync(PrimaryTargetClient, arg, _logger)
                    .ConfigureAwait(false);
            }
        }

        if (e.Entry.Source != LogSource.Worker)
        {
            OnConsole(
                new ConsoleEventArgs(
                    new ConsoleMessage(
                        e.Entry.Level,
                        e.Entry.Text,
                        null,
                        new ConsoleMessageLocation
                        {
                            URL = e.Entry.URL,
                            LineNumber = e.Entry.LineNumber,
                        }
                    )
                )
            );
        }
    }

    private async Task OnBindingCalledAsync(BindingCalledResponse e, CDPSession session = null)
    {
        if (e.BindingPayload.Type != "exposedFun" || !_bindings.ContainsKey(e.BindingPayload.Name))
        {
            return;
        }

        var context = FrameManager.GetExecutionContextById(e.ExecutionContextId, session ?? Client);

        // The context is gone, for example after the frame navigated.
        if (context == null)
        {
            return;
        }

        await BindingUtils.ExecuteBindingAsync(context, e, _bindings).ConfigureAwait(false);
    }

    private async Task OnFileChooserAsync(PageFileChooserOpenedResponse e)
    {
        if (_fileChooserInterceptors.IsEmpty)
        {
            try
            {
                await PrimaryTargetClient
                    .SendAsync(
                        "Page.handleFileChooser",
                        new PageHandleFileChooserRequest { Action = FileChooserAction.Fallback }
                    )
                    .ConfigureAwait(false);
                return;
            }
            catch (Exception ex)
            {
                _logger.ErrorWithException(ex, ex.ToString());
            }
        }

        if (e.BackendNodeId == null)
        {
            return;
        }

        var frame = await FrameManager.FrameTree.GetFrameAsync(e.FrameId).ConfigureAwait(false);
        var element = await frame
            .MainWorld.AdoptBackendNodeAsync(e.BackendNodeId)
            .ConfigureAwait(false);
        var fileChooser = new FileChooser(element, e);
        while (!_fileChooserInterceptors.IsEmpty)
        {
            var key = _fileChooserInterceptors.FirstOrDefault().Key;

            if (_fileChooserInterceptors.TryRemove(key, out var tcs))
            {
                tcs.TrySetResult(fileChooser);
            }
        }
    }

    private Clip GetIntersectionRect(Clip clip, BoundingBox viewport)
    {
        var x = Math.Max(clip.X, viewport.X);
        var y = Math.Max(clip.Y, viewport.Y);

        return new Clip()
        {
            X = x,
            Y = y,
            Width = Math.Min(clip.X + clip.Width, viewport.X + viewport.Width) - x,
            Height = Math.Min(clip.Y + clip.Height, viewport.Y + viewport.Height) - y,
        };
    }

    private async Task CloseTargetAsync(PageCloseOptions options)
    {
        if (Client?.Detached ?? true)
        {
            _logger.ConnectionClosedPageClosed();
            return;
        }

        var runBeforeUnload = options?.RunBeforeUnload ?? false;

        if (runBeforeUnload)
        {
            await PrimaryTargetClient.SendAsync("Page.close").ConfigureAwait(false);
        }
        else
        {
            await PrimaryTargetClient
                .Connection.SendAsync(
                    "Target.closeTarget",
                    new TargetCloseTargetRequest { TargetId = PrimaryTarget.TargetId }
                )
                .ConfigureAwait(false);

            // Puppeteer waits for Target.CloseTask. But I found some race condition where IsClose didn't get set to true.
            // So I'm waiting for the task that set IsClose to true.
            //
            // Target.closeTarget can race an in-flight, client-initiated navigation (e.g. window.location = ...
            // from an evaluate call): Chrome acknowledges the close (success: true) but keeps loading the new
            // document to completion first, and has been observed (headful Chrome for Testing) to then never
            // send the follow-up Target.detachedFromTarget/Target.targetDestroyed events at all, which would
            // leave this await pending forever. Every other protocol round-trip in this codebase is bounded by
            // ProtocolTimeout (see CdpCDPSession.SendAsync/Connection.SendAsync); mirror that here instead of
            // hanging indefinitely. The close request was already accepted by Chrome, so on timeout we log and
            // move on rather than fail the caller - if the events do arrive later, IsClosed will still flip.
            await _closedFinishedTask
                .WithTimeout(
                    () =>
                    {
                        _logger.TimedOutWaitingForTargetClose(
                            PrimaryTarget.TargetId,
                            PrimaryTargetClient.Connection.ProtocolTimeout
                        );
                        return Task.CompletedTask;
                    },
                    PrimaryTargetClient.Connection.ProtocolTimeout
                )
                .ConfigureAwait(false);
        }
    }

    private async Task InitializeAsync()
    {
        await FrameManager.InitializeAsync(PrimaryTargetClient).ConfigureAwait(false);

        await Task.WhenAll(
                PrimaryTargetClient.SendAsync("Performance.enable"),
                PrimaryTargetClient.SendAsync("Log.enable"),
                _webMcp.InitializeAsync()
            )
            .ConfigureAwait(false);
    }

    private async Task<IResponse> GoAsync(int delta, NavigationOptions options)
    {
        options?.CancellationToken?.ThrowIfCancellationRequested();
        var history = await PrimaryTargetClient
            .SendAsync<PageGetNavigationHistoryResponse>("Page.getNavigationHistory")
            .ConfigureAwait(false);

        if (
            history.Entries.Count <= history.CurrentIndex + delta
            || history.CurrentIndex + delta < 0
        )
        {
            throw new PuppeteerException("History entry to navigate to not found.");
        }

        var entry = history.Entries[history.CurrentIndex + delta];
        var waitTask = WaitForNavigationAsync(options);

        var navigateTask = PrimaryTargetClient.SendAsync(
            "Page.navigateToHistoryEntry",
            new PageNavigateToHistoryEntryRequest { EntryId = entry.Id }
        );

        // Like upstream's Promise.all, fail as soon as one of the tasks fails (e.g. the wait
        // is cancelled) instead of waiting for the other one, which may never complete while
        // the history navigation request is hanging.
        var pending = new List<Task> { waitTask, navigateTask };
        while (pending.Count > 0)
        {
            var completed = await Task.WhenAny(pending).ConfigureAwait(false);
            pending.Remove(completed);
            await completed.ConfigureAwait(false);
        }

        return waitTask.Result;
    }

    private Task ResetBackgroundColorAndViewportAsync(ScreenshotOptions options)
    {
        var omitBackgroundTask = options is { OmitBackground: true, Type: ScreenshotType.Png }
            ? _emulationManager.ResetDefaultBackgroundColorAsync()
            : Task.CompletedTask;
        var setViewPortTask =
            (options?.FullPage == true && Viewport != null)
                ? SetViewportAsync(Viewport)
                : Task.CompletedTask;
        return Task.WhenAll(omitBackgroundTask, setViewPortTask);
    }

    private void AttachExistingTargets()
    {
        List<ITarget> queue = [];
        queue.AddRange(_targetManager.GetChildTargets(PrimaryTarget));

        for (var idx = 0; idx < queue.Count; idx++)
        {
            var next = (CdpTarget)queue[idx];
            var session = next.Session;

            if (session != null)
            {
                OnAttachedToTarget(this, new SessionEventArgs(session));
            }

            queue.AddRange(_targetManager.GetChildTargets(next));
        }
    }

    private async Task DisableFileChooserInterceptionAsync()
    {
        try
        {
            await PrimaryTargetClient
                .SendAsync(
                    "Page.setInterceptFileChooserDialog",
                    new PageSetInterceptFileChooserDialog { Enabled = false }
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // If the session is gone, the interception went away with it.
            _logger.ErrorWithException(ex, ex.Message);
        }
    }
}
