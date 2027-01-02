using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.BrowserData;

namespace PuppeteerSharp.Tests.Browsers.Cache
{
    public class CacheTests
    {
        private string _tmpDir;
        private BrowserData.Cache _cache;

        [SetUp]
        public void CreateCache()
        {
            _tmpDir = Path.Combine(
                Path.GetTempPath(),
                "puppeteer-browsers-test" + Path.GetRandomFileName()
            );
            Directory.CreateDirectory(_tmpDir);
            _cache = new BrowserData.Cache(_tmpDir);
        }

        [TearDown]
        public void DeleteCache() => _cache.Clear();

        [Test]
        public void ReturnEmptyMetadataIfMetadataFileDoesNotExist()
        {
            var metadata = _cache.ReadMetadata(SupportedBrowser.Chrome);
            Assert.That(metadata.Aliases, Is.Empty);
            Assert.That(metadata.ExecutablePaths, Is.Null);
        }

        [Test]
        public void ThrowAnErrorIfMetadataIsMalformed()
        {
            Directory.CreateDirectory(_cache.GetBrowserRoot(SupportedBrowser.Chrome));
            File.WriteAllText(_cache.GetMetadataFile(SupportedBrowser.Chrome), "\"metadata\"");
            var exception = Assert.Throws<PuppeteerException>(() =>
                _cache.ReadMetadata(SupportedBrowser.Chrome)
            );
            Assert.That(exception.Message, Is.EqualTo(".metadata is not an object"));
        }

        [Test]
        public void WritesAndReadsMetadata()
        {
            _cache.WriteMetadata(
                SupportedBrowser.Chrome,
                new Metadata
                {
                    Aliases = new Dictionary<string, string> { ["canary"] = "123.0.0.0" },
                }
            );
            var metadata = _cache.ReadMetadata(SupportedBrowser.Chrome);
            Assert.That(
                metadata.Aliases,
                Is.EqualTo(new Dictionary<string, string> { ["canary"] = "123.0.0.0" })
            );
            Assert.That(
                _cache.ResolveAlias(SupportedBrowser.Chrome, "canary"),
                Is.EqualTo("123.0.0.0")
            );
        }

        [Test]
        public void IgnoresDownloadedArchivesWhenListingInstalledBrowsers()
        {
            var firefox = _cache.GetBrowserRoot(SupportedBrowser.Firefox);
            Directory.CreateDirectory(Path.Combine(firefox, "MacOS-stable_128.0"));
            File.WriteAllText(
                Path.Combine(firefox, "stable_129.0-Firefox 129.0.dmg"),
                string.Empty
            );

            var installed = _cache.GetInstalledBrowsers().ToList();
            Assert.That(installed, Has.Count.EqualTo(1));
            Assert.That(installed[0].BuildId, Is.EqualTo("stable_128.0"));
        }

        [Test]
        public void ListsTheFullBuildIdWhenItContainsHyphens()
        {
            const string buildId = "123.0.0-beta-2";
            var dir = _cache.GetInstallationDir(SupportedBrowser.Chrome, Platform.Linux, buildId);
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(
                Path.Combine(_cache.GetBrowserRoot(SupportedBrowser.Chrome), ".install-tmp-ab12cd")
            );

            var installed = _cache.GetInstalledBrowsers().ToList();
            Assert.That(installed, Has.Count.EqualTo(1));
            Assert.That(installed[0].BuildId, Is.EqualTo(buildId));
            Assert.That(installed[0].Platform, Is.EqualTo(Platform.Linux));
            Assert.That(
                _cache.GetInstallationDir(
                    installed[0].Browser,
                    installed[0].Platform,
                    installed[0].BuildId
                ),
                Is.EqualTo(dir)
            );
        }

        // Port-only: Node cannot interleave these writes, so upstream has no test.
        [Test]
        public void KeepsEveryExecutablePathOfConcurrentWrites()
        {
            Parallel.For(0, 50, i =>
                new BrowserData.Cache(_tmpDir).WriteExecutablePath(
                    SupportedBrowser.Chrome,
                    Platform.Linux,
                    $"{i}",
                    "chrome"
                )
            );

            Assert.That(
                _cache.ReadMetadata(SupportedBrowser.Chrome).ExecutablePaths,
                Has.Count.EqualTo(50)
            );
        }

        [Test]
        public void ResolvesLatest()
        {
            _cache.WriteMetadata(
                SupportedBrowser.Chrome,
                new Metadata
                {
                    Aliases = new Dictionary<string, string>
                    {
                        ["canary"] = "115.0.5789",
                        ["stable"] = "114.0.5789",
                    },
                }
            );
            Assert.That(
                _cache.ResolveAlias(SupportedBrowser.Chrome, "latest"),
                Is.EqualTo("115.0.5789")
            );
        }

        [Test]
        public void ComputeExecutablePathDoesNotModifyTheOptions()
        {
            var options = new ComputeExecutablePathOptions
            {
                Browser = SupportedBrowser.Chrome,
                BuildId = "123",
            };
            _cache.ComputeExecutablePath(options);
            Assert.That(options.Browser, Is.EqualTo(SupportedBrowser.Chrome));
            Assert.That(options.BuildId, Is.EqualTo("123"));
            Assert.That(options.Platform, Is.Null);
        }

        [Test]
        public void PreventsPathTraversalInInstallationDirAndUninstall()
        {
            var siblingDir = Path.Combine(
                Path.GetTempPath(),
                "puppeteer-browsers-sibling" + Path.GetRandomFileName()
            );
            Directory.CreateDirectory(siblingDir);
            try
            {
                var traversalBuildId = "../../../../" + siblingDir.TrimStart('/');
                var ex = Assert.Throws<PuppeteerException>(() =>
                    _cache.GetInstallationDir(
                        SupportedBrowser.Chrome,
                        Platform.Linux,
                        traversalBuildId
                    )
                );
                Assert.That(ex.Message, Does.Contain("Invalid buildId"));

                ex = Assert.Throws<PuppeteerException>(() =>
                    _cache.GetInstallationDir(
                        SupportedBrowser.Chrome,
                        Platform.Linux,
                        "../.metadata"
                    )
                );
                Assert.That(ex.Message, Does.Contain("Invalid buildId"));

                ex = Assert.Throws<PuppeteerException>(() =>
                    _cache.Uninstall(SupportedBrowser.Chrome, Platform.Linux, traversalBuildId)
                );
                Assert.That(ex.Message, Does.Contain("Invalid buildId"));

                Assert.That(Directory.Exists(siblingDir), Is.True);
            }
            finally
            {
                Directory.Delete(siblingDir, true);
            }
        }
    }
}
