using System;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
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

    [Test]
    public void DoesNotFailWhenTheLoggerThrows()
    {
        var userDataDir = Directory.CreateTempSubdirectory("puppeteer-firefox-");
        try
        {
            // A directory where prefs.js belongs makes restoring that file fail.
            userDataDir.CreateSubdirectory("prefs.js");
            File.WriteAllText(Path.Combine(userDataDir.FullName, "prefs.js.puppeteer"), "prefs");
            File.WriteAllText(Path.Combine(userDataDir.FullName, "user.js"), "user");

            FirefoxLauncher.CleanUserDataDir(userDataDir.FullName, false, new ThrowingLogger());

            Assert.That(File.Exists(Path.Combine(userDataDir.FullName, "user.js")), Is.False);
        }
        finally
        {
            userDataDir.Delete(true);
        }
    }

    private sealed class ThrowingLogger : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception exception,
            Func<TState, Exception, string> formatter
        ) => throw new InvalidOperationException("logger failed");
    }
}
