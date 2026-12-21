using System.Threading;

namespace PuppeteerSharp
{
    /// <summary>
    /// Options for <see cref="ITarget.LoadAsync(LoadTargetOptions)"/>. This API is experimental.
    /// </summary>
    public class LoadTargetOptions
    {
        /// <summary>
        /// Gets or sets the maximum time in milliseconds to wait for the tab's primary child target and its initial navigation. Defaults to 30 seconds. Pass <c>0</c> to disable the timeout.
        /// </summary>
        public int? Timeout { get; set; }

        /// <summary>
        /// Gets or sets when to consider loading succeeded, defaults to <see cref="WaitUntilNavigation.Load"/>. Given an array of <see cref="WaitUntilNavigation"/>, loading is considered to be successful after all events have been fired.
        /// </summary>
        public WaitUntilNavigation[] WaitUntil { get; set; }

        /// <summary>
        /// Gets or sets a <see cref="CancellationToken"/> that allows you to cancel the wait for the tab's primary child target and its initial navigation.
        /// </summary>
        public CancellationToken CancellationToken { get; set; }
    }
}
