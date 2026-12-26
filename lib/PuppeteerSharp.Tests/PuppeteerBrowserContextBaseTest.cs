using System.Threading.Tasks;
using NUnit.Framework;

namespace PuppeteerSharp.Tests
{
    public class PuppeteerBrowserContextBaseTest : PuppeteerBrowserBaseTest
    {
        protected IBrowserContext Context { get; set; }

        [SetUp]
        public Task CreateContextAsync() =>
            RunHookAsync(async () => Context = await Browser.CreateBrowserContextAsync());

        // The browser outlives the test, so the context and its pages must not.
        [TearDown]
        public Task CloseContextAsync() =>
            RunHookAsync(async () =>
            {
                if (Context is not null)
                {
                    await Context.CloseAsync();
                    Context = null;
                }
            });
    }
}
