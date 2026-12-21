using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.NetworkTests
{
    public class RequestInitiatorRequestTests : PuppeteerPageBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should follow script and parser initiators"
            )
        ]
        public async Task ShouldFollowScriptAndParserInitiators()
        {
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) => requests[e.Request.Url.Split('/').Last()] = e.Request;
            await Page.GoToAsync(TestConstants.ServerUrl + "/initiator.html");

            Assert.That(requests["initiator.html"].InitiatorRequest, Is.Null);
            Assert.That(
                requests["initiator.js"].InitiatorRequest,
                Is.SameAs(requests["initiator.html"])
            );
            Assert.That(
                requests["injectedfile.js"].InitiatorRequest,
                Is.SameAs(requests["initiator.js"])
            );
            Assert.That(
                requests["injectedstyle.css"].InitiatorRequest,
                Is.SameAs(requests["initiator.js"])
            );
            Assert.That(
                ChainUrls(requests["injectedfile.js"]),
                Is.EqualTo(
                    new[]
                    {
                        TestConstants.ServerUrl + "/initiator.js",
                        TestConstants.ServerUrl + "/initiator.html",
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should link a frame to the parent document that created it"
            )
        ]
        public async Task ShouldLinkAFrameToTheParentDocumentThatCreatedIt()
        {
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) => requests[e.Request.Url.Split('/').Last()] = e.Request;
            await Page.GoToAsync(TestConstants.ServerUrl + "/initiator.html");

            Assert.That(
                requests["frame.html"].InitiatorRequest,
                Is.SameAs(requests["initiator.html"])
            );
            Assert.That(requests["script.js"].InitiatorRequest, Is.SameAs(requests["frame.html"]));
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should link a request in a parent frame to a script of a child frame"
            )
        ]
        public async Task ShouldLinkARequestInAParentFrameToAScriptOfAChildFrame()
        {
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) => requests[e.Request.Url.Split('/').Last()] = e.Request;
            var requestTask = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/initiator-chain/parent-api"
            );
            await Task.WhenAll(
                requestTask,
                Page.GoToAsync(TestConstants.ServerUrl + "/initiator-chain/child-fetch.html")
            );
            var request = await requestTask;

            Assert.That(request.Frame, Is.SameAs(Page.MainFrame));
            Assert.That(request.InitiatorRequest, Is.SameAs(requests["child-fetch.js"]));
            Assert.That(request.InitiatorRequest.Frame, Is.Not.SameAs(Page.MainFrame));
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should link a main frame navigation to a script of a child frame"
            )
        ]
        public async Task ShouldLinkAMainFrameNavigationToAScriptOfAChildFrame()
        {
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) => requests[e.Request.Url.Split('/').Last()] = e.Request;
            var requestTask = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/initiator-chain/top-next.html"
            );
            await Task.WhenAll(
                requestTask,
                IgnoreErrorsAsync(
                    Page.GoToAsync(TestConstants.ServerUrl + "/initiator-chain/top-nav.html")
                )
            );
            var request = await requestTask;

            Assert.That(request.IsNavigationRequest, Is.True);
            Assert.That(request.InitiatorRequest, Is.SameAs(requests["top-nav.js"]));
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should not keep earlier documents of a self-navigating frame"
            )
        ]
        public async Task ShouldNotKeepEarlierDocumentsOfASelfNavigatingFrame()
        {
            await Page.SetCacheEnabledAsync(false);
            var requestTask = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/initiator-chain/self-nav.html?n=5"
            );
            await Task.WhenAll(
                requestTask,
                Page.GoToAsync(TestConstants.ServerUrl + "/initiator-chain/self-nav.html")
            );
            var request = await requestTask;

            // The last navigation links to the script of the previous document and
            // that script to its document, which no longer links any further back.
            Assert.That(
                ChainUrls(request),
                Is.EqualTo(
                    new[]
                    {
                        TestConstants.ServerUrl + "/initiator-chain/self-nav.js",
                        TestConstants.ServerUrl + "/initiator-chain/self-nav.html?n=4",
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should keep the initiator across navigation redirects"
            )
        ]
        public async Task ShouldKeepTheInitiatorAcrossNavigationRedirects()
        {
            Server.SetRedirect(
                "/initiator-chain/redirect-from.html",
                "/initiator-chain/top-next.html"
            );
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) => requests[e.Request.Url.Split('/').Last()] = e.Request;
            var requestTask = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/initiator-chain/top-next.html"
            );
            await Task.WhenAll(
                requestTask,
                IgnoreErrorsAsync(
                    Page.GoToAsync(TestConstants.ServerUrl + "/initiator-chain/redirect-nav.html")
                )
            );
            var request = await requestTask;
            await Page.WaitForFunctionAsync("() => location.pathname.endsWith('/top-next.html')");

            var script = requests["redirect-nav.js"];
            Assert.That(script, Is.Not.Null);
            var firstHop = request.RedirectChain[0];
            Assert.That(
                firstHop.Url,
                Is.EqualTo(TestConstants.ServerUrl + "/initiator-chain/redirect-from.html")
            );
            Assert.That(firstHop.InitiatorRequest, Is.SameAs(script));
            Assert.That(request.InitiatorRequest, Is.SameAs(script));
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should keep the document after a navigation answered with 204"
            )
        ]
        public async Task ShouldKeepTheDocumentAfterANavigationAnsweredWith204()
        {
            await Page.SetCacheEnabledAsync(false);
            Server.SetRoute("/initiator-chain/no-content", context =>
            {
                context.Response.StatusCode = 204;
                return Task.CompletedTask;
            });
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) => requests[e.Request.Url.Split('/').Last()] = e.Request;
            var response = await Page.GoToAsync(
                TestConstants.ServerUrl + "/initiator-chain/no-commit.html"
            );
            await Task.WhenAll(
                Page.WaitForRequestAsync(TestConstants.ServerUrl + "/initiator-chain/no-content"),
                Page.EvaluateFunctionAsync("() => { location.href = './no-content'; }")
            );
            var requestTask = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/initiator-chain/api?after=no-commit"
            );
            await Task.WhenAll(
                requestTask,
                Page.EvaluateFunctionAsync("() => { void globalThis.fetchApi(); }")
            );
            var request = await requestTask;

            var script = requests["no-commit.js"];
            Assert.That(request.InitiatorRequest, Is.SameAs(script));
            Assert.That(script.InitiatorRequest, Is.SameAs(response.Request));
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should keep the document after an aborted navigation"
            )
        ]
        public async Task ShouldKeepTheDocumentAfterAnAbortedNavigation()
        {
            await Page.SetCacheEnabledAsync(false);
            await Page.SetRequestInterceptionAsync(true);
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) =>
            {
                requests[e.Request.Url.Split('/').Last()] = e.Request;
                if (e.Request.Url.EndsWith("/aborted-nav.html"))
                {
                    // ERR_ABORTED: Chrome commits no error page for it.
                    _ = e.Request.AbortAsync(RequestAbortErrorCode.Aborted);
                }
                else
                {
                    _ = e.Request.ContinueAsync();
                }
            };
            var response = await Page.GoToAsync(
                TestConstants.ServerUrl + "/initiator-chain/no-commit.html"
            );
            var failed = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.RequestFailed += (_, e) =>
            {
                if (e.Request.Url.EndsWith("/aborted-nav.html"))
                {
                    failed.TrySetResult(true);
                }
            };
            await Task.WhenAll(
                failed.Task,
                Page.EvaluateFunctionAsync("() => { location.href = './aborted-nav.html'; }")
            );
            var requestTask = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/initiator-chain/api?after=no-commit"
            );
            await Task.WhenAll(
                requestTask,
                Page.EvaluateFunctionAsync("() => { void globalThis.fetchApi(); }")
            );
            var request = await requestTask;

            var script = requests["no-commit.js"];
            Assert.That(request.InitiatorRequest, Is.SameAs(script));
            Assert.That(script.InitiatorRequest, Is.SameAs(response.Request));
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should follow a fetch made by an injected script"
            )
        ]
        public async Task ShouldFollowAFetchMadeByAnInjectedScript()
        {
            var requestTask = Page.WaitForRequestAsync(
                TestConstants.ServerUrl + "/initiator-chain/api"
            );
            await Task.WhenAll(
                requestTask,
                Page.GoToAsync(TestConstants.ServerUrl + "/initiator-chain/index.html")
            );
            var request = await requestTask;

            Assert.That(
                ChainUrls(request),
                Is.EqualTo(
                    new[]
                    {
                        TestConstants.ServerUrl + "/initiator-chain/b.js",
                        TestConstants.ServerUrl + "/initiator-chain/a.js",
                        TestConstants.ServerUrl + "/initiator-chain/index.html",
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should work with request interception"
            )
        ]
        public async Task ShouldWorkWithRequestInterception()
        {
            await Page.SetRequestInterceptionAsync(true);
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) =>
            {
                requests[e.Request.Url.Split('/').Last()] = e.Request;
                _ = e.Request.ContinueAsync();
            };
            await Page.GoToAsync(TestConstants.ServerUrl + "/initiator.html");

            Assert.That(
                ChainUrls(requests["injectedfile.js"]),
                Is.EqualTo(
                    new[]
                    {
                        TestConstants.ServerUrl + "/initiator.js",
                        TestConstants.ServerUrl + "/initiator.html",
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should only match requests since the last navigation"
            )
        ]
        public async Task ShouldOnlyMatchRequestsSinceTheLastNavigation()
        {
            var requests = new ConcurrentDictionary<string, IRequest>();
            Page.Request += (_, e) => requests[e.Request.Url.Split('/').Last()] = e.Request;
            await Page.GoToAsync(TestConstants.ServerUrl + "/initiator.html");
            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/initiator.html");

            var initiator = requests["injectedfile.js"].InitiatorRequest;
            Assert.That(initiator, Is.SameAs(requests["initiator.js"]));
            Assert.That(initiator.InitiatorRequest, Is.SameAs(response.Request));
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should match a script URL in the frame that loaded it"
            )
        ]
        public async Task ShouldMatchAScriptUrlInTheFrameThatLoadedIt()
        {
            await Page.SetCacheEnabledAsync(false);
            var requests = new List<IRequest>();
            Page.Request += (_, e) =>
            {
                lock (requests)
                {
                    requests.Add(e.Request);
                }
            };
            await Task.WhenAll(
                Page.WaitForRequestAsync(
                    TestConstants.ServerUrl + "/initiator-chain/api?from=main"
                ),
                Page.WaitForRequestAsync(
                    TestConstants.ServerUrl + "/initiator-chain/api?from=frame"
                ),
                Page.GoToAsync(TestConstants.ServerUrl + "/initiator-chain/shared.html")
            );

            IRequest[] snapshot;
            lock (requests)
            {
                snapshot = requests.ToArray();
            }

            var shared = snapshot.Where(request => request.Url.EndsWith("/shared.js")).ToArray();
            Assert.That(shared, Has.Length.EqualTo(2));
            var mainScript = shared[0];
            var frameScript = shared[1];
            Assert.That(mainScript.Frame, Is.SameAs(Page.MainFrame));
            Assert.That(frameScript.Frame, Is.Not.SameAs(Page.MainFrame));
            IRequest ByUrl(string suffix) =>
                snapshot.First(request => request.Url.EndsWith(suffix));
            Assert.That(ByUrl("api?from=main").InitiatorRequest, Is.SameAs(mainScript));
            Assert.That(ByUrl("api?from=frame").InitiatorRequest, Is.SameAs(frameScript));
        }

        [
            Test,
            PuppeteerTest(
                "network.spec",
                "network Request.initiatorRequest",
                "should only match requests since the last frame navigation"
            )
        ]
        public async Task ShouldOnlyMatchRequestsSinceTheLastFrameNavigation()
        {
            await Page.SetCacheEnabledAsync(false);
            var requests = new List<IRequest>();
            Page.Request += (_, e) =>
            {
                lock (requests)
                {
                    requests.Add(e.Request);
                }
            };
            await Task.WhenAll(
                Page.WaitForRequestAsync(
                    TestConstants.ServerUrl + "/initiator-chain/api?from=frame"
                ),
                Page.GoToAsync(TestConstants.ServerUrl + "/initiator-chain/shared.html")
            );
            await Task.WhenAll(
                Page.WaitForRequestAsync(
                    TestConstants.ServerUrl + "/initiator-chain/api?from=frame"
                ),
                FrameUtils.NavigateFrameAsync(Page, "frame1", "./shared-frame.html")
            );

            IRequest[] snapshot;
            lock (requests)
            {
                snapshot = requests.ToArray();
            }

            IRequest[] InFrame(string suffix) =>
                snapshot
                    .Where(request =>
                        request.Url.EndsWith(suffix) && request.Frame != Page.MainFrame
                    )
                    .ToArray();
            var scripts = InFrame("/shared.js");
            var fetches = InFrame("api?from=frame");
            Assert.That(scripts, Has.Length.EqualTo(2));
            Assert.That(fetches, Has.Length.EqualTo(2));
            Assert.That(fetches[0].InitiatorRequest, Is.SameAs(scripts[0]));
            Assert.That(fetches[1].InitiatorRequest, Is.SameAs(scripts[1]));
        }

        private static string[] ChainUrls(IRequest request)
        {
            var urls = new List<string>();
            for (
                var initiator = request.InitiatorRequest;
                initiator != null;
                initiator = initiator.InitiatorRequest
            )
            {
                urls.Add(initiator.Url);
            }

            return urls.ToArray();
        }

        private static async Task IgnoreErrorsAsync(Task task)
        {
            try
            {
                await task;
            }
            catch (Exception)
            {
                // Mirrors upstream's .catch(() => {}).
            }
        }
    }
}
