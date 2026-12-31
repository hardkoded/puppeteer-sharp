using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.NavigationTests
{
    public class PageGotoTests : PuppeteerPageBaseTest
    {
        [Test, PuppeteerTest("navigation.spec", "navigation Page.goto", "should work")]
        public async Task ShouldWork()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            Assert.That(Page.Url, Is.EqualTo(TestConstants.EmptyPage));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work with anchor navigation"
            )
        ]
        public async Task ShouldWorkWithAnchorNavigation()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            Assert.That(Page.Url, Is.EqualTo(TestConstants.EmptyPage));
            await Page.GoToAsync($"{TestConstants.EmptyPage}#foo");
            Assert.That(Page.Url, Is.EqualTo($"{TestConstants.EmptyPage}#foo"));
            await Page.GoToAsync($"{TestConstants.EmptyPage}#bar");
            Assert.That(Page.Url, Is.EqualTo($"{TestConstants.EmptyPage}#bar"));
        }

        [
            Test,
            PuppeteerTest("navigation.spec", "navigation Page.goto", "should work with redirects")
        ]
        public async Task ShouldWorkWithRedirects()
        {
            Server.SetRedirect("/redirect/1.html", "/redirect/2.html");
            Server.SetRedirect("/redirect/2.html", "/empty.html");

            await Page.GoToAsync(TestConstants.ServerUrl + "/redirect/1.html");
            await Page.GoToAsync(TestConstants.EmptyPage);
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should navigate to about:blank"
            )
        ]
        public async Task ShouldNavigateToAboutBlank()
        {
            var response = await Page.GoToAsync(TestConstants.AboutBlank);
            Assert.That(response, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should return response when page changes its URL after load"
            )
        ]
        public async Task ShouldReturnResponseWhenPageChangesItsURLAfterLoad()
        {
            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/historyapi.html");
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should return response when page replaces its state during load"
            )
        ]
        public async Task ShouldReturnResponseWhenPageReplacesItsStateDuringLoad()
        {
            var response = await Page.GoToAsync(
                TestConstants.ServerUrl + "/historyapi-replaceState.html",
                new NavigationOptions { WaitUntil = [WaitUntilNavigation.Networkidle2] }
            );
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(
                Page.Url,
                Is.EqualTo(TestConstants.ServerUrl + "/historyapi-replaceState.html")
            );
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work with subframes return 204"
            )
        ]
        public async Task ShouldWorkWithSubframesReturn204()
        {
            Server.SetRoute("/frames/frame.html", context =>
            {
                context.Response.StatusCode = 204;
                return Task.CompletedTask;
            });
            await Page.GoToAsync(TestConstants.ServerUrl + "/frames/one-frame.html");
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when server returns 204"
            )
        ]
        public void ShouldFailWhenServerReturns204()
        {
            Server.SetRoute("/empty.html", context =>
            {
                context.Response.StatusCode = 204;
                return Task.CompletedTask;
            });
            var exception = Assert.ThrowsAsync<NavigationException>(() =>
                Page.GoToAsync(TestConstants.EmptyPage)
            );

            if (TestConstants.IsChrome)
            {
                Assert.That(exception.Message, Does.Contain("net::ERR_ABORTED"));
            }
            else
            {
                Assert.That(exception.Message, Does.Contain("NS_BINDING_ABORTED"));
            }
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should keep the URL when server returns 204"
            )
        ]
        public async Task ShouldKeepTheURLWhenServerReturns204()
        {
            Server.SetRoute("/204.html", context =>
            {
                context.Response.StatusCode = 204;
                return Task.CompletedTask;
            });
            await Page.GoToAsync(TestConstants.EmptyPage);
            var error = Assert.ThrowsAsync<NavigationException>(() =>
                Page.GoToAsync(TestConstants.ServerUrl + "/204.html")
            );
            if (TestConstants.IsChrome)
            {
                Assert.That(error.Message, Does.Contain("net::ERR_ABORTED"));
            }
            else
            {
                Assert.That(error.Message, Does.Contain("NS_BINDING_ABORTED"));
            }

            Assert.That(Page.Url, Is.EqualTo(TestConstants.EmptyPage));
            Assert.That(
                await Page.EvaluateFunctionAsync<string>("() => location.href"),
                Is.EqualTo(TestConstants.EmptyPage)
            );
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should keep the URL when a beforeunload dialog is dismissed"
            )
        ]
        public async Task ShouldKeepTheURLWhenABeforeunloadDialogIsDismissed()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/beforeunload.html");
            await Page.ClickAsync("body");

            var dialogTask = new TaskCompletionSource<Dialog>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.Dialog += (_, e) => dialogTask.TrySetResult(e.Dialog);

            await Task.WhenAll(
                dialogTask.Task,
                Page.EvaluateFunctionAsync(
                    "url => { setTimeout(() => { location.href = url; }, 0); }",
                    TestConstants.EmptyPage
                )
            );
            await dialogTask.Task.Result.Dismiss();

            Assert.That(
                await Page.EvaluateFunctionAsync<string>("() => location.href"),
                Is.EqualTo(TestConstants.ServerUrl + "/beforeunload.html")
            );
            Assert.That(Page.Url, Is.EqualTo(TestConstants.ServerUrl + "/beforeunload.html"));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should navigate to empty page with domcontentloaded"
            )
        ]
        public async Task ShouldNavigateToEmptyPageWithDOMContentLoaded()
        {
            var response = await Page.GoToAsync(
                TestConstants.EmptyPage,
                waitUntil: new[] { WaitUntilNavigation.DOMContentLoaded }
            );
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should navigate successfully after encountering network error"
            )
        ]
        public async Task ShouldNavigateSuccessfullyAfterEncounteringNetworkError()
        {
            // Destroy the connection to simulate a network error. This will open
            // about:neterror on Firefox.
            Server.SetRoute("/network-error", context =>
            {
                context.Abort();
                return Task.CompletedTask;
            });

            Exception error = null;
            try
            {
                await Page.GoToAsync(TestConstants.ServerUrl + "/network-error");
            }
            catch (Exception ex)
            {
                error = ex;
            }

            Assert.That(error, Is.Not.Null);
            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work when page calls history API in beforeunload"
            )
        ]
        public async Task ShouldWorkWhenPageCallsHistoryAPIInBeforeunload()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.EvaluateFunctionAsync(
                @"() =>
            {
                window.addEventListener('beforeunload', () => history.replaceState(null, 'initial', window.location.href), false);
            }"
            );
            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work when reload causes history API in beforeunload"
            )
        ]
        public async Task ShouldWorkWhenReloadCausesHistoryAPIInBeforeunload()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.EvaluateFunctionAsync(
                @"() =>
            {
                globalThis.beforeReload = true;
                window.addEventListener('beforeunload', () => {
                    history.replaceState({ scroll: 0 }, '', window.location.href);
                });
            }"
            );
            var response = await Page.ReloadAsync();
            Assert.That(response.Ok, Is.True);
            Assert.That(
                await Page.EvaluateFunctionAsync<JsonElement?>("() => globalThis.beforeReload"),
                Is.Null
            );
            var state = await Page.EvaluateFunctionAsync<JsonElement>("() => history.state");
            Assert.That(state.GetProperty("scroll").GetInt32(), Is.EqualTo(0));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should navigate to empty page with networkidle0"
            )
        ]
        public async Task ShouldNavigateToEmptyPageWithNetworkidle0()
        {
            var response = await Page.GoToAsync(
                TestConstants.EmptyPage,
                new NavigationOptions { WaitUntil = [WaitUntilNavigation.Networkidle0] }
            );
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should navigate to page with iframe and networkidle0"
            )
        ]
        public async Task ShouldNavigateToPageWithIframeAndNetworkidle0()
        {
            var response = await Page.GoToAsync(
                TestConstants.ServerUrl + "/frames/one-frame.html",
                new NavigationOptions { WaitUntil = [WaitUntilNavigation.Networkidle0] }
            );
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should navigate to empty page with networkidle2"
            )
        ]
        public async Task ShouldNavigateToEmptyPageWithNetworkidle2()
        {
            var response = await Page.GoToAsync(
                TestConstants.EmptyPage,
                new NavigationOptions { WaitUntil = new[] { WaitUntilNavigation.Networkidle2 } }
            );
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when navigating to bad url"
            )
        ]
        public void ShouldFailWhenNavigatingToBadUrl()
        {
            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync("asdfasdf")
            );

            Assert.That(
                exception.Message,
                // Firefox WebDriver BiDi.
                Does.Contain("Cannot navigate to invalid URL")
                    // Others.
                    .Or.Contain("invalid argument")
            );
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when navigating to bad SSL"
            )
        ]
        public void ShouldFailWhenNavigatingToBadSSL()
        {
            Page.Request += (_, e) => Assert.That(e.Request, Is.Not.Null);
            Page.RequestFinished += (_, e) => Assert.That(e.Request, Is.Not.Null);
            Page.RequestFailed += (_, e) => Assert.That(e.Request, Is.Not.Null);

            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html")
            );

            if (TestConstants.IsChrome)
            {
                Assert.That(exception.Message, Does.Contain("net::ERR_CERT_AUTHORITY_INVALID"));
            }
            else
            {
                // Firefox can return different SSL errors depending on CDP vs BiDi
                Assert.That(
                    exception.Message,
                    Does.Match("SSL_ERROR_UNKNOWN|MOZILLA_PKIX_ERROR_SELF_SIGNED_CERT")
                );
            }
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when navigating to bad SSL after redirects"
            )
        ]
        public void ShouldFailWhenNavigatingToBadSSLAfterRedirects()
        {
            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync(TestConstants.HttpsPrefix + "/redirect/2.html")
            );

            if (TestConstants.IsChrome)
            {
                Assert.That(exception.Message, Does.Contain("net::ERR_CERT_AUTHORITY_INVALID"));
            }
            else
            {
                // Firefox can return different SSL errors depending on CDP vs BiDi
                Assert.That(
                    exception.Message,
                    Does.Match("SSL_ERROR_UNKNOWN|MOZILLA_PKIX_ERROR_SELF_SIGNED_CERT")
                );
            }
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when main resources failed to load"
            )
        ]
        public void ShouldFailWhenMainResourcesFailedToLoad()
        {
            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync("http://localhost:44123/non-existing-url")
            );

            if (TestConstants.IsChrome)
            {
                Assert.That(exception.Message, Does.Contain("net::ERR_CONNECTION_REFUSED"));
            }
            else
            {
                Assert.That(exception.Message, Does.Contain("NS_ERROR_CONNECTION_REFUSED"));
            }
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when exceeding maximum navigation timeout"
            )
        ]
        public void ShouldFailWhenExceedingMaximumNavigationTimeout()
        {
            Server.SetRoute("/empty.html", _ => Task.Delay(-1));

            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync(TestConstants.EmptyPage, new NavigationOptions { Timeout = 1 })
            );
            Assert.That(exception.Message, Does.Contain("Navigation timeout of 1 ms exceeded"));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should settle when the page navigates again while loading"
            )
        ]
        public async Task ShouldSettleWhenThePageNavigatesAgainWhileLoading()
        {
            Server.SetRoute("/navigate-on-load.html", async context =>
            {
                await context.Response.WriteAsync(
                    "<html><body onload=\"location.href='/hang.html'\">ok</body></html>"
                );
            });
            Server.SetRoute("/hang.html", _ => Task.Delay(-1));

            var loaded = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.Load += (_, _) => loaded.TrySetResult(true);
            var hangRequested = Server.WaitForRequest("/hang.html");

            var goto1 = Page.GoToAsync(
                    TestConstants.ServerUrl + "/navigate-on-load.html",
                    new NavigationOptions { Timeout = 3000 }
                )
                .ContinueWith(_ => { }, TaskScheduler.Default);

            await Task.WhenAll(loaded.Task, hangRequested);

            var settled = await Task.WhenAny(goto1, Task.Delay(10000));
            Assert.That(settled, Is.SameAs(goto1));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when exceeding default maximum navigation timeout"
            )
        ]
        public void ShouldFailWhenExceedingDefaultMaximumNavigationTimeout()
        {
            Server.SetRoute("/empty.html", _ => Task.Delay(-1));

            Page.DefaultNavigationTimeout = 1;
            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync(TestConstants.EmptyPage)
            );
            Assert.That(exception.Message, Does.Contain("Navigation timeout of 1 ms exceeded"));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when exceeding default maximum timeout"
            )
        ]
        public void ShouldFailWhenExceedingDefaultMaximumTimeout()
        {
            // Hang for request to the empty.html
            Server.SetRoute("/empty.html", _ => Task.Delay(-1));
            Page.DefaultTimeout = 1;
            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync(TestConstants.EmptyPage)
            );
            Assert.That(exception.Message, Does.Contain("Navigation timeout of 1 ms exceeded"));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should prioritize default navigation timeout over default timeout"
            )
        ]
        public void ShouldPrioritizeDefaultNavigationTimeoutOverDefaultTimeout()
        {
            // Hang for request to the empty.html
            Server.SetRoute("/empty.html", _ => Task.Delay(-1));
            Page.DefaultTimeout = 0;
            Page.DefaultNavigationTimeout = 1;
            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync(TestConstants.EmptyPage)
            );
            Assert.That(exception.Message, Does.Contain("Navigation timeout of 1 ms exceeded"));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should prioritize default navigation timeout over default timeout with networkidle0"
            )
        ]
        public async Task ShouldPrioritizeDefaultNavigationTimeoutOverDefaultTimeoutWithNetworkidle0()
        {
            Page.DefaultTimeout = 1;
            Page.DefaultNavigationTimeout = 0;
            var response = await Page.GoToAsync(
                TestConstants.EmptyPage,
                new NavigationOptions { WaitUntil = [WaitUntilNavigation.Networkidle0] }
            );
            Assert.That(response.Ok, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should disable timeout when its set to 0"
            )
        ]
        public async Task ShouldDisableTimeoutWhenItsSetTo0()
        {
            var loaded = false;
            void OnLoad(object sender, EventArgs e)
            {
                loaded = true;
                Page.Load -= OnLoad;
            }
            Page.Load += OnLoad;

            await Page.GoToAsync(
                TestConstants.ServerUrl + "/grid.html",
                new NavigationOptions
                {
                    Timeout = 0,
                    WaitUntil = new[] { WaitUntilNavigation.Load },
                }
            );
            Assert.That(loaded, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work when navigating to valid url"
            )
        ]
        public async Task ShouldWorkWhenNavigatingToValidUrl()
        {
            var response = await Page.GoToAsync(TestConstants.EmptyPage);
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work when navigating to a URL with a client redirect"
            )
        ]
        public async Task ShouldWorkWhenNavigatingToAURLWithAClientRedirect()
        {
            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/client-redirect.html");
            Assert.That(response.Ok, Is.True);
            Assert.That(
                response.Url,
                Is.EqualTo(TestConstants.ServerUrl + "/client-redirect.html")
            );
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work when a page redirects on DOMContentLoaded"
            )
        ]
        public async Task ShouldWorkWhenAPageRedirectsOnDOMContentLoaded()
        {
            var response = await Page.GoToAsync(
                TestConstants.ServerUrl + "/client-redirect-DOMContentLoaded.html"
            );
            Assert.That(response.Ok, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work when navigating to data url"
            )
        ]
        public async Task ShouldWorkWhenNavigatingToDataUrl()
        {
            var response = await Page.GoToAsync("data:text/html,hello");
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work when navigating to 404"
            )
        ]
        public async Task ShouldWorkWhenNavigatingTo404()
        {
            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/not-found");
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.NotFound));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should not throw an error for a 404 response with an empty body"
            )
        ]
        public async Task ShouldNotThrowAnErrorForA404ResponseWithAnEmptyBody()
        {
            Server.SetRoute("/404-error", context =>
            {
                context.Response.StatusCode = 404;
                return Task.CompletedTask;
            });

            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/404-error");
            Assert.That(response.Ok, Is.False);
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.NotFound));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should not throw an error for a 500 response with an empty body"
            )
        ]
        public async Task ShouldNotThrowAnErrorForA500ResponseWithAnEmptyBody()
        {
            Server.SetRoute("/500-error", context =>
            {
                context.Response.StatusCode = 500;
                return Task.CompletedTask;
            });

            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/500-error");
            Assert.That(response.Ok, Is.False);
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should return last response in redirect chain"
            )
        ]
        public async Task ShouldReturnLastResponseInRedirectChain()
        {
            Server.SetRedirect("/redirect/1.html", "/redirect/2.html");
            Server.SetRedirect("/redirect/2.html", "/redirect/3.html");
            Server.SetRedirect("/redirect/3.html", TestConstants.EmptyPage);

            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/redirect/1.html");
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Url, Is.EqualTo(TestConstants.EmptyPage));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should wait for network idle to succeed navigation"
            )
        ]
        public async Task ShouldWaitForNetworkIdleToSucceedNavigation()
        {
            var responses = new ConcurrentSet<TaskCompletionSource<Func<HttpResponse, Task>>>();
            var fetches = new Dictionary<string, TaskCompletionSource<bool>>();
            foreach (
                var url in new[]
                {
                    "/fetch-request-a.js",
                    "/fetch-request-b.js",
                    "/fetch-request-c.js",
                    "/fetch-request-d.js",
                }
            )
            {
                fetches[url] = new TaskCompletionSource<bool>();
                Server.SetRoute(url, async context =>
                {
                    var taskCompletion = new TaskCompletionSource<Func<HttpResponse, Task>>();
                    responses.Add(taskCompletion);
                    fetches[context.Request.Path].SetResult(true);
                    var actionResponse = await taskCompletion.Task;
                    await actionResponse(context.Response).WithTimeout();
                });
            }

            var initialFetchResourcesRequested = Task.WhenAll(
                Server.WaitForRequest("/fetch-request-a.js"),
                Server.WaitForRequest("/fetch-request-b.js"),
                Server.WaitForRequest("/fetch-request-c.js")
            );
            var secondFetchResourceRequested = Server.WaitForRequest("/fetch-request-d.js");

            var pageLoaded = new TaskCompletionSource<bool>();
            void WaitPageLoad(object sender, EventArgs e)
            {
                pageLoaded.SetResult(true);
                Page.Load -= WaitPageLoad;
            }
            Page.Load += WaitPageLoad;

            var navigationFinished = false;
            var navigationTask = Page.GoToAsync(
                    TestConstants.ServerUrl + "/networkidle.html",
                    new NavigationOptions { WaitUntil = new[] { WaitUntilNavigation.Networkidle0 } }
                )
                .ContinueWith(res =>
                {
                    navigationFinished = true;
                    return res.Result;
                });

            await pageLoaded.Task.WithTimeout();

            Assert.That(navigationFinished, Is.False);

            await initialFetchResourcesRequested.WithTimeout();

            Assert.That(navigationFinished, Is.False);

            await Task.WhenAll(
                    fetches["/fetch-request-a.js"].Task,
                    fetches["/fetch-request-b.js"].Task,
                    fetches["/fetch-request-c.js"].Task
                )
                .WithTimeout();

            var initialResponses = responses.ToArray();
            responses.Clear();

            foreach (var actionResponse in initialResponses)
            {
                actionResponse.SetResult(response =>
                {
                    response.StatusCode = 404;
                    return response.WriteAsync("File not found");
                });
            }

            await secondFetchResourceRequested.WithTimeout();

            Assert.That(navigationFinished, Is.False);

            await fetches["/fetch-request-d.js"].Task.WithTimeout();

            foreach (var actionResponse in responses)
            {
                actionResponse.SetResult(response =>
                {
                    response.StatusCode = 404;
                    return response.WriteAsync("File not found");
                });
            }

            var navigationResponse = await navigationTask;
            Assert.That(navigationResponse.Status, Is.EqualTo(HttpStatusCode.OK));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should navigate to dataURL and fire dataURL requests"
            )
        ]
        public async Task ShouldNavigateToDataURLAndFireDataURLRequests()
        {
            var requests = new List<IRequest>();
            Page.Request += (_, e) =>
            {
                if (!TestUtils.IsFavicon(e.Request))
                {
                    requests.Add(e.Request);
                }
            };
            var dataUrl = "data:text/html,<div>yo</div>";
            var response = await Page.GoToAsync(dataUrl);
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(requests, Has.Exactly(1).Items);
            Assert.That(requests[0].Url, Is.EqualTo(dataUrl));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should navigate to URL with hash and fire requests without hash"
            )
        ]
        public async Task ShouldNavigateToURLWithHashAndFireRequestsWithoutHash()
        {
            var requests = new List<IRequest>();
            Page.Request += (_, e) =>
            {
                if (!TestUtils.IsFavicon(e.Request))
                {
                    requests.Add(e.Request);
                }
            };
            var response = await Page.GoToAsync(TestConstants.EmptyPage + "#hash");
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Url, Is.EqualTo(TestConstants.EmptyPage + "#hash"));
            Assert.That(requests, Has.Exactly(1).Items);
            Assert.That(requests[0].Url, Is.EqualTo(TestConstants.EmptyPage + "#hash"));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should work with self requesting page"
            )
        ]
        public async Task ShouldWorkWithSelfRequestingPage()
        {
            var response = await Page.GoToAsync(TestConstants.ServerUrl + "/self-request.html");
            Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Url, Does.Contain("self-request.html"));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should fail when navigating and show the url at the error message"
            )
        ]
        public void ShouldFailWhenNavigatingAndShowTheUrlAtTheErrorMessage()
        {
            var url = TestConstants.HttpsPrefix + "/redirect/1.html";
            var exception = Assert.ThrowsAsync<NavigationException>(async () =>
                await Page.GoToAsync(url)
            );
            Assert.That(exception.Message, Does.Contain(url));
            Assert.That(exception.Url, Does.Contain(url));
        }

        [Test, PuppeteerTest("navigation.spec", "navigation Page.goto", "should send referer")]
        public async Task ShouldSendReferer()
        {
            string referer1 = null;
            string referer2 = null;

            await Task.WhenAll(
                Server.WaitForRequest("/grid.html", r => referer1 = r.Headers["Referer"]),
                Server.WaitForRequest("/digits/1.png", r => referer2 = r.Headers["Referer"]),
                Page.GoToAsync(
                    TestConstants.ServerUrl + "/grid.html",
                    new NavigationOptions { Referer = "http://google.com/" }
                )
            );

            Assert.That(referer1, Is.EqualTo("http://google.com/"));
            // Make sure subresources do not inherit referer.
            Assert.That(referer2, Is.EqualTo(TestConstants.ServerUrl + "/grid.html"));
        }

        [
            Test,
            PuppeteerTest("navigation.spec", "navigation Page.goto", "should send referer policy")
        ]
        public async Task ShouldSendRefererPolicy()
        {
            string referer1 = null;
            string referer2 = null;

            await Task.WhenAll(
                Server.WaitForRequest("/grid.html", r => referer1 = r.Headers["Referer"]),
                Server.WaitForRequest("/digits/1.png", r => referer2 = r.Headers["Referer"]),
                Page.GoToAsync(
                    TestConstants.ServerUrl + "/grid.html",
                    new NavigationOptions { ReferrerPolicy = "no-referrer" }
                )
            );

            Assert.That(referer1, Is.Null);
            // Make sure subresources do not inherit referer.
            Assert.That(referer2, Is.EqualTo(TestConstants.ServerUrl + "/grid.html"));
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should not navigate when the signal is already aborted"
            )
        ]
        public async Task ShouldNotNavigateWhenTheSignalIsAlreadyAborted()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var requested = false;
            Server.SetRoute("/title.html", _ =>
            {
                requested = true;
                return Task.CompletedTask;
            });
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.ThrowsAsync<OperationCanceledException>(() =>
                Page.GoToAsync(
                    TestConstants.ServerUrl + "/title.html",
                    new NavigationOptions { CancellationToken = cts.Token }
                )
            );
            await Task.Delay(200);
            Assert.That(requested, Is.False);
            Assert.That(Page.Url, Is.EqualTo(TestConstants.EmptyPage));
        }

        [Test, PuppeteerTest("navigation.spec", "navigation Page.goto", "should be cancellable")]
        public async Task ShouldBeCancellable()
        {
            // Hang for request to the empty.html
            Server.SetRoute("/empty.html", _ => Task.Delay(-1));
            using var cts = new CancellationTokenSource();
            var requestTask = Server.WaitForRequest("/empty.html");
            var navigation = Page.GoToAsync(
                TestConstants.EmptyPage,
                new NavigationOptions { CancellationToken = cts.Token }
            );
            await requestTask;

            cts.Cancel();
            Assert.CatchAsync<OperationCanceledException>(() => navigation);
        }

        [
            Test,
            PuppeteerTest(
                "navigation.spec",
                "navigation Page.goto",
                "should preserve the original abort reason cause"
            )
        ]
        public async Task ShouldPreserveTheOriginalAbortReasonCause()
        {
            Server.SetRoute("/empty.html", _ => Task.Delay(Timeout.Infinite));
            using var cts = new CancellationTokenSource();
            var requestTask = Server.WaitForRequest("/empty.html");
            var navigationTask = Page.GoToAsync(
                TestConstants.EmptyPage,
                new NavigationOptions { CancellationToken = cts.Token }
            );

            await requestTask;
            cts.Cancel();

            var exception = Assert.CatchAsync<OperationCanceledException>(() => navigationTask);
            Assert.That(exception.CancellationToken, Is.EqualTo(cts.Token));
        }
    }
}
