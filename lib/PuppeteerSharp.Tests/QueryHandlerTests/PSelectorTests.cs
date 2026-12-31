using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.QueryHandlerTests
{
    public class PSelectorTests : PuppeteerPageBaseTest
    {
        public PSelectorTests()
            : base() { }

        [TearDown]
        public void ClearCustomQueryHandlers()
        {
            Browser.ClearCustomQueryHandlers();
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with CSS selectors"
            )
        ]
        public async Task ShouldWorkWithCssSelectors()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync("div > button");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("b"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with puppeteer pseudo classes"
            )
        ]
        public async Task ShouldWorkWithPuppeteerPseudoClasses()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync("button::-p-text(world)");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("b"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with deep combinators"
            )
        ]
        public async Task ShouldWorkWithDeepCombinators()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");

            // div >>>> div (direct shadow child combinator)
            var element = await Page.QuerySelectorAsync("div >>>> div");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("c"));

            // div >>> div (deep descendant combinator)
            var elements = await Page.QuerySelectorAllAsync("div >>> div");
            Assert.That(
                await elements.ElementAt(1).EvaluateFunctionAsync<string>("element => element.id"),
                Is.EqualTo("d")
            );

            // #c >>>> div
            var elements2 = await Page.QuerySelectorAllAsync("#c >>>> div");
            Assert.That(
                await elements2.First().EvaluateFunctionAsync<string>("element => element.id"),
                Is.EqualTo("d")
            );

            // #c >>> div
            var elements3 = await Page.QuerySelectorAllAsync("#c >>> div");
            Assert.That(
                await elements3.First().EvaluateFunctionAsync<string>("element => element.id"),
                Is.EqualTo("d")
            );
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should apply compound selectors to direct children of shadow roots"
            )
        ]
        public async Task ShouldApplyCompoundSelectorsToDirectChildrenOfShadowRoots()
        {
            await Page.SetContentAsync("<my-card></my-card>");
            await Page.EvaluateFunctionAsync(
                @"() => {
                    const shadow = document
                        .querySelector('my-card')
                        .attachShadow({ mode: 'open' });
                    shadow.innerHTML = `
                        <button id=""a"" class=""primary"">Save <i id=""b"" class=""icon"">x</i></button>
                        <button id=""c"">Save</button>
                    `;
                }"
            );

            async Task<string[]> IdsAsync(string selector)
            {
                await using var elements = await Page.QuerySelectorAllHandleAsync(selector);
                return await elements.EvaluateFunctionAsync<string[]>(
                    "elements => elements.map(element => element.id)"
                );
            }

            Assert.That(
                await IdsAsync("my-card >>>> ::-p-text(Save).primary"),
                Is.EqualTo(new[] { "a" })
            );
            Assert.That(
                await IdsAsync("my-card >>>> ::-p-text(Save):not(.primary)"),
                Is.EqualTo(new[] { "c" })
            );
            Assert.That(
                await IdsAsync("my-card >>>> ::-p-text(Save) > i"),
                Is.EqualTo(new[] { "b" })
            );
            Assert.That(
                await IdsAsync("my-card >>>> ::-p-text(Save) + button"),
                Is.EqualTo(new[] { "c" })
            );
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with text selectors"
            )
        ]
        public async Task ShouldWorkWithTextSelectors()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync("div ::-p-text(world)");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("b"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should query light DOM and slotted text of shadow hosts"
            )
        ]
        public async Task ShouldQueryLightDomAndSlottedTextOfShadowHosts()
        {
            await Page.SetContentAsync(
                @"
                <main><h1>Cart</h1><my-button>Checkout</my-button></main>
                <div id=""wrap""
                  ><my-list><li>One</li><li>Two</li></my-list></div
                >
            "
            );

            await Page.EvaluateFunctionAsync(
                @"() => {
                for (const h of document.querySelectorAll('my-button')) {
                    h.attachShadow({mode: 'open'}).innerHTML =
                        '<button><slot></slot></button>';
                }
                for (const h of document.querySelectorAll('my-list')) {
                    h.attachShadow({mode: 'open'}).innerHTML = '<ul><slot></slot></ul>';
                }
            }"
            );

            const string tagNames = "els => els.map(e => e.tagName.toLowerCase())";
            var checkout = await Page.QuerySelectorAllHandleAsync("::-p-text(Checkout)");
            Assert.That(
                await checkout.EvaluateFunctionAsync<string[]>(tagNames),
                Is.EqualTo(new[] { "my-button" })
            );

            var two = await Page.QuerySelectorAllHandleAsync("::-p-text(Two)");
            Assert.That(
                await two.EvaluateFunctionAsync<string[]>(tagNames),
                Is.EqualTo(new[] { "li" })
            );

            var one = await Page.QuerySelectorAllHandleAsync("#wrap ::-p-text(One)");
            Assert.That(
                await one.EvaluateFunctionAsync<string[]>(tagNames),
                Is.EqualTo(new[] { "li" })
            );
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with normalized text selectors"
            )
        ]
        public async Task ShouldWorkWithNormalizedTextSelectors()
        {
            // The markup is passed as is to keep its whitespace as written.
            const string markup =
                "<p id=\"a\">Order\n    confirmed</p>"
                + "<p id=\"b\">Multi   spaced\t\fwords</p>"
                + "<p id=\"c\">\n    Padded text\n</p>"
                + "<input id=\"d\" value=\"In   put\" />";
            await Page.SetContentAsync(markup);

            Assert.That(await Ids("::-p-text(Order confirmed)"), Is.Empty);
            Assert.That(await Ids("::-p-text(Order\n    confirmed)"), Is.EqualTo(new[] { "a" }));
            Assert.That(await Ids("::-p-text(No such\ntext)"), Is.Empty);
            Assert.That(
                await Ids("::-p-text-normalized(Order confirmed)"),
                Is.EqualTo(new[] { "a" })
            );
            Assert.That(
                await Ids("::-p-text-normalized(Multi spaced words)"),
                Is.EqualTo(new[] { "b" })
            );
            Assert.That(await Ids("::-p-text-normalized(Padded text)"), Is.EqualTo(new[] { "c" }));
            Assert.That(await Ids("::-p-text-normalized(In put)"), Is.EqualTo(new[] { "d" }));
            // Whitespace in the selector is normalized as well.
            Assert.That(
                await Ids("::-p-text-normalized(Order   confirmed)"),
                Is.EqualTo(new[] { "a" })
            );
            Assert.That(
                await Ids("::-p-text-normalized(\"Multi  spaced\twords\")"),
                Is.EqualTo(new[] { "b" })
            );
            Assert.That(await Ids("::-p-text-normalized(Orderconfirmed)"), Is.Empty);
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should not normalize non-breaking spaces in normalized text selectors"
            )
        ]
        public async Task ShouldNotNormalizeNonBreakingSpacesInNormalizedTextSelectors()
        {
            await Page.SetContentAsync("<p id=\"a\">Total:&nbsp;42</p>");

            Assert.That(await Page.QuerySelectorAsync("::-p-text-normalized(Total: 42)"), Is.Null);
            var element = await Page.QuerySelectorAsync("::-p-text-normalized(Total:\u00A042)");
            Assert.That(element, Is.Not.Null);
            Assert.That(
                await element.EvaluateFunctionAsync<string>("element => element.id"),
                Is.EqualTo("a")
            );
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should combine normalized text selectors with other selectors"
            )
        ]
        public async Task ShouldCombineNormalizedTextSelectorsWithOtherSelectors()
        {
            await Page.SetContentAsync(
                "<div id=\"a\"><span>Place</span>\n  <span>order</span></div>"
                    + "<div id=\"b\"></div>"
            );
            await Page.EvaluateFunctionAsync(
                @"() => {
                const shadow = document.querySelector('#b').attachShadow({mode: 'open'});
                shadow.innerHTML = '<button id=""c"">Place\n    order</button>';
            }"
            );

            // Selects the deepest elements containing the text, including the ones
            // in shadow roots.
            Assert.That(
                await Ids("::-p-text-normalized(Place order)"),
                Is.EqualTo(new[] { "a", "c" })
            );
            Assert.That(
                await Ids("#a::-p-text-normalized(Place order)"),
                Is.EqualTo(new[] { "a" })
            );
            Assert.That(
                await Ids("#b >>> button::-p-text-normalized(Place order)"),
                Is.EqualTo(new[] { "c" })
            );
            var host = await Page.QuerySelectorAsync("#b");
            Assert.That(host, Is.Not.Null);
            Assert.That(
                await host.QuerySelectorAllAsync("::-p-text-normalized(Place order)"),
                Has.Length.EqualTo(1)
            );
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should clear caches for normalized text selectors"
            )
        ]
        public async Task ShouldClearCachesForNormalizedTextSelectors()
        {
            await Page.SetContentAsync("<p id=\"a\">Order\n    pending</p>");

            Assert.That(
                await Page.QuerySelectorAsync("::-p-text-normalized(Order pending)"),
                Is.Not.Null
            );
            Assert.That(
                await Page.QuerySelectorAsync("::-p-text-normalized(Order confirmed)"),
                Is.Null
            );

            await Page.EvaluateFunctionAsync(
                "() => { document.querySelector('#a').firstChild.nodeValue = 'Order\\n    confirmed'; }"
            );

            Assert.That(
                await Page.QuerySelectorAsync("::-p-text-normalized(Order pending)"),
                Is.Null
            );
            Assert.That(
                await Page.QuerySelectorAsync("::-p-text-normalized(Order confirmed)"),
                Is.Not.Null
            );
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should wait for normalized text selectors"
            )
        ]
        public async Task ShouldWaitForNormalizedTextSelectors()
        {
            await Page.SetContentAsync("<div id=\"root\"></div>");

            var waitTask = Page.WaitForSelectorAsync("::-p-text-normalized(Place order)");
            await Page.EvaluateFunctionAsync(
                @"() => {
                document.querySelector('#root').innerHTML =
                    '<button onclick=""window.clicked = true"">Place\n    order</button>';
            }"
            );
            var button = await waitTask;
            Assert.That(button, Is.Not.Null);

            await Page.Locator("::-p-text-normalized(Place order)").ClickAsync();
            Assert.That(await Page.EvaluateFunctionAsync<bool>("() => window.clicked"), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work ARIA selectors"
            )
        ]
        public async Task ShouldWorkAriaSelectors()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync("div ::-p-aria(world)");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("b"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work for ARIA selectors in multiple isolated worlds"
            )
        ]
        public async Task ShouldWorkForAriaSelectorsInMultipleIsolatedWorlds()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.WaitForSelectorAsync("::-p-aria(world)");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("b"));

            // $ would add ARIA query handler to the main world.
            await element.QuerySelectorAsync("::-p-aria(world)");

            var element2 = await Page.WaitForSelectorAsync("::-p-aria(world)");
            Assert.That(element2, Is.Not.Null);
            var id2 = await element2.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id2, Is.EqualTo("b"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work ARIA selectors with role"
            )
        ]
        public async Task ShouldWorkAriaSelectorsWithRole()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync("::-p-aria(world[role=\"button\"])");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("b"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work ARIA selectors with name and role"
            )
        ]
        public async Task ShouldWorkAriaSelectorsWithNameAndRole()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync(
                "::-p-aria([name=\"world\"][role=\"button\"])"
            );
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("b"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work XPath selectors"
            )
        ]
        public async Task ShouldWorkXPathSelectors()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync("div ::-p-xpath(//button)");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("b"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with custom selectors"
            )
        ]
        public async Task ShouldWorkWithCustomSelectors()
        {
            Browser.RegisterCustomQueryHandler(
                "div",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => document.querySelector('div')",
                }
            );

            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync("::-p-div");
            Assert.That(element, Is.Not.Null);
            var id = await element.EvaluateFunctionAsync<string>("element => element.id");
            Assert.That(id, Is.EqualTo("a"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with custom selectors with args"
            )
        ]
        public async Task ShouldWorkWithCustomSelectorsWithArgs()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            Browser.RegisterCustomQueryHandler(
                "div",
                new CustomQueryHandler
                {
                    QueryOne =
                        "(element, selector) => selector === 'true' ? document.querySelector('div') : document.querySelector('button')",
                }
            );

            {
                var element = await Page.QuerySelectorAsync("::-p-div(true)");
                Assert.That(element, Is.Not.Null);
                var id = await element.EvaluateFunctionAsync<string>("element => element.id");
                Assert.That(id, Is.EqualTo("a"));
            }
            {
                var element = await Page.QuerySelectorAsync("::-p-div(\"true\")");
                Assert.That(element, Is.Not.Null);
                var id = await element.EvaluateFunctionAsync<string>("element => element.id");
                Assert.That(id, Is.EqualTo("a"));
            }
            {
                var element = await Page.QuerySelectorAsync("::-p-div('true')");
                Assert.That(element, Is.Not.Null);
                var id = await element.EvaluateFunctionAsync<string>("element => element.id");
                Assert.That(id, Is.EqualTo("a"));
            }
            {
                var element = await Page.QuerySelectorAsync("::-p-div");
                Assert.That(element, Is.Not.Null);
                var id = await element.EvaluateFunctionAsync<string>("element => element.id");
                Assert.That(id, Is.EqualTo("b"));
            }
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with :hover"
            )
        ]
        public async Task ShouldWorkWithHover()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var button = await Page.QuerySelectorAsync("div ::-p-text(world)");
            Assert.That(button, Is.Not.Null);
            await button.HoverAsync();

            var button2 = await Page.QuerySelectorAsync("div ::-p-text(world):hover");
            Assert.That(button2, Is.Not.Null);
            var textContent = await button2.EvaluateFunctionAsync<string>(
                "span => span.textContent"
            );
            Assert.That(textContent, Is.EqualTo("world"));
            var tagName = await button2.EvaluateFunctionAsync<string>("span => span.tagName");
            Assert.That(tagName, Is.EqualTo("BUTTON"));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should match querySelector* ordering"
            )
        ]
        public async Task ShouldMatchQuerySelectorOrdering()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            foreach (var list in Permute(new[] { "div", "button", "span" }))
            {
                var selector = string.Join(
                    ",",
                    list.Select(s => s == "button" ? "::-p-text(world)" : s)
                );
                var elements = await Page.QuerySelectorAllAsync(selector);
                var actual = new List<string>();
                foreach (var element in elements)
                {
                    actual.Add(
                        await element.EvaluateFunctionAsync<string>("element => element.id")
                    );
                }

                Assert.That(string.Join(",", actual), Is.EqualTo("a,b,f,c"));
            }
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should work with selector lists"
            )
        ]
        public async Task ShouldWorkWithSelectorLists()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var elements = await Page.QuerySelectorAllAsync("div, ::-p-text(world)");
            Assert.That(elements.Count(), Is.EqualTo(3));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should not have duplicate elements from selector lists"
            )
        ]
        public async Task ShouldNotHaveDuplicateElementsFromSelectorLists()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var elements = await Page.QuerySelectorAllAsync("::-p-text(world), button");
            Assert.That(elements.Count(), Is.EqualTo(1));
        }

        [
            Test,
            PuppeteerTest(
                "queryhandler.spec",
                "Query handler tests P selectors",
                "should handle escapes"
            )
        ]
        public async Task ShouldHandleEscapes()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/p-selectors.html");
            var element = await Page.QuerySelectorAsync(
                ":scope >>> ::-p-text(My name is Jun \\(pronounced like \"June\"\\))"
            );
            Assert.That(element, Is.Not.Null);

            var element2 = await Page.QuerySelectorAsync(
                ":scope >>> ::-p-text(\"My name is Jun (pronounced like \\\"June\\\")\")"
            );
            Assert.That(element2, Is.Not.Null);

            var element3 = await Page.QuerySelectorAsync(
                ":scope >>> ::-p-text(My name is Jun \\(pronounced like \"June\"\\)\")"
            );
            Assert.That(element3, Is.Null);

            var element4 = await Page.QuerySelectorAsync(
                ":scope >>> ::-p-text(\"My name is Jun \\(pronounced like \"June\"\\))"
            );
            Assert.That(element4, Is.Null);
        }

        private static List<T[]> Permute<T>(T[] inputs)
        {
            var results = new List<T[]>();
            for (var i = 0; i < inputs.Length; i++)
            {
                var remaining = inputs.Take(i).Concat(inputs.Skip(i + 1)).ToArray();
                var permutations = Permute(remaining);
                var value = inputs[i];
                if (permutations.Count == 0)
                {
                    results.Add(new[] { value });
                    continue;
                }

                foreach (var part in permutations)
                {
                    results.Add(new[] { value }.Concat(part).ToArray());
                }
            }

            return results;
        }

        private async Task<string[]> Ids(string selector)
        {
            var handle = await Page.QuerySelectorAllHandleAsync(selector);
            return await handle.EvaluateFunctionAsync<string[]>(
                "elements => elements.map(element => element.id)"
            );
        }
    }
}
