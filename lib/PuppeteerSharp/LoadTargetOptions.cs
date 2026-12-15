using System.Threading;

namespace PuppeteerSharp
{
    /// <summary>
    /// Options for <see cref="ITarget.LoadAsync(LoadTargetOptions)"/>. This API is experimental.
    /// </summary>
    public class LoadTargetOptions
    {
        /// <summary>
        /// Maximum wait time in milliseconds. Pass <c>0</c> to disable the timeout. Defaults to 30000 (30 seconds).
        /// </summary>
        public int? Timeout { get; set; }

        /// <summary>
        /// A <see cref="CancellationToken"/> to cancel the load wait.
        /// </summary>
        /// <remarks>
        /// This is the .NET equivalent of the upstream <c>signal</c> option.
        /// </remarks>
        public CancellationToken CancellationToken { get; set; }
    }
}
