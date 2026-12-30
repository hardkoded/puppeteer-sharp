using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.CDPSessionTests
{
    public class CreateCDPSessionTests : PuppeteerPageBaseTest
    {
        [Test, PuppeteerTest("CDPSession.spec", "Target.createCDPSession", "should work")]
        public async Task ShouldWork()
        {
            var client = await Page.CreateCDPSessionAsync();

            await Task.WhenAll(
                client.SendAsync("Runtime.enable"),
                client.SendAsync(
                    "Runtime.evaluate",
                    new RuntimeEvaluateRequest { Expression = "window.foo = 'bar'" }
                )
            );
            var foo = await Page.EvaluateExpressionAsync<string>("window.foo");
            Assert.That(foo, Is.EqualTo("bar"));
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should keep the page when one of two concurrent sessions detaches"
            )
        ]
        public async Task ShouldKeepThePageWhenOneOfTwoConcurrentSessionsDetaches()
        {
            var sessions = await Task.WhenAll(
                Page.CreateCDPSessionAsync(),
                Page.CreateCDPSessionAsync()
            );
            await sessions[1].DetachAsync();
            await sessions[0].DetachAsync();

            Assert.That(await Context.PagesAsync(), Does.Contain(Page));
            Assert.That(await Page.EvaluateFunctionAsync<int>("() => 1"), Is.EqualTo(1));
        }

        [Test, PuppeteerTest("CDPSession.spec", "Target.createCDPSession", "should send events")]
        public async Task ShouldSendEvents()
        {
            var client = await Page.CreateCDPSessionAsync();
            await client.SendAsync("Network.enable");
            var events = new List<object>();
            var eventReceived = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            client.MessageReceived += (_, e) =>
            {
                if (
                    e.MessageID == "Network.requestWillBeSent"
                    && !e
                        .MessageData.GetProperty("request")
                        .GetProperty("url")
                        .GetString()
                        .Contains("favicon.ico")
                )
                {
                    events.Add(e.MessageData);
                    eventReceived.TrySetResult(true);
                }
            };

            await Task.WhenAll(eventReceived.Task, Page.GoToAsync(TestConstants.EmptyPage));
            Assert.That(events, Has.Exactly(1).Items);
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should not send extra events"
            )
        ]
        public async Task ShouldNotSendExtraEvents()
        {
            var client = await Page.CreateCDPSessionAsync();
            await client.SendAsync("Network.enable");
            var events = new HashSet<string>();

            client.MessageReceived += (_, e) =>
            {
                if (!string.IsNullOrEmpty(e.MessageID))
                {
                    events.Add(e.MessageID.Split('.')[0]);
                }
            };

            await Task.WhenAll(
                WaitEvent(client, "Network.requestWillBeSent"),
                Page.GoToAsync(TestConstants.EmptyPage)
            );

            var sortedEvents = new List<string>(events);
            sortedEvents.Sort();
            Assert.That(sortedEvents, Is.EqualTo(new List<string> { "Network" }));
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should enable and disable domains independently"
            )
        ]
        public async Task ShouldEnableAndDisableDomainsIndependently()
        {
            var client = await Page.CreateCDPSessionAsync();
            await client.SendAsync("Runtime.enable");
            await client.SendAsync("Debugger.enable");
            // JS coverage enables and then disables Debugger domain.
            await Page.Coverage.StartJSCoverageAsync();
            await Page.Coverage.StopJSCoverageAsync();
            // generate a script in page and wait for the event.
            var eventTask = WaitEvent(client, "Debugger.scriptParsed");
            await Task.WhenAll(eventTask, Page.EvaluateExpressionAsync("//# sourceURL=foo.js"));
            // expect events to be dispatched.
            Assert.That(eventTask.Result.GetProperty("url")!.GetString(), Is.EqualTo("foo.js"));
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should be able to detach session"
            )
        ]
        public async Task ShouldBeAbleToDetachSession()
        {
            var client = await Page.CreateCDPSessionAsync();
            await client.SendAsync("Runtime.enable");
            var evalResponse = await client.SendAsync(
                "Runtime.evaluate",
                new RuntimeEvaluateRequest { Expression = "1 + 2", ReturnByValue = true }
            );
            Assert.That(
                evalResponse!.Value.GetProperty("result")!.GetProperty("value")!.GetInt32(),
                Is.EqualTo(3)
            );
            await client.DetachAsync();

            var exception = Assert.ThrowsAsync<TargetClosedException>(() =>
                client.SendAsync(
                    "Runtime.evaluate",
                    new RuntimeEvaluateRequest { Expression = "3 + 1", ReturnByValue = true }
                )
            );
            Assert.That(exception!.Message, Does.Contain("Session closed."));
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should not report created targets for custom CDP sessions"
            )
        ]
        public async Task ShouldNotReportCreatedTargetsForCustomCDPSessions()
        {
            var called = 0;
            async Task OnTargetCreatedAsync(ITarget target)
            {
                if (Interlocked.Increment(ref called) > 1)
                {
                    throw new PuppeteerException("Too many targets created");
                }

                await target.CreateCDPSessionAsync();
            }

            // A new page reports two targets, its tab and its page, so the handler throws for the
            // second one. Upstream's async listener turns that into a rejected promise that nothing
            // observes. Discarding the task does the same; an async void handler would crash the
            // test host.
            void EventHandler(object sender, TargetChangedArgs e) =>
                _ = OnTargetCreatedAsync(e.Target);

            Context.TargetCreated += EventHandler;
            await Context.NewPageAsync();
            Context.TargetCreated -= EventHandler;
        }

        [
            Test,
            PuppeteerTest("CDPSession.spec", "Target.createCDPSession", "should throw nice errors")
        ]
        public async Task ShouldThrowNiceErrors()
        {
            var client = await Page.CreateCDPSessionAsync();
            async Task TheSourceOfTheProblems() =>
                await client.SendAsync("ThisCommand.DoesNotExist");

            var exception = Assert.ThrowsAsync<MessageException>(async () =>
            {
                await TheSourceOfTheProblems();
            });
            Assert.That(exception!.StackTrace, Does.Contain("TheSourceOfTheProblems"));
            Assert.That(exception.Message, Does.Contain("ThisCommand.DoesNotExist"));
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should respect custom timeout"
            )
        ]
        public async Task ShouldRespectCustomTimeout()
        {
            var client = await Page.CreateCDPSessionAsync();
            var exception = Assert.ThrowsAsync<TimeoutException>(async () =>
            {
                await client.SendAsync(
                    "Runtime.evaluate",
                    new RuntimeEvaluateRequest()
                    {
                        Expression = "new Promise(x => {})",
                        AwaitPromise = true,
                    },
                    true,
                    new CommandOptions { Timeout = 50 }
                );
            });
            Assert.That(exception!.Message, Does.Contain("Timeout of 50 ms exceeded"));
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should expose the underlying connection"
            )
        ]
        public async Task ShouldExposeTheUnderlyingConnection() =>
            Assert.That(await Page.CreateCDPSessionAsync(), Is.Not.Null);

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should keep the underlying connection after being detached"
            )
        ]
        public async Task ShouldKeepTheUnderlyingConnectionAfterBeingDetached()
        {
            var client = await Page.CreateCDPSessionAsync();
            var cdpSession = client as CDPSession;
            var connection = cdpSession?.Connection;
            await client.DetachAsync();
            Assert.That(cdpSession?.Connection, Is.EqualTo(connection));
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should expose detached state"
            )
        ]
        public async Task ShouldExposeDetachedState()
        {
            var client = await Page.CreateCDPSessionAsync();
            Assert.That(client.Detached, Is.False);
            await client.DetachAsync();
            Assert.That(client.Detached, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp",
                "CDPSession",
                "should receive events on a service worker session created via CreateCDPSessionAsync"
            )
        ]
        public async Task ShouldReceiveEventsOnAServiceWorkerSessionCreatedViaCreateCDPSessionAsync()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("WebDriver BiDi has no service worker targets.");
            }

            await Page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/empty/sw.html");
            var target = await Context.WaitForTargetAsync(
                t => t.Type == TargetType.ServiceWorker,
                new WaitForOptions(3_000)
            );

            var client = await target.CreateCDPSessionAsync();
            var scriptParsedTaskCompletion = new TaskCompletionSource<bool>();
            client.MessageReceived += (_, e) =>
            {
                if (e.MessageID == "Debugger.scriptParsed")
                {
                    scriptParsedTaskCompletion.TrySetResult(true);
                }
            };

            await client.SendAsync("Debugger.enable");

            var completed = await Task.WhenAny(scriptParsedTaskCompletion.Task, Task.Delay(5_000));
            Assert.That(
                completed,
                Is.EqualTo(scriptParsedTaskCompletion.Task),
                "Debugger.scriptParsed was not received for the service worker session."
            );
        }

        [
            Test,
            PuppeteerTest(
                "CDPSession.spec",
                "Target.createCDPSession",
                "should handle session callbacks when Chrome sends error without sessionId"
            )
        ]
        public async Task ShouldHandleSessionCallbacksWhenChromeSendsErrorWithoutSessionId()
        {
            var client = (CDPSession)await Page.CreateCDPSessionAsync();
            var connection = client.Connection;

            var fakeSession = new CdpCDPSession(
                connection,
                TargetType.Other,
                "fake-session-id",
                null
            );

            var sessionsField = typeof(Connection).GetField(
                "_sessions",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            var sessions =
                (AsyncDictionaryHelper<string, CdpCDPSession>)sessionsField!.GetValue(connection);
            sessions!.AddItem("fake-session-id", fakeSession);

            var exception = Assert.ThrowsAsync<TargetClosedException>(() =>
                fakeSession.SendAsync(
                    "Runtime.evaluate",
                    new RuntimeEvaluateRequest { Expression = "1 + 1" }
                )
            );
            Assert.That(
                exception!.Message,
                Is.EqualTo("Protocol error (Runtime.evaluate): Session with given id not found.")
            );
        }
    }
}
