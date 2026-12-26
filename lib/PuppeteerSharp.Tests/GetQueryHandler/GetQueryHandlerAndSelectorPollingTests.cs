using NUnit.Framework;
using PuppeteerSharp.QueryHandlers;

namespace PuppeteerSharp.Tests.GetQueryHandler
{
    public class GetQueryHandlerAndSelectorPollingTests
    {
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

        [Test]
        public void UsesMutationPollingForACssSelector()
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("div > span")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Mutation)
            );
        }

        [Test]
        public void UsesRafPollingForACssSelectorWithAPseudoClass()
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("input:focus")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Raf)
            );
        }

        [Test]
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

        [Test]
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

        [Test]
        public void UsesRafPollingForAPSelectorWithAnAriaQuery()
        {
            Assert.That(
                CustomQuerySelectorRegistry
                    .Default.GetQueryHandlerAndSelector("div >>> ::-p-aria(a)")
                    .Polling,
                Is.EqualTo(WaitForFunctionPollingOption.Raf)
            );
        }
    }
}
