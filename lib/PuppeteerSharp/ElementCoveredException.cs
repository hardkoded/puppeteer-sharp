using System;

namespace PuppeteerSharp
{
    /// <summary>
    /// Exception thrown when <see cref="IElementHandle.ClickAsync(Input.ClickOptions)"/> finds that
    /// another element covers the click point, even after the element has been scrolled to the
    /// center of the viewport.
    /// </summary>
    [Serializable]
    public class ElementCoveredException : PuppeteerException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ElementCoveredException"/> class.
        /// </summary>
        public ElementCoveredException() { }

        /// <summary>
        /// Initializes a new instance of the <see cref="ElementCoveredException"/> class.
        /// </summary>
        /// <param name="message">Message.</param>
        public ElementCoveredException(string message)
            : base(message) { }

        /// <summary>
        /// Initializes a new instance of the <see cref="ElementCoveredException"/> class.
        /// </summary>
        /// <param name="message">Message.</param>
        /// <param name="innerException">Inner exception.</param>
        public ElementCoveredException(string message, Exception innerException)
            : base(message, innerException) { }
    }
}
