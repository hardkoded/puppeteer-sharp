using System;
using System.Threading.Tasks;

namespace PuppeteerSharp.BrowserData
{
    /// <summary>
    /// Interface for custom browser provider implementations.
    /// Allows users to implement alternative download sources for browsers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Custom providers are NOT officially supported by Puppeteer. By implementing this interface, you accept full
    /// responsibility for:
    /// </para>
    /// <list type="bullet">
    /// <item><description>Ensuring downloaded binaries are compatible with Puppeteer's expectations.</description></item>
    /// <item><description>Testing that browser launch and other features work with your binaries.</description></item>
    /// <item><description>Maintaining compatibility when Puppeteer or your download source changes.</description></item>
    /// <item><description>Version consistency across platforms if mixing sources.</description></item>
    /// </list>
    /// <para>Puppeteer only tests and guarantees Chrome for Testing binaries.</para>
    /// </remarks>
    public interface IBrowserProvider
    {
        /// <summary>
        /// Check if this provider supports the given browser/platform.
        /// Used for filtering before attempting downloads.
        /// </summary>
        /// <param name="options">Download options to check.</param>
        /// <returns><c>true</c> if this provider supports the browser/platform combination.</returns>
        Task<bool> SupportsAsync(DownloadOptions options);

        /// <summary>
        /// Get the download URL for the requested browser.
        /// The build ID can be either an exact version (e.g. "131.0.6778.109") or an alias (e.g. "latest", "stable").
        /// Custom providers should handle version resolution internally if they support aliases.
        /// The URL is not validated: the download fails later if the URL doesn't exist.
        /// </summary>
        /// <param name="options">Download options. The build ID may be an alias or an exact version.</param>
        /// <returns>Download URL, or <c>null</c> if the version cannot be resolved.</returns>
        Task<Uri> GetDownloadUrlAsync(DownloadOptions options);

        /// <summary>
        /// Get the relative path to the executable within the extracted archive.
        /// </summary>
        /// <param name="options">Browser, build ID, and platform.</param>
        /// <returns>Relative path to the executable.</returns>
        Task<string> GetExecutablePathAsync(DownloadOptions options);

        /// <summary>
        /// Get the name of this provider. Used for error messages and logging purposes.
        /// </summary>
        /// <returns>The provider name (e.g. "DefaultProvider", "CustomProvider").</returns>
        string GetName();
    }
}
