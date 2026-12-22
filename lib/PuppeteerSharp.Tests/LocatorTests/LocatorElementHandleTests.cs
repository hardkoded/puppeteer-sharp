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
            var locator = button.AsLocator();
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
            var release = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            await Locator
                .Race(Page.Locator("div"), button.AsLocator().FilterHandle(_ => release.Task))
                .WaitAsync();

            release.SetResult(true);

            // The losing attempt finishes in the background.
            await Task.Delay(500);
            Assert.That(((JSHandle)button).Disposed, Is.False);
        }
    }
}
