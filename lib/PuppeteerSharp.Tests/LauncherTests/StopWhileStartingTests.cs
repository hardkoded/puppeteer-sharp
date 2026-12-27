using System;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.States;

namespace PuppeteerSharp.Tests.LauncherTests
{
    public class StopWhileStartingTests : PuppeteerBaseTest
    {
        private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(10);

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "PuppeteerSharp",
                "should not leave the browser running when killed while starting"
            )
        ]
        public Task ShouldNotLeaveTheBrowserRunningWhenKilledWhileStarting() =>
            AssertStoppedWhileStartingAsync<ProcessException>(process => process.KillAsync());

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "PuppeteerSharp",
                "should not leave the browser running when exited while starting"
            )
        ]
        public Task ShouldNotLeaveTheBrowserRunningWhenExitedWhileStarting() =>
            AssertStoppedWhileStartingAsync<ProcessException>(process =>
                process.EnsureExitAsync(_stopTimeout)
            );

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "PuppeteerSharp",
                "should not leave the browser running when disposed while starting"
            )
        ]
        public Task ShouldNotLeaveTheBrowserRunningWhenDisposedWhileStarting() =>
            AssertStoppedWhileStartingAsync<ObjectDisposedException>(process =>
            {
                process.Dispose();
                return Task.CompletedTask;
            });

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "PuppeteerSharp",
                "should complete a pending exit when the browser fails to start"
            )
        ]
        public async Task ShouldCompleteAPendingExitWhenTheBrowserFailsToStart()
        {
            var launcher = new StoppingLauncher(process =>
                process.EnsureExitAsync(TimeSpan.FromMilliseconds(100))
            );
            var options = TestConstants.DefaultBrowserOptions();
            options.ExecutablePath = Path.Combine(TestContext.CurrentContext.TestDirectory, "nope");

            Assert.ThrowsAsync<ProcessException>(() => LaunchAsync(launcher, options));

            await launcher.Stop.WaitAsync(_stopTimeout);
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "PuppeteerSharp",
                "should fail a stopped start when the endpoint is already known"
            )
        ]
        public async Task ShouldFailAStoppedStartWhenTheEndpointIsAlreadyKnown()
        {
            Task stop = null;
            var launcher = new StoppingLauncher(process =>
            {
                stop = process.KillAsync();

                // As when the browser prints the endpoint before the start sees the stop.
                process.StartCompletionSource.TrySetResult("ws://127.0.0.1:1/devtools/browser/x");
                return stop;
            });

            var exception = Assert.ThrowsAsync<ProcessException>(() =>
                LaunchAsync(launcher, TestConstants.DefaultBrowserOptions())
            );

            Assert.That(exception!.Message, Does.Contain("stopped while it was starting"));
            await stop.WaitAsync(_stopTimeout);
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "PuppeteerSharp",
                "should stop the browser when the start fails after the process was created"
            )
        ]
        public void ShouldStopTheBrowserWhenTheStartFailsAfterTheProcessWasCreated()
        {
            // Without a redirected stderr, the read that follows Process.Start() throws.
            var launcher = new StoppingLauncher(process =>
            {
                process.Process.StartInfo.RedirectStandardError = false;
                return Task.CompletedTask;
            });

            Assert.ThrowsAsync<ProcessException>(() =>
                LaunchAsync(launcher, TestConstants.DefaultBrowserOptions())
            );

            Assert.That(launcher.Process.Process.HasExited, Is.True);
        }

        private async Task AssertStoppedWhileStartingAsync<TException>(
            Func<LauncherBase, Task> stop
        )
            where TException : Exception
        {
            var launcher = new StoppingLauncher(stop);

            Assert.ThrowsAsync<TException>(() =>
                LaunchAsync(launcher, TestConstants.DefaultBrowserOptions())
            );

            await launcher.Stop.WaitAsync(_stopTimeout);

            // HasExited throws when the process was never started.
            Assert.That(launcher.Process.Process.HasExited, Is.True);
        }

        // Makes the stop after the start was entered and before the process exists.
        private sealed class StoppingLauncher(Func<LauncherBase, Task> stop)
            : Launcher(TestConstants.LoggerFactory)
        {
            public Task Stop { get; private set; }

            internal override Task StartProcessAsync(LauncherBase process)
            {
                var stateManager = process.StateManager;
                stateManager.Starting = new StoppingStartingState(stateManager, () =>
                    Stop = stop(process)
                )
                {
                    LineOutputExpression = stateManager.LineOutputExpression,
                };

                return base.StartProcessAsync(process);
            }
        }

        private sealed class StoppingStartingState(StateManager stateManager, Action stop)
            : ProcessStartingState(stateManager)
        {
            protected override Task StartCoreAsync(LauncherBase p)
            {
                stop();
                return base.StartCoreAsync(p);
            }
        }
    }
}
