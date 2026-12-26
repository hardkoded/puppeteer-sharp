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
        // As browserPromise in upstream. It keeps a launch which outlived its hook, so that the
        // next test waits for it and the tear down closes it.
#pragma warning disable NUnit1032 // A task needs no disposal. The OneTimeTearDown disposes its browser.
        private Task<IBrowser> _launch;
#pragma warning restore NUnit1032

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
            var launch = _launch ??= Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);

            return RunHookAsync(
                async () =>
                {
                    try
                    {
                        Browser = await launch;
                    }
                    catch
                    {
                        // The next test launches again. A hook which timed out can get here
                        // late, so it must not drop a newer launch.
                        if (_launch == launch)
                        {
                            _launch = null;
                        }

                        throw;
                    }
                },
                hookTimeout
            );
        }

        [OneTimeTearDown]
        public Task CloseSharedBrowserAsync() =>
            RunHookAsync(async () =>
            {
                try
                {
                    if (_launch is not null)
                    {
                        await using var browser = await _launch;
                    }
                }
                catch
                {
                    // Ignore exceptions during browser disposal
                }

                _launch = null;
                Browser = null;
            });
    }
}
