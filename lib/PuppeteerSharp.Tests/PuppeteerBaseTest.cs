using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.TestServer;

namespace PuppeteerSharp.Tests
{
    public class PuppeteerBaseTest
    {
        // SetUp creates a scope for each attempt of a test. It flows with the test, also after the
        // test timed out, so a late launch cannot join the scope of another test or of a retry.
        private static readonly AsyncLocal<CleanupScope> _cleanupScope = new();

        protected string BaseDirectory { get; set; }

        protected SimpleServer Server => TestServerSetup.Server;

        protected SimpleServer HttpsServer => TestServerSetup.HttpsServer;

        [SetUp]
        public void SetUp()
        {
            BaseDirectory = Path.Combine(Directory.GetCurrentDirectory(), "workspace");
            var dirInfo = new DirectoryInfo(BaseDirectory);

            if (!dirInfo.Exists)
            {
                dirInfo.Create();
            }

            Server.Reset();
            HttpsServer.Reset();

            _cleanupScope.Value = new CleanupScope();
        }

        [TearDown]
        public async Task CloseLaunchedBrowsersAsync()
        {
            var scope = _cleanupScope.Value;
            IBrowser[] browsers;

            lock (scope)
            {
                scope.Finished = true;
                browsers = [.. scope.Browsers];
            }

            var notClosed = false;
            var cleanup = Task.Run(async () =>
            {
                // The last launched first, as upstream.
                foreach (var browser in browsers.Reverse())
                {
                    notClosed |= await IsOpenAsync(browser);
                    await browser.CloseAsync();
                }
            });

            // As upstream, fail before a hook timeout would.
            await RunHookAsync(() => cleanup, PuppeteerTestAttribute.DefaultTimeout - 1_000);

            if (notClosed)
            {
                // Not Assert.Fail, which would replace the message of a test that already failed.
                throw new InvalidOperationException("A manually launched browser was not closed!");
            }
        }

        /// <summary>
        /// Launches a browser that is closed after the test if the test does not close it,
        /// as <c>launch</c> in upstream's mocha-utils.
        /// </summary>
        protected static Task<IBrowser> LaunchAsync(
            LaunchOptions options,
            ILoggerFactory loggerFactory = null
        ) => TrackAsync(Puppeteer.LaunchAsync(options, loggerFactory));

        /// <inheritdoc cref="LaunchAsync(LaunchOptions, ILoggerFactory)"/>
        protected static Task<IBrowser> LaunchAsync(Launcher launcher, LaunchOptions options) =>
            TrackAsync(launcher.LaunchAsync(options));

        /// <summary>
        /// Fails a <c>SetUp</c> or <c>TearDown</c> that runs too long. Mocha limits each hook.
        /// </summary>
        protected internal static async Task RunHookAsync(Func<Task> hook, int? timeout = null)
        {
            if (Debugger.IsAttached)
            {
                await hook();
                return;
            }

            await hook()
                .WaitAsync(
                    TimeSpan.FromMilliseconds(timeout ?? PuppeteerTestAttribute.DefaultTimeout)
                );
        }

        /// <summary>
        /// Sets the launch and protocol timeouts of a browser that a hook launches, unless the
        /// test class set its own. Returns the timeout of that hook.
        /// </summary>
        protected static int AdjustBrowserLaunchTimeout(LaunchOptions options)
        {
            var timeout = Debugger.IsAttached ? 10_000 : PuppeteerTestAttribute.DefaultTimeout;

            if (!PuppeteerTestAttribute.IsChrome)
            {
                timeout += 5_000;
            }

            var defaults = new LaunchOptions();

            if (options.Timeout == defaults.Timeout)
            {
                options.Timeout = timeout;
            }

            // Commands should fail before the test times out.
            if (options.ProtocolTimeout == defaults.ProtocolTimeout)
            {
                options.ProtocolTimeout = timeout - 1_000;
            }

            // The launch should fail before the hook times out.
            return timeout + 1_000;
        }

        protected static Task<JsonElement> WaitEvent(ICDPSession emitter, string eventName)
        {
            var completion = new TaskCompletionSource<JsonElement>();
            void handler(object sender, MessageEventArgs e)
            {
                if (e.MessageID != eventName)
                {
                    return;
                }
                emitter.MessageReceived -= handler;
                completion.SetResult(e.MessageData);
            }

            emitter.MessageReceived += handler;
            return completion.Task;
        }

        protected static Task WaitForBrowserDisconnect(IBrowser browser)
        {
            var disconnectedTask = new TaskCompletionSource<bool>();
            browser.Disconnected += (_, _) => disconnectedTask.TrySetResult(true);
            return disconnectedTask.Task;
        }

        private static async Task<bool> IsOpenAsync(IBrowser browser)
        {
            if (browser.IsClosed)
            {
                return false;
            }

            if (browser.IsConnected)
            {
                return true;
            }

            // The test can close the browser through another connection. The process then
            // takes a moment to exit.
            try
            {
                await browser.Process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(1));
                return false;
            }
            catch (TimeoutException)
            {
                return true;
            }
            catch (InvalidOperationException)
            {
                // The process is already gone.
                return false;
            }
        }

        private static async Task<IBrowser> TrackAsync(Task<IBrowser> launch)
        {
            var scope = _cleanupScope.Value;
            var browser = await launch;

            lock (scope)
            {
                if (!scope.Finished)
                {
                    scope.Browsers.Add(browser);
                    return browser;
                }
            }

            // Throw, so that a late SetUp does not replace the browser of a later test.
            await browser.CloseAsync();
            throw new InvalidOperationException(
                "The test which launched the browser has finished."
            );
        }

        // The browsers one attempt of a test launched, as browserCleanups in upstream's mocha-utils.
        private sealed class CleanupScope
        {
            public List<IBrowser> Browsers { get; } = [];

            public bool Finished { get; set; }
        }
    }
}
