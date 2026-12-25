using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.ElementHandleTests
{
    public class FocusTests : PuppeteerPageBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.focus",
                "should work for SVG elements"
            )
        ]
        public async Task ShouldWorkForSvgElements()
        {
            await Page.SetContentAsync(@"<svg tabindex=""0""></svg>");
            await using var svg = await Page.QuerySelectorAsync("svg");
            await svg.FocusAsync();
            Assert.That(
                await svg.EvaluateFunctionAsync<bool>(
                    "element => element === document.activeElement"
                ),
                Is.True
            );
        }
    }
}
