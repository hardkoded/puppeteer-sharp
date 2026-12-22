using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.LocatorTests
{
    public class LocatorFilterTests : PuppeteerPageBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator.prototype.filter",
                "should resolve as soon as the predicate matches"
            )
        ]
        public async Task ShouldResolveAsSoonAsThePredicateMatches()
        {
            await Page.SetContentAsync("<div id='test'>test</div>");
            var hoverTask = Page.Locator("#test")
                .SetTimeout(5000)
                .Filter("async (element) => element.getAttribute('clickable') === 'true'")
                .Filter("(element) => element.getAttribute('clickable') === 'true'")
                .HoverAsync();

            await Task.Delay(2000);
            await Page.EvaluateExpressionAsync(
                "document.querySelector('#test')?.setAttribute('clickable', 'true')"
            );

            await hoverTask;
        }

        [
            Test,
            PuppeteerTest("locator.spec", "Locator.prototype.filter", "should work with arguments")
        ]
        public async Task ShouldWorkWithArguments()
        {
            await Page.SetContentAsync("<div>test</div>");
            await using var expectedValue = await Page.EvaluateExpressionHandleAsync("'true'");
            var hoverTask = Page.Locator("div")
                .SetTimeout(5000)
                .Filter(
                    "async (element, attr, value) => element.getAttribute(attr) === value",
                    "clickable",
                    expectedValue
                )
                .Filter(
                    "(element, attr, value) => element.getAttribute(attr) === value",
                    "clickable",
                    expectedValue
                )
                .HoverAsync();

            await Task.Delay(2000);
            await Page.EvaluateExpressionAsync(
                "document.querySelector('div')?.setAttribute('clickable', 'true')"
            );

            await hoverTask;
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator.prototype.filter",
                "should work with mapped non-element values"
            )
        ]
        public async Task ShouldWorkWithMappedNonElementValues()
        {
            await Page.SetContentAsync("<div>test</div>");
            var result = Page.Locator("div")
                .SetTimeout(2000)
                .Map("(element) => element.getAttribute('clickable')")
                .Filter("(value, expected) => value === expected", "true")
                .WaitAsync<string>();

            await Page.EvaluateFunctionAsync(
                "() => document.querySelector('div')?.setAttribute('clickable', 'true')"
            );

            Assert.That(await result, Is.EqualTo("true"));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator.prototype.filter",
                "should work with FunctionLocator non-element values"
            )
        ]
        public async Task ShouldWorkWithFunctionLocatorNonElementValues()
        {
            await Page.EvaluateFunctionAsync("() => { globalThis.count = 1; }");
            var result = Page.LocatorFunction("() => ({ count: globalThis.count })")
                .SetTimeout(2000)
                .Filter("(state) => state.count >= 2")
                .WaitAsync<System.Text.Json.JsonElement>();

            await Page.EvaluateFunctionAsync("() => { globalThis.count = 2; }");

            Assert.That((await result).GetProperty("count").GetInt32(), Is.EqualTo(2));
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator.prototype.filter",
                "should honor setTimeout called after filter"
            )
        ]
        public async Task ShouldHonorSetTimeoutCalledAfterFilter()
        {
            await Page.SetContentAsync("<div>test</div>");
            await Page.Locator("div")
                .SetTimeout(50)
                .Filter(
                    @"async (element) => {
                        await new Promise(resolve => setTimeout(resolve, 150));
                        return element.textContent === 'test';
                    }"
                )
                .SetTimeout(2000)
                .HoverAsync();
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator.prototype.filter",
                "should dispose handles rejected by the filter predicate"
            )
        ]
        public async Task ShouldDisposeHandlesRejectedByTheFilterPredicate()
        {
            await Page.SetContentAsync("<div>test</div>");
            var handles = new List<IJSHandle>();
            var locator = Page.Locator("div")
                .SetTimeout(200)
                .FilterHandle(handle =>
                {
                    handles.Add(handle);
                    return Task.FromResult(false);
                });

            Assert.ThrowsAsync<TimeoutException>(() => locator.WaitHandleAsync());
            Assert.That(handles, Is.Not.Empty);
            Assert.That(handles.All(handle => handle.Disposed), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "locator.spec",
                "Locator.prototype.filter",
                "should dispose handles when the filter predicate throws"
            )
        ]
        public async Task ShouldDisposeHandlesWhenTheFilterPredicateThrows()
        {
            await Page.SetContentAsync("<div>test</div>");
            var handles = new List<IJSHandle>();
            var locator = Page.Locator("div")
                .SetTimeout(200)
                .FilterHandle(handle =>
                {
                    handles.Add(handle);
                    throw new InvalidOperationException("predicate failed");
                });

            Assert.ThrowsAsync<TimeoutException>(() => locator.WaitHandleAsync());
            Assert.That(handles, Is.Not.Empty);
            Assert.That(handles.All(handle => handle.Disposed), Is.True);
        }
    }
}
