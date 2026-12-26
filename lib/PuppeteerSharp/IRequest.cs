using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

namespace PuppeteerSharp
{
    /// <summary>
    /// Whenever the page sends a request, the following events are emitted by puppeteer's page:
    /// <see cref="IPage.Request"/> emitted when the request is issued by the page.
    /// <see cref="IPage.Response"/> emitted when/if the response is received for the request.
    /// <see cref="IPage.RequestFinished"/> emitted when the response body is downloaded and the request is complete.
    ///
    /// If request fails at some point, then instead of <see cref="IPage.RequestFinished"/> event (and possibly instead of <see cref="IPage.Response"/> event), the <see cref="IPage.RequestFailed"/> event is emitted.
    ///
    /// If request gets a 'redirect' response, the request is successfully finished with the <see cref="IPage.RequestFinished"/> event, and a new request is issued to a redirected url.
    /// </summary>
    public interface IRequest
    {
        /// <summary>
        /// Response attached to the request.
        /// </summary>
        /// <value>The response.</value>
        public IResponse Response { get; }

        /// <summary>
        /// Gets the failure.
        /// </summary>
        /// <value>The failure.</value>
        public string FailureText { get; }

        /// <summary>
        /// Gets the request identifier.
        /// </summary>
        /// <value>The request identifier.</value>
        string Id { get; }

        /// <summary>
        /// Gets the interception identifier.
        /// </summary>
        /// <value>The interception identifier.</value>
        string InterceptionId { get; }

        /// <summary>
        /// Gets the type of the resource.
        /// </summary>
        /// <value>The type of the resource.</value>
        /// <exception cref="System.NotSupportedException">The browser is driven over WebDriver BiDi without CDP, as in Firefox.</exception>
        ResourceType ResourceType { get; }

        /// <summary>
        /// Gets the frame.
        /// </summary>
        /// <value>The frame.</value>
        IFrame Frame { get; }

        /// <summary>
        /// Gets the page that initiated the request, or null if navigating to error pages or the request is coming from a worker.
        /// </summary>
        /// <value>The page.</value>
        IPage Page { get; }

        /// <summary>
        /// Gets the worker that initiated the request, or null if the request was not initiated by a worker.
        /// </summary>
        /// <value>The worker.</value>
        WebWorker Worker { get; }

        /// <summary>
        /// Gets whether this request is driving frame's navigation.
        /// </summary>
        bool IsNavigationRequest { get; }

        /// <summary>
        /// Gets the HTTP method.
        /// </summary>
        /// <value>HTTP method.</value>
        HttpMethod Method { get; }

        /// <summary>
        /// Gets the post data.
        /// </summary>
        /// <value>The post data.</value>
        /// <exception cref="System.NotSupportedException">The browser is driven over WebDriver BiDi without CDP, as in Firefox. <see cref="FetchPostDataAsync"/> does not need CDP, but not every browser can retrieve request bodies.</exception>
        string PostData { get; }

        /// <summary>
        /// Gets the HTTP headers.
        /// </summary>
        /// <value>A copy of the HTTP headers. Changes to it do not affect the request;
        /// to send different headers, pass them in <see cref="Payload.Headers"/> to <see cref="ContinueAsync"/>.</value>
        Dictionary<string, string> Headers { get; }

        /// <summary>
        /// Gets the URL.
        /// </summary>
        /// <value>The URL.</value>
        string Url { get; }

        /// <summary>
        /// A redirectChain is a chain of requests initiated to fetch a resource.
        /// If there are no redirects and the request was successful, the chain will be empty.
        /// If a server responds with at least a single redirect, then the chain will contain all the requests that were redirected.
        /// redirectChain is shared between all the requests of the same chain.
        /// </summary>
        /// <example>
        /// For example, if the website http://example.com has a single redirect to https://example.com, then the chain will contain one request:
        /// <code>
        /// var response = await page.GoToAsync("http://example.com");
        /// var chain = response.Request.RedirectChain;
        /// Console.WriteLine(chain.Length); // 1
        /// Console.WriteLine(chain[0].Url); // 'http://example.com'
        /// </code>
        /// If the website https://google.com has no redirects, then the chain will be empty:
        /// <code>
        /// var response = await page.GoToAsync("https://google.com");
        /// var chain = response.Request.RedirectChain;
        /// Console.WriteLine(chain.Length); // 0
        /// </code>
        /// </example>
        /// <value>The redirect chain.</value>
        IRequest[] RedirectChain { get; }

        /// <summary>
        /// Information about the request initiator.
        /// </summary>
        public Initiator Initiator { get; }

        /// <summary>
        /// The earlier request that loaded the resource which started this request.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The resource is the one named by the <see cref="Initiator"/>: the script on top of the initiator stack for script initiated requests,
        /// the document or stylesheet for parser initiated requests. It is matched to a request by URL, the same way the Initiator tab of the
        /// Chrome DevTools Network panel does, taking the first document, script or stylesheet request for that URL in the current document of
        /// the request's frame, then in the current documents of its parent frames, then in the current documents of the other frames of the page.
        /// The initiator can be in another frame, for example when a script creates an iframe, calls <c>fetch</c> of a child frame or navigates <c>top</c>.
        /// </para>
        /// <para>
        /// Returns <c>null</c> when the initiator has no URL, or when no request for it is known, for example for an inline script in a document that
        /// was loaded before PuppeteerSharp attached. Requests made by workers have no initiator request.
        /// </para>
        /// <para>
        /// To keep memory bounded, when a frame navigates away from a document or is detached, the request for that document no longer links to its
        /// initiator, and <see cref="InitiatorRequest"/> returns <c>null</c> for it from then on. The requests made by the document keep their links.
        /// </para>
        /// <para>
        /// The initiator request is always an earlier request, so following <see cref="InitiatorRequest"/> repeatedly ends.
        /// </para>
        /// </remarks>
        /// <example>
        /// If a page loads <c>a.js</c>, <c>a.js</c> adds <c>b.js</c> and <c>b.js</c> calls <c>fetch('/api')</c>:
        /// <code>
        /// page.Request += (_, e) =>
        /// {
        ///     if (e.Request.Url.EndsWith("/api"))
        ///     {
        ///         var chain = new List&lt;string&gt;();
        ///         for (var initiator = e.Request.InitiatorRequest; initiator != null; initiator = initiator.InitiatorRequest)
        ///         {
        ///             chain.Add(initiator.Url);
        ///         }
        ///         // ["https://example.com/b.js", "https://example.com/a.js", "https://example.com/"]
        ///     }
        /// };
        /// </code>
        /// </example>
        /// <value>The initiator request, or <c>null</c>.</value>
        IRequest InitiatorRequest { get; }

        /// <summary>
        /// True when the request has POST data. Note that <see cref="PostData"/> might still be null when this flag is true
        /// when the data is too long or not readily available in the decoded form.
        /// In that case, use <see cref="FetchPostDataAsync"/>.
        /// </summary>
        bool HasPostData { get; }

        /// <summary>
        /// Gets whether the intercept resolution has already been handled.
        /// </summary>
        bool IsInterceptResolutionHandled { get; }

        /// <summary>
        /// Gets the current intercept resolution state.
        /// </summary>
        InterceptResolutionState InterceptResolutionState { get; }

        /// <summary>
        /// The overrides that will be used if the interception is allowed to continue
        /// (ie, <see cref="AbortAsync"/> and <see cref="RespondAsync"/> aren't called).
        /// </summary>
        /// <remarks>
        /// Only calls to <see cref="ContinueAsync"/> with a priority set this value. Pass it back to <see cref="ContinueAsync"/>
        /// to keep the overrides of another handler. This is the stored object, so copy it before you change it.
        /// </remarks>
        /// <value>The overrides. An empty <see cref="Payload"/> when no handler has provided any.</value>
        Payload ContinueRequestOverrides { get; }

        /// <summary>
        /// The response that gets used if the interception is allowed to respond (ie, <see cref="AbortAsync"/> is not called).
        /// </summary>
        /// <value>The response, or <c>null</c> when <see cref="RespondAsync"/> has not been called with a priority.</value>
        ResponseData ResponseForRequest { get; }

        /// <summary>
        /// The reason for aborting the request that was given the highest priority.
        /// </summary>
        /// <value>The error code, or <c>null</c> when <see cref="AbortAsync"/> has not been called with a priority.</value>
        RequestAbortErrorCode? AbortErrorReason { get; }

        /// <summary>
        /// Continues request with optional request overrides. To use this, request interception should be enabled with <see cref="IPage.SetRequestInterceptionAsync(bool)"/>. Exception is immediately thrown if the request interception is not enabled.
        /// If the URL is set it won't perform a redirect. The request will be silently forwarded to the new url. For example, the address bar will show the original url.
        /// </summary>
        /// <param name="payloadOverrides">Optional request overwrites.</param>
        /// <param name="priority">Optional intercept abort priority. If provided, intercept will be resolved using cooperative handling rules. Otherwise, intercept will be resolved immediately.
        /// IMPORTANT: If you set the priority, you will need to attach Request listener using <see cref="IPage.AddRequestInterceptor"/> instead of <see cref="IPage.Request"/>.</param>
        /// <returns>Task.</returns>
        Task ContinueAsync(Payload payloadOverrides = null, int? priority = null);

        /// <summary>
        /// Fulfills request with given response. To use this, request interception should be enabled with <see cref="IPage.SetRequestInterceptionAsync(bool)"/>. Exception is thrown if request interception is not enabled.
        /// </summary>
        /// <param name="response">Response that will fulfill this request.</param>
        /// <param name="priority">Optional intercept abort priority. If provided, intercept will be resolved using cooperative handling rules. Otherwise, intercept will be resolved immediately.
        /// IMPORTANT: If you set the priority, you will need to attach Request listener using <see cref="IPage.AddRequestInterceptor"/> instead of <see cref="IPage.Request"/>.</param>
        /// <returns>Task.</returns>
        Task RespondAsync(ResponseData response, int? priority = null);

        /// <summary>
        /// Aborts request. To use this, request interception should be enabled with <see cref="IPage.SetRequestInterceptionAsync(bool)"/>.
        /// Exception is immediately thrown if the request interception is not enabled.
        /// </summary>
        /// <param name="errorCode">Optional error code. Defaults to <see cref="RequestAbortErrorCode.Failed"/>.</param>
        /// <param name="priority">Optional intercept abort priority. If provided, intercept will be resolved using cooperative handling rules. Otherwise, intercept will be resolved immediately.
        /// IMPORTANT: If you set the priority, you will need to attach Request listener using <see cref="IPage.AddRequestInterceptor"/> instead of <see cref="IPage.Request"/>.</param>
        /// <returns>Task.</returns>
        Task AbortAsync(
            RequestAbortErrorCode errorCode = RequestAbortErrorCode.Failed,
            int? priority = null
        );

        /// <summary>
        /// Fetches the POST data for the request from the browser.
        /// </summary>
        /// <returns>Task which resolves to the request's POST data.</returns>
        Task<string> FetchPostDataAsync();

        /// <summary>
        /// Fetches the unmodified POST data bytes for the request from the browser.
        /// </summary>
        /// <returns>Task which resolves to the request's raw POST data, or <c>null</c> when there is none or fetching it fails.</returns>
        Task<byte[]> ContentAsync();
    }
}
