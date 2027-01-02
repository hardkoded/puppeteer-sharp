using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading.Tasks;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp
{
    /// <summary>
    /// Options for connecting to an existing browser.
    /// </summary>
    public class ConnectOptions : IBrowserOptions, IConnectionOptions
    {
        /// <summary>
        /// Whether to ignore HTTPS errors during navigation. Defaults to false.
        /// </summary>
        public bool AcceptInsecureCerts { get; set; }

        /// <summary>
        /// A browser websocket endpoint to connect to.
        /// </summary>
        public string BrowserWSEndpoint { get; set; }

        /// <summary>
        /// A browser url to connect to, in format `http://${host}:${port}`.
        /// Use interchangeably with `browserWSEndpoint` to let Puppeteer fetch it from <see href="https://chromedevtools.github.io/devtools-protocol/#how-do-i-access-the-browser-target">metadata endpoin</see>.
        /// </summary>
        public string BrowserURL { get; set; }

        /// <summary>
        /// A transport to use to talk to the browser. Use it instead of <see cref="BrowserWSEndpoint"/>, <see cref="BrowserURL"/> or <see cref="Channel"/>.
        /// </summary>
        /// <remarks>
        /// The caller owns the transport until the connect succeeds: if it fails, the transport stays open.
        /// Once connected, disconnecting the browser disposes it.
        /// <see cref="TransportFactory"/>, <see cref="WebSocketFactory"/> and <see cref="WsOptions"/> are not used with it.
        /// </remarks>
        public IConnectionTransport Transport { get; set; }

        /// <summary>
        /// Connects to a running Chrome of this release channel. Puppeteer reads the <c>DevToolsActivePort</c> file
        /// in the default user data directory of the channel, and connects to the WebSocket it names on <c>localhost</c>.
        /// Use it instead of <see cref="BrowserWSEndpoint"/>, <see cref="BrowserURL"/> or <see cref="Transport"/>.
        /// Only works for Chrome.
        /// </summary>
        /// <remarks>
        /// This option is experimental.
        /// </remarks>
        public ChromeReleaseChannel? Channel { get; set; }

        /// <summary>
        /// Slows down Puppeteer operations by the specified amount of milliseconds. Useful so that you can see what is going on.
        /// </summary>
        public int SlowMo { get; set; }

        /// <summary>
        /// Optional factory for <see cref="WebSocket"/> implementations.
        /// If <see cref="Transport"/> or <see cref="TransportFactory"/> is set this property will be ignored.
        /// </summary>
        public WebSocketFactory WebSocketFactory { get; set; }

        /// <summary>
        /// Options for the WebSocket connection to the browser.
        /// </summary>
        public WsOptions WsOptions { get; set; }

        /// <summary>
        /// Headers that should be sent with connection-related HTTP and WebSocket requests.
        /// </summary>
        [Obsolete(
            "Use WsOptions.Headers via ConnectOptions.WsOptions instead. When both are set, WsOptions.Headers wins."
        )]
        public Dictionary<string, string> Headers { get; set; }

        /// <summary>
        /// Experimental setting to disable monitoring network events by default. When
        /// set to <c>false</c>, parts of Puppeteer that depend on network events would not
        /// work such as <see cref="IRequest"/> and <see cref="IResponse"/>.
        /// </summary>
        public bool NetworkEnabled { get; set; } = true;

        /// <summary>
        /// Experimental setting to disable monitoring issue events by default.
        /// </summary>
        public bool IssuesEnabled { get; set; } = true;

        /// <summary>
        /// Gets or sets the default Viewport.
        /// </summary>
        /// <value>The default Viewport.</value>
        public ViewPortOptions DefaultViewport { get; set; } = ViewPortOptions.Default;

        /// <summary>
        /// Gets or sets the download behavior applied to the default browser context.
        /// </summary>
        /// <value>The download behavior.</value>
        public DownloadBehavior DownloadBehavior { get; set; }

        /// <summary>
        /// Optional factory for <see cref="IConnectionTransport"/> implementations.
        /// </summary>
        public TransportFactory TransportFactory { get; set; }

        /// <summary>
        /// If <see cref="TransportFactory"/> is not set this will be use to determine is the default <see cref="WebSocketTransport"/> will enqueue messages.
        /// </summary>
        /// <remarks>
        /// It's set to <c>true</c> by default because it's the safest way to send commands to Chromium.
        /// Setting this to <c>false</c> proved to work in .NET Core but it tends to fail on .NET Framework.
        /// </remarks>
        public bool EnqueueTransportMessages { get; set; } = true;

        /// <summary>
        /// Affects how responses to <see cref="CDPSession.SendAsync"/> are returned to the caller. If <c>true</c> (default), the
        /// response is delivered to the caller on its own thread; otherwise, the response is delivered the same way <see cref="CDPSession.MessageReceived"/>
        /// events are raised.
        /// </summary>
        /// <remarks>
        /// This should normally be set to <c>true</c> to support applications that aren't <c>async</c> "all the way up"; i.e., the application
        /// has legacy code that is not async which makes calls into PuppeteerSharp. If you experience issues, or your application is not mixed sync/async use, you
        /// can set this to <c>false</c> (default).
        /// </remarks>
        public bool EnqueueAsyncMessages { get; set; }

        /// <summary>
        /// Callback to decide if Puppeteer should connect to a given target or not.
        /// Supported only with CDP.
        /// </summary>
        public Func<Target, bool> TargetFilter { get; set; }

        /// <inheritdoc />
        public int ProtocolTimeout { get; set; } = Connection.DefaultCommandTimeout;

        /// <summary>
        /// Optional callback to initialize properties as soon as the <see cref="IBrowser"/> instance is created, i.e., set up event handlers.
        /// </summary>
        public Action<IBrowser> InitAction { get; set; }

        /// <summary>
        /// Whether to handle the DevTools windows as pages in Puppeteer. Supported only in Chrome with CDP.
        /// </summary>
        public bool HandleDevToolsAsPage { get; set; }

        /// <summary>
        /// The protocol to use for browser communication.
        /// Defaults to <see cref="ProtocolType.Cdp"/>. Set to <see cref="ProtocolType.WebdriverBiDi"/> to use WebDriver BiDi.
        /// Firefox always uses WebDriver BiDi regardless of this setting.
        /// </summary>
        public ProtocolType Protocol { get; set; } = ProtocolType.Cdp;

        /// <summary>
        /// A list of URL patterns to block.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This option allows you to restrict the browser from accessing specific
        /// URLs or origins. It uses the standard <see href="https://urlpattern.spec.whatwg.org/">URLPattern</see> API to match URLs.
        /// </para>
        /// <para>
        /// When connecting to an existing browser, Puppeteer will silently detach from any
        /// already open targets that violate the patterns.
        /// </para>
        /// <para>
        /// For any network requests made by the browser (including navigations and
        /// subresources like images or scripts), the request will fail with an error
        /// if the URL matches a blocked pattern.
        /// </para>
        /// <para>
        /// Currently only supported for CDP connections.
        /// </para>
        /// <para>
        /// URL patterns do not apply to WebRTC and other P2P traffic because this
        /// traffic has no URL. When you set a blocklist, Puppeteer sets <c>blockP2P</c>
        /// (requires Chrome 161+). This blocks all WebRTC and P2P traffic, including
        /// peer connections and STUN/TURN requests over UDP and TCP.
        /// </para>
        /// <para>
        /// Cannot be used along with <see cref="Allowlist"/>.
        /// </para>
        /// </remarks>
        /// <example>
        /// Pattern to block a specific domain: <c>*://example.com/*</c>
        /// Pattern to block all subdomains: <c>*://*.evil.com/*</c>.
        /// </example>
        public string[] BlockList { get; set; }

        /// <summary>
        /// A list of URL patterns to allow. When set, the browser can only access URLs matching these patterns.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <strong>Requires Chrome 149+.</strong>
        /// </para>
        /// <para>
        /// This option allows you to restrict the browser from accessing any URLs
        /// except for those that match the patterns in the allowlist.
        /// It uses the standard <see href="https://urlpattern.spec.whatwg.org/">URLPattern</see> API to match URLs.
        /// </para>
        /// <para>
        /// When connecting to an existing browser, Puppeteer will silently detach from any
        /// already open targets that violate the patterns.
        /// </para>
        /// <para>
        /// For any network requests made by the browser (including navigations and
        /// subresources like images or scripts), the request will fail with an error
        /// if the URL does not match any pattern in the allowlist.
        /// </para>
        /// <para>
        /// Currently only supported for CDP connections.
        /// </para>
        /// <para>
        /// URL patterns do not apply to WebRTC and other P2P traffic because this
        /// traffic has no URL. When you set an allowlist, Puppeteer sets <c>blockP2P</c>
        /// (requires Chrome 161+). This blocks all WebRTC and P2P traffic, including
        /// peer connections and STUN/TURN requests over UDP and TCP. An allowlist
        /// pattern cannot allow this traffic.
        /// </para>
        /// <para>
        /// Cannot be used along with <see cref="BlockList"/>.
        /// </para>
        /// </remarks>
        /// <example>
        /// Pattern to allow a specific domain: <c>*://example.com/*</c>
        /// Pattern to allow all subdomains: <c>*://*.example.com/*</c>.
        /// </example>
        public string[] Allowlist { get; set; }

        /// <summary>
        /// Callback to decide if Puppeteer should connect to a given target or not.
        /// </summary>
        internal Func<Target, bool> IsPageTarget { get; set; }

        /// <summary>
        /// Reads the <c>DevToolsActivePort</c> file of <see cref="Channel"/>. Upstream's <c>environment.value.readFile</c>.
        /// </summary>
        internal Func<string, Task<string>> ReadFile { get; set; } =
            path => AsyncFileHelper.ReadAllText(path, Encoding.ASCII);
    }
}
