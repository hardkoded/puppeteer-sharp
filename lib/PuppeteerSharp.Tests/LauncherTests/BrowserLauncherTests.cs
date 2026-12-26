using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NSubstitute;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.LauncherTests
{
    public class BrowserLauncherTests : PuppeteerBaseTest
    {
        private sealed class ExtensionInstallTestLauncher(IBrowser browser)
            : Launcher(TestConstants.LoggerFactory)
        {
            internal override LauncherBase CreateProcess(
                string executable,
                LaunchOptions options
            ) => new ChromeLauncher(executable, options);

            internal override Task StartProcessAsync(LauncherBase process) => Task.CompletedTask;

            internal override Task<PuppeteerSharp.Cdp.Connection> CreateCdpSocketConnectionAsync(
                LauncherBase process,
                LaunchOptions options
            ) => Task.FromResult<PuppeteerSharp.Cdp.Connection>(null);

            internal override Task<IBrowser> CreateBiDiOverCdpBrowserAsync(
                LauncherBase process,
                PuppeteerSharp.Cdp.Connection cdpConnection,
                LaunchOptions options
            ) => Task.FromResult(browser);
        }

        private static LaunchOptions ExtensionInstallOptions(
            string[] extensions,
            string[] enabledInIncognito = null
        ) =>
            new()
            {
                Browser = SupportedBrowser.Chrome,
                Protocol = ProtocolType.WebdriverBiDi,
                ExecutablePath = Environment.ProcessPath,
                WaitForInitialPage = false,
                EnableExtensions = extensions,
                ExtensionsEnabledInIncognito = enabledInIncognito,
            };

        [
            Test,
            PuppeteerTest(
                "BrowserLauncher.test",
                "BrowserLauncher.launch",
                "rejects targetFilter for Chrome with WebDriver BiDi before launching"
            )
        ]
        public void RejectsTargetFilterForChromeWithWebDriverBiDiBeforeLaunching()
        {
            var launcher = new Launcher(TestConstants.LoggerFactory);
            var options = new LaunchOptions
            {
                Browser = SupportedBrowser.Chrome,
                Protocol = ProtocolType.WebdriverBiDi,
                TargetFilter = _ => true,
            };

            Assert.ThrowsAsync<NotSupportedException>(() => launcher.LaunchAsync(options));
            Assert.That(launcher.Process, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "BrowserLauncher.test",
                "BrowserLauncher.launch",
                "rejects targetFilter for Firefox defaulting to WebDriver BiDi before launching"
            )
        ]
        public void RejectsTargetFilterForFirefoxDefaultingToWebDriverBiDiBeforeLaunching()
        {
            var launcher = new Launcher(TestConstants.LoggerFactory);
            var options = new LaunchOptions
            {
                Browser = SupportedBrowser.Firefox,
                TargetFilter = _ => true,
            };

            Assert.ThrowsAsync<NotSupportedException>(() => launcher.LaunchAsync(options));
            Assert.That(launcher.Process, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "BrowserLauncher.test",
                "BrowserLauncher.launch",
                "awaits enableExtensions installation before resolving"
            )
        ]
        public async Task AwaitsEnableExtensionsInstallationBeforeResolving()
        {
            var firstInstall = new TaskCompletionSource<Extension>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var secondInstall = new TaskCompletionSource<Extension>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var calls = new List<(string Path, bool? EnabledInIncognito)>();

            var browser = Substitute.For<IBrowser>();
            browser
                .InstallExtensionAsync(Arg.Any<string>(), Arg.Any<ExtensionInstallOptions>())
                .Returns(call =>
                {
                    var path = call.ArgAt<string>(0);
                    calls.Add((path, call.ArgAt<ExtensionInstallOptions>(1)?.EnabledInIncognito));
                    return path == "/ext/one" ? firstInstall.Task : secondInstall.Task;
                });

            var launcher = new ExtensionInstallTestLauncher(browser);
            var launchTask = launcher.LaunchAsync(
                ExtensionInstallOptions(["/ext/one", "/ext/two"], ["/ext/two"])
            );

            await Task.Delay(200);
            Assert.That(
                calls,
                Is.EqualTo(new List<(string, bool?)> { ("/ext/one", false), ("/ext/two", true) })
            );
            Assert.That(launchTask.IsCompleted, Is.False);

            firstInstall.SetResult(null);
            await Task.Delay(200);
            Assert.That(launchTask.IsCompleted, Is.False);

            secondInstall.SetResult(null);
            Assert.That(await launchTask, Is.SameAs(browser));
        }

        [
            Test,
            PuppeteerTest(
                "BrowserLauncher.test",
                "BrowserLauncher.launch",
                "closes the browser and rejects if installing enableExtensions fails"
            )
        ]
        public async Task ClosesTheBrowserAndRejectsIfInstallingEnableExtensionsFails()
        {
            var browser = Substitute.For<IBrowser>();
            browser
                .InstallExtensionAsync(Arg.Any<string>(), Arg.Any<ExtensionInstallOptions>())
                .Returns<Task<Extension>>(_ =>
                    throw new InvalidOperationException("install failed")
                );

            var launcher = new ExtensionInstallTestLauncher(browser);

            var exception = Assert.ThrowsAsync<ProcessException>(() =>
                launcher.LaunchAsync(ExtensionInstallOptions(["/ext/bad"]))
            );
            Assert.That(exception!.InnerException!.Message, Does.Contain("install failed"));
            await browser.Received().CloseAsync();
        }
    }
}
