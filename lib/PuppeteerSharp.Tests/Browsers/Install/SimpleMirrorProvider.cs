using System;
using System.Threading.Tasks;
using PuppeteerSharp.BrowserData;

namespace PuppeteerSharp.Tests.Browsers.Install
{
    // The sample of docfx_project/docs/BrowserProviders.md, upstream's custom provider sample.
    #region browser_provider_sample
    public sealed class SimpleMirrorProvider(string mirrorUrl) : IBrowserProvider
    {
        public string GetName() => "SimpleMirrorProvider";

        public Task<bool> SupportsAsync(DownloadOptions options) =>
            Task.FromResult(options.Browser == SupportedBrowser.Chrome);

        public Task<Uri> GetDownloadUrlAsync(DownloadOptions options)
        {
            var filename = options.Platform switch
            {
                Platform.Linux => "chrome-linux64.zip",
                Platform.LinuxArm64 => "chrome-linux-arm64.zip",
                Platform.MacOS => "chrome-mac-x64.zip",
                Platform.MacOSArm64 => "chrome-mac-arm64.zip",
                Platform.Win32 => "chrome-win32.zip",
                Platform.Win64 => "chrome-win64.zip",
                _ => null,
            };

            return Task.FromResult(
                filename == null
                    ? null
                    : new Uri($"{mirrorUrl}/chrome/{options.BuildId}/{filename}")
            );
        }

        public Task<string> GetExecutablePathAsync(DownloadOptions options) =>
            Task.FromResult(
                options.Platform switch
                {
                    Platform.MacOS or Platform.MacOSArm64 =>
                        "chrome-mac/Chromium.app/Contents/MacOS/Chromium",
                    Platform.Linux => "chrome-linux64/chrome",
                    Platform.LinuxArm64 => "chrome-linux-arm64/chrome",
                    Platform.Win32 or Platform.Win64 => "chrome-win64/chrome.exe",
                    _ => throw new PuppeteerException($"Unsupported platform: {options.Platform}"),
                }
            );
    }
    #endregion
}
