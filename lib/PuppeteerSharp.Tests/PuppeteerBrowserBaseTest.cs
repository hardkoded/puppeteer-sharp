using System.Threading.Tasks;
using NUnit.Framework;

namespace PuppeteerSharp.Tests
{
    public class PuppeteerBrowserBaseTest : PuppeteerBaseTest
    {
        protected IBrowser Browser { get; set; }

        protected LaunchOptions DefaultOptions { get; set; }

        [SetUp]
        public Task InitializeAsync()
        {
            var options = DefaultOptions ?? TestConstants.DefaultBrowserOptions();
            var hookTimeout = AdjustBrowserLaunchTimeout(options);

            return RunHookAsync(
                async () =>
                    Browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory),
                hookTimeout
            );
        }

        [TearDown]
        public Task TearDownAsync() =>
            RunHookAsync(async () =>
            {
                try
                {
                    if (Browser is not null)
                    {
                        await Browser.DisposeAsync();
                    }
                }
                catch
                {
                    // Ignore exceptions during browser disposal
                }
            });
    }
}
