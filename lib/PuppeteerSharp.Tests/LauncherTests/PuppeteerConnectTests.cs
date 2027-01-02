using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using PuppeteerSharp.BrowserData;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Tests.LauncherTests
{
    public class PuppeteerConnectTests : PuppeteerBrowserBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should not modify the connect options",
                Timeout = 30_000
            )
        ]
        public async Task ShouldNotModifyTheConnectOptions()
        {
            var options = new ConnectOptions()
            {
                BrowserWSEndpoint = Browser.WebSocketEndpoint,
                Protocol = ((Browser)Browser).Protocol,
            };
            var expectedEndpoint = options.BrowserWSEndpoint;
            var expectedProtocol = options.Protocol;

            await using var browser = await Puppeteer.ConnectAsync(
                options,
                TestConstants.LoggerFactory
            );

            Assert.That(options.BrowserWSEndpoint, Is.EqualTo(expectedEndpoint));
            Assert.That(options.Protocol, Is.EqualTo(expectedProtocol));
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should be able to connect multiple times to the same browser",
                Timeout = 30_000
            )
        ]
        public async Task ShouldBeAbleToConnectMultipleTimesToSameBrowser()
        {
            var options = new ConnectOptions()
            {
                BrowserWSEndpoint = Browser.WebSocketEndpoint,
                Protocol = ((Browser)Browser).Protocol,
            };
            await using var browser = await Puppeteer.ConnectAsync(
                options,
                TestConstants.LoggerFactory
            );
            await using (var page = await browser.NewPageAsync())
            {
                var response = await page.EvaluateExpressionAsync<int>("7 * 8");
                Assert.That(response, Is.EqualTo(56));
            }

            await using (var originalPage = await Browser.NewPageAsync())
            {
                var response = await originalPage.EvaluateExpressionAsync<int>("7 * 6");
                Assert.That(response, Is.EqualTo(42));
            }
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should be able to close remote browser",
                Timeout = 30_000
            )
        ]
        public async Task ShouldBeAbleToCloseRemoteBrowser()
        {
            await using var originalBrowser = await LaunchAsync(
                TestConstants.DefaultBrowserOptions()
            );
            await using var remoteBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions { BrowserWSEndpoint = originalBrowser.WebSocketEndpoint }
            );
            var tcsDisconnected = new TaskCompletionSource<bool>();

            originalBrowser.Disconnected += (_, _) => tcsDisconnected.TrySetResult(true);
            await Task.WhenAll(tcsDisconnected.Task, remoteBrowser.CloseAsync());
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should support acceptInsecureCerts option",
                Timeout = 30_000
            )
        ]
        public async Task ShouldSupportAcceptInsecureCertsOption()
        {
            await using var originalBrowser = await LaunchAsync(
                TestConstants.DefaultBrowserOptions()
            );
            await using var browser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = originalBrowser.WebSocketEndpoint,
                    AcceptInsecureCerts = true,
                    Protocol = ((Browser)Browser).Protocol,
                }
            );
            await using var page = await browser.NewPageAsync();
            var requestTask = HttpsServer.WaitForRequest("/empty.html", request =>
                request?.HttpContext.Features.Get<ITlsHandshakeFeature>()?.Protocol
            );
            var responseTask = page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            await Task.WhenAll(requestTask, responseTask).WithTimeout(Puppeteer.DefaultTimeout);

            var response = responseTask.Result;
            Assert.That(response.Ok, Is.True);
            Assert.That(response.SecurityDetails, Is.Not.Null);
            Assert.That(
                TestUtils.CurateProtocol(response.SecurityDetails.Protocol),
                Is.EqualTo(TestUtils.CurateProtocol(requestTask.Result.ToString()))
            );
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should forward headers when connecting with browserURL",
                Timeout = 30_000
            )
        ]
        public async Task ShouldForwardHeadersWhenConnectingWithBrowserURL()
        {
            const string authorizationHeader = "Bearer forwarded-token";
            string webSocketAuthorizationHeader = null;
            Server.SetRoute("/json/version", async context =>
            {
                context.Response.ContentType = "application/json";
                await context
                    .Response.WriteAsync(
                        JsonSerializer.Serialize(
                            new { webSocketDebuggerUrl = Browser.WebSocketEndpoint }
                        )
                    )
                    .ConfigureAwait(false);
            });
            var requestHeaderTask = Server.WaitForRequest("/json/version", request =>
                request.Headers["Authorization"].ToString()
            );

            await using var connectedBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserURL = TestConstants.ServerUrl,
                    WsOptions = new WsOptions
                    {
                        Headers = new Dictionary<string, string>
                        {
                            ["Authorization"] = authorizationHeader,
                        },
                    },
                    WebSocketFactory = async (uri, socketOptions, cancellationToken) =>
                    {
                        webSocketAuthorizationHeader = ConnectionOptionsHelper
                            .GetEffectiveHeaders(socketOptions)
                            ?["Authorization"];
                        return await WebSocketTransport
                            .DefaultWebSocketFactory(uri, socketOptions, cancellationToken)
                            .ConfigureAwait(false);
                    },
                    Protocol = ((Browser)Browser).Protocol,
                }
            );

            Assert.That(await requestHeaderTask, Is.EqualTo(authorizationHeader));
            Assert.That(webSocketAuthorizationHeader, Is.EqualTo(authorizationHeader));
        }

        [
            Test,
            PuppeteerTest(
                "BrowserConnector.test",
                "BrowserConnector _connectToBrowser",
                "should reject targetFilter for WebDriver BiDi without opening or closing caller transport"
            )
        ]
        public void ShouldRejectTargetFilterForWebDriverBiDiWithoutOpeningOrClosingCallerTransport()
        {
            Assert.ThrowsAsync<NotSupportedException>(() =>
                Puppeteer.ConnectAsync(
                    new ConnectOptions
                    {
                        BrowserWSEndpoint = "ws://localhost:1234",
                        Protocol = ProtocolType.WebdriverBiDi,
                        TargetFilter = _ => true,
                    },
                    TestConstants.LoggerFactory
                )
            );

            using var transport = new FailingSendTransport(new InvalidOperationException());
            Assert.ThrowsAsync<NotSupportedException>(() =>
                Puppeteer.ConnectAsync(
                    new ConnectOptions
                    {
                        Transport = transport,
                        Protocol = ProtocolType.WebdriverBiDi,
                        TargetFilter = _ => true,
                    },
                    TestConstants.LoggerFactory
                )
            );
            Assert.That(transport.DisposeCount, Is.Zero);
        }

        [
            Test,
            PuppeteerTest(
                "BrowserConnector.test",
                "BrowserConnector _connectToBrowser",
                "closes only its own transport when initialization fails"
            )
        ]
        public void ShouldCloseOnlyItsOwnTransportWhenInitializationFails()
        {
            var error = new InvalidOperationException("Failed to send the first command");
            using var transport = new FailingSendTransport(error);

            var exception = Assert.ThrowsAsync<ProcessException>(() =>
                Puppeteer.ConnectAsync(
                    new ConnectOptions
                    {
                        BrowserWSEndpoint = "ws://localhost:1234",
                        TransportFactory = (_, _, _) =>
                            Task.FromResult<IConnectionTransport>(transport),
                    },
                    TestConstants.LoggerFactory
                )
            );
            Assert.That(exception.InnerException, Is.SameAs(error));
            Assert.That(transport.DisposeCount, Is.EqualTo(1));
            var stopReadingCount = transport.StopReadingCount;

            exception = Assert.ThrowsAsync<ProcessException>(() =>
                Puppeteer.ConnectAsync(
                    new ConnectOptions { Transport = transport },
                    TestConstants.LoggerFactory
                )
            );
            Assert.That(exception.InnerException, Is.SameAs(error));
            Assert.That(transport.DisposeCount, Is.EqualTo(1));
            Assert.That(transport.StopReadingCount, Is.EqualTo(stopReadingCount));
        }

        [
            Test,
            PuppeteerTest(
                "BrowserConnector.test",
                "BrowserConnector _connectToBrowser",
                "reports permission denied when reading DevToolsActivePort fails with EPERM or EACCES"
            )
        ]
        public void ShouldReportPermissionDeniedWhenReadingDevToolsActivePortFails()
        {
            // EPERM and EACCES are both an UnauthorizedAccessException in .NET.
            var fsError = new UnauthorizedAccessException("operation not permitted");

            var exception = Assert.ThrowsAsync<ProcessException>(() =>
                Puppeteer.ConnectAsync(
                    new ConnectOptions
                    {
                        Channel = ChromeReleaseChannel.Stable,
                        ReadFile = _ => Task.FromException<string>(fsError),
                    },
                    TestConstants.LoggerFactory
                )
            );

            Assert.That(
                exception!.Message,
                Does.Match(
                    @"^Could not read DevToolsActivePort for chrome at .*DevToolsActivePort: permission denied\z"
                )
            );
            Assert.That(exception.InnerException, Is.SameAs(fsError));
        }

        [
            Test,
            PuppeteerTest(
                "BrowserConnector.test",
                "BrowserConnector _connectToBrowser",
                "reports not found DevToolsActivePort when reading fails with ENOENT"
            )
        ]
        public void ShouldReportNotFoundDevToolsActivePortWhenReadingFails()
        {
            var enoentError = new FileNotFoundException("no such file or directory");

            var exception = Assert.ThrowsAsync<ProcessException>(() =>
                Puppeteer.ConnectAsync(
                    new ConnectOptions
                    {
                        Channel = ChromeReleaseChannel.Stable,
                        ReadFile = _ => Task.FromException<string>(enoentError),
                    },
                    TestConstants.LoggerFactory
                )
            );

            Assert.That(
                exception!.Message,
                Does.Match(
                    @"^Could not find DevToolsActivePort for chrome at .*DevToolsActivePort\z"
                )
            );
            Assert.That(exception.InnerException, Is.SameAs(enoentError));
        }

        [
            Test,
            PuppeteerTest(
                "BrowserConnector.test.ts",
                "BrowserConnector getWSEndpoint via browserURL",
                "rewrites browser URLs to the version endpoint"
            )
        ]
        public void ShouldRewriteBrowserURLsToTheVersionEndpoint()
        {
            Assert.That(
                Launcher.GetWSEndpointURL("http://localhost:1234/t/session/?token=secret#ignored"),
                Is.EqualTo("http://localhost:1234/t/session/json/version?token=secret")
            );
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should support targetFilter option",
                Timeout = 30_000
            )
        ]
        public async Task ShouldSupportTargetFilter()
        {
            await using var browser = await LaunchAsync(
                TestConstants.DefaultBrowserOptions(),
                TestConstants.LoggerFactory
            );
            var page1 = await browser.NewPageAsync();
            await page1.GoToAsync(TestConstants.EmptyPage);

            var page2 = await browser.NewPageAsync();
            await page2.GoToAsync(TestConstants.EmptyPage + "?should-be-ignored");

            var remoteBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = browser.WebSocketEndpoint,
                    TargetFilter = target => !target.Url.Contains("should-be-ignored"),
                    Protocol = ((Browser)browser).Protocol,
                },
                TestConstants.LoggerFactory
            );

            var pages = await remoteBrowser.PagesAsync();

            Assert.That(
                pages.Select(p => p.Url).OrderBy(t => t),
                Is.EqualTo(new[] { "about:blank", TestConstants.EmptyPage })
            );

            await page2.CloseAsync();
            await page1.CloseAsync();
            remoteBrowser.Disconnect();
            await browser.CloseAsync();
        }

        [Test, Ignore("previously not marked as a test")]
        public async Task ShouldBeAbleToSetBrowserPropertiesUsingConnectOptions()
        {
            var initActionExecuted = false;
            var options = new ConnectOptions
            {
                BrowserWSEndpoint = Browser.WebSocketEndpoint,
                InitAction = _ =>
                {
                    initActionExecuted = true;
                },
            };
            var browser = await Puppeteer.ConnectAsync(options, TestConstants.LoggerFactory);

            Assert.That(initActionExecuted, Is.True);

            await browser.CloseAsync();
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should be able to connect to a browser with no page targets",
                Timeout = 30_000
            )
        ]
        public async Task ShouldBeAbleToConnectToABrowserWithNoPageTargets()
        {
            await using var browser = await LaunchAsync(
                TestConstants.DefaultBrowserOptions(),
                TestConstants.LoggerFactory
            );

            var pages = await browser.PagesAsync();
            await Task.WhenAll(pages.Select(page => page.CloseAsync()));

            await using var remoteBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = browser.WebSocketEndpoint,
                    Protocol = ((Browser)browser).Protocol,
                }
            );

            var disconnectedTask = WaitForBrowserDisconnect(browser);
            await Task.WhenAll(disconnectedTask, remoteBrowser.CloseAsync());
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should be able to reconnect to a disconnected browser",
                Timeout = 30_000
            )
        ]
        public async Task ShouldBeAbleToReconnectToADisconnectedBrowser()
        {
            await using var originalBrowser = await LaunchAsync(
                TestConstants.DefaultBrowserOptions(),
                TestConstants.LoggerFactory
            );
            var options = new ConnectOptions()
            {
                BrowserWSEndpoint = originalBrowser.WebSocketEndpoint,
                Protocol = ((Browser)originalBrowser).Protocol,
            };

            var url = TestConstants.ServerUrl + "/frames/nested-frames.html";
            var page = await originalBrowser.NewPageAsync();
            await page.GoToAsync(url);

            originalBrowser.Disconnect();

            await using var browser = await Puppeteer.ConnectAsync(
                options,
                TestConstants.LoggerFactory
            );
            var pages = (await browser.PagesAsync()).ToList();
            var restoredPage = pages.FirstOrDefault(x => x.Url == url);
            Assert.That(restoredPage, Is.Not.Null);
            var frameDump = await FrameUtils.DumpFramesAsync(restoredPage.MainFrame);
            Assert.That(frameDump, Is.EqualTo(TestConstants.NestedFramesDumpResult));
            var response = await restoredPage.EvaluateExpressionAsync<int>("7 * 8");
            Assert.That(response, Is.EqualTo(56));
            await browser.CloseAsync();
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should be able to connect to the same page simultaneously",
                Timeout = 30_000
            )
        ]
        public async Task ShouldBeAbleToConnectToTheSamePageSimultaneously()
        {
            await using var browserOne = await LaunchAsync(new LaunchOptions());
            await using var browserTwo = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = browserOne.WebSocketEndpoint,
                    Protocol = ((Browser)browserOne).Protocol,
                }
            );
            var tcs = new TaskCompletionSource<IPage>();
            async void TargetCreated(object sender, TargetChangedArgs e)
            {
                // With CDP, the "tab" target is created before its "page" target.
                if (e.Target.Type != TargetType.Page)
                {
                    return;
                }

                browserOne.TargetCreated -= TargetCreated;
                tcs.TrySetResult(await e.Target.PageAsync());
            }
            browserOne.TargetCreated += TargetCreated;
            var page2Task = browserTwo.NewPageAsync();

            await Task.WhenAll(tcs.Task, page2Task);
            var page1 = tcs.Task.Result;
            var page2 = page2Task.Result;

            Assert.That(await page1.EvaluateExpressionAsync<int>("7 * 8"), Is.EqualTo(56));
            Assert.That(await page2.EvaluateExpressionAsync<int>("7 * 6"), Is.EqualTo(42));
        }

        [
            Test,
            PuppeteerTest(
                "launcher.spec",
                "Launcher specs Puppeteer Puppeteer.connect",
                "should be able to reconnect",
                Timeout = 30_000
            )
        ]
        public async Task ShouldBeAbleToReconnect()
        {
            var browserOne = await LaunchAsync(new LaunchOptions());
            var browserWSEndpoint = browserOne.WebSocketEndpoint;
            var page1 = await browserOne.NewPageAsync();
            await page1.GoToAsync(TestConstants.EmptyPage);
            browserOne.Disconnect();

            var browserTwo = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = browserWSEndpoint,
                    Protocol = ((Browser)browserOne).Protocol,
                }
            );

            var pages = await browserTwo.PagesAsync();
            var pageTwo = pages.First(page => page.Url == TestConstants.EmptyPage);
            await pageTwo.ReloadAsync();
            var bodyHandle = await pageTwo.WaitForSelectorAsync(
                "body",
                new WaitForSelectorOptions { Timeout = 10000 }
            );
            await bodyHandle.DisposeAsync();
            await browserTwo.CloseAsync();
        }

        [Test, Ignore("previously not marked as a test")]
        public async Task ShouldSupportCustomWebSocket()
        {
            var customSocketCreated = false;
            var options = new ConnectOptions()
            {
                BrowserWSEndpoint = Browser.WebSocketEndpoint,
                WebSocketFactory = (uri, socketOptions, cancellationToken) =>
                {
                    customSocketCreated = true;
                    return WebSocketTransport.DefaultWebSocketFactory(
                        uri,
                        socketOptions,
                        cancellationToken
                    );
                },
            };

            await using (await Puppeteer.ConnectAsync(options, TestConstants.LoggerFactory))
            {
                Assert.That(customSocketCreated, Is.True);
            }
        }

        [Test, Ignore("previously not marked as a test")]
        public async Task ShouldSupportCustomTransport()
        {
            var customTransportCreated = false;
            var options = new ConnectOptions()
            {
                BrowserWSEndpoint = Browser.WebSocketEndpoint,
                TransportFactory = (url, opt, cancellationToken) =>
                {
                    customTransportCreated = true;
                    return WebSocketTransport.DefaultTransportFactory(url, opt, cancellationToken);
                },
            };

            await using (await Puppeteer.ConnectAsync(options, TestConstants.LoggerFactory))
            {
                Assert.That(customTransportCreated, Is.True);
            }
        }

        private sealed class FailingSendTransport(Exception error) : IConnectionTransport
        {
            public event EventHandler<TransportClosedEventArgs> Closed
            {
                add { }
                remove { }
            }

            public event EventHandler<MessageReceivedEventArgs> MessageReceived
            {
                add { }
                remove { }
            }

            public int DisposeCount { get; private set; }

            public int StopReadingCount { get; private set; }

            public bool IsClosed => false;

            public void StopReading() => StopReadingCount++;

            public Task SendAsync(byte[] message) => throw error;

            public void Dispose() => DisposeCount++;
        }
    }
}
