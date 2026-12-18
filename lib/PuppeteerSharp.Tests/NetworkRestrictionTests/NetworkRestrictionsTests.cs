using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.NetworkRestrictionTests;

public class NetworkRestrictionsTests : PuppeteerBaseTest
{
    /// <summary>
    /// Starts a shared worker from a blob URL and returns a function that makes the worker fetch
    /// the given URL. The fetch uses <c>no-cors</c> mode so that cross-origin requests succeed unless
    /// they are blocked. The function returns <c>null</c> when the fetch succeeded and the error message otherwise.
    /// </summary>
    internal static async Task<Func<string, Task<string>>> StartSharedWorkerAsync(IPage page)
    {
        await page.EvaluateFunctionAsync(
            @"() => {
                const source = `onconnect = event => {
                    const port = event.ports[0];
                    port.onmessage = async message => {
                        try {
                            await fetch(message.data, {mode: 'no-cors'});
                            port.postMessage(null);
                        } catch (error) {
                            port.postMessage(error.message);
                        }
                    };
                };`;
                const worker = new SharedWorker(
                    URL.createObjectURL(new Blob([source], {type: 'text/javascript'})),
                );
                window.sharedWorkerFetch = (url) => {
                    return new Promise(resolve => {
                        worker.port.onmessage = event => {
                            resolve(event.data);
                        };
                        worker.port.postMessage(url);
                    });
                };
            }"
        );
        return url =>
            page.EvaluateFunctionAsync<string>("(url) => window.sharedWorkerFetch(url)", url);
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should block page.goto when the destination is in the blocklist"
        )
    ]
    public async Task ShouldBlockPageGotoWhenDestinationIsInBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/title.html";
        var blockedUrl = TestConstants.ServerUrl + "/empty.html";

        await page.GoToAsync(allowedUrl);

        Exception error = null;
        await page.GoToAsync(blockedUrl)
            .ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    error = t.Exception?.InnerException ?? t.Exception;
                }

                return t;
            });

        Assert.That(error, Is.Not.Null);
        Assert.That(error.Message, Does.Contain("is blocked by blocklist/allowlist rules"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should block window.location.href navigation to URLs in the blocklist"
        )
    ]
    public async Task ShouldBlockWindowLocationHrefNavigationToUrlsInBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/title.html";
        var blockedUrl = TestConstants.ServerUrl + "/empty.html";

        await page.GoToAsync(allowedUrl);

        var navTask = page.WaitForNavigationAsync(new NavigationOptions { Timeout = 2000 })
            .ContinueWith(t => t.IsFaulted ? null : t.Result);
        await page.EvaluateFunctionAsync("url => { window.location.href = url; }", blockedUrl);
        await navTask;

        var finalUrl = page.Url;
        Assert.That(finalUrl, Is.Not.EqualTo(blockedUrl));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should fail fetch requests to URLs in the blocklist"
        )
    ]
    public async Task ShouldFailFetchRequestsToUrlsInBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/title.html";
        var blockedUrl = TestConstants.ServerUrl + "/empty.html";

        await page.GoToAsync(allowedUrl);

        var fetchError = await page.EvaluateFunctionAsync<string>(
            @"async (url) => {
                try {
                    await fetch(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }",
            blockedUrl
        );

        Assert.That(fetchError, Is.Not.Null.And.Not.Empty);
        Assert.That(fetchError, Does.Contain("Failed to fetch"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions blocklist validation",
            "should fail fetch requests from a shared worker to URLs in the blocklist"
        )
    ]
    public async Task ShouldFailFetchRequestsFromASharedWorkerToUrlsInBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        await page.GoToAsync(TestConstants.ServerUrl + "/title.html");
        var fetchFromSharedWorker = await StartSharedWorkerAsync(page);

        Assert.That(
            await fetchFromSharedWorker(TestConstants.CrossProcessUrl + "/empty.html"),
            Does.Contain("Failed to fetch")
        );
        Assert.That(
            await fetchFromSharedWorker(TestConstants.CrossProcessUrl + "/title.html"),
            Is.Null
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should fail service worker registration for blocklisted script URLs"
        )
    ]
    public async Task ShouldFailServiceWorkerRegistrationForBlocklistedScriptUrls()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList =
        [
            "*://*:*/empty.html",
            "*://*:*/pptr.png",
            "*://*:*/serviceworkers/empty/sw.js",
        ];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/title.html";
        var blockedUrl = TestConstants.ServerUrl + "/serviceworkers/empty/sw.js";

        await page.GoToAsync(allowedUrl);

        var swError = await page.EvaluateFunctionAsync<string>(
            @"async (url) => {
                try {
                    await navigator.serviceWorker.register(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }",
            blockedUrl
        );

        Assert.That(swError, Is.Not.Null.And.Not.Empty);
        Assert.That(swError, Does.Contain("Failed to register a ServiceWorker"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions blocklist validation",
            "should fail fetch requests from within a service worker to URLs in the blocklist"
        )
    ]
    public async Task ShouldFailFetchRequestsFromWithinServiceWorkerToUrlsInBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/serviceworkers/fetch/style.css"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var context = await browser.CreateBrowserContextAsync();
        var page = await context.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/serviceworkers/fetch/sw.html";
        var blockedUrl = TestConstants.ServerUrl + "/serviceworkers/fetch/style.css";

        await page.GoToAsync(allowedUrl);

        var target = await context.WaitForTargetAsync(
            t => t.Type == TargetType.ServiceWorker,
            new WaitForOptions { Timeout = 3000 }
        );

        var worker = await target.WorkerAsync();

        var fetchError = await worker.EvaluateFunctionAsync<string>(
            @"async (url) => {
                try {
                    await fetch(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }",
            blockedUrl
        );

        Assert.That(fetchError, Is.Not.Null.And.Not.Empty);
        Assert.That(fetchError, Does.Contain("Failed to fetch"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should prevent loading of blocklisted subresources (e.g., images)"
        )
    ]
    public async Task ShouldPreventLoadingOfBlocklistedSubresources()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/pptr.png"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/one-style.css";
        var blockedUrl = TestConstants.ServerUrl + "/pptr.png";

        var failedRequests = new Dictionary<string, string>();
        var finishedRequests = new HashSet<string>();

        page.RequestFailed += (_, e) =>
        {
            failedRequests[e.Request.Url] = e.Request.FailureText;
        };
        page.RequestFinished += (_, e) =>
        {
            finishedRequests.Add(e.Request.Url);
        };

        await page.GoToAsync(TestConstants.EmptyPage);

        var idleTask = page.WaitForNetworkIdleAsync();
        await page.SetContentAsync(
            $@"<img src=""{blockedUrl}"" />
               <link rel=""stylesheet"" href=""{allowedUrl}"" />"
        );
        await idleTask;

        Assert.That(failedRequests.ContainsKey(blockedUrl), Is.True);
        Assert.That(failedRequests[blockedUrl], Does.Contain("net::ERR_INTERNET_DISCONNECTED"));
        Assert.That(finishedRequests.Contains(allowedUrl), Is.True);
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should detach from targets violating blocklist when connecting to a running browser"
        )
    ]
    public async Task ShouldDetachFromTargetsViolatingBlocklistWhenConnectingToRunningBrowser()
    {
        await using var originalBrowser = await Puppeteer.LaunchAsync(
            TestConstants.DefaultBrowserOptions(),
            TestConstants.LoggerFactory
        );
        var blockedUrl = TestConstants.ServerUrl + "/empty.html";

        var page = await originalBrowser.NewPageAsync();
        await page.GoToAsync(blockedUrl);

        var wsEndpoint = originalBrowser.WebSocketEndpoint;

        IBrowser connectedBrowser = null;
        try
        {
            connectedBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = wsEndpoint,
                    BlockList = ["*://*:*/empty.html"],
                }
            );

            var targets = connectedBrowser.Targets();
            var blockedTarget = Array.Find(targets, t => t.Url == blockedUrl);

            Assert.That(blockedTarget, Is.Null);
        }
        finally
        {
            connectedBrowser?.Disconnect();
            await page.CloseAsync();
        }
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should enforce blocklist on requests from a pre-existing disallowed service worker when connecting to a running browser"
        )
    ]
    public async Task ShouldEnforceBlocklistOnRequestsFromAPreExistingDisallowedServiceWorkerWhenConnectingToARunningBrowser()
    {
        await using var originalBrowser = await Puppeteer.LaunchAsync(
            TestConstants.DefaultBrowserOptions(),
            TestConstants.LoggerFactory
        );
        await using var context = await originalBrowser.CreateBrowserContextAsync();
        var page = await context.NewPageAsync();
        var swUrl = TestConstants.ServerUrl + "/serviceworkers/fetch/sw.js";
        var blockedUrl = TestConstants.ServerUrl + "/serviceworkers/fetch/style.css";

        await page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/fetch/sw.html");
        var target = await context.WaitForTargetAsync(
            t => t.Type == TargetType.ServiceWorker,
            new WaitForOptions { Timeout = 3000 }
        );
        var worker = await target.WorkerAsync();
        await page.GoToAsync(TestConstants.CrossProcessUrl + "/empty.html");

        const string fetchScript =
            @"async (url) => {
                try {
                    await fetch(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }";

        IBrowser connectedBrowser = null;
        try
        {
            connectedBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = originalBrowser.WebSocketEndpoint,
                    BlockList =
                    [
                        "*://*:*/serviceworkers/fetch/sw.js",
                        "*://*:*/serviceworkers/fetch/style.css",
                    ],
                }
            );

            var swTarget = Array.Find(connectedBrowser.Targets(), t => t.Url == swUrl);
            Assert.That(swTarget, Is.Null);

            var fetchDuring = await worker.EvaluateFunctionAsync<string>(fetchScript, blockedUrl);
            Assert.That(fetchDuring, Does.Contain("Failed to fetch"));

            await connectedBrowser.RestrictNetworkAsync(null);
            var fetchAfterClear = await worker.EvaluateFunctionAsync<string>(
                fetchScript,
                blockedUrl
            );
            Assert.That(fetchAfterClear, Is.Null);
        }
        finally
        {
            connectedBrowser?.Disconnect();
        }
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should enforce allowlist on requests from a pre-existing service worker outside the allowlist when connecting to a running browser"
        )
    ]
    public async Task ShouldEnforceAllowlistOnRequestsFromAPreExistingServiceWorkerOutsideTheAllowlistWhenConnectingToARunningBrowser()
    {
        await using var originalBrowser = await Puppeteer.LaunchAsync(
            TestConstants.DefaultBrowserOptions(),
            TestConstants.LoggerFactory
        );
        await using var context = await originalBrowser.CreateBrowserContextAsync();
        var page = await context.NewPageAsync();
        var swUrl = TestConstants.ServerUrl + "/serviceworkers/fetch/sw.js";
        var blockedUrl = TestConstants.ServerUrl + "/serviceworkers/fetch/style.css";

        await page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/fetch/sw.html");
        var target = await context.WaitForTargetAsync(
            t => t.Type == TargetType.ServiceWorker,
            new WaitForOptions { Timeout = 3000 }
        );
        var worker = await target.WorkerAsync();
        await page.GoToAsync(TestConstants.CrossProcessUrl + "/empty.html");

        const string fetchScript =
            @"async (url) => {
                try {
                    await fetch(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }";

        IBrowser connectedBrowser = null;
        try
        {
            connectedBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = originalBrowser.WebSocketEndpoint,
                    Allowlist = ["*://127.0.0.1:*/*"],
                }
            );

            var swTarget = Array.Find(connectedBrowser.Targets(), t => t.Url == swUrl);
            Assert.That(swTarget, Is.Null);

            var fetchDuring = await worker.EvaluateFunctionAsync<string>(fetchScript, blockedUrl);
            Assert.That(fetchDuring, Does.Contain("Failed to fetch"));

            await connectedBrowser.RestrictNetworkAsync(null);
            var fetchAfterClear = await worker.EvaluateFunctionAsync<string>(
                fetchScript,
                blockedUrl
            );
            Assert.That(fetchAfterClear, Is.Null);
        }
        finally
        {
            connectedBrowser?.Disconnect();
        }
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should block chrome://version/ when it matches blocklist"
        )
    ]
    public async Task ShouldBlockChromeVersionWhenItMatchesBlocklist()
    {
        const string blockedUrl = "chrome://version/";
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = [blockedUrl];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        Exception error = null;
        await page.GoToAsync(blockedUrl)
            .ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    error = t.Exception?.InnerException ?? t.Exception;
                }

                return t;
            });

        Assert.That(error, Is.Not.Null);
        Assert.That(error.Message, Does.Contain("is blocked by blocklist/allowlist rules"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should only allow navigation to URLs in the allowlist"
        )
    ]
    public async Task ShouldOnlyAllowNavigationToUrlsInAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/empty.html";
        var blockedUrl = TestConstants.ServerUrl + "/title.html";

        await page.GoToAsync(allowedUrl);

        Exception error = null;
        await page.GoToAsync(blockedUrl)
            .ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    error = t.Exception?.InnerException ?? t.Exception;
                }

                return t;
            });

        Assert.That(page.Url, Is.Not.EqualTo(blockedUrl));
        Assert.That(error, Is.Not.Null);
        Assert.That(error.Message, Does.Contain("is blocked by blocklist/allowlist rules"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should block window.location.href navigation to URLs not in the allowlist"
        )
    ]
    public async Task ShouldBlockWindowLocationHrefNavigationToUrlsNotInAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/empty.html";
        var blockedUrl = TestConstants.ServerUrl + "/title.html";

        await page.GoToAsync(allowedUrl);

        var navTask = page.WaitForNavigationAsync(new NavigationOptions { Timeout = 2000 })
            .ContinueWith(t => t.IsFaulted ? null : t.Result);
        await page.EvaluateFunctionAsync("url => { window.location.href = url; }", blockedUrl);
        await navTask;

        var finalUrl = page.Url;
        var content = await page.GetContentAsync();
        Assert.That(finalUrl, Is.Not.EqualTo(blockedUrl));
        Assert.That(content, Does.Not.Contain("Woof-Woof"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions allowlist validation",
            "should fail fetch requests from a shared worker to URLs not in the allowlist"
        )
    ]
    public async Task ShouldFailFetchRequestsFromASharedWorkerToUrlsNotInAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        await page.GoToAsync(TestConstants.ServerUrl + "/empty.html");
        var fetchFromSharedWorker = await StartSharedWorkerAsync(page);

        Assert.That(
            await fetchFromSharedWorker(TestConstants.CrossProcessUrl + "/title.html"),
            Does.Contain("Failed to fetch")
        );
        Assert.That(
            await fetchFromSharedWorker(TestConstants.CrossProcessUrl + "/empty.html"),
            Is.Null
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should fail fetch requests to URLs not in the allowlist"
        )
    ]
    public async Task ShouldFailFetchRequestsToUrlsNotInAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/empty.html";
        var blockedUrl = TestConstants.ServerUrl + "/title.html";

        await page.GoToAsync(allowedUrl);

        var fetchError = await page.EvaluateFunctionAsync<string>(
            @"async (url) => {
                try {
                    await fetch(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }",
            blockedUrl
        );

        Assert.That(fetchError, Does.Contain("Failed to fetch"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should fail service worker registration for script URLs not in the allowlist"
        )
    ]
    public async Task ShouldFailServiceWorkerRegistrationForScriptUrlsNotInAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/empty.html";
        var blockedUrl = TestConstants.ServerUrl + "/serviceworkers/empty/sw.js";

        await page.GoToAsync(allowedUrl);

        var swError = await page.EvaluateFunctionAsync<string>(
            @"async (url) => {
                try {
                    await navigator.serviceWorker.register(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }",
            blockedUrl
        );

        Assert.That(swError, Is.Not.Null.And.Not.Empty);
        Assert.That(swError, Does.Contain("Failed to register a ServiceWorker"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should prevent loading of subresources not in the allowlist (e.g., images)"
        )
    ]
    public async Task ShouldPreventLoadingOfSubresourcesNotInAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist = ["*://*:*/empty.html", "*://*:*/one-style.css"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var allowedUrl = TestConstants.ServerUrl + "/one-style.css";
        var blockedUrl = TestConstants.ServerUrl + "/pptr.png";

        var failedRequests = new Dictionary<string, string>();
        var finishedRequests = new HashSet<string>();

        page.RequestFailed += (_, e) =>
        {
            failedRequests[e.Request.Url] = e.Request.FailureText;
        };
        page.RequestFinished += (_, e) =>
        {
            finishedRequests.Add(e.Request.Url);
        };

        await page.GoToAsync(TestConstants.EmptyPage);

        var idleTask = page.WaitForNetworkIdleAsync();
        await page.SetContentAsync(
            $@"<img src=""{blockedUrl}"" />
               <link rel=""stylesheet"" href=""{allowedUrl}"" />"
        );
        await idleTask;

        Assert.That(failedRequests.ContainsKey(blockedUrl), Is.True);
        Assert.That(failedRequests[blockedUrl], Does.Contain("net::ERR_INTERNET_DISCONNECTED"));
        Assert.That(finishedRequests.Contains(allowedUrl), Is.True);
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should detach from targets violating allowlist when connecting to a running browser"
        )
    ]
    public async Task ShouldDetachFromTargetsViolatingAllowlistWhenConnectingToRunningBrowser()
    {
        await using var originalBrowser = await Puppeteer.LaunchAsync(
            TestConstants.DefaultBrowserOptions(),
            TestConstants.LoggerFactory
        );
        var blockedUrl = TestConstants.ServerUrl + "/title.html";

        var page = await originalBrowser.NewPageAsync();
        await page.GoToAsync(blockedUrl);

        var wsEndpoint = originalBrowser.WebSocketEndpoint;

        IBrowser connectedBrowser = null;
        try
        {
            connectedBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = wsEndpoint,
                    Allowlist = ["*://*:*/empty.html"],
                }
            );

            var targets = connectedBrowser.Targets();
            var blockedTarget = Array.Find(targets, t => t.Url == blockedUrl);

            Assert.That(blockedTarget, Is.Null);
        }
        finally
        {
            connectedBrowser?.Disconnect();
            await page.CloseAsync();
        }
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should throw an error when both blocklist and allowlist are specified"
        )
    ]
    public async Task ShouldThrowAnErrorWhenBothBlocklistAndAllowlistAreSpecified()
    {
        var launchOptions = TestConstants.DefaultBrowserOptions();
        launchOptions.BlockList = ["*://*:*/empty.html"];
        launchOptions.Allowlist = ["*://*:*/empty.html"];

        Exception launchError = null;
        try
        {
            await using var browser = await Puppeteer.LaunchAsync(
                launchOptions,
                TestConstants.LoggerFactory
            );
        }
        catch (Exception ex)
        {
            launchError = ex;
        }

        Assert.That(launchError, Is.Not.Null);
        Assert.That(
            launchError.Message,
            Does.Contain("Cannot specify both blocklist and allowlist")
        );

        await using var originalBrowser = await Puppeteer.LaunchAsync(
            TestConstants.DefaultBrowserOptions(),
            TestConstants.LoggerFactory
        );
        var wsEndpoint = originalBrowser.WebSocketEndpoint;

        Exception connectError = null;
        try
        {
            await using var connectedBrowser = await Puppeteer.ConnectAsync(
                new ConnectOptions
                {
                    BrowserWSEndpoint = wsEndpoint,
                    BlockList = ["*://*:*/empty.html"],
                    Allowlist = ["*://*:*/empty.html"],
                }
            );
        }
        catch (Exception ex)
        {
            connectError = ex;
        }

        Assert.That(connectError, Is.Not.Null);
        Assert.That(
            connectError.Message,
            Does.Contain("Cannot specify both blocklist and allowlist")
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should throw an error for an invalid pattern"
        )
    ]
    public async Task ShouldThrowAnErrorForAnInvalidPattern()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["(invalid pattern"];

        Exception error = null;
        try
        {
            await using var browser = await Puppeteer.LaunchAsync(
                options,
                TestConstants.LoggerFactory
            );
        }
        catch (Exception ex)
        {
            error = ex;
        }

        Assert.That(error, Is.Not.Null);
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should block frame.goto when the destination is in the blocklist"
        )
    ]
    public async Task ShouldBlockFrameGotoWhenDestinationIsInBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        await page.GoToAsync(TestConstants.ServerUrl + "/frames/one-frame.html");
        var frame = Array.Find(page.Frames, f => f != page.MainFrame);
        Assert.That(frame, Is.Not.Null);

        var blockedUrl = TestConstants.ServerUrl + "/empty.html";
        Exception error = null;
        await frame
            .GoToAsync(blockedUrl)
            .ContinueWith(t =>
            {
                if (t.IsFaulted)
                {
                    error = t.Exception?.InnerException ?? t.Exception;
                }

                return t;
            });

        Assert.That(error, Is.Not.Null);
        Assert.That(error.Message, Does.Contain("is blocked by blocklist/allowlist rules"));
    }

    [
        Test,
        PuppeteerTest(
            "BrowserConnector.test",
            "BrowserConnector _connectToBrowser",
            "should reject blocklist for WebDriver BiDi connections"
        )
    ]
    public void ShouldRejectBlocklistForWebDriverBiDiConnections()
    {
        var connectOptions = new ConnectOptions
        {
            BrowserWSEndpoint = "ws://localhost:1234",
            Protocol = ProtocolType.WebdriverBiDi,
            BlockList = ["https://example.com/*"],
        };

        var error = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await Puppeteer.ConnectAsync(connectOptions)
        );

        Assert.That(
            error.Message,
            Does.Contain("blocklist and allowlist are only supported with the CDP protocol")
        );
    }

    [
        Test,
        PuppeteerTest(
            "BrowserConnector.test",
            "BrowserConnector _connectToBrowser",
            "should reject allowlist for WebDriver BiDi connections"
        )
    ]
    public void ShouldRejectAllowlistForWebDriverBiDiConnections()
    {
        var connectOptions = new ConnectOptions
        {
            BrowserWSEndpoint = "ws://localhost:1234",
            Protocol = ProtocolType.WebdriverBiDi,
            Allowlist = ["https://example.com/*"],
        };

        var error = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await Puppeteer.ConnectAsync(connectOptions)
        );

        Assert.That(
            error.Message,
            Does.Contain("blocklist and allowlist are only supported with the CDP protocol")
        );
    }

    [
        Test,
        PuppeteerTest(
            "FirefoxLauncher.test",
            "FirefoxLauncher launch",
            "should reject blocklist for the default Firefox WebDriver BiDi protocol"
        )
    ]
    public void ShouldRejectBlocklistForDefaultFirefoxWebDriverBiDiProtocol()
    {
        var options = new LaunchOptions
        {
            Browser = SupportedBrowser.Firefox,
            BlockList = ["https://example.com/*"],
        };

        var error = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await Puppeteer.LaunchAsync(options)
        );

        Assert.That(
            error.Message,
            Does.Contain("blocklist and allowlist are only supported with the CDP protocol")
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should block iframe content from loading if the iframe URL is in the blocklist"
        )
    ]
    public async Task ShouldBlockIframeContentFromLoadingIfTheIframeUrlIsInTheBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/frames/frame.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        await page.GoToAsync(TestConstants.ServerUrl + "/frames/one-frame.html");
        var frame = Array.Find(page.Frames, f => f != page.MainFrame);
        Assert.That(frame, Is.Not.Null);

        var content = await frame.GetContentAsync();
        Assert.That(content, Does.Not.Contain("Hi, I'm frame"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should block out-of-process iframe (OOPIF) content from loading if the iframe URL is in the blocklist"
        )
    ]
    public async Task ShouldBlockOopifContentFromLoadingIfTheIframeUrlIsInTheBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/frames/frame.html"];
        options.Args = ["--site-per-process"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        await page.GoToAsync(TestConstants.EmptyPage);
        var frame = await FrameUtils.AttachFrameAsync(
            page,
            "frame1",
            TestConstants.CrossProcessHttpPrefix + "/frames/frame.html"
        );
        var content = await frame.GetContentAsync();
        Assert.That(content, Does.Not.Contain("Hi, I'm frame"));
        Assert.That(content, Does.Contain("ERR_INTERNET_DISCONNECTED"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions",
            "should block standard emulation reset when blocklist/allowlist is active"
        )
    ]
    public async Task ShouldBlockStandardEmulationResetWhenBlocklistAllowlistIsActive()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/empty.html"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var session = await page.CreateCDPSessionAsync();

        var sessionError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await session.SendAsync(
                "Network.emulateNetworkConditions",
                new
                {
                    offline = false,
                    latency = 0,
                    downloadThroughput = 0,
                    uploadThroughput = 0,
                }
            )
        );

        Assert.That(
            sessionError.Message,
            Does.Contain("Cannot reset network conditions: rule-based emulation is enabled.")
        );

        var pageError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await page.EmulateNetworkConditionsAsync(
                new NetworkConditions
                {
                    Latency = 0,
                    Download = 0,
                    Upload = 0,
                }
            )
        );

        Assert.That(
            pageError.Message,
            Does.Contain("Cannot reset network conditions: rule-based emulation is enabled.")
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions PWA validation blocklist",
            "should throw when calling PWA APIs"
        )
    ]
    public async Task ShouldThrowWhenCallingPwaApisWithBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/empty.html"];
        options.Pipe = true;

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        var manifestId = $"{TestConstants.ServerUrl}/pwa/";

        var installError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await browser.InstallPWAAsync(
                new InstallPWAOptions
                {
                    ManifestId = manifestId,
                    InstallUrlOrBundleUrl = $"{TestConstants.ServerUrl}/pwa/index.html",
                }
            )
        );
        Assert.That(
            installError.Message,
            Does.Contain("PWA APIs are not supported when network restrictions are configured.")
        );

        var launchError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await browser.LaunchPWAAsync(new LaunchPWAOptions { ManifestId = manifestId })
        );
        Assert.That(
            launchError.Message,
            Does.Contain("PWA APIs are not supported when network restrictions are configured.")
        );

        var uninstallError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await browser.UninstallPWAAsync(new UninstallPWAOptions { ManifestId = manifestId })
        );
        Assert.That(
            uninstallError.Message,
            Does.Contain("PWA APIs are not supported when network restrictions are configured.")
        );

        var stateError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await browser.GetPWAStateAsync(new GetPWAStateOptions { ManifestId = manifestId })
        );
        Assert.That(
            stateError.Message,
            Does.Contain("PWA APIs are not supported when network restrictions are configured.")
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions PWA validation allowlist",
            "should throw when calling PWA APIs"
        )
    ]
    public async Task ShouldThrowWhenCallingPwaApisWithAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist = ["*://*:*/empty.html"];
        options.Pipe = true;

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        var manifestId = $"{TestConstants.ServerUrl}/pwa/";

        var installError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await browser.InstallPWAAsync(
                new InstallPWAOptions
                {
                    ManifestId = manifestId,
                    InstallUrlOrBundleUrl = $"{TestConstants.ServerUrl}/pwa/index.html",
                }
            )
        );
        Assert.That(
            installError.Message,
            Does.Contain("PWA APIs are not supported when network restrictions are configured.")
        );

        var launchError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await browser.LaunchPWAAsync(new LaunchPWAOptions { ManifestId = manifestId })
        );
        Assert.That(
            launchError.Message,
            Does.Contain("PWA APIs are not supported when network restrictions are configured.")
        );

        var uninstallError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await browser.UninstallPWAAsync(new UninstallPWAOptions { ManifestId = manifestId })
        );
        Assert.That(
            uninstallError.Message,
            Does.Contain("PWA APIs are not supported when network restrictions are configured.")
        );

        var stateError = Assert.ThrowsAsync<PuppeteerException>(async () =>
            await browser.GetPWAStateAsync(new GetPWAStateOptions { ManifestId = manifestId })
        );
        Assert.That(
            stateError.Message,
            Does.Contain("PWA APIs are not supported when network restrictions are configured.")
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions blocklist validation",
            "should fail fetch requests forwarded by a service worker to URLs in the blocklist"
        )
    ]
    public async Task ShouldFailFetchRequestsForwardedByServiceWorkerToUrlsInBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/serviceworkers/fetch/style.css"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var blockedUrl = TestConstants.ServerUrl + "/serviceworkers/fetch/style.css";

        await page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/fetch/sw.html");

        // Wait until the page is controlled by the worker so that the fetch
        // below is forwarded by the worker instead of going out directly.
        await page.EvaluateFunctionAsync("() => window.activationPromise");

        var fetchError = await page.EvaluateFunctionAsync<string>(
            @"async (url) => {
                try {
                    await fetch(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }",
            blockedUrl
        );

        Assert.That(fetchError, Does.Contain("Failed to fetch"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions blocklist validation",
            "should fail fetch requests made by a service worker during install to URLs in the blocklist"
        )
    ]
    public async Task ShouldFailFetchRequestsMadeByServiceWorkerDuringInstallToUrlsInBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/serviceworkers/fetch-on-install/blocked.json"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        await page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/fetch-on-install/sw.html");
        var installFetchResults = await page.EvaluateFunctionAsync<Dictionary<string, string>>(
            "() => window.installFetchResultsPromise"
        );

        Assert.That(
            installFetchResults,
            Is.EqualTo(
                new Dictionary<string, string>
                {
                    ["./blocked.json"] = "Failed to fetch",
                    ["./allowed.json"] = "success",
                }
            )
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions allowlist validation with service workers",
            "should fail fetch requests forwarded by a service worker to URLs not in the allowlist"
        )
    ]
    public async Task ShouldFailFetchRequestsForwardedByServiceWorkerToUrlsNotInAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist =
        [
            "*://*:*/serviceworkers/fetch/sw.html",
            "*://*:*/serviceworkers/fetch/sw.js",
        ];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        var blockedUrl = TestConstants.ServerUrl + "/serviceworkers/fetch/style.css";

        await page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/fetch/sw.html");

        // Wait until the page is controlled by the worker so that the fetch
        // below is forwarded by the worker instead of going out directly.
        await page.EvaluateFunctionAsync("() => window.activationPromise");

        var fetchError = await page.EvaluateFunctionAsync<string>(
            @"async (url) => {
                try {
                    await fetch(url);
                    return null;
                } catch (e) {
                    return e.message;
                }
            }",
            blockedUrl
        );

        Assert.That(fetchError, Does.Contain("Failed to fetch"));
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions allowlist validation with service workers",
            "should fail fetch requests made by a service worker during install to URLs not in the allowlist"
        )
    ]
    public async Task ShouldFailFetchRequestsMadeByServiceWorkerDuringInstallToUrlsNotInAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist =
        [
            "*://*:*/serviceworkers/fetch-on-install/sw.html",
            "*://*:*/serviceworkers/fetch-on-install/sw.js",
            "*://*:*/serviceworkers/fetch-on-install/allowed.json",
        ];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        await page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/fetch-on-install/sw.html");
        var installFetchResults = await page.EvaluateFunctionAsync<Dictionary<string, string>>(
            "() => window.installFetchResultsPromise"
        );

        Assert.That(
            installFetchResults,
            Is.EqualTo(
                new Dictionary<string, string>
                {
                    ["./blocked.json"] = "Failed to fetch",
                    ["./allowed.json"] = "success",
                }
            )
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions no restrictions",
            "should not affect fetch requests made by a service worker during install"
        )
    ]
    public async Task ShouldNotAffectFetchRequestsMadeByServiceWorkerDuringInstall()
    {
        var options = TestConstants.DefaultBrowserOptions();

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();

        await page.GoToAsync(TestConstants.ServerUrl + "/serviceworkers/fetch-on-install/sw.html");
        var installFetchResults = await page.EvaluateFunctionAsync<Dictionary<string, string>>(
            "() => window.installFetchResultsPromise"
        );

        Assert.That(
            installFetchResults,
            Is.EqualTo(
                new Dictionary<string, string>
                {
                    ["./blocked.json"] = "success",
                    ["./allowed.json"] = "success",
                }
            )
        );
    }
}
