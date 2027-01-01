using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.StackTraceTests
{
    public class StackTraceTests : PuppeteerPageBaseTest
    {
        [Test, PuppeteerTest("stacktrace.spec", "Stack trace", "should work")]
        public void ShouldWork()
        {
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(async () =>
            {
                await Page.EvaluateFunctionAsync(
                    @"() => {
                    throw new Error('Test');
                }"
                );
            });

            Assert.That(exception.Message, Does.Contain("Test"));

            Assert.That(
                ParseStackTrace(GetStack(exception))
                    .Split(["\n    at "], StringSplitOptions.None)
                    .Take(2),
                Is.EqualTo(
                    new[]
                    {
                        "Error: Test",
                        CallSiteFrame(
                            "EvaluateFunctionAsync",
                            "EvaluateFunctionAsync",
                            "ShouldWork"
                        ),
                    }
                )
            );
        }

        [Test, PuppeteerTest("stacktrace.spec", "Stack trace", "should work with handles")]
        public void ShouldWorkWithHandles()
        {
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(async () =>
            {
                await Page.EvaluateFunctionHandleAsync(
                    @"() => {
                    throw new Error('Test');
                }"
                );
            });

            Assert.That(exception.Message, Does.Contain("Test"));

            Assert.That(
                ParseStackTrace(GetStack(exception))
                    .Split(["\n    at "], StringSplitOptions.None)
                    .Take(2),
                Is.EqualTo(
                    new[]
                    {
                        "Error: Test",
                        CallSiteFrame(
                            "EvaluateFunctionHandleAsync",
                            "EvaluateFunctionHandleAsync",
                            "ShouldWorkWithHandles"
                        ),
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "stacktrace.spec",
                "Stack trace",
                "should work with contiguous evaluation"
            )
        ]
        public async Task ShouldWorkWithContiguousEvaluation()
        {
            await using var thrower = await Page.EvaluateFunctionHandleAsync(
                @"() => {
                return () => {
                    throw new Error('Test');
                };
            }"
            );

            var exception = Assert.ThrowsAsync<EvaluationFailedException>(async () =>
            {
                await thrower.EvaluateFunctionAsync(
                    @"thrower => {
                    thrower();
                }"
                );
            });

            Assert.That(exception.Message, Does.Contain("Test"));

            Assert.That(
                ParseStackTrace(GetStack(exception))
                    .Split(["\n    at "], StringSplitOptions.None)
                    .Take(3),
                Is.EqualTo(
                    new[]
                    {
                        "Error: Test",
                        CallSiteFrame(
                            "EvaluateFunctionHandleAsync",
                            "EvaluateFunctionHandleAsync",
                            "ShouldWorkWithContiguousEvaluation"
                        ),
                        CallSiteFrame(
                            "EvaluateFunctionAsync",
                            "EvaluateFunctionAsync",
                            "ShouldWorkWithContiguousEvaluation"
                        ),
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "stacktrace.spec",
                "Stack trace",
                "should work with nested function calls"
            )
        ]
        public void ShouldWorkWithNestedFunctionCalls()
        {
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(async () =>
            {
                await Page.EvaluateFunctionAsync(
                    @"() => {
                    function a() {
                        throw new Error('Test');
                    }
                    function b() {
                        a();
                    }
                    function c() {
                        b();
                    }
                    function d() {
                        c();
                    }
                    d();
                }"
                );
            });

            Assert.That(exception.Message, Does.Contain("Test"));

            Assert.That(
                ParseStackTrace(GetStack(exception))
                    .Split(["\n    at "], StringSplitOptions.None)
                    .Take(6),
                Is.EqualTo(
                    new[]
                    {
                        "Error: Test",
                        CallSiteFrame(
                            "a",
                            "EvaluateFunctionAsync",
                            "ShouldWorkWithNestedFunctionCalls"
                        ),
                        CallSiteFrame(
                            "b",
                            "EvaluateFunctionAsync",
                            "ShouldWorkWithNestedFunctionCalls"
                        ),
                        CallSiteFrame(
                            "c",
                            "EvaluateFunctionAsync",
                            "ShouldWorkWithNestedFunctionCalls"
                        ),
                        CallSiteFrame(
                            "d",
                            "EvaluateFunctionAsync",
                            "ShouldWorkWithNestedFunctionCalls"
                        ),
                        CallSiteFrame(
                            "EvaluateFunctionAsync",
                            "EvaluateFunctionAsync",
                            "ShouldWorkWithNestedFunctionCalls"
                        ),
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "stacktrace.spec",
                "Stack trace",
                "should not include built-in functions in the message"
            )
        ]
        public void ShouldNotIncludeBuiltInFunctionsInTheMessage()
        {
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(async () =>
            {
                await Page.EvaluateFunctionAsync(
                    @"() => {
                    [1].forEach(() => {
                        throw new Error('Test\nwith two lines');
                    });
                }"
                );
            });

            // The message of an EvaluationFailedException is upstream's error.stack, so the frames
            // follow the name and the whole message.
            Assert.That(
                GetStack(exception),
                Does.StartWith("Error: Test\nwith two lines\n    at ")
            );
        }

        [
            Test,
            PuppeteerTest(
                "stacktrace.spec",
                "Stack trace",
                "should not include async functions in the message"
            )
        ]
        public void ShouldNotIncludeAsyncFunctionsInTheMessage()
        {
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(async () =>
            {
                await Page.EvaluateFunctionAsync(
                    @"async () => {
                    async function a() {
                        await Promise.resolve();
                        throw new Error('Test');
                    }
                    async function b() {
                        await a();
                    }
                    await b();
                }"
                );
            });

            Assert.That(GetStack(exception), Does.StartWith("Error: Test\n    at "));
        }

        [
            Test,
            PuppeteerTest("stacktrace.spec", "Stack trace", "should work for none error objects")
        ]
        public async Task ShouldWorkForNonErrorObjects()
        {
            var errorTask = new TaskCompletionSource<PageErrorEventArgs>();

            void ErrorHandler(object sender, PageErrorEventArgs e)
            {
                errorTask.TrySetResult(e);
                Page.PageError -= ErrorHandler;
            }

            Page.PageError += ErrorHandler;

            await Task.WhenAll(
                errorTask.Task,
                Page.EvaluateFunctionAsync(
                    @"() => {
                    // This can happen when a 404 with HTML is returned
                    void Promise.reject(new Response());
                }"
                )
            );

            var error = await errorTask.Task;
            Assert.That(error, Is.Not.Null);
        }

        [
            Test,
            PuppeteerTest(
                "stacktrace.spec",
                "Stack trace",
                "should list functions of the page in call order"
            )
        ]
        public async Task ShouldListFunctionsOfThePageInCallOrder()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/error.html");

            var exception = Assert.ThrowsAsync<EvaluationFailedException>(async () =>
            {
                await Page.EvaluateFunctionAsync(
                    @"() => {
                    globalThis.a();
                }"
                );
            });

            var lines = ParseStackTrace(
                    Regex.Replace(
                        GetStack(exception),
                        @"error\.html:\d+:\d+",
                        "error.html:<line>:<col>"
                    )
                )
                .Split(["\n    at "], StringSplitOptions.None);

            Assert.That(
                lines.Take(5),
                Is.EqualTo(
                    new[]
                    {
                        "Error: Fancy error!",
                        $"c ({TestConstants.ServerUrl}/error.html:<line>:<col>)",
                        $"b ({TestConstants.ServerUrl}/error.html:<line>:<col>)",
                        $"a ({TestConstants.ServerUrl}/error.html:<line>:<col>)",
                        CallSiteFrame(
                            "EvaluateFunctionAsync",
                            "EvaluateFunctionAsync",
                            "ShouldListFunctionsOfThePageInCallOrder"
                        ),
                    }
                )
            );
        }

        [Test, PuppeteerTest("stacktrace.spec", "Stack trace", "should point to the failing line")]
        public async Task ShouldPointToTheFailingLine()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/error.html");

            var exception = Assert.ThrowsAsync<EvaluationFailedException>(async () =>
            {
                await Page.EvaluateFunctionAsync(
                    @"() => {
                    globalThis.a();
                }"
                );
            });

            // `throw new Error('Fancy error!')` is on line 14.
            Assert.That(exception.Message, Does.Contain("error.html:14:"));
        }

        [
            Test,
            PuppeteerTest("stacktrace.spec", "Stack trace", "should work with a long Node.js stack")
        ]
        public void ShouldWorkWithALongNodeJsStack()
        {
            // The frames of the .NET callers add no lines to the message, however deep the call is.
            Task EvaluateAsync(int depth) =>
                depth > 0
                    ? EvaluateAsync(depth - 1)
                    : Page.EvaluateFunctionAsync(
                        @"() => {
                        function a() {
                            throw new Error('Test');
                        }
                        function b() {
                            a();
                        }
                        b();
                    }"
                    );

            var exception = Assert.ThrowsAsync<EvaluationFailedException>(() => EvaluateAsync(10));

            Assert.That(
                GetStack(exception)
                    .Split(["\n    at "], StringSplitOptions.None)
                    .Take(4)
                    .Select(line => line.Split([" ("], StringSplitOptions.None)[0]),
                Is.EqualTo(new[] { "Error: Test", "a", "b", "EvaluateFunctionAsync" })
            );
        }

        // The counterpart of upstream's error.stack. Only CDP adds a prefix to the message.
        private static string GetStack(EvaluationFailedException exception) =>
            exception.Message.Replace("Evaluation failed: ", string.Empty);

        private static string ParseStackTrace(string stack, [CallerFilePath] string filename = null)
        {
            stack = stack.Replace(filename, "<filename>");
            stack = Regex.Replace(stack, @"<filename>:(\d+):(\d+)", "<filename>:<line>:<col>");
            return Regex.Replace(stack, @"<anonymous>:(\d+):(\d+)", "<anonymous>:<line>:<col>");
        }

        // A frame of a script passed to the api method by the test method.
        private static string CallSiteFrame(string functionName, string api, string test) =>
            $"{functionName} ({api} at {typeof(StackTraceTests).FullName}.{test} (<filename>:<line>:<col>), <anonymous>:<line>:<col>)";
    }
}
