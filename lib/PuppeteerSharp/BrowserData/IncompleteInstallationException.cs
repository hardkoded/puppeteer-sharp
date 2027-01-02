using System;

namespace PuppeteerSharp.BrowserData
{
    /// <summary>
    /// Thrown when an installation folder is present but does not hold a browser that can be launched.
    /// </summary>
    internal sealed class IncompleteInstallationException : PuppeteerException
    {
        public IncompleteInstallationException() { }

        public IncompleteInstallationException(string message)
            : base(message) { }

        public IncompleteInstallationException(string message, Exception innerException)
            : base(message, innerException) { }
    }
}
