namespace PuppeteerSharp.BrowserData
{
    internal class ComputeExecutablePathOptions
    {
        /// <summary>
        /// Determines which platform the browser will be suited for. Auto-detected when null.
        /// </summary>
        public Platform? Platform { get; set; }

        /// <summary>
        /// Determines which browser to launch.
        /// </summary>
        public SupportedBrowser Browser { get; set; }

        /// <summary>
        /// Determines which buildId to download.
        /// </summary>
        public string BuildId { get; set; }
    }
}
