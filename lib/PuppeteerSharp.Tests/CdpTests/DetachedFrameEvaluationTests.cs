using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.CdpTests;

public class DetachedFrameEvaluationTests : PuppeteerPageBaseTest
{
    [Test]
    public async Task ShouldFailAnEvaluationThatWaitsForTheContextOfADetachedFrame()
    {
        if (!PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("The test clears a CDP execution context.");
        }

        await Page.GoToAsync(TestConstants.EmptyPage);
        var frame = (Frame)
            await FrameUtils.AttachFrameAsync(Page, "frame", TestConstants.EmptyPage);
        var world = (IsolatedWorld)frame.MainRealm;

        // The state of a frame that lost its context and is then removed.
        world.ClearContext();
        var evaluation = frame.EvaluateExpressionAsync("1");
        world.Detach();

        var exception = Assert.ThrowsAsync<PuppeteerException>(() => evaluation.WithTimeout(5_000));
        Assert.That(exception.Message, Is.EqualTo("Execution context was destroyed"));
    }
}
