#if !CDP_ONLY

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using PuppeteerSharp.Bidi;
using PuppeteerSharp.Bidi.Core;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Tests.ConnectionTests;
using WebDriverBiDi.Session;
using Request = PuppeteerSharp.Bidi.Core.Request;

namespace PuppeteerSharp.Tests.BidiCoreTests;

public class NavigationTests
{
    private const string ContextId = "context";
    private const string NavigationId = "nav-1";
    private const string NestedNavigationId = "nav-2";

    [
        Test,
        PuppeteerTest(
            "Navigation.test",
            "Navigation",
            "should resolve request when beforeRequestSent arrives after navigationCommitted"
        )
    ]
    public async Task ShouldResolveRequestWhenBeforeRequestSentArrivesAfterNavigationCommitted()
    {
        await using var remote = await RemoteEnd.StartAsync();
        var navigation = Navigation.From(remote.BrowsingContext, NavigationId);

        await remote.EmitNavigationAsync("navigationCommitted", NavigationId);
        Assert.That(navigation.IsDisposed, Is.True);
        Assert.That(navigation.Request, Is.Null);

        var request = await remote.EmitRequestAsync(NavigationId);

        Assert.That(navigation.Request, Is.SameAs(request));
    }

    [
        Test,
        PuppeteerTest(
            "Navigation.test",
            "Navigation",
            "should resolve request when beforeRequestSent arrives before navigationStarted"
        )
    ]
    public async Task ShouldResolveRequestWhenBeforeRequestSentArrivesBeforeNavigationStarted()
    {
        await using var remote = await RemoteEnd.StartAsync();
        var request = await remote.EmitRequestAsync(NavigationId);

        var navigation = Navigation.From(remote.BrowsingContext, NavigationId);

        Assert.That(navigation.Request, Is.SameAs(request));
    }

    [
        Test,
        PuppeteerTest(
            "Navigation.test",
            "Navigation",
            "should resolve the final redirected request when beforeRequestSent arrives before navigationStarted"
        )
    ]
    public async Task ShouldResolveTheFinalRedirectedRequestWhenBeforeRequestSentArrivesBeforeNavigationStarted()
    {
        await using var remote = await RemoteEnd.StartAsync();
        var initialRequest = await remote.EmitRequestAsync(NavigationId);

        await remote.EmitRequestAsync(NavigationId, 1);
        var redirectedRequest = initialRequest.LastRedirect;
        Assert.That(redirectedRequest, Is.Not.Null);

        var navigation = Navigation.From(remote.BrowsingContext, NavigationId);
        Assert.That(navigation.Request, Is.SameAs(redirectedRequest));

        await remote.EmitRequestAsync(NavigationId, 2);
        var finalRequest = redirectedRequest.LastRedirect;
        Assert.That(finalRequest, Is.Not.Null);
        Assert.That(navigation.Request, Is.SameAs(finalRequest));
    }

    [
        Test,
        PuppeteerTest(
            "Navigation.test",
            "Navigation",
            "should resolve the final redirected request when beforeRequestSent arrives after navigationCommitted"
        )
    ]
    public async Task ShouldResolveTheFinalRedirectedRequestWhenBeforeRequestSentArrivesAfterNavigationCommitted()
    {
        await using var remote = await RemoteEnd.StartAsync();
        var navigation = Navigation.From(remote.BrowsingContext, NavigationId);

        await remote.EmitNavigationAsync("navigationCommitted", NavigationId);
        Assert.That(navigation.IsDisposed, Is.True);

        var initialRequest = await remote.EmitRequestAsync(NavigationId);
        await remote.EmitRequestAsync(NavigationId, 1);

        Assert.That(initialRequest.LastRedirect, Is.Not.Null);
        Assert.That(navigation.Request, Is.SameAs(initialRequest.LastRedirect));
    }

    [
        Test,
        PuppeteerTest(
            "Navigation.test",
            "Navigation",
            "should dispose the outer navigation when a nested navigation commits"
        )
    ]
    public async Task ShouldDisposeTheOuterNavigationWhenANestedNavigationCommits()
    {
        await using var remote = await RemoteEnd.StartAsync();
        var outerNavigation = Navigation.From(remote.BrowsingContext, NavigationId);

        await remote.EmitNavigationAsync("navigationStarted", NestedNavigationId);
        var nestedNavigation = outerNavigation.NestedNavigation;
        Assert.That(nestedNavigation, Is.Not.Null);
        Assert.That(outerNavigation.IsDisposed, Is.False);
        Assert.That(nestedNavigation.IsDisposed, Is.False);

        await remote.EmitNavigationAsync("navigationCommitted", NestedNavigationId);

        Assert.That(nestedNavigation.IsDisposed, Is.True);
        Assert.That(outerNavigation.IsDisposed, Is.True);
    }

    [
        Test,
        PuppeteerTest(
            "Navigation.test",
            "Navigation",
            "should keep the outer navigation alive when a nested navigation fails"
        )
    ]
    public async Task ShouldKeepTheOuterNavigationAliveWhenANestedNavigationFails()
    {
        await using var remote = await RemoteEnd.StartAsync();
        var outerNavigation = Navigation.From(remote.BrowsingContext, NavigationId);

        await remote.EmitNavigationAsync("navigationStarted", NestedNavigationId);
        var nestedNavigation = outerNavigation.NestedNavigation;
        Assert.That(nestedNavigation, Is.Not.Null);

        await remote.EmitNavigationAsync("navigationFailed", NestedNavigationId);

        Assert.That(nestedNavigation.IsDisposed, Is.True);
        Assert.That(outerNavigation.IsDisposed, Is.False);

        await remote.EmitNavigationAsync("navigationCommitted", NavigationId);

        Assert.That(outerNavigation.IsDisposed, Is.True);
    }

    // Plays the remote end of a session with a single browsing context.
    private sealed class RemoteEnd : TestConnectionTransport, IAsyncDisposable
    {
        private BidiConnection _driver;
        private Session _session;

        public BrowsingContext BrowsingContext { get; private set; }

        public static async Task<RemoteEnd> StartAsync()
        {
            var remote = new RemoteEnd();
            remote._driver = CreateBidiConnection(remote);
            await remote._driver.StartAsync("ws://test");
            remote._session = await Session.FromAsync(
                remote._driver,
                new NewCommandParameters(),
                NullLoggerFactory.Instance
            );
            remote.BrowsingContext = remote
                ._session.Browser.UserContexts.Single()
                .BrowsingContexts.Single();
            return remote;
        }

        public override Task SendAsync(byte[] message)
        {
            using var command = JsonDocument.Parse(message);
            var result = command.RootElement.GetProperty("method").GetString() switch
            {
                "session.new" =>
                    """{"sessionId":"session","capabilities":{"acceptInsecureCerts":false,"browserName":"test","browserVersion":"1","platformName":"test","setWindowRect":false,"userAgent":"test"}}""",
                "browser.getUserContexts" => """{"userContexts":[{"userContext":"default"}]}""",
                "browsingContext.getTree" =>
                    """{"contexts":[{"context":"context","url":"about:blank","userContext":"default","originalOpener":null,"clientWindow":"window","children":[],"parent":null}]}""",
                "session.status" => """{"ready":true,"message":""}""",
                _ => "{}",
            };

            var id = command.RootElement.GetProperty("id").GetInt64();
            EmitMessage($$"""{"type":"success","id":{{id}},"result":{{result}}}""");
            return Task.CompletedTask;
        }

        public Task EmitNavigationAsync(string eventName, string navigationId) =>
            EmitEventAsync(
                "browsingContext." + eventName,
                new JsonObject
                {
                    ["context"] = ContextId,
                    ["navigation"] = navigationId,
                    ["timestamp"] = 0,
                    ["url"] = "http://localhost/",
                }
            );

        // Returns the request which the context created, if it is not a redirect.
        public async Task<Request> EmitRequestAsync(string navigationId, int redirectCount = 0)
        {
            Request request = null;
            void OnRequest(object sender, Bidi.Core.RequestEventArgs args) =>
                request = args.Request;

            BrowsingContext.Request += OnRequest;
            await EmitEventAsync(
                "network.beforeRequestSent",
                new JsonObject
                {
                    ["context"] = ContextId,
                    ["isBlocked"] = false,
                    ["navigation"] = navigationId,
                    ["redirectCount"] = redirectCount,
                    ["request"] = JsonNode.Parse(
                        """{"request":"req-1","url":"http://localhost/","method":"GET","headers":[],"cookies":[],"headersSize":0,"bodySize":0,"destination":"","initiatorType":null,"timings":{"timeOrigin":0,"requestTime":0,"redirectStart":0,"redirectEnd":0,"fetchStart":0,"dnsStart":0,"dnsEnd":0,"connectStart":0,"connectEnd":0,"tlsStart":0,"requestStart":0,"responseStart":0,"responseEnd":0}}"""
                    ),
                    ["timestamp"] = 0,
                }
            );
            BrowsingContext.Request -= OnRequest;
            return request;
        }

        public async ValueTask DisposeAsync()
        {
            await _driver.StopAsync();
            await _driver.DisposeAsync();
            Dispose();
        }

        private async Task EmitEventAsync(string method, JsonObject parameters)
        {
            EmitMessage(
                new JsonObject
                {
                    ["type"] = "event",
                    ["method"] = method,
                    ["params"] = parameters,
                }.ToJsonString()
            );

            // Messages are dispatched in order, so the event is handled once this command is answered.
            await _driver.Session.StatusAsync(new StatusCommandParameters());
        }
    }
}

#endif
