# Custom browser providers

You can implement custom browser providers to download from alternative sources like corporate mirrors, private repositories, or specialized browser builds.

<!-- snippet: browser_provider_sample -->
<a id='snippet-browser_provider_sample'></a>
```cs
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
```
<sup><a href='https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp.Tests/Browsers/Install/SimpleMirrorProvider.cs#L8-L49' title='Snippet source file'>snippet source</a> | <a href='#snippet-browser_provider_sample' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->

This is Puppeteer's sample. `GetExecutablePathAsync` must return the path that the executable has inside your archives, and the download URL must end with the archive file name (`.zip`, `.tar.bz2`, `.tar.xz`, `.dmg` or `.exe`), so adjust both to your source.

Pass the provider to `BrowserFetcher`:

```cs
var browserFetcher = new BrowserFetcher(new BrowserFetcherOptions
{
    Providers = [new SimpleMirrorProvider("https://internal.company.com")],
});

await browserFetcher.DownloadAsync("120.0.6099.109");
```

Multiple providers can be chained. They are tried in order until one succeeds, with a default provider such as Chrome for Testing as an automatic fallback. `DownloadAsync` also downloads Chrome Headless Shell with Chrome; the sample only supports Chrome, so that one comes from the default provider. Set `SkipChromeHeadlessShellDownload` to skip it.

`BrowserProvider.BuildArchiveFilename` builds a standard archive file name, such as `chrome-linux-120.0.6099.109.zip`.

## Limitations

These behaviors are the same as in Puppeteer:

- Do not put a query string, such as a token, in the download URL. It becomes part of the archive file name, so `.zip`, `.exe` and `.dmg` downloads fail.
- `GetExecutablePathAsync` is not checked on the first installation. If the path is wrong, the first `DownloadAsync` succeeds and the next one reports an incomplete installation.
- If a custom provider fails to download a build and the default provider installs it, `GetExecutablePath` still returns the custom provider's path. Call `Uninstall` with that build ID, then download it again without that provider. `Uninstall` removes only the fetcher's `Browser`. If Chrome Headless Shell is affected, also call it from a fetcher with `Browser = SupportedBrowser.ChromeHeadlessShell`.
- An archive left by `DownloadArchiveAsync` is reused when the file name and build ID match, even if another provider downloaded it.
- `CanDownloadAsync` throws when a provider throws. `DownloadAsync` goes on to the next provider.

**Caution:** Custom providers are NOT officially supported by Puppeteer. You accept full responsibility for binary compatibility, testing, and maintenance.
