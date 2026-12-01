using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.PageTests
{
    public class PageEventsLoadTests : PuppeteerPageBaseTest
    {
        public PageEventsLoadTests()
            : base() { }

        [Test, PuppeteerTest("page.spec", "Page Page.Events.Load", "should fire when expected")]
        public async Task ShouldFireWhenExpected()
        {
            var _ = Page.GoToAsync(TestConstants.AboutBlank);
            var completion = new TaskCompletionSource<bool>();
            Page.Load += (_, _) => completion.SetResult(true);
            await completion.Task;
        }

        [Test, PuppeteerTest("page.spec", "Page Page.Events.Load", "should not fire for iframes")]
        public async Task ShouldNotFireForIframes()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var count = 0;
            Page.Load += (_, _) => count++;
            await FrameUtils.AttachFrameAsync(Page, "frame1", TestConstants.EmptyPage);
            Assert.That(count, Is.Zero);
        }
    }
}
