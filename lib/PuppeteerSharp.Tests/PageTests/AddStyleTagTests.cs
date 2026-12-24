using System;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.PageTests
{
    public class AddStyleTagTests : PuppeteerPageBaseTest
    {
        public AddStyleTagTests()
            : base() { }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addStyleTag",
                "should throw an error if no options are provided"
            )
        ]
        public void ShouldThrowAnErrorIfNoOptionsAreProvided()
        {
            var exception = Assert.ThrowsAsync<ArgumentException>(() =>
                Page.AddStyleTagAsync(new AddTagOptions())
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
                Page.AddStyleTagAsync(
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

        [Test, PuppeteerTest("page.spec", "Page Page.addStyleTag", "should work with a url")]
        public async Task ShouldWorkWithAUrl()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var styleHandle = await Page.AddStyleTagAsync(
                new AddTagOptions { Url = "/injectedstyle.css" }
            );
            Assert.That(styleHandle, Is.Not.Null);
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "window.getComputedStyle(document.querySelector('body')).getPropertyValue('background-color')"
                ),
                Is.EqualTo("rgb(255, 0, 0)")
            );
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addStyleTag",
                "should throw an error if loading from url fail"
            )
        ]
        public async Task ShouldThrowAnErrorIfLoadingFromUrlFail()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(() =>
                Page.AddStyleTagAsync(new AddTagOptions { Url = "/nonexistfile.js" })
            );
            Assert.That(exception.Message, Does.Contain("Could not load style"));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.addStyleTag", "should work with a path")]
        public async Task ShouldWorkWithAPath()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var styleHandle = await Page.AddStyleTagAsync(
                new AddTagOptions { Path = "Assets/injectedstyle.css" }
            );
            Assert.That(styleHandle, Is.Not.Null);
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "window.getComputedStyle(document.querySelector('body')).getPropertyValue('background-color')"
                ),
                Is.EqualTo("rgb(255, 0, 0)")
            );
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addStyleTag",
                "should work with a path when the options are reused"
            )
        ]
        public async Task ShouldWorkWithAPathWhenTheOptionsAreReused()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var options = new AddTagOptions { Path = "Assets/injectedstyle.css" };
            await Page.AddStyleTagAsync(options);
            var styleHandle = await Page.AddStyleTagAsync(options);
            Assert.That(styleHandle, Is.Not.Null);
            Assert.That(options.Content, Is.Null);
            Assert.That(options.Url, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addStyleTag",
                "should include sourcemap when path is provided"
            )
        ]
        public async Task ShouldIncludeSourcemapWhenPathIsProvided()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.AddStyleTagAsync(
                new AddTagOptions
                {
                    Path = Path.Combine(
                        Directory.GetCurrentDirectory(),
                        Path.Combine("Assets", "injectedstyle.css")
                    ),
                }
            );
            var styleHandle = await Page.QuerySelectorAsync("style");
            var styleContent = await Page.EvaluateFunctionAsync<string>(
                "style => style.innerHTML",
                styleHandle
            );
            Assert.That(styleContent, Does.Contain(Path.Combine("Assets", "injectedstyle.css")));
        }

        [Test, PuppeteerTest("page.spec", "Page Page.addStyleTag", "should work with content")]
        public async Task ShouldWorkWithContent()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            var styleHandle = await Page.AddStyleTagAsync(
                new AddTagOptions { Content = "body { background-color: green; }" }
            );
            Assert.That(styleHandle, Is.Not.Null);
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "window.getComputedStyle(document.querySelector('body')).getPropertyValue('background-color')"
                ),
                Is.EqualTo("rgb(0, 128, 0)")
            );
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addStyleTag",
                "should throw when added with content to the CSP page"
            )
        ]
        public async Task ShouldThrowWhenAddedWithContentToTheCSPPage()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/csp.html");
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(() =>
                Page.AddStyleTagAsync(
                    new AddTagOptions { Content = "body { background-color: green; }" }
                )
            );
            Assert.That(exception, Is.Not.Null);
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page Page.addStyleTag",
                "should throw when added with URL to the CSP page"
            )
        ]
        public async Task ShouldThrowWhenAddedWithURLToTheCSPPage()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/csp.html");
            var exception = Assert.ThrowsAsync<EvaluationFailedException>(() =>
                Page.AddStyleTagAsync(
                    new AddTagOptions { Url = TestConstants.CrossProcessUrl + "/injectedstyle.css" }
                )
            );
            Assert.That(exception, Is.Not.Null);
        }
    }
}
