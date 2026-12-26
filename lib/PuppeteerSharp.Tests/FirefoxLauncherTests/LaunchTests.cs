using System;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.FirefoxLauncherTests
{
    public class LaunchTests : PuppeteerBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "FirefoxLauncher.test",
                "FirefoxLauncher launch",
                "should remove the temporary profile when pipe connections are rejected"
            )
        ]
        public void ShouldRemoveTheTemporaryProfileWhenPipeConnectionsAreRejected()
        {
            var launcher = new ProfileRecordingLauncher();
            var options = new LaunchOptions
            {
                Browser = SupportedBrowser.Firefox,
                ExecutablePath = Environment.ProcessPath,
                Args = ["--remote-debugging-pipe"],
            };

            var exception = Assert.ThrowsAsync<PuppeteerException>(() =>
                launcher.LaunchAsync(options)
            );

            Assert.That(
                exception!.Message,
                Does.Contain("Pipe connections are not supported with Firefox and WebDriver BiDi")
            );
            Assert.That(launcher.TemporaryProfile, Is.Not.Null);
            Assert.That(launcher.TemporaryProfile, Does.Not.Exist);
        }

        private sealed class ProfileRecordingLauncher() : Launcher(TestConstants.LoggerFactory)
        {
            public string TemporaryProfile { get; private set; }

            internal override LauncherBase CreateProcess(string executable, LaunchOptions options)
            {
                var process = base.CreateProcess(executable, options);
                TemporaryProfile = process.TempUserDataDir?.Path;
                return process;
            }

            // Nothing is started if the launch is not rejected.
            internal override Task StartProcessAsync(LauncherBase process) =>
                throw new InvalidOperationException("The pipe argument was not rejected");
        }
    }
}
