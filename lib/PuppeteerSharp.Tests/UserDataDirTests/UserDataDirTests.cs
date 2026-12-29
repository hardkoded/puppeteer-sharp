using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Linux;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.UserDataDirTests
{
    public class UserDataDirTests : PuppeteerBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "userDataDir.spec",
                "userDataDir",
                "should not launch the browser twice with the same userDataDir with pipe=false"
            )
        ]
        public async Task ShouldNotLaunchBrowserTwiceWithSameUserDataDir()
        {
            using var userDataDir = new TempDirectory();
            var options = TestConstants.DefaultBrowserOptions();
            options.UserDataDir = userDataDir.Path;

            var launcher = new Launcher(TestConstants.LoggerFactory);
            await using var browser = await LaunchAsync(launcher, options);

            // Open a page to make sure its functional.
            await browser.NewPageAsync();
            Assert.That(Directory.GetFiles(userDataDir.Path).Length, Is.GreaterThan(0));

            var secondLauncher = new Launcher(TestConstants.LoggerFactory);
            var exception = Assert.ThrowsAsync<ProcessException>(async () =>
            {
                await using var secondBrowser = await LaunchAsync(secondLauncher, options);
            });
            Assert.That(exception.Message, Does.StartWith("The browser is already running for"));

            await browser.CloseAsync();
        }

        [
            Test,
            PuppeteerTest(
                "userDataDir.spec",
                "userDataDir",
                "should not launch the browser twice with the same userDataDir with pipe=true"
            )
        ]
        public async Task ShouldNotLaunchBrowserTwiceWithSameUserDataDirWithPipe()
        {
            using var userDataDir = new TempDirectory();
            var options = TestConstants.DefaultBrowserOptions();
            options.UserDataDir = userDataDir.Path;
            options.Pipe = true;

            var launcher = new Launcher(TestConstants.LoggerFactory);
            await using var browser = await LaunchAsync(launcher, options);

            // Open a page to make sure its functional.
            await browser.NewPageAsync();
            Assert.That(Directory.GetFiles(userDataDir.Path).Length, Is.GreaterThan(0));

            var secondLauncher = new Launcher(TestConstants.LoggerFactory);
            Assert.ThrowsAsync<ProcessException>(async () =>
            {
                await using var secondBrowser = await LaunchAsync(secondLauncher, options);
            });

            await browser.CloseAsync();
        }

        [
            Test,
            PuppeteerTest(
                "userDataDir.test",
                "userDataDir",
                "should report a timeout when the launched browser holds the profile lock"
            )
        ]
        public void ShouldReportTimeoutWhenLaunchedBrowserHoldsProfileLock()
        {
            using var userDataDir = new TempDirectory();
            var options = TestConstants.DefaultBrowserOptions();
            options.UserDataDir = userDataDir.Path;
            options.Pipe = false;
            options.Timeout = 3000;

            // The browser starts, but it never reports an endpoint because this
            // argument replaces the default --remote-debugging-port.
            options.Args = [.. options.Args ?? [], "--remote-debugging-address=127.0.0.1"];

            var launcher = new Launcher(TestConstants.LoggerFactory);
            var exception = Assert.ThrowsAsync<ProcessTimeoutException>(async () =>
            {
                await using var browser = await LaunchAsync(launcher, options);
            });

            // A launch timeout is a ProcessTimeoutException here, where upstream has a TimeoutError.
            Assert.That(exception.Message, Does.StartWith("Timed out after 3000 ms"));
        }

        [
            Test,
            PuppeteerTest(
                "userDataDir.test",
                "userDataDir",
                "should report a permission error when the userDataDir is not writable"
            )
        ]
        public async Task ShouldReportPermissionErrorWhenUserDataDirIsNotWritable()
        {
            // Windows ignores the read-only bit for the directory owner, and root
            // bypasses the write check entirely, so neither can observe the failure.
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || IsRunningAsRoot())
            {
                Assert.Ignore("Windows and root cannot observe unwritable userDataDir failures.");
            }

            using var userDataDir = new TempDirectory();
            const FileAccessPermissions readOnlyPermissions =
                FileAccessPermissions.UserRead
                | FileAccessPermissions.UserExecute
                | FileAccessPermissions.GroupRead
                | FileAccessPermissions.GroupExecute
                | FileAccessPermissions.OtherRead
                | FileAccessPermissions.OtherExecute;
            const FileAccessPermissions writablePermissions =
                FileAccessPermissions.UserReadWriteExecute
                | FileAccessPermissions.GroupReadWriteExecute
                | FileAccessPermissions.OtherReadWriteExecute;

            var chmodResult = LinuxSysCall.Chmod(userDataDir.Path, readOnlyPermissions);
            Assert.That(chmodResult, Is.EqualTo(0));
            try
            {
                var options = TestConstants.DefaultBrowserOptions();
                options.UserDataDir = userDataDir.Path;

                var launcher = new Launcher(TestConstants.LoggerFactory);
                await using var browser = await LaunchAsync(launcher, options);
                Assert.Fail("Not reached");
            }
            catch (ProcessException ex)
            {
                Assert.That(ex.Message, Does.StartWith("The browser cannot write to"));
            }
            finally
            {
                chmodResult = LinuxSysCall.Chmod(userDataDir.Path, writablePermissions);
                Assert.That(chmodResult, Is.EqualTo(0));
            }
        }

        private static bool IsRunningAsRoot()
        {
            if (
                !RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                && !RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            )
            {
                return false;
            }

            return getuid() == 0;
        }

        [DllImport("libc")]
        private static extern uint getuid();
    }
}
