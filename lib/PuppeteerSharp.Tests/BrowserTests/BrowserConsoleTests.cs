using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.BrowserTests
{
    public class BrowserConsoleTests : PuppeteerPageBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "browser.spec",
                "Browser specs Browser.on(\"console\")",
                "should report console messages from pages"
            )
        ]
        public async Task ShouldReportConsoleMessagesFromPages()
        {
            var messageTask = new TaskCompletionSource<ConsoleMessage>();
            void Handler(object _, ConsoleEventArgs e)
            {
                if (e.Message.Text == "from-page")
                {
                    messageTask.TrySetResult(e.Message);
                }
            }

            Browser.Console += Handler;
            try
            {
                await Task.WhenAll(
                    messageTask.Task,
                    Page.EvaluateFunctionAsync("() => console.log('from-page')")
                );

                var message = messageTask.Task.Result;
                Assert.That(message.Type, Is.EqualTo(ConsoleType.Log));
                Assert.That(message.Page, Is.SameAs(Page));
                Assert.That(message.Frame, Is.SameAs(Page.MainFrame));
                Assert.That(message.Worker, Is.Null);
            }
            finally
            {
                Browser.Console -= Handler;
            }
        }

        [
            Test,
            PuppeteerTest(
                "browser.spec",
                "Browser specs Browser.on(\"console\")",
                "should report console messages replayed when attaching after connect"
            )
        ]
        public async Task ShouldReportConsoleMessagesReplayedWhenAttachingAfterConnect()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.EvaluateFunctionAsync("() => { console.log('logged-before-connect'); }");

            var remoteBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = Browser.WebSocketEndpoint,
                    Protocol = ((Browser)Browser).Protocol,
                }
            );

            try
            {
                // The listener is registered before any page is attached, so the
                // messages replayed on attachment must not be dropped.
                var messages = new List<ConsoleMessage>();
                var afterConnect = new TaskCompletionSource<ConsoleMessage>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                remoteBrowser.Console += (_, e) =>
                {
                    lock (messages)
                    {
                        messages.Add(e.Message);
                    }

                    if (e.Message.Text == "logged-after-connect")
                    {
                        afterConnect.TrySetResult(e.Message);
                    }
                };
                var remotePage = (await remoteBrowser.PagesAsync()).First(p =>
                    p.Url == TestConstants.EmptyPage
                );

                // Log a marker after attaching: once it arrives, any duplicate of the
                // replayed message would have arrived too.
                await Task.WhenAll(
                    afterConnect.Task,
                    remotePage.EvaluateFunctionAsync(
                        "() => { console.log('logged-after-connect'); }"
                    )
                );

                ConsoleMessage[] replayed;
                lock (messages)
                {
                    replayed = messages.Where(m => m.Text == "logged-before-connect").ToArray();
                }

                Assert.That(replayed, Has.Length.EqualTo(1));

                Assert.That(replayed[0].Page, Is.SameAs(remotePage));
                Assert.That(replayed[0].Frame, Is.SameAs(remotePage.MainFrame));
            }
            finally
            {
                remoteBrowser.Disconnect();
            }
        }

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp",
                "Browser.on(\"console\")",
                "should not replay console messages before connect returns"
            )
        ]
        public async Task ShouldNotReplayConsoleMessagesBeforeConnectReturns()
        {
            // As the upstream test above, Firefox needs multiple session support and a pipe has no endpoint.
            if (!TestConstants.IsChrome || string.IsNullOrEmpty(Browser.WebSocketEndpoint))
            {
                Assert.Ignore("Needs a second connection to the browser.");
            }

            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.EvaluateFunctionAsync("() => { console.log('logged-before-connect'); }");

            var remoteBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = Browser.WebSocketEndpoint,
                    Protocol = ((Browser)Browser).Protocol,
                }
            );

            try
            {
                // Holds the continuation, so a replay queued before ConnectAsync completed runs first.
                Thread.Sleep(500);

                var replayed = new TaskCompletionSource<ConsoleMessage>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                remoteBrowser.Console += (_, e) =>
                {
                    if (e.Message.Text == "logged-before-connect")
                    {
                        replayed.TrySetResult(e.Message);
                    }
                };
                await remoteBrowser.PagesAsync();

                await replayed.Task;
            }
            finally
            {
                remoteBrowser.Disconnect();
            }
        }

        [
            Test,
            PuppeteerTest(
                "browser.spec",
                "Browser specs Browser.on(\"console\")",
                "should report console messages from service workers"
            )
        ]
        public async Task ShouldReportConsoleMessagesFromServiceWorkers()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/empty/sw.html");
            var target = await Context.WaitForTargetAsync(
                t => t.Type == TargetType.ServiceWorker,
                new WaitForOptions(3_000)
            );
            var worker = await target.WorkerAsync();

            var messageTask = new TaskCompletionSource<ConsoleMessage>();
            void Handler(object _, ConsoleEventArgs e)
            {
                if (e.Message.Text == "from-service-worker")
                {
                    messageTask.TrySetResult(e.Message);
                }
            }

            Browser.Console += Handler;
            try
            {
                await Task.WhenAll(
                    messageTask.Task,
                    worker.EvaluateFunctionAsync("() => console.log('from-service-worker')")
                );

                var message = messageTask.Task.Result;
                Assert.That(message.Type, Is.EqualTo(ConsoleType.Log));
                Assert.That(message.Worker, Is.SameAs(worker));
                Assert.That(message.Page, Is.Null);
            }
            finally
            {
                Browser.Console -= Handler;
            }
        }

        [
            Test,
            PuppeteerTest(
                "browser.spec",
                "Browser specs Browser.on(\"console\")",
                "should report console messages from dedicated workers"
            )
        ]
        public async Task ShouldReportConsoleMessagesFromDedicatedWorkers()
        {
            const string workerUrl =
                "data:text/javascript,console.log('from-worker');console.log('done')";
            var pageMessages = new List<ConsoleMessage>();
            var contextMessages = new List<ConsoleMessage>();
            var browserMessages = new List<ConsoleMessage>();
            var workerCreated = new TaskCompletionSource<WebWorker>();
            var done = new TaskCompletionSource<ConsoleMessage>();

            void OnWorkerCreated(object _, WorkerEventArgs e) =>
                workerCreated.TrySetResult(e.Worker);

            void OnPageConsole(object _, ConsoleEventArgs e)
            {
                if (e.Message.Text == "from-worker")
                {
                    pageMessages.Add(e.Message);
                }
            }

            void OnContextConsole(object _, ConsoleEventArgs e)
            {
                if (e.Message.Text == "from-worker")
                {
                    contextMessages.Add(e.Message);
                }
            }

            void OnBrowserConsole(object _, ConsoleEventArgs e)
            {
                if (e.Message.Text == "from-worker")
                {
                    browserMessages.Add(e.Message);
                }
                else if (e.Message.Text == "done")
                {
                    done.TrySetResult(e.Message);
                }
            }

            Page.WorkerCreated += OnWorkerCreated;
            Page.Console += OnPageConsole;
            Context.Console += OnContextConsole;
            Browser.Console += OnBrowserConsole;
            try
            {
                // "done" is logged after "from-worker", so once it arrives every delivery of "from-worker" has happened.
                await Task.WhenAll(
                    workerCreated.Task,
                    done.Task,
                    Page.EvaluateFunctionAsync("url => new Worker(url)", workerUrl)
                );

                Assert.That(pageMessages, Has.Count.EqualTo(1));
                Assert.That(contextMessages, Has.Count.EqualTo(1));
                Assert.That(browserMessages, Has.Count.EqualTo(1));
                Assert.That(pageMessages[0], Is.SameAs(browserMessages[0]));
                Assert.That(contextMessages[0], Is.SameAs(browserMessages[0]));

                var message = browserMessages[0];
                Assert.That(message.Worker, Is.SameAs(workerCreated.Task.Result));
                Assert.That(message.Page, Is.Null);
                Assert.That(message.Frame, Is.Null);
            }
            finally
            {
                Page.WorkerCreated -= OnWorkerCreated;
                Page.Console -= OnPageConsole;
                Context.Console -= OnContextConsole;
                Browser.Console -= OnBrowserConsole;
            }
        }
    }
}
