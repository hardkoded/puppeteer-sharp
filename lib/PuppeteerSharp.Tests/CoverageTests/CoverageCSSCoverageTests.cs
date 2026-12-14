using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.PageCoverage;

namespace PuppeteerSharp.Tests.CoverageTests;

public class CoverageCSSCoverageTests
{
    [
        Test,
        PuppeteerTest(
            "Coverage.test.ts",
            "Coverage CSSCoverage",
            "resets state and cleans up listeners when start() fails"
        )
    ]
    public async Task ResetsStateAndCleansUpListenersWhenStartFails()
    {
        var client = new MockCDPSession();
        var shouldFail = true;
        client.OnSend = (method, _) =>
        {
            if (method == "CSS.startRuleUsageTracking" && shouldFail)
            {
                throw new Exception("Failed to start rule usage tracking");
            }

            return Task.FromResult<object>(new { ruleUsage = Array.Empty<object>() });
        };
        var coverage = new CSSCoverage(client);

        var exception = Assert.ThrowsAsync<Exception>(() =>
            coverage.StartAsync(new CoverageStartOptions())
        );
        Assert.That(exception.Message, Does.Contain("Failed to start rule usage tracking"));
        Assert.That(client.ListenerCount(), Is.EqualTo(0));

        shouldFail = false;
        await coverage.StartAsync(new CoverageStartOptions());
        var entries = await coverage.StopAsync();
        Assert.That(entries, Is.Empty);
        Assert.That(client.ListenerCount(), Is.EqualTo(0));
    }

    [
        Test,
        PuppeteerTest(
            "Coverage.test.ts",
            "Coverage CSSCoverage",
            "cleans up listeners when stop() fails"
        )
    ]
    public async Task CleansUpListenersWhenStopFails()
    {
        var client = new MockCDPSession();
        client.OnSend = (method, _) =>
        {
            if (method == "CSS.stopRuleUsageTracking")
            {
                throw new Exception("Target closed");
            }

            return Task.FromResult<object>(new { });
        };
        var coverage = new CSSCoverage(client);

        await coverage.StartAsync(new CoverageStartOptions());
        var exception = Assert.ThrowsAsync<Exception>(() => coverage.StopAsync());
        Assert.That(exception.Message, Does.Contain("Target closed"));
        Assert.That(client.ListenerCount(), Is.EqualTo(0));

        await coverage.StartAsync(new CoverageStartOptions());
    }

    [
        Test,
        PuppeteerTest(
            "Coverage.test.ts",
            "Coverage CSSCoverage",
            "does not clobber a subsequent start() when an earlier start() fails after stop()"
        )
    ]
    public async Task DoesNotClobberASubsequentStartWhenAnEarlierStartFailsAfterStop()
    {
        var client = new MockCDPSession();
        var pendingStart = new TaskCompletionSource<object>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var firstStart = true;
        client.OnSend = (method, _) =>
        {
            if (method == "CSS.startRuleUsageTracking" && firstStart)
            {
                firstStart = false;
                return pendingStart.Task;
            }

            return Task.FromResult<object>(new { ruleUsage = Array.Empty<object>() });
        };
        var coverage = new CSSCoverage(client);

        var firstStartTask = coverage.StartAsync(new CoverageStartOptions());
        await coverage.StopAsync();
        await coverage.StartAsync(new CoverageStartOptions());

        pendingStart.SetException(new Exception("CDP error"));
        var exception = Assert.ThrowsAsync<Exception>(() => firstStartTask);
        Assert.That(exception.Message, Does.Contain("CDP error"));

        Assert.That(client.ListenerCount(), Is.EqualTo(1));
        await coverage.StopAsync();
        Assert.That(client.ListenerCount(), Is.EqualTo(0));
    }

    [
        Test,
        PuppeteerTest(
            "Coverage.test.ts",
            "Coverage CSSCoverage",
            "ignores stale CSS.getStyleSheetText responses after navigation reset"
        )
    ]
    public async Task IgnoresStaleCSSGetStyleSheetTextResponsesAfterNavigationReset()
    {
        var client = new MockCDPSession();
        var staleSource = new TaskCompletionSource<object>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        client.OnSend = (method, args) =>
        {
            if (method == "CSS.getStyleSheetText")
            {
                if (
                    ((PuppeteerSharp.Cdp.Messaging.CssGetStyleSheetTextRequest)args).StyleSheetId
                    == "old-sheet"
                )
                {
                    return staleSource.Task;
                }

                return Task.FromResult<object>(new { text = "body { color: blue; }" });
            }

            if (method == "CSS.stopRuleUsageTracking")
            {
                return Task.FromResult<object>(new { ruleUsage = Array.Empty<object>() });
            }

            return Task.FromResult<object>(new { });
        };
        var coverage = new CSSCoverage(client);
        await coverage.StartAsync(new CoverageStartOptions { ResetOnNavigation = true });

        client.Emit(
            "CSS.styleSheetAdded",
            new
            {
                header = new
                {
                    styleSheetId = "old-sheet",
                    sourceURL = "https://example.com/old.css",
                },
            }
        );
        client.Emit("Runtime.executionContextsCleared", new { });
        client.Emit(
            "CSS.styleSheetAdded",
            new
            {
                header = new
                {
                    styleSheetId = "new-sheet",
                    sourceURL = "https://example.com/new.css",
                },
            }
        );

        staleSource.SetResult(new { text = "body { color: red; }" });
        await Task.Delay(10);

        var entries = await coverage.StopAsync();
        Assert.That(
            entries.Select(entry => entry.Url),
            Is.EqualTo(new[] { "https://example.com/new.css" })
        );
    }

    [
        Test,
        PuppeteerTest(
            "Coverage.test.ts",
            "Coverage CSSCoverage",
            "does not clobber a subsequent start() while stop() is pending"
        )
    ]
    public async Task DoesNotClobberASubsequentStartWhileStopIsPending()
    {
        var client = new MockCDPSession();
        var pendingStop = new TaskCompletionSource<object>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var pendingSource = new TaskCompletionSource<object>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var stopCount = 0;
        client.OnSend = (method, args) =>
        {
            if (method == "CSS.stopRuleUsageTracking")
            {
                stopCount++;
                if (stopCount == 1)
                {
                    return pendingStop.Task;
                }

                return Task.FromResult<object>(
                    new
                    {
                        ruleUsage = new[]
                        {
                            new
                            {
                                styleSheetId = "sheet-2",
                                startOffset = 0,
                                endOffset = 10,
                                used = true,
                            },
                        },
                    }
                );
            }

            if (
                method == "CSS.getStyleSheetText"
                && ((PuppeteerSharp.Cdp.Messaging.CssGetStyleSheetTextRequest)args).StyleSheetId
                    == "sheet-2"
            )
            {
                return pendingSource.Task;
            }

            return Task.FromResult<object>(new { });
        };
        var coverage = new CSSCoverage(client);

        await coverage.StartAsync(new CoverageStartOptions());
        var firstStopTask = coverage.StopAsync();

        await coverage.StartAsync(new CoverageStartOptions());
        client.Emit(
            "CSS.styleSheetAdded",
            new
            {
                header = new { styleSheetId = "sheet-2", sourceURL = "https://example.com/2.css" },
            }
        );

        pendingStop.SetResult(new { ruleUsage = Array.Empty<object>() });
        await firstStopTask;

        Assert.That(client.ListenerCount(), Is.EqualTo(1));

        pendingSource.SetResult(new { text = "body { color: green; }" });
        await Task.Delay(10);

        var entries = await coverage.StopAsync();
        Assert.That(
            entries.Select(entry => entry.Url),
            Is.EqualTo(new[] { "https://example.com/2.css" })
        );
        Assert.That(client.ListenerCount(), Is.EqualTo(0));
    }
}
