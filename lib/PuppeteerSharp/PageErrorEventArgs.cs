using System;
using System.Collections.Generic;

namespace PuppeteerSharp
{
    /// <summary>
    /// Page error event arguments.
    /// </summary>
    public class PageErrorEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="PageErrorEventArgs"/> class.
        /// </summary>
        /// <param name="message">Message.</param>
        public PageErrorEventArgs(string message)
        {
            Message = message;
            Error = message;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="PageErrorEventArgs"/> class.
        /// </summary>
        /// <param name="message">Message.</param>
        /// <param name="error">Raw error value.</param>
        public PageErrorEventArgs(string message, object error)
        {
            Message = message;
            Error = error;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="PageErrorEventArgs"/> class.
        /// </summary>
        /// <param name="message">Message.</param>
        /// <param name="error">Raw error value.</param>
        /// <param name="stackTrace">Stack trace, innermost frame first.</param>
        public PageErrorEventArgs(
            string message,
            object error,
            IReadOnlyList<ConsoleMessageLocation> stackTrace
        )
        {
            Message = message;
            Error = error;
            StackTrace = stackTrace ?? [];
        }

        /// <summary>
        /// Error Message. The stack frames are not part of it: see <see cref="StackTrace"/>.
        /// </summary>
        /// <value>The message.</value>
        public string Message { get; set; }

        /// <summary>
        /// Gets the raw error value. This can be an <see cref="string"/> for standard errors,
        /// or any other type (including <c>null</c>) when the page throws a primitive value.
        /// </summary>
        public object Error { get; }

        /// <summary>
        /// Gets the stack trace of the error, innermost frame first. Empty when the browser did not report one.
        /// </summary>
        public IReadOnlyList<ConsoleMessageLocation> StackTrace { get; } = [];
    }
}
