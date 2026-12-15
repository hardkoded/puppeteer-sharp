using System.Threading;

namespace PuppeteerSharp
{
    /// <summary>
    /// Options for <see cref="ITarget.LoadAsync(LoadTargetOptions)"/>. This API is experimental.
    /// </summary>
    public class LoadTargetOptions
    {
        /// <summary>
        /// Gets or sets the maximum wait time in milliseconds. Defaults to 30 seconds. Pass <c>0</c> to disable the timeout.
        /// </summary>
        public int? Timeout { get; set; }

        /// <summary>
        /// Gets or sets a <see cref="CancellationToken"/> that allows you to cancel the load wait.
        /// </summary>
        public CancellationToken CancellationToken { get; set; }
    }
}
