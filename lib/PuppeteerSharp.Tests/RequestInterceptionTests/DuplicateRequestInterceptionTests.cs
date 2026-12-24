using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;

namespace PuppeteerSharp.Tests.RequestInterceptionTests
{
    public class DuplicateRequestInterceptionTests : PuppeteerPageBaseTest
    {
        // Firefox BiDi raises the Request event once for both fetches, other browsers twice.
        // Either way the interceptor's decision has to reach both of them.
        [TestCase("abort", "aborted")]
        [TestCase("respond", "mocked")]
        [TestCase("continue", "overridden")]
        public async Task ShouldApplyInterceptionToDuplicateRequestsMadeDuringNavigation(
            string action,
            string expected
        )
        {
            Server.SetRoute("/duplicates.html", context =>
            {
                context.Response.ContentType = "text/html";
                return context.Response.WriteAsync(
                    @"<img src='slow.png'><script>
                            window.results = Promise.all([1, 2].map(() =>
                                fetch('duplicate.txt', { cache: 'no-store' })
                                    .then(response => response.text(), () => 'aborted')
                            ));
                        </script>"
                );
            });
            // Holds the load event, so both fetches happen while the navigation is in progress.
            Server.SetRoute("/slow.png", _ => Task.Delay(1000));
            Server.SetRoute("/duplicate.txt", context =>
            {
                var header = context.Request.Headers["x-override"].ToString();
                return context.Response.WriteAsync(header.Length == 0 ? "original" : header);
            });
            await Page.SetRequestInterceptionAsync(true);
            Page.AddRequestInterceptor(request =>
            {
                if (!request.Url.EndsWith("/duplicate.txt"))
                {
                    return request.ContinueAsync();
                }

                return action switch
                {
                    "abort" => request.AbortAsync(),
                    "respond" => request.RespondAsync(
                        new ResponseData { Status = HttpStatusCode.OK, Body = "mocked" }
                    ),
                    _ => request.ContinueAsync(
                        new Payload
                        {
                            Headers = new Dictionary<string, string>(request.Headers)
                            {
                                ["x-override"] = "overridden",
                            },
                        }
                    ),
                };
            });

            await Page.GoToAsync(TestConstants.ServerUrl + "/duplicates.html");
            var results = await Page.EvaluateExpressionAsync<string[]>("window.results");

            Assert.That(results, Is.EqualTo(new[] { expected, expected }));
        }
    }
}
