using System;

namespace PuppeteerSharp
{
    /// <summary>
    /// Exception thrown by <see cref="Launcher"/> when the browser does not launch within
    /// <see cref="LaunchOptions.Timeout"/>. This is upstream's <c>TimeoutError</c> for <c>launch</c>.
    /// </summary>
    [Serializable]
    public class ProcessTimeoutException : ProcessException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ProcessTimeoutException"/> class.
        /// </summary>
        public ProcessTimeoutException() { }

        /// <summary>
        /// Initializes a new instance of the <see cref="ProcessTimeoutException"/> class.
        /// </summary>
        /// <param name="message">Message.</param>
        public ProcessTimeoutException(string message)
            : base(message) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="ProcessTimeoutException"/> class.
        /// </summary>
        /// <param name="message">Message.</param>
        /// <param name="innerException">Inner exception.</param>
        public ProcessTimeoutException(string message, Exception innerException)
            : base(message, innerException) { }
    }
}
