using System;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Locators;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.LocatorTests
{
    public class LocatorFillTests : PuppeteerPageBaseTest
    {
        [Test, PuppeteerTest("locator.spec", "Locator Locator.fill", "should work for textarea")]
        public async Task ShouldWorkForTextarea()
        {
            await Page.SetContentAsync("<textarea></textarea>");

            await Page.Locator("textarea").FillAsync("test");

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('textarea')?.value === 'test'"
            );
            Assert.That(result, Is.True);
        }

        [Test, PuppeteerTest("locator.spec", "Locator Locator.fill", "should work for selects")]
        public async Task ShouldWorkForSelects()
        {
            await Page.SetContentAsync(
                @"
                <select>
                    <option value=""value1"">Option 1</option>
                    <option value=""value2"">Option 2</option>
                </select>"
            );

            await Page.Locator("select").FillAsync("value2");

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('select')?.value === 'value2'"
            );
            Assert.That(result, Is.True);
        }

        [Test, PuppeteerTest("locator.spec", "Locator Locator.fill", "should work for inputs")]
        public async Task ShouldWorkForInputs()
        {
            await Page.SetContentAsync("<input />");

            await Page.Locator("input").FillAsync("test");

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('input')?.value === 'test'"
            );
            Assert.That(result, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work if the input becomes enabled later"
            )
        ]
        public async Task ShouldWorkIfTheInputBecomesEnabledLater()
        {
            await Page.SetContentAsync("<input disabled />");

            var input = await Page.QuerySelectorAsync("input");
            var resultTask = Page.Locator("input").FillAsync("test");

            var value = await input.EvaluateFunctionAsync<string>("el => el.value");
            Assert.That(value, Is.EqualTo(string.Empty));

            await input.EvaluateFunctionAsync("el => el.disabled = false");
            await resultTask;

            value = await input.EvaluateFunctionAsync<string>("el => el.value");
            Assert.That(value, Is.EqualTo("test"));
        }

        [
            Test,
            PuppeteerTest("locator.spec", "Locator Locator.fill", "should work for contenteditable")
        ]
        public async Task ShouldWorkForContenteditable()
        {
            await Page.SetContentAsync("<div contenteditable=\"true\"></div>");

            await Page.Locator("div").FillAsync("test");

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('div')?.innerText === 'test'"
            );
            Assert.That(result, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work for pre-filled inputs"
            )
        ]
        public async Task ShouldWorkForPreFilledInputs()
        {
            await Page.SetContentAsync("<input value=\"te\" />");

            await Page.Locator("input").FillAsync("test");

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('input')?.value === 'test'"
            );
            Assert.That(result, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work for pre-filled contenteditable"
            )
        ]
        public async Task ShouldWorkForPreFilledContenteditable()
        {
            await Page.SetContentAsync("<div contenteditable=\"true\">te</div>");

            await Page.Locator("div").FillAsync("test");

            var result = await Page.EvaluateExpressionAsync<string>(
                "document.querySelector('div')?.innerText"
            );
            Assert.That(result, Is.EqualTo("test"));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should override pre-filled inputs"
            )
        ]
        public async Task ShouldOverridePreFilledInputs()
        {
            await Page.SetContentAsync("<input value=\"wrong prefix\" />");

            await Page.Locator("input").FillAsync("test");

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('input')?.value === 'test'"
            );
            Assert.That(result, Is.True);
        }

        [
            Test,
            PuppeteerTest("locator.spec", "Locator Locator.fill", "should work for non-text inputs")
        ]
        public async Task ShouldWorkForNonTextInputs()
        {
            await Page.SetContentAsync("<input type=\"color\" />");

            await Page.Locator("input").FillAsync("#333333");

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('input')?.value === '#333333'"
            );
            Assert.That(result, Is.True);
        }

        [Test, PuppeteerTest("locator.spec", "Locator Locator.fill", "should work for large text")]
        public async Task ShouldWorkForLargeText()
        {
            await Page.SetContentAsync("<textarea></textarea>");

            var largeText = new string('a', 1000);
            await Page.Locator("textarea").FillAsync(largeText);

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('textarea')?.value.length === 1000"
            );
            Assert.That(result, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work for large text in contenteditable"
            )
        ]
        public async Task ShouldWorkForLargeTextInContenteditable()
        {
            await Page.SetContentAsync("<div contenteditable=\"true\"></div>");

            var largeText = new string('a', 1000);
            await Page.Locator("div").FillAsync(largeText);

            var result = await Page.EvaluateExpressionAsync<bool>(
                "document.querySelector('div')?.innerText.length === 1000"
            );
            Assert.That(result, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work with a custom typing threshold"
            )
        ]
        public async Task ShouldWorkWithACustomTypingThreshold()
        {
            await Page.SetContentAsync("<input />");
            const string text = "abc";
            // threshold is 10, so it should type it.
            await Page.Locator("input")
                .FillAsync(text, new LocatorFillOptions { TypingThreshold = 10 });
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("document.querySelector('input').value"),
                Is.EqualTo(text)
            );

            await Page.SetContentAsync("<input />");
            // threshold is 2, so it should fill it directly.
            await Page.Locator("input")
                .FillAsync(text, new LocatorFillOptions { TypingThreshold = 2 });
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("document.querySelector('input').value"),
                Is.EqualTo(text)
            );
        }

        [Test, PuppeteerTest("locator.spec", "Locator Locator.fill", "should work for checkboxes")]
        public async Task ShouldWorkForCheckboxes()
        {
            await Page.SetContentAsync("<input type=\"checkbox\" />");

            await Page.Locator("input").FillAsync(true);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => (document.querySelector('input')?.checked === true) === true"
                ),
                Is.True
            );

            await Page.Locator("input").FillAsync(false);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => (document.querySelector('input')?.checked === true) === false"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest("locator.spec", "Locator Locator.fill", "should work for radio buttons")
        ]
        public async Task ShouldWorkForRadioButtons()
        {
            await Page.SetContentAsync("<input type=\"radio\" />");

            await Page.Locator("input").FillAsync(true);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => (document.querySelector('input')?.checked === true) === true"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work for custom ARIA checkboxes"
            )
        ]
        public async Task ShouldWorkForCustomAriaCheckboxes()
        {
            await Page.SetContentAsync(
                @"<div
                    role=""checkbox""
                    style=""width: 100px; height: 100px;""
                    onclick=""this.setAttribute('aria-checked', this.getAttribute('aria-checked') !== 'true')""
                    aria-checked=""false""
                ></div>"
            );

            await Page.Locator("[role=checkbox]").FillAsync(true);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('[role=checkbox]')?.getAttribute('aria-checked') === 'true'"
                ),
                Is.True
            );

            await Page.Locator("[role=checkbox]").FillAsync(false);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('[role=checkbox]')?.getAttribute('aria-checked') === 'false'"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work for custom ARIA radio buttons"
            )
        ]
        public async Task ShouldWorkForCustomAriaRadioButtons()
        {
            await Page.SetContentAsync(
                @"<div
                    role=""radio""
                    style=""width: 100px; height: 100px;""
                    onclick=""this.setAttribute('aria-checked', 'true')""
                    aria-checked=""false""
                ></div>"
            );

            await Page.Locator("[role=radio]").FillAsync(true);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('[role=radio]')?.getAttribute('aria-checked') === 'true'"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work for custom ARIA switches"
            )
        ]
        public async Task ShouldWorkForCustomAriaSwitches()
        {
            await Page.SetContentAsync(
                @"<div
                    role=""switch""
                    style=""width: 100px; height: 100px;""
                    onclick=""this.setAttribute('aria-checked', this.getAttribute('aria-checked') !== 'true')""
                    aria-checked=""false""
                ></div>"
            );

            await Page.Locator("[role=switch]").FillAsync(true);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('[role=switch]')?.getAttribute('aria-checked') === 'true'"
                ),
                Is.True
            );

            await Page.Locator("[role=switch]").FillAsync(false);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('[role=switch]')?.getAttribute('aria-checked') === 'false'"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work for custom ARIA mixed checkboxes"
            )
        ]
        public async Task ShouldWorkForCustomAriaMixedCheckboxes()
        {
            await Page.SetContentAsync(
                @"<div
                    role=""checkbox""
                    style=""width: 100px; height: 100px;""
                    onclick=""const next = {'mixed': 'true', 'true': 'false', 'false': 'true'}; this.setAttribute('aria-checked', next[this.getAttribute('aria-checked')])""
                    aria-checked=""mixed""
                ></div>"
            );

            await Page.Locator("[role=checkbox]").FillAsync(true);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('[role=checkbox]')?.getAttribute('aria-checked') === 'true'"
                ),
                Is.True
            );

            await Page.Locator("[role=checkbox]").FillAsync(false);
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('[role=checkbox]')?.getAttribute('aria-checked') === 'false'"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should fill readonly color inputs"
            )
        ]
        public async Task ShouldFillReadonlyColorInputs()
        {
            await Page.SetContentAsync("<input type=\"color\" readonly value=\"#000000\" />");

            await Page.Locator("input").SetTimeout(500).FillAsync("#ff0000");

            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector(\'input\').value"
                ),
                Is.EqualTo("#ff0000")
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should fill readonly range inputs"
            )
        ]
        public async Task ShouldFillReadonlyRangeInputs()
        {
            await Page.SetContentAsync("<input type=\"range\" readonly value=\"25\" />");

            await Page.Locator("input").SetTimeout(500).FillAsync("75");

            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector(\'input\').value"
                ),
                Is.EqualTo("75")
            );
        }

        [
            Test,
            PuppeteerTest("locator.spec", "Locator Locator.fill", "should reject readonly elements")
        ]
        public async Task ShouldRejectReadonlyElements()
        {
            var cases = new[]
            {
                (
                    "<input readonly value=\"fixed\" />",
                    "input",
                    "fixed",
                    "changed",
                    new[] { 100, 0 }
                ),
                (
                    "<textarea readonly>fixed</textarea>",
                    "textarea",
                    "fixed",
                    "changed",
                    new[] { 100, 0 }
                ),
                (
                    "<input type=\"number\" readonly value=\"7\" />",
                    "input",
                    "7",
                    "9",
                    new[] { 100, 0 }
                ),
                (
                    "<input type=\"date\" readonly value=\"2020-01-01\" />",
                    "input",
                    "2020-01-01",
                    "2021-02-03",
                    new[] { 100 }
                ),
            };

            foreach (var (markup, selector, value, newValue, typingThresholds) in cases)
            {
                foreach (var typingThreshold in typingThresholds)
                {
                    await Page.SetContentAsync(markup);

                    Assert.ThrowsAsync<TimeoutException>(() =>
                        Page.Locator(selector)
                            .SetTimeout(500)
                            .FillAsync(
                                newValue,
                                new LocatorFillOptions { TypingThreshold = typingThreshold }
                            )
                    );
                    Assert.That(
                        await Page.EvaluateExpressionAsync<string>(
                            $"document.querySelector('{selector}').value"
                        ),
                        Is.EqualTo(value),
                        $"{markup} with typing threshold {typingThreshold}"
                    );
                }
            }
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should preserve inputs on rejected values"
            )
        ]
        public async Task ShouldPreserveInputsOnRejectedValues()
        {
            var cases = new[]
            {
                ("number", "7", "abc", "12", new[] { 100, 0 }),
                ("date", "2020-01-01", "next tuesday", "2021-02-03", new[] { 100 }),
                ("time", "10:30", "noon", "12:30", new[] { 100 }),
            };

            foreach (var (type, value, newValue, acceptedValue, typingThresholds) in cases)
            {
                foreach (var typingThreshold in typingThresholds)
                {
                    var options = new LocatorFillOptions { TypingThreshold = typingThreshold };
                    var message = $"{type} with typing threshold {typingThreshold}";
                    await Page.SetContentAsync($"<input type=\"{type}\" value=\"{value}\" />");

                    Assert.ThrowsAsync<TimeoutException>(() =>
                        Page.Locator("input").SetTimeout(500).FillAsync(newValue, options)
                    );
                    Assert.That(
                        await Page.EvaluateExpressionAsync<string>(
                            "document.querySelector(\'input\').value"
                        ),
                        Is.EqualTo(value),
                        message
                    );

                    await Page.Locator("input").FillAsync(acceptedValue, options);
                    Assert.That(
                        await Page.EvaluateExpressionAsync<string>(
                            "document.querySelector(\'input\').value"
                        ),
                        Is.EqualTo(acceptedValue),
                        message
                    );
                }
            }
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should work if the input becomes writable later"
            )
        ]
        public async Task ShouldWorkIfTheInputBecomesWritableLater()
        {
            await Page.SetContentAsync("<input readonly value=\"fixed\" />");

            var input = await Page.QuerySelectorAsync("input");
            var resultTask = Page.Locator("input").FillAsync("test");

            Assert.That(
                await input.EvaluateFunctionAsync<string>("el => el.value"),
                Is.EqualTo("fixed")
            );

            await input.EvaluateFunctionAsync("el => el.readOnly = false");
            await resultTask;

            Assert.That(
                await input.EvaluateFunctionAsync<string>("el => el.value"),
                Is.EqualTo("test")
            );
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator Locator.fill",
                "should preserve the selection if no option matches the value"
            )
        ]
        public async Task ShouldPreserveTheSelectionIfNoOptionMatchesTheValue()
        {
            await Page.SetContentAsync(
                @"
                <select>
                    <option value=""a"">Option A</option>
                    <option value=""b"" selected>Option B</option>
                </select>"
            );

            Assert.ThrowsAsync<TimeoutException>(() =>
                Page.Locator("select").SetTimeout(500).FillAsync("zzz")
            );
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector(\'select\').value"
                ),
                Is.EqualTo("b")
            );
        }
    }
}
