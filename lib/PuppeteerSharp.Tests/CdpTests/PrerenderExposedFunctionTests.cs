using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.CdpTests;

public class PrerenderExposedFunctionTests : PuppeteerPageBaseTest
{
    [Test]
    public async Task ShouldKeepExposedFunctionsAfterAPrerenderedPageActivates()
    {
        if (!PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("Prerendering is only supported over CDP.");
        }

        await Page.ExposeFunctionAsync("exposed", () => 2);
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");

        // The prerendered document fetches this once it has loaded.
        var prerendered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Server.SetRoute("/prerender/target.html?fromPrerendered", _ =>
        {
            prerendered.TrySetResult();
            return Task.CompletedTask;
        });

        await (await Page.WaitForSelectorAsync("button")).ClickAsync();
        await prerendered.Task.WithTimeout();
        await Task.WhenAll(Page.WaitForNavigationAsync(), Page.ClickAsync("a"));

        await Page.WaitForFunctionAsync("() => typeof window.exposed === 'function'");
        Assert.That(await Page.EvaluateExpressionAsync<int>("window.exposed()"), Is.EqualTo(2));
    }
}
