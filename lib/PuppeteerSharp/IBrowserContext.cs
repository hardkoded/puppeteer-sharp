using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PuppeteerSharp
{
    /// <summary>
    /// BrowserContexts provide a way to operate multiple independent browser sessions. When a browser is launched, it has
    /// a single <see cref="IBrowserContext"/> used by default. The method <see cref="IBrowser.NewPageAsync"/> creates a <see cref="IPage"/> in the default <see cref="IBrowserContext"/>.
    /// </summary>
    public interface IBrowserContext : IDisposable, IAsyncDisposable
    {
        /// <summary>
        /// Raised when JavaScript within any page or worker in the browser context calls one of the console API methods, e.g. <c>console.log</c> or <c>console.dir</c>.
        /// Only messages from pages and workers that PuppeteerSharp has attached to are delivered, e.g. via <c>PageAsync()</c> or <c>PagesAsync()</c>. <c>Targets()</c> only lists targets and does not attach to them.
        /// Service and shared workers are not attached automatically: their messages are only delivered after <c>WorkerAsync()</c> has been called for their target.
        /// With WebDriver BiDi, service and shared worker console messages are not reported.
        /// </summary>
        event EventHandler<ConsoleEventArgs> Console;

        /// <summary>
        /// Raised when the URL or the <see cref="ITarget.Subtype"/> of a target changes
        /// </summary>
        event EventHandler<TargetChangedArgs> TargetChanged;

        /// <summary>
        /// Raised when a target is created, for example when a new page is opened by <c>window.open</c> <see href="https://developer.mozilla.org/en-US/docs/Web/API/Window/open"/> or <see cref="NewPageAsync(CreatePageOptions)"/>.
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
        /// Raised when a request issued by any page in the browser context is served from the memory cache.
        /// </summary>
        event EventHandler<RequestEventArgs> RequestServedFromCache;

        /// <summary>
        /// Raised when a response is received for a request issued by any page in the browser context.
        /// Use <see cref="IResponse.Request"/> to access the originating request.
        /// </summary>
        event EventHandler<ResponseCreatedEventArgs> Response;

        /// <summary>
        /// Raised when a request issued by any page in the browser context fails, for example by timing out.
        /// HTTP error responses, such as 404 or 503, complete with <see cref="RequestFinished"/> instead.
        /// </summary>
        event EventHandler<RequestEventArgs> RequestFailed;

        /// <summary>
        /// Raised when a request issued by any page in the browser context finishes successfully.
        /// </summary>
        event EventHandler<RequestEventArgs> RequestFinished;

        /// <summary>
        /// Raised when any page in the browser context issues a request. Contains an <see cref="IRequest"/> instance.
        /// Use <see cref="IPage"/> or <see cref="IFrame"/> from the request to identify the originating context.
        /// Events are only delivered for pages that have an <see cref="IPage"/> instance, for example one created via <see cref="PagesAsync"/>.
        /// These listeners only observe requests. Do not call <c>Continue</c>, <c>Abort</c> or <c>Respond</c> from them. To intercept requests, use <see cref="IPage.SetRequestInterceptionAsync"/> with an <see cref="IPage.Request"/> listener.
        /// </summary>
        event EventHandler<RequestEventArgs> Request;

        /// <summary>
        /// Browser Context Id.
        /// </summary>
        string Id { get; }

        /// <summary>
        /// Gets the browser this browser context belongs to.
        /// </summary>
        IBrowser Browser { get; }

        /// <summary>
        /// Whether this <see cref="IBrowserContext"/> is closed.
        /// </summary>
        bool IsClosed { get; }

        /// <summary>
        /// Clears all permission overrides for the browser context.
        /// </summary>
        /// <returns>The task.</returns>
        Task ClearPermissionOverridesAsync();

        /// <summary>
        /// Gets all cookies in the browser context.
        /// </summary>
        /// <returns>Task which resolves to an array of <see cref="CookieParam"/>.</returns>
        Task<CookieParam[]> GetCookiesAsync();

        /// <summary>
        /// Sets cookies in the browser context.
        /// </summary>
        /// <param name="cookies">Cookies to set.</param>
        /// <returns>Task.</returns>
        Task SetCookieAsync(params CookieData[] cookies);

        /// <summary>
        /// Removes cookies from the browser context.
        /// </summary>
        /// <param name="cookies">Complete <see cref="CookieParam"/> objects to be removed.</param>
        /// <returns>Task.</returns>
        Task DeleteCookieAsync(params CookieParam[] cookies);

        /// <summary>
        /// Deletes cookies matching the provided filters in this browser context.
        /// </summary>
        /// <param name="filters">Filters to match cookies against.</param>
        /// <returns>Task.</returns>
        Task DeleteMatchingCookiesAsync(params DeleteCookiesRequest[] filters);

        /// <summary>
        /// Closes the browser context. All the targets that belong to the browser context will be closed.
        /// </summary>
        /// <returns>Task.</returns>
        Task CloseAsync();

        /// <summary>
        /// Creates a new page.
        /// </summary>
        /// <param name="options">Options for creating the page.</param>
        /// <returns>Task which resolves to a new <see cref="IPage"/> object.</returns>
        Task<IPage> NewPageAsync(CreatePageOptions options = null);

        /// <summary>
        /// Overrides the browser context permissions.
        /// </summary>
        /// <returns>The task.</returns>
        /// <param name="origin">The origin to grant permissions to, e.g. "https://example.com".</param>
        /// <param name="permissions">
        /// An array of permissions to grant. All permissions that are not listed here will be automatically denied.
        /// </param>
        /// <example>
        /// <![CDATA[
        /// var context = browser.DefaultContext;
        /// await context.OverridePermissionsAsync("https://html5demos.com", new[] { OverridePermission.Geolocation });
        /// ]]>
        /// </example>
        /// <seealso href="https://developer.mozilla.org/en-US/docs/Glossary/Origin"/>
        Task OverridePermissionsAsync(string origin, IEnumerable<OverridePermission> permissions);

        /// <summary>
        /// Sets the permission for a specific origin.
        /// </summary>
        /// <param name="origin">The origin to set the permission for, e.g. "https://example.com". Use "*" for all origins (CDP only).</param>
        /// <param name="permissions">The permissions to set.</param>
        /// <returns>The task.</returns>
        Task SetPermissionAsync(string origin, params PermissionEntry[] permissions);

        /// <summary>
        /// An array of all pages inside the browser context.
        /// </summary>
        /// <param name="includeAll">Experimental. When true, includes all kinds of pages.</param>
        /// <returns>Task which resolves to an array of all open pages.
        /// Non visible pages, such as <c>"background_page"</c>, will not be listed here.
        /// You can find them using <see cref="ITarget.PageAsync"/>.</returns>
        Task<IPage[]> PagesAsync(bool includeAll = false);

        /// <summary>
        /// Gets an array of all active targets inside the browser context.
        /// </summary>
        /// <remarks>
        /// With CDP, this includes <c>"tab"</c> targets and targets with a <see cref="ITarget.Subtype"/>, such as prerendered pages.
        /// </remarks>
        /// <returns>An array of all active targets inside the browser context.</returns>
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
    }
}
