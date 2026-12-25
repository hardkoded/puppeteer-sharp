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
    }
}
