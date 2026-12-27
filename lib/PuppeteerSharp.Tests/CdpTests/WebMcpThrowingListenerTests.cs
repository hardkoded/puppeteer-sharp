using System;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.CdpTests;

// The frame raises ToolsRemoved while it clears its contexts, so a throwing listener must not
// reach the code that clears them.
public class WebMcpThrowingListenerTests : PuppeteerBaseTest
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    [
        Test,
        PuppeteerTest(
            "webmcp.spec",
            "Page.webmcp",
            "should keep the session when a toolsremoved listener throws"
        )
    ]
    public async Task ShouldKeepTheSessionWhenAToolsRemovedHandlerThrows()
    {
        await using var browser = await LaunchAsync(
            new() { Args = ["--enable-features=WebMCP"], AcceptInsecureCerts = true },
            TestConstants.LoggerFactory
        );
        var page = (CdpPage)await browser.NewPageAsync();
        await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

        var added = new TaskCompletionSource<bool>();
        var removed = new TaskCompletionSource<bool>();
        page.WebMcp.ToolsAdded += (_, _) => added.TrySetResult(true);
        page.WebMcp.ToolsRemoved += (_, _) =>
        {
            removed.TrySetResult(true);
            throw new InvalidOperationException("listener");
        };
        await page.EvaluateFunctionAsync(
            @"async () => {
                await document.modelContext.registerTool({
                    name: 'nav-tool',
                    description: 'A tool',
                    execute: () => {},
                });
            }"
        );
        await added.Task.WithTimeout(_timeout);

        await page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");
        await removed.Task.WithTimeout(_timeout);

        Assert.That(
            await page.EvaluateExpressionAsync<int>("1 + 1").WithTimeout(_timeout),
            Is.EqualTo(2)
        );
    }
}
