using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Tests.BidiOverCdpTests
{
    // The CI matrix has no Chrome over WebDriver BiDi run, so these tests launch one themselves.
    public class BidiOverCdpFeaturesTests : PuppeteerBaseTest
    {
        private IBrowser _browser;
        private IPage _page;

        [SetUp]
        public Task LaunchBrowserAsync()
        {
            if (!TestConstants.IsChrome)
            {
                Assert.Ignore("Only Chrome offers CDP over WebDriver BiDi.");
            }

            var options = BidiOptions();
            var hookTimeout = AdjustBrowserLaunchTimeout(options);

            return RunHookAsync(
                async () =>
                {
                    _browser = await LaunchAsync(options, TestConstants.LoggerFactory);
                    _page = await _browser.NewPageAsync();
                },
                hookTimeout
            );
        }

        [TearDown]
        public Task CloseBrowserAsync() =>
            RunHookAsync(async () =>
            {
                if (_browser != null)
                {
                    await _browser.CloseAsync();
                    _browser = null;
                }
            });

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp",
                "BiDi over CDP",
                "should report the CDP endpoint of a launched browser"
            )
        ]
        public async Task ShouldReportTheCdpEndpointOfALaunchedBrowser()
        {
            Assert.That(_browser.WebSocketEndpoint, Does.Contain("/devtools/browser/"));
            Assert.That(_browser.WebSocketEndpoint, Does.Not.EndWith("/session"));

            await using var cdpBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions { BrowserWSEndpoint = _browser.WebSocketEndpoint },
                TestConstants.LoggerFactory
            );
            Assert.That(await cdpBrowser.GetVersionAsync(), Is.Not.Empty);
            cdpBrowser.Disconnect();
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should create CDP sessions")]
        public async Task ShouldCreateCdpSessions()
        {
            var session = await _page.CreateCDPSessionAsync();
            var consoleEvent = new TaskCompletionSource<string>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            session.MessageReceived += (_, e) =>
            {
                if (e.MessageID == "Runtime.consoleAPICalled")
                {
                    consoleEvent.TrySetResult(e.MessageData.GetProperty("type").GetString());
                }
            };

            await session.SendAsync("Runtime.enable");
            await session.SendAsync("Runtime.evaluate", new { expression = "console.log(1)" });

            Assert.That(await consoleEvent.Task, Is.EqualTo("log"));
            await session.DetachAsync();
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should collect coverage")]
        public async Task ShouldCollectCoverage()
        {
            await _page.Coverage.StartJSCoverageAsync();
            await _page.Coverage.StartCSSCoverageAsync();
            await _page.GoToAsync(TestConstants.ServerUrl + "/jscoverage/simple.html");
            var js = await _page.Coverage.StopJSCoverageAsync();
            var css = await _page.Coverage.StopCSSCoverageAsync();

            Assert.That(js, Has.Length.EqualTo(1));
            Assert.That(js[0].Url, Does.Contain("/jscoverage/simple.html"));
            Assert.That(css, Is.Empty);
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should record traces")]
        public async Task ShouldRecordTraces()
        {
            await _page.Tracing.StartAsync();
            await _page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var trace = await _page.Tracing.StopAsync();

            Assert.That(trace, Does.Contain("traceEvents"));
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should use backend node ids")]
        public async Task ShouldUseBackendNodeIds()
        {
            await _page.SetContentAsync("<button>Save</button>");
            await using var button = await _page.QuerySelectorAsync("button");

            Assert.That(await button.BackendNodeIdAsync(), Is.GreaterThan(0));
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should query objects")]
        public async Task ShouldQueryObjects()
        {
            await _page.EvaluateFunctionAsync("() => window.set = new Set(['hello'])");
            await using var prototype = await _page.EvaluateFunctionHandleAsync(
                "() => Set.prototype"
            );
            await using var objects = await _page.QueryObjectsAsync(prototype);

            Assert.That(
                await _page.EvaluateFunctionAsync<int>("objects => objects.length", objects),
                Is.EqualTo(1)
            );
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should emulate client hints")]
        public async Task ShouldEmulateClientHints()
        {
            await _page.SetUserAgentAsync(
                "MockBrowser",
                new UserAgentMetadata
                {
                    Brands = [new UserAgentBrandVersion { Brand = "Mock", Version = "1" }],
                    Platform = "MockOS",
                    PlatformVersion = "1",
                    Architecture = "x86",
                    Model = string.Empty,
                    Mobile = true,
                }
            );
            await _page.GoToAsync(TestConstants.EmptyPage);

            Assert.That(
                await _page.EvaluateExpressionAsync<string>("navigator.userAgentData.platform"),
                Is.EqualTo("MockOS")
            );
            Assert.That(
                await _page.EvaluateExpressionAsync<bool>("navigator.userAgentData.mobile"),
                Is.True
            );
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should report security details")]
        public async Task ShouldReportSecurityDetails()
        {
            var options = BidiOptions();
            options.AcceptInsecureCerts = true;
            await using var browser = await LaunchAsync(options, TestConstants.LoggerFactory);
            await using var page = await browser.NewPageAsync();
            var response = await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            Assert.That(response.SecurityDetails.Protocol, Does.StartWith("TLS"));

            // The test certificate differs per platform: the one CI creates on Windows has no
            // subject alternative names.
            using var certificate = X509CertificateLoader.LoadCertificateFromFile(
                Path.Combine(TestContext.CurrentContext.TestDirectory, "testCert.cer")
            );
            var hasAlternativeNames = certificate.Extensions.Any(extension =>
                extension.Oid.Value == "2.5.29.17"
            );
            Assert.That(
                response.SecurityDetails.SubjectAlternativeNames.Contains("localhost"),
                Is.EqualTo(hasAlternativeNames)
            );
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should emulate offline mode")]
        public async Task ShouldEmulateOfflineMode()
        {
            await _page.SetOfflineModeAsync(true);
            Assert.That(await _page.EvaluateExpressionAsync<bool>("navigator.onLine"), Is.False);

            await _page.SetOfflineModeAsync(false);
            Assert.That(await _page.EvaluateExpressionAsync<bool>("navigator.onLine"), Is.True);
        }

        [
            Test,
            PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should connect to a CDP endpoint")
        ]
        public async Task ShouldConnectToACdpEndpoint()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.Protocol = ProtocolType.Cdp;
            options.Pipe = false;
            await using var cdpBrowser = await LaunchAsync(options, TestConstants.LoggerFactory);
            await using var cdpPage = await cdpBrowser.NewPageAsync();
            await cdpPage.SetContentAsync($"<iframe src='{TestConstants.EmptyPage}'></iframe>");
            var targets = cdpBrowser.Targets().Length;

            var bidiBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = cdpBrowser.WebSocketEndpoint,
                    Protocol = ProtocolType.WebdriverBiDi,
                },
                TestConstants.LoggerFactory
            );
            Assert.That(bidiBrowser.WebSocketEndpoint, Is.EqualTo(cdpBrowser.WebSocketEndpoint));
            var bidiPage = await bidiBrowser.NewPageAsync();
            var session = await bidiPage.CreateCDPSessionAsync();
            var response = await session.SendAsync<JsonElement>(
                "Runtime.evaluate",
                new { expression = "1 + 2", returnByValue = true }
            );
            Assert.That(
                response.GetProperty("result").GetProperty("value").GetInt32(),
                Is.EqualTo(3)
            );
            await bidiPage.CloseAsync();
            // As upstream, disposing a browser we did not launch only disconnects from it.
            await bidiBrowser.DisposeAsync();
            Assert.That(await cdpPage.EvaluateExpressionAsync<int>("1 + 1"), Is.EqualTo(2));

            // The same goes for synchronous disposal, over either protocol.
            foreach (var protocol in new[] { ProtocolType.Cdp, ProtocolType.WebdriverBiDi })
            {
                var connected = await Puppeteer.ConnectAsync(
                    new ConnectOptions
                    {
                        BrowserWSEndpoint = cdpBrowser.WebSocketEndpoint,
                        Protocol = protocol,
                    },
                    TestConstants.LoggerFactory
                );
                connected.Dispose();
                Assert.That(connected.IsConnected, Is.False);
                Assert.That(await cdpPage.EvaluateExpressionAsync<int>("1 + 1"), Is.EqualTo(2));
            }

            // The mapper tab does not stay behind in the browser.
            while (cdpBrowser.Targets().Length != targets)
            {
                await Task.Delay(100);
            }

            Assert.That(cdpBrowser.Targets().Any(target => target.Url == "about:blank"), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp",
                "BiDi over CDP",
                "should stop tracing when the page closes"
            )
        ]
        public async Task ShouldSettleTracingWhenPageCloses()
        {
            await _page.Tracing.StartAsync();
            var stop = _page.Tracing.StopAsync();
            await _page.CloseAsync();

            // The trace may or may not make it out, but the task must not stay pending.
            await Task.WhenAny(stop);
        }

        [Test, PuppeteerTest("puppeteer-sharp", "BiDi over CDP", "should support frame handles")]
        public async Task ShouldSupportSameProcessFramesAndAriaHandles()
        {
            await _page.GoToAsync(TestConstants.EmptyPage);
            var frameTask = _page.WaitForFrameAsync(frame => frame.Url.Contains("button.html"));
            await _page.SetContentAsync(
                $"<button>Save</button><iframe src='{TestConstants.ServerUrl}/input/button.html'></iframe>"
            );
            await frameTask;
            await using var button = await _page.QuerySelectorAsync("::-p-aria(Save)");

            Assert.That(await button.BackendNodeIdAsync(), Is.GreaterThan(0));
        }

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp",
                "BiDi over CDP",
                "should use the WebSocket options for both connection attempts"
            )
        ]
        public async Task ShouldUseTheWebSocketOptionsForBothConnectionAttempts()
        {
            var cdpOptions = TestConstants.DefaultBrowserOptions();
            cdpOptions.Protocol = ProtocolType.Cdp;
            cdpOptions.Pipe = false;
            await using var cdpBrowser = await LaunchAsync(cdpOptions, TestConstants.LoggerFactory);
            var headers = new List<string>();
            var browser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = cdpBrowser.WebSocketEndpoint,
                    Protocol = ProtocolType.WebdriverBiDi,
                    WsOptions = new WsOptions
                    {
                        Headers = new Dictionary<string, string> { ["x-token"] = "secret" },
                    },
                    WebSocketFactory = (uri, options, cancellationToken) =>
                    {
                        headers.Add(options.WsOptions.Headers["x-token"]);
                        return WebSocketTransport.DefaultWebSocketFactory(
                            uri,
                            options,
                            cancellationToken
                        );
                    },
                },
                TestConstants.LoggerFactory
            );
            await browser.DisposeAsync();

            // The pure BiDi attempt, and then CDP.
            Assert.That(headers, Is.EqualTo(new[] { "secret", "secret" }));
        }

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp",
                "BiDi over CDP",
                "should ask the mapper for debug messages only when they are logged"
            )
        ]
        public async Task ShouldAskTheMapperForDebugMessagesOnlyWhenTheyAreLogged()
        {
            Assert.That(
                await MapperDebugBindingsAsync(_browser),
                Is.EqualTo(new[] { "undefined" })
            );

            using var loggerFactory = LoggerFactory.Create(builder =>
                builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new TraceLoggerProvider())
            );
            await using var browser = await LaunchAsync(BidiOptions(), loggerFactory);

            Assert.That(await MapperDebugBindingsAsync(browser), Is.EqualTo(new[] { "function" }));
        }

        private static LaunchOptions BidiOptions()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.Protocol = ProtocolType.WebdriverBiDi;
            options.Pipe = false;
            return options;
        }

        // The type of the debug binding in each mapper tab of the browser.
        private static async Task<List<string>> MapperDebugBindingsAsync(IBrowser browser)
        {
            await using var cdpBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions { BrowserWSEndpoint = browser.WebSocketEndpoint },
                TestConstants.LoggerFactory
            );
            var bindings = new List<string>();

            foreach (var page in await cdpBrowser.PagesAsync())
            {
                if (
                    await page.EvaluateExpressionAsync<string>("typeof window.runMapperInstance")
                    == "function"
                )
                {
                    bindings.Add(
                        await page.EvaluateExpressionAsync<string>("typeof window.sendDebugMessage")
                    );
                }
            }

            cdpBrowser.Disconnect();
            return bindings;
        }

        // Turns the trace level on without keeping the messages.
        private sealed class TraceLoggerProvider : ILoggerProvider
        {
            public ILogger CreateLogger(string categoryName) => new TraceLogger();

            public void Dispose() { }

            private sealed class TraceLogger : ILogger
            {
                public IDisposable BeginScope<TState>(TState state) => null;

                public bool IsEnabled(LogLevel logLevel) => true;

                public void Log<TState>(
                    LogLevel logLevel,
                    EventId eventId,
                    TState state,
                    Exception exception,
                    Func<TState, Exception, string> formatter
                ) { }
            }
        }
    }
}
