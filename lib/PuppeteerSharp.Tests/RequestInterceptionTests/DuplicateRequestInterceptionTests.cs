using System.Collections.Concurrent;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;

namespace PuppeteerSharp.Tests.RequestInterceptionTests
{
    public class DuplicateRequestInterceptionTests : PuppeteerPageBaseTest
    {
        [Test]
        public async Task ShouldInterceptDuplicateRequestsMadeDuringNavigation()
        {
            Server.SetRoute("/duplicates.html", context =>
            {
                context.Response.ContentType = "text/html";
                return context.Response.WriteAsync(
                    @"<script>
                            window.results = Promise.all([1, 2].map(() =>
                                fetch('digits/1.png', { cache: 'no-store' }).then(() => 'loaded', () => 'aborted')
                            ));
                        </script>"
                );
            });
            var intercepted = new ConcurrentQueue<string>();
            var failed = new ConcurrentQueue<string>();
            await Page.SetRequestInterceptionAsync(true);
            Page.AddRequestInterceptor(request =>
            {
                if (!request.Url.EndsWith("/digits/1.png"))
                {
                    return request.ContinueAsync();
                }

                intercepted.Enqueue(request.Url);
                return request.AbortAsync();
            });
            Page.RequestFailed += (_, e) => failed.Enqueue(e.Request.Url);

            await Page.GoToAsync(TestConstants.ServerUrl + "/duplicates.html");
            var results = await Page.EvaluateExpressionAsync<string[]>("window.results");

            Assert.That(results, Is.EqualTo(new[] { "aborted", "aborted" }));
            Assert.That(intercepted, Has.Count.EqualTo(2));
            Assert.That(failed, Has.Count.EqualTo(2));
        }
    }
}
