using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.PageTests
{
    public class AddScriptTagTests : PuppeteerPageBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should throw an error if no options are provided"
            )
        ]
        public void ShouldThrowAnErrorIfNoOptionsAreProvided()
        {
            var exception = Assert.ThrowsAsync<ArgumentException>(() =>
                Page.AddScriptTagAsync(new AddTagOptions())
            );
            Assert.That(
                exception.Message,
                Is.EqualTo("Exactly one of `Url`, `Path`, or `Content` must be specified.")
            );
        }

        // Port-only: upstream has no test for more than one source.
        [TestCase("/injected", "Assets/injected", null)]
        [TestCase("/injected", null, "body {}")]
        [TestCase(null, "Assets/injected", "body {}")]
        public void ShouldThrowAnErrorIfMoreThanOneSourceIsProvided(
            string url,
            string path,
            string content
        )
        {
            var exception = Assert.ThrowsAsync<ArgumentException>(() =>
                Page.AddScriptTagAsync(
                    new AddTagOptions
                    {
                        Url = url,
                        Path = path,
                        Content = content,
                    }
                )
            );
            Assert.That(
                exception.Message,
                Is.EqualTo("Exactly one of `Url`, `Path`, or `Content` must be specified.")
            );
        }

        [Test, PuppeteerTest("page.spec", "Page Page.addScriptTag", "should work with a url")]
        public async Task ShouldWorkWithAUrl()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var scriptHandle = await Page.AddScriptTagAsync(
                new AddTagOptions { Url = "/injectedfile.js" }
            );
            Assert.That(scriptHandle, Is.Not.Null);
            Assert.That(await Page.EvaluateExpressionAsync<int>("__injected"), Is.EqualTo(42));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should work after JavaScript is re-enabled"
            )
        ]
        public async Task ShouldWorkAfterJavaScriptIsReEnabled()
        {
            await Page.SetJavaScriptEnabledAsync(false);
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.SetJavaScriptEnabledAsync(true);
            await using var scriptHandle = await Page.AddScriptTagAsync(
                new AddTagOptions { Content = "window.__injected = 42;" }
            );
            Assert.That(scriptHandle, Is.Not.Null);
            Assert.That(
                await Page.EvaluateFunctionAsync<int>("() => globalThis.__injected"),
                Is.EqualTo(42)
            );
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should work with a url and type=module"
            )
        ]
        public async Task ShouldWorkWithAUrlAndTypeModule()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.AddScriptTagAsync(
                new AddTagOptions { Url = "/es6/es6import.js", Type = "module" }
            );
            Assert.That(await Page.EvaluateExpressionAsync<int>("__es6injected"), Is.EqualTo(42));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should work with a path and type=module"
            )
        ]
        public async Task ShouldWorkWithAPathAndTypeModule()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.AddScriptTagAsync(
                new AddTagOptions
                {
                    Path = Path.Combine(
                        Directory.GetCurrentDirectory(),
                        Path.Combine("Assets", "es6", "es6pathimport.js")
                    ),
                    Type = "module",
                }
            );
            await Page.WaitForFunctionAsync("() => window.__es6injected");
            Assert.That(await Page.EvaluateExpressionAsync<int>("__es6injected"), Is.EqualTo(42));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should work with a content and type=module"
            )
        ]
        public async Task ShouldWorkWithAContentAndTypeModule()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.AddScriptTagAsync(
                new AddTagOptions
                {
                    Content = "import num from '/es6/es6module.js'; window.__es6injected = num;",
                    Type = "module",
                }
            );
            await Page.WaitForFunctionAsync("() => window.__es6injected");
            Assert.That(await Page.EvaluateExpressionAsync<int>("__es6injected"), Is.EqualTo(42));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should throw an error if loading from url fail"
            )
        ]
        public async Task ShouldThrowAnErrorIfLoadingFromUrlFail()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(() =>
                Page.AddScriptTagAsync(new AddTagOptions { Url = "/nonexistfile.js" })
            );
            Assert.That(exception.Message, Does.Contain("Could not load script"));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.addScriptTag", "should work with a path")]
        public async Task ShouldWorkWithAPath()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var scriptHandle = await Page.AddScriptTagAsync(
                new AddTagOptions
                {
                    Path = Path.Combine(
                        Directory.GetCurrentDirectory(),
                        Path.Combine("Assets", "injectedfile.js")
                    ),
                }
            );
            Assert.That(scriptHandle, Is.Not.Null);
            Assert.That(await Page.EvaluateExpressionAsync<int>("__injected"), Is.EqualTo(42));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should include sourcemap when path is provided"
            )
        ]
        public async Task ShouldIncludeSourcemapWhenPathIsProvided()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.AddScriptTagAsync(
                new AddTagOptions
                {
                    Path = Path.Combine(
                        Directory.GetCurrentDirectory(),
                        Path.Combine("Assets", "injectedfile.js")
                    ),
                }
            );
            var result = await Page.EvaluateExpressionAsync<string>("__injectedError.stack");
            Assert.That(result, Does.Contain(Path.Combine("Assets", "injectedfile.js")));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.addScriptTag", "should work with content")]
        public async Task ShouldWorkWithContent()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var scriptHandle = await Page.AddScriptTagAsync(
                new AddTagOptions { Content = "window.__injected = 35;" }
            );
            Assert.That(scriptHandle, Is.Not.Null);
            Assert.That(await Page.EvaluateExpressionAsync<int>("__injected"), Is.EqualTo(35));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.addScriptTag", "should add id when provided")]
        public async Task ShouldAddIdWhenProvided()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.AddScriptTagAsync(
                new AddTagOptions { Content = "window.__injected = 1;", Id = "one" }
            );
            await Page.AddScriptTagAsync(
                new AddTagOptions { Url = "/injectedfile.js", Id = "two" }
            );

            Assert.That(await Page.QuerySelectorAsync("#one"), Is.Not.Null);
            Assert.That(await Page.QuerySelectorAsync("#two"), Is.Not.Null);
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should throw when added with content to the CSP page"
            )
        ]
        public async Task ShouldThrowWhenAddedWithContentToTheCSPPage()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/csp.html");
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(() =>
                Page.AddScriptTagAsync(new AddTagOptions { Content = "window.__injected = 35;" })
            );
            Assert.That(exception.Message, Does.Contain("Content Security Policy"));
            Assert.That(await Page.EvaluateExpressionAsync<int?>("window.__injected"), Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should throw for every JavaScript type on the CSP page"
            )
        ]
        public async Task ShouldThrowForEveryJavaScriptTypeOnTheCSPPage()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/csp.html");
            foreach (
                var type in new[]
                {
                    "application/javascript",
                    "text/ecmascript",
                    "TEXT/JavaScript",
                    "module",
                }
            )
            {
                var exception = Assert.ThrowsAsync<EvaluationFailedException>(() =>
                    Page.AddScriptTagAsync(
                        new AddTagOptions { Content = "window.__injected = 35;", Type = type }
                    )
                );
                Assert.That(exception.Message, Does.Contain("Content Security Policy"));
            }
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should work with a hash-allowed script on the CSP page"
            )
        ]
        public async Task ShouldWorkWithAHashAllowedScriptOnTheCSPPage()
        {
            const string content = "window.__injected = 42;";
            using var sha256 = SHA256.Create();
            var hash = Convert.ToBase64String(sha256.ComputeHash(Encoding.UTF8.GetBytes(content)));
            Server.SetCSP("/empty.html", $"script-src 'sha256-{hash}'");
            await Page.GoToAsync(TestConstants.EmptyPage);
            await using var scriptHandle = await Page.AddScriptTagAsync(
                new AddTagOptions { Content = content }
            );
            Assert.That(scriptHandle, Is.Not.Null);
            Assert.That(await Page.EvaluateExpressionAsync<int>("__injected"), Is.EqualTo(42));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should work on a page with a report-only CSP"
            )
        ]
        public async Task ShouldWorkOnAPageWithAReportOnlyCSP()
        {
            Server.SetRoute("/empty.html", context =>
            {
                context.Response.Headers["Content-Type"] = "text/html";
                context.Response.Headers["Content-Security-Policy-Report-Only"] =
                    "script-src 'self'";
                return Task.CompletedTask;
            });
            await Page.GoToAsync(TestConstants.EmptyPage);
            await using var scriptHandle = await Page.AddScriptTagAsync(
                new AddTagOptions { Content = "window.__injected = 42;" }
            );
            Assert.That(scriptHandle, Is.Not.Null);
            Assert.That(await Page.EvaluateExpressionAsync<int>("__injected"), Is.EqualTo(42));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should throw with both enforced and report-only CSP"
            )
        ]
        public async Task ShouldThrowWithBothEnforcedAndReportOnlyCSP()
        {
            Server.SetRoute("/empty.html", context =>
            {
                context.Response.Headers["Content-Type"] = "text/html";
                context.Response.Headers["Content-Security-Policy"] = "script-src 'self'";
                context.Response.Headers["Content-Security-Policy-Report-Only"] =
                    "script-src 'self'";
                return Task.CompletedTask;
            });
            await Page.GoToAsync(TestConstants.EmptyPage);
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(() =>
                Page.AddScriptTagAsync(new AddTagOptions { Content = "window.__injected = 42;" })
            );
            Assert.That(exception.Message, Does.Contain("Content Security Policy"));
            Assert.That(await Page.EvaluateExpressionAsync<int?>("window.__injected"), Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should remove the violation listener when the promise settles"
            )
        ]
        public async Task ShouldRemoveTheViolationListenerWhenThePromiseSettles()
        {
            var world = ((Frame)Page.MainFrame).IsolatedRealm;

            await Page.GoToAsync(TestConstants.EmptyPage);
            await world.EvaluateFunctionAsync(
                @"() => {
                    const add = EventTarget.prototype.addEventListener;
                    globalThis.__cspSignals = [];
                    EventTarget.prototype.addEventListener = function (type, listener, options) {
                        if (
                            type === 'securitypolicyviolation' &&
                            options &&
                            typeof options === 'object' &&
                            options.signal
                        ) {
                            globalThis.__cspSignals.push(options.signal);
                        }
                        return add.call(this, type, listener, options);
                    };
                }"
            );

            await Page.AddScriptTagAsync(new AddTagOptions { Content = "window.__injected = 42;" });
            var aborted = await world.EvaluateFunctionAsync<bool[]>(
                "() => globalThis.__cspSignals.map(signal => signal.aborted)"
            );
            Assert.That(aborted, Is.EqualTo(new[] { true }));
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should not throw when added with JSON content to the CSP page"
            )
        ]
        public async Task ShouldNotThrowWhenAddedWithJSONContentToTheCSPPage()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/csp.html");
            await using var scriptHandle = await Page.AddScriptTagAsync(
                new AddTagOptions { Content = "{\"injected\": 35}", Type = "application/json" }
            );
            Assert.That(
                await scriptHandle.EvaluateFunctionAsync<string>("script => script.textContent"),
                Is.EqualTo("{\"injected\": 35}")
            );
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addScriptTag",
                "should throw when added with URL to the CSP page"
            )
        ]
        public async Task ShouldThrowWhenAddedWithURLToTheCSPPage()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/csp.html");
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(() =>
                Page.AddScriptTagAsync(
                    new AddTagOptions { Url = TestConstants.CrossProcessUrl + "/injectedfile.js" }
                )
            );
            Assert.That(exception, Is.Not.Null);
        }
    }
}
