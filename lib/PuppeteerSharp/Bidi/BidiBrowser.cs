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
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Bidi.Core;
using PuppeteerSharp.Helpers;
using WebDriverBiDi;
using WebDriverBiDi.Session;
using CdpConnection = PuppeteerSharp.Cdp.Connection;

namespace PuppeteerSharp.Bidi;

/// <summary>
/// Represents a browser connected using the Bidi protocol.
/// </summary>
public class BidiBrowser : Browser
{
    private const int SessionEndTimeout = 5_000;

    private readonly IBrowserOptions _options;
    private readonly ConcurrentDictionary<UserContext, BidiBrowserContext> _browserContexts = new();
    private readonly ILogger<BidiBrowser> _logger;
    private readonly BidiBrowserTarget _target;
    private readonly string _webSocketEndpoint;
    private readonly bool _networkEnabled;
    private readonly bool _issuesEnabled;
    private bool _isClosed;
    private int _isCloseRequested;
    private bool _isDisconnectRequested;
    private Action _pendingConsoleReplay;

    private BidiBrowser(
        Core.Browser browserCore,
        IBrowserOptions options,
        ILoggerFactory loggerFactory,
        string webSocketEndpoint
    )
    {
        _target = new BidiBrowserTarget(this);
        _options = options;
        _networkEnabled = options.NetworkEnabled;
        _issuesEnabled = options.IssuesEnabled;
        BrowserCore = browserCore;
        _webSocketEndpoint = webSocketEndpoint;
        _logger = loggerFactory.CreateLogger<BidiBrowser>();
        LoggerFactory = loggerFactory;
    }

    /// <inheritdoc />
    public override bool IsClosed => _isClosed;

    /// <inheritdoc />
    public override bool IsConnected => !BrowserCore.IsDisconnected;

    /// <inheritdoc />
    public override string WebSocketEndpoint =>
        _webSocketEndpoint
        ?? Launcher?.EndPoint switch
        {
            null => null,

            // There is no endpoint over a pipe.
            "" => string.Empty,
            var endPoint => endPoint + "/session",
        };

    /// <inheritdoc />
    public override ITarget Target => _target;

    /// <inheritdoc/>
    public override IBrowserContext DefaultContext =>
        _browserContexts.TryGetValue(BrowserCore.DefaultUserContext, out var context)
            ? context
            : null;

    /// <inheritdoc />
    public override DebugInfo DebugInfo => new() { PendingProtocolErrors = [] };

    internal static string[] SubscribeModules { get; } =
    ["browsingContext", "network", "log", "script", "input"];

    internal static string[] SubscribeCdpEvents { get; } =
    [
        // Coverage
        "goog:cdp.Debugger.scriptParsed",
        "goog:cdp.CSS.styleSheetAdded",
        "goog:cdp.Runtime.executionContextsCleared",
        // Tracing
        "goog:cdp.Tracing.tracingComplete",
        // TODO: subscribe to all CDP events in the future.
        "goog:cdp.Network.requestWillBeSent",
        "goog:cdp.Page.screencastFrame",
    ];

    internal ILoggerFactory LoggerFactory { get; set; }

    internal BiDiDriver Driver => BrowserCore.Session.Driver;

    internal Core.Browser BrowserCore { get; }

    internal override ProtocolType Protocol => ProtocolType.WebdriverBiDi;

    /// <summary>
    /// Gets the CDP connection the browser is driven through, when BiDi runs over CDP.
    /// </summary>
    internal CdpConnection CdpConnection { get; private init; }

    internal bool CdpSupported => CdpConnection != null;

    internal string BrowserVersion => BrowserCore.Session.Info.Capabilities.BrowserVersion;

    internal string BrowserName => BrowserCore.Session.Info.Capabilities.BrowserName;

    /// <inheritdoc />
    public override Task<string> GetVersionAsync() =>
        Task.FromResult($"{BrowserName}/{BrowserVersion}");

    /// <inheritdoc />
    public override Task<string> GetUserAgentAsync() =>
        Task.FromResult(BrowserCore.Session.Info.Capabilities.UserAgent);

    /// <inheritdoc />
    public override void Disconnect()
    {
        _isDisconnectRequested = true;

        try
        {
            if (IsConnected)
            {
                // The wait is bounded because the response can't be processed while this method
                // blocks the thread dispatching messages, e.g. when called from an event handler.
                BrowserCore
                    .Session.EndAsync()
                    .WithTimeout(SessionEndTimeout)
                    .GetAwaiter()
                    .GetResult();
            }
        }
        catch (Exception ex)
        {
            _logger.FailedToEndSession(ex);
        }
        finally
        {
            // The browser can close the socket as soon as the session ends, which makes
            // stopping the driver throw. Disconnecting still has to complete.
            StopDriverAsync().GetAwaiter().GetResult();

            // No-op unless the session could not be ended and the driver is still closing.
            BrowserCore.Session.Dispose("Browser disconnected.");
            Detach();
        }
    }

    /// <inheritdoc />
    public override async Task CloseAsync()
    {
        // A browser which lost its connection still has to go through the close callback,
        // otherwise a launched browser process could be left running.
        if (Interlocked.Exchange(ref _isCloseRequested, 1) == 1)
        {
            return;
        }

        _isClosed = true;
        try
        {
            try
            {
                if (IsConnected)
                {
                    try
                    {
                        await BrowserCore.CloseAsync().ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        _logger.FailedToSendBrowserCloseCommand(ex);
                    }
                }

                if (CloseCallback != null)
                {
                    await CloseCallback().ConfigureAwait(false);
                }
            }
            finally
            {
                await StopDriverAsync().ConfigureAwait(false);
                Detach();
            }
        }
        catch (Exception ex)
        {
            _logger.FailedToCloseBrowser(ex);
        }

        OnClosed();
    }

    /// <inheritdoc />
    public override Task<IPage> NewPageAsync(CreatePageOptions options = null) =>
        DefaultContext.NewPageAsync(options);

    /// <inheritdoc/>
    public override Task<ScreenInfo[]> ScreensAsync() =>
        throw new NotSupportedException("Screens is not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override Task<ScreenInfo> AddScreenAsync(AddScreenParams @params) =>
        throw new NotSupportedException("AddScreen is not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override Task RemoveScreenAsync(string screenId) =>
        throw new NotSupportedException("RemoveScreen is not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override async Task<Extension> InstallExtensionAsync(
        string path,
        ExtensionInstallOptions options = null
    )
    {
        var result = await Driver
            .WebExtension.InstallAsync(
                new WebDriverBiDi.WebExtension.InstallCommandParameters(
                    new WebDriverBiDi.WebExtension.ExtensionPath(path)
                )
            )
            .ConfigureAwait(false);
        return new BidiExtension(result.ExtensionId, path);
    }

    /// <inheritdoc/>
    public override Task UninstallExtensionAsync(Extension extension)
    {
        if (extension == null)
        {
            throw new ArgumentNullException(nameof(extension));
        }

        return UninstallExtensionAsync(extension.Id);
    }

    /// <inheritdoc/>
    public override async Task UninstallExtensionAsync(string id)
    {
        await Driver
            .WebExtension.UninstallAsync(
                new WebDriverBiDi.WebExtension.UninstallCommandParameters(id)
            )
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override Task<IReadOnlyDictionary<string, Extension>> ExtensionsAsync() =>
        throw new NotSupportedException("Extensions is not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override Task<string> InstallPWAAsync(InstallPWAOptions options) =>
        throw new NotSupportedException("PWAs are not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override Task UninstallPWAAsync(UninstallPWAOptions options) =>
        throw new NotSupportedException("PWAs are not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override Task<IPage> LaunchPWAAsync(LaunchPWAOptions options) =>
        throw new NotSupportedException("PWAs are not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override Task<PWAState> GetPWAStateAsync(GetPWAStateOptions options) =>
        throw new NotSupportedException("PWAs are not supported in WebDriver BiDi.");

    /// <inheritdoc />
    public override ITarget[] Targets() =>
        [
            _target,
            .. BrowserContexts()
                .SelectMany(context => ((BidiBrowserContext)context).Targets())
                .ToArray(),
        ];

    /// <inheritdoc />
    public override async Task<IBrowserContext> CreateBrowserContextAsync(
        BrowserContextOptions options = null
    )
    {
        var userContext = await BrowserCore
            .CreateUserContextAsync(options?.DownloadBehavior)
            .ConfigureAwait(false);
        return CreateBrowserContext(userContext);
    }

    /// <inheritdoc />
    public override IBrowserContext[] BrowserContexts() =>
        BrowserCore
            .UserContexts.Select(userContext =>
                _browserContexts.TryGetValue(userContext, out var context) ? context : null
            )
            .Where(context => context != null)
            .Cast<IBrowserContext>()
            .ToArray();

    /// <inheritdoc />
    public override async Task<WindowBounds> GetWindowBoundsAsync(string windowId)
    {
        var result = await Driver.Browser.GetClientWindowsAsync().ConfigureAwait(false);
        var window = result.ClientWindows.FirstOrDefault(w => w.ClientWindowId == windowId)
            ?? throw new PuppeteerException("Window not found");

        return new WindowBounds
        {
            Left = (int)window.X,
            Top = (int)window.Y,
            Width = (int)window.Width,
            Height = (int)window.Height,
            WindowState = MapFromClientWindowState(window.State),
        };
    }

    /// <inheritdoc />
    public override async Task SetWindowBoundsAsync(string windowId, WindowBounds windowBounds)
    {
        if (windowBounds == null)
        {
            throw new ArgumentNullException(nameof(windowBounds));
        }

        var windowState = windowBounds.WindowState ?? WindowState.Normal;
        var parameters = new WebDriverBiDi.Browser.SetClientWindowStateCommandParameters(windowId)
        {
            State = MapToClientWindowState(windowState),
        };

        if (windowState == WindowState.Normal)
        {
            if (windowBounds.Left.HasValue)
            {
                parameters.X = windowBounds.Left.Value;
            }

            if (windowBounds.Top.HasValue)
            {
                parameters.Y = windowBounds.Top.Value;
            }

            if (windowBounds.Width.HasValue)
            {
                parameters.Width = (ulong)windowBounds.Width.Value;
            }

            if (windowBounds.Height.HasValue)
            {
                parameters.Height = (ulong)windowBounds.Height.Value;
            }
        }

        await Driver.Browser.SetClientWindowStateAsync(parameters).ConfigureAwait(false);
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "We return the session, the browser needs to dispose the session"
    )]
    internal static Task<BidiBrowser> CreateAsync(
        BidiConnection driver,
        LaunchOptions options,
        ILoggerFactory loggerFactory,
        LauncherBase launcher,
        Func<Task> closeCallback = null,
        CdpConnection cdpConnection = null
    ) => CreateAsync(driver, options, loggerFactory, launcher, closeCallback, null, cdpConnection);

    internal static Task<BidiBrowser> CreateAsync(
        BidiConnection driver,
        ConnectOptions options,
        ILoggerFactory loggerFactory,
        LauncherBase launcher,
        Func<Task> closeCallback = null,
        CdpConnection cdpConnection = null
    ) => CreateAsync(driver, options, loggerFactory, launcher, closeCallback, null, cdpConnection);

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "We return the session, the browser needs to dispose the session"
    )]
    internal static async Task<BidiBrowser> CreateAsync(
        BidiConnection driver,
        IBrowserOptions options,
        ILoggerFactory loggerFactory,
        LauncherBase launcher,
        Func<Task> closeCallback,
        string webSocketEndpoint,
        CdpConnection cdpConnection = null
    )
    {
        var capabilityRequest = new CapabilityRequest()
        {
            AcceptInsecureCerts = options.AcceptInsecureCerts,
            AdditionalCapabilities = { ["webSocketUrl"] = true },

            // Tell the browser not to auto-handle prompts so we can handle them via the Dialog API.
            UnhandledPromptBehavior = new UserPromptHandler
            {
                Default = UserPromptHandlerType.Ignore,
            },
        };

        // Chrome-specific BiDi capabilities
        if (launcher is not FirefoxLauncher)
        {
            capabilityRequest.AdditionalCapabilities["goog:prerenderingDisabled"] = true;
        }

        var session = await Session
            .FromAsync(
                driver,
                new NewCommandParameters
                {
                    Capabilities = new CapabilitiesRequest() { AlwaysMatch = capabilityRequest },
                },
                loggerFactory
            )
            .ConfigureAwait(false);

        // Subscribe to all WebDriver BiDi events. Also subscribe to CDP events if CDP
        // connection is available.
        var modules =
            cdpConnection != null ? [.. SubscribeModules, .. SubscribeCdpEvents] : SubscribeModules;

        if (!options.NetworkEnabled)
        {
            modules = modules
                .Where(m => m != "network" && m != "goog:cdp.Network.requestWillBeSent")
                .ToArray();
        }

        // Console entries replayed from the WebDriver BiDi log event buffer on
        // `session.subscribe` arrive before any frame can listen to them.
        // Collect them until the browser is initialized, so they can be re-emitted
        // once the caller had a chance to add listeners.
        var pendingConsoleEntries = new List<WebDriverBiDi.Log.EntryAddedEventArgs>();

        void CollectConsoleEntry(object sender, WebDriverBiDi.Log.EntryAddedEventArgs entry)
        {
            if (entry.Type == "console")
            {
                lock (pendingConsoleEntries)
                {
                    pendingConsoleEntries.Add(entry);
                }
            }
        }

        session.LogEntryAdded += CollectConsoleEntry;

        await session.SubscribeAsync(modules).ConfigureAwait(false);

        // Add data collectors for request and response bodies.
        // This enables network.getData to return response/request bodies.
        // Data collectors might not be implemented for specific data types, so create them
        // separately and ignore protocol errors.
        foreach (
            var dataType in new[]
            {
                WebDriverBiDi.Network.DataType.Request,
                WebDriverBiDi.Network.DataType.Response,
            }
        )
        {
            try
            {
                // Buffer size of 20 MB is equivalent to CDP
                await driver
                    .Network.AddDataCollectorAsync(
                        new WebDriverBiDi.Network.AddDataCollectorCommandParameters(
                            20_000_000,
                            dataType
                        )
                    )
                    .ConfigureAwait(false);
            }
            catch (WebDriverBiDi.WebDriverBiDiException)
            {
                // Ignore errors - data collectors might not be supported for all data types
            }
        }

        var browser = new BidiBrowser(session.Browser, options, loggerFactory, webSocketEndpoint)
        {
            Launcher = launcher,
            CloseCallback = closeCallback,
            CdpConnection = cdpConnection,
        };
        browser.InitializeAsync();

        // From here on frames receive console entries directly, so stop
        // collecting them to avoid delivering them twice.
        session.LogEntryAdded -= CollectConsoleEntry;

        WebDriverBiDi.Log.EntryAddedEventArgs[] replayEntries;
        lock (pendingConsoleEntries)
        {
            replayEntries = pendingConsoleEntries.ToArray();
        }

        if (options.DownloadBehavior != null)
        {
            try
            {
                await session
                    .Browser.SetDownloadBehaviorAsync(
                        options.DownloadBehavior,
                        [Core.UserContext.DEFAULT]
                    )
                    .ConfigureAwait(false);
            }
            catch
            {
                // Do not leak the browser when the download policy cannot be applied.
                await browser.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        if (replayEntries.Length > 0)
        {
            browser._pendingConsoleReplay = () =>
            {
                if (!browser.IsConnected)
                {
                    return;
                }

                foreach (var entry in replayEntries)
                {
                    session.ReplayLogEntry(entry);
                }
            };
        }

        return browser;
    }

    /// <summary>
    /// Replays the console entries collected while connecting. Call it once the caller of
    /// launch or connect has the browser, so it had a chance to add listeners.
    /// </summary>
    internal void ReplayPendingConsoleEntries()
    {
        var replay = Interlocked.Exchange(ref _pendingConsoleReplay, null);
        if (replay != null)
        {
            _ = Task.Run(replay);
        }
    }

    internal override bool IsNetworkEnabled() => _networkEnabled;

    internal override bool IsIssuesEnabled() => _issuesEnabled;

    private static WindowState MapFromClientWindowState(
        WebDriverBiDi.Browser.ClientWindowState state
    ) =>
        state switch
        {
            WebDriverBiDi.Browser.ClientWindowState.Normal => WindowState.Normal,
            WebDriverBiDi.Browser.ClientWindowState.Minimized => WindowState.Minimized,
            WebDriverBiDi.Browser.ClientWindowState.Maximized => WindowState.Maximized,
            WebDriverBiDi.Browser.ClientWindowState.Fullscreen => WindowState.Fullscreen,
            _ => WindowState.Normal,
        };

    private static WebDriverBiDi.Browser.ClientWindowState MapToClientWindowState(
        WindowState state
    ) =>
        state switch
        {
            WindowState.Normal => WebDriverBiDi.Browser.ClientWindowState.Normal,
            WindowState.Minimized => WebDriverBiDi.Browser.ClientWindowState.Minimized,
            WindowState.Maximized => WebDriverBiDi.Browser.ClientWindowState.Maximized,
            WindowState.Fullscreen => WebDriverBiDi.Browser.ClientWindowState.Fullscreen,
            _ => WebDriverBiDi.Browser.ClientWindowState.Normal,
        };

    private void InitializeAsync()
    {
        // Initializing existing contexts.
        foreach (var userContext in BrowserCore.UserContexts)
        {
            CreateBrowserContext(userContext);
        }

        // Subscribe to browserCore disconnected event
        BrowserCore.Disconnected += OnBrowserCoreDisconnected;

        // Subscribe to process exit event if we have a launcher
        if (Launcher?.Process != null)
        {
            Launcher.Process.Exited += OnProcessExited;
        }
    }

    private void OnBrowserCoreDisconnected(object sender, ClosedEventArgs e)
    {
        // A launched browser the caller disconnected from keeps running.
        if (!_isDisconnectRequested || Launcher == null)
        {
            _isClosed = true;
        }

        OnDisconnected();
    }

    private void OnProcessExited(object sender, EventArgs e)
    {
        BrowserCore.Dispose("Browser process exited.", true);
        _ = StopDriverAsync();
    }

    private async Task StopDriverAsync()
    {
        try
        {
            await Driver.StopAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.FailedToStopDriver(ex);
        }
    }

    private void Detach()
    {
        // Unsubscribe from browser core events
        BrowserCore.Disconnected -= OnBrowserCoreDisconnected;

        // Unsubscribe from process exit event
        if (Launcher?.Process != null)
        {
            Launcher.Process.Exited -= OnProcessExited;
        }

        foreach (var context in _browserContexts.Values)
        {
            context.TargetCreated -= OnTargetCreated;
            context.TargetChanged -= OnTargetChanged;
            context.TargetDestroyed -= OnTargetDestroyed;
        }
    }

    private BidiBrowserContext CreateBrowserContext(UserContext userContext)
    {
        var browserContext = BidiBrowserContext.From(
            this,
            userContext,
            new BidiBrowserContextOptions() { DefaultViewport = _options.DefaultViewport }
        );

        _browserContexts.TryAdd(userContext, browserContext);

        browserContext.TargetCreated += OnTargetCreated;
        browserContext.TargetChanged += OnTargetChanged;
        browserContext.TargetDestroyed += OnTargetDestroyed;

        return browserContext;
    }

    private void OnTargetCreated(object sender, TargetChangedArgs args) => OnTargetCreated(args);

    private void OnTargetChanged(object sender, TargetChangedArgs args) => OnTargetChanged(args);

    private void OnTargetDestroyed(object sender, TargetChangedArgs args) =>
        OnTargetDestroyed(args);
}

#endif
