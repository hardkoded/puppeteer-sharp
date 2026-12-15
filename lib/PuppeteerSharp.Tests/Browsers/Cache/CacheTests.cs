using System.IO;
using System.Linq;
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
    }
}
