using System;
using System.Diagnostics;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.UtilTests;

public class WithSourcePuppeteerUrlIfNoneTests
{
    [
        Test,
        PuppeteerTest(
            "util.test",
            "util withSourcePuppeteerURLIfNone",
            "does not throw when the caller frame is not available"
        )
    ]
    public void DoesNotThrowWhenTheCallerFrameIsNotAvailable()
    {
        var script = "() => 1";

        // An exception that was never thrown has no frames.
        using var sourceUrl = PuppeteerUrl.WithSourcePuppeteerUrlIfNone(
            script,
            "evaluate",
            new StackTrace(new Exception())
        );

        Assert.That(PuppeteerUrl.GetSourcePuppeteerUrlIfAvailable(script), Is.Null);
    }
}
