using System.Text.Json;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.QueryHandlers;

namespace PuppeteerSharp.Tests.GetQueryHandler
{
    public class GetQueryHandlerTests : PuppeteerBaseTest
    {
        private const string Spec = "GetQueryHandler.test";
        private const string Resolution = "getQueryHandlerAndSelector handler resolution";
        private const string Polling = "getQueryHandlerAndSelector polling";

        [
            Test,
            PuppeteerTest(
                Spec,
                Resolution,
                "resolves built-in prefix handlers with / and = separators"
            )
        ]
        public void ResolvesBuiltInPrefixHandlers()
        {
            foreach (var separator in new[] { "/", "=" })
            {
                AssertResolves<AriaQueryHandler>(
                    $"aria{separator}Submit",
                    "Submit",
                    WaitForFunctionPollingOption.Raf
                );
                AssertResolves<PierceQueryHandler>($"pierce{separator}div", "div");
                AssertResolves<XPathQueryHandler>($"xpath{separator}//div", "//div");
                AssertResolves<TextQueryHandler>($"text{separator}Hello", "Hello");
            }
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                Resolution,
                "resolves custom query handlers with / and = separators"
            )
        ]
        public void ResolvesCustomQueryHandlers() => AssertResolvesCustomHandler("myCustom");

        [
            Test,
            PuppeteerTest(
                Spec,
                Resolution,
                "prefers custom query handlers over built-in handlers with the same prefix"
            )
        ]
        public void PrefersCustomQueryHandlersOverBuiltInHandlers() =>
            AssertResolvesCustomHandler("text");

        [
            Test,
            PuppeteerTest(Spec, Resolution, "falls back to CSSQueryHandler for unknown prefixes")
        ]
        public void FallsBackToCssQueryHandlerForUnknownPrefixes() =>
            AssertResolves<CssQueryHandler>("unknown/foo", "unknown/foo");

        [
            Test,
            PuppeteerTest(
                Spec,
                Resolution,
                "preserves original selector for pure CSS and serializes P-selectors"
            )
        ]
        public void PreservesOriginalSelectorForPureCssAndSerializesPSelectors()
        {
            AssertResolves<CssQueryHandler>("div > span", "div > span");
            AssertResolves<PQueryHandler>(
                "div >>> span",
                JsonSerializer.Serialize(
                    new object[] { new object[] { new[] { "div" }, ">>>", new[] { "span" } } }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                Spec,
                Resolution,
                "falls back to CSSQueryHandler when P-selector parsing throws"
            )
        ]
        public void FallsBackToCssQueryHandlerWhenPSelectorParsingThrows()
        {
            AssertResolves<CssQueryHandler>("div$span", "div$span");
            AssertResolves<CssQueryHandler>("div[unclosed", "div[unclosed");
            AssertResolves<CssQueryHandler>("::-p-text(unclosed", "::-p-text(unclosed");
        }

        [Test, PuppeteerTest(Spec, Resolution, "preserves line breaks in P-selector arguments")]
        public void PreservesLineBreaksInPSelectorArguments() =>
            AssertResolves<PQueryHandler>(
                "::-p-text(Order\nconfirmed)",
                JsonSerializer.Serialize(
                    new object[]
                    {
                        new object[]
                        {
                            new object[] { new { name = "text", value = "Order\nconfirmed" } },
                        },
                    }
                )
            );

        // Not in upstream: upstream has no test for the case of a selector prefix.
        [TestCase("Aria/x")]
        [TestCase("PIERCE/x")]
        [TestCase("Text=x")]
        [TestCase("XPath/x")]
        public void KeepsASelectorWhosePrefixDiffersInCase(string selector)
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector(selector)
                    .UpdatedSelector,
                Is.EqualTo(selector)
            );
        }

        // Not in upstream: upstream has no test for a custom handler named after a built-in one.
        [Test]
        public void UsesRafPollingForACustomHandlerNamedAria()
        {
            var registry = new CustomQuerySelectorRegistry();
            registry.RegisterCustomQueryHandler(
                "aria",
                new CustomQueryHandler { QueryOne = "(element) => element" }
            );

            try
            {
                var (_, queryHandler, polling) = registry.GetQueryHandlerAndSelector("aria/x");

                // The built-in aria handler polls on RAF too.
                Assert.That(queryHandler.QuerySelector, Does.Contain("customQuerySelectors"));
                Assert.That(polling, Is.EqualTo(WaitForFunctionPollingOption.Raf));
            }
            finally
            {
                // The injected scripts are shared by all registries.
                registry.ClearCustomQueryHandlers();
            }
        }

        [Test, PuppeteerTest(Spec, Polling, "uses mutation polling for a CSS selector")]
        public void UsesMutationPollingForACssSelector()
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("div > span")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Mutation)
            );
        }

        [
            Test,
            PuppeteerTest(Spec, Polling, "uses RAF polling for a CSS selector with a pseudo class")
        ]
        public void UsesRafPollingForACssSelectorWithAPseudoClass()
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("input:focus")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Raf)
            );
        }

        [Test, PuppeteerTest(Spec, Polling, "uses mutation polling for a P selector")]
        public void UsesMutationPollingForAPSelector()
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("div >>> ::-p-text(a)")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Mutation)
            );
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("::-p-text-normalized(a)")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Mutation)
            );
        }

        [
            Test,
            PuppeteerTest(Spec, Polling, "uses RAF polling for a P selector with a pseudo class")
        ]
        public void UsesRafPollingForAPSelectorWithAPseudoClass()
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("div:focus >>> span")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Raf)
            );
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("input:focus ::-p-text(a)")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Raf)
            );
        }

        [Test, PuppeteerTest(Spec, Polling, "uses RAF polling for a P selector with an ARIA query")]
        public void UsesRafPollingForAPSelectorWithAnAriaQuery()
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("div >>> ::-p-aria(a)")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Raf)
            );
        }

        private static void AssertResolves<THandler>(
            string selector,
            string updatedSelector,
            WaitForFunctionPollingOption polling = WaitForFunctionPollingOption.Mutation
        )
        {
            var result = CustomQuerySelectorRegistry.Default.GetQueryHandlerAndSelector(selector);

            Assert.That(result.UpdatedSelector, Is.EqualTo(updatedSelector));
            Assert.That(result.QueryHandler, Is.TypeOf<THandler>());
            Assert.That(result.Polling, Is.EqualTo(polling));
        }

        // A registry of its own keeps the handler away from the tests that run at the same time.
        private static void AssertResolvesCustomHandler(string name)
        {
            var registry = new CustomQuerySelectorRegistry();
            registry.RegisterCustomQueryHandler(
                name,
                new CustomQueryHandler { QueryOne = "() => null" }
            );

            try
            {
                var slash = registry.GetQueryHandlerAndSelector($"{name}/foo");
                var equals = registry.GetQueryHandlerAndSelector($"{name}=bar");

                Assert.That(slash.UpdatedSelector, Is.EqualTo("foo"));
                Assert.That(equals.UpdatedSelector, Is.EqualTo("bar"));
                Assert.That(slash.Polling, Is.EqualTo(WaitForFunctionPollingOption.Mutation));
                Assert.That(equals.Polling, Is.EqualTo(WaitForFunctionPollingOption.Mutation));
                Assert.That(slash.QueryHandler.QuerySelector, Does.Contain("customQuerySelectors"));
                Assert.That(equals.QueryHandler, Is.SameAs(slash.QueryHandler));
            }
            finally
            {
                // The injected scripts are shared by all registries.
                registry.ClearCustomQueryHandlers();
            }
        }
    }
}
