using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.PageAccessibility;

namespace PuppeteerSharp.Tests.PrerenderTests;

public class PrerenderTests : PuppeteerPageBaseTest
{
    [
        Test,
        PuppeteerTest(
            "prerender.spec",
            "Prerender",
            "updates the main URL and attaches existing cross-origin frames on activation"
        )
    ]
    public async Task UpdatesTheMainUrlAndAttachesExistingCrossOriginFramesOnActivation()
    {
        var childUrl = TestConstants.CrossProcessHttpPrefix + "/child.html";
        var target = TestConstants.ServerUrl + "/prerender/target.html";
        Server.SetRoute("/prerender/target.html", context =>
        {
            context.Response.ContentType = "text/html";
            context.Response.Headers["Supports-Loading-Mode"] = "prerender-cross-origin-frames";
            return context.Response.WriteAsync($"<iframe src=\"{childUrl}\"></iframe>");
        });
        Server.SetRoute("/child.html", context =>
        {
            context.Response.ContentType = "text/html";
            return context.Response.WriteAsync(
                @"<script>
                    if (document.prerendering) {
                      fetch('/ready');
                      document.addEventListener('prerenderingchange', () => fetch('/active'));
                    }
                  </script>"
            );
        });
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");
        var main = Page.MainFrame;

        await Task.WhenAll(Server.WaitForRequest("/ready"), Page.ClickAsync("button"))
            .WithTimeout();
        await Task.WhenAll(
                Server.WaitForRequest("/active"),
                Page.WaitForNavigationAsync(),
                Page.ClickAsync("a")
            )
            .WithTimeout();

        Assert.That(Page.MainFrame, Is.SameAs(main));
        Assert.That(Page.Url, Is.EqualTo(target));
        var child = await Page.WaitForFrameAsync(frame => frame.Url == childUrl);
        Assert.That(main.ChildFrames, Is.EqualTo(new[] { child }));
        Assert.That(
            await child.EvaluateFunctionAsync<string>("() => location.href"),
            Is.EqualTo(childUrl)
        );
    }

    [
        Test,
        PuppeteerTest(
            "prerender.spec",
            "Prerender",
            "reports the prerender target and keeps the page when it activates"
        )
    ]
    [System.Obsolete]
    public async Task ReportsThePrerenderTargetAndKeepsThePageWhenItActivates()
    {
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");
        var initialTarget = Page.Target;

        var prerenderTargetTask = new TaskCompletionSource<ITarget>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Browser.TargetCreated += (_, e) =>
        {
            if (e.Target.Subtype == "prerender")
            {
                prerenderTargetTask.TrySetResult(e.Target);
            }
        };

        var button = await Page.WaitForSelectorAsync("button");
        await button.ClickAsync();
        var prerenderTarget = await prerenderTargetTask.Task.WithTimeout();

        Assert.That(prerenderTarget.Type, Is.EqualTo(TargetType.Page));
        var tabTarget = initialTarget.Parent;
        Assert.That(prerenderTarget.Parent, Is.SameAs(tabTarget));
        Assert.That(tabTarget.Url, Is.EqualTo(TestConstants.ServerUrl + "/prerender/index.html"));
        Assert.That(Browser.Targets(), Does.Contain(prerenderTarget));
        Assert.That(await prerenderTarget.PageAsync(), Is.Null);
        var exception = Assert.ThrowsAsync<PuppeteerException>(() => prerenderTarget.AsPageAsync());
        Assert.That(
            exception.Message,
            Does.Contain("Cannot create a page for a prerender target.")
        );

        var changedTargetTask = new TaskCompletionSource<ITarget>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Browser.TargetChanged += (_, e) =>
        {
            if (e.Target == prerenderTarget)
            {
                changedTargetTask.TrySetResult(e.Target);
            }
        };

        var link = await Page.WaitForSelectorAsync("a");
        await Task.WhenAll(Page.WaitForNavigationAsync(), link.ClickAsync());
        await changedTargetTask.Task.WithTimeout();

        Assert.That(prerenderTarget.Subtype, Is.Null);
        Assert.That(Page.Target, Is.SameAs(prerenderTarget));
        Assert.That(tabTarget.Url, Is.EqualTo(TestConstants.ServerUrl + "/prerender/target.html"));
        Assert.That(await prerenderTarget.PageAsync(), Is.SameAs(Page));
        Assert.That(await prerenderTarget.Parent.PageAsync(), Is.SameAs(Page));
        Assert.That(Browser.Targets(), Does.Not.Contain(initialTarget));
    }

    [
        Test,
        PuppeteerTest(
            "prerender.spec",
            "Prerender",
            "can take an accessibility snapshot after the page activates"
        )
    ]
    public async Task CanTakeAnAccessibilitySnapshotAfterThePageActivates()
    {
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");

        await Page.ClickAsync("button");
        await Task.WhenAll(Page.WaitForNavigationAsync(), Page.ClickAsync("a"));
        Assert.That(
            await Page.EvaluateFunctionAsync<string>(
                "() => document.querySelector('div')?.innerText"
            ),
            Is.EqualTo("true")
        );

        var snapshot = await Page.Accessibility.SnapshotAsync();
        Assert.That(
            snapshot.Children,
            Has.Some.Matches<SerializedAXNode>(node =>
                node.Role == "heading" && node.Name == "Is this page prerendered?"
            )
        );
    }

    [
        Test,
        PuppeteerTest("prerender.spec", "Prerender", "can navigate to a prerendered page via input")
    ]
    public async Task CanNavigateToAPrerenderedPageViaInput()
    {
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");

        var button = await Page.WaitForSelectorAsync("button");
        await button.ClickAsync();

        await Page.WaitForNetworkIdleAsync();

        var link = await Page.WaitForSelectorAsync("a");
        await Task.WhenAll(Page.WaitForNavigationAsync(), link.ClickAsync());

        Assert.That(
            await Page.EvaluateExpressionAsync<string>("document.querySelector('div')?.innerText"),
            Is.EqualTo("true")
        );
    }

    [
        Test,
        PuppeteerTest(
            "prerender.spec",
            "Prerender",
            "can navigate to a prerendered page via Puppeteer"
        )
    ]
    public async Task CanNavigateToAPrerenderedPageViaPuppeteer()
    {
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");

        var button = await Page.WaitForSelectorAsync("button");
        await button.ClickAsync();

        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/target.html");
        Assert.That(
            await Page.EvaluateExpressionAsync<string>("document.querySelector('div')?.innerText"),
            Is.EqualTo("false")
        );
    }

    // Not an upstream test. It uses the upstream file name so the prerender expectations apply.
    [
        Test,
        PuppeteerTest(
            "prerender.spec",
            "Prerender",
            "waits for the activated document to load when it is still loading"
        )
    ]
    public async Task WaitsForTheActivatedDocumentToLoadWhenItIsStillLoading()
    {
        var requested = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var body = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Server.SetRoute("/prerender/target.html", async context =>
        {
            context.Response.ContentType = "text/html";
            await context.Response.Body.FlushAsync();
            requested.TrySetResult(true);
            await body.Task;
            await context.Response.WriteAsync("<div>target</div>");
        });
        try
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");
            await Page.ClickAsync("button");
            await requested.Task.WithTimeout();

            var activated = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            Page.MainFrame.FrameSwappedByActivation += (_, _) => activated.TrySetResult(true);
            var navigation = Page.WaitForNavigationAsync();
            await Page.ClickAsync("a");
            await activated.Task.WithTimeout();
            // Gives a navigation that does not wait for the body the time to complete.
            var completedBeforeBody = await Task.WhenAny(navigation, Task.Delay(500)) == navigation;
            body.SetResult(true);
            await navigation.WithTimeout();

            Assert.That(completedBeforeBody, Is.False);
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector('div')?.innerText"
                ),
                Is.EqualTo("target")
            );
        }
        finally
        {
            // Releases the route handler if an earlier step failed.
            body.TrySetResult(true);
        }
    }

    // Not in upstream: upstream loses the preload scripts of the main frame on activation.
    [
        Test,
        PuppeteerTest(
            "prerender.spec",
            "Prerender",
            "keeps preload scripts and exposed functions after activation"
        )
    ]
    public async Task KeepsPreloadScriptsAndExposedFunctionsAfterActivation()
    {
        var script = await Page.EvaluateFunctionOnNewDocumentAsync(
            "() => globalThis.injected = true"
        );
        await Page.ExposeFunctionAsync("add", (int a, int b) => a + b);
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");

        await Page.ClickAsync("button");
        await Task.WhenAll(Page.WaitForNavigationAsync(), Page.ClickAsync("a")).WithTimeout();

        Assert.That(
            await Page.EvaluateExpressionAsync<string>("document.querySelector('div').innerText"),
            Is.EqualTo("true")
        );
        Assert.That(await Page.EvaluateExpressionAsync<int>("add(1, 2)"), Is.EqualTo(3));

        await Page.GoToAsync(TestConstants.EmptyPage);
        Assert.That(await Page.EvaluateExpressionAsync<bool>("!!globalThis.injected"), Is.True);
        Assert.That(await Page.EvaluateExpressionAsync<int>("add(1, 2)"), Is.EqualTo(3));

        await Page.RemoveScriptToEvaluateOnNewDocumentAsync(script.Identifier);
        await Page.ReloadAsync();
        Assert.That(await Page.EvaluateExpressionAsync<bool>("!!globalThis.injected"), Is.False);
    }

    // Not in upstream: upstream replaces the older script that has the same identifier.
    [
        Test,
        PuppeteerTest(
            "prerender.spec",
            "Prerender",
            "keeps preload script identifiers unique after activation"
        )
    ]
    public async Task KeepsPreloadScriptIdentifiersUniqueAfterActivation()
    {
        var removed = await Page.EvaluateFunctionOnNewDocumentAsync("() => {}");
        var older = await Page.EvaluateFunctionOnNewDocumentAsync("() => globalThis.older = true");
        await Page.RemoveScriptToEvaluateOnNewDocumentAsync(removed.Identifier);
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");

        await Task.WhenAll(
            Server.WaitForRequest("/prerender/target.html"),
            Page.ClickAsync("button")
        );

        // An ordinary navigation keeps the session, so the identifiers would not collide.
        var activated = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Page.MainFrame.FrameSwappedByActivation += (_, _) => activated.TrySetResult(true);
        await Task.WhenAll(Page.WaitForNavigationAsync(), Page.ClickAsync("a")).WithTimeout();
        await activated.Task.WithTimeout();

        var newer = await Page.EvaluateFunctionOnNewDocumentAsync("() => globalThis.newer = true");
        Assert.That(newer.Identifier, Is.Not.EqualTo(older.Identifier));

        await Page.RemoveScriptToEvaluateOnNewDocumentAsync(newer.Identifier);
        await Page.GoToAsync(TestConstants.EmptyPage);
        Assert.That(await Page.EvaluateExpressionAsync<bool>("!!globalThis.older"), Is.True);
        Assert.That(await Page.EvaluateExpressionAsync<bool>("!!globalThis.newer"), Is.False);

        await Page.RemoveScriptToEvaluateOnNewDocumentAsync(older.Identifier);
        await Page.ReloadAsync();
        Assert.That(await Page.EvaluateExpressionAsync<bool>("!!globalThis.older"), Is.False);
    }

    // Not in upstream: upstream does not test events raised while the page activates.
    [
        Test,
        PuppeteerTest(
            "prerender.spec",
            "Prerender",
            "delivers the events raised while the page activates"
        )
    ]
    public async Task DeliversTheEventsRaisedWhileThePageActivates()
    {
        // The activated document calls the exposed function as soon as it is installed, which is
        // before the activation has finished.
        Server.SetRoute("/prerender/target.html", context =>
        {
            context.Response.ContentType = "text/html";
            return context.Response.WriteAsync(
                @"<script>
                    const poll = () => {
                      if (typeof window.add !== 'function') {
                        setTimeout(poll, 0);
                        return;
                      }
                      console.log('activating');
                      setTimeout(() => { throw new Error('activating'); }, 0);
                      add(1, 2).then(result => window.result = result);
                    };
                    poll();
                  </script>"
            );
        });
        var console = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var error = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Page.Console += (_, e) => console.TrySetResult(e.Message.Text);
        Page.PageError += (_, e) => error.TrySetResult(e.Message);
        var hasHandle = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Page.ExceptionThrown += (_, e) => hasHandle.TrySetResult(e.Exception.Handle != null);
        await Page.ExposeFunctionAsync("add", (int a, int b) => a + b);
        await Page.GoToAsync(TestConstants.ServerUrl + "/prerender/index.html");

        await Task.WhenAll(
            Server.WaitForRequest("/prerender/target.html"),
            Page.ClickAsync("button")
        );

        // An ordinary navigation would not show that the activation delivers the events.
        var activated = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        Page.MainFrame.FrameSwappedByActivation += (_, _) => activated.TrySetResult(true);
        await Task.WhenAll(Page.WaitForNavigationAsync(), Page.ClickAsync("a")).WithTimeout();
        await activated.Task.WithTimeout();

        await Page.WaitForFunctionAsync("() => window.result === 3").WithTimeout();
        Assert.That(await console.Task.WithTimeout(), Is.EqualTo("activating"));
        Assert.That(await error.Task.WithTimeout(), Does.Contain("activating"));
        Assert.That(await hasHandle.Task.WithTimeout(), Is.True);
    }
}
