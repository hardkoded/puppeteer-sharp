using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using PuppeteerSharp.Helpers;

namespace PuppeteerSharp.BrowserData
{
    internal class Cache
    {
        // Node runs upstream's .metadata read-modify-writes without interleaving; installs here run on several threads.
        private static readonly object _metadataLock = new();

        private readonly string _rootDir;

        public Cache() => _rootDir = BrowserFetcher.GetBrowsersLocation();

        public Cache(string rootDir) => _rootDir = rootDir;

        public string GetBrowserRoot(SupportedBrowser browser) =>
            Path.Combine(_rootDir, browser.ToString());

        public string GetMetadataFile(SupportedBrowser browser) =>
            Path.Combine(GetBrowserRoot(browser), ".metadata");

        public Metadata ReadMetadata(SupportedBrowser browser)
        {
            lock (_metadataLock)
            {
                var metadataPath = GetMetadataFile(browser);
                if (!File.Exists(metadataPath))
                {
                    return new Metadata();
                }

                using var document = JsonDocument.Parse(File.ReadAllText(metadataPath));
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new PuppeteerException(".metadata is not an object");
                }

                var metadata = new Metadata();
                if (document.RootElement.TryGetProperty("aliases", out var aliases))
                {
                    metadata.Aliases = ReadStringMap(aliases) ?? [];
                }

                if (document.RootElement.TryGetProperty("executablePaths", out var executablePaths))
                {
                    metadata.ExecutablePaths = ReadStringMap(executablePaths);
                }

                return metadata;
            }
        }

        public void WriteMetadata(SupportedBrowser browser, Metadata metadata)
        {
            lock (_metadataLock)
            {
                var metadataPath = GetMetadataFile(browser);
                Directory.CreateDirectory(Path.GetDirectoryName(metadataPath));
                using var stream = File.Create(metadataPath);
                using var writer = new Utf8JsonWriter(
                    stream,
                    new JsonWriterOptions { Indented = true }
                );
                writer.WriteStartObject();
                WriteStringMap(writer, "aliases", metadata.Aliases);
                if (metadata.ExecutablePaths != null)
                {
                    WriteStringMap(writer, "executablePaths", metadata.ExecutablePaths);
                }

                writer.WriteEndObject();
            }
        }

        public string ReadExecutablePath(
            SupportedBrowser browser,
            Platform platform,
            string buildId
        )
        {
            var metadata = ReadMetadata(browser);
            return
                metadata.ExecutablePaths != null
                && metadata.ExecutablePaths.TryGetValue($"{platform}-{buildId}", out var path)
                ? path
                : null;
        }

        public void WriteExecutablePath(
            SupportedBrowser browser,
            Platform platform,
            string buildId,
            string executablePath
        )
        {
            lock (_metadataLock)
            {
                var metadata = ReadMetadata(browser);
                metadata.ExecutablePaths ??= [];
                metadata.ExecutablePaths[$"{platform}-{buildId}"] = executablePath;
                WriteMetadata(browser, metadata);
            }
        }

        public string ResolveAlias(SupportedBrowser browser, string alias)
        {
            var metadata = ReadMetadata(browser);
            if (alias == "latest")
            {
                return metadata
                    .Aliases.Values.OrderBy(value => value, new VersionComparer(browser))
                    .LastOrDefault();
            }

            return metadata.Aliases.TryGetValue(alias, out var buildId) ? buildId : null;
        }

        public string GetInstallationDir(
            SupportedBrowser browser,
            Platform platform,
            string buildId
        )
        {
            var browserRoot = GetBrowserRoot(browser);
            var folderName = $"{platform}-{buildId}";
            var installationDir = Path.Combine(browserRoot, folderName);
            if (
                string.IsNullOrEmpty(buildId)
                || platform == Platform.Unknown
                || !string.Equals(
                    Path.GetDirectoryName(Path.GetFullPath(installationDir)),
                    Path.GetFullPath(browserRoot).TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.Ordinal
                )
                || Path.GetFileName(Path.GetFullPath(installationDir)) != folderName
            )
            {
                throw new PuppeteerException($"Invalid buildId: {buildId}");
            }

            return installationDir;
        }

        public string ComputeExecutablePath(ComputeExecutablePathOptions options)
        {
            var platform = options.Platform ?? BrowserFetcher.GetCurrentPlatform();
            if (platform == Platform.Unknown)
            {
                throw new PuppeteerException(
                    "Cannot download a binary for the provided platform: "
                        + $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})"
                );
            }

            var buildId = options.BuildId;
            try
            {
                buildId = ResolveAlias(options.Browser, buildId) ?? buildId;
            }
            catch (Exception ex) when (ex is JsonException or IOException or PuppeteerException)
            {
                // Could not read the .metadata file for the browser.
            }

            var installationDir = GetInstallationDir(options.Browser, platform, buildId);
            var storedExecutablePath = ReadExecutablePath(options.Browser, platform, buildId);
            if (!string.IsNullOrEmpty(storedExecutablePath))
            {
                // The metadata contains a resolved relative path from the installation dir.
                // A leading separator must not replace the installation dir (upstream's path.join).
                return Path.Combine(
                    installationDir,
                    storedExecutablePath.TrimStart(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar
                    )
                );
            }

            return Path.Combine(
                installationDir,
                RelativeExecutablePath(options.Browser, platform, buildId)
            );
        }

        public IEnumerable<InstalledBrowser> GetInstalledBrowsers()
        {
            var rootInfo = new DirectoryInfo(_rootDir);

            if (!rootInfo.Exists)
            {
                return Array.Empty<InstalledBrowser>();
            }

            var browserNames = EnumHelper
                .GetNames<SupportedBrowser>()
                .Select(browser => browser.ToUpperInvariant());
            var browsers = rootInfo
                .GetDirectories()
                .Where(browser => browserNames.Contains(browser.Name.ToUpperInvariant()));

            return browsers.SelectMany(browser =>
            {
                var browserEnum = EnumHelper.Parse<SupportedBrowser>(
                    browser.Name,
                    ignoreCase: true
                );
                var dirInfo = new DirectoryInfo(GetBrowserRoot(browserEnum));
                var dirs = dirInfo.GetDirectories();

                return dirs.Select(dir =>
                    {
                        var result = ParseFolderPath(dir);

                        if (result == null)
                        {
                            return null;
                        }

                        return new InstalledBrowser(
                            this,
                            browserEnum,
                            result.Value.BuildId,
                            result.Value.Platform
                        );
                    })
                    .Where(item => item != null);
            });
        }

        public void Uninstall(SupportedBrowser browser, Platform platform, string buildId)
        {
            var installationDir = GetInstallationDir(browser, platform, buildId);
            lock (_metadataLock)
            {
                var metadata = ReadMetadata(browser);
                var changed = false;
                foreach (
                    var alias in metadata
                        .Aliases.Where(a => a.Value == buildId)
                        .Select(a => a.Key)
                        .ToList()
                )
                {
                    metadata.Aliases.Remove(alias);
                    changed = true;
                }

                // Clean up executable path entry.
                if (metadata.ExecutablePaths?.Remove($"{platform}-{buildId}") == true)
                {
                    changed = true;
                }

                // Only touch the file if something was actually removed so that we do not
                // create a .metadata for a browser that never had one.
                if (changed)
                {
                    WriteMetadata(browser, metadata);
                }
            }

            var dir = new DirectoryInfo(installationDir);
            if (dir.Exists)
            {
                dir.Delete(true);
            }
        }

        public void Clear()
        {
            var dir = new DirectoryInfo(_rootDir);
            if (dir.Exists)
            {
                dir.Delete(true);
            }
        }

        internal static string RelativeExecutablePath(
            SupportedBrowser browser,
            Platform platform,
            string buildId
        ) =>
            browser switch
            {
                SupportedBrowser.Chrome => Chrome.RelativeExecutablePath(platform, buildId),
                SupportedBrowser.ChromeDriver => ChromeDriver.RelativeExecutablePath(
                    platform,
                    buildId
                ),
                SupportedBrowser.ChromeHeadlessShell => ChromeHeadlessShell.RelativeExecutablePath(
                    platform,
                    buildId
                ),
                SupportedBrowser.Chromium => Chromium.RelativeExecutablePath(platform, buildId),
                SupportedBrowser.Firefox => Firefox.RelativeExecutablePath(platform, buildId),
                _ => throw new NotSupportedException(),
            };

        private static Dictionary<string, string> ReadStringMap(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var result = new Dictionary<string, string>();
            foreach (var property in element.EnumerateObject())
            {
                result[property.Name] = property.Value.GetString();
            }

            return result;
        }

        private static void WriteStringMap(
            Utf8JsonWriter writer,
            string name,
            Dictionary<string, string> map
        )
        {
            writer.WriteStartObject(name);
            foreach (var entry in map)
            {
                writer.WriteString(entry.Key, entry.Value);
            }

            writer.WriteEndObject();
        }

        private static (Platform Platform, string BuildId)? ParseFolderPath(DirectoryInfo directory)
        {
            var name = directory.Name;
            foreach (var platform in EnumHelper.GetValues<Platform>())
            {
                var prefix = $"{platform}-";
                if (
                    platform == Platform.Unknown
                    || !name.StartsWith(prefix, StringComparison.Ordinal)
                )
                {
                    continue;
                }

                var buildId = name.Substring(prefix.Length);
                return buildId.Length == 0 ? null : (platform, buildId);
            }

            return null;
        }

        private sealed class VersionComparer(SupportedBrowser browser) : IComparer<string>
        {
            public int Compare(string x, string y) =>
                browser switch
                {
                    SupportedBrowser.Chrome
                    or SupportedBrowser.ChromeDriver
                    or SupportedBrowser.ChromeHeadlessShell => Chrome.CompareVersions(x, y),
                    SupportedBrowser.Chromium => Chromium.CompareVersions(x, y),
                    SupportedBrowser.Firefox => Firefox.CompareVersions(x, y),
                    _ => throw new NotSupportedException(),
                };
        }
    }
}
