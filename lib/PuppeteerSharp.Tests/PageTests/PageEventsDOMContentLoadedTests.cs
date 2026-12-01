using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.PageTests
{
    public class PageEventsDOMContentLoadedTests : PuppeteerPageBaseTest
    {
        public PageEventsDOMContentLoadedTests()
            : base() { }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.Events.DOMContentLoaded",
                "should fire when expected"
            )
        ]
        public async Task ShouldFireWhenExpected()
        {
            var _ = Page.GoToAsync(TestConstants.AboutBlank);
            var completion = new TaskCompletionSource<bool>();
            Page.DOMContentLoaded += (_, _) => completion.SetResult(true);
            await completion.Task;
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.Events.DOMContentLoaded",
                "should not fire for iframes"
            )
        ]
        public async Task ShouldNotFireForIframes()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var count = 0;
            Page.DOMContentLoaded += (_, _) => count++;
            await FrameUtils.AttachFrameAsync(Page, "frame1", TestConstants.EmptyPage);
            Assert.That(count, Is.Zero);
        }
    }
}
