using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace PuppeteerSharp
{
    /// <summary>
    /// Provides methods to interact with a browser.
    /// </summary>
    /// <example>
    /// An example of using a <see cref="IBrowser"/> to create a <see cref="IPage"/>:
    /// <code>
    /// <![CDATA[
    /// var browser = await Puppeteer.LaunchAsync(new LaunchOptions());
    /// var page = await browser.NewPageAsync();
    /// await page.GoToAsync("https://example.com");
    /// await browser.CloseAsync();
    /// ]]>
    /// </code>
    /// An example of disconnecting from and reconnecting to a <see cref="Browser"/>:
    /// <code>
    /// <![CDATA[
    /// var browser = await Puppeteer.LaunchAsync(new LaunchOptions());
    /// var browserWSEndpoint = browser.WebSocketEndpoint;
    /// browser.Disconnect();
    /// var browser2 = await Puppeteer.ConnectAsync(new ConnectOptions { BrowserWSEndpoint = browserWSEndpoint });
    /// await browser2.CloseAsync();
    /// ]]>
    /// </code>
    /// </example>
    public interface IBrowser : IDisposable, IAsyncDisposable
    {
        /// <summary>
        /// Raised when the <see cref="IBrowser"/> gets closed.
        /// </summary>
        event EventHandler Closed;

        /// <summary>
        /// Raised when JavaScript within any page or worker in the browser calls one of the console API methods, e.g. <c>console.log</c> or <c>console.dir</c>.
        /// Only messages from pages and workers that PuppeteerSharp has attached to are delivered, e.g. via <c>PageAsync()</c> or <c>PagesAsync()</c>. <c>Targets()</c> only lists targets and does not attach to them.
        /// Service and shared workers are not attached automatically: their messages are only delivered after <c>WorkerAsync()</c> has been called for their target.
        /// With WebDriver BiDi, service and shared worker console messages are not reported.
        /// </summary>
        event EventHandler<ConsoleEventArgs> Console;

        /// <summary>
        /// Raised when puppeteer gets disconnected from the Chromium instance. This might happen because one of the following
        /// - Chromium is closed or crashed
        /// - <see cref="Disconnect"/> method was called
        /// </summary>
        event EventHandler Disconnected;

        /// <summary>
        /// Raised when the URL or the <see cref="ITarget.Subtype"/> of a target changes
        /// </summary>
        event EventHandler<TargetChangedArgs> TargetChanged;

        /// <summary>
        /// Raised when a target is created, for example when a new page is opened by <c>window.open</c> <see href="https://developer.mozilla.org/en-US/docs/Web/API/Window/open"/> or <see cref="NewPageAsync"/>.
        /// </summary>
        /// <remarks>
        /// With CDP, this event is also emitted for <c>"tab"</c> targets and for targets with a <see cref="ITarget.Subtype"/>, such as prerendered pages.
        /// </remarks>
        event EventHandler<TargetChangedArgs> TargetCreated;

        /// <summary>
        /// Raised when a target is destroyed, for example when a page is closed
        /// </summary>
        event EventHandler<TargetChangedArgs> TargetDestroyed;

        /// <summary>
        /// Raised when a target is discovered
        /// </summary>
        public event EventHandler<TargetChangedArgs> TargetDiscovered;

        /// <summary>
        /// Raised when a request issued by any page in the browser is served from the memory cache.
        /// </summary>
        event EventHandler<RequestEventArgs> RequestServedFromCache;

        /// <summary>
        /// Raised when a response is received for a request issued by any page in the browser.
        /// Use <see cref="IResponse.Request"/> to access the originating request.
        /// </summary>
        event EventHandler<ResponseCreatedEventArgs> Response;

        /// <summary>
        /// Raised when a request issued by any page in the browser fails, for example by timing out.
        /// HTTP error responses, such as 404 or 503, complete with <see cref="RequestFinished"/> instead.
        /// </summary>
        event EventHandler<RequestEventArgs> RequestFailed;

        /// <summary>
        /// Raised when a request issued by any page in the browser finishes successfully.
        /// </summary>
        event EventHandler<RequestEventArgs> RequestFinished;

        /// <summary>
        /// Raised when any page in the browser issues a request. Contains an <see cref="IRequest"/> instance.
        /// Use <see cref="IPage"/> or <see cref="IFrame"/> from the request to identify the originating context.
        /// Events are only delivered for pages that have an <see cref="IPage"/> instance, for example one created via <see cref="PagesAsync"/>.
        /// These listeners only observe requests. Do not call <c>Continue</c>, <c>Abort</c> or <c>Respond</c> from them. To intercept requests, use <see cref="IPage.SetRequestInterceptionAsync"/> with an <see cref="IPage.Request"/> listener.
        /// </summary>
        event EventHandler<RequestEventArgs> Request;

        /// <summary>
        /// Returns the default browser context. The default browser context can not be closed.
        /// </summary>
        /// <value>The default context.</value>
        IBrowserContext DefaultContext { get; }

        /// <summary>
        /// Returns the browser type. Chrome, Chromium or Firefox.
        /// </summary>
        SupportedBrowser BrowserType { get; }

        /// <summary>
        /// Default wait time in milliseconds. Defaults to 30 seconds.
        /// </summary>
        int DefaultWaitForTimeout { get; set; }

        /// <summary>
        /// Gets a value indicating if the browser is closed.
        /// </summary>
        bool IsClosed { get; }

        /// <summary>
        /// Indicates that the browser is connected.
        /// </summary>
        bool IsConnected { get; }

        /// <summary>
        /// Gets the spawned browser process. Returns <c>null</c> if the browser instance was created with <see cref="Puppeteer.ConnectAsync(ConnectOptions, ILoggerFactory)"/> method.
        /// </summary>
        Process Process { get; }

        /// <summary>
        /// A target associated with the browser.
        /// </summary>
        ITarget Target { get; }

        /// <summary>
        /// Gets the Browser websocket url.
        /// </summary>
        /// <remarks>
        /// Browser websocket endpoint which can be used as an argument to <see cref="Puppeteer.ConnectAsync(ConnectOptions, ILoggerFactory)"/>.
        /// The format is <c>ws://${host}:${port}/devtools/browser/[id]</c>
        /// You can find the <c>webSocketDebuggerUrl</c> from <c>http://${host}:${port}/json/version</c>.
        /// Learn more about the devtools protocol <see href="https://chromedevtools.github.io/devtools-protocol"/>
        /// and the browser endpoint <see href="https://chromedevtools.github.io/devtools-protocol/#how-do-i-access-the-browser-target"/>.
        /// </remarks>
        string WebSocketEndpoint { get; }

        /// <summary>
        /// Get debug information from Puppeteer.
        /// </summary>
        /// <remarks>
        /// Currently, includes pending protocol calls. In the future, more info might be added.
        /// </remarks>
        DebugInfo DebugInfo { get; }

        /// <summary>
        /// Returns an array of all open <see cref="IBrowserContext"/>. In a newly created browser, this will return a single instance of <see cref="IBrowserContext"/>.
        /// </summary>
        /// <returns>An array of <see cref="IBrowserContext"/> objects.</returns>
        IBrowserContext[] BrowserContexts();

        /// <summary>
        /// Closes Chromium and all of its pages (if any were opened). The browser object itself is considered disposed and cannot be used anymore.
        /// </summary>
        /// <returns>Task.</returns>
        Task CloseAsync();

        /// <summary>
        /// Creates a new browser context. This won't share cookies/cache with other browser contexts.
        /// </summary>
        /// <param name="options">Options.</param>
        /// <returns>Task which resolves to a new <see cref="IBrowserContext"/> object.</returns>
        /// <example>
        /// <code>
        /// <![CDATA[
        /// using(var browser = await Puppeteer.LaunchAsync(new LaunchOptions()))
        /// {
        ///     // Create a new browser context.
        ///     var context = await browser.CreateBrowserContextAsync();
        ///     // Create a new page in a pristine context.
        ///     var page = await context.NewPageAsync();
        ///     // Do stuff
        ///     await page.GoToAsync("https://example.com");
        /// }
        /// ]]>
        /// </code>
        /// </example>
        Task<IBrowserContext> CreateBrowserContextAsync(BrowserContextOptions options = null);

        /// <summary>
        /// Disconnects Puppeteer from the browser, but leaves the process running. After calling <see cref="Disconnect"/>, the browser object is considered disposed and cannot be used anymore.
        /// </summary>
        void Disconnect();

        /// <summary>
        /// Gets the browser's original user agent.
        /// </summary>
        /// <returns>Task which resolves to the browser's original user agent.</returns>
        /// <remarks>
        /// Pages can override browser user agent with <see cref="IPage.SetUserAgentAsync(string, UserAgentMetadata)"/>.
        /// </remarks>
        Task<string> GetUserAgentAsync();

        /// <summary>
        /// Gets the browser's version.
        /// </summary>
        /// <returns>For headless Chromium, this is similar to <c>HeadlessChrome/61.0.3153.0</c>. For non-headless, this is similar to <c>Chrome/61.0.3153.0</c>.</returns>
        /// <remarks>
        /// the format of <see cref="GetVersionAsync"/> might change with future releases of Chromium.
        /// </remarks>
        Task<string> GetVersionAsync();

        /// <summary>
        /// Creates a new page.
        /// </summary>
        /// <param name="options">Options for creating the page.</param>
        /// <returns>Task which resolves to a new <see cref="IPage"/> object.</returns>
        Task<IPage> NewPageAsync(CreatePageOptions options = null);

        /// <summary>
        /// Returns a Task which resolves to an array of all open pages.
        /// Non visible pages, such as <c>"background_page"</c>, will not be listed here. You can find them using <see cref="PuppeteerSharp.Target.PageAsync"/>.
        /// </summary>
        /// <param name="includeAll">Experimental. When true, includes all kinds of pages.</param>
        /// <returns>Task which resolves to an array of all open pages inside the Browser.
        /// In case of multiple browser contexts, the method will return an array with all the pages in all browser contexts.
        /// </returns>
        Task<IPage[]> PagesAsync(bool includeAll = false);

        /// <summary>
        /// Returns An Array of all active targets.
        /// </summary>
        /// <remarks>
        /// With CDP, this includes <c>"tab"</c> targets and targets with a <see cref="ITarget.Subtype"/>, such as prerendered pages.
        /// </remarks>
        /// <returns>An Array of all active targets.</returns>
        ITarget[] Targets();

        /// <summary>
        /// This searches for a target in this specific browser context.
        /// <example>
        /// <code>
        /// <![CDATA[
        /// await page.EvaluateAsync("() => window.open('https://www.example.com/')");
        /// var newWindowTarget = await browserContext.WaitForTargetAsync((target) =>
        /// target.Type == TargetType.Page && target.Subtype == null && target.Url == "https://www.example.com/");
        /// ]]>
        /// </code>
        /// </example>
        /// </summary>
        /// <param name="predicate">A function to be run for every target.</param>
        /// <param name="options">options.</param>
        /// <remarks>
        /// With CDP, a tab has a <c>"tab"</c> target and a <c>"page"</c> target with the same URL, and a prerendered page has a <c>"page"</c> target
        /// with the <c>"prerender"</c> <see cref="ITarget.Subtype"/>. Check the type and the subtype in the predicate, as the example shows.
        /// </remarks>
        /// <returns>Resolves to the first target found that matches the predicate function.</returns>
        Task<ITarget> WaitForTargetAsync(
            Func<ITarget, bool> predicate,
            WaitForOptions options = null
        );

        /// <summary>
        /// Registers a custom query handler.
        /// After registration, the handler can be used everywhere where a selector is
        /// expected by prepending the selection string with `name/`. The name is
        /// only allowed to consist of lower- and upper case latin letters.
        /// The name is case-sensitive.
        /// </summary>
        /// <example>
        /// Puppeteer.RegisterCustomQueryHandler("text", "{ … }");
        /// var aHandle = await page.QuerySelectorAsync("text/…").
        /// </example>
        /// <param name="name">The name that the custom query handler will be registered under.</param>
        /// <param name="queryHandler">The query handler to register.</param>
        /// <exception cref="PuppeteerException">A handler is already registered under the name, the name has
        /// characters other than [a-zA-Z], or the handler has no query method.</exception>
        void RegisterCustomQueryHandler(string name, CustomQueryHandler queryHandler);

        /// <summary>
        /// Unregister a custom query handler.
        /// </summary>
        /// <param name="name">The name of the query handler to unregistered.</param>
        /// <exception cref="PuppeteerException">There is no handler under the given name.</exception>
        void UnregisterCustomQueryHandler(string name);

        /// <summary>
        /// Gets the names of all custom query handlers.
        /// </summary>
        /// <returns>The registered names.</returns>
        string[] GetCustomQueryHandlerNames();

        /// <summary>
        /// Clears all registered handlers.
        /// </summary>
        void ClearCustomQueryHandlers();

        /// <summary>
        /// Gets the specified window bounds.
        /// </summary>
        /// <param name="windowId">The window ID.</param>
        /// <returns>A task that resolves to the <see cref="WindowBounds"/>.</returns>
        Task<WindowBounds> GetWindowBoundsAsync(string windowId);

        /// <summary>
        /// Sets the specified window bounds.
        /// </summary>
        /// <param name="windowId">The window ID.</param>
        /// <param name="windowBounds">The bounds to set.</param>
        /// <returns>A task that resolves when the bounds have been set.</returns>
        Task SetWindowBoundsAsync(string windowId, WindowBounds windowBounds);

        /// <summary>
        /// Gets a list of <see cref="ScreenInfo"/> objects.
        /// </summary>
        /// <returns>A task that resolves to an array of screen information objects.</returns>
        Task<ScreenInfo[]> ScreensAsync();

        /// <summary>
        /// Adds a new screen with specified parameters and returns a <see cref="ScreenInfo"/> object, including the new screen's ID.
        /// </summary>
        /// <param name="params">The parameters for the new screen.</param>
        /// <returns>A task that resolves to the added screen information.</returns>
        /// <remarks>Only supported in headless mode.</remarks>
        Task<ScreenInfo> AddScreenAsync(AddScreenParams @params);

        /// <summary>
        /// Removes the screen associated with the given screen ID, unless it is the primary screen.
        /// </summary>
        /// <param name="screenId">The ID of the screen to remove.</param>
        /// <returns>A task that completes when the screen is removed.</returns>
        /// <remarks>Only supported in headless mode. Fails if the primary screen ID is specified.</remarks>
        Task RemoveScreenAsync(string screenId);

        /// <summary>
        /// Sets the permission for a specific origin on the default browser context.
        /// </summary>
        /// <param name="origin">The origin to set the permission for, e.g. "https://example.com". Use "*" for all origins (CDP only).</param>
        /// <param name="permissions">The permissions to set.</param>
        /// <returns>The task.</returns>
        Task SetPermissionAsync(string origin, params PermissionEntry[] permissions);

        /// <summary>
        /// Gets all cookies in the default browser context.
        /// </summary>
        /// <returns>Task which resolves to an array of <see cref="CookieParam"/>.</returns>
        Task<CookieParam[]> GetCookiesAsync();

        /// <summary>
        /// Sets cookies in the default browser context.
        /// </summary>
        /// <param name="cookies">Cookies to set.</param>
        /// <returns>Task.</returns>
        Task SetCookieAsync(params CookieData[] cookies);

        /// <summary>
        /// Removes cookies from the default browser context.
        /// </summary>
        /// <param name="cookies">Complete <see cref="CookieParam"/> objects to be removed.</param>
        /// <returns>Task.</returns>
        Task DeleteCookieAsync(params CookieParam[] cookies);

        /// <summary>
        /// Deletes cookies matching the provided filters from the default <see cref="IBrowserContext"/>.
        /// </summary>
        /// <param name="filters">Filters to match cookies against.</param>
        /// <returns>Task.</returns>
        Task DeleteMatchingCookiesAsync(params DeleteCookiesRequest[] filters);

        /// <summary>
        /// Installs an unpacked extension and returns the corresponding <see cref="Extension"/>.
        /// </summary>
        /// <param name="path">The path to the unpacked extension directory.</param>
        /// <param name="options">Options for installing the extension.</param>
        /// <returns>A task that resolves to the installed <see cref="Extension"/>.</returns>
        /// <remarks>In WebDriver BiDi only <see cref="Extension.Id"/> and <see cref="Extension.Path"/> are populated.</remarks>
        Task<Extension> InstallExtensionAsync(string path, ExtensionInstallOptions options = null);

        /// <summary>
        /// Uninstalls a previously installed extension.
        /// </summary>
        /// <param name="extension">The <see cref="Extension"/> to uninstall.</param>
        /// <returns>A task that completes when the extension is uninstalled.</returns>
        Task UninstallExtensionAsync(Extension extension);

        /// <summary>
        /// Uninstalls a previously installed extension by its ID.
        /// </summary>
        /// <param name="id">The extension ID to uninstall.</param>
        /// <returns>A task that completes when the extension is uninstalled.</returns>
        Task UninstallExtensionAsync(string id);

        /// <summary>
        /// Returns a map of installed extensions, keyed by extension ID.
        /// </summary>
        /// <returns>A task that resolves to a dictionary of extension ID to <see cref="Extension"/>.</returns>
        Task<IReadOnlyDictionary<string, Extension>> ExtensionsAsync();

        /// <summary>
        /// Installs a Progressive Web App (PWA) and returns its manifest id.
        /// </summary>
        /// <param name="options">Options for installing the PWA.</param>
        /// <returns>A task that resolves to the manifest id.</returns>
        /// <remarks>
        /// Only available when connected to the browser over a pipe connection. Set <see cref="LaunchOptions.Pipe"/>
        /// to <c>true</c>; it defaults to <c>false</c>. The underlying <c>PWA</c> CDP domain is not exposed over a
        /// WebSocket connection.
        /// The returned manifest id echoes <see cref="InstallPWAOptions.ManifestId"/>, so it can be passed directly
        /// to <see cref="LaunchPWAAsync(LaunchPWAOptions)"/>, <see cref="GetPWAStateAsync(GetPWAStateOptions)"/>, or
        /// <see cref="UninstallPWAAsync(UninstallPWAOptions)"/>.
        /// </remarks>
        Task<string> InstallPWAAsync(InstallPWAOptions options);

        /// <summary>
        /// Uninstalls a previously installed Progressive Web App (PWA).
        /// </summary>
        /// <param name="options">Options for uninstalling the PWA.</param>
        /// <returns>A task that completes when the PWA is uninstalled.</returns>
        /// <remarks>Only available over a pipe connection. See <see cref="InstallPWAAsync(InstallPWAOptions)"/>.</remarks>
        Task UninstallPWAAsync(UninstallPWAOptions options);

        /// <summary>
        /// Launches an installed Progressive Web App (PWA) and resolves with the <see cref="IPage"/> backing the app window.
        /// </summary>
        /// <param name="options">Options for launching the PWA.</param>
        /// <returns>A task that resolves to the page backing the app window.</returns>
        /// <remarks>
        /// Only available over a pipe connection. See <see cref="InstallPWAAsync(InstallPWAOptions)"/>.
        /// <c>PWA.launch</c> resolves with the id of the launched <i>tab</i> target. This method resolves with the tab's
        /// child page target (the app's web contents). If Chromium focuses an existing app window, this returns that window's
        /// existing page.
        /// </remarks>
        Task<IPage> LaunchPWAAsync(LaunchPWAOptions options);

        /// <summary>
        /// Returns the OS-integration state of an installed Progressive Web App (PWA), such as its badge count and
        /// registered file handlers.
        /// </summary>
        /// <param name="options">Options for querying the PWA state.</param>
        /// <returns>A task that resolves to the PWA state.</returns>
        /// <remarks>
        /// Only available over a pipe connection. See <see cref="InstallPWAAsync(InstallPWAOptions)"/>. Meaningful
        /// only for an app that is currently installed; querying an unknown manifest id rejects.
        /// </remarks>
        Task<PWAState> GetPWAStateAsync(GetPWAStateOptions options);

        /// <summary>
        /// Sets the network restrictions (blocklist or allowlist) and re-applies them to all targets.
        /// To clear all restrictions, call it without arguments or pass <c>null</c>.
        /// </summary>
        /// <param name="restrictions">The network restrictions to apply.</param>
        /// <returns>A task that resolves when the restrictions were applied.</returns>
        /// <remarks>
        /// Only supported for Chrome and the CDP protocol.
        /// Targets that are already on a blocked URL when this method is called stay attached and stay on
        /// the blocked page. This differs from launching the browser with network restrictions, where such
        /// targets are detached on the initial attach.
        /// <para>
        /// The restrictions have the same WebRTC/P2P limitations as
        /// <see cref="ConnectOptions.BlockList"/> and <see cref="ConnectOptions.Allowlist"/>.
        /// </para>
        /// </remarks>
        Task RestrictNetworkAsync(NetworkRestrictions restrictions = null);

        /// <summary>
        /// Configures input visualization for all pages and frames of the browser, including the pages and frames
        /// that open after this call. When click visualization is enabled, the browser draws a marker at the position
        /// of each click. The marker does not change the DOM, and it shows in screenshots and screencasts.
        /// </summary>
        /// <param name="options">The input visualization options to apply, or <c>null</c> to disable input visualization.</param>
        /// <returns>A task that resolves when the configuration was applied.</returns>
        /// <remarks>
        /// Each call replaces the previous configuration. Disconnecting from the browser also disables the visualization.
        /// Only supported in Chrome with the CDP protocol. Requires a Chrome version that supports <c>Page.setInputVisualization</c>.
        /// Pages that open after this call only apply the configuration once PuppeteerSharp creates their <see cref="IPage"/>
        /// object (for example with <see cref="NewPageAsync(CreatePageOptions)"/>, <see cref="PagesAsync(bool)"/> or <see cref="ITarget.PageAsync()"/>).
        /// This is an experimental API.
        /// </remarks>
        /// <example>
        /// <code>
        /// await browser.VisualizeInputAsync(new InputVisualizationOptions { Clicks = true });
        /// await browser.VisualizeInputAsync(null);
        /// </code>
        /// </example>
        Task VisualizeInputAsync(InputVisualizationOptions options);

        /// <summary>
        /// Creates a Chrome Devtools Protocol session attached to the browser.
        /// </summary>
        /// <returns>A task that returns a <see cref="ICDPSession"/>.</returns>
        Task<ICDPSession> CreateCDPSessionAsync();
    }
}
