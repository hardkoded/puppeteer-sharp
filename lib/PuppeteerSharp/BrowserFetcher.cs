using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Linux;
using static PuppeteerSharp.BrowserFetcherOptions;

namespace PuppeteerSharp
{
    /// <inheritdoc/>
    public sealed class BrowserFetcher : IBrowserFetcher
    {
        private const string PublishSingleFileLocalApplicationDataFolderName = "PuppeteerSharp";
        private const string StagingDirPrefix = ".install-tmp-";

        private readonly CustomFileDownloadAction _customFileDownload;
        private readonly ILogger<BrowserFetcher> _logger;
        private readonly bool _skipChromeHeadlessShellDownload;
        private readonly int _retry;
        private readonly IBrowserProvider[] _providers = [];

        /// <inheritdoc cref="BrowserFetcher"/>
        public BrowserFetcher()
        {
            CacheDir = GetBrowsersLocation();
            Platform = GetCurrentPlatform();
            Browser = SupportedBrowser.Chrome;
            _customFileDownload = DownloadFileUsingHttpClientTaskAsync;
        }

        /// <inheritdoc cref="BrowserFetcher"/>
        public BrowserFetcher(SupportedBrowser browser, ILoggerFactory loggerFactory = null)
            : this(new BrowserFetcherOptions { Browser = browser }, loggerFactory) { }

        /// <inheritdoc cref="BrowserFetcher"/>
        public BrowserFetcher(BrowserFetcherOptions options, ILoggerFactory loggerFactory = null)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            Browser = options.Browser;
            CacheDir = string.IsNullOrEmpty(options.Path) ? GetBrowsersLocation() : options.Path;
            Platform = options.Platform ?? GetCurrentPlatform();
            _customFileDownload = options.CustomFileDownload
                ?? DownloadFileUsingHttpClientTaskAsync;
            _skipChromeHeadlessShellDownload = options.SkipChromeHeadlessShellDownload;
            if (options.Retry < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(options),
                    "Invalid retry value: must be a non-negative integer"
                );
            }

            _retry = options.Retry;
            _providers = options.Providers?.ToArray() ?? [];
            _logger = loggerFactory?.CreateLogger<BrowserFetcher>();
        }

        /// <inheritdoc/>
        public string CacheDir { get; set; }

        /// <inheritdoc/>
        public string BaseUrl { get; set; }

        /// <inheritdoc/>
        public Platform Platform { get; set; }

        /// <inheritdoc/>
        public SupportedBrowser Browser { get; set; }

        /// <inheritdoc/>
        public IWebProxy WebProxy { get; set; }

        /// <summary>
        /// Adds the default host as a fallback even when <see cref="BaseUrl"/> is set.
        /// </summary>
        internal bool ForceFallbackForTesting { get; set; }

        /// <inheritdoc/>
        public async Task<bool> CanDownloadAsync(string revision)
        {
            var options = CreateDownloadOptions(Browser, revision);

            // Check if any provider can provide a valid, downloadable URL.
            foreach (var provider in _providers.Append(new DefaultProvider(BaseUrl)))
            {
                if (!await provider.SupportsAsync(options).ConfigureAwait(false))
                {
                    continue;
                }

                var url = await provider.GetDownloadUrlAsync(options).ConfigureAwait(false);
                if (
                    url != null
                    && await HttpUtil
                        .HeadHttpRequestAsync(url.OriginalString, WebProxy, ex =>
                            _logger?.FailedToCheckDownload(ex, Browser, Platform, BaseUrl)
                        )
                        .ConfigureAwait(false)
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc/>
        public async Task<InstalledBrowser> DownloadAsync()
        {
            var buildId = Browser switch
            {
                SupportedBrowser.Firefox => await Firefox
                    .GetDefaultBuildIdAsync()
                    .ConfigureAwait(false),
                SupportedBrowser.Chrome
                or SupportedBrowser.ChromeDriver
                or SupportedBrowser.ChromeHeadlessShell => Chrome.DefaultBuildId,
                SupportedBrowser.Chromium => await Chromium
                    .ResolveBuildIdAsync(Platform)
                    .ConfigureAwait(false),
                _ => throw new PuppeteerException($"{Browser} not supported."),
            };

            return await DownloadAsync(buildId).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<InstalledBrowser> DownloadAsync(BrowserTag tag)
        {
            var revision = await ResolveBuildIdAsync(tag).ConfigureAwait(false);
            return await DownloadAsync(revision).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public IEnumerable<InstalledBrowser> GetInstalledBrowsers() =>
            new Cache(CacheDir).GetInstalledBrowsers();

        /// <inheritdoc/>
        public void Uninstall(string buildId) =>
            new Cache(CacheDir).Uninstall(Browser, Platform, buildId);

        /// <inheritdoc/>
        public async Task<InstalledBrowser> DownloadAsync(string buildId)
        {
            var installedBrowser = await DownloadAsync(Browser, buildId).ConfigureAwait(false);

            if (Browser == SupportedBrowser.Chrome && !_skipChromeHeadlessShellDownload)
            {
                await DownloadAsync(SupportedBrowser.ChromeHeadlessShell, buildId)
                    .ConfigureAwait(false);
            }

            return installedBrowser;
        }

        /// <inheritdoc/>
        public Task<string> DownloadArchiveAsync(string buildId) =>
            DownloadArchiveAsync(Browser, buildId);

        /// <inheritdoc/>
        public string GetExecutablePath(string buildId) =>
            new InstalledBrowser(
                new Cache(CacheDir),
                Browser,
                buildId,
                Platform
            ).GetExecutablePath();

        internal static Platform GetCurrentPlatform()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return RuntimeInformation.OSArchitecture == Architecture.Arm64
                    ? Platform.MacOSArm64
                    : Platform.MacOS;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                return RuntimeInformation.OSArchitecture == Architecture.Arm64
                    ? Platform.LinuxArm64
                    : Platform.Linux;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return
                    RuntimeInformation.OSArchitecture == Architecture.X64
                    || (RuntimeInformation.OSArchitecture == Architecture.Arm64 && IsWindows11())
                    ? Platform.Win64
                    : Platform.Win32;
            }

            return Platform.Unknown;
        }

        internal static bool IsWindows11() =>
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            && Environment.OSVersion.Version.Build >= 22000;

        internal static string GetBrowsersLocation()
        {
            var assembly = typeof(Puppeteer).Assembly;
            var assemblyName = assembly.GetName().Name + ".dll";
            DirectoryInfo assemblyDirectory = new(AppContext.BaseDirectory);

            if (
                !assemblyDirectory.Exists
                || !File.Exists(Path.Combine(assemblyDirectory.FullName, assemblyName))
            )
            {
                var assemblyLocation = assembly.Location;

                if (string.IsNullOrEmpty(assemblyLocation))
                {
                    var singleFilePublishFilePathForBrowserExecutables = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        PublishSingleFileLocalApplicationDataFolderName
                    );
                    if (!Directory.Exists(singleFilePublishFilePathForBrowserExecutables))
                    {
                        Directory.CreateDirectory(singleFilePublishFilePathForBrowserExecutables);
                    }

                    return singleFilePublishFilePathForBrowserExecutables;
                }

                assemblyDirectory = new FileInfo(assemblyLocation).Directory;
            }

            if (
                !assemblyDirectory!.Exists
                || !File.Exists(Path.Combine(assemblyDirectory.FullName, assemblyName))
            )
            {
                assemblyDirectory = new DirectoryInfo(Directory.GetCurrentDirectory());
            }

            return assemblyDirectory.FullName;
        }

        private static string GetFileName(Uri url)
        {
            var fileName = Uri.UnescapeDataString(url.AbsoluteUri).Split('/').Last();
            if (fileName.Length == 0)
            {
                throw new PuppeteerException($"A malformed download URL was found: {url}.");
            }

            return fileName;
        }

        private static void ThrowIfExecutableIsMissing(
            InstalledBrowser installedBrowser,
            string outputPath
        )
        {
            var executablePath = installedBrowser.GetExecutablePath();
            if (!File.Exists(executablePath))
            {
                throw new IncompleteInstallationException(
                    $"The browser folder ({outputPath}) exists but the executable ({executablePath}) is missing. "
                        + "An earlier install of this build probably did not finish. "
                        + $"Delete {outputPath} and install the browser again."
                );
            }
        }

        private static void ExtractTar(string zipPath, string folderPath)
        {
            var compression = zipPath.EndsWith("xz", StringComparison.InvariantCulture) ? "J" : "j";
            new DirectoryInfo(folderPath).Create();
            using var process = new Process();
            process.StartInfo.FileName = "tar";
            process.StartInfo.Arguments = $"-xv{compression}f \"{zipPath}\" -C \"{folderPath}\"";
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.UseShellExecute = false;
            process.Start();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new PuppeteerException(
                    $"Failed to extract {zipPath}. tar exited with code {process.ExitCode}."
                );
            }
        }

        private static void ExecuteSetup(string exePath, string folderPath)
        {
            new DirectoryInfo(folderPath).Create();
            using var process = new Process();
            process.StartInfo.FileName = exePath;
            process.StartInfo.Arguments = $"/ExtractDir={folderPath}";
            process.StartInfo.EnvironmentVariables.Add("__compat_layer", "RuAsInvoker");
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.UseShellExecute = false;
            process.Start();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new PuppeteerException(
                    $"Failed to extract {exePath}. Setup exited with code {process.ExitCode}."
                );
            }
        }

        // On Windows, an installer .exe can stay briefly locked (e.g. by antivirus scanning)
        // right after WaitForExit() returns, so deleting it immediately can fail transiently.
        private static bool IsConcurrentPublishError(Exception ex) =>
            ex is IOException or UnauthorizedAccessException;

        // Removes a path, retrying transient failures. Failures are swallowed on purpose.
        private static async Task RemovePathBestEffortAsync(string path)
        {
            const int maxAttempts = 5;
            const int minDelayInMillis = 200;
            const int maxDelayInMillis = 2000;

            var retryDelay = minDelayInMillis;
            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    if (Directory.Exists(path))
                    {
                        Directory.Delete(path, true);
                    }
                    else if (File.Exists(path))
                    {
                        File.Delete(path);
                    }

                    return;
                }
                catch (Exception ex) when (IsConcurrentPublishError(ex))
                {
                    if (attempt == maxAttempts)
                    {
                        return;
                    }

                    await Task.Delay(retryDelay).ConfigureAwait(false);
                    retryDelay = Math.Min(retryDelay * 2, maxDelayInMillis);
                }
            }
        }

        private static string GetArchivePath(string browserRoot, string buildId, string fileName)
        {
            var archiveName = $"{buildId}-{fileName}";
            var archivePath = Path.Combine(browserRoot, archiveName);
            if (
                !string.Equals(
                    Path.GetDirectoryName(Path.GetFullPath(archivePath)),
                    Path.GetFullPath(browserRoot).TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.Ordinal
                )
                || Path.GetFileName(archivePath) != archiveName
                // A custom provider chooses the file name, and it ends up in a quoted process argument.
                || archiveName.Contains("\"")
            )
            {
                throw new PuppeteerException($"Invalid archive path: {archiveName}");
            }

            return Path.GetFullPath(archivePath);
        }

        private Task<string> DownloadArchiveAsync(SupportedBrowser browser, string buildId) =>
            InstallWithProvidersAsync(browser, buildId, (url, provider) =>
                DownloadArchiveFromUrlAsync(url, provider, browser, buildId)
            );

        private DownloadOptions CreateDownloadOptions(SupportedBrowser browser, string buildId)
        {
            if (Platform == Platform.Unknown)
            {
                throw new PuppeteerException(
                    "Cannot download a binary for the provided platform: "
                        + $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})"
                );
            }

            return new DownloadOptions
            {
                Browser = browser,
                Platform = Platform,
                BuildId = buildId,
            };
        }

        // Tries each provider in order until one succeeds, with the default provider as the last one.
        private async Task<T> InstallWithProvidersAsync<T>(
            SupportedBrowser browser,
            string buildId,
            Func<Uri, IBrowserProvider, Task<T>> installUrl
        )
        {
            var options = CreateDownloadOptions(browser, buildId);
            var providers = new List<IBrowserProvider>(_providers);

            // If a custom base URL is provided, add it as a provider.
            if (!string.IsNullOrEmpty(BaseUrl))
            {
                providers.Add(new DefaultProvider(BaseUrl));
            }

            if (string.IsNullOrEmpty(BaseUrl) || ForceFallbackForTesting)
            {
                providers.Add(new DefaultProvider());
            }

            var errors = new List<(string ProviderName, Exception Error)>();

            foreach (var provider in providers)
            {
                try
                {
                    if (!await provider.SupportsAsync(options).ConfigureAwait(false))
                    {
                        _logger?.ProviderDoesNotSupport(provider.GetName(), browser, Platform);
                        continue;
                    }

                    if (provider is not DefaultProvider)
                    {
                        _logger?.UsingCustomDownloader(provider.GetName());
                    }

                    _logger?.TryingProvider(provider.GetName(), browser, buildId);

                    var url = await provider.GetDownloadUrlAsync(options).ConfigureAwait(false);
                    if (url == null)
                    {
                        _logger?.ProviderReturnedNoUrl(provider.GetName(), browser, buildId);
                        continue;
                    }

                    _logger?.GotUrlFromProvider(provider.GetName(), url);

                    return await installUrl(url, provider).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger?.ProviderFailed(ex, provider.GetName());
                    errors.Add((provider.GetName(), ex));
                }
            }

            var errorDetails = string.Join(
                "\n",
                errors.Select(e => $"  - {e.ProviderName}: {e.Error.Message}")
            );
            var message = $"All providers failed for {browser} {buildId}:\n{errorDetails}";
            var innerException =
                errors.Count == 1
                    ? errors[0].Error
                    : new AggregateException(errors.Select(e => e.Error));

            if (errors.Count > 0 && errors.All(e => e.Error is IncompleteInstallationException))
            {
                throw new IncompleteInstallationException(message, innerException);
            }

            throw new PuppeteerException(message, innerException);
        }

        private async Task<string> DownloadArchiveFromUrlAsync(
            Uri url,
            IBrowserProvider provider,
            SupportedBrowser browser,
            string buildId
        )
        {
            var fileName = GetFileName(url);
            var browserRoot = new Cache(CacheDir).GetBrowserRoot(browser);
            var archivePath = GetArchivePath(browserRoot, buildId, fileName);
            Directory.CreateDirectory(browserRoot);

            if (File.Exists(archivePath))
            {
                return archivePath;
            }

            var stagingDir = Path.Combine(
                browserRoot,
                StagingDirPrefix + Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(stagingDir);
            try
            {
                var stagedArchivePath = Path.Combine(stagingDir, Path.GetFileName(archivePath));
                await DownloadToAsync(provider, browser, buildId, url, stagedArchivePath)
                    .ConfigureAwait(false);

                try
                {
                    File.Move(stagedArchivePath, archivePath);
                }
                catch (Exception ex) when (IsConcurrentPublishError(ex) && File.Exists(archivePath))
                {
                    // Another download published the archive first; reuse it.
                }

                return archivePath;
            }
            finally
            {
                await RemovePathBestEffortAsync(stagingDir).ConfigureAwait(false);
            }
        }

        private async Task DownloadToAsync(
            IBrowserProvider provider,
            SupportedBrowser browser,
            string buildId,
            Uri downloadUrl,
            string destination
        )
        {
            var url = downloadUrl.OriginalString;
            try
            {
                await _customFileDownload(url, destination).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                var fallbackUrl =
                    provider is DefaultProvider
                        ? await TryResolveFallbackDownloadUrlAsync(browser, buildId)
                            .ConfigureAwait(false)
                        : null;
                if (fallbackUrl == null)
                {
                    throw new PuppeteerException(
                        $"Failed to download {browser} for {Platform} from {url}: {ex.Message}",
                        ex
                    );
                }

                _logger?.FailedToDownloadFallingBack(url, fallbackUrl);
                try
                {
                    await _customFileDownload(fallbackUrl, destination).ConfigureAwait(false);
                }
                catch (Exception fallbackEx)
                {
                    throw new PuppeteerException(
                        $"Failed to download {browser} for {Platform} from {fallbackUrl}: {fallbackEx.Message}",
                        fallbackEx
                    );
                }
            }
        }

        private Task<InstalledBrowser> DownloadAsync(SupportedBrowser browser, string buildId) =>
            InstallWithProvidersAsync(browser, buildId, (url, provider) =>
                InstallUrlAsync(url, provider, browser, buildId)
            );

        private async Task<InstalledBrowser> InstallUrlAsync(
            Uri url,
            IBrowserProvider provider,
            SupportedBrowser browser,
            string buildId
        )
        {
            var fileName = GetFileName(url);
            var cache = new Cache(CacheDir);
            var browserRoot = cache.GetBrowserRoot(browser);
            var archivePath = GetArchivePath(browserRoot, buildId, fileName);
            Directory.CreateDirectory(browserRoot);

            var outputPath = cache.GetInstallationDir(browser, Platform, buildId);

            var relativeExecutablePath = await provider
                .GetExecutablePathAsync(CreateDownloadOptions(browser, buildId))
                .ConfigureAwait(false);
            _logger?.UsingExecutablePathFromProvider(relativeExecutablePath);
            var installedBrowser = new InstalledBrowser(cache, browser, buildId, Platform);

            // Only non-default providers need to persist where their executable is.
            if (provider is not DefaultProvider)
            {
                cache.WriteExecutablePath(browser, Platform, buildId, relativeExecutablePath);
            }

            if (Directory.Exists(outputPath))
            {
                ThrowIfExecutableIsMissing(installedBrowser, outputPath);
                installedBrowser.PermissionsFixed = RunSetup(installedBrowser);
                return installedBrowser;
            }

            // Download and extract into a staging directory, then move it into place.
            var stagingDir = Path.Combine(
                browserRoot,
                StagingDirPrefix + Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(stagingDir);
            var usedExistingArchive = File.Exists(archivePath);
            try
            {
                // Reuse an archive downloaded earlier with DownloadArchiveAsync.
                var archiveToUnpack = usedExistingArchive
                    ? archivePath
                    : Path.Combine(stagingDir, Path.GetFileName(archivePath));
                if (!usedExistingArchive)
                {
                    await DownloadToAsync(provider, browser, buildId, url, archiveToUnpack)
                        .ConfigureAwait(false);
                }

                var stagedOutputPath = Path.Combine(stagingDir, "extracted");
                await UnpackArchiveAsync(archiveToUnpack, stagedOutputPath, fileName)
                    .ConfigureAwait(false);

                try
                {
                    Directory.Move(stagedOutputPath, outputPath);
                }
                catch (Exception ex)
                    when (IsConcurrentPublishError(ex) && Directory.Exists(outputPath))
                {
                    ThrowIfExecutableIsMissing(installedBrowser, outputPath);
                }
            }
            finally
            {
                if (usedExistingArchive)
                {
                    await RemovePathBestEffortAsync(archivePath).ConfigureAwait(false);
                }

                await RemovePathBestEffortAsync(stagingDir).ConfigureAwait(false);
            }

            installedBrowser.PermissionsFixed = RunSetup(installedBrowser);
            return installedBrowser;
        }

        private bool? RunSetup(InstalledBrowser installedBrowser)
        {
            // On Windows for Chrome invoke setup.exe to configure sandboxes.
            if (
                installedBrowser.Platform is Platform.Win32 or Platform.Win64
                && installedBrowser.Browser == SupportedBrowser.Chrome
                && installedBrowser.Platform == GetCurrentPlatform()
            )
            {
                try
                {
                    var browserDir = new FileInfo(installedBrowser.GetExecutablePath()).Directory;
                    var setupExePath = Path.Combine(browserDir!.FullName, "setup.exe");

                    if (!File.Exists(setupExePath))
                    {
                        return false;
                    }

                    using var process = new Process();
                    process.StartInfo.FileName = setupExePath;
                    process.StartInfo.Arguments =
                        $"--configure-browser-in-directory=\"{browserDir.FullName}\"";
                    process.StartInfo.RedirectStandardOutput = true;
                    process.StartInfo.UseShellExecute = false;
                    process.Start();
                    process.WaitForExit();

                    return true;
                }
                catch (Exception ex)
                {
                    _logger?.FailedToRunSetupExe(ex);
                    return false;
                }
            }

            return null;
        }

        private async Task InstallDmgAsync(string dmgPath, string folderPath)
        {
            try
            {
                var destinationDirectoryInfo = new DirectoryInfo(folderPath);

                if (!destinationDirectoryInfo.Exists)
                {
                    destinationDirectoryInfo.Create();
                }

                var mountAndCopyTcs = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );

                using var process = new Process();
                process.EnableRaisingEvents = true;
                process.StartInfo.FileName = "hdiutil";
                process.StartInfo.Arguments = $"attach -nobrowse -noautoopen \"{dmgPath}\"";
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.UseShellExecute = false;
                process.OutputDataReceived += (_, e) =>
                {
                    if (e.Data == null || mountAndCopyTcs.Task.IsCompleted)
                    {
                        return;
                    }

                    var volumes = new Regex("\\/Volumes\\/(.*)").Match(e.Data);

                    if (!volumes.Success)
                    {
                        return;
                    }

                    var mountPath = volumes.Captures[0];
                    var appFile = new DirectoryInfo(mountPath.Value)
                        .GetDirectories("*.app")
                        .FirstOrDefault();

                    if (appFile == null)
                    {
                        mountAndCopyTcs.TrySetException(
                            new PuppeteerException($"Cannot find app in {mountPath.Value}")
                        );
                        return;
                    }

                    using var copyProcess = new Process();
                    copyProcess.StartInfo.FileName = "cp";
                    copyProcess.StartInfo.Arguments = $"-R \"{appFile.FullName}\" \"{folderPath}\"";
                    copyProcess.Start();
                    copyProcess.WaitForExit();
                    if (copyProcess.ExitCode != 0)
                    {
                        mountAndCopyTcs.TrySetException(
                            new PuppeteerException(
                                $"Failed to copy {appFile.FullName}. cp exited with code {copyProcess.ExitCode}."
                            )
                        );
                        return;
                    }

                    mountAndCopyTcs.TrySetResult(true);
                };

                process.Start();
                process.BeginOutputReadLine();
                process.WaitForExit();

                await mountAndCopyTcs
                    .Task.WithTimeout(Puppeteer.DefaultTimeout)
                    .ConfigureAwait(false);
            }
            finally
            {
                UnmountDmg(dmgPath);
            }
        }

        private void UnmountDmg(string dmgPath)
        {
            try
            {
                using var process = new Process();
                process.StartInfo.FileName = "hdiutil";
                process.StartInfo.Arguments = $"detach \"{dmgPath}\" -quiet";
                process.StartInfo.RedirectStandardOutput = true;
                process.Start();
                process.WaitForExit();
            }
            catch (Exception ex)
            {
                _logger?.FailedToUnmountDmg(ex);
            }
        }

        private Task<string> ResolveBuildIdAsync(BrowserTag tag)
        {
            switch (Browser)
            {
                case SupportedBrowser.Firefox:
                    return tag switch
                    {
                        BrowserTag.Latest => Firefox.ResolveBuildIdAsync(FirefoxChannel.Nightly),
                        BrowserTag.Beta => Firefox.ResolveBuildIdAsync(FirefoxChannel.Beta),
                        BrowserTag.Nightly => Firefox.ResolveBuildIdAsync(FirefoxChannel.Nightly),
                        BrowserTag.DevEdition => Firefox.ResolveBuildIdAsync(
                            FirefoxChannel.DevEdition
                        ),
                        BrowserTag.Stable => Firefox.ResolveBuildIdAsync(FirefoxChannel.Stable),
                        BrowserTag.Esr => Firefox.ResolveBuildIdAsync(FirefoxChannel.Esr),
                        _ => throw new PuppeteerException(
                            $"{tag} is not supported for {Browser}. Use 'latest' instead."
                        ),
                    };
                case SupportedBrowser.Chrome:
                    return tag switch
                    {
                        BrowserTag.Latest => Chrome.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Canary
                        ),
                        BrowserTag.Beta => Chrome.ResolveBuildIdAsync(ChromeReleaseChannel.Beta),
                        BrowserTag.Canary => Chrome.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Canary
                        ),
                        BrowserTag.Dev => Chrome.ResolveBuildIdAsync(ChromeReleaseChannel.Dev),
                        BrowserTag.Stable => Chrome.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Stable
                        ),
                        _ => throw new PuppeteerException($"{tag} is not supported for {Browser}."),
                    };
                case SupportedBrowser.ChromeDriver:
                    return tag switch
                    {
                        BrowserTag.Latest or BrowserTag.Canary => ChromeDriver.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Canary
                        ),
                        BrowserTag.Beta => ChromeDriver.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Beta
                        ),
                        BrowserTag.Dev => ChromeDriver.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Dev
                        ),
                        BrowserTag.Stable => ChromeDriver.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Stable
                        ),
                        _ => throw new PuppeteerException(
                            $"{tag.ToString().ToUpperInvariant()} is not available for ChromeDriver"
                        ),
                    };
                case SupportedBrowser.ChromeHeadlessShell:
                    return tag switch
                    {
                        BrowserTag.Latest => Chrome.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Canary
                        ),
                        BrowserTag.Beta => Chrome.ResolveBuildIdAsync(ChromeReleaseChannel.Beta),
                        BrowserTag.Canary => Chrome.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Canary
                        ),
                        BrowserTag.Dev => Chrome.ResolveBuildIdAsync(ChromeReleaseChannel.Dev),
                        BrowserTag.Stable => Chrome.ResolveBuildIdAsync(
                            ChromeReleaseChannel.Stable
                        ),
                        _ => throw new PuppeteerException($"{tag} is not available for {Browser}."),
                    };
                case SupportedBrowser.Chromium:
                    return tag switch
                    {
                        BrowserTag.Latest => Chromium.ResolveBuildIdAsync(Platform),
                        _ => throw new PuppeteerException(
                            $"{tag} is not supported for {Browser}. Use 'latest' instead."
                        ),
                    };
                default:
                    throw new PuppeteerException($"{Browser} not supported.");
            }
        }

        private async Task UnpackArchiveAsync(
            string archivePath,
            string outputPath,
            string archiveName
        )
        {
            if (archivePath.EndsWith(".zip", StringComparison.Ordinal))
            {
                ZipFile.ExtractToDirectory(archivePath, outputPath);
            }
            else if (archivePath.EndsWith(".exe", StringComparison.Ordinal))
            {
                ExecuteSetup(archivePath, outputPath);
            }
            else if (
                archivePath.EndsWith(".tar.bz2", StringComparison.Ordinal)
                || archivePath.EndsWith(".tar.xz", StringComparison.Ordinal)
            )
            {
                ExtractTar(archivePath, outputPath);
            }
            else if (archivePath.EndsWith(".dmg", StringComparison.Ordinal))
            {
                await InstallDmgAsync(archivePath, outputPath).ConfigureAwait(false);
            }
            else
            {
                throw new PuppeteerException($"Unsupported archive format: {archivePath}");
            }

            if (GetCurrentPlatform() is Platform.Linux or Platform.LinuxArm64)
            {
                var executables = new[]
                {
                    "chrome",
                    "chrome_crashpad_handler",
                    "chrome-management-service",
                    "chrome_sandbox", // setuid
                    "crashpad_handler",
                    "google-chrome",
                    "libvulkan.so.1",
                    "nacl_helper",
                    "nacl_helper_bootstrap",
                    "xdg-mime",
                    "xdg-settings",
                    "cron/google-chrome",
                };

                foreach (var executable in executables)
                {
                    var execPath = Path.Combine(outputPath, archiveName, executable);

                    if (File.Exists(execPath))
                    {
                        var code = LinuxSysCall.Chmod(
                            execPath,
                            LinuxSysCall.ExecutableFilePermissions
                        );

                        if (code != 0)
                        {
                            throw new PuppeteerException("Chmod operation failed");
                        }
                    }
                }
            }
        }

        private async Task<string> TryResolveFallbackDownloadUrlAsync(
            SupportedBrowser browser,
            string buildId
        )
        {
            if (!string.IsNullOrEmpty(BaseUrl))
            {
                return null;
            }

            var dashboardKey = browser switch
            {
                SupportedBrowser.Chrome => "chrome",
                SupportedBrowser.ChromeDriver => "chromedriver",
                SupportedBrowser.ChromeHeadlessShell => "chrome-headless-shell",
                _ => null,
            };

            if (dashboardKey == null)
            {
                return null;
            }

            try
            {
                var dashboardUrl =
                    $"https://googlechromelabs.github.io/chrome-for-testing/{buildId}.json";
                _logger?.TryingDashboardUrl(dashboardUrl);

                var version = await JsonUtils
                    .GetAsync<ChromeDashboardVersionResult>(dashboardUrl)
                    .ConfigureAwait(false);
                var platform = Chrome.GetFolder(Platform, buildId);

                if (version.Downloads.TryGetValue(dashboardKey, out var entries))
                {
                    var entry = entries?.FirstOrDefault(e => e.Platform == platform);
                    return entry?.Url;
                }
            }
            catch (Exception ex)
            {
                _logger?.FailedToResolveFallbackUrl(ex);
            }

            return null;
        }

        private Task DownloadFileUsingHttpClientTaskAsync(string address, string filename) =>
            HttpUtil.DownloadFileAsync(address, filename, WebProxy, _retry);
    }
}
