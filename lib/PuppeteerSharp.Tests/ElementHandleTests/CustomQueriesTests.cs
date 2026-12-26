using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.ElementHandleTests
{
    public class CustomQueriesTests : PuppeteerPageBaseTest
    {
        public CustomQueriesTests()
            : base() { }

        [TearDown]
        public void ClearCustomQueryHandlers()
        {
            Browser.ClearCustomQueryHandlers();
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs Custom queries",
                "should register and unregister"
            )
        ]
        public async Task ShouldRegisterAndUnregister()
        {
            await Page.SetContentAsync("<div id='not-foo'></div><div id='foo'></div>");

            Browser.RegisterCustomQueryHandler(
                "getById",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => element.querySelector(`[id='${selector}']`)",
                }
            );

            var element = await Page.QuerySelectorAsync("getById/foo");
            Assert.That(
                await Page.EvaluateFunctionAsync<string>(@"(el) => el.id", element),
                Is.EqualTo("foo")
            );

            var handlerNamesAfterRegistering = Browser.GetCustomQueryHandlerNames();
            Assert.That(handlerNamesAfterRegistering, Does.Contain("getById"));

            // Unregister.
            Browser.UnregisterCustomQueryHandler("getById");
            try
            {
                await Page.QuerySelectorAsync("getById/foo");
                throw new PuppeteerException("Custom query handler name not set - throw expected");
            }
            catch (Exception ex)
            {
                Assert.That(
                    ex.Message,
                    Does.Not.Contain($"Custom query handler name not set - throw expected")
                );
            }

            var handlerNamesAfterUnregistering = Browser.GetCustomQueryHandlerNames();
            Assert.That(handlerNamesAfterUnregistering, Does.Not.Contain("getById"));
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs Custom queries",
                "should throw with invalid query names"
            )
        ]
        public void ShouldThrowWithInvalidQueryNames()
        {
            var ex = Assert.Throws<PuppeteerException>(() =>
                Browser.RegisterCustomQueryHandler(
                    "1/2/3",
                    new CustomQueryHandler
                    {
                        QueryOne =
                            "(element, selector) => element.querySelector(`[id='${selector}']`)",
                    }
                )
            );

            Assert.That(
                ex.Message,
                Is.EqualTo("Custom query handler names may only contain [a-zA-Z]")
            );
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs Custom queries",
                "should work for multiple elements"
            )
        ]
        public async Task ShouldWorkForMultipleElements()
        {
            await Page.SetContentAsync(
                "<div id='not-foo'></div><div class='foo'></div><div class='foo baz'>Foo2</div>"
            );

            Browser.RegisterCustomQueryHandler(
                "getByClass",
                new CustomQueryHandler
                {
                    QueryAll = "(element, selector) => element.querySelectorAll(`.${selector}`)",
                }
            );

            var elements = await Page.QuerySelectorAllAsync("getByClass/foo");
            var classNames = await Task.WhenAll(
                elements.Select(el =>
                    el.EvaluateFunctionAsync<string>("(element) => element.className")
                )
            );

            Assert.That(classNames.ToArray(), Is.EqualTo(new[] { "foo", "foo baz" }));
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs Custom queries",
                "should eval correctly"
            )
        ]
        public async Task ShouldEvalCorrectly()
        {
            await Page.SetContentAsync(
                "<div id='not-foo'></div><div class='foo'></div><div class='foo baz'>Foo2</div>"
            );

            Browser.RegisterCustomQueryHandler(
                "getByClass",
                new CustomQueryHandler
                {
                    QueryAll = "(element, selector) => element.querySelectorAll(`.${selector}`)",
                }
            );

            var elements = await Page.QuerySelectorAllHandleAsync("getByClass/foo")
                .EvaluateFunctionAsync<int>("(divs) =>  divs.length");

            Assert.That(elements, Is.EqualTo(2));
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs Custom queries",
                "should wait correctly with waitForSelector"
            )
        ]
        public async Task ShouldWaitCorrectlyWithWaitForSelector()
        {
            Browser.RegisterCustomQueryHandler(
                "getByClass",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => element.querySelector(`.${selector}`)",
                }
            );

            var waitFor = Page.WaitForSelectorAsync("getByClass/foo");

            await Page.SetContentAsync("<div id='not-foo'></div><div class='foo'></div>");

            var element = await waitFor;

            Assert.That(element, Is.Not.Null);
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs Custom queries",
                "should wait correctly with waitForSelector on an element"
            )
        ]
        public async Task ShouldWaitCorrectlyWithWaitForSelectorOnAnElement()
        {
            Browser.RegisterCustomQueryHandler(
                "getByClass",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => element.querySelector(`.${selector}`)",
                }
            );

            var waitFor = Page.WaitForSelectorAsync("getByClass/foo");

            await Page.SetContentAsync(
                "<div id=\"not-foo\"></div><div class=\"bar\">bar2</div><div class=\"foo\">Foo1</div>"
            );

            var element = await waitFor;

            Assert.That(element, Is.Not.Null);

            var innerWaitFor = element.WaitForSelectorAsync("getByClass/bar");

            await element.EvaluateFunctionAsync(
                "(el) => el.innerHTML = '<div class=\"bar\">bar1</div>'"
            );

            element = await innerWaitFor;
            Assert.That(
                await element.EvaluateFunctionAsync<string>("(el) => el.innerText"),
                Is.EqualTo("bar1")
            );
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs Custom queries",
                "should work when both queryOne and queryAll are registered"
            )
        ]
        public async Task ShouldWorkWhenBothQueryOneAndQueryAllAreRegistered()
        {
            await Page.SetContentAsync(
                "<div id=\"not-foo\"></div><div class=\"foo\"><div id=\"nested-foo\" class=\"foo\"/></div><div class=\"foo baz\">Foo2</div>"
            );

            Browser.RegisterCustomQueryHandler(
                "getByClass",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => element.querySelector(`.${selector}`)",
                    QueryAll = "(element, selector) => element.querySelectorAll(`.${selector}`)",
                }
            );

            var element = await Page.QuerySelectorAsync("getByClass/foo");
            Assert.That(element, Is.Not.Null);
            var elements = await Page.QuerySelectorAllAsync("getByClass/foo");
            Assert.That(elements, Has.Length.EqualTo(3));
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs Custom queries",
                "should eval when both queryOne and queryAll are registered"
            )
        ]
        public async Task ShouldEvalWhenBothQueryOneAndQueryAllAreRegistered()
        {
            await Page.SetContentAsync(
                "<div id=\"not-foo\"></div><div class=\"foo\">text</div><div class=\"foo baz\">content</div>"
            );

            Browser.RegisterCustomQueryHandler(
                "getByClass",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => element.querySelector(`.${selector}`)",
                    QueryAll = "(element, selector) => element.querySelectorAll(`.${selector}`)",
                }
            );

            var txtContent = await Page.QuerySelectorAsync("getByClass/foo")
                .EvaluateFunctionAsync<string>("(div) =>  div.textContent");

            Assert.That(txtContent, Is.EqualTo("text"));

            var txtContents = await Page.QuerySelectorAllHandleAsync("getByClass/foo")
                .EvaluateFunctionAsync<string>(
                    "(divs) =>  divs.map((d) => d.textContent).join('')"
                );

            Assert.That(txtContents, Is.EqualTo("textcontent"));
        }

        // Not in upstream: ScriptInjector keeps the minified script's variables away from handlers.
        [Test]
        public async Task ShouldSeePageGlobalsFromACustomQueryHandler()
        {
            Browser.RegisterCustomQueryHandler(
                "globals",
                new CustomQueryHandler { QueryAll = "(element, selector) => [$(selector)]" }
            );
            await Page.SetContentAsync(
                "<div id='foo'></div><script>window.$ = id => document.getElementById(id);</script>"
            );

            // Page globals only exist for queries that run without isolation.
            var elements = await Page.QuerySelectorAllAsync(
                "globals/foo",
                new QueryOptions { Isolate = false }
            );

            Assert.That(elements, Has.Length.EqualTo(1));
        }

        // Not in upstream: upstream has no test for these two checks in CustomQueryHandler.ts.
        [TestCase("foo-bar")]
        [TestCase("1abc")]
        [TestCase("abc\n")]
        public void ShouldThrowWithANameThatIsOnlyPartlyLetters(string name)
        {
            var ex = Assert.Throws<PuppeteerException>(() =>
                Browser.RegisterCustomQueryHandler(
                    name,
                    new CustomQueryHandler { QueryOne = "(element) => element" }
                )
            );

            Assert.That(
                ex.Message,
                Is.EqualTo("Custom query handler names may only contain [a-zA-Z]")
            );
        }

        [Test]
        public void ShouldThrowWhenUnregisteringAnUnknownHandler()
        {
            var ex = Assert.Throws<PuppeteerException>(() =>
                Browser.UnregisterCustomQueryHandler("unknownHandler")
            );

            Assert.That(
                ex.Message,
                Is.EqualTo("Cannot unregister unknown handler: unknownHandler")
            );
        }

        [Test]
        public void ShouldThrowWhenRegisteringOverAnExistingHandler()
        {
            var handler = new CustomQueryHandler { QueryOne = "(element) => element" };
            Browser.RegisterCustomQueryHandler("existingHandler", handler);

            var ex = Assert.Throws<PuppeteerException>(() =>
                Browser.RegisterCustomQueryHandler("existingHandler", handler)
            );

            Assert.That(
                ex.Message,
                Is.EqualTo("Cannot register over existing handler: existingHandler")
            );
        }

        // Not in upstream: upstream checks custom handlers before the built-in ones.
        [Test]
        public async Task ShouldPreferACustomHandlerOverABuiltInOneWithTheSameName()
        {
            await Page.SetContentAsync("<div id='foo'></div>");
            Browser.RegisterCustomQueryHandler(
                "pierce",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => element.querySelector(`#${selector}`)",
                }
            );

            Assert.That(await Page.QuerySelectorAsync("pierce/foo"), Is.Not.Null);
        }

        // Not in upstream: upstream has no test for the case of a selector prefix.
        [Test]
        public async Task ShouldMatchCustomHandlerNamesCaseSensitively()
        {
            await Page.SetContentAsync("<div id='lower'></div><div id='upper'></div>");
            Browser.RegisterCustomQueryHandler(
                "byId",
                new CustomQueryHandler { QueryOne = "(element) => element.querySelector('#lower')" }
            );
            Browser.RegisterCustomQueryHandler(
                "ById",
                new CustomQueryHandler { QueryOne = "(element) => element.querySelector('#upper')" }
            );

            var lower = await Page.QuerySelectorAsync("byId/x");
            var upper = await Page.QuerySelectorAsync("ById/x");

            Assert.That(
                await lower.EvaluateFunctionAsync<string>("(e) => e.id"),
                Is.EqualTo("lower")
            );
            Assert.That(
                await upper.EvaluateFunctionAsync<string>("(e) => e.id"),
                Is.EqualTo("upper")
            );
        }

        // Not in upstream: upstream has no test for the order of the names.
        [Test]
        public void ShouldListHandlerNamesInRegistrationOrder()
        {
            var handler = new CustomQueryHandler { QueryOne = "(element) => element" };
            Browser.RegisterCustomQueryHandler("first", handler);
            Browser.RegisterCustomQueryHandler("second", handler);
            Browser.UnregisterCustomQueryHandler("first");
            Browser.RegisterCustomQueryHandler("third", handler);

            Assert.That(
                Browser.GetCustomQueryHandlerNames(),
                Is.EqualTo(new[] { "second", "third" })
            );
        }

        // Not in upstream: XPathAsync and WaitForXPathAsync don't exist upstream.
        [Test]
        [Obsolete]
        public async Task ShouldKeepXPathMethodsWhenACustomHandlerIsNamedXPath()
        {
            await Page.SetContentAsync("<div id='foo'></div>");
            Browser.RegisterCustomQueryHandler(
                "xpath",
                new CustomQueryHandler { QueryOne = "() => null", QueryAll = "() => []" }
            );

            Assert.That(await Page.XPathAsync("//div"), Has.Length.EqualTo(1));
            var body = await Page.QuerySelectorAsync("body");
            Assert.That(await body.XPathAsync("//div"), Has.Length.EqualTo(1));
#pragma warning disable CS0618 // WaitForXPathAsync is obsolete
            Assert.That(await Page.WaitForXPathAsync("//div"), Is.Not.Null);
#pragma warning restore CS0618
        }

        // Not in upstream: a context that already holds PuppeteerUtil gets handlers registered later.
        [Test]
        public async Task ShouldUseAHandlerRegisteredAfterTheContextInjectedPuppeteerUtil()
        {
            await Page.SetContentAsync("<div id='foo'></div>");
            Assert.That(await Page.QuerySelectorAsync("pierce/#foo"), Is.Not.Null);

            Browser.RegisterCustomQueryHandler(
                "lateHandler",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => element.querySelector(`#${selector}`)",
                }
            );

            Assert.That(await Page.QuerySelectorAsync("lateHandler/foo"), Is.Not.Null);
        }

        // Not in upstream: upstream shares one "updated" flag, so only the first context to query
        // after a registration gets the new handler.
        [Test]
        public async Task ShouldUseALateHandlerInEveryContext()
        {
            await Page.SetContentAsync("<div id='foo'></div>");
            await using var otherPage = await Context.NewPageAsync();
            await otherPage.SetContentAsync("<div id='foo'></div>");
            Assert.That(await Page.QuerySelectorAsync("pierce/#foo"), Is.Not.Null);
            Assert.That(await otherPage.QuerySelectorAsync("pierce/#foo"), Is.Not.Null);

            Browser.RegisterCustomQueryHandler(
                "lateHandler",
                new CustomQueryHandler
                {
                    QueryOne = "(element, selector) => element.querySelector(`#${selector}`)",
                }
            );

            Assert.That(await Page.QuerySelectorAsync("lateHandler/foo"), Is.Not.Null);
            Assert.That(await otherPage.QuerySelectorAsync("lateHandler/foo"), Is.Not.Null);
        }

        // Not in upstream: upstream is single-threaded.
        [Test]
        public async Task ShouldNotKeepTheScriptOfAHandlerUnregisteredWhileRegistering()
        {
            const string name = "concurrentHandler";
            var handler = new CustomQueryHandler { QueryOne = "(element) => element" };
            using var done = new CancellationTokenSource();
            var started = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );

            var unregistering = Task.Run(() =>
            {
                while (!done.IsCancellationRequested)
                {
                    try
                    {
                        Browser.UnregisterCustomQueryHandler(name);
                    }
                    catch (PuppeteerException)
                    {
                        // Nothing is registered under the name.
                    }

                    started.TrySetResult(true);
                }
            });

            // Without this the loop below could finish before anything unregisters.
            await started.Task;

            for (var i = 0; i < 20_000; i++)
            {
                try
                {
                    Browser.RegisterCustomQueryHandler(name, handler);
                }
                catch (PuppeteerException)
                {
                    // The previous registration is still there.
                }
            }

            done.Cancel();
            await unregistering;
            Browser.ClearCustomQueryHandlers();

            Assert.That(ScriptInjector.Default.Get(), Does.Not.Contain(name));
        }
    }
}
