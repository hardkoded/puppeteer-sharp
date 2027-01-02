using System;

namespace PuppeteerSharp.BrowserData
{
    /// <summary>
    /// Utilities for <see cref="IBrowserProvider"/> implementations.
    /// </summary>
    public static class BrowserProvider
    {
        /// <summary>
        /// Utility function to build a standard archive filename, e.g. <c>chrome-linux_arm-131.0.6778.109.zip</c>.
        /// The browser and platform names are the ones Puppeteer uses.
        /// </summary>
        /// <param name="browser">Browser.</param>
        /// <param name="platform">Platform.</param>
        /// <param name="buildId">Build ID.</param>
        /// <param name="extension">File extension.</param>
        /// <returns>The archive filename.</returns>
        public static string BuildArchiveFilename(
            SupportedBrowser browser,
            Platform platform,
            string buildId,
            string extension = "zip"
        )
        {
            var browserName = browser switch
            {
                SupportedBrowser.Chrome => "chrome",
                SupportedBrowser.ChromeDriver => "chromedriver",
                SupportedBrowser.ChromeHeadlessShell => "chrome-headless-shell",
                SupportedBrowser.Chromium => "chromium",
                SupportedBrowser.Firefox => "firefox",
                _ => throw new NotSupportedException(),
            };
            var platformName = platform switch
            {
                Platform.Linux => "linux",
                Platform.LinuxArm64 => "linux_arm",
                Platform.MacOS => "mac",
                Platform.MacOSArm64 => "mac_arm",
                Platform.Win32 => "win32",
                Platform.Win64 => "win64",
                _ => throw new NotSupportedException(),
            };

            return $"{browserName}-{platformName}-{buildId}.{extension}";
        }
    }
}
