using System.Threading;

namespace PuppeteerSharp
{
    /// <summary>
    /// Options for <see cref="ITarget.LoadAsync(LoadTargetOptions)"/>. This API is experimental.
    /// </summary>
    public class LoadTargetOptions
    {
        /// <summary>
        /// Gets or sets the maximum time in milliseconds to wait for the tab's primary child target. It does not cover the page initialization that follows. Defaults to 30 seconds. Pass <c>0</c> to disable the timeout.
        /// </summary>
        public int? Timeout { get; set; }

        /// <summary>
        /// Gets or sets a <see cref="CancellationToken"/> that allows you to cancel the wait for the tab's primary child target.
        /// </summary>
        public CancellationToken CancellationToken { get; set; }
    }
}
