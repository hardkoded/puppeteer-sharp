using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.BrowserContextTests
{
    public class BrowserContextTests : PuppeteerBrowserBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext.on(\"console\")",
                "should only report console messages from its own pages"
            )
        ]
        public async Task ShouldOnlyReportConsoleMessagesFromItsOwnPages()
        {
            await using var context = await Browser.CreateBrowserContextAsync();
            var page = await context.NewPageAsync();
            await using var otherContext = await Browser.CreateBrowserContextAsync();
            var otherPage = await otherContext.NewPageAsync();

            var messages = new List<string>();
            var messageTask = new TaskCompletionSource<ConsoleMessage>();
            context.Console += (_, e) =>
            {
                messages.Add(e.Message.Text);
                if (e.Message.Text == "from-own-context")
                {
                    messageTask.TrySetResult(e.Message);
                }
            };

            await otherPage.EvaluateFunctionAsync("() => console.log('from-other-context')");
            await Task.WhenAll(
                messageTask.Task,
                page.EvaluateFunctionAsync("() => console.log('from-own-context')")
            );

            Assert.That(messageTask.Task.Result.Page, Is.SameAs(page));
            Assert.That(messages, Is.EqualTo(new[] { "from-own-context" }));
        }

        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext.on(\"console\")",
                "should only report console messages from workers of its own pages"
            )
        ]
        public async Task ShouldOnlyReportConsoleMessagesFromWorkersOfItsOwnPages()
        {
            await using var context = await Browser.CreateBrowserContextAsync();
            var page = await context.NewPageAsync();
            await using var otherContext = await Browser.CreateBrowserContextAsync();
            var otherPage = await otherContext.NewPageAsync();

            var messages = new List<ConsoleMessage>();
            context.Console += (_, e) => messages.Add(e.Message);

            var otherDone = new TaskCompletionSource<ConsoleMessage>();
            void OnOtherConsole(object _, ConsoleEventArgs e)
            {
                if (e.Message.Text == "other-done")
                {
                    otherDone.TrySetResult(e.Message);
                }
            }

            var ownWorkerCreated = new TaskCompletionSource<WebWorker>();
            var ownDone = new TaskCompletionSource<ConsoleMessage>();
            void OnWorkerCreated(object _, WorkerEventArgs e) =>
                ownWorkerCreated.TrySetResult(e.Worker);
            void OnOwnConsole(object _, ConsoleEventArgs e)
            {
                if (e.Message.Text == "own-done")
                {
                    ownDone.TrySetResult(e.Message);
                }
            }

            otherContext.Console += OnOtherConsole;
            page.WorkerCreated += OnWorkerCreated;
            context.Console += OnOwnConsole;
            try
            {
                await Task.WhenAll(
                    otherDone.Task,
                    otherPage.EvaluateFunctionAsync(
                        "url => new Worker(url)",
                        "data:text/javascript,console.log('from-other-worker');console.log('other-done')"
                    )
                );

                await Task.WhenAll(
                    ownWorkerCreated.Task,
                    ownDone.Task,
                    page.EvaluateFunctionAsync(
                        "url => new Worker(url)",
                        "data:text/javascript,console.log('from-own-worker');console.log('own-done')"
                    )
                );

                Assert.That(
                    messages.ConvertAll(m => m.Text),
                    Is.EqualTo(new[] { "from-own-worker", "own-done" })
                );
            }
            finally
            {
                otherContext.Console -= OnOtherConsole;
                page.WorkerCreated -= OnWorkerCreated;
                context.Console -= OnOwnConsole;
            }
        }

        [
            Test,
            PuppeteerTest("browsercontext.spec", "BrowserContext", "should have default context")
        ]
        public void ShouldHaveDefaultContext()
        {
            // Firefox with BiDi returns multiple user contexts (container tabs) by default
            Assert.That(Browser.BrowserContexts().Length, Is.GreaterThanOrEqualTo(1));
        }

        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext",
                "should not be able to close default context"
            )
        ]
        public void ShouldNotBeAbleToCloseDefaultContext()
        {
            var defaultContext = Browser.DefaultContext;
            Assert.That(defaultContext, Is.Not.Null);
            var exception = Assert.ThrowsAsync<PuppeteerException>(defaultContext.CloseAsync);
            Assert.That(exception!.Message, Does.Contain("cannot be closed"));
        }

        [Test, PuppeteerTest("browsercontext.spec", "BrowserContext", "should create new context")]
        public async Task ShouldCreateNewContext()
        {
            var contextCount = Browser.BrowserContexts().Length;
            Assert.That(contextCount, Is.GreaterThanOrEqualTo(1));
            var context = await Browser.CreateBrowserContextAsync();
            Assert.That(Browser.BrowserContexts(), Has.Length.EqualTo(contextCount + 1));
            Assert.That(Browser.BrowserContexts(), Does.Contain(context));
            await context.CloseAsync();
            Assert.That(context.IsClosed, Is.True);
            Assert.That(Browser.BrowserContexts(), Has.Length.EqualTo(contextCount));
        }

        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext",
                "should close all belonging targets once closing context"
            )
        ]
        public async Task ShouldCloseAllBelongingTargetsOnceClosingContext()
        {
            Assert.That((await Browser.PagesAsync()), Has.Exactly(1).Items);

            var context = await Browser.CreateBrowserContextAsync();
            await context.NewPageAsync();
            Assert.That((await Browser.PagesAsync()), Has.Length.EqualTo(2));
            Assert.That((await context.PagesAsync()), Has.Exactly(1).Items);
            await context.CloseAsync();
            Assert.That(context.IsClosed, Is.True);
            Assert.That((await Browser.PagesAsync()), Has.Exactly(1).Items);
        }

        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext",
                "window.open should use parent tab context"
            )
        ]
        public async Task WindowOpenShouldUseParentTabContext()
        {
            await using var context = await Browser.CreateBrowserContextAsync();
            var page = await context.NewPageAsync();
            await page.GoToAsync(TestConstants.EmptyPage);
            var popupTargetCompletion = new TaskCompletionSource<ITarget>();
            Browser.TargetCreated += (_, e) => popupTargetCompletion.TrySetResult(e.Target);

            await Task.WhenAll(
                popupTargetCompletion.Task,
                page.EvaluateFunctionAsync("url => window.open(url)", TestConstants.EmptyPage)
            );

            var popupTarget = await popupTargetCompletion.Task;
            Assert.That(popupTarget.BrowserContext, Is.SameAs(context));
        }

        [Test, PuppeteerTest("browsercontext.spec", "BrowserContext", "should fire target events")]
        public async Task ShouldFireTargetEvents()
        {
            await using var context = await Browser.CreateBrowserContextAsync();
            var events = new List<string>();
            // Each tab also has a "tab" target. This test checks the page target.
            context.TargetCreated += (_, e) =>
            {
                if (e.Target.Type == TargetType.Page)
                {
                    events.Add("CREATED: " + e.Target.Url);
                }
            };
            context.TargetChanged += (_, e) =>
            {
                if (e.Target.Type == TargetType.Page)
                {
                    events.Add("CHANGED: " + e.Target.Url);
                }
            };
            context.TargetDestroyed += (_, e) =>
            {
                if (e.Target.Type == TargetType.Page)
                {
                    events.Add("DESTROYED: " + e.Target.Url);
                }
            };
            var page = await context.NewPageAsync();
            await page.GoToAsync(TestConstants.EmptyPage);
            await page.CloseAsync();
            // Just for half a second to get the last event
            await Task.Delay(500);

            Assert.That(
                events,
                Is.EqualTo(
                    new[]
                    {
                        $"CREATED: {TestConstants.AboutBlank}",
                        $"CHANGED: {TestConstants.EmptyPage}",
                        $"DESTROYED: {TestConstants.EmptyPage}",
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext",
                "should isolate localStorage and cookies"
            )
        ]
        public async Task ShouldIsolateLocalStorageAndCookies()
        {
            // Firefox with BiDi returns multiple user contexts (container tabs) by default
            var contextCount = Browser.BrowserContexts().Length;

            // Create two incognito contexts.
            var context1 = await Browser.CreateBrowserContextAsync();
            var context2 = await Browser.CreateBrowserContextAsync();
            // With CDP, each tab also has a "tab" target. Check the page targets only.
            static ITarget[] PageTargets(IBrowserContext context) =>
                context.Targets().Where(target => target.Type == TargetType.Page).ToArray();

            Assert.That(PageTargets(context1), Is.Empty);
            Assert.That(PageTargets(context2), Is.Empty);

            // Create a page in first incognito context.
            var page1 = await context1.NewPageAsync();
            await page1.GoToAsync(TestConstants.EmptyPage);
            await page1.EvaluateExpressionAsync(
                @"{
                localStorage.setItem('name', 'page1');
                document.cookie = 'name=page1';
            }"
            );

            Assert.That(PageTargets(context1), Has.Exactly(1).Items);
            Assert.That(PageTargets(context2), Is.Empty);

            // Create a page in second incognito context.
            var page2 = await context2.NewPageAsync();
            await page2.GoToAsync(TestConstants.EmptyPage);
            await page2.EvaluateExpressionAsync(
                @"{
                localStorage.setItem('name', 'page2');
                document.cookie = 'name=page2';
            }"
            );

            Assert.That(PageTargets(context1), Has.Exactly(1).Items);
            Assert.That(await PageTargets(context1)[0].PageAsync(), Is.EqualTo(page1));
            Assert.That(PageTargets(context2), Has.Exactly(1).Items);
            Assert.That(await PageTargets(context2)[0].PageAsync(), Is.EqualTo(page2));

            // Make sure pages don't share localstorage or cookies.
            Assert.That(
                await page1.EvaluateExpressionAsync<string>("localStorage.getItem('name')"),
                Is.EqualTo("page1")
            );
            Assert.That(
                await page1.EvaluateExpressionAsync<string>("document.cookie"),
                Is.EqualTo("name=page1")
            );
            Assert.That(
                await page2.EvaluateExpressionAsync<string>("localStorage.getItem('name')"),
                Is.EqualTo("page2")
            );
            Assert.That(
                await page2.EvaluateExpressionAsync<string>("document.cookie"),
                Is.EqualTo("name=page2")
            );

            // Cleanup contexts.
            await Task.WhenAll(context1.CloseAsync(), context2.CloseAsync());
            Assert.That(context1.IsClosed, Is.True);
            Assert.That(context2.IsClosed, Is.True);
            Assert.That(Browser.BrowserContexts(), Has.Length.EqualTo(contextCount));
        }

        [
            Test,
            PuppeteerTest("browsercontext.spec", "BrowserContext", "should work across sessions")
        ]
        public async Task ShouldWorkAcrossSessions()
        {
            Assert.That(Browser.BrowserContexts(), Has.Exactly(1).Items);
            await using var context = await Browser.CreateBrowserContextAsync();
            Assert.That(Browser.BrowserContexts(), Has.Length.EqualTo(2));

            var remoteBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = Browser.WebSocketEndpoint,
                    Protocol = ((Browser)Browser).Protocol,
                }
            );
            var contexts = remoteBrowser.BrowserContexts();
            Assert.That(contexts, Has.Length.EqualTo(2));
            remoteBrowser.Disconnect();
        }

        [
            Test,
            PuppeteerTest("browsercontext.spec", "BrowserContext", "should provide a context id")
        ]
        public async Task ShouldProvideAContextId()
        {
            // Firefox with BiDi returns multiple user contexts (container tabs) by default
            var contextCount = Browser.BrowserContexts().Length;
            Assert.That(contextCount, Is.GreaterThanOrEqualTo(1));

            await using var context = await Browser.CreateBrowserContextAsync();
            Assert.That(Browser.BrowserContexts(), Has.Length.EqualTo(contextCount + 1));
            Assert.That(context.Id, Is.Not.Null);
        }

        [Test, PuppeteerTest("browsercontext.spec", "BrowserContext", "should wait for a target")]
        public async Task ShouldWaitForTarget()
        {
            await using var context = await Browser.CreateBrowserContextAsync();
            var targetPromise = context.WaitForTargetAsync(
                (target) => target.Url == TestConstants.EmptyPage
            );
            var page = await context.NewPageAsync();
            await page.GoToAsync(TestConstants.EmptyPage);
            var promiseTarget = await targetPromise;
            var targetPage = await promiseTarget.PageAsync();
            Assert.That(page, Is.EqualTo(targetPage));
        }

        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext",
                "should timeout waiting for a non-existent target"
            )
        ]
        public async Task ShouldTimeoutWaitingForNonExistentTarget()
        {
            await using var context = await Browser.CreateBrowserContextAsync();
            Assert.ThrowsAsync<TimeoutException>(() =>
                context.WaitForTargetAsync(
                    (target) => target.Url == TestConstants.EmptyPage,
                    new WaitForOptions(1)
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext",
                "should be able to abort waiting for a target"
            )
        ]
        public void ShouldBeAbleToAbortWaitingForATarget()
        {
            var context = Browser.DefaultContext;
            using var cts = new CancellationTokenSource();
            var task = context.WaitForTargetAsync(
                _ => false,
                new WaitForOptions { CancellationToken = cts.Token }
            );

            cts.Cancel();
            Assert.ThrowsAsync<TaskCanceledException>(() => task);
        }

        [
            Test,
            PuppeteerTest(
                "browsercontext.spec",
                "BrowserContext.on(\"request\")",
                "should only report requests from its own pages"
            )
        ]
        public async Task ShouldOnlyReportRequestsFromItsOwnPages()
        {
            await using var context = await Browser.CreateBrowserContextAsync();
            var page = await context.NewPageAsync();
            await using var otherContext = await Browser.CreateBrowserContextAsync();
            var otherPage = await otherContext.NewPageAsync();

            var requests = new List<IRequest>();
            var requestTcs = new TaskCompletionSource<IRequest>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            void OnRequest(object sender, RequestEventArgs e)
            {
                if (!TestUtils.IsFavicon(e.Request))
                {
                    requests.Add(e.Request);
                }

                if (e.Request.Url == TestConstants.EmptyPage)
                {
                    requestTcs.TrySetResult(e.Request);
                }
            }

            context.Request += OnRequest;
            try
            {
                await otherPage.GoToAsync(TestConstants.ServerUrl + "/one-style.html");
                await page.GoToAsync(TestConstants.EmptyPage);
                var request = await requestTcs.Task.WithTimeout();

                Assert.That(request.Page, Is.EqualTo(page));
                Assert.That(
                    requests.Select(r => r.Url).ToArray(),
                    Is.EqualTo(new[] { TestConstants.EmptyPage })
                );
            }
            finally
            {
                context.Request -= OnRequest;
            }
        }
    }
}
