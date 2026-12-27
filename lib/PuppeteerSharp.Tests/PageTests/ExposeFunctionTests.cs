using System;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.PageTests
{
    public class ExposeFunctionTests : PuppeteerPageBaseTest
    {
        [Test, PuppeteerTest("page.spec", "Page Page.exposeFunction", "should work")]
        public async Task ShouldWork()
        {
            await Page.ExposeFunctionAsync("compute", (int a, int b) => a * b);
            var result = await Page.EvaluateFunctionAsync<int>("async () => compute(9, 4)");
            Assert.That(result, Is.EqualTo(36));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should work after deleting exposed function from globalThis"
            )
        ]
        public async Task ShouldWorkAfterDeletingExposedFunctionFromGlobalThis()
        {
            await Page.ExposeFunctionAsync<int, int, object, Task<string>>(
                "compute",
                async (a, b, element) =>
                {
                    if (a < 0)
                    {
                        throw new Exception("negative input");
                    }

                    var tag = element is IElementHandle handle
                        ? await handle.EvaluateFunctionAsync<string>("el => el.nodeName")
                        : string.Empty;
                    return $"{a * b}:{tag}";
                }
            );
            var result = await Page.EvaluateFunctionAsync<JsonElement>(
                @"async () => {
                const compute = globalThis.compute;
                delete globalThis.compute;
                const value = await compute(9, 4, document.body);
                let errorMessage = '';
                try {
                    await compute(-1, 4, null);
                } catch (error) {
                    errorMessage = error.message;
                }
                return {
                    existsOnWindow: 'compute' in globalThis,
                    value,
                    errorMessage,
                };
            }"
            );
            Assert.That(result.GetProperty("existsOnWindow").GetBoolean(), Is.False);
            Assert.That(result.GetProperty("value").GetString(), Is.EqualTo("36:BODY"));
            Assert.That(
                result.GetProperty("errorMessage").GetString(),
                Is.EqualTo("negative input")
            );
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should throw exception in page context"
            )
        ]
        public async Task ShouldThrowExceptionInPageContext()
        {
            await Page.ExposeFunctionAsync("woof", () => throw new Exception("WOOF WOOF"));
            var result = await Page.EvaluateFunctionAsync<JsonElement>(
                @" async () =>{
                try
                {
                    await woof();
                }
                catch (e)
                {
                    return { message: e.message, stack: e.stack};
                }
            }"
            );

            Assert.That(result.GetProperty("message").GetString(), Is.EqualTo("WOOF WOOF"));
            Assert.That(
                result.GetProperty("stack").GetString(),
                Does.Contain("ExposeFunctionTests")
            );
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should await returned if called from function"
            )
        ]
        public async Task ShouldAwaitReturnedIfCalledFromFunction()
        {
            await Page.ExposeFunctionAsync("compute", (int a, int b) => Task.FromResult(a * b));
            var result = await Page.EvaluateFunctionAsync<int>(
                @"async () => {
                const result = await compute(3, 5);
                return result;
            }"
            );
            Assert.That(result, Is.EqualTo(15));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should reject when the return value cannot be serialized"
            )
        ]
        public async Task ShouldRejectWhenTheReturnValueCannotBeSerialized()
        {
            await Page.ExposeFunctionAsync("woof", () => new SelfReferencingResult());
            var message = await Page.EvaluateFunctionAsync<string>(
                @"async () => {
                try {
                    await globalThis.woof();
                    return;
                } catch (error) {
                    return error.message;
                }
            }"
            );
            Assert.That(
                message,
                Does.Contain("Recursive objects are not allowed").Or.Contain("cycle")
            );
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should be callable from-inside evaluateOnNewDocument"
            )
        ]
        public async Task ShouldBeCallableFromInsideEvaluateOnNewDocument()
        {
            var called = false;
            await Page.ExposeFunctionAsync("woof", () => called = true);
            await Page.EvaluateFunctionOnNewDocumentAsync("async () => woof()");
            await Page.ReloadAsync();
            Assert.That(called, Is.True);
        }

        [Test, PuppeteerTest("page.spec", "Page Page.exposeFunction", "should survive navigation")]
        public async Task ShouldSurviveNavigation()
        {
            await Page.ExposeFunctionAsync("compute", (int a, int b) => a * b);
            await Page.GoToAsync(TestConstants.EmptyPage);
            var result = await Page.EvaluateFunctionAsync<int>("async () => compute(9, 4)");
            Assert.That(result, Is.EqualTo(36));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should not throw when frames detach"
            )
        ]
        public async Task ShouldNotThrowWhenFramesDetach()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await FrameUtils.AttachFrameAsync(Page, "frame1", TestConstants.EmptyPage);
            await Page.ExposeFunctionAsync("compute", (int a, int b) => Task.FromResult(a * b));
            await FrameUtils.DetachFrameAsync(Page, "frame1");

            var result = await Page.EvaluateFunctionAsync<int>("async () => compute(3, 5)");
            Assert.That(result, Is.EqualTo(15));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should fallback to default export when passed a module object"
            )
        ]
        public async Task ShouldFallbackToDefaultExportWhenPassedAModuleObject()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.ExposeFunctionAsync("compute", (int a, int b) => a * b);
            var result = await Page.EvaluateFunctionAsync<int>("async () => compute(9, 4)");
            Assert.That(result, Is.EqualTo(36));
        }

        [
            Test,
            PuppeteerTest("page.spec", "Page Page.exposeFunction", "should await returned promise")
        ]
        public async Task ShouldAwaitReturnedValueTask()
        {
            await Page.ExposeFunctionAsync("compute", (int a, int b) => Task.FromResult(a * b));
            var result = await Page.EvaluateFunctionAsync<int>("async () => compute(3, 5)");
            Assert.That(result, Is.EqualTo(15));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.exposeFunction", "should work on frames")]
        public async Task ShouldWorkOnFrames()
        {
            await Page.ExposeFunctionAsync("compute", (int a, int b) => Task.FromResult(a * b));
            await Page.GoToAsync(TestConstants.ServerUrl + "/frames/nested-frames.html");
            var frame = await Page.FirstChildFrameAsync();
            var result = await frame.EvaluateFunctionAsync<int>("async () => compute(3, 5)");
            Assert.That(result, Is.EqualTo(15));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should work with loading frames"
            )
        ]
        public async Task ShouldWorkWithLoadingFrames()
        {
            await Page.SetRequestInterceptionAsync(true);

            var requestTcs = new TaskCompletionSource<IRequest>();
            Page.Request += (sender, e) =>
            {
                if (e.Request.Url.EndsWith("/frames/frame.html"))
                {
                    requestTcs.TrySetResult(e.Request);
                }
                else
                {
                    e.Request.ContinueAsync();
                }
            };

            var navTask = Page.GoToAsync(
                TestConstants.ServerUrl + "/frames/one-frame.html",
                WaitUntilNavigation.Networkidle0
            );

            var request = await requestTcs.Task;

            var exposeTask = Page.ExposeFunctionAsync("compute", (int a, int b) =>
                Task.FromResult(a * b)
            );

            await Task.WhenAll(request.ContinueAsync(), exposeTask);
            await navTask;
            var frame = await Page.FirstChildFrameAsync();
            var result = await frame.EvaluateFunctionAsync<int>("() => globalThis.compute(3, 5)");
            Assert.That(result, Is.EqualTo(15));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should work on frames before navigation"
            )
        ]
        public async Task ShouldWorkOnFramesBeforeNavigation()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/frames/nested-frames.html");
            await Page.ExposeFunctionAsync("compute", (int a, int b) => Task.FromResult(a * b));

            var frame = await Page.FirstChildFrameAsync();
            var result = await frame.EvaluateFunctionAsync<int>("async () => compute(3, 5)");
            Assert.That(result, Is.EqualTo(15));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.exposeFunction", "should be called once")]
        public async Task ShouldBeCalledOnce()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/frames/nested-frames.html");
            var calls = 0;
            await Page.ExposeFunctionAsync("call", () =>
            {
                calls++;
            });

            var frame = Page.Frames[1];
            await frame.EvaluateFunctionAsync("async () => call()");
            Assert.That(calls, Is.EqualTo(1));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.exposeFunction",
                "should work with complex objects"
            )
        ]
        public async Task ShouldWorkWithComplexObjects()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/frames/nested-frames.html");
            await Page.ExposeFunctionAsync("complexObject", (JsonElement a, JsonElement b) =>
                Task.FromResult(
                    new { X = a.GetProperty("x").GetInt32() + b.GetProperty("x").GetInt32() }
                )
            );

            var result = await Page.EvaluateFunctionAsync<JsonElement>(
                "async () => complexObject({x: 5}, {x: 2})"
            );
            Assert.That(result.GetProperty("x").GetInt32(), Is.EqualTo(7));
        }

        [
            Test,
            PuppeteerTest("puppeteer-sharp", "ExposeFunctionTests", "should await returned task")
        ]
        public async Task ShouldAwaitReturnedTask()
        {
            var called = false;
            await Page.ExposeFunctionAsync("changeFlag", () =>
            {
                called = true;
                return Task.CompletedTask;
            });
            await Page.EvaluateFunctionAsync("async () => changeFlag()");
            Assert.That(called, Is.True);
        }

        [Test, PuppeteerTest("puppeteer-sharp", "ExposeFunctionTests", "should work with action")]
        public async Task ShouldWorkWithAction()
        {
            var called = false;
            await Page.ExposeFunctionAsync("changeFlag", () =>
            {
                called = true;
            });
            await Page.EvaluateFunctionAsync("async () => changeFlag()");
            Assert.That(called, Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp",
                "ExposeFunctionTests",
                "should keel the callback clean"
            )
        ]
        public async Task ShouldKeepTheCallbackClean()
        {
            if (!PuppeteerTestAttribute.IsCdp)
            {
                Assert.Ignore("The test reads the pending callbacks of a CDP session.");
            }

            await Page.ExposeFunctionAsync("compute", (int a, int b) => a * b);
            await Page.EvaluateFunctionAsync<int>("async () => await compute(9, 4)");

            // Giving a tiny wait to let the connection clear the callback list.
            await Task.Delay(300);

            // For CI/CD debugging purposes
            var session = (CdpCDPSession)Page.Client;
            var message = "Expected an empty callback list. Found: \n";

            if (session.HasPendingCallbacks())
            {
                foreach (var pendingMessage in session.GetPendingMessages())
                {
                    message += $" - {pendingMessage.Message}\n";
                }
            }

            Assert.That(((CdpCDPSession)Page.Client).HasPendingCallbacks(), Is.False, message);
        }

        private sealed class SelfReferencingResult
        {
            public SelfReferencingResult Self => this;
        }
    }
}
