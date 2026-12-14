using System.IO;
using System.Linq;
using NUnit.Framework;

namespace PuppeteerSharp.Tests.FirefoxLauncherTests;

public class CleanUserDataDirTests
{
    [Test, Retry(2)]
    public void ShouldRemoveTheUserJsItCreatedInACustomProfile()
    {
        var userDataDir = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "puppeteer-firefox-" + Path.GetRandomFileName())
        );
        try
        {
            using var launcher = new FirefoxLauncher(
                System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName,
                new LaunchOptions { UserDataDir = userDataDir.FullName }
            );
            Assert.That(userDataDir.GetFiles().Select(f => f.Name), Does.Contain("user.js"));

            FirefoxLauncher.CleanUserDataDir(userDataDir.FullName, false);

            Assert.That(userDataDir.GetFileSystemInfos(), Is.Empty);
        }
        finally
        {
            userDataDir.Delete(true);
        }
    }
}
