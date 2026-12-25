using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;

namespace PuppeteerSharp.Tests.CdpTests;

public class OutOfProcessFrameAttachTests : PuppeteerPageBaseTest
{
    private const int FrameCount = 8;

    public OutOfProcessFrameAttachTests()
    {
        DefaultOptions = TestConstants.DefaultBrowserOptions();
        DefaultOptions.Args = ["--site-per-process"];
    }

    // Adding the frames at once makes some of their targets attach before their frame is known.
    [Test]
    public async Task ShouldAddPreloadScriptsAndExposedFunctionsToFramesThatAreNotKnownYet()
    {
        await Page.GoToAsync(TestConstants.EmptyPage);
        var script = await Page.EvaluateExpressionOnNewDocumentAsync("window.__preload = 1");
        await Page.ExposeFunctionAsync("exposed", () => 2);

        for (var i = 0; i < 3; i++)
        {
            await Page.EvaluateFunctionAsync(
                @"async (url, count) => {
                    document.body.textContent = '';
                    await Promise.all(Array.from({length: count}, () => new Promise(resolve => {
                        const frame = document.createElement('iframe');
                        frame.onload = resolve;
                        frame.src = url;
                        document.body.appendChild(frame);
                    })));
                }",
                TestConstants.CrossProcessHttpPrefix + "/empty.html",
                FrameCount
            );

            var frames = await WaitForChildFramesAsync();
            var values = await Task.WhenAll(frames.Select(CallExposedFunctionAsync));
            Assert.That(values, Is.All.EqualTo(3));
        }

        await Page.RemoveScriptToEvaluateOnNewDocumentAsync(script.Identifier);

        foreach (var frame in await WaitForChildFramesAsync())
        {
            await frame.GoToAsync(TestConstants.CrossProcessHttpPrefix + "/empty.html");
            Assert.That(
                await frame.EvaluateExpressionAsync<string>("typeof window.__preload"),
                Is.EqualTo("undefined")
            );
        }
    }

    private static async Task<int> CallExposedFunctionAsync(IFrame frame)
    {
        // The CDP binding is added after the frame has loaded.
        await frame.WaitForFunctionAsync(
            "() => window.puppeteer_exposed !== undefined",
            new WaitForFunctionOptions { Timeout = 5000 }
        );
        return await frame.EvaluateFunctionAsync<int>(
            "async () => window.__preload + await window.exposed()"
        );
    }

    private async Task<IFrame[]> WaitForChildFramesAsync()
    {
        IFrame[] frames = [];

        for (var i = 0; i < 100; i++)
        {
            frames = Page.Frames.Where(frame => frame != Page.MainFrame).ToArray();

            if (
                frames.Length == FrameCount
                && frames.All(frame => frame.Url.StartsWith(TestConstants.CrossProcessHttpPrefix))
            )
            {
                break;
            }

            await Task.Delay(50);
        }

        Assert.That(frames, Has.Length.EqualTo(FrameCount));
        return frames;
    }
}
