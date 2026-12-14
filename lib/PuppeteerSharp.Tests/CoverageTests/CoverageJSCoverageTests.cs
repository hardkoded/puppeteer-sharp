using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.PageCoverage;

namespace PuppeteerSharp.Tests.CoverageTests;

public class CoverageJSCoverageTests
{
    [
        Test,
        PuppeteerTest(
            "Coverage.test.ts",
            "Coverage JSCoverage",
            "resets state and cleans up listeners when start() fails"
        )
    ]
    public async Task ResetsStateAndCleansUpListenersWhenStartFails()
    {
        var client = new MockCDPSession();
        var shouldFail = true;
        client.OnSend = (method, _) =>
        {
            if (method == "Profiler.startPreciseCoverage" && shouldFail)
            {
                throw new Exception("Failed to start precise coverage");
            }

            return Task.FromResult<object>(new { result = Array.Empty<object>() });
        };
        var coverage = new JSCoverage(client);

        var exception = Assert.ThrowsAsync<Exception>(() =>
            coverage.StartAsync(new CoverageStartOptions())
        );
        Assert.That(exception.Message, Does.Contain("Failed to start precise coverage"));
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
            "Coverage JSCoverage",
            "cleans up listeners when stop() fails"
        )
    ]
    public async Task CleansUpListenersWhenStopFails()
    {
        var client = new MockCDPSession();
        client.OnSend = (method, _) =>
        {
            if (method == "Profiler.takePreciseCoverage")
            {
                throw new Exception("Target closed");
            }

            return Task.FromResult<object>(new { });
        };
        var coverage = new JSCoverage(client);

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
            "Coverage JSCoverage",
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
            if (method == "Profiler.startPreciseCoverage" && firstStart)
            {
                firstStart = false;
                return pendingStart.Task;
            }

            return Task.FromResult<object>(new { result = Array.Empty<object>() });
        };
        var coverage = new JSCoverage(client);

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
            "Coverage JSCoverage",
            "ignores stale Debugger.getScriptSource responses after navigation reset"
        )
    ]
    public async Task IgnoresStaleDebuggerGetScriptSourceResponsesAfterNavigationReset()
    {
        var client = new MockCDPSession();
        var staleSource = new TaskCompletionSource<object>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        client.OnSend = (method, args) =>
        {
            if (method == "Debugger.getScriptSource")
            {
                if (
                    ((PuppeteerSharp.Cdp.Messaging.DebuggerGetScriptSourceRequest)args).ScriptId
                    == "old-script"
                )
                {
                    return staleSource.Task;
                }

                return Task.FromResult<object>(new { scriptSource = "console.log(\"new\");" });
            }

            if (method == "Profiler.takePreciseCoverage")
            {
                return Task.FromResult<object>(
                    new
                    {
                        result = new[]
                        {
                            new
                            {
                                scriptId = "old-script",
                                url = "https://example.com/old.js",
                                functions = Array.Empty<object>(),
                            },
                            new
                            {
                                scriptId = "new-script",
                                url = "https://example.com/new.js",
                                functions = Array.Empty<object>(),
                            },
                        },
                    }
                );
            }

            return Task.FromResult<object>(new { });
        };
        var coverage = new JSCoverage(client);
        await coverage.StartAsync(new CoverageStartOptions { ResetOnNavigation = true });

        client.Emit(
            "Debugger.scriptParsed",
            new { scriptId = "old-script", url = "https://example.com/old.js" }
        );
        client.Emit("Runtime.executionContextsCleared", new { });
        client.Emit(
            "Debugger.scriptParsed",
            new { scriptId = "new-script", url = "https://example.com/new.js" }
        );

        staleSource.SetResult(new { scriptSource = "console.log(\"stale\");" });
        await Task.Delay(10);

        var entries = await coverage.StopAsync();
        Assert.That(
            entries.Select(entry => entry.Url),
            Is.EqualTo(new[] { "https://example.com/new.js" })
        );
    }

    [
        Test,
        PuppeteerTest(
            "Coverage.test.ts",
            "Coverage JSCoverage",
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
            if (method == "Profiler.takePreciseCoverage")
            {
                stopCount++;
                if (stopCount == 1)
                {
                    return pendingStop.Task;
                }

                return Task.FromResult<object>(
                    new
                    {
                        result = new[]
                        {
                            new
                            {
                                scriptId = "script-2",
                                url = "https://example.com/2.js",
                                functions = Array.Empty<object>(),
                            },
                        },
                    }
                );
            }

            if (
                method == "Debugger.getScriptSource"
                && ((PuppeteerSharp.Cdp.Messaging.DebuggerGetScriptSourceRequest)args).ScriptId
                    == "script-2"
            )
            {
                return pendingSource.Task;
            }

            return Task.FromResult<object>(new { });
        };
        var coverage = new JSCoverage(client);

        await coverage.StartAsync(new CoverageStartOptions());
        var firstStopTask = coverage.StopAsync();

        await coverage.StartAsync(new CoverageStartOptions());
        client.Emit(
            "Debugger.scriptParsed",
            new { scriptId = "script-2", url = "https://example.com/2.js" }
        );

        pendingStop.SetResult(new { result = Array.Empty<object>() });
        await firstStopTask;

        Assert.That(client.ListenerCount(), Is.EqualTo(1));

        pendingSource.SetResult(new { scriptSource = "console.log(2);" });
        await Task.Delay(10);

        var entries = await coverage.StopAsync();
        Assert.That(
            entries.Select(entry => entry.Url),
            Is.EqualTo(new[] { "https://example.com/2.js" })
        );
        Assert.That(client.ListenerCount(), Is.EqualTo(0));
    }
}
