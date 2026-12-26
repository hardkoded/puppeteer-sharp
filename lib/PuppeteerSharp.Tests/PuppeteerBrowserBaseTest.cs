using System;
using System.Threading.Tasks;
using NUnit.Framework;

namespace PuppeteerSharp.Tests
{
    /// <summary>
    /// Shares one browser between the tests of a class, as <c>setupSeparateTestBrowserHooks</c>
    /// in upstream's mocha-utils.
    /// </summary>
    public class PuppeteerBrowserBaseTest : PuppeteerBaseTest
    {
        protected IBrowser Browser { get; set; }

        protected LaunchOptions DefaultOptions { get; set; }

        // Not a OneTimeSetUp, which would also launch for a class whose tests are all skipped.
        [SetUp]
        public Task InitializeAsync()
        {
            if (Browser is not null)
            {
                return Browser.IsConnected
                    ? Task.CompletedTask
                    : throw new InvalidOperationException("Browser has disconnected!");
            }

            var options = DefaultOptions ?? TestConstants.DefaultBrowserOptions();
            var hookTimeout = AdjustBrowserLaunchTimeout(options);

            // Not LaunchAsync of the base class, which closes the browser after the test.
            return RunHookAsync(
                async () =>
                    Browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory),
                hookTimeout
            );
        }

        [OneTimeTearDown]
        public Task CloseSharedBrowserAsync() =>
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

                Browser = null;
            });
    }
}
