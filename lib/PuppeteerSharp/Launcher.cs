using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;
using PuppeteerSharp.Transport;
using CdpConnection = PuppeteerSharp.Cdp.Connection;
#if !CDP_ONLY
using PuppeteerSharp.Bidi;
using WebDriverBiDi;
#endif

#if !CDP_ONLY
using WebSocketConnection = WebDriverBiDi.Protocol.WebSocketConnection;
#endif

namespace PuppeteerSharp
{
    /// <summary>
    /// Launcher controls the creation of processes or the connection remote ones.
    /// </summary>
    public class Launcher
    {
#if !CDP_ONLY
        // The BiDi driver wants a URL, also for the transports which are already connected.
        private const string BidiOverCdpUrl = "bidi-over-cdp://local";
        private const string CallerTransportUrl = "bidi://caller-transport";
#endif

        private readonly ILoggerFactory _loggerFactory;
        private bool _processLaunched;
        private SupportedBrowser _browser;

        /// <summary>
        /// Initializes a new instance of the <see cref="Launcher"/> class.
        /// </summary>
        /// <param name="loggerFactory">Logger factory.</param>
        public Launcher(ILoggerFactory loggerFactory = null) =>
            _loggerFactory = loggerFactory ?? new LoggerFactory();

        /// <summary>
        /// Gets the process, if any was created by this launcher.
        /// </summary>
        public LauncherBase Process { get; private set; }

        /// <summary>
        /// The method launches a browser instance with given arguments. The browser will be closed when the Browser is disposed.
        /// </summary>
        /// <param name="options">Options for launching the browser.</param>
        /// <returns>A connected browser.</returns>
        /// <remarks>
        /// See <a href="https://www.howtogeek.com/202825/what%E2%80%99s-the-difference-between-chromium-and-chrome/">this article</a>
        /// for a description of the differences between Chromium and Chrome.
        /// <a href="https://chromium.googlesource.com/chromium/src/+/lkgr/docs/chromium_browser_vs_google_chrome.md">This article</a> describes some differences for Linux users.
        /// </remarks>
        public Task<IBrowser> LaunchAsync(LaunchOptions options) =>
            ReturnThenReplayConsoleAsync(LaunchCoreAsync(options));

        /// <summary>
        /// Attaches Puppeteer to an existing process instance. Disposing the Browser disconnects from it. Call <see cref="IBrowser.CloseAsync"/> to close it.
        /// </summary>
        /// <param name="options">Options for connecting.</param>
        /// <returns>A connected browser.</returns>
        public Task<IBrowser> ConnectAsync(ConnectOptions options) =>
            ReturnThenReplayConsoleAsync(ConnectCoreAsync(options));

        /// <summary>
        /// Returns a path to a system-wide Chrome installation for the given release channel.
        /// </summary>
        /// <param name="browser">Browser to resolve. Only <see cref="SupportedBrowser.Chrome"/> is supported.</param>
        /// <param name="channel">Release channel to look for on the system.</param>
        /// <param name="validatePath">
        /// If <c>true</c> (default), throws when no candidate exists.
        /// If <c>false</c>, returns the first resolved candidate even when the file is missing.
        /// </param>
        /// <param name="platform">
        /// Platform whose known install locations should be used.
        /// Defaults to the current platform.
        /// </param>
        /// <returns>The first existing candidate, or the first resolved path when <paramref name="validatePath"/> is <c>false</c>.</returns>
        internal static string ComputeSystemExecutablePath(
            SupportedBrowser browser,
            ChromeReleaseChannel channel,
            bool validatePath = true,
            Platform? platform = null
        )
        {
            if (browser != SupportedBrowser.Chrome)
            {
                throw new PuppeteerException(
                    $"System browser detection is not supported for {browser} yet."
                );
            }

            var paths = Chrome.ResolveSystemExecutablePaths(
                platform ?? BrowserFetcher.GetCurrentPlatform(),
                channel
            );

            foreach (var path in paths)
            {
                if (File.Exists(path))
                {
                    return path;
                }
            }

            if (!validatePath)
            {
                return paths[0];
            }

            throw new PuppeteerException(
                $"Could not find Google Chrome executable for channel '{channel}' at:\n - {string.Join("\n - ", paths)}"
            );
        }

        internal static string GetWSEndpointURL(string browserURL)
        {
            var uri = new Uri(browserURL);
            return new UriBuilder(uri)
            {
                Path = uri.AbsolutePath.TrimEnd('/') + "/json/version",
                Fragment = null,
            }.Uri.ToString();
        }

        /// <summary>
        /// Creates the process that will run the browser. Mirrors upstream's <c>computeLaunchArguments</c>
        /// seam, which tests override to avoid starting a real browser.
        /// </summary>
        /// <param name="executable">Browser executable path.</param>
        /// <param name="options">Launch options.</param>
        /// <returns>The browser process.</returns>
        internal virtual LauncherBase CreateProcess(string executable, LaunchOptions options) =>
            options.Browser switch
            {
                SupportedBrowser.Chrome
                or SupportedBrowser.Chromium
                or SupportedBrowser.ChromeHeadlessShell => new ChromeLauncher(executable, options),
                SupportedBrowser.Firefox => new FirefoxLauncher(executable, options),
                _ => throw new ArgumentException("Invalid browser"),
            };

        internal virtual Task StartProcessAsync(LauncherBase process) => process.StartAsync();

        internal virtual Task<CdpConnection> CreateCdpSocketConnectionAsync(
            LauncherBase process,
            LaunchOptions options
        ) => CdpConnection.Create(process.EndPoint, options, _loggerFactory);

#if !CDP_ONLY
        internal virtual async Task<IBrowser> CreateBiDiOverCdpBrowserAsync(
            LauncherBase process,
            CdpConnection cdpConnection,
            LaunchOptions options
        )
        {
            var bidiOverCdpTransport = await BidiOverCdpTransport
                .CreateAsync(cdpConnection, _loggerFactory)
                .ConfigureAwait(false);
#pragma warning disable CA2000 // The driver is owned by the returned browser.
            var driver = await CreateBidiDriverAsync(bidiOverCdpTransport, BidiOverCdpUrl, options)
                .ConfigureAwait(false);
#pragma warning restore CA2000
            return await CreateBidiBrowserAsync(
                    driver,
                    process,
                    options,
                    bidiOverCdpTransport.CdpConnection
                )
                .ConfigureAwait(false);
        }
#endif

        // Upstream replays the console entries collected while connecting in a `setTimeout(..., 0)`,
        // which runs after the caller's continuation. .NET has no such guarantee for work queued
        // before the returned task completes, so this completes the task first: SetResult runs the
        // caller's `await` continuation inline, or posts it to the caller's SynchronizationContext.
        // The order only holds for a caller that is already awaiting the task, on the default
        // TaskScheduler or a SynchronizationContext. As upstream, a task that is awaited later can
        // miss the replay. Nothing is replayed if that context stopped running its queue.
        private static Task<IBrowser> ReturnThenReplayConsoleAsync(Task<IBrowser> browserTask)
        {
#if CDP_ONLY
            return browserTask;
#else
            var context = SynchronizationContext.Current;

            // Without RunContinuationsAsynchronously on purpose, see above.
            var result = new TaskCompletionSource<IBrowser>();
            _ = CompleteAsync();
            return result.Task;

            async Task CompleteAsync()
            {
                IBrowser browser;
                try
                {
                    browser = await browserTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    result.SetCanceled();
                    return;
                }
                catch (Exception ex)
                {
                    result.SetException(ex);
                    return;
                }

                result.SetResult(browser);

                if (browser is BidiBrowser bidiBrowser)
                {
                    if (context == null)
                    {
                        bidiBrowser.ReplayPendingConsoleEntries();
                    }
                    else
                    {
                        context.Post(_ => bidiBrowser.ReplayPendingConsoleEntries(), null);
                    }
                }
            }
#endif
        }

        private static void ThrowIfBrowserAlreadyRunning(
            Exception ex,
            string userDataDir,
            bool wasProfileLocked,
            LauncherBase process
        )
        {
            if (!IsBrowserAlreadyRunning(ex, userDataDir, wasProfileLocked, process))
            {
                return;
            }

            // The browser reports the same ProcessSingleton failure whether another
            // instance holds the lock or it simply cannot write to the profile
            // directory, so check for the latter before blaming a running browser.
            if (!IsWritableDirectory(userDataDir))
            {
                throw new ProcessException(
                    $"The browser cannot write to {userDataDir}. Make the UserDataDir writable or use a different one.",
                    ex
                );
            }

            throw new ProcessException(
                $"The browser is already running for {userDataDir}. Use a different UserDataDir or stop the running browser first.",
                ex
            );
        }

        private static bool IsBrowserAlreadyRunning(
            Exception ex,
            string userDataDir,
            bool wasProfileLocked,
            LauncherBase process
        )
        {
            // Prefer recent stderr logs (available even under Pipe=true) over the
            // exception text, matching upstream browserProcess.getRecentLogs().
            var logs = process?.GetRecentLogs() ?? string.Empty;
            var message = string.IsNullOrEmpty(logs) ? ex.ToString() : logs + "\n" + ex;
            if (
                message.Contains(
                    "Failed to create a ProcessSingleton for your profile directory",
                    StringComparison.Ordinal
                )
            )
            {
                return true;
            }

            // On Windows we will not get logs due to the singleton process
            // handover. See
            // https://source.chromium.org/chromium/chromium/src/+/main:chrome/browser/process_singleton_win.cc;l=46;drc=fc7952f0422b5073515a205a04ec9c3a1ae81658
            // The launched browser creates the same lock file, so the lock belongs to
            // another browser only if it was there before the launch or if it is
            // still there after the launched browser has exited.
            return IsProfileLocked(userDataDir) && (wasProfileLocked || process.HasExited);
        }

        // On Windows, a running browser keeps this file in its profile directory.
        private static bool IsProfileLocked(string userDataDir) =>
            userDataDir != null
            && RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            && File.Exists(Path.Combine(userDataDir, "lockfile"));

        private static bool IsWritableDirectory(string directory)
        {
            if (!Directory.Exists(directory))
            {
                return true;
            }

            try
            {
                var testPath = Path.Combine(directory, $".puppeteer-write-test-{Guid.NewGuid():N}");
                File.WriteAllText(testPath, string.Empty);
                File.Delete(testPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsMissingXServer(Exception ex, LauncherBase process)
        {
            var logs = process?.GetRecentLogs() ?? string.Empty;
            var message = string.IsNullOrEmpty(logs) ? ex.ToString() : logs + "\n" + ex;
            return message.Contains("Missing X server", StringComparison.Ordinal);
        }

#if !CDP_ONLY
        private static async Task<BidiConnection> CreateBidiDriverAsync(
            IConnectionTransport transport,
            string connectionString,
            IConnectionOptions options
        )
        {
            PuppeteerConnection puppeteerConnection = null;
            BidiConnection driver = null;
            try
            {
#pragma warning disable CA2000 // Ownership is transferred to the driver
                puppeteerConnection = new PuppeteerConnection(transport);
#pragma warning restore CA2000
                driver = BidiConnection.Create(
                    TimeSpan.FromMilliseconds(options.ProtocolTimeout),
                    puppeteerConnection
                );
                await driver.StartAsync(connectionString).ConfigureAwait(false);
                return driver;
            }
            catch
            {
                if (driver != null)
                {
                    await driver.StopAsync().ConfigureAwait(false);
                }
                else if (puppeteerConnection != null)
                {
                    await puppeteerConnection.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    transport.Dispose();
                }

                throw;
            }
        }

        private static async Task<BidiConnection> CreateBidiDriverAsync(
            string browserWSEndpoint,
            IConnectionOptions options
        )
        {
            var transportFactory = options.TransportFactory;
            using var handshakeCts = new CancellationTokenSource();

            // The driver's own connection knows nothing about the WebSocket options. As upstream, the
            // pure BiDi attempt has to connect the same way as BiDi over CDP does.
            var needsOwnTransport =
                options.WebSocketFactory != null
                || options.WsOptions != null
                || ConnectionOptionsHelper.GetEffectiveHeaders(options) != null;

            if (transportFactory == null && needsOwnTransport)
            {
                transportFactory = WebSocketTransport.DefaultTransportFactory;

                // Keep the 10 seconds limit that the driver's own connection puts on the handshake.
                if (options.WsOptions?.HandshakeTimeout == null)
                {
                    handshakeCts.CancelAfter(TimeSpan.FromSeconds(10));
                }
            }

            if (transportFactory != null)
            {
                var transport = await transportFactory(
                        new Uri(browserWSEndpoint),
                        options,
                        handshakeCts.Token
                    )
                    .ConfigureAwait(false);
                return await CreateBidiDriverAsync(transport, browserWSEndpoint, options)
                    .ConfigureAwait(false);
            }

#pragma warning disable CA2000 // Ownership is transferred to the driver
            var defaultDriver = BidiConnection.Create(
                TimeSpan.FromMilliseconds(options.ProtocolTimeout),
                new WebSocketConnection()
            );
#pragma warning restore CA2000
            await defaultDriver.StartAsync(browserWSEndpoint).ConfigureAwait(false);
            return defaultDriver;
        }

        // Returns false when the endpoint answers, but not as a WebDriver BiDi one, which is
        // the case of a CDP endpoint.
        private static async Task<bool> SupportsPureBidiAsync(BidiConnection driver)
        {
            var notBidi = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            // A CDP error response is not in BiDi format, so the driver can't match it with the command.
            var observer = driver.OnUnknownMessageReceived.AddObserver(e =>
            {
                if (IsCdpResponse(e.Message))
                {
                    notBidi.TrySetResult(true);
                }
            });

            try
            {
                var status = driver.Session.StatusAsync();
                if (await Task.WhenAny(status, notBidi.Task).ConfigureAwait(false) != status)
                {
                    // Nothing is going to complete the command; its fault is of no interest.
                    _ = status.ContinueWith(
                        t => _ = t.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
                    return false;
                }

                await status.ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
                when (ex is WebDriverBiDiErrorResponseException or WebDriverBiDiTimeoutException)
            {
                return false;
            }
            finally
            {
                observer.Unobserve();
            }
        }

        private static bool IsCdpResponse(string message)
        {
            using var document = JsonDocument.Parse(message);
            return document.RootElement.TryGetProperty("id", out _)
                && !document.RootElement.TryGetProperty("type", out _);
        }

        private async Task<IBrowser> ConnectBidiAsync(
            string browserWSEndpoint,
            IConnectionTransport connectionTransport,
            ConnectOptions options
        )
        {
            BidiConnection driver = null;
            CallerOwnedTransport callerTransport = null;
            try
            {
                // Try pure BiDi first.
                if (connectionTransport == null)
                {
                    driver = await CreateBidiDriverAsync(browserWSEndpoint, options)
                        .ConfigureAwait(false);
                }
                else
                {
#pragma warning disable CA2000 // The driver owns the transport, and the returned browser owns the driver.
                    callerTransport = new CallerOwnedTransport(connectionTransport);
                    driver = await CreateBidiDriverAsync(
                            callerTransport,
                            CallerTransportUrl,
                            options
                        )
                        .ConfigureAwait(false);
#pragma warning restore CA2000
                }

                if (await SupportsPureBidiAsync(driver).ConfigureAwait(false))
                {
                    var browser = await BidiBrowser
                        .CreateAsync(driver, options, _loggerFactory, null, null, browserWSEndpoint)
                        .ConfigureAwait(false);
                    callerTransport?.Adopt();
                    return browser;
                }

                await driver.StopAsync().ConfigureAwait(false);
                driver = null;
            }
            catch (Exception ex)
            {
                if (driver != null)
                {
                    await driver.StopAsync().ConfigureAwait(false);
                }

                throw new ProcessException("Failed to create connection", ex);
            }

            return await ConnectBidiOverCdpAsync(browserWSEndpoint, connectionTransport, options)
                .ConfigureAwait(false);
        }

        private async Task<IBrowser> ConnectBidiOverCdpAsync(
            string browserWSEndpoint,
            IConnectionTransport connectionTransport,
            ConnectOptions options
        )
        {
            CdpConnection cdpConnection = null;
            BidiConnection driver = null;
            var transportOwnsConnection = false;
            try
            {
                cdpConnection = await CreateCdpConnectionAsync(
                        browserWSEndpoint,
                        connectionTransport,
                        options
                    )
                    .ConfigureAwait(false);

                var version = await cdpConnection
                    .SendAsync<BrowserGetVersionResponse>("Browser.getVersion")
                    .ConfigureAwait(false);

                if (version.Product.Contains("Firefox", StringComparison.OrdinalIgnoreCase))
                {
                    throw new PuppeteerException("Firefox is not supported in BiDi over CDP mode.");
                }

                // The transport takes ownership of the connection, and disposes it after it has
                // closed the mapper tab, also when creating the transport or the driver fails.
                transportOwnsConnection = true;
                var transport = await BidiOverCdpTransport
                    .CreateAsync(cdpConnection, _loggerFactory)
                    .ConfigureAwait(false);
#pragma warning disable CA2000 // The driver is owned by the returned browser.
                driver = await CreateBidiDriverAsync(transport, BidiOverCdpUrl, options)
                    .ConfigureAwait(false);
#pragma warning restore CA2000

                // In case of BiDi over CDP, we need to close browser via CDP.
                async Task CloseCallback()
                {
                    try
                    {
                        await cdpConnection.SendAsync("Browser.close").ConfigureAwait(false);
                    }
                    catch (PuppeteerException ex)
                    {
                        _loggerFactory
                            ?.CreateLogger<Launcher>()
                            .FailedToSendBrowserCloseCommand(ex);
                    }
                }

                var browser = await BidiBrowser
                    .CreateAsync(
                        driver,
                        options,
                        _loggerFactory,
                        null,
                        CloseCallback,
                        browserWSEndpoint,
                        cdpConnection
                    )
                    .ConfigureAwait(false);
                (cdpConnection.Transport as CallerOwnedTransport)?.Adopt();
                return browser;
            }
            catch (Exception ex)
            {
                if (driver != null)
                {
                    await driver.StopAsync().ConfigureAwait(false);
                }
                else if (!transportOwnsConnection)
                {
                    cdpConnection?.Dispose();
                }

                throw new ProcessException("Failed to create connection", ex);
            }
        }
#endif

        private async Task<IBrowser> ConnectCdpAsync(
            string browserWSEndpoint,
            IConnectionTransport connectionTransport,
            ConnectOptions options
        )
        {
            CdpConnection connection = null;
            try
            {
                connection = await CreateCdpConnectionAsync(
                        browserWSEndpoint,
                        connectionTransport,
                        options
                    )
                    .ConfigureAwait(false);

                var version = await connection
                    .SendAsync<BrowserGetVersionResponse>("Browser.getVersion")
                    .ConfigureAwait(false);

                var browser = version
                    .Product.ToLower(CultureInfo.CurrentCulture)
                    .Contains("firefox")
                    ? SupportedBrowser.Firefox
                    : SupportedBrowser.Chromium;

                var response = await connection
                    .SendAsync<GetBrowserContextsResponse>("Target.getBrowserContexts")
                    .ConfigureAwait(false);
                var cdpBrowser = await CdpBrowser
                    .CreateAsync(
                        browser,
                        connection,
                        response.BrowserContextIds,
                        options.AcceptInsecureCerts,
                        options.DefaultViewport,
                        null,
                        closeCallback: null,
                        options.TargetFilter,
                        options.IsPageTarget,
                        options.InitAction,
                        options.HandleDevToolsAsPage,
                        options.NetworkEnabled,
                        options.IssuesEnabled,
                        options.BlockList,
                        options.Allowlist,
                        options.DownloadBehavior
                    )
                    .ConfigureAwait(false);
                (connection.Transport as CallerOwnedTransport)?.Adopt();
                return cdpBrowser;
            }
            catch (Exception ex)
            {
                connection?.Dispose();
                throw new ProcessException("Failed to create connection", ex);
            }
        }

        private async Task<CdpConnection> CreateCdpConnectionAsync(
            string browserWSEndpoint,
            IConnectionTransport connectionTransport,
            ConnectOptions options
        )
        {
            if (connectionTransport == null)
            {
                return await CdpConnection
                    .Create(browserWSEndpoint, options, _loggerFactory)
                    .ConfigureAwait(false);
            }

#pragma warning disable CA2000 // Ownership is transferred to the connection
            return CdpConnection.CreateFromTransport(
                new CallerOwnedTransport(connectionTransport),
                options,
                _loggerFactory,
                browserWSEndpoint
            );
#pragma warning restore CA2000
        }

        private async Task<string> GetWSEndpointAsync(
            string browserURL,
            Dictionary<string, string> headers
        )
        {
            try
            {
                if (
                    Uri.TryCreate(
                        GetWSEndpointURL(browserURL),
                        UriKind.Absolute,
                        out var endpointURL
                    )
                )
                {
                    string data;
                    using (var client = new HttpClient())
                    {
                        using var request = new HttpRequestMessage(HttpMethod.Get, endpointURL);
                        if (headers != null)
                        {
                            foreach (var header in headers)
                            {
                                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                            }
                        }

                        using var response = await client.SendAsync(request).ConfigureAwait(false);
                        response.EnsureSuccessStatusCode();
                        data = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }

                    return JsonHelper
                        .Deserialize<WSEndpointResponse>(
                            data,
                            JsonHelper.DefaultJsonSerializerSettings.Value
                        )
                        .WebSocketDebuggerUrl;
                }

                throw new PuppeteerException($"Invalid URL {browserURL}");
            }
            catch (Exception ex)
            {
                throw new ProcessException(
                    $"Failed to fetch browser webSocket url from {browserURL}.",
                    ex
                );
            }
        }

#if !CDP_ONLY
        private async Task<IBrowser> CreateBidiBrowserAsync(
            BidiConnection driver,
            LauncherBase process,
            LaunchOptions options,
            CdpConnection cdpConnection = null
        )
        {
            async Task CloseCallback()
            {
                try
                {
                    var closeTimeout = TimeSpan.FromMilliseconds(5000);
                    await process.EnsureExitAsync(closeTimeout).ConfigureAwait(false);
                }
                catch
                {
                    await process.KillAsync().ConfigureAwait(false);
                }

                process.ClosePipes();
            }

            // Upstream's wsEndpoint() is the URL of the BiDi connection. Over CDP that is the URL of
            // the CDP connection, which is empty for a pipe. Firefox serves BiDi on /session.
            var webSocketEndpoint = cdpConnection?.Url ?? process.EndPoint + "/session";

            return await BidiBrowser
                .CreateAsync(
                    driver,
                    options,
                    _loggerFactory,
                    process,
                    CloseCallback,
                    webSocketEndpoint,
                    cdpConnection
                )
                .ConfigureAwait(false);
        }
#endif

        [SuppressMessage(
            "Microsoft.Reliability",
            "CA2000:Dispose objects before losing scope",
            Justification = "The caller is responsible for disposing the returned object."
        )]
        private async Task<IBrowser> LaunchCoreAsync(LaunchOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            EnsureSingleLaunchOrConnect();
            _browser = options.Browser;

            if (options.Browser == SupportedBrowser.Firefox)
            {
                if (options.Pipe)
                {
                    // Upstream reports the debugging port before it rejects the pipe.
                    if (options.DebuggingPort != null)
                    {
                        throw new PuppeteerException(
                            "Browser should be launched with either pipe or debugging port - not both."
                        );
                    }

                    throw new ArgumentException("Pipe transport is not supported for Firefox.");
                }

                options.Protocol = ProtocolType.WebdriverBiDi;
            }

            UrlRestrictionsValidator.AssertSupportedUrlRestrictions(
                options.Protocol,
                options.BlockList,
                options.Allowlist
            );

            if (options.Protocol == ProtocolType.WebdriverBiDi && options.TargetFilter != null)
            {
                throw new NotSupportedException(
                    "targetFilter is not supported with the WebDriver BiDi protocol"
                );
            }

            var executable = options.ExecutablePath;
            if (executable == null)
            {
                var buildId = options.Browser switch
                {
                    SupportedBrowser.Firefox => await Firefox
                        .GetDefaultBuildIdAsync()
                        .ConfigureAwait(false),
                    SupportedBrowser.Chrome or SupportedBrowser.ChromeHeadlessShell =>
                        Chrome.DefaultBuildId,
                    SupportedBrowser.Chromium => await Chromium
                        .ResolveBuildIdAsync(BrowserFetcher.GetCurrentPlatform())
                        .ConfigureAwait(false),
                    _ => throw new ArgumentException("Invalid browser"),
                };
                executable = GetExecutablePath(options, buildId);
            }

            Process = CreateProcess(executable, options);
            Process.Logger = _loggerFactory.CreateLogger<LauncherBase>();

            // LaunchOptions.Pipe is rejected above, this is the pipe argument passed by the user.
            if (Process is FirefoxLauncher { UsePipe: true })
            {
                // Nothing was started. This ends the process, which cleans up the profile once.
                await Process.KillAsync().ConfigureAwait(false);
                await Process.WaitForExitAsync((TimeSpan?)null).ConfigureAwait(false);
                throw new PuppeteerException(
                    "Pipe connections are not supported with Firefox and WebDriver BiDi"
                );
            }

            // As upstream, look for the lock before the launch: the launched browser takes it too.
            var wasProfileLocked = IsProfileLocked(Process.UserDataDir);

            try
            {
                // Chrome doesn't have native BiDi; it only outputs a CDP endpoint.
                // Firefox outputs a native BiDi endpoint.
                if (options.Protocol == ProtocolType.WebdriverBiDi && Process is FirefoxLauncher)
                {
                    Process.StateManager.LineOutputExpression =
                        "^WebDriver BiDi listening on (ws:\\/\\/.*)$";
                }

                await StartProcessAsync(Process).ConfigureAwait(false);

                CdpConnection connection = null;
                IBrowser browser = null;

                try
                {
                    if (Process is FirefoxLauncher)
                    {
#if !CDP_ONLY
                        // Firefox has native BiDi support
                        var driver = await CreateBidiDriverAsync(
                                Process.EndPoint + "/session",
                                options
                            )
                            .ConfigureAwait(false);

                        browser = await CreateBidiBrowserAsync(driver, Process, options)
                            .ConfigureAwait(false);
#else
                        throw new ArgumentException("Invalid browser. Only CDP is supported");
#endif
                    }
                    else
                    {
                        if (Process.UsePipe && Process is ChromeLauncher chromeLauncher)
                        {
                            chromeLauncher.InitializePipeTransport();
                            connection = CdpConnection.CreateFromTransport(
                                chromeLauncher.PipeTransport,
                                options,
                                _loggerFactory
                            );
                        }
                        else
                        {
                            connection = await CreateCdpSocketConnectionAsync(Process, options)
                                .ConfigureAwait(false);
                        }

                        if (options.Protocol == ProtocolType.WebdriverBiDi)
                        {
#if !CDP_ONLY
                            // Chrome: bridge BiDi over CDP using the chromium-bidi mapper
                            browser = await CreateBiDiOverCdpBrowserAsync(
                                    Process,
                                    connection,
                                    options
                                )
                                .ConfigureAwait(false);
#else
                            throw new ArgumentException("Invalid browser. Only CDP is supported");
#endif
                        }
                        else
                        {
                            var cdpProcess = Process;
                            Func<Task> cdpCloseCallback = async () =>
                            {
                                try
                                {
                                    var closeTimeout = TimeSpan.FromMilliseconds(5000);
                                    await cdpProcess
                                        .EnsureExitAsync(closeTimeout)
                                        .ConfigureAwait(false);
                                }
                                catch
                                {
                                    await cdpProcess.KillAsync().ConfigureAwait(false);
                                }

                                cdpProcess.ClosePipes();
                            };

                            browser = await CdpBrowser
                                .CreateAsync(
                                    options.Browser,
                                    connection,
                                    [],
                                    options.AcceptInsecureCerts,
                                    options.DefaultViewport,
                                    Process,
                                    cdpCloseCallback,
                                    options.TargetFilter,
                                    options.IsPageTarget,
                                    handleDevToolsAsPage: options.HandleDevToolsAsPage,
                                    networkEnabled: options.NetworkEnabled,
                                    issuesEnabled: options.IssuesEnabled,
                                    blockList: options.BlockList,
                                    allowList: options.Allowlist,
                                    downloadBehavior: options.DownloadBehavior
                                )
                                .ConfigureAwait(false);
                        }
                    }

                    if (options.EnableExtensions is { Paths: { } extensionPaths })
                    {
                        var extensionsEnabledInIncognito = options.ExtensionsEnabledInIncognito
                            ?? [];
                        try
                        {
                            await Task.WhenAll(
                                    extensionPaths.Select(path =>
                                        browser.InstallExtensionAsync(
                                            path,
                                            new ExtensionInstallOptions
                                            {
                                                EnabledInIncognito =
                                                    extensionsEnabledInIncognito.Contains(path),
                                            }
                                        )
                                    )
                                )
                                .ConfigureAwait(false);
                        }
                        catch
                        {
                            await browser.CloseAsync().ConfigureAwait(false);
                            throw;
                        }
                    }

                    if (options.WaitForInitialPage)
                    {
                        try
                        {
                            await browser
                                .WaitForTargetAsync(
                                    t => t.Type == TargetType.Page,
                                    new WaitForOptions(options.Timeout)
                                )
                                .ConfigureAwait(false);
                        }
                        catch (TimeoutException ex)
                        {
                            // A browser that stopped answering must not delay the error. The
                            // process is killed below if the close did not finish.
                            await Task.WhenAny(browser.CloseAsync(), Task.Delay(5000))
                                .ConfigureAwait(false);
                            throw new ProcessTimeoutException(ex.Message, ex);
                        }
                    }

                    return browser;
                }
                catch (ProcessTimeoutException)
                {
                    connection?.Dispose();
                    browser?.Dispose();
                    throw;
                }
                catch (Exception ex)
                {
                    connection?.Dispose();
                    browser?.Dispose();

                    var userDataDir = Process.UserDataDir;
                    if (userDataDir != null)
                    {
                        // Pipe mode does not wait on the DevTools endpoint, so stderr
                        // ProcessSingleton lines can arrive slightly after the connection
                        // failure. Wait briefly for the process to exit / flush logs.
                        await Task.WhenAny(Process.ExitCompletionSource.Task, Task.Delay(500))
                            .ConfigureAwait(false);
                        ThrowIfBrowserAlreadyRunning(ex, userDataDir, wasProfileLocked, Process);
                    }

                    throw new ProcessException("Failed to create connection", ex);
                }
            }
            catch (Exception ex)
            {
                await Process.KillAsync().ConfigureAwait(false);
                Process.ClosePipes();
                await Process.CleanTempUserDataDirAsync().ConfigureAwait(false);

                // As upstream, a missing executable is not reported as a profile already in use.
                var userDataDir = Process.UserDataDir;
                if (userDataDir != null && File.Exists(executable))
                {
                    ThrowIfBrowserAlreadyRunning(ex, userDataDir, wasProfileLocked, Process);
                }

                if (IsMissingXServer(ex, Process) && options.HeadlessMode == HeadlessMode.False)
                {
                    throw new ProcessException(
                        "Missing X server to start the headful browser. Either set Headless to true or use xvfb-run to run your Puppeteer script.",
                        ex
                    );
                }

                throw;
            }
        }

        private async Task<IBrowser> ConnectCoreAsync(ConnectOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            EnsureSingleLaunchOrConnect();

            UrlRestrictionsValidator.AssertSupportedUrlRestrictions(
                options.Protocol,
                options.BlockList,
                options.Allowlist
            );

            if (options.Protocol == ProtocolType.WebdriverBiDi && options.TargetFilter != null)
            {
                throw new NotSupportedException(
                    "targetFilter is not supported with the WebDriver BiDi protocol"
                );
            }

            var endpointCount =
                (string.IsNullOrEmpty(options.BrowserWSEndpoint) ? 0 : 1)
                + (string.IsNullOrEmpty(options.BrowserURL) ? 0 : 1)
                + (options.Transport == null ? 0 : 1)
                + (options.Channel.HasValue ? 1 : 0);

            if (endpointCount != 1)
            {
                throw new PuppeteerException(
                    "Exactly one of browserWSEndpoint, browserURL, transport or channel must be passed to puppeteer.connect"
                );
            }

            // As upstream, the endpoint of a transport of the caller is empty.
            var browserWSEndpoint = string.Empty;
            var connectionTransport = options.Transport;

            if (options.Channel.HasValue)
            {
                (connectionTransport, browserWSEndpoint) = await GetChannelTransportAsync(options)
                    .ConfigureAwait(false);
            }
            else if (!string.IsNullOrEmpty(options.BrowserURL))
            {
                browserWSEndpoint = await GetWSEndpointAsync(
                        options.BrowserURL,
                        ConnectionOptionsHelper.GetEffectiveHeaders(options)
                    )
                    .ConfigureAwait(false);
            }
            else if (options.Transport == null)
            {
                browserWSEndpoint = options.BrowserWSEndpoint;
            }

            try
            {
                if (options.Protocol == ProtocolType.WebdriverBiDi)
                {
#if !CDP_ONLY
                    return await ConnectBidiAsync(browserWSEndpoint, connectionTransport, options)
                        .ConfigureAwait(false);
#else
                    throw new ArgumentException("Invalid browser. Only CDP is supported");
#endif
                }

                return await ConnectCdpAsync(browserWSEndpoint, connectionTransport, options)
                    .ConfigureAwait(false);
            }
            catch when (options.Channel.HasValue)
            {
                // The connect opened this transport, so a failed connect closes it.
                connectionTransport.Dispose();
                throw;
            }
        }

        // The `channel` branch of upstream's getConnectionTransport.
        private async Task<(
            IConnectionTransport ConnectionTransport,
            string EndpointUrl
        )> GetChannelTransportAsync(ConnectOptions options)
        {
            var channel = options.Channel.Value;
            var channelName = channel switch
            {
                ChromeReleaseChannel.Stable => "chrome",
                ChromeReleaseChannel.Beta => "chrome-beta",
                ChromeReleaseChannel.Canary => "chrome-canary",
                ChromeReleaseChannel.Dev => "chrome-dev",
                _ => throw new PuppeteerException($"{channel} is not supported"),
            };
            var platform = BrowserFetcher.GetCurrentPlatform();
            if (platform == Platform.Unknown)
            {
                throw new PuppeteerException("Could not detect required browser platform");
            }

            var portPath = Path.Combine(
                Chrome.ResolveDefaultUserDataDir(platform, channel),
                "DevToolsActivePort"
            );

            try
            {
                var fileContent = await options.ReadFile(portPath).ConfigureAwait(false);
                var lines = fileContent
                    .Split('\n')
                    .Select(line => line.Trim())
                    .Where(line => line.Length > 0)
                    .ToArray();

                if (lines.Length < 2)
                {
                    throw new PuppeteerException(
                        $"Invalid DevToolsActivePort '{fileContent}' found"
                    );
                }

                // Upstream uses parseInt, which ignores what follows the leading digits.
                var digits = Regex.Match(lines[0], @"^\+?[0-9]+").Value;
                if (
                    !int.TryParse(
                        digits,
                        NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture,
                        out var port
                    )
                    || port <= 0
                    || port > 65535
                )
                {
                    throw new PuppeteerException($"Invalid port '{lines[0]}' found");
                }

                var browserWSEndpoint = $"ws://localhost:{port}{lines[1]}";
                var transportFactory = options.TransportFactory
                    ?? WebSocketTransport.DefaultTransportFactory;
                var connectionTransport = await transportFactory(
                        new Uri(browserWSEndpoint),
                        options,
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);

                return (connectionTransport, browserWSEndpoint);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new ProcessException(
                    $"Could not read DevToolsActivePort for {channelName} at {portPath}: permission denied",
                    ex
                );
            }
            catch (Exception ex)
            {
                throw new ProcessException(
                    $"Could not find DevToolsActivePort for {channelName} at {portPath}",
                    ex
                );
            }
        }

        private void EnsureSingleLaunchOrConnect()
        {
            if (_processLaunched)
            {
                throw new InvalidOperationException(
                    "Unable to create or connect to another process"
                );
            }

            _processLaunched = true;
        }

        private string ResolveExecutablePath(HeadlessMode headlessMode, string buildId)
        {
            var executablePath = Environment.GetEnvironmentVariable("PUPPETEER_EXECUTABLE_PATH");

            if (!string.IsNullOrEmpty(executablePath))
            {
                if (!File.Exists(executablePath))
                {
                    throw new FileNotFoundException(
                        "Tried to use PUPPETEER_EXECUTABLE_PATH env variable to launch browser but did not find any executable",
                        executablePath
                    );
                }

                return executablePath;
            }

            return new InstalledBrowser(
                new Cache(),
                headlessMode == HeadlessMode.Shell && _browser == SupportedBrowser.Chrome
                    ? SupportedBrowser.ChromeHeadlessShell
                    : _browser,
                buildId,
                BrowserFetcher.GetCurrentPlatform()
            ).GetExecutablePath();
        }

        private string GetExecutablePath(LaunchOptions options, string buildId)
        {
            if (options.Channel.HasValue)
            {
                return ComputeSystemExecutablePath(_browser, options.Channel.Value);
            }

            return ResolveExecutablePath(options.HeadlessMode, buildId);
        }
    }
}
