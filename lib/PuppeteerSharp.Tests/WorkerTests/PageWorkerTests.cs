using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.WorkerTests
{
    public class PageWorkerTests : PuppeteerPageBaseTest
    {
        public PageWorkerTests()
            : base() { }

        private async Task<WebWorker> CreateWorkerAsync()
        {
            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);
            await Page.EvaluateFunctionAsync("() => new Worker('data:text/javascript,1')");
            return await workerCreatedTcs.Task;
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "Page.workers")]
        public async Task PageWorkers()
        {
            var workerCreatedTcs = new TaskCompletionSource<bool>();
            var workerDestroyedTcs = new TaskCompletionSource<bool>();

            Page.WorkerCreated += (_, _) => workerCreatedTcs.TrySetResult(true);
            Page.WorkerDestroyed += (_, _) => workerDestroyedTcs.TrySetResult(true);

            // The worker realm can exist before the worker script runs. The page
            // logs the messages that the worker posts after `workerFunction` is defined.
            var workerFunctionLoggedTcs = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.Console += (_, e) =>
            {
                if (e.Message.Text.Contains("workerFunction"))
                {
                    workerFunctionLoggedTcs.TrySetResult(true);
                }
            };

            await Task.WhenAll(
                workerCreatedTcs.Task,
                workerFunctionLoggedTcs.Task,
                Page.GoToAsync(TestConstants.ServerUrl + "/worker/worker.html")
            );
            var worker = Page.Workers[0];
            Assert.That(worker.Url, Does.Contain("worker.js"));
            Assert.That(
                await worker.EvaluateExpressionAsync<string>("globalThis.workerFunction()"),
                Is.EqualTo("worker function result")
            );

            await Page.GoToAsync(TestConstants.EmptyPage);
            await workerDestroyedTcs.Task.WithTimeout();
            Assert.That(Page.Workers, Is.Empty);
        }

        [Test, PuppeteerTest("worker.test", "Workers", "should report network requests")]
        public async Task ShouldReportNetworkRequests()
        {
            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);
            await Page.GoToAsync(TestConstants.ServerUrl + "/worker/worker.html");
            var worker = await workerCreatedTcs.Task.WithTimeout();

            var requestTask = Page.WaitForRequestAsync(TestConstants.EmptyPage);
            await worker.EvaluateFunctionAsync("url => fetch(url)", TestConstants.EmptyPage);
            var request = await requestTask;

            Assert.That(request.Url, Is.EqualTo(TestConstants.EmptyPage));
            Assert.That(request.Worker, Is.SameAs(worker));
            Assert.That(request.Frame, Is.Null);
            Assert.That(request.Page, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers",
                "should report network requests with request interception"
            )
        ]
        public async Task ShouldReportNetworkRequestsWithRequestInterception()
        {
            await Page.SetRequestInterceptionAsync(true);
            Page.Request += (_, e) => _ = e.Request.ContinueAsync();

            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);
            await Page.GoToAsync(TestConstants.ServerUrl + "/worker/worker.html");
            var worker = await workerCreatedTcs.Task.WithTimeout();

            var requestTask = Page.WaitForRequestAsync(TestConstants.EmptyPage);
            await worker.EvaluateFunctionAsync("url => fetch(url)", TestConstants.EmptyPage);
            var request = await requestTask;

            Assert.That(request.Url, Is.EqualTo(TestConstants.EmptyPage));
            Assert.That(request.Worker, Is.SameAs(worker));
            Assert.That(request.Frame, Is.Null);
            Assert.That(request.Page, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers",
                "should report network requests as failed when the worker is terminated"
            )
        ]
        public async Task ShouldReportNetworkRequestsAsFailedWhenTheWorkerIsTerminated()
        {
            // Never responds, so the request stays pending until the worker dies.
            Server.SetRoute("/hang", _ => new TaskCompletionSource<bool>().Task);

            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);
            await Page.GoToAsync(TestConstants.ServerUrl + "/worker/worker.html");
            var worker = await workerCreatedTcs.Task.WithTimeout();

            var requestTask = Page.WaitForRequestAsync(TestConstants.ServerUrl + "/hang");
            await worker.EvaluateFunctionAsync(
                "url => { void fetch(url); }",
                TestConstants.ServerUrl + "/hang"
            );
            var request = await requestTask;

            var failedTcs = new TaskCompletionSource<IRequest>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.RequestFailed += (_, e) =>
            {
                if (e.Request == request)
                {
                    failedTcs.TrySetResult(e.Request);
                }
            };
            await Page.EvaluateFunctionAsync("() => globalThis.worker.terminate()");
            await failedTcs.Task.WithTimeout();

            Assert.That(request.FailureText, Is.EqualTo("net::ERR_ABORTED"));
        }

        [
            Test,
            PuppeteerTest("worker.spec", "Workers", "should report network requests on the worker")
        ]
        public async Task ShouldReportNetworkRequestsOnTheWorker()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("Worker network request events are only implemented for CDP.");
            }

            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);
            await Page.GoToAsync(TestConstants.ServerUrl + "/worker/worker.html");
            var worker = await workerCreatedTcs.Task.WithTimeout();

            var url = TestConstants.ServerUrl + "/one-style.css";
            var requestTask = WaitForWorkerRequestAsync(worker, url);
            var responseTask = WaitForWorkerResponseAsync(worker, url);
            var finishedTask = WaitForWorkerRequestFinishedAsync(worker, url);
            await worker.EvaluateFunctionAsync(
                "async url => { await (await fetch(url)).text(); }",
                url
            );
            var request = await requestTask.WithTimeout();
            var response = await responseTask.WithTimeout();
            var finished = await finishedTask.WithTimeout();

            Assert.That(request.Worker, Is.SameAs(worker));
            Assert.That(request.Frame, Is.Null);
            Assert.That(request.Page, Is.Null);
            Assert.That(response.Request, Is.SameAs(request));
            Assert.That(response.Status, Is.EqualTo(System.Net.HttpStatusCode.OK));
            Assert.That(finished, Is.SameAs(request));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers",
                "should report network requests on the worker only for its own requests"
            )
        ]
        public async Task ShouldReportNetworkRequestsOnTheWorkerOnlyForItsOwnRequests()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("Worker network request events are only implemented for CDP.");
            }

            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);
            await Page.GoToAsync(TestConstants.ServerUrl + "/worker/worker.html");
            var worker = await workerCreatedTcs.Task.WithTimeout();

            var workerRequests = new System.Collections.Concurrent.ConcurrentQueue<string>();
            worker.Request += (_, e) => workerRequests.Enqueue(e.Request.Url);

            await Task.WhenAll(
                Page.WaitForRequestAsync(TestConstants.EmptyPage),
                Page.EvaluateFunctionAsync("url => fetch(url)", TestConstants.EmptyPage)
            );
            var workerUrl = TestConstants.ServerUrl + "/one-style.css";
            var finishedTask = WaitForWorkerRequestFinishedAsync(worker, workerUrl);
            await worker.EvaluateFunctionAsync(
                "async url => { await (await fetch(url)).text(); }",
                workerUrl
            );
            await finishedTask.WithTimeout();

            // Not an exact match: the worker's own script request may still be
            // reported after the listener is attached.
            Assert.That(workerRequests, Does.Contain(workerUrl));
            Assert.That(workerRequests, Does.Not.Contain(TestConstants.EmptyPage));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers",
                "should report network requests as failed on the worker when the worker is terminated"
            )
        ]
        public async Task ShouldReportNetworkRequestsAsFailedOnTheWorkerWhenTheWorkerIsTerminated()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("Worker network request events are only implemented for CDP.");
            }

            // Never responds, so the request stays pending until the worker dies.
            Server.SetRoute("/hang", _ => new TaskCompletionSource<bool>().Task);

            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);
            await Page.GoToAsync(TestConstants.ServerUrl + "/worker/worker.html");
            var worker = await workerCreatedTcs.Task.WithTimeout();

            var hangUrl = TestConstants.ServerUrl + "/hang";
            var requestTask = WaitForWorkerRequestAsync(worker, hangUrl);
            await worker.EvaluateFunctionAsync("url => { void fetch(url); }", hangUrl);
            var request = await requestTask.WithTimeout();

            var failedTcs = new TaskCompletionSource<IRequest>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            worker.RequestFailed += (_, e) =>
            {
                if (e.Request == request)
                {
                    failedTcs.TrySetResult(e.Request);
                }
            };
            await Page.EvaluateFunctionAsync("() => globalThis.worker.terminate()");
            await failedTcs.Task.WithTimeout();

            Assert.That(request.FailureText, Is.EqualTo("net::ERR_ABORTED"));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers",
                "should report network requests on shared workers"
            )
        ]
        public async Task ShouldReportNetworkRequestsOnSharedWorkers()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("Worker network request events are only implemented for CDP.");
            }

            // Same-origin script, so the worker can fetch from the test server.
            Server.SetRoute("/shared-network-worker.js", async context =>
            {
                context.Response.Headers["Content-Type"] = "text/javascript";
                await context.Response.WriteAsync(string.Empty);
            });
            var workerUrl = TestConstants.ServerUrl + "/shared-network-worker.js";
            await Page.GoToAsync(TestConstants.EmptyPage);
            var targetTask = Context.WaitForTargetAsync(t =>
                t.Type == TargetType.SharedWorker && t.Url == workerUrl
            );
            await Page.EvaluateFunctionAsync(
                "url => { globalThis.sharedWorker = new SharedWorker(url); }",
                workerUrl
            );
            var target = await targetTask.WithTimeout();
            var worker = await target.WorkerAsync();

            var url = TestConstants.ServerUrl + "/one-style.css";
            var requestTask = WaitForWorkerRequestAsync(worker, url);
            var responseTask = WaitForWorkerResponseAsync(worker, url);
            await worker.EvaluateFunctionAsync(
                "async url => { await (await fetch(url)).text(); }",
                url
            );
            var request = await requestTask.WithTimeout();
            var response = await responseTask.WithTimeout();

            Assert.That(request.Worker, Is.SameAs(worker));
            Assert.That(request.Frame, Is.Null);
            Assert.That(request.Page, Is.Null);
            Assert.That(response.Request, Is.SameAs(request));
            Assert.That(response.Status, Is.EqualTo(System.Net.HttpStatusCode.OK));
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "should emit created and destroyed events")]
        public async Task ShouldEmitCreatedAndDestroyedEvents()
        {
            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);

            var workerObj = await Page.EvaluateFunctionHandleAsync(
                "() => new Worker('data:text/javascript,1')"
            );
            var worker = await workerCreatedTcs.Task;
            await using var workerThisObj = await worker.EvaluateExpressionHandleAsync("this");
            var workerDestroyedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerDestroyed += (_, e) => workerDestroyedTcs.TrySetResult(e.Worker);
            await Page.EvaluateFunctionAsync("workerObj => workerObj.terminate()", workerObj);
            Assert.That(await workerDestroyedTcs.Task, Is.SameAs(worker));
            var error = Assert.CatchAsync(() => workerThisObj.GetPropertyAsync("self"));
            Assert.That(
                error.Message,
                Does.Contain("Realm already destroyed.")
                    .Or.Contain("Execution context is not available in detached frame")
            );
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "should report console logs")]
        public async Task ShouldReportConsoleLogs()
        {
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            Page.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await Page.EvaluateFunctionAsync(
                "() => new Worker(`data:text/javascript,console.log(1)`)"
            );

            var log = await consoleTcs.Task;
            Assert.That(log.Text, Is.EqualTo("1"));
            Assert.That(
                log.Location,
                Is.EqualTo(
                    new ConsoleMessageLocation
                    {
                        URL = "",
                        LineNumber = 0,
                        ColumnNumber = 8,
                    }
                )
            );
            if (PuppeteerTestAttribute.IsCdp)
            {
                Assert.That(log.Location.ScriptId, Is.Not.Null.And.Not.Empty);
            }
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "should have JSHandles for console logs")]
        public async Task ShouldHaveJSHandlesForConsoleLogs()
        {
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            Page.Console += (_, e) =>
            {
                consoleTcs.TrySetResult(e.Message);
            };
            await Page.EvaluateFunctionAsync(
                "() => new Worker(`data:text/javascript,console.log(1, 2, 3, this)`)"
            );
            var log = await consoleTcs.Task;

            Assert.That(log.Text, Is.EqualTo("1 2 3 JSHandle@object"));
            Assert.That(log.Args.Count, Is.EqualTo(4));
            var json = await (
                await log.Args[3].GetPropertyAsync("origin")
            ).JsonValueAsync<string>();
            Assert.That(json, Is.EqualTo("null"));
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "should have an execution context")]
        public async Task ShouldHaveAnExecutionContext()
        {
            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);

            await Page.EvaluateFunctionAsync(
                "() => new Worker(`data:text/javascript,console.log(1)`)"
            );
            var worker = await workerCreatedTcs.Task;
            Assert.That(await worker.EvaluateExpressionAsync<int>("1+1"), Is.EqualTo(2));
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "should report errors")]
        public async Task ShouldReportErrors()
        {
            var errorTcs = new TaskCompletionSource<string>();
            Page.PageError += (_, e) => errorTcs.TrySetResult(e.Message);

            await Page.EvaluateFunctionAsync(
                "() => new Worker(`data:text/javascript, throw new Error('this is my error');`)"
            );
            var errorLog = await errorTcs.Task;
            Assert.That(errorLog, Does.Contain("this is my error"));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers",
                "should emit exception events on the worker and the page"
            )
        ]
        public async Task ShouldEmitExceptionEventsOnTheWorkerAndThePage()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("RemoteException is only implemented for CDP.");
            }

            var worker = await CreateWorkerAsync();
            var workerTcs = new TaskCompletionSource<RemoteException>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var pageTcs = new TaskCompletionSource<RemoteException>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            worker.ExceptionThrown += (_, e) => workerTcs.TrySetResult(e.Exception);
            Page.ExceptionThrown += (_, e) => pageTcs.TrySetResult(e.Exception);

            await worker.EvaluateFunctionAsync(
                "() => { setTimeout(() => { throw new Error('worker error'); }); }"
            );

            var workerException = await workerTcs.Task.WithTimeout();
            var pageException = await pageTcs.Task.WithTimeout();
            Assert.That(workerException, Is.SameAs(pageException));
            Assert.That(workerException.Text, Does.Contain("worker error"));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers",
                "should report each worker exception on the page exactly once"
            )
        ]
        public async Task ShouldReportEachWorkerExceptionOnThePageExactlyOnce()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("RemoteException is only implemented for CDP.");
            }

            var worker = await CreateWorkerAsync();
            var exceptions = new List<string>();
            var pageErrors = new List<string>();
            var barrier = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.ExceptionThrown += (_, e) =>
            {
                lock (exceptions)
                {
                    exceptions.Add(e.Exception.Text);
                }

                if (e.Exception.Text.Contains("second"))
                {
                    barrier.TrySetResult(true);
                }
            };
            Page.PageError += (_, e) =>
            {
                lock (pageErrors)
                {
                    pageErrors.Add(e.Message);
                }
            };

            await worker.EvaluateFunctionAsync(
                @"() => {
                setTimeout(() => { throw new Error('first'); });
                setTimeout(() => { throw new Error('second'); });
            }"
            );
            await barrier.Task.WithTimeout();

            Assert.That(exceptions.Where(t => t.Contains("first")).Count(), Is.EqualTo(1));
            Assert.That(pageErrors.Where(m => m.Contains("first")).Count(), Is.EqualTo(1));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers",
                "should expose the remote exception via a moved handle"
            )
        ]
        public async Task ShouldExposeTheRemoteExceptionViaAMovedHandle()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("RemoteException is only implemented for CDP.");
            }

            var workerCreatedTcs = new TaskCompletionSource<WebWorker>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);
            await Page.EvaluateFunctionAsync(
                @"() => {
                globalThis.worker = new Worker(`data:text/javascript,self.onmessage = () => {
                    const error = new Error('custom');
                    error.code = 'E_WORKER';
                    throw error;
                };`);
            }"
            );
            var worker = await workerCreatedTcs.Task;

            var handleTcs = new TaskCompletionSource<IJSHandle>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            worker.ExceptionThrown += (_, e) => handleTcs.TrySetResult(e.Exception.Handle.Move());
            await Page.EvaluateFunctionAsync("() => globalThis.worker.postMessage(null)");

            await using var handle = await handleTcs.Task.WithTimeout();
            Assert.That(
                await handle.EvaluateFunctionAsync<string>("error => error.code"),
                Is.EqualTo("E_WORKER")
            );
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "should work with console logs")]
        public async Task ShouldWorkWithConsoleLogs()
        {
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            Page.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await Page.EvaluateFunctionAsync(
                "() => new Worker(`data:text/javascript,console.log(1,2,3,this)`)"
            );
            var log = await consoleTcs.Task;

            Assert.That(log.Text, Does.Contain("1 2 3").Or.Contain("1 2 3"));
            Assert.That(log.Args, Has.Count.EqualTo(4));
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "can be closed")]
        public async Task CanBeClosed()
        {
            var workerCreatedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerCreated += (_, e) => workerCreatedTcs.TrySetResult(e.Worker);

            await Page.GoToAsync(TestConstants.ServerUrl + "/worker/worker.html");
            await workerCreatedTcs.Task;
            var worker = Page.Workers[0];
            var workerClosedTcs = new TaskCompletionSource<WebWorker>();
            Page.WorkerDestroyed += (_, e) => workerClosedTcs.TrySetResult(e.Worker);

            Assert.That(worker.Url, Does.Contain("worker.js"));
            await worker.CloseAsync();
            Assert.That(await workerClosedTcs.Task, Is.SameAs(worker));
        }

        [Test, PuppeteerTest("worker.spec", "Workers console", "should work")]
        public async Task ConsoleShouldWork()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync("() => console.log('hello', 5, {foo: 'bar'})");

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Text, Does.Contain("hello").And.Contain("5"));
            Assert.That(message.Type, Is.EqualTo(ConsoleType.Log));
            Assert.That(message.Args, Has.Count.EqualTo(3));
            Assert.That(await message.Args[0].JsonValueAsync<string>(), Is.EqualTo("hello"));
            Assert.That(await message.Args[1].JsonValueAsync<int>(), Is.EqualTo(5));
        }

        [Test, PuppeteerTest("worker.spec", "Workers console", "should work for Error instances")]
        public async Task ConsoleShouldWorkForErrorInstances()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync("() => console.log(new Error('test error'))");

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Text, Does.Contain("test error").Or.EqualTo("JSHandle@error"));
            Assert.That(message.Type, Is.EqualTo(ConsoleType.Log));
            Assert.That(message.Args, Has.Count.EqualTo(1));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers console",
                "should return the first line of the error message in text()"
            )
        ]
        public async Task ConsoleShouldReturnFirstLineOfErrorMessageInText()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync(
                "() => console.log(new Error('test error\\nsecond line'))"
            );

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Text, Does.Contain("test error").Or.EqualTo("JSHandle@error"));
            Assert.That(message.Type, Is.EqualTo(ConsoleType.Log));
        }

        [Test, PuppeteerTest("worker.spec", "Workers console", "should work for console.trace")]
        public async Task ConsoleShouldWorkForConsoleTrace()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync("() => console.trace('calling console.trace')");

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Type, Is.EqualTo(ConsoleType.Trace));
            Assert.That(message.Text, Is.EqualTo("calling console.trace"));
        }

        [Test, PuppeteerTest("worker.spec", "Workers console", "should work for console.dir")]
        public async Task ConsoleShouldWorkForConsoleDir()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync("() => console.dir('calling console.dir')");

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Type, Is.EqualTo(ConsoleType.Dir));
            Assert.That(message.Text, Is.EqualTo("calling console.dir"));
        }

        [Test, PuppeteerTest("worker.spec", "Workers console", "should work for console.warn")]
        public async Task ConsoleShouldWorkForConsoleWarn()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync("() => console.warn('calling console.warn')");

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Type, Is.EqualTo(ConsoleType.Warning));
            Assert.That(message.Text, Is.EqualTo("calling console.warn"));
        }

        [Test, PuppeteerTest("worker.spec", "Workers console", "should work for console.error")]
        public async Task ConsoleShouldWorkForConsoleError()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync("() => console.error('calling console.error')");

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Type, Is.EqualTo(ConsoleType.Error));
            Assert.That(message.Text, Is.EqualTo("calling console.error"));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers console",
                "should work for console.log with promise"
            )
        ]
        public async Task ConsoleShouldWorkForConsoleLogWithPromise()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync(
                "() => console.log(Promise.resolve('should not wait until resolved!'))"
            );

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Type, Is.EqualTo(ConsoleType.Log));
            Assert.That(message.Text, Does.Contain("promise").Or.Contain("Promise"));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers console",
                "should work for different console API calls with timing functions"
            )
        ]
        public async Task ConsoleShouldWorkForTimingFunctions()
        {
            var worker = await CreateWorkerAsync();
            var messages = new List<ConsoleMessage>();
            worker.Console += (_, e) => messages.Add(e.Message);

            await worker.EvaluateFunctionAsync(
                @"() => {
                console.time('calling console.time');
                console.timeEnd('calling console.time');
            }"
            );

            Assert.That(messages, Has.Count.EqualTo(1));
            Assert.That(messages[0].Type, Is.EqualTo(ConsoleType.TimeEnd));
            Assert.That(messages[0].Text, Does.Contain("calling console.time"));
        }

        [
            Test,
            PuppeteerTest(
                "worker.spec",
                "Workers console",
                "should work for different console API calls with group functions"
            )
        ]
        public async Task ConsoleShouldWorkForGroupFunctions()
        {
            var worker = await CreateWorkerAsync();
            var messages = new List<ConsoleMessage>();
            worker.Console += (_, e) => messages.Add(e.Message);

            await worker.EvaluateFunctionAsync(
                @"() => {
                console.group('calling console.group');
                console.groupEnd();
            }"
            );

            Assert.That(messages, Has.Count.EqualTo(2));
            Assert.That(messages[0].Type, Is.EqualTo(ConsoleType.StartGroup));
            Assert.That(messages[1].Type, Is.EqualTo(ConsoleType.EndGroup));
            Assert.That(messages[0].Text, Does.Contain("calling console.group"));
        }

        [Test, PuppeteerTest("worker.spec", "Workers console", "should return remote objects")]
        public async Task ConsoleShouldReturnRemoteObjects()
        {
            var worker = await CreateWorkerAsync();
            var consoleTcs = new TaskCompletionSource<ConsoleMessage>();
            worker.Console += (_, e) => consoleTcs.TrySetResult(e.Message);

            await worker.EvaluateFunctionAsync(
                @"() => {
                globalThis.test = 1;
                console.log(1, 2, 3, globalThis);
            }"
            );

            var message = await consoleTcs.Task.WithTimeout();
            Assert.That(message.Text, Does.Contain("1 2 3"));
            Assert.That(message.Args, Has.Count.EqualTo(4));
        }

        [Test, PuppeteerTest("worker.spec", "Workers", "should work with waitForNetworkIdle")]
        public async Task ShouldWorkWithWaitForNetworkIdle()
        {
            var workerCreatedTcs = new TaskCompletionSource<bool>();
            Page.WorkerCreated += (_, _) => workerCreatedTcs.TrySetResult(true);

            await Task.WhenAll(
                workerCreatedTcs.Task,
                Page.GoToAsync(
                    TestConstants.ServerUrl + "/worker/worker.html",
                    new NavigationOptions { WaitUntil = new[] { WaitUntilNavigation.Networkidle0 } }
                )
            );

            await Page.WaitForNetworkIdleAsync(new WaitForNetworkIdleOptions { Timeout = 3000 });
        }

        [
            Test,
            PuppeteerTest("worker.spec", "Workers", "should retrieve body for main worker requests")
        ]
        public async Task ShouldRetrieveBodyForMainWorkerRequests()
        {
            IResponse testResponse = null;
            var workerUrl = TestConstants.ServerUrl + "/worker/worker.js";

            Page.Response += (_, e) =>
            {
                if (e.Response.Request.Url == workerUrl)
                {
                    testResponse = e.Response;
                }
            };

            var workerCreatedTcs = new TaskCompletionSource<bool>();
            Page.WorkerCreated += (_, _) => workerCreatedTcs.TrySetResult(true);

            await Task.WhenAll(
                workerCreatedTcs.Task,
                Page.GoToAsync(
                    TestConstants.ServerUrl + "/worker/worker.html",
                    new NavigationOptions { WaitUntil = new[] { WaitUntilNavigation.Networkidle0 } }
                )
            );

            Assert.That(testResponse, Is.Not.Null);
            var text = await testResponse.TextAsync();
            Assert.That(text, Does.Contain("hello from the worker"));
        }

        private static Task<IRequest> WaitForWorkerRequestAsync(WebWorker worker, string url)
        {
            var tcs = new TaskCompletionSource<IRequest>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            worker.Request += (_, e) =>
            {
                if (e.Request.Url == url)
                {
                    tcs.TrySetResult(e.Request);
                }
            };
            return tcs.Task;
        }

        private static Task<IRequest> WaitForWorkerRequestFinishedAsync(
            WebWorker worker,
            string url
        )
        {
            var tcs = new TaskCompletionSource<IRequest>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            worker.RequestFinished += (_, e) =>
            {
                if (e.Request.Url == url)
                {
                    tcs.TrySetResult(e.Request);
                }
            };
            return tcs.Task;
        }

        private static Task<IResponse> WaitForWorkerResponseAsync(WebWorker worker, string url)
        {
            var tcs = new TaskCompletionSource<IResponse>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            worker.Response += (_, e) =>
            {
                if (e.Response.Url == url)
                {
                    tcs.TrySetResult(e.Response);
                }
            };
            return tcs.Task;
        }
    }
}
