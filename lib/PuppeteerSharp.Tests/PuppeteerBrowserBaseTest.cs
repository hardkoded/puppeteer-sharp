using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace PuppeteerSharp.Tests
{
    /// <summary>
    /// Shares one browser between all the classes without their own <see cref="DefaultOptions"/>,
    /// as <c>setupTestBrowserHooks</c> in upstream's mocha-utils. A class with its own options
    /// shares one between its tests, as <c>setupSeparateTestBrowserHooks</c>.
    /// </summary>
    public class PuppeteerBrowserBaseTest : PuppeteerBaseTest
    {
        // As browserPromise in upstream. It keeps a launch which outlived its hook, so that the
        // next test waits for it and the tear down closes it.
        private static readonly StrongBox<Task<IBrowser>> _sharedLaunch = new();

        private readonly StrongBox<Task<IBrowser>> _separateLaunch = new();

        protected IBrowser Browser { get; set; }

        protected LaunchOptions DefaultOptions { get; set; }

        // Not a OneTimeSetUp, which would also launch for a class whose tests are all skipped.
        [SetUp]
        public Task InitializeAsync()
        {
            if (Browser is not null)
            {
                ThrowIfDisconnected();
                return Task.CompletedTask;
            }

            var options = DefaultOptions ?? TestConstants.DefaultBrowserOptions();
            var hookTimeout = AdjustBrowserLaunchTimeout(options);
            var browserPromise = DefaultOptions is null ? _sharedLaunch : _separateLaunch;

            // Not LaunchAsync of the base class, which closes the browser after the test.
            var launch = browserPromise.Value ??= Puppeteer.LaunchAsync(
                options,
                TestConstants.LoggerFactory
            );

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
                        _ = Interlocked.CompareExchange(ref browserPromise.Value, null, launch);
                        throw;
                    }

                    ThrowIfDisconnected();
                },
                hookTimeout
            );
        }

        [OneTimeTearDown]
        public async Task CloseSeparateBrowserAsync()
        {
            await CloseBrowserAsync(_separateLaunch);
            Browser = null;
        }

        // Called after all the tests, as the root afterAll in upstream's mocha-utils.
        internal static Task CloseSharedBrowserAsync() => CloseBrowserAsync(_sharedLaunch);

        private static Task CloseBrowserAsync(StrongBox<Task<IBrowser>> browserPromise) =>
            RunHookAsync(async () =>
            {
                try
                {
                    if (browserPromise.Value is not null)
                    {
                        await using var browser = await browserPromise.Value;
                    }
                }
                catch
                {
                    // Ignore exceptions during browser disposal
                }

                browserPromise.Value = null;
            });

        private void ThrowIfDisconnected()
        {
            if (!Browser.IsConnected)
            {
                throw new InvalidOperationException("Browser has disconnected!");
            }
        }
    }
}
