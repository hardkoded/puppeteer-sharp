using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Tests.WaitTaskTests
{
    public sealed class FrameWaitForFunctionTests : PuppeteerPageBaseTest, IDisposable
    {
        private PollerInterceptor _pollerInterceptor;

        public FrameWaitForFunctionTests()
        {
            DefaultOptions = TestConstants.DefaultBrowserOptions();

            // Set up a custom TransportFactory to intercept sent messages
            // Some of the tests require making assertions after a WaitForFunction has
            // started, but before it has resolved. We detect that reliably by
            // listening to the message that is sent to start polling.
            // This might not be an issue in upstream puppeteer.js, or may be highly unlikely,
            // due to differences between node.js's task scheduler and .net's.
            DefaultOptions.TransportFactory = async (url, options, cancellationToken) =>
            {
                _pollerInterceptor = new PollerInterceptor(
                    await WebSocketTransport.DefaultTransportFactory(
                        url,
                        options,
                        cancellationToken
                    )
                );
                return _pollerInterceptor;
            };
        }

        public void Dispose()
        {
            _pollerInterceptor?.Dispose();
        }

        [TestCase("raf")]
        [TestCase("mutation")]
        [TestCase("10")]
        [PuppeteerTest(
            "waittask.spec",
            "waittask specs Frame.waitForFunction",
            "should not poll after timing out during raf poller creation"
        )]
        [PuppeteerTest(
            "waittask.spec",
            "waittask specs Frame.waitForFunction",
            "should not poll after timing out during mutation poller creation"
        )]
        [PuppeteerTest(
            "waittask.spec",
            "waittask specs Frame.waitForFunction",
            "should not poll after timing out during 10 poller creation"
        )]
        public async Task ShouldNotPollAfterTimingOutDuringPollerCreation(string polling)
        {
            await Page.EvaluateFunctionAsync("() => { globalThis.__pollCalls = 0; }");
            var blocking = Page.EvaluateFunctionAsync(
                @"() => {
                const deadline = performance.now() + 300;
                while (performance.now() < deadline) {
                }
            }"
            );
            var options = new WaitForFunctionOptions { Timeout = 50 };
            if (polling == "10")
            {
                options.PollingInterval = 10;
            }
            else
            {
                options.Polling =
                    polling == "raf"
                        ? WaitForFunctionPollingOption.Raf
                        : WaitForFunctionPollingOption.Mutation;
            }

            Assert.ThrowsAsync<WaitTaskTimeoutException>(() =>
                Page.WaitForFunctionAsync(
                    "() => { ++globalThis.__pollCalls; return false; }",
                    options
                )
            );
            await blocking;
            var calls = await Page.EvaluateFunctionAsync<int>("() => globalThis.__pollCalls");
            await Page.EvaluateFunctionAsync(
                @"async () => {
                document.body.append(document.createElement('div'));
                await new Promise(resolve => setTimeout(resolve, 100));
            }"
            );
            Assert.That(
                await Page.EvaluateFunctionAsync<int>("() => globalThis.__pollCalls"),
                Is.EqualTo(calls)
            );
            Assert.That(calls, Is.EqualTo(0));
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should work when resolved right before execution context disposal"
            )
        ]
        public async Task ShouldWorkWhenResolvedRightBeforeExecutionContextDisposal()
        {
            await Page.EvaluateFunctionOnNewDocumentAsync("() => window.__RELOADED = true");
            await Page.WaitForFunctionAsync(
                @"() =>
            {
                if (!window.__RELOADED) {
                    window.location.reload();
                    return false;
                }
                return true;
            }"
            );
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should poll on interval"
            )
        ]
        public async Task ShouldPollOnInterval()
        {
            var startTime = DateTime.UtcNow;
            var polling = 100;
            var startedPolling = _pollerInterceptor?.WaitForStartPollingAsync();
            var watchdog = Page.WaitForFunctionAsync(
                "() => {console.log(window.__FOO); return window.__FOO === 'hit';}",
                new WaitForFunctionOptions { PollingInterval = polling }
            );
            if (startedPolling != null)
            {
                await startedPolling;
            }

            await Page.EvaluateFunctionAsync(
                "() => { setTimeout(() => { window.__FOO = 'hit'; }, 50); }"
            );
            await watchdog;

            Assert.That(
                (DateTime.UtcNow - startTime).TotalMilliseconds,
                Is.GreaterThan(polling / 2)
            );
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should poll on interval async"
            )
        ]
        public async Task ShouldPollOnIntervalAsync()
        {
            var startTime = DateTime.UtcNow;
            var polling = 1000;
            var startedPolling = _pollerInterceptor?.WaitForStartPollingAsync();
            var watchdog = Page.WaitForFunctionAsync(
                "async () => window.__FOO === 'hit'",
                new WaitForFunctionOptions { PollingInterval = polling }
            );
            if (startedPolling != null)
            {
                await startedPolling;
            }

            await Page.EvaluateFunctionAsync(
                "async () => { setTimeout(() => { window.__FOO = 'hit'; }, 50); }"
            );
            await watchdog;
            Assert.That(
                (DateTime.UtcNow - startTime).TotalMilliseconds,
                Is.GreaterThan(polling / 2)
            );
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should poll on mutation"
            )
        ]
        public async Task ShouldPollOnMutation()
        {
            var success = false;
            var startedPolling = _pollerInterceptor?.WaitForStartPollingAsync();
            var watchdog = Page.WaitForFunctionAsync(
                    "() => window.__FOO === 'hit'",
                    new WaitForFunctionOptions { Polling = WaitForFunctionPollingOption.Mutation }
                )
                .ContinueWith(_ => success = true);
            if (startedPolling != null)
            {
                await startedPolling;
            }

            await Page.EvaluateExpressionAsync("window.__FOO = 'hit'");
            Assert.That(success, Is.False);
            await Page.EvaluateExpressionAsync(
                "document.body.appendChild(document.createElement('div'))"
            );
            await watchdog;
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should poll on mutation async"
            )
        ]
        public async Task ShouldPollOnMutationAsync()
        {
            var success = false;
            var startedPolling = _pollerInterceptor?.WaitForStartPollingAsync();
            var watchdog = Page.WaitForFunctionAsync(
                    "async () => window.__FOO === 'hit'",
                    new WaitForFunctionOptions { Polling = WaitForFunctionPollingOption.Mutation }
                )
                .ContinueWith(_ => success = true);
            if (startedPolling != null)
            {
                await startedPolling;
            }

            await Page.EvaluateFunctionAsync("async () => window.__FOO = 'hit'");
            Assert.That(success, Is.False);
            await Page.EvaluateExpressionAsync(
                "document.body.appendChild(document.createElement('div'))"
            );
            await watchdog;
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should poll on mutation of a text node"
            )
        ]
        public async Task ShouldPollOnMutationOfATextNode()
        {
            await Page.SetContentAsync("<div>pending</div>");
            var startedPolling = _pollerInterceptor?.WaitForStartPollingAsync();
            var watchdog = Page.WaitForFunctionAsync(
                "() => document.querySelector('div').textContent === 'done'",
                new WaitForFunctionOptions { Polling = WaitForFunctionPollingOption.Mutation }
            );
            if (startedPolling != null)
            {
                await startedPolling;
            }

            Assert.That(await Task.WhenAny(watchdog, Task.Delay(40)), Is.Not.SameAs(watchdog));
            await Page.EvaluateFunctionAsync(
                "() => { document.querySelector('div').firstChild.nodeValue = 'done'; }"
            );
            await watchdog;
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should poll on raf"
            )
        ]
        public async Task ShouldPollOnRaf()
        {
            var watchdog = Page.WaitForFunctionAsync(
                "() => window.__FOO === 'hit'",
                new WaitForFunctionOptions { Polling = WaitForFunctionPollingOption.Raf }
            );
            await Page.EvaluateExpressionAsync("window.__FOO = 'hit'");
            await watchdog;
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should poll on raf async"
            )
        ]
        public async Task ShouldPollOnRafAsync()
        {
            var watchdog = Page.WaitForFunctionAsync(
                "async () => window.__FOO === 'hit'",
                new WaitForFunctionOptions { Polling = WaitForFunctionPollingOption.Raf }
            );
            await Page.EvaluateFunctionAsync("async () => (globalThis.__FOO = 'hit')");
            await watchdog;
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should work with strict CSP policy"
            )
        ]
        public async Task ShouldWorkWithStrictCSPPolicy()
        {
            Server.SetCSP("/empty.html", "script-src " + TestConstants.ServerUrl);
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Task.WhenAll(
                Page.WaitForFunctionAsync(
                    "() => window.__FOO === 'hit'",
                    new WaitForFunctionOptions { Polling = WaitForFunctionPollingOption.Raf }
                ),
                Page.EvaluateExpressionAsync("window.__FOO = 'hit'")
            );
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should throw negative polling interval"
            )
        ]
        public void ShouldThrowNegativePollingInterval()
        {
            var exception = Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                Page.WaitForFunctionAsync(
                    "() => !!document.body",
                    new WaitForFunctionOptions { PollingInterval = -10 }
                )
            );

            Assert.That(exception.Message, Does.Contain("Cannot poll with non-positive interval"));
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should return the success value as a JSHandle"
            )
        ]
        public async Task ShouldReturnTheSuccessValueAsAJsHandle() =>
            Assert.That(
                await (await Page.WaitForFunctionAsync("() => 5")).JsonValueAsync<int>(),
                Is.EqualTo(5)
            );

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should return the window as a success value"
            )
        ]
        public async Task ShouldReturnTheWindowAsASuccessValue() =>
            Assert.That(await Page.WaitForFunctionAsync("() => window"), Is.Not.Null);

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should accept ElementHandle arguments"
            )
        ]
        public async Task ShouldAcceptElementHandleArguments()
        {
            await Page.SetContentAsync("<div></div>");
            var div = await Page.QuerySelectorAsync("div");
            var resolved = false;
            var waitForFunction = Page.WaitForFunctionAsync(
                    "element => !element.parentElement",
                    div
                )
                .ContinueWith(_ => resolved = true);
            Assert.That(resolved, Is.False);
            await Page.EvaluateFunctionAsync("element => element.remove()", div);
            await waitForFunction;
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should respect timeout"
            )
        ]
        public void ShouldRespectTimeout()
        {
            var exception = Assert.ThrowsAsync<WaitTaskTimeoutException>(() =>
                Page.WaitForExpressionAsync("false", new WaitForFunctionOptions { Timeout = 10 })
            );

            Assert.That(exception.Message, Does.Contain("Waiting failed: 10ms exceeded"));
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should respect default timeout"
            )
        ]
        public void ShouldRespectDefaultTimeout()
        {
            Page.DefaultTimeout = 1;
            var exception = Assert.ThrowsAsync<WaitTaskTimeoutException>(() =>
                Page.WaitForExpressionAsync("false")
            );

            Assert.That(exception.Message, Does.Contain("Waiting failed: 1ms exceeded"));
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should disable timeout when its set to 0"
            )
        ]
        public async Task ShouldDisableTimeoutWhenItsSetTo0()
        {
            var watchdog = Page.WaitForFunctionAsync(
                @"() => {
                window.__counter = (window.__counter || 0) + 1;
                return window.__injected;
            }",
                new WaitForFunctionOptions { Timeout = 0, PollingInterval = 10 }
            );
            await Page.WaitForFunctionAsync("() => window.__counter > 10");
            await Page.EvaluateExpressionAsync("window.__injected = true");
            await watchdog;
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should survive cross-process navigation"
            )
        ]
        public async Task ShouldSurviveCrossProcessNavigation()
        {
            var fooFound = false;
            var waitForFunction = Page.WaitForExpressionAsync("window.__FOO === 1")
                .ContinueWith(_ => fooFound = true);
            await Page.GoToAsync(TestConstants.EmptyPage);
            Assert.That(fooFound, Is.False);
            await Page.ReloadAsync();
            Assert.That(fooFound, Is.False);
            await Page.GoToAsync(TestConstants.CrossProcessUrl + "/grid.html");
            Assert.That(fooFound, Is.False);
            await Page.EvaluateExpressionAsync("window.__FOO = 1");
            await waitForFunction;
            Assert.That(fooFound, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should survive navigations"
            )
        ]
        public async Task ShouldSurviveNavigations()
        {
            var watchdog = Page.WaitForFunctionAsync("() => window.__done");
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.GoToAsync(TestConstants.ServerUrl + "/consolelog.html");
            await Page.EvaluateFunctionAsync("() => window.__done = true");
            await watchdog;
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should be cancellable"
            )
        ]
        public async Task ShouldBeCancellable()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            using var cts = new CancellationTokenSource();
            var task = Page.WaitForFunctionAsync(
                "() => window.__done",
                new WaitForFunctionOptions { CancellationToken = cts.Token }
            );
            cts.Cancel();
            var exception = Assert.ThrowsAsync<OperationCanceledException>(() => task);
            Assert.That(exception.Message, Does.Contain("cancelled"));
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "can start multiple tasks without node warnings"
            )
        ]
        public async Task CanStartMultipleTasksWithoutIssues()
        {
            using var cts = new CancellationTokenSource();
            for (var i = 0; i < 2; i++)
            {
                await Page.WaitForFunctionAsync(
                    "() => true",
                    new WaitForFunctionOptions { CancellationToken = cts.Token }
                );
            }

            // If we got here without exceptions, the test passed.
            // This is the .NET equivalent of the upstream test that verifies
            // no Node.js MaxListeners warnings are emitted when starting
            // multiple wait tasks with an AbortSignal.
        }

        [
            Test,
            PuppeteerTest(
                "waittask.spec",
                "waittask specs Frame.waitForFunction",
                "should reject at once when the signal is already aborted"
            )
        ]
        public void ShouldRejectAtOnceWhenTheSignalIsAlreadyAborted()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.ThrowsAsync<OperationCanceledException>(() =>
                Page.WaitForFunctionAsync(
                    "() => false",
                    new WaitForFunctionOptions { CancellationToken = cts.Token }
                )
            );
        }
    }
}
