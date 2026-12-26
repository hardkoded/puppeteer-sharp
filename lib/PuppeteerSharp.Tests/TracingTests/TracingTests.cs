using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NUnit.Framework;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.TracingTests
{
    public sealed class TracingTests : PuppeteerPageBaseTest, IAsyncDisposable
    {
        private readonly string _file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

        public TracingTests()
        {
            // Upstream's tracing.spec has its own browser.
            DefaultOptions = TestConstants.DefaultBrowserOptions();
        }

        public async ValueTask DisposeAsync()
        {
            var attempts = 0;
            const int maxAttempts = 5;

            while (true)
            {
                try
                {
                    attempts++;
                    if (File.Exists(_file))
                    {
                        File.Delete(_file);
                    }
                    break;
                }
                catch (UnauthorizedAccessException)
                {
                    if (attempts == maxAttempts)
                    {
                        break;
                    }

                    await Task.Delay(1000);
                }
            }
        }

        [Test, PuppeteerTest("tracing.spec", "Tracing", "should output a trace")]
        public async Task ShouldOutputATrace()
        {
            await Page.Tracing.StartAsync(new TracingOptions { Screenshots = true, Path = _file });
            await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            await Page.Tracing.StopAsync();

            Assert.That(File.Exists(_file), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "tracing.spec",
                "Tracing",
                "should run with custom categories if provided"
            )
        ]
        public async Task ShouldRunWithCustomCategoriesProvided()
        {
            await Page.Tracing.StartAsync(
                new TracingOptions
                {
                    Path = _file,
                    Categories = new List<string>
                    {
                        "-*",
                        "disabled-by-default-devtools.timeline.frame",
                    },
                }
            );

            await Page.Tracing.StopAsync();

            var jsonString = await File.ReadAllTextAsync(_file);

            using var document = JsonDocument.Parse(jsonString);
            var root = document.RootElement;
            var traceEvents = root.GetProperty("traceEvents");
            foreach (var traceEvent in traceEvents.EnumerateArray())
            {
                if (traceEvent.TryGetProperty("cat", out var cat))
                {
                    Assert.That(cat.GetString(), Is.Not.EqualTo("toplevel"));
                }
            }
        }

        [Test, PuppeteerTest("tracing.spec", "Tracing", "should run with default categories")]
        public async Task ShouldRunWithDefaultCategories()
        {
            await Page.Tracing.StartAsync(new TracingOptions { Path = _file });

            await Page.Tracing.StopAsync();
            var jsonString = await File.ReadAllTextAsync(_file);

            using var document = JsonDocument.Parse(jsonString);
            var root = document.RootElement;
            var traceEvents = root.GetProperty("traceEvents");
            var traceConfigString = traceEvents.ToString();
            Assert.That(traceConfigString, Does.Contain("toplevel"));
        }

        [Test, PuppeteerTest("tracing.spec", "Tracing", "should throw if tracing on two pages")]
        public async Task ShouldThrowIfTracingOnTwoPages()
        {
            await Page.Tracing.StartAsync(new TracingOptions { Path = _file });
            var newPage = await Browser.NewPageAsync();
            var exception = Assert.CatchAsync(async () =>
            {
                await newPage.Tracing.StartAsync(new TracingOptions { Path = _file });
            });

            Assert.That(exception, Is.Not.Null);
            await newPage.CloseAsync();
            await Page.Tracing.StopAsync();
        }

        [Test, PuppeteerTest("tracing.spec", "Tracing", "should return a typedArray")]
        public async Task ShouldReturnATypedArray()
        {
            await Page.Tracing.StartAsync(new TracingOptions { Screenshots = true, Path = _file });
            await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var trace = await Page.Tracing.StopAsync();
            var buf = File.ReadAllText(_file);
            Assert.That(buf, Is.EqualTo(trace));
        }

        [Test, PuppeteerTest("tracing.spec", "Tracing", "should work without options")]
        public async Task ShouldWorkWithoutOptions()
        {
            await Page.Tracing.StartAsync();
            await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var trace = await Page.Tracing.StopAsync();
            Assert.That(trace, Is.Not.Null);
        }

        [Test, PuppeteerTest("tracing.spec", "Tracing", "should support bufferSize option")]
        public async Task ShouldSupportBufferSizeOption()
        {
            using var loggerFactory = new LoggerFactory();
            var client = Substitute.For<CDPSession>();
            client.LoggerFactory.Returns(loggerFactory);
            client
                .SendAsync(
                    Arg.Any<string>(),
                    Arg.Any<object>(),
                    Arg.Any<bool>(),
                    Arg.Any<CommandOptions>()
                )
                .Returns(Task.FromResult<JsonElement?>(null));

            var tracing = new Tracing(client);
            await tracing.StartAsync(new TracingOptions { Path = _file, BufferSize = 10 });

            await client
                .Received()
                .SendAsync(
                    "Tracing.start",
                    Arg.Is<TracingStartRequest>(request =>
                        request.TraceConfig != null && request.TraceConfig.TraceBufferSizeInKb == 10
                    ),
                    Arg.Any<bool>(),
                    Arg.Any<CommandOptions>()
                );
        }

        [
            Test,
            PuppeteerTest("tracing.spec", "Tracing", "should support a typedArray without a path")
        ]
        public async Task ShouldSupportATypedArrayWithoutAPath()
        {
            await Page.Tracing.StartAsync();
            await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var trace = await Page.Tracing.StopAsync();
            Assert.That(trace.Length, Is.GreaterThan(10));
        }

        [
            Test,
            PuppeteerTest(
                "tracing.spec",
                "Tracing",
                "should properly fail if readProtocolStream errors out"
            )
        ]
        public async Task ShouldProperlyFailIfReadProtocolStreamErrorsOut()
        {
            await Page.Tracing.StartAsync(new TracingOptions { Path = Path.GetTempPath() });

            var exception = Assert.CatchAsync(async () =>
            {
                await Page.Tracing.StopAsync();
            });

            Assert.That(exception, Is.Not.Null);
        }

        [
            Test,
            PuppeteerTest(
                "tracing.spec",
                "Tracing",
                "should allow starting tracing again after a failed start"
            )
        ]
        public async Task ShouldAllowStartingTracingAgainAfterAFailedStart()
        {
            await Page.Tracing.StartAsync(new TracingOptions { Path = _file });
            var newPage = await Browser.NewPageAsync();
            try
            {
                Assert.CatchAsync(async () =>
                    await newPage.Tracing.StartAsync(new TracingOptions { Path = _file })
                );
                await Page.Tracing.StopAsync();

                await newPage.Tracing.StartAsync();
                var trace = await newPage.Tracing.StopAsync();
                Assert.That(trace.Length, Is.GreaterThan(10));
            }
            finally
            {
                await newPage.CloseAsync();
            }
        }
    }
}
