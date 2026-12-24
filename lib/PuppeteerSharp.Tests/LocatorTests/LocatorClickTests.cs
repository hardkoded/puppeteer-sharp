using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Locators;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.LocatorTests
{
    public class LocatorClickTests : PuppeteerPageBaseTest
    {
        [Test, PuppeteerTest("locator.spec", "Locator Locator.click", "should work")]
        public async Task ShouldWork()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            await Page.Locator("button").ClickAsync();

            var button = await Page.QuerySelectorAsync("button");
            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click",
                "should work for multiple selectors"
            )
        ]
        public async Task ShouldWorkForMultipleSelectors()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            await Page.Locator("::-p-text(test), ::-p-xpath(/button)").ClickAsync();

            var button = await Page.QuerySelectorAsync("button");
            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click",
                "should work if the element is out of viewport"
            )
        ]
        public async Task ShouldWorkIfTheElementIsOutOfViewport()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button style=\"margin-top: 600px;\" onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            await Page.Locator("button").ClickAsync();

            var button = await Page.QuerySelectorAsync("button");
            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click",
                "should work with element handles"
            )
        ]
        public async Task ShouldWorkWithElementHandles()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button style=\"margin-top: 600px;\" onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            var button = await Page.QuerySelectorAsync("button");
            Assert.That(button, Is.Not.Null);

            await button.AsLocator().ClickAsync();

            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click",
                "should work if the element becomes visible later"
            )
        ]
        public async Task ShouldWorkIfTheElementBecomesVisibleLater()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button style=\"display: none;\" onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            var button = await Page.QuerySelectorAsync("button");
            var resultTask = Page.Locator("button").ClickAsync();

            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("test"));

            await button.EvaluateFunctionAsync("el => el.style.display = 'block'");
            await resultTask;

            text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click",
                "should work if the element becomes enabled later"
            )
        ]
        public async Task ShouldWorkIfTheElementBecomesEnabledLater()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button disabled onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            var button = await Page.QuerySelectorAsync("button");
            var resultTask = Page.Locator("button").ClickAsync();

            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("test"));

            await button.EvaluateFunctionAsync("el => el.disabled = false");
            await resultTask;

            text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click",
                "should wait for a disabled fieldset to enable the element"
            )
        ]
        public async Task ShouldWaitForADisabledFieldsetToEnableTheElement()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                @"<fieldset disabled>
                    <legend>
                        <button onclick=""this.innerText = 'clicked';"">legend</button>
                    </legend>
                    <button onclick=""this.innerText = 'clicked';"">body</button>
                </fieldset>"
            );

            // A control in the first legend of a disabled fieldset stays enabled.
            await Page.Locator("legend button").ClickAsync();
            var exception = Assert.ThrowsAsync<TimeoutException>(async () =>
            {
                await Page.Locator("legend + button").SetTimeout(500).ClickAsync();
            });
            Assert.That(exception.Message, Does.Contain("Timed out after waiting 500ms"));

            await Page.EvaluateFunctionAsync(
                "() => { document.querySelector('fieldset').disabled = false; }"
            );
            await Page.Locator("legend + button").ClickAsync();

            var texts = await Page.QuerySelectorAllHandleAsync("button")
                .EvaluateFunctionAsync<string[]>(
                    "buttons => buttons.map(button => button.innerText)"
                );
            Assert.That(texts, Is.EqualTo(new[] { "clicked", "clicked" }));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click",
                "should work if multiple conditions are satisfied later"
            )
        ]
        public async Task ShouldWorkIfMultipleConditionsAreSatisfiedLater()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button style=\"margin-top: 600px;\" style=\"display: none;\" disabled onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            var button = await Page.QuerySelectorAsync("button");
            var resultTask = Page.Locator("button").ClickAsync();

            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("test"));

            await button.EvaluateFunctionAsync(
                @"el => {
                el.disabled = false;
                el.style.display = 'block';
            }"
            );
            await resultTask;

            text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        [Test, PuppeteerTest("locator.spec", "Locator Locator.click", "should time out")]
        public async Task ShouldTimeOut()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button style=\"display: none;\" onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            var exception = Assert.ThrowsAsync<TimeoutException>(async () =>
            {
                await Page.Locator("button").SetTimeout(5000).ClickAsync();
            });

            Assert.That(exception.Message, Does.Contain("Timed out after waiting 5000ms"));
        }

        [
            Test,
            PuppeteerTest("locator.spec", "Locator Locator.click", "should retry clicks on errors")
        ]
        public async Task ShouldRetryClicksOnErrors()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button style=\"display: none;\" onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            var exception = Assert.ThrowsAsync<TimeoutException>(async () =>
            {
                await Page.Locator("button").SetTimeout(5000).ClickAsync();
            });

            Assert.That(exception.Message, Does.Contain("Timed out after waiting 5000ms"));
        }

        [Test, PuppeteerTest("locator.spec", "Locator Locator.click", "can be aborted")]
        public async Task CanBeAborted()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button style=\"display: none;\" onclick=\"this.innerText = 'clicked';\">test</button>"
            );

            using var cts = new CancellationTokenSource();
            var resultTask = Page.Locator("button")
                .SetTimeout(5000)
                .ClickAsync(new LocatorClickOptions { CancellationToken = cts.Token });

            await Task.Delay(2000);
            cts.Cancel();

            var exception = Assert.CatchAsync(async () => await resultTask);
            Assert.That(exception, Is.InstanceOf<OperationCanceledException>());
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click when the element is covered",
                "should include the error of the last attempt when timing out"
            )
        ]
        public async Task ShouldIncludeTheErrorOfTheLastAttemptWhenTimingOut()
        {
            await SetCoveredButtonContentAsync();

            var exception = Assert.ThrowsAsync<TimeoutException>(() =>
                Page.Locator("button").SetTimeout(5000).ClickAsync()
            );

            Assert.That(exception.Message, Is.EqualTo("Timed out after waiting 5000ms"));
            Assert.That(exception.InnerException, Is.InstanceOf<ElementCoveredException>());
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click when the element is covered",
                "should include the error of the last attempt when aborted"
            )
        ]
        public async Task ShouldIncludeTheErrorOfTheLastAttemptWhenAborted()
        {
            await SetCoveredButtonContentAsync();

            using var cts = new CancellationTokenSource();
            var locator = Page.Locator("button");
            var retried = WaitForSecondAttemptAsync(locator);
            var resultTask = locator.ClickAsync(
                new LocatorClickOptions { CancellationToken = cts.Token }
            );

            await retried;
            cts.Cancel();

            var exception = Assert.CatchAsync<OperationCanceledException>(() => resultTask);
            Assert.That(exception.CancellationToken, Is.EqualTo(cts.Token));
            Assert.That(exception.InnerException, Is.InstanceOf<ElementCoveredException>());
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click when the element is covered",
                "should retry the click until the element is no longer covered"
            )
        ]
        public async Task ShouldRetryTheClickUntilTheElementIsNoLongerCovered()
        {
            await SetCoveredButtonContentAsync();

            var locator = Page.Locator("button");
            var retried = WaitForSecondAttemptAsync(locator);
            var resultTask = locator.ClickAsync();

            await retried;
            await Page.EvaluateFunctionAsync("() => document.querySelector('#overlay').remove()");
            await resultTask;

            Assert.That(
                await Page.EvaluateFunctionAsync<string>(
                    "() => document.querySelector('button').innerText"
                ),
                Is.EqualTo("clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click when the element is covered",
                "should keep the handle of ElementHandle.asLocator between attempts"
            )
        ]
        public async Task ShouldKeepTheHandleOfAsLocatorBetweenAttempts()
        {
            await SetCoveredButtonContentAsync();

            await using var button = await Page.QuerySelectorAsync("button");
            var locator = button.AsLocator();
            var retried = WaitForSecondAttemptAsync(locator);
            var resultTask = locator.ClickAsync();

            await retried;
            await Page.EvaluateFunctionAsync("() => document.querySelector('#overlay').remove()");
            await resultTask;

            Assert.That(((JSHandle)button).Disposed, Is.False);
            Assert.That(
                await button.EvaluateFunctionAsync<string>("el => el.innerText"),
                Is.EqualTo("clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.click when the element is covered",
                "should include the error of the last attempt for ElementHandle.asLocator"
            )
        ]
        public async Task ShouldIncludeTheErrorOfTheLastAttemptForAsLocator()
        {
            await SetCoveredButtonContentAsync();

            await using var button = await Page.QuerySelectorAsync("button");
            using var cts = new CancellationTokenSource();
            var locator = button.AsLocator();
            var thirdAttempt = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var attempts = 0;
            locator.Action += (_, _) =>
            {
                if (++attempts == 3)
                {
                    thirdAttempt.TrySetResult(true);
                }
            };
            var resultTask = locator.ClickAsync(
                new LocatorClickOptions { CancellationToken = cts.Token }
            );

            await thirdAttempt.Task;
            cts.Cancel();

            var exception = Assert.CatchAsync<OperationCanceledException>(() => resultTask);
            Assert.That(exception.CancellationToken, Is.EqualTo(cts.Token));
            Assert.That(exception.InnerException, Is.InstanceOf<ElementCoveredException>());
            Assert.That(
                exception.InnerException.Message,
                Is.EqualTo("Node is covered by <div id=\"overlay\"> at the click point")
            );
            Assert.That(((JSHandle)button).Disposed, Is.False);
        }

        [Test, PuppeteerTest("locator.spec", "Locator Locator.click", "should work with a OOPIF")]
        public async Task ShouldWorkWithAOOPIF()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<iframe src=\"data:text/html,<button onclick=&quot;this.innerText = 'clicked';&quot;>test</button>\"></iframe>"
            );

            var frame = await Page.WaitForFrameAsync(f => f.Url.StartsWith("data"));

            await frame.Locator("button").ClickAsync();

            var button = await frame.QuerySelectorAsync("button");
            var text = await button.EvaluateFunctionAsync<string>("el => el.innerText");
            Assert.That(text, Is.EqualTo("clicked"));
        }

        // The locator emits an action event before every attempt, so the second
        // one means that a covered attempt failed and was retried.
        private static Task WaitForSecondAttemptAsync(Locator locator)
        {
            var secondAttempt = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var attempts = 0;
            locator.Action += (_, _) =>
            {
                if (++attempts == 2)
                {
                    secondAttempt.TrySetResult(true);
                }
            };

            return secondAttempt.Task;
        }

        private async Task SetCoveredButtonContentAsync()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                "<button onclick=\"this.innerText = 'clicked';\">test</button><div id=\"overlay\" style=\"position: fixed; inset: 0;\"></div>"
            );
        }
    }
}
