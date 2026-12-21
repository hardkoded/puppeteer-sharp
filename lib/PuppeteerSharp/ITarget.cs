using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PuppeteerSharp
{
    /// <summary>
    /// Target.
    /// </summary>
    public interface ITarget
    {
        /// <summary>
        /// Get the browser the target belongs to.
        /// </summary>
        IBrowser Browser { get; }

        /// <summary>
        /// Get the browser context the target belongs to.
        /// </summary>
        IBrowserContext BrowserContext { get; }

        /// <summary>
        /// Get the target that opened this target.
        /// </summary>
        /// <remarks>
        /// Top-level targets return <c>null</c>.
        /// </remarks>
        ITarget Opener { get; }

        /// <summary>
        /// Gets the type. It will be <see cref="PuppeteerSharp.TargetInfo.Type"/>.
        /// Can be `"page"`, `"background_page"`, `"service_worker"`, `"shared_worker"`, `"browser"` or `"other"`.
        /// </summary>
        /// <value>The type.</value>
        TargetType Type { get; }

        /// <summary>
        /// Gets the URL.
        /// </summary>
        /// <value>The URL.</value>
        /// <remarks>
        /// <para>
        /// For a <c>"tab"</c> target with CDP, this is the URL of its primary child target. It falls back to the tab
        /// target's own URL when no primary child has a URL (for example, when the tab is unloaded).
        /// </para>
        /// <para>
        /// During normal navigations, <see cref="IBrowser.TargetChanged"/> fires for the <c>"page"</c> target and not
        /// for the <c>"tab"</c> target. Callers that use <see cref="IBrowser.WaitForTargetAsync"/> to wait for a URL
        /// should therefore match the <c>"page"</c> target. A predicate
        /// that only compares the URL can match either target, because both report the same URL.
        /// </para>
        /// </remarks>
        string Url { get; }

        /// <summary>
        /// Gets the subtype of the target, as CDP reports it. For example, a prerendered page has the subtype <c>"prerender"</c>.
        /// <c>null</c> if the target has no subtype.
        /// </summary>
        /// <remarks>
        /// Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns <c>null</c>.
        /// </remarks>
        string Subtype { get; }

        /// <summary>
        /// Gets a value indicating whether the target is a <c>"tab"</c> target and the tab has no loaded document,
        /// for example after a discard, after session restore without a load, or after a renderer crash.
        /// </summary>
        /// <remarks>
        /// <para>
        /// An unloaded tab without a page target (for example, a discarded tab or a tab that session restore did not
        /// load yet) returns <c>null</c> from <see cref="PageAsync"/>, throws from <see cref="AsPageAsync"/>, and is not
        /// included in <see cref="IBrowser.PagesAsync"/>. A crashed tab keeps its page target, so <see cref="PageAsync"/>
        /// still returns its <see cref="IPage"/>.
        /// </para>
        /// <para>
        /// A <see cref="IPage"/> that is open when its tab is discarded closes. When the tab loads again, it gets a new
        /// page target and a new <see cref="IPage"/>.
        /// </para>
        /// <para>
        /// Puppeteer Sharp emits <see cref="IBrowser.TargetChanged"/> for the tab target when its unloaded state changes.
        /// </para>
        /// <para>
        /// Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns <c>false</c>.
        /// </para>
        /// </remarks>
        bool IsUnloaded { get; }

        /// <summary>
        /// Gets the target that Puppeteer attached this target through. For example, the parent of a <c>"page"</c> target
        /// is the <c>"tab"</c> target of its tab. <c>null</c> for top-level targets, such as <c>"tab"</c> targets.
        /// </summary>
        /// <remarks>
        /// Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns <c>null</c>.
        /// </remarks>
        ITarget Parent { get; }

        /// <summary>
        /// Gets the target's child targets.
        /// </summary>
        IEnumerable<ITarget> ChildTargets { get; }

        /// <summary>
        /// Creates a Chrome Devtools Protocol session attached to the target.
        /// </summary>
        /// <returns>A task that returns a <see cref="ICDPSession"/>.</returns>
        Task<ICDPSession> CreateCDPSessionAsync();

        /// <summary>
        /// Returns the <see cref="IPage"/> of the target, or <c>null</c> if the target has no page.
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item>A <c>"tab"</c> target and its primary <c>"page"</c> target return the same <see cref="IPage"/>.</item>
        /// <item>A target with the <c>"prerender"</c> <see cref="Subtype"/> returns <c>null</c>. After Chrome activates the prerendered page, the target returns the <see cref="IPage"/> of the tab.</item>
        /// <item>Targets that are not of type <c>"page"</c>, <c>"tab"</c>, <c>"webview"</c> or <c>"background_page"</c> return <c>null</c>.</item>
        /// </list>
        /// </remarks>
        /// <returns>a task that returns a <see cref="IPage"/>.</returns>
        Task<IPage> PageAsync();

        /// <summary>
        /// If the target is not of type `"service_worker"` or `"shared_worker"`, returns `null`.
        /// </summary>
        /// <returns>A task that returns a <see cref="WebWorker"/>.</returns>
        Task<WebWorker> WorkerAsync();

        /// <summary>
        /// Forcefully creates a page for a target of any type. It is useful if you
        /// want to handle a CDP target of type `other` as a page. If you deal with a
        /// regular page target, use <see cref="ITarget.PageAsync"/>.
        /// </summary>
        /// <remarks>
        /// For a <c>"tab"</c> target, forces a page for the child target that shows the content of the tab, and throws
        /// if the tab has no such child yet. Throws for a target with the <c>"prerender"</c> <see cref="Subtype"/>.
        /// </remarks>
        /// <returns>A task that returns a <see cref="IPage"/>.</returns>
        Task<IPage> AsPageAsync();

        /// <summary>
        /// Closes the target. This API is experimental.
        /// </summary>
        /// <remarks>
        /// <para>
        /// It does not create a <see cref="IPage"/> for the target, so it also closes a page target whose page
        /// could not be created. It does not run <c>beforeunload</c> handlers.
        /// </para>
        /// <para>
        /// Throws if the target does not support closing, for example the browser target, the target of a frame
        /// or a dedicated worker.
        /// </para>
        /// <para>
        /// Chrome destroys a service worker only after all CDP sessions attached to it detach. While a different
        /// session, for example one from <see cref="CreateCDPSessionAsync"/>, stays attached to a service worker,
        /// the returned task might not complete.
        /// </para>
        /// </remarks>
        /// <returns>A task that completes when the target is closed.</returns>
        Task CloseAsync();

        /// <summary>
        /// Loads an unloaded <c>"tab"</c> target without focusing the tab, waits for its initial navigation to finish, and returns its <see cref="IPage"/>. This API is experimental.
        /// </summary>
        /// <remarks>
        /// <para>
        /// If the tab already has a primary page target (for example, it is already loaded or crashed), returns its
        /// <see cref="IPage"/> without reloading or waiting for a navigation, even when the <see cref="LoadTargetOptions.CancellationToken"/> is already canceled.
        /// </para>
        /// <para>
        /// Throws if the target is not of type <c>"tab"</c> or is already closed. Rejects if the tab closes or the browser
        /// disconnects while loading, if the load times out, or if the <see cref="LoadTargetOptions.CancellationToken"/> is canceled
        /// while waiting for the tab's primary child target or its initial navigation.
        /// </para>
        /// <para>
        /// Only supported for Chrome and the CDP protocol. With WebDriver BiDi, throws <see cref="NotSupportedException"/>.
        /// </para>
        /// </remarks>
        /// <param name="options">Load options.</param>
        /// <returns>A task that returns the <see cref="IPage"/> of the loaded tab.</returns>
        Task<IPage> LoadAsync(LoadTargetOptions options = null);
    }
}
