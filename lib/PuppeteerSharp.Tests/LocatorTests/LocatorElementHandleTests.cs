using System;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Locators;

namespace PuppeteerSharp.Tests.LocatorTests
{
    // No upstream specs cover these: upstream keeps the handle in these cases by construction.
    public class LocatorElementHandleTests : PuppeteerPageBaseTest
    {
        [Test]
        public async Task ShouldKeepTheHandleWhileWaitingForItToBeEnabled()
        {
            await Page.SetContentAsync(
                "<button disabled onclick=\"this.innerText = 'clicked';\">test</button>"
            );
            var button = await Page.QuerySelectorAsync("button");
            var thirdAttempt = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var attempts = 0;

            // The Action event only fires once the preconditions pass, so count attempts in a filter.
            var resultTask = button
                .AsLocator()
                .FilterHandle(_ =>
                {
                    if (++attempts == 3)
                    {
                        thirdAttempt.TrySetResult(true);
                    }

                    return Task.FromResult(true);
                })
                .SetTimeout(10_000)
                .ClickAsync();

            await thirdAttempt.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await button.EvaluateFunctionAsync("el => el.disabled = false");
            await resultTask;

            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        [Test]
        public async Task ShouldNotDisposeTheHandleWhenMapped()
        {
            await Page.SetContentAsync("<button>test</button>");
            var button = await Page.QuerySelectorAsync("button");

            await button.AsLocator().Map("el => el.innerText").WaitAsync();
            await button
                .AsLocator()
                .MapHandle(handle => handle.EvaluateFunctionHandleAsync("el => el.innerText"))
                .WaitAsync();

            Assert.That(((JSHandle)button).Disposed, Is.False);
        }

        [Test]
        public async Task ShouldNotDisposeTheHandleReturnedByTheMapper()
        {
            await Page.SetContentAsync("<button>test</button>");

            var handle = await Page.Locator("button").MapHandle(Task.FromResult).WaitHandleAsync();

            Assert.That(((JSHandle)handle).Disposed, Is.False);
        }

        [Test]
        public async Task ShouldNotDisposeTheHandleWhenItLosesARace()
        {
            await Page.SetContentAsync("<div>test</div><button>test</button>");
            var button = await Page.QuerySelectorAsync("button");
            var entered = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            // Continuations run inline on purpose: completing this task also completes
            // the losing branch, so there is nothing left to wait for afterwards.
            var release = new TaskCompletionSource<bool>();

            await Locator
                .Race(
                    Page.Locator("div")
                        .FilterHandle(async _ =>
                        {
                            await entered.Task;
                            return true;
                        }),
                    button
                        .AsLocator()
                        .FilterHandle(_ =>
                        {
                            entered.TrySetResult(true);
                            return release.Task;
                        })
                )
                .WaitAsync();

            // A thread pool thread has no synchronization context to defer the continuations.
            await Task.Run(() => release.SetResult(true));

            Assert.That(((JSHandle)button).Disposed, Is.False);
        }

        [Test]
        public async Task ShouldNotDisposeTheWinningHandleWhenALosingBranchReturnsIt()
        {
            await Page.SetContentAsync("<div>test</div><button>test</button>");
            var shared = await Page.QuerySelectorAsync("div");
            var button = await Page.QuerySelectorAsync("button");
            var entered = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            // Continuations run inline on purpose. The losing branch maps a caller-owned
            // handle, so it has no input to release asynchronously and completing this
            // task also completes it.
            var release = new TaskCompletionSource<IJSHandle>();

            var winner = await Locator
                .Race(
                    Page.Locator("div")
                        .MapHandle(async _ =>
                        {
                            await entered.Task;
                            return shared;
                        }),
                    button
                        .AsLocator()
                        .MapHandle(_ =>
                        {
                            entered.TrySetResult(true);
                            return release.Task;
                        })
                )
                .WaitHandleAsync();

            // A thread pool thread has no synchronization context to defer the continuations.
            await Task.Run(() => release.SetResult(shared));

            Assert.That(winner, Is.SameAs(shared));
            Assert.That(((JSHandle)winner).Disposed, Is.False);
        }
    }
}
