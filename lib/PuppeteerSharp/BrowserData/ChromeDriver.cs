using System;
using System.IO;
using System.Threading.Tasks;

namespace PuppeteerSharp.BrowserData
{
    internal static class ChromeDriver
    {
        internal static Task<string> ResolveBuildIdAsync(ChromeReleaseChannel channel) =>
            Chrome.ResolveBuildIdAsync(channel);

        internal static Task<string> ResolveBuildIdAsync(string channel) =>
            Chrome.ResolveBuildIdAsync(channel);

        internal static string ResolveDownloadUrl(
            Platform platform,
            string buildId,
            string baseUrl
        ) =>
            $"{baseUrl ?? "https://storage.googleapis.com/chrome-for-testing-public"}/{string.Join("/", ResolveDownloadPath(platform, buildId))}";

        internal static string RelativeExecutablePath(Platform platform, string buildId) =>
            platform switch
            {
                Platform.MacOS or Platform.MacOSArm64 => Path.Combine(
                    "chromedriver-" + Chrome.GetFolder(platform, buildId),
                    "chromedriver"
                ),
                Platform.Linux or Platform.LinuxArm64 => Path.Combine(
                    "chromedriver-" + Chrome.GetFolder(platform, buildId),
                    "chromedriver"
                ),
                Platform.Win32 or Platform.Win64 => Path.Combine(
                    "chromedriver-" + Chrome.GetFolder(platform, buildId),
                    "chromedriver.exe"
                ),
                _ => throw new ArgumentException("Invalid platform", nameof(platform)),
            };

        private static string[] ResolveDownloadPath(Platform platform, string buildId) =>
            [
                buildId,
                Chrome.GetFolder(platform, buildId),
                $"chromedriver-{Chrome.GetFolder(platform, buildId)}.zip",
            ];
    }
}
