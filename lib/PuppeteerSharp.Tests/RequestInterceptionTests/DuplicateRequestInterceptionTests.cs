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
            if (url.EndsWith("/duplicate.css"))
            {
                queue.Enqueue(item);
            }
        }

        // A browser may make one request or two for the two links. Either way the interceptor's
        // decision has to reach both of them.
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
                    @"<script>
                            window.results = [];
                            function load(link) { results.push(link.sheet.cssRules[0].selectorText.slice(1)); }
                        </script>
                        <link rel='stylesheet' href='duplicate.css' onload='load(this)' onerror='results.push(""aborted"")'>
                        <link rel='stylesheet' href='duplicate.css' onload='load(this)' onerror='results.push(""aborted"")'>"
                );
            });
            Server.SetRoute("/duplicate.css", context =>
            {
                context.Response.ContentType = "text/css";
                context.Response.Headers["Cache-Control"] = "no-store";
                var header = context.Request.Headers["x-override"].ToString();
                return context.Response.WriteAsync(
                    "." + (header.Length == 0 ? "original" : header) + " {}"
                );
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
                if (!request.Url.EndsWith("/duplicate.css"))
                {
                    return request.ContinueAsync();
                }

                return action switch
                {
                    "abort" => request.AbortAsync(),
                    "respond" => request.RespondAsync(
                        new ResponseData
                        {
                            Status = HttpStatusCode.OK,
                            ContentType = "text/css",
                            Body = ".mocked {}",
                        }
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
            const string Stylesheet = "<link rel='stylesheet' href='duplicate.css'>";
            Server.SetRoute("/frames.html", context =>
            {
                context.Response.ContentType = "text/html";
                return context.Response.WriteAsync(
                    "<iframe src='frame.html'></iframe>" + Stylesheet
                );
            });
            Server.SetRoute("/frame.html", context =>
            {
                context.Response.ContentType = "text/html";
                return context.Response.WriteAsync(Stylesheet);
            });
            Server.SetRoute("/duplicate.css", context =>
            {
                context.Response.ContentType = "text/css";
                return context.Response.WriteAsync("p {}");
            });
            var frames = new ConcurrentQueue<IFrame>();
            await Page.SetRequestInterceptionAsync(true);
            Page.AddRequestInterceptor(request =>
            {
                if (request.Url.EndsWith("/duplicate.css"))
                {
                    frames.Enqueue(request.Frame);
                }

                return request.ContinueAsync();
            });

            await Page.GoToAsync(TestConstants.ServerUrl + "/frames.html");

            Assert.That(frames.Distinct().Count(), Is.EqualTo(2));
        }

        [Test]
        public async Task ShouldNotFailFinishedRequestsWhenTheirFrameIsRemoved()
        {
            Server.SetRoute("/frame.html", context =>
            {
                context.Response.ContentType = "text/html";
                return context.Response.WriteAsync("<link rel='stylesheet' href='duplicate.css'>");
            });
            Server.SetRoute("/duplicate.css", context =>
            {
                context.Response.ContentType = "text/css";
                return context.Response.WriteAsync("p {}");
            });
            var failed = new ConcurrentQueue<IRequest>();
            Page.RequestFailed += (_, e) => failed.Enqueue(e.Request);
            await Page.GoToAsync(TestConstants.EmptyPage);
            var finished = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.RequestFinished += (_, e) =>
            {
                if (e.Request.Url.EndsWith("/duplicate.css"))
                {
                    finished.TrySetResult(true);
                }
            };
            await FrameUtils.AttachFrameAsync(
                Page,
                "frame1",
                TestConstants.ServerUrl + "/frame.html"
            );
            await finished.Task;

            await FrameUtils.DetachFrameAsync(Page, "frame1");
            await Page.EvaluateExpressionAsync("1");

            Assert.That(failed, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task ShouldRaiseEventsForEveryRepeatedFetchDuringNavigation(bool abort)
        {
            Server.SetRoute("/duplicates.html", context =>
            {
                context.Response.ContentType = "text/html";
                return context.Response.WriteAsync(
                    @"<img src='slow.png'><script>
                            window.results = Promise.all([1, 2].map(() =>
                                fetch('duplicate.css', { cache: 'no-store' }).catch(() => {})
                            ));
                        </script>"
                );
            });
            // Holds the load event, so both fetches happen while the navigation is in progress.
            Server.SetRoute("/slow.png", _ => Task.Delay(1000));
            Server.SetRoute("/duplicate.css", context => context.Response.WriteAsync("original"));
            var requests = new ConcurrentQueue<IRequest>();
            var outcomes = new ConcurrentQueue<IRequest>();
            Page.Request += (_, e) => Track(requests, e.Request.Url, e.Request);
            Page.RequestFinished += (_, e) => Track(outcomes, e.Request.Url, e.Request);
            Page.RequestFailed += (_, e) => Track(outcomes, e.Request.Url, e.Request);
            await Page.SetRequestInterceptionAsync(true);
            Page.AddRequestInterceptor(request =>
                abort && request.Url.EndsWith("/duplicate.css")
                    ? request.AbortAsync()
                    : request.ContinueAsync()
            );

            await Page.GoToAsync(TestConstants.ServerUrl + "/duplicates.html");
            await Page.EvaluateExpressionAsync("window.results");

            Assert.That(requests, Has.Count.EqualTo(2));
            Assert.That(outcomes, Has.Count.EqualTo(2));
            // Each request has its own id, which network idle tracking relies on.
            Assert.That(requests.Select(request => request.Id).Distinct().Count(), Is.EqualTo(2));
        }

        [Test]
        public async Task ShouldRaiseRequestEventsForRepeatedRequestsAfterAReload()
        {
            var requests = new ConcurrentQueue<IRequest>();
            Page.Request += (_, e) => Track(requests, e.Request.Url, e.Request);
            // A stylesheet that fails to load is requested again, a loaded one can be reused.
            Server.SetRoute("/duplicate.css", context =>
            {
                context.Response.StatusCode = 404;
                return Task.CompletedTask;
            });
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.ReloadAsync();
            await Page.SetRequestInterceptionAsync(true);
            Page.AddRequestInterceptor(request => request.ContinueAsync());

            // One after the other, because a browser can share a single request between two links.
            await Page.EvaluateExpressionAsync(
                @"(async () => {
                    for (let i = 0; i < 2; i++) {
                        const link = document.createElement('link');
                        link.rel = 'stylesheet';
                        link.href = 'duplicate.css';
                        await new Promise(resolve => {
                            link.onerror = resolve;
                            document.head.appendChild(link);
                        });
                        link.remove();
                    }
                })()"
            );

            // A browser may make more than one request per link.
            Assert.That(requests, Has.Count.GreaterThanOrEqualTo(2));
        }
    }
}
