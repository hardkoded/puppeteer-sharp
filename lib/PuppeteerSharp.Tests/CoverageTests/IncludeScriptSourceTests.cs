using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;
using PuppeteerSharp.PageCoverage;

namespace PuppeteerSharp.Tests.CoverageTests
{
    public class IncludeScriptSourceTests : PuppeteerPageBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "coverage.spec",
                "Coverage specs JSCoverage includeScriptSource",
                "should include script sources by default"
            )
        ]
        public async Task ShouldIncludeScriptSourcesByDefault()
        {
            await Page.Coverage.StartJSCoverageAsync();
            await Page.GoToAsync(
                TestConstants.ServerUrl + "/jscoverage/simple.html",
                WaitUntilNavigation.Load
            );
            var coverage = await Page.Coverage.StopJSCoverageAsync();
            Assert.That(coverage, Has.Exactly(1).Items);
            Assert.That(coverage[0].Text, Does.Contain("function foo()"));
        }

        [
            Test,
            PuppeteerTest(
                "coverage.spec",
                "Coverage specs JSCoverage includeScriptSource",
                "should not retrieve script sources when disabled"
            )
        ]
        public async Task ShouldNotRetrieveScriptSourcesWhenDisabled()
        {
            await Page.Coverage.StartJSCoverageAsync(
                new CoverageStartOptions
                {
                    IncludeScriptSource = false,
                    IncludeRawScriptCoverage = true,
                }
            );
            await Page.GoToAsync(
                TestConstants.ServerUrl + "/jscoverage/simple.html",
                WaitUntilNavigation.Load
            );
            var coverage = await Page.Coverage.StopJSCoverageAsync();
            Assert.That(coverage, Has.Exactly(1).Items);
            Assert.That(coverage[0].Url, Does.Contain("/jscoverage/simple.html"));
            Assert.That(coverage[0].Text, Is.EqualTo(string.Empty));
            Assert.That(
                coverage[0].Ranges,
                Is.EqualTo(
                    new[]
                    {
                        new CoverageEntryRange { Start = 0, End = 17 },
                        new CoverageEntryRange { Start = 35, End = 61 },
                    }
                )
            );
            Assert.That(coverage[0].RawScriptCoverage, Is.Not.Null);
        }
    }
}
