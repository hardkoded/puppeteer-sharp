namespace PuppeteerSharp.BrowserData
{
    /// <summary>
    /// Options passed to a provider.
    /// </summary>
    public class DownloadOptions
    {
        /// <summary>
        /// Browser.
        /// </summary>
        public SupportedBrowser Browser { get; set; }

        /// <summary>
        /// Platform.
        /// </summary>
        public Platform Platform { get; set; }

        /// <summary>
        /// Build ID.
        /// </summary>
        public string BuildId { get; set; }
    }
}
