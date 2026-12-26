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

#if !CDP_ONLY

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PuppeteerSharp.Bidi.Core;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Media;
using PuppeteerSharp.PageCoverage;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Input;
using WebDriverBiDi.JsonConverters;
using WebDriverBiDi.Network;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.UserAgentClientHints;

namespace PuppeteerSharp.Bidi;

/// <inheritdoc />
public class BidiPage : Page
{
    private readonly ConcurrentDictionary<string, BidiWebWorker> _workers = new();
    private readonly CdpEmulationManager _cdpEmulationManager;
    private readonly TaskQueue _requestInterceptionQueue = new();
    private readonly ConcurrentDictionary<
        TaskCompletionSource<FileChooser>,
        bool
    > _fileChooserWaiters = new();

    // Makes starting and ending a navigation atomic with respect to each other.
    private readonly object _navigationLock = new();

    // Track URLs that have fired the RequestServedFromCache event to deduplicate Firefox's duplicate events.
    // Cleared on navigation start.
    private readonly ConcurrentDictionary<string, bool> _cacheEventsFired = new();

    // Track URLs that have fired the RequestFailed event to deduplicate Firefox's duplicate events.
    private readonly ConcurrentDictionary<string, bool> _failedEventsFired = new();

    // Track stylesheets that have fired the Request event to deduplicate Firefox's duplicate events.
    // Firefox BiDi sends duplicate BeforeRequestSent events with different request IDs for stylesheets.
    private readonly ConcurrentDictionary<string, RequestResolution> _requestEventsFired = new();

    // Flag to track if we're currently navigating. Only deduplicate requests during navigation.
    private volatile bool _isNavigating;

    // Identifies the latest navigation, so an older one that ends late does not end its mode.
    private int _navigationId;
    private InternalNetworkConditions _emulatedNetworkConditions;
    private TaskCompletionSource<bool> _closedTcs;
    private string _requestInterception;
    private string _extraHeadersInterception;
    private string _authInterception;
    private bool _isJavaScriptEnabled = true;

    private BidiPage(BidiBrowserContext browserContext, BrowsingContext browsingContext)
    {
        BrowserContext = browserContext;
        Browser = browserContext.Browser;
        BidiMainFrame = BidiFrame.From(this, null, browsingContext);
        Client = (CDPSession)BidiMainFrame.Client;
        _cdpEmulationManager = new CdpEmulationManager(BidiMainFrame.Client);
        Tracing = new Tracing(Client);
        Coverage = new Coverage(Client);
        Mouse = new BidiMouse(this);
        Keyboard = new BidiKeyboard(this);
        Touchscreen = new BidiTouchscreen(this);
        Bluetooth = new BidiBluetoothEmulation(browsingContext);
    }

    /// <inheritdoc />
    public override IBrowserContext BrowserContext { get; }

    /// <inheritdoc />
    public override CDPSession Client { get; }

    /// <inheritdoc />
    public override Target Target =>
        ((BidiBrowserContext)BrowserContext).GetTargetForPage(this)
        ?? throw new PuppeteerException("Target not found for page");

    /// <inheritdoc />
    public override IFrame[] Frames
    {
        get
        {
            var frames = new List<IFrame> { BidiMainFrame };
            for (var i = 0; i < frames.Count; i++)
            {
                frames.AddRange(frames[i].ChildFrames);
            }

            return [.. frames];
        }
    }

    /// <inheritdoc />
    public override WebWorker[] Workers => _workers.Values.ToArray();

    /// <inheritdoc />
    public override bool IsJavaScriptEnabled => _isJavaScriptEnabled;

    /// <inheritdoc/>
    public override IFrame MainFrame => BidiMainFrame;

    internal BidiBrowser BidiBrowser => (BidiBrowser)BrowserContext.Browser;

    internal BidiFrame BidiMainFrame { get; set; }

    internal ConcurrentDictionary<string, string> ExtraHttpHeaders { get; set; } = new();

    internal bool IsNetworkInterceptionEnabled =>
        _requestInterception != null
        || _extraHeadersInterception != null
        || _authInterception != null;

    internal Credentials Credentials { get; private set; }

    /// <summary>
    /// Gets the task queue used to serialize request interception handling.
    /// This ensures that user-provided request handlers run sequentially across
    /// concurrent requests, matching JavaScript's single-threaded behavior.
    /// </summary>
    internal TaskQueue RequestInterceptionQueue => _requestInterceptionQueue;

    /// <inheritdoc />
    protected override Browser Browser { get; }

    private Task ClosedTask
    {
        get
        {
            if (_closedTcs == null)
            {
                _closedTcs = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                BidiMainFrame.BrowsingContext.Closed += ContextClosed;

                void ContextClosed(object sender, ClosedEventArgs e)
                {
                    _closedTcs.TrySetException(
                        new TargetClosedException("Target closed", "Browsing context closed")
                    );
                    BidiMainFrame.BrowsingContext.Closed -= ContextClosed;
                }
            }

            return _closedTcs.Task;
        }
    }

    /// <inheritdoc />
    public override async Task SetExtraHttpHeadersAsync(Dictionary<string, string> headers)
    {
        HttpUtils.ValidateHeaders(headers);

        // Clear existing extra headers
        ExtraHttpHeaders.Clear();

        // Add the new headers (normalized to lowercase keys as per upstream)
        if (headers != null)
        {
            foreach (var kvp in headers)
            {
                ExtraHttpHeaders[kvp.Key.ToLowerInvariant()] = kvp.Value;
            }
        }

        // Toggle network interception for BeforeRequestSent phase
        _extraHeadersInterception = await ToggleInterceptionAsync(
                [InterceptPhase.BeforeRequestSent],
                _extraHeadersInterception,
                !ExtraHttpHeaders.IsEmpty
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task AuthenticateAsync(Credentials credentials)
    {
        _authInterception = await ToggleInterceptionAsync(
                [InterceptPhase.AuthRequired],
                _authInterception,
                credentials != null
            )
            .ConfigureAwait(false);

        Credentials = credentials;
    }

    /// <inheritdoc />
    public override async Task BringToFrontAsync() =>
        await BidiMainFrame.BrowsingContext.ActivateAsync().ConfigureAwait(false);

    /// <inheritdoc />
    public override Task EmulateVisionDeficiencyAsync(VisionDeficiency type) =>
        _cdpEmulationManager.EmulateVisionDeficiencyAsync(type);

    /// <inheritdoc />
    public override async Task EmulateTimezoneAsync(string timezoneId)
    {
        // CDP requires `GMT` prefix before timezone offset, while BiDi does not. Remove the
        // `GMT` for interop between CDP and BiDi. Keep plain `GMT`, which is a valid
        // timezone ID on its own.
        if (timezoneId != null)
        {
            timezoneId = System.Text.RegularExpressions.Regex.Replace(
                timezoneId,
                "^GMT(?=[+-])",
                string.Empty
            );
        }

        try
        {
            var commandParameters =
                new WebDriverBiDi.Emulation.SetTimeZoneOverrideCommandParameters()
                {
                    TimeZone = timezoneId,
                };
            commandParameters.Contexts.Add(BidiMainFrame.BrowsingContext.Id);

            await BidiMainFrame
                .BrowsingContext.Session.Driver.Emulation.SetTimeZoneOverrideAsync(
                    commandParameters
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // BiDi throws an error if the timezone ID is invalid
            if (ex.Message.Contains("invalid argument") || ex.Message.Contains("timezone"))
            {
                throw new PuppeteerException($"Invalid timezone ID: {timezoneId}", ex);
            }

            throw;
        }
    }

    /// <inheritdoc />
    public override Task ResizeAsync(int contentWidth, int contentHeight) =>
        throw new NotSupportedException("Resize is not yet supported in WebDriver BiDi.");

    /// <inheritdoc />
    public override Task<string> WindowIdAsync() =>
        Task.FromResult(BidiMainFrame.BrowsingContext.WindowId);

    /// <inheritdoc />
    public override Task<TabInfo> TabInfoAsync() =>
        throw new NotSupportedException("TabInfo is not supported in WebDriver BiDi.");

    /// <inheritdoc />
    public override async Task EmulateLocaleAsync(string locale = null)
    {
        var commandParameters = new WebDriverBiDi.Emulation.SetLocaleOverrideCommandParameters()
        {
            Locale = locale,
        };
        commandParameters.Contexts.Add(BidiMainFrame.BrowsingContext.Id);

        await BidiMainFrame
            .BrowsingContext.Session.Driver.Emulation.SetLocaleOverrideAsync(commandParameters)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override Task EmulateIdleStateAsync(EmulateIdleOverrides idleOverrides = null) =>
        _cdpEmulationManager.EmulateIdleStateAsync(idleOverrides);

    /// <inheritdoc />
    public override Task EmulateCPUThrottlingAsync(decimal? factor = null) =>
        _cdpEmulationManager.EmulateCPUThrottlingAsync(factor);

    /// <inheritdoc />
    public override Task EmulateFocusedPageAsync(bool enabled) =>
        _cdpEmulationManager.EmulateFocusAsync(enabled);

    /// <inheritdoc />
    public override async Task<IResponse> ReloadAsync(ReloadOptions options)
    {
        options?.CancellationToken?.ThrowIfCancellationRequested();

        // Clear the events trackers on navigation to allow fresh events
        var navigationId = ClearEventTrackers();

        var navOptions =
            options == null
                ? new NavigationOptions { IgnoreSameDocumentNavigation = true }
                : options with
                {
                    IgnoreSameDocumentNavigation = true,
                };
        var waitForNavigationTask = WaitForNavigationAsync(navOptions);
        var navigationTask = BidiMainFrame.BrowsingContext.ReloadAsync(
            options?.IgnoreCache == true ? true : null
        );

        try
        {
            // Use WhenAllFailFast to fail immediately if any task fails (like Promise.all in JS)
            // This ensures timeout exceptions propagate immediately instead of waiting for all tasks
            await new[] { waitForNavigationTask, navigationTask }
                .WhenAllFailFast()
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
            when (options?.CancellationToken?.IsCancellationRequested == true)
        {
            // Caller cancellation surfaces as cancellation, not as a navigation error
            throw;
        }
        catch (Exception ex)
        {
            if (ex.Message.Contains("no such history entry"))
            {
                return null;
            }

            throw new NavigationException(ex.Message, ex);
        }
        finally
        {
            EndNavigationAndClearTracker(navigationId);
        }

        return waitForNavigationTask.Result;
    }

    /// <inheritdoc />
    public override async Task<FileChooser> WaitForFileChooserAsync(WaitForOptions options = null)
    {
        var cancellationToken = options?.CancellationToken ?? default;
        cancellationToken.ThrowIfCancellationRequested();

        var timeout = options?.Timeout ?? DefaultTimeout;
        var fileChooserTcs = new TaskCompletionSource<FileChooser>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        _fileChooserWaiters.TryAdd(fileChooserTcs, true);

        using var registration = cancellationToken.Register(() =>
            fileChooserTcs.TrySetCanceled(cancellationToken)
        );

        try
        {
            await Task.WhenAny(fileChooserTcs.Task, ClosedTask)
                .WithTimeout(timeout, t => new TimeoutException(
                    $"Waiting for `FileChooser` failed: {t.TotalMilliseconds}ms exceeded"
                ))
                .ConfigureAwait(false);

            if (ClosedTask.IsFaulted)
            {
                await ClosedTask.ConfigureAwait(false);
            }

            return await fileChooserTcs.Task.ConfigureAwait(false);
        }
        finally
        {
            _fileChooserWaiters.TryRemove(fileChooserTcs, out _);
        }
    }

    /// <inheritdoc />
    public override Task<IResponse> GoBackAsync(NavigationOptions options = null) =>
        GoAsync(-1, options);

    /// <inheritdoc />
    public override Task<IResponse> GoForwardAsync(NavigationOptions options = null) =>
        GoAsync(1, options);

    /// <inheritdoc />
    public override Task SetBurstModeOffAsync() => throw new NotImplementedException();

    /// <inheritdoc />
    public override async Task SetGeolocationAsync(GeolocationOption options)
    {
        if (options == null)
        {
            var resetParameters =
                new WebDriverBiDi.Emulation.SetGeolocationOverrideCoordinatesCommandParameters
                {
                    Coordinates = null,
                };
            resetParameters.Contexts.Add(BidiMainFrame.BrowsingContext.Id);
            await BidiMainFrame
                .BrowsingContext.Session.Driver.Emulation.SetGeolocationOverrideAsync(
                    resetParameters
                )
                .ConfigureAwait(false);
            return;
        }

        var longitude = options.Longitude;
        var latitude = options.Latitude;
        var accuracy = options.Accuracy;

        if (longitude < -180 || longitude > 180)
        {
            throw new ArgumentException(
                $"Invalid longitude '{longitude}': precondition -180 <= LONGITUDE <= 180 failed."
            );
        }

        if (latitude < -90 || latitude > 90)
        {
            throw new ArgumentException(
                $"Invalid latitude '{latitude}': precondition -90 <= LATITUDE <= 90 failed."
            );
        }

        if (accuracy < 0)
        {
            throw new ArgumentException(
                $"Invalid accuracy '{accuracy}': precondition 0 <= ACCURACY failed."
            );
        }

        var coordinates = new WebDriverBiDi.Emulation.GeolocationCoordinates(
            (double)longitude,
            (double)latitude
        )
        {
            Accuracy = (double?)accuracy,
        };

        var commandParameters =
            new WebDriverBiDi.Emulation.SetGeolocationOverrideCoordinatesCommandParameters
            {
                Coordinates = coordinates,
            };
        commandParameters.Contexts.Add(BidiMainFrame.BrowsingContext.Id);

        await BidiMainFrame
            .BrowsingContext.Session.Driver.Emulation.SetGeolocationOverrideAsync(commandParameters)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task SetJavaScriptEnabledAsync(bool enabled)
    {
        var commandParameters = new WebDriverBiDi.Emulation.SetScriptingEnabledCommandParameters
        {
            IsScriptingEnabled = enabled,
        };
        commandParameters.Contexts.Add(BidiMainFrame.BrowsingContext.Id);

        await BidiMainFrame
            .BrowsingContext.Session.Driver.Emulation.SetScriptingEnabledAsync(commandParameters)
            .ConfigureAwait(false);
        _isJavaScriptEnabled = enabled;
    }

    /// <inheritdoc />
    public override async Task SetBypassCSPAsync(bool enabled)
    {
        // TODO: handle CDP-specific cases such as MPArch.
        await BidiMainFrame
            .Client.SendAsync(
                "Page.setBypassCSP",
                new Cdp.Messaging.PageSetBypassCSPRequest { Enabled = enabled }
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task SetCacheEnabledAsync(bool enabled = true)
    {
        if (BidiBrowser.CdpSupported)
        {
            // TODO: handle CDP-specific cases such as MPArch.
            await BidiMainFrame
                .Client.SendAsync(
                    "Network.setCacheDisabled",
                    new Cdp.Messaging.NetworkSetCacheDisabledRequest(!enabled)
                )
                .ConfigureAwait(false);
            return;
        }

        var commandParameters = new SetCacheBehaviorCommandParameters(
            enabled ? CacheBehavior.Default : CacheBehavior.Bypass
        );
        commandParameters.Contexts.Add(BidiMainFrame.BrowsingContext.Id);

        await BidiMainFrame
            .BrowsingContext.Session.Driver.Network.SetCacheBehaviorAsync(commandParameters)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override Task EmulateMediaTypeAsync(MediaType type) =>
        _cdpEmulationManager.EmulateMediaTypeAsync(type);

    /// <inheritdoc />
    public override Task EmulateMediaFeaturesAsync(IEnumerable<MediaFeatureValue> features) =>
        _cdpEmulationManager.EmulateMediaFeaturesAsync(features);

    /// <inheritdoc />
    public override async Task SetUserAgentAsync(
        string userAgent,
        UserAgentMetadata userAgentMetadata = null
    )
    {
        await SetUserAgentAsync(userAgent, userAgentMetadata, platform: null).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task SetUserAgentAsync(SetUserAgentOptions options)
    {
        await SetUserAgentAsync(options?.UserAgent, options?.UserAgentMetadata, options?.Platform)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task SetViewportAsync(ViewPortOptions viewport)
    {
        // Keep a copy: the caller's object can be changed or shared later, for
        // example the default viewport or a device descriptor.
        viewport = viewport is null ? null : viewport with { };
        if (!BidiBrowser.CdpSupported)
        {
            // Set the screen orientation based on IsLandscape
            var screenOrientation =
                viewport?.IsLandscape == true
                    ? new WebDriverBiDi.Emulation.ScreenOrientation(
                        WebDriverBiDi.Emulation.ScreenOrientationNatural.Landscape,
                        WebDriverBiDi.Emulation.ScreenOrientationType.LandscapePrimary
                    )
                    : new WebDriverBiDi.Emulation.ScreenOrientation(
                        WebDriverBiDi.Emulation.ScreenOrientationNatural.Portrait,
                        WebDriverBiDi.Emulation.ScreenOrientationType.PortraitPrimary
                    );

            await Task.WhenAll(
                    BidiMainFrame.BrowsingContext.SetViewportAsync(
                        new SetViewportOptions()
                        {
                            Viewport = viewport is { Width: > 0, Height: > 0 }
                                ? new Viewport()
                                {
                                    Width = (ulong)viewport.Width,
                                    Height = (ulong)viewport.Height,
                                }
                                : null,
                            DevicePixelRatio = viewport?.DeviceScaleFactor ?? 0,
                        }
                    ),
                    BidiMainFrame.BrowsingContext.SetScreenOrientationOverrideAsync(
                        screenOrientation
                    )
                )
                .ConfigureAwait(false);
            Viewport = viewport;
            return;
        }

        var needsReload = await _cdpEmulationManager
            .EmulateViewportAsync(viewport)
            .ConfigureAwait(false);
        Viewport = viewport;

        if (needsReload)
        {
            await ReloadAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public override async Task SetCookieAsync(params CookieParam[] cookies)
    {
        if (cookies == null)
        {
            throw new ArgumentNullException(nameof(cookies));
        }

        var pageUrl = Url;
        var pageUrlStartsWithHttp = pageUrl.StartsWith("http", StringComparison.Ordinal);

        foreach (var cookie in cookies)
        {
            var cookieUrl = cookie.Url ?? string.Empty;
            if (string.IsNullOrEmpty(cookieUrl) && pageUrlStartsWithHttp)
            {
                cookieUrl = pageUrl;
            }

            if (cookieUrl == "about:blank")
            {
                throw new PuppeteerException($"Blank page can not have cookie \"{cookie.Name}\"");
            }

            if (cookieUrl.StartsWith("data:", StringComparison.Ordinal))
            {
                throw new PuppeteerException(
                    $"Data URL page can not have cookie \"{cookie.Name}\""
                );
            }

            Uri normalizedUrl = null;
            if (Uri.TryCreate(cookieUrl, UriKind.Absolute, out var parsedUrl))
            {
                normalizedUrl = parsedUrl;
            }

            var domain = cookie.Domain ?? normalizedUrl?.Host;
            if (string.IsNullOrEmpty(domain))
            {
                throw new MessageException(
                    "At least one of the url and domain needs to be specified"
                );
            }

            // Automatically set secure flag for HTTPS URLs if not explicitly provided
            var cookieToUse = cookie;
            if (!cookie.Secure.HasValue && normalizedUrl?.Scheme == "https")
            {
                // Create a copy to avoid mutating the input parameter
                cookieToUse = new CookieParam
                {
                    Name = cookie.Name,
                    Value = cookie.Value,
                    Url = cookie.Url,
                    Domain = cookie.Domain,
                    Path = cookie.Path,
                    Secure = true,
                    HttpOnly = cookie.HttpOnly,
                    Expires = cookie.Expires,
                    SameSite = cookie.SameSite,
                    PartitionKey = cookie.PartitionKey,
                };
            }

            var bidiCookie = BidiCookieHelper.PuppeteerToBidiCookie(cookieToUse, domain);

            var partitionKeyString = BidiCookieHelper.ConvertCookiesPartitionKeyFromPuppeteerToBiDi(
                cookie.PartitionKey
            );
            if (!string.IsNullOrEmpty(partitionKeyString))
            {
                var userContext = ((BidiBrowserContext)BrowserContext).UserContext;
                await BidiBrowser
                    .Driver.Storage.SetCookieAsync(
                        new WebDriverBiDi.Storage.SetCookieCommandParameters(bidiCookie)
                        {
                            Partition = new WebDriverBiDi.Storage.StorageKeyPartitionDescriptor
                            {
                                SourceOrigin = partitionKeyString,
                                UserContextId = userContext.Id,
                            },
                        }
                    )
                    .ConfigureAwait(false);
            }
            else
            {
                await BidiBrowser
                    .Driver.Storage.SetCookieAsync(
                        new WebDriverBiDi.Storage.SetCookieCommandParameters(bidiCookie)
                        {
                            Partition =
                                new WebDriverBiDi.Storage.BrowsingContextPartitionDescriptor(
                                    BidiMainFrame.BrowsingContext.Id
                                ),
                        }
                    )
                    .ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc />
    public override async Task CloseAsync(PageCloseOptions options = null)
    {
        using var guard = await ((BrowserContext)BrowserContext)
            .WaitForScreenshotOperationsAsync()
            .ConfigureAwait(false);

        try
        {
            await BidiMainFrame
                .BrowsingContext.CloseAsync(options?.RunBeforeUnload)
                .ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Swallow.
        }
    }

    /// <inheritdoc />
    public override async Task DeleteCookieAsync(params CookieParam[] cookies)
    {
        await Task.WhenAll(
                cookies.Select(async cookie =>
                {
                    var cookieUrl = cookie.Url ?? Url;
                    Uri normalizedUrl = null;
                    if (Uri.TryCreate(cookieUrl, UriKind.Absolute, out var parsedUrl))
                    {
                        normalizedUrl = parsedUrl;
                    }

                    var domain = cookie.Domain ?? normalizedUrl?.Host;
                    if (string.IsNullOrEmpty(domain))
                    {
                        throw new MessageException(
                            "At least one of the url and domain needs to be specified"
                        );
                    }

                    var filter = new WebDriverBiDi.Storage.CookieFilter
                    {
                        Domain = domain,
                        Name = cookie.Name,
                    };

                    if (!string.IsNullOrEmpty(cookie.Path))
                    {
                        filter.Path = cookie.Path;
                    }

                    await BidiBrowser
                        .Driver.Storage.DeleteCookiesAsync(
                            new WebDriverBiDi.Storage.DeleteCookiesCommandParameters
                            {
                                Filter = filter,
                                Partition =
                                    new WebDriverBiDi.Storage.BrowsingContextPartitionDescriptor(
                                        BidiMainFrame.BrowsingContext.Id
                                    ),
                            }
                        )
                        .ConfigureAwait(false);
                })
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override Task SetDragInterceptionAsync(bool enabled) =>
        throw new NotImplementedException();

    /// <inheritdoc />
    public override Task<Dictionary<string, decimal>> MetricsAsync() =>
        throw new NotSupportedException("Metrics is not supported in BiDi protocol");

    /// <inheritdoc />
    public override Task CaptureHeapSnapshotAsync(HeapSnapshotOptions options) =>
        throw new NotSupportedException("CaptureHeapSnapshot is not supported in BiDi protocol");

    /// <inheritdoc />
    public override async Task<NewDocumentScriptEvaluation> EvaluateFunctionOnNewDocumentAsync(
        string pageFunction,
        params object[] args
    )
    {
        var expression = EvaluationExpression(pageFunction, args);
        var commandParameters = new WebDriverBiDi.Script.AddPreloadScriptCommandParameters(
            expression
        );
        commandParameters.Contexts.Add(BidiMainFrame.BrowsingContext.Id);

        var result = await BidiMainFrame
            .BrowsingContext.Session.Driver.Script.AddPreloadScriptAsync(commandParameters)
            .ConfigureAwait(false);
        return new NewDocumentScriptEvaluation(result.PreloadScriptId);
    }

    /// <inheritdoc />
    public override Task RemoveExposedFunctionAsync(string name) =>
        BidiMainFrame.RemoveExposedFunctionAsync(name);

    /// <inheritdoc />
    public override async Task RemoveScriptToEvaluateOnNewDocumentAsync(string identifier)
    {
        var commandParameters = new WebDriverBiDi.Script.RemovePreloadScriptCommandParameters(
            identifier
        );
        await BidiMainFrame
            .BrowsingContext.Session.Driver.Script.RemovePreloadScriptAsync(commandParameters)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override Task SetBypassServiceWorkerAsync(bool bypass) =>
        throw new NotImplementedException();

    /// <inheritdoc />
    public override Task TriggerExtensionActionAsync(Extension extension) =>
        throw new NotSupportedException(
            "TriggerExtensionAction is not supported in WebDriver BiDi."
        );

    /// <inheritdoc />
    public override IReadOnlyList<Realm> ExtensionRealms() =>
        throw new NotSupportedException("ExtensionRealms is not supported in WebDriver BiDi.");

    /// <inheritdoc />
    public override async Task<NewDocumentScriptEvaluation> EvaluateExpressionOnNewDocumentAsync(
        string expression
    )
    {
        // Wrap the expression in a function so it can be used as a preload script
        var functionExpression = $"() => {{{expression}}}";
        var commandParameters = new WebDriverBiDi.Script.AddPreloadScriptCommandParameters(
            functionExpression
        );
        commandParameters.Contexts.Add(BidiMainFrame.BrowsingContext.Id);

        var result = await BidiMainFrame
            .BrowsingContext.Session.Driver.Script.AddPreloadScriptAsync(commandParameters)
            .ConfigureAwait(false);
        return new NewDocumentScriptEvaluation(result.PreloadScriptId);
    }

    /// <inheritdoc />
    public override async Task<IJSHandle> QueryObjectsAsync(IJSHandle prototypeHandle)
    {
        if (prototypeHandle == null)
        {
            throw new ArgumentNullException(nameof(prototypeHandle));
        }

        var handle = (JSHandle)prototypeHandle;

        if (handle.Disposed)
        {
            throw new PuppeteerException("Prototype JSHandle is disposed!");
        }

        if (handle.Id == null)
        {
            throw new PuppeteerException(
                "Prototype JSHandle must not be referencing primitive value"
            );
        }

        var response = await BidiMainFrame
            .Client.SendAsync<Cdp.Messaging.RuntimeQueryObjectsResponse>(
                "Runtime.queryObjects",
                new Cdp.Messaging.RuntimeQueryObjectsRequest { PrototypeObjectId = handle.Id }
            )
            .ConfigureAwait(false);
        var realm = (BidiRealm)BidiMainFrame.MainRealm;
        return await realm
            .CreateHandleFromObjectIdAsync(BidiMainFrame.Client, response.Objects.ObjectId)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override Task<IPage> OpenDevToolsAsync() => throw new NotImplementedException();

    /// <inheritdoc />
    public override Task<bool> HasDevToolsAsync() =>
        throw new NotSupportedException("HasDevToolsAsync is not supported in WebDriver BiDi.");

    /// <inheritdoc />
    public override async Task SetRequestInterceptionAsync(bool value)
    {
        _requestInterception = await ToggleInterceptionAsync(
                [InterceptPhase.BeforeRequestSent],
                _requestInterception,
                value
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task SetOfflineModeAsync(bool value)
    {
        if (!BidiBrowser.CdpSupported)
        {
            await BidiMainFrame.BrowsingContext.SetOfflineModeAsync(value).ConfigureAwait(false);
            return;
        }

        _emulatedNetworkConditions ??= new InternalNetworkConditions
        {
            Offline = false,
            Upload = -1,
            Download = -1,
            Latency = 0,
        };

        _emulatedNetworkConditions.Offline = value;
        await ApplyNetworkConditionsAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task EmulateNetworkConditionsAsync(NetworkConditions networkConditions)
    {
        if (!BidiBrowser.CdpSupported)
        {
            // WebDriver BiDi supports only offline mode
            if (
                networkConditions != null
                && !networkConditions.Offline
                && (
                    networkConditions.Upload >= 0
                    || networkConditions.Download >= 0
                    || networkConditions.Latency > 0
                )
            )
            {
                throw new PuppeteerException(
                    "Network throttling is not supported in this browser with WebDriver BiDi"
                );
            }

            await BidiMainFrame
                .BrowsingContext.SetOfflineModeAsync(networkConditions?.Offline ?? false)
                .ConfigureAwait(false);
            return;
        }

        _emulatedNetworkConditions ??= new InternalNetworkConditions
        {
            Offline = networkConditions?.Offline ?? false,
            Upload = -1,
            Download = -1,
            Latency = 0,
        };

        _emulatedNetworkConditions.Upload = networkConditions?.Upload ?? -1;
        _emulatedNetworkConditions.Download = networkConditions?.Download ?? -1;
        _emulatedNetworkConditions.Latency = networkConditions?.Latency ?? 0;
        _emulatedNetworkConditions.Offline = networkConditions?.Offline ?? false;
        await ApplyNetworkConditionsAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task<CookieParam[]> GetCookiesAsync(params string[] urls)
    {
        if (urls == null)
        {
            throw new ArgumentNullException(nameof(urls));
        }

        var normalizedUrls = (urls.Length > 0 ? urls : [Url]).Select(url => new Uri(url)).ToArray();

        var result = await BidiBrowser
            .Driver.Storage.GetCookiesAsync(
                new WebDriverBiDi.Storage.GetCookiesCommandParameters
                {
                    Partition = new WebDriverBiDi.Storage.BrowsingContextPartitionDescriptor(
                        BidiMainFrame.BrowsingContext.Id
                    ),
                }
            )
            .ConfigureAwait(false);

        return result
            .Cookies.Select(cookie => BidiCookieHelper.BidiToPuppeteerCookie(cookie))
            .Where(cookie =>
                normalizedUrls.Any(url => BidiCookieHelper.TestUrlMatchCookie(cookie, url))
            )
            .ToArray();
    }

    internal static BidiPage From(
        BidiBrowserContext browserContext,
        BrowsingContext browsingContext
    )
    {
        var page = new BidiPage(browserContext, browsingContext);
        page.Initialize();
        return page;
    }

    internal new void OnPageError(PageErrorEventArgs e) => base.OnPageError(e);

    internal new void OnExceptionThrown(RemoteExceptionEventArgs e) => base.OnExceptionThrown(e);

    internal new void OnConsole(ConsoleEventArgs e) => base.OnConsole(e);

    internal void OnFileDialogOpened(BidiFrame frame, FileDialogOpenedEventArgs e)
    {
        if (e.Element == null || _fileChooserWaiters.IsEmpty)
        {
            return;
        }

        var element = CreateElementHandleFromSharedReference(frame, e.Element.ToSharedReference());
        var chooser = new FileChooser(element, e.IsMultiple);

        foreach (var waiter in _fileChooserWaiters.Keys)
        {
            if (_fileChooserWaiters.TryRemove(waiter, out _))
            {
                waiter.TrySetResult(chooser);
            }
        }
    }

    internal bool HasWorkerWithRealm(string realmId) => _workers.ContainsKey(realmId);

    internal void OnWorkerCreated(BidiWebWorker worker)
    {
        _workers[worker.RealmId] = worker;
        base.OnWorkerCreated(worker);
    }

    internal void OnWorkerDestroyed(BidiWebWorker worker)
    {
        _workers.TryRemove(worker.RealmId, out var _);
        base.OnWorkerDestroyed(worker);
    }

    /// <summary>
    /// Attempts to mark a request as having fired the RequestServedFromCache event.
    /// Returns <c>false</c> only for a stylesheet request whose key was already marked.
    /// This is used to deduplicate Firefox BiDi's duplicate BeforeRequestSent events.
    /// </summary>
    internal bool TryMarkCacheEventFired(BidiHttpRequest request) =>
        !request.MayBeFirefoxDuplicate || _cacheEventsFired.TryAdd(request.DeduplicationKey, true);

    /// <summary>
    /// Attempts to mark a request as having fired the RequestFailed event.
    /// Returns <c>false</c> only for a stylesheet request whose key was already marked.
    /// This is used to deduplicate Firefox BiDi's duplicate BeforeRequestSent events.
    /// </summary>
    internal bool TryMarkFailedEventFired(BidiHttpRequest request) =>
        !request.MayBeFirefoxDuplicate || _failedEventsFired.TryAdd(request.DeduplicationKey, true);

    /// <summary>
    /// Attempts to mark the request's deduplication key as having fired the Request event.
    /// Returns the entry of the request that emits the event for that key, which is another request
    /// when the given one is a duplicate, or <c>null</c> when the request is not deduplicated.
    /// This is used to deduplicate Firefox BiDi's duplicate BeforeRequestSent events.
    /// Only deduplicates stylesheets during navigation. After navigation completes, all requests are allowed.
    /// </summary>
    internal RequestResolution TryMarkRequestEventFired(BidiHttpRequest request)
    {
        // Only deduplicate during navigation. After navigation, allow all requests.
        if (!_isNavigating || !request.MayBeFirefoxDuplicate)
        {
            return null;
        }

        return _requestEventsFired.GetOrAdd(request.DeduplicationKey, _ => new RequestResolution(
            request
        ));
    }

    /// <summary>
    /// Clears the event deduplication trackers and starts navigation mode.
    /// Called on navigation start to allow fresh events with deduplication.
    /// </summary>
    /// <returns>The id to end this navigation with.</returns>
    internal int ClearEventTrackers()
    {
        lock (_navigationLock)
        {
            _cacheEventsFired.Clear();
            _failedEventsFired.Clear();
            _requestEventsFired.Clear();
            _isNavigating = true;
            return ++_navigationId;
        }
    }

    /// <summary>
    /// Ends navigation mode and clears the request event tracker.
    /// Called after navigation completes to allow subsequent fetch/XHR calls
    /// to the same URLs without being filtered as duplicates.
    /// </summary>
    /// <param name="navigationId">The id of the navigation that is ending.</param>
    internal void EndNavigationAndClearTracker(int navigationId)
    {
        lock (_navigationLock)
        {
            if (navigationId != _navigationId)
            {
                return;
            }

            _isNavigating = false;
            _requestEventsFired.Clear();
        }
    }

    internal async Task<BidiFrame> FocusedFrameAsync()
    {
        var handle = await BidiMainFrame
            .IsolatedRealm.EvaluateFunctionHandleAsync(
                @"() => {
                let win = window;
                while (
                    win.document.activeElement instanceof win.HTMLIFrameElement ||
                    win.document.activeElement instanceof win.HTMLFrameElement
                ) {
                    if (win.document.activeElement.contentWindow === null) {
                        break;
                    }
                    win = win.document.activeElement.contentWindow;
                }
                return win;
            }"
            )
            .ConfigureAwait(false);

        var remoteValue = handle switch
        {
            BidiElementHandle bidiElement => bidiElement.BidiJSHandle.RemoteValue,
            BidiJSHandle bidiJsHandle => bidiJsHandle.RemoteValue,
            _ => null,
        };

        if (remoteValue is WindowProxyRemoteValue windowProxyRemoteValue)
        {
            var frame = Frames
                .OfType<BidiFrame>()
                .FirstOrDefault(f => f.Id == windowProxyRemoteValue.Value.BrowsingContextId);
            if (frame != null)
            {
                return frame;
            }
        }

        return BidiMainFrame;
    }

    /// <inheritdoc/>
    protected internal override ScreenRecording CreateScreenRecording(RecordOptions options)
    {
        var logger = BidiBrowser.LoggerFactory?.CreateLogger<ScreenRecording>()
            ?? NullLogger<ScreenRecording>.Instance;
        return new BidiScreenRecording(this, options, logger);
    }

    /// <inheritdoc />
    protected override async Task PdfInternalAsync(Stream outputStream, PdfOptions options)
    {
        if (outputStream is null)
        {
            throw new ArgumentNullException(nameof(outputStream));
        }

        Debug.Assert(options != null, nameof(options) + " != null");

        // BiDi uses centimeters, PaperFormat is in inches
        // 1 inch = 2.54 cm
        const double inchesToCm = 2.54;

        // Default to Letter size (8.5 x 11 inches = 21.59 x 27.94 cm)
        var paperWidth = (double)PaperFormat.Letter.Width * inchesToCm;
        var paperHeight = (double)PaperFormat.Letter.Height * inchesToCm;

        if (options.Format != null)
        {
            paperWidth = (double)options.Format.Width * inchesToCm;
            paperHeight = (double)options.Format.Height * inchesToCm;
        }
        else
        {
            if (options.Width != null)
            {
                paperWidth = ConvertPrintParameterToCentimeters(options.Width);
            }

            if (options.Height != null)
            {
                paperHeight = ConvertPrintParameterToCentimeters(options.Height);
            }
        }

        var marginTop = ConvertPrintParameterToCentimeters(options.MarginOptions.Top);
        var marginLeft = ConvertPrintParameterToCentimeters(options.MarginOptions.Left);
        var marginBottom = ConvertPrintParameterToCentimeters(options.MarginOptions.Bottom);
        var marginRight = ConvertPrintParameterToCentimeters(options.MarginOptions.Right);

        var timeout = options.Timeout ?? TimeoutSettings.Timeout;

        if (options.WaitForFonts)
        {
            await BidiMainFrame
                .IsolatedRealm.EvaluateExpressionAsync("document.fonts.ready")
                .WithTimeout(timeout)
                .ConfigureAwait(false);
        }

        var pageRanges = new List<PageRange>();
        if (!string.IsNullOrEmpty(options.PageRanges))
        {
            foreach (var range in options.PageRanges.Split(','))
            {
                pageRanges.Add(range.Trim());
            }
        }

        var printOptions = new PrintCommandParameters(BidiMainFrame.BrowsingContext.Id)
        {
            Background = options.PrintBackground,
            Orientation = options.Landscape
                ? PrintOrientation.Landscape
                : PrintOrientation.Portrait,
            Page = new PrintPageParameters { Width = paperWidth, Height = paperHeight },
            Margins = new PrintMarginParameters
            {
                Top = marginTop,
                Bottom = marginBottom,
                Left = marginLeft,
                Right = marginRight,
            },
            Scale = (double)options.Scale,
            ShrinkToFit = !options.PreferCSSPageSize,
        };

        if (pageRanges.Count > 0)
        {
            printOptions.PageRanges.AddRange(pageRanges);
        }

        var base64Data = await BidiMainFrame
            .BrowsingContext.PrintAsync(printOptions)
            .WithTimeout(timeout)
            .ConfigureAwait(false);
        await ProtocolStreamReader
            .DecodeStringInChunksAsync(base64Data, outputStream)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task<string> PerformScreenshotAsync(
        ScreenshotType type,
        ScreenshotOptions options
    )
    {
        Debug.Assert(options != null, nameof(options) + " != null");

        if (options.OmitBackground)
        {
            throw new PuppeteerException("BiDi does not support 'omitBackground'.");
        }

        if (options.OptimizeForSpeed == true)
        {
            throw new PuppeteerException("BiDi does not support 'optimizeForSpeed'.");
        }

        if (options.FromSurface == true)
        {
            throw new PuppeteerException("BiDi does not support 'fromSurface'.");
        }

        if (options.Clip != null && options.Clip.Scale != 1)
        {
            throw new PuppeteerException("BiDi does not support 'scale' in 'clip'.");
        }

        BoundingBox box = null;
        if (options.Clip != null)
        {
            if (options.CaptureBeyondViewport)
            {
                // Create a new box to avoid reference issues
                box = new Clip
                {
                    X = options.Clip.X,
                    Y = options.Clip.Y,
                    Width = options.Clip.Width,
                    Height = options.Clip.Height,
                };
            }
            else
            {
                // The clip is always with respect to the document coordinates, so we
                // need to convert this to viewport coordinates when we aren't capturing
                // beyond the viewport.
                var points = await EvaluateFunctionAsync<decimal[]>(
                        @"() => {
                    if (!window.visualViewport) {
                        throw new Error('window.visualViewport is not supported.');
                    }
                    return [
                        window.visualViewport.pageLeft,
                        window.visualViewport.pageTop,
                    ];
                }"
                    )
                    .ConfigureAwait(false);

                box = new Clip
                {
                    X = options.Clip.X - points[0],
                    Y = options.Clip.Y - points[1],
                    Width = options.Clip.Width,
                    Height = options.Clip.Height,
                };
            }
        }

        var fileType = options.Type switch
        {
            ScreenshotType.Jpeg => "jpg",
            ScreenshotType.Png => "png",
            ScreenshotType.Webp => "webp",
            _ => "png",
        };

        var parameters = new ScreenshotParameters()
        {
            Origin = options.CaptureBeyondViewport
                ? ScreenshotOrigin.Document
                : ScreenshotOrigin.Viewport,
            Format = new ImageFormat()
            {
                Type = $"image/{fileType}",
                Quality = options.Quality / 100,
            },
        };

        if (box != null)
        {
            parameters.Clip = new BoxClipRectangle
            {
                X = (double)box.X,
                Y = (double)box.Y,
                Width = (double)box.Width,
                Height = (double)box.Height,
            };
        }

        var data = await BidiMainFrame
            .BrowsingContext.CaptureScreenshotAsync(parameters)
            .ConfigureAwait(false);

        return data;
    }

    /// <inheritdoc />
    protected override Task ExposeFunctionAsync(string name, Delegate puppeteerFunction) =>
        BidiMainFrame.ExposeFunctionAsync(name, puppeteerFunction);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _requestInterceptionQueue.Dispose();
        }

        base.Dispose(disposing);
    }

    private static ClientHintsMetadata ToClientHints(UserAgentMetadata metadata, string platform)
    {
        // Empty string platform should be interpreted as "no override".
        if (metadata == null && string.IsNullOrEmpty(platform))
        {
            return null;
        }

        var clientHints = new ClientHintsMetadata
        {
            Brands = metadata
                ?.Brands?.Select(brand => new BrandVersion(brand.Brand, brand.Version))
                .ToList(),
            Platform = metadata?.Platform,
            PlatformVersion = metadata?.PlatformVersion,
            Architecture = metadata?.Architecture,
            Model = metadata?.Model,
            Mobile = metadata?.Mobile,
            Bitness = metadata?.Bitness,
            Wow64 = metadata?.Wow64,
        };

        // Work-around until https://github.com/w3c/webdriver-bidi/issues/1065 is resolved.
        // Set platform via client hints override.
        if (!string.IsNullOrEmpty(platform))
        {
            clientHints.Platform = platform;
        }

        return clientHints;
    }

    /// <summary>
    /// Creates an evaluation expression for preload scripts.
    /// Similar to upstream's evaluationExpression function which wraps the function
    /// so it can be executed as a preload script.
    /// </summary>
    private static double ConvertPrintParameterToCentimeters(object parameter)
    {
        if (parameter == null)
        {
            return 0;
        }

        // Conversion factors to pixels
        const double pxPerInch = 96;
        const double pxPerCm = 96 / 2.54;
        const double pxPerMm = 96 / 25.4;
        const double pxPerPt = 96d / 72;
        const double pxPerPc = 16;

        double pixels;
        if (parameter is decimal or int or double or float)
        {
            // Treat numbers as pixel values
            pixels = Convert.ToDouble(parameter, System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            var text = parameter.ToString();
            var unit =
                text.Length > 2 ? text.Substring(text.Length - 2).ToLowerInvariant() : string.Empty;
            string valueText;

            double? pxPerUnit = unit switch
            {
                "px" => 1,
                "in" => pxPerInch,
                "cm" => pxPerCm,
                "mm" => pxPerMm,
                "pt" => pxPerPt,
                "pc" => pxPerPc,
                _ => null,
            };

            if (pxPerUnit.HasValue)
            {
                valueText = text.Substring(0, text.Length - 2);
            }
            else
            {
                // Unknown unit, treat as pixels
                pxPerUnit = 1;
                valueText = text;
            }

            if (
                double.TryParse(
                    valueText,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var number
                )
            )
            {
                pixels = number * pxPerUnit.Value;
            }
            else
            {
                throw new ArgumentException(
                    $"Failed to parse parameter value: '{text}'",
                    nameof(parameter)
                );
            }
        }

        // Convert pixels to centimeters
        return pixels / pxPerCm;
    }

    private static string EvaluationExpression(string fun, params object[] args)
    {
        return $"() => {{{BindingUtils.EvaluationString(fun, args)}}}";
    }

    private async Task<IResponse> GoAsync(int delta, NavigationOptions options)
    {
        options?.CancellationToken?.ThrowIfCancellationRequested();
        using var controller = CancellationTokenSource.CreateLinkedTokenSource(
            options?.CancellationToken ?? CancellationToken.None
        );
        var navOptions = (options ?? new NavigationOptions()) with
        {
            CancellationToken = controller.Token,
        };
        var waitForNavigationTask = WaitForNavigationAsync(navOptions);
        var navigationTask = BidiMainFrame.BrowsingContext.TraverseHistoryAsync(delta);

        try
        {
            // Use WhenAllFailFast to fail immediately if any task fails (like Promise.all in JS)
            // so a caller cancellation is not masked by the later traverseHistory timeout.
            await new[] { waitForNavigationTask, navigationTask }
                .WhenAllFailFast()
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
            when (options?.CancellationToken?.IsCancellationRequested == true)
        {
            // Caller cancellation surfaces as cancellation, not as a navigation error
            controller.Cancel();
            throw;
        }
        catch (Exception ex)
        {
            // Release the navigation wait's handlers, like upstream's controller.abort()
            controller.Cancel();
            throw new NavigationException(ex.Message, ex);
        }

        return waitForNavigationTask.Result;
    }

    private async Task ApplyNetworkConditionsAsync()
    {
        if (_emulatedNetworkConditions == null)
        {
            return;
        }

        // Network.emulateNetworkConditions is deprecated by Chromium in favor of
        // Network.emulateNetworkConditionsByRule. Rules only shape the network traffic,
        // so Network.overrideNetworkState is also sent to emulate the network state
        // exposed to the page via navigator.onLine and navigator.connection.
        await BidiMainFrame
            .Client.SendAsync(
                "Network.overrideNetworkState",
                new Cdp.Messaging.NetworkOverrideNetworkStateRequest
                {
                    Offline = _emulatedNetworkConditions.Offline,
                    Latency = _emulatedNetworkConditions.Latency,
                    UploadThroughput = _emulatedNetworkConditions.Upload,
                    DownloadThroughput = _emulatedNetworkConditions.Download,
                }
            )
            .ConfigureAwait(false);
        await BidiMainFrame
            .Client.SendAsync(
                "Network.emulateNetworkConditionsByRule",
                new Cdp.Messaging.NetworkEmulateNetworkConditionsByRuleRequest
                {
                    MatchedNetworkConditions =
                    [
                        new Cdp.Messaging.MatchedNetworkCondition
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

    private async Task<string> ToggleInterceptionAsync(
        InterceptPhase[] phases,
        string interception,
        bool expected
    )
    {
        if (expected && interception == null)
        {
            var options = new AddInterceptCommandParameters(phases[0]);

            return await BidiMainFrame
                .BrowsingContext.AddInterceptAsync(options)
                .ConfigureAwait(false);
        }
        else if (!expected && interception != null)
        {
            await BidiMainFrame
                .BrowsingContext.UserContext.Browser.RemoveInterceptAsync(interception)
                .ConfigureAwait(false);
            return null;
        }

        return interception;
    }

    private BidiElementHandle CreateElementHandleFromSharedReference(
        BidiFrame frame,
        SharedReference sharedReference
    )
    {
        // Create a RemoteValue from the SharedReference using JSON deserialization
        var json = new JsonObject
        {
            ["type"] = "node",
            ["sharedId"] = sharedReference.SharedId,
            ["handle"] = sharedReference.Handle,
        }.ToJsonString();

        var remoteValue = JsonSerializer.Deserialize(
            json,
            WebDriverBiDiJsonSerializerContext.Default.RemoteValue
        );
        return new BidiElementHandle(remoteValue, (BidiFrameRealm)frame.MainRealm);
    }

    private async Task SetUserAgentAsync(
        string userAgent,
        UserAgentMetadata userAgentMetadata,
        string platform
    )
    {
        // In WebDriver BiDi null is used to restore the original user agent.
        await BidiMainFrame
            .BrowsingContext.SetUserAgentAsync(string.IsNullOrEmpty(userAgent) ? null : userAgent)
            .ConfigureAwait(false);
        await BidiMainFrame
            .BrowsingContext.SetClientHintsOverrideAsync(ToClientHints(userAgentMetadata, platform))
            .ConfigureAwait(false);
    }

    private void Initialize()
    {
        BidiMainFrame.BrowsingContext.Closed += (_, _) =>
        {
            OnClose();
            IsClosed = true;
        };

        // Track workers
        WorkerCreated += (_, e) =>
        {
            if (e.Worker is BidiWebWorker worker)
            {
                _workers[worker.RealmId] = worker;
            }
        };

        WorkerDestroyed += (_, e) =>
        {
            if (e.Worker is BidiWebWorker worker)
            {
                _workers.TryRemove(worker.RealmId, out var _);
            }
        };
    }
}

#endif
