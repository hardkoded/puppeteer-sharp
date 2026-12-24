using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;

namespace PuppeteerSharp.Tests.RequestInterceptionTests
{
    public class DuplicateRequestInterceptionTests : PuppeteerPageBaseTest
    {
        private static void Track<T>(ConcurrentQueue<T> queue, string url, T item)
        {
            if (url.EndsWith("/duplicate.txt"))
            {
                queue.Enqueue(item);
            }
        }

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
            var requests = new ConcurrentQueue<IRequest>();
            var responses = new ConcurrentQueue<IResponse>();
            var finished = new ConcurrentQueue<IRequest>();
            Page.Request += (_, e) => Track(requests, e.Request.Url, e.Request);
            Page.Response += (_, e) => Track(responses, e.Response.Url, e.Response);
            Page.RequestFinished += (_, e) => Track(finished, e.Request.Url, e.Request);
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

            // Every outcome event belongs to a request that raised the Request event.
            var expectedCount = action == "abort" ? 0 : requests.Count;
            Assert.That(responses, Has.Count.EqualTo(expectedCount));
            Assert.That(finished, Has.Count.EqualTo(expectedCount));
        }

        [Test]
        public async Task ShouldInterceptTheSameUrlSeparatelyForEachFrame()
        {
            const string FetchScript =
                "<script>fetch('duplicate.txt', { cache: 'no-store' })</script>";
            Server.SetRoute("/frames.html", context =>
            {
                context.Response.ContentType = "text/html";
                return context.Response.WriteAsync(
                    "<iframe src='frame.html'></iframe>" + FetchScript
                );
            });
            Server.SetRoute("/frame.html", context =>
            {
                context.Response.ContentType = "text/html";
                return context.Response.WriteAsync(FetchScript);
            });
            Server.SetRoute("/duplicate.txt", context => context.Response.WriteAsync("original"));
            var frames = new ConcurrentQueue<IFrame>();
            await Page.SetRequestInterceptionAsync(true);
            Page.AddRequestInterceptor(request =>
            {
                if (request.Url.EndsWith("/duplicate.txt"))
                {
                    frames.Enqueue(request.Frame);
                }

                return request.ContinueAsync();
            });

            await Page.GoToAsync(TestConstants.ServerUrl + "/frames.html");

            Assert.That(frames.Distinct().Count(), Is.EqualTo(2));
        }

        [Test]
        public async Task ShouldRaiseRequestEventsForRepeatedRequestsAfterAReload()
        {
            var requests = new ConcurrentQueue<IRequest>();
            Page.Request += (_, e) => Track(requests, e.Request.Url, e.Request);
            Server.SetRoute("/duplicate.txt", context => context.Response.WriteAsync("original"));
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.ReloadAsync();
            await Page.SetRequestInterceptionAsync(true);
            Page.AddRequestInterceptor(request => request.ContinueAsync());

            await Page.EvaluateExpressionAsync(
                @"Promise.all([1, 2].map(() => fetch('duplicate.txt', { cache: 'no-store' })))"
            );

            Assert.That(requests, Has.Count.EqualTo(2));
        }
    }
}
