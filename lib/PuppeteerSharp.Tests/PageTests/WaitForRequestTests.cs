using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.PageTests
{
    public class WaitForRequestTests : PuppeteerPageBaseTest
    {
        [Test, PuppeteerTest("page.spec", "Page Page.waitForRequest", "should work")]
        public async Task ShouldWork()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var task = Page.WaitForRequestAsync(TestConstants.ServerUrl + "/digits/2.png");

            await Task.WhenAll(
                task,
                Page.EvaluateFunctionAsync(
                    @"() => {
                    fetch('/digits/1.png');
                    fetch('/digits/2.png');
                    fetch('/digits/3.png');
                }"
                )
            );
            Assert.That(task.Result.Url, Is.EqualTo(TestConstants.ServerUrl + "/digits/2.png"));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.waitForRequest", "should work with predicate")]
        public async Task ShouldWorkWithPredicate()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var task = Page.WaitForRequestAsync(request =>
                request.Url == TestConstants.ServerUrl + "/digits/2.png"
            );

            await Task.WhenAll(
                task,
                Page.EvaluateFunctionAsync(
                    @"() => {
                fetch('/digits/1.png');
                fetch('/digits/2.png');
                fetch('/digits/3.png');
            }"
                )
            );
            Assert.That(task.Result.Url, Is.EqualTo(TestConstants.ServerUrl + "/digits/2.png"));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.waitForRequest",
                "should work with async predicate"
            )
        ]
        public async Task ShouldWorkWithAsyncPredicate()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var task = Page.WaitForRequestAsync(request =>
                request.Url == TestConstants.ServerUrl + "/digits/2.png"
            );

            await Task.WhenAll(
                task,
                Page.EvaluateFunctionAsync(
                    @"() => {
                    fetch('/digits/1.png');
                    fetch('/digits/2.png');
                    fetch('/digits/3.png');
                }"
                )
            );
            Assert.That(task.Result.Url, Is.EqualTo(TestConstants.ServerUrl + "/digits/2.png"));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.waitForRequest", "should respect timeout")]
        public async Task ShouldRespectTimeout()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var exception = Assert.ThrowsAsync<TimeoutException>(async () =>
                await Page.WaitForRequestAsync(_ => false, new WaitForOptions(1))
            );

            Assert.That(exception.Message, Does.Contain("Timeout of 1 ms exceeded"));
        }

        [
            Test,
            PuppeteerTest("page.spec", "Page Page.waitForRequest", "should respect default timeout")
        ]
        public async Task ShouldRespectDefaultTimeout()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            Page.DefaultTimeout = 1;
            var exception = Assert.ThrowsAsync<TimeoutException>(async () =>
                await Page.WaitForRequestAsync(_ => false)
            );

            Assert.That(exception.Message, Does.Contain("Timeout of 1 ms exceeded"));
        }

        [
            Test,
            PuppeteerTest("page.spec", "Page Page.waitForRequest", "should work with no timeout")
        ]
        public async Task ShouldWorkWithNoTimeout()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var task = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/digits/2.png",
                new WaitForOptions(0)
            );

            await Task.WhenAll(
                task,
                Page.EvaluateFunctionAsync(
                    @"() => setTimeout(() => {
                    fetch('/digits/1.png');
                    fetch('/digits/2.png');
                    fetch('/digits/3.png');
                }, 50)"
                )
            );
            Assert.That(task.Result.Url, Is.EqualTo(TestConstants.ServerUrl + "/digits/2.png"));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.waitForRequest", "should be cancellable")]
        public async Task ShouldBeCancellable()
        {
            using var cts = new CancellationTokenSource();

            await Page.GoToAsync(TestConstants.EmptyPage);
            var task = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/abortme",
                new WaitForOptions { CancellationToken = cts.Token }
            );

            cts.Cancel();
            Assert.CatchAsync<OperationCanceledException>(() => task);
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.waitForRequest",
                "should preserve the original abort reason cause"
            )
        ]
        public void ShouldPreserveTheOriginalAbortReasonCause()
        {
            // A CancellationToken has no reason. What tells the caller why the wait was aborted
            // is the token of the exception.
            var cancellationToken = new CancellationToken(true);

            var exception = Assert.CatchAsync<OperationCanceledException>(() =>
                Page.WaitForRequestAsync(
                    TestConstants.ServerUrl + "/abortme",
                    new WaitForOptions { CancellationToken = cancellationToken }
                )
            );

            Assert.That(exception.CancellationToken, Is.EqualTo(cancellationToken));
        }
    }
}
