using System;
using System.Threading.Tasks;

namespace PuppeteerSharp.BrowserData
{
    /// <summary>
    /// Default provider implementation that uses default sources.
    /// This is the standard provider used by Puppeteer.
    /// </summary>
    public sealed class DefaultProvider : IBrowserProvider
    {
        private readonly string _baseUrl;

        /// <summary>
        /// Initializes a new instance of the <see cref="DefaultProvider"/> class.
        /// </summary>
        /// <param name="baseUrl">Download host. Uses the default host of each browser when <c>null</c>.</param>
        public DefaultProvider(string baseUrl = null) => _baseUrl = baseUrl;

        /// <inheritdoc/>
        public Task<bool> SupportsAsync(DownloadOptions options) => Task.FromResult(true);

        /// <summary>
        /// Gets the download URL of the default source. The build ID is used as it is, so it must be an exact build ID:
        /// aliases such as "stable" are not resolved.
        /// </summary>
        /// <param name="options">Download options.</param>
        /// <returns>Download URL.</returns>
        public Task<Uri> GetDownloadUrlAsync(DownloadOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var url = options.Browser switch
            {
                SupportedBrowser.Chrome => Chrome.ResolveDownloadUrl(
                    options.Platform,
                    options.BuildId,
                    _baseUrl
                ),
                SupportedBrowser.ChromeDriver => ChromeDriver.ResolveDownloadUrl(
                    options.Platform,
                    options.BuildId,
                    _baseUrl
                ),
                SupportedBrowser.ChromeHeadlessShell => ChromeHeadlessShell.ResolveDownloadUrl(
                    options.Platform,
                    options.BuildId,
                    _baseUrl
                ),
                SupportedBrowser.Chromium => Chromium.ResolveDownloadUrl(
                    options.Platform,
                    options.BuildId,
                    _baseUrl
                ),
                SupportedBrowser.Firefox => Firefox.ResolveDownloadUrl(
                    options.Platform,
                    options.BuildId,
                    _baseUrl
                ),
                _ => throw new NotSupportedException(),
            };

            return Task.FromResult(new Uri(url));
        }

        /// <inheritdoc/>
        public Task<string> GetExecutablePathAsync(DownloadOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return Task.FromResult(
                Cache.RelativeExecutablePath(options.Browser, options.Platform, options.BuildId)
            );
        }

        /// <inheritdoc/>
        public string GetName() => "DefaultProvider";
    }
}
