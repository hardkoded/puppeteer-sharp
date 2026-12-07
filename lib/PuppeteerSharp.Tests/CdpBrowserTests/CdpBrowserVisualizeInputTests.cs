using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NSubstitute;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.Transport;

namespace PuppeteerSharp.Tests.CdpBrowserTests;

public class CdpBrowserVisualizeInputTests
{
    private const string SetInputVisualization = "Page.setInputVisualization";

    [
        Test,
        PuppeteerTest(
            "Browser.test.ts",
            "CdpBrowser visualizeInput",
            "should update the browser default and forward to all open pages"
        )
    ]
    public async Task ShouldUpdateTheBrowserDefault()
    {
        using var connection = Connection.CreateFromTransport(
            Substitute.For<IConnectionTransport>(),
            new ConnectOptions()
        );
        var page1 = Substitute.For<IPage>();
        var page2 = Substitute.For<IPage>();
#pragma warning disable CA2000 // Dispose objects before losing scope
        var browser = new StubbedPagesBrowser(connection, [page1, page2]);
#pragma warning restore CA2000 // Dispose objects before losing scope

        Assert.That(browser.InputVisualization().Clicks, Is.False);

        await browser.VisualizeInputAsync(new InputVisualizationOptions { Clicks = true });
        Assert.That(browser.InputVisualization().Clicks, Is.True);
        await page1
            .Received(1)
            .VisualizeInputAsync(Arg.Is<InputVisualizationOptions>(o => o.Clicks));
        await page2
            .Received(1)
            .VisualizeInputAsync(Arg.Is<InputVisualizationOptions>(o => o.Clicks));

        await browser.VisualizeInputAsync(null);
        Assert.That(browser.InputVisualization().Clicks, Is.False);
        await page1.Received(1).VisualizeInputAsync(null);
        await page2.Received(1).VisualizeInputAsync(null);
    }

    [
        Test,
        PuppeteerTest(
            "Browser.test.ts",
            "CdpBrowser visualizeInput",
            "should apply input visualization to new and existing frames and OOPIFs"
        )
    ]
    public async Task ShouldApplyInputVisualizationToNewAndExistingFramesAndOOPIFs()
    {
        using var connection = Connection.CreateFromTransport(
            Substitute.For<IConnectionTransport>(),
            new ConnectOptions()
        );
        var mainSession = new MockFrameSession(connection, "main");
        mainSession.Responses["Page.getFrameTree"] = new
        {
            frameTree = new
            {
                frame = new
                {
                    id = "main",
                    loaderId = "loader-1",
                    url = "https://example.com/",
                },
                childFrames = new[]
                {
                    new
                    {
                        frame = new
                        {
                            id = "child-1",
                            parentId = "main",
                            loaderId = "loader-2",
                            url = "https://example.com/child",
                        },
                    },
                },
            },
        };
        var oopifSession = new MockFrameSession(connection, "child-1");
        oopifSession.Responses["Page.getFrameTree"] = new
        {
            frameTree = new
            {
                frame = new
                {
                    id = "child-1",
                    parentId = "main",
                    loaderId = "loader-2",
                    url = "https://example.com/child",
                },
            },
        };

        var frameManager = new FrameManager(
            mainSession,
            Substitute.For<Page>(),
            new TimeoutSettings(),
            false,
            false,
            new InputVisualizationOptions { Clicks = true }
        );
        await using var _ = frameManager;
        await frameManager.InitializeAsync(mainSession);

        Assert.That(mainSession.InputVisualizationCalls(), Is.EqualTo(new[] { true }));

        // Attach an out-of-process iframe for child-1; it should inherit the
        // page's setting on initialize.
        var childFrame = frameManager.FrameTree.GetById("child-1");
        childFrame.UpdateClient(oopifSession);
        await frameManager.InitializeAsync(oopifSession, childFrame);
        Assert.That(oopifSession.InputVisualizationCalls(), Is.EqualTo(new[] { true }));

        // Disabling via SetInputVisualizationAsync(null) sends { clicks: false } to
        // both the main frame session and the OOPIF session.
        await frameManager.SetInputVisualizationAsync(null);
        Assert.That(mainSession.InputVisualizationCalls(), Is.EqualTo(new[] { true, false }));
        Assert.That(oopifSession.InputVisualizationCalls(), Is.EqualTo(new[] { true, false }));
    }

    private sealed class StubbedPagesBrowser(Connection connection, IPage[] pages)
        : CdpBrowser(SupportedBrowser.Chrome, connection, [], null, null)
    {
        public override Task<IPage[]> PagesAsync(bool includeAll = false) => Task.FromResult(pages);
    }

    private sealed class MockFrameSession(Connection connection, string sessionId)
        : CdpCDPSession(connection, TargetType.Page, sessionId, null)
    {
        private readonly ConcurrentQueue<(string Method, object Args)> _sent = new();

        public ConcurrentDictionary<string, object> Responses { get; } = new();

        public override bool Detached => false;

        public bool[] InputVisualizationCalls() =>
            _sent
                .Where(call => call.Method == SetInputVisualization)
                .Select(call =>
                    JsonSerializer.SerializeToElement(call.Args).GetProperty("Clicks").GetBoolean()
                )
                .ToArray();

        public override Task<JsonElement?> SendAsync(
            string method,
            object args = null,
            bool waitForCallback = true,
            CommandOptions options = null
        )
        {
            _sent.Enqueue((method, args));
            Responses.TryGetValue(method, out var response);
            return Task.FromResult<JsonElement?>(
                JsonSerializer.SerializeToElement(
                    response ?? new { },
                    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
                )
            );
        }

        public override Task DetachAsync() => Task.CompletedTask;
    }
}
