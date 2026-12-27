using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.TouchScreenTests;

public class TouchscreenBidiFailedActionTests : PuppeteerPageBaseTest
{
    [Test, PuppeteerTest("touchscreen.spec", "Touchscreen", "should not send a failed move again")]
    public async Task ShouldNotSendAFailedMoveAgain()
    {
        if (PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("CDP accepts moves outside of the viewport.");
        }

        await Page.GoToAsync(TestConstants.ServerUrl + "/input/touchscreen.html");
        var touch = await Page.Touchscreen.TouchStartAsync(0, 0);

        Assert.CatchAsync(() => touch.MoveAsync(-100, 0));

        await touch.MoveAsync(15, 15);
        await touch.EndAsync();
    }
}
