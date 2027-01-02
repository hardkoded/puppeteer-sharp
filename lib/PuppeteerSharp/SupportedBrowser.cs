namespace PuppeteerSharp
{
    /// <summary>
    /// Supported Browser.
    /// </summary>
    public enum SupportedBrowser
    {
        /// <summary>
        /// Chrome.
        /// </summary>
        Chrome,

        /// <summary>
        /// Firefox.
        /// </summary>
        Firefox,

        /// <summary>
        /// Chromium.
        /// </summary>
        Chromium,

        /// <summary>
        /// Chrome headless shell.
        /// </summary>
        ChromeHeadlessShell,

        /// <summary>
        /// ChromeDriver. It can be downloaded, but not launched with <see cref="Puppeteer.LaunchAsync"/>.
        /// </summary>
        ChromeDriver,
    }
}
