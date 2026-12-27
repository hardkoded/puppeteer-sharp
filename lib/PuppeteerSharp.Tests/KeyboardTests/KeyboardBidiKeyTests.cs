using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.KeyboardTests;

public class KeyboardBidiKeyTests : PuppeteerPageBaseTest
{
    [Test, PuppeteerTest("keyboard.spec", "Keyboard", "should press any single code point")]
    public async Task ShouldPressAnySingleCodePoint()
    {
        if (PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("CDP only presses the keys of the US keyboard layout.");
        }

        await Page.GoToAsync(TestConstants.ServerUrl + "/input/textarea.html");
        await Page.FocusAsync("textarea");

        await Page.Keyboard.PressAsync("ё");
        await Page.Keyboard.DownAsync("😊");
        await Page.Keyboard.UpAsync("😊");

        Assert.That(
            await Page.EvaluateExpressionAsync<string>("document.querySelector('textarea').value"),
            Is.EqualTo("ё😊")
        );
    }

    [Test, PuppeteerTest("keyboard.spec", "Keyboard", "should reject unsupported keys")]
    public void ShouldRejectUnsupportedKeys()
    {
        if (PuppeteerTestAttribute.IsCdp)
        {
            Assert.Ignore("CDP supports these keys.");
        }

        var exception = Assert.ThrowsAsync<PuppeteerException>(() =>
            Page.Keyboard.PressAsync("CapsLock")
        );

        Assert.That(
            exception.Message,
            Is.EqualTo("Key \"CapsLock\" is not supported by WebDriver BiDi.")
        );
    }
}
