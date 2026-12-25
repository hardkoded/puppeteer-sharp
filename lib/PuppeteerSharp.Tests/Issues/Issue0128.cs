using NUnit.Framework;

namespace PuppeteerSharp.Tests.Issues
{
    public class Issue0128 : PuppeteerBaseTest
    {
        public void LauncherShouldFailGracefully()
        {
            Assert.ThrowsAsync<ProcessException>(async () =>
            {
                var options = TestConstants.DefaultBrowserOptions();
                options.Args = new[] { "--remote-debugging-port=-2" };
                await LaunchAsync(options, TestConstants.LoggerFactory);
            });
        }
    }
}
