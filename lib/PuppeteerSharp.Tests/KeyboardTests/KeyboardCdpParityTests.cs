using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.KeyboardTests;

public class KeyboardCdpParityTests : PuppeteerPageBaseTest
{
    [Test, PuppeteerTest("keyboard.spec", "Keyboard", "should hold modifiers pressed by side")]
    public async Task ShouldHoldModifiersPressedBySide()
    {
        await Page.GoToAsync(TestConstants.ServerUrl + "/input/textarea.html");
        await Page.EvaluateFunctionAsync(
            @"() => window.addEventListener('keydown', e => window.modifiers =
                [e.altKey, e.ctrlKey, e.metaKey, e.shiftKey].join(), true)"
        );

        var cases = new[]
        {
            ("AltLeft", "true,false,false,false"),
            ("ControlRight", "false,true,false,false"),
            ("MetaLeft", "false,false,true,false"),
            ("ShiftRight", "false,false,false,true"),
        };

        foreach (var (key, expected) in cases)
        {
            await Page.Keyboard.DownAsync(key);
            await Page.Keyboard.PressAsync("F1");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("window.modifiers"),
                Is.EqualTo(expected),
                key
            );

            await Page.Keyboard.UpAsync(key);
            await Page.Keyboard.PressAsync("F1");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("window.modifiers"),
                Is.EqualTo("false,false,false,false"),
                key
            );
        }
    }

    [Test, PuppeteerTest("keyboard.spec", "Keyboard", "should type one code point at a time")]
    public async Task ShouldTypeOneCodePointAtATime()
    {
        await Page.GoToAsync(TestConstants.ServerUrl + "/input/textarea.html");
        await Page.FocusAsync("textarea");
        await Page.EvaluateFunctionAsync(
            @"() => {
                window.keys = [];
                window.addEventListener('keydown', e => window.keys.push(e.key), true);
            }"
        );

        await Page.Keyboard.TypeAsync("\r\ne\u0301");

        Assert.That(
            await Page.EvaluateExpressionAsync<string>("document.querySelector('textarea').value"),
            Is.EqualTo("\n\ne\u0301")
        );
        Assert.That(
            await Page.EvaluateExpressionAsync<string>("window.keys.slice(0, 3).join()"),
            Is.EqualTo("Enter,Enter,e")
        );
    }
}
