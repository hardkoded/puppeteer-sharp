using System.Linq;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.UtilTests;

public class GetEvaluationStackLinesTests
{
    // PuppeteerSharp has no PuppeteerURL, so upstream's pptr:evaluate frames are not part of this test.
    [
        Test,
        PuppeteerTest(
            "util.test",
            "util getEvaluationStackLines",
            "formats 0-based positions as 1-based ones in call order"
        )
    ]
    public void FormatsZeroBasedPositionsAsOneBasedOnesInCallOrder()
    {
        var lines = EvaluationStackHelper.GetEvaluationStackLines([
            CreateCallFrame("inner", "http://localhost/app.js"),
            CreateCallFrame(string.Empty, "http://localhost/app.js"),
            CreateCallFrame("poll", "pptr:internal"),
        ]);

        Assert.That(
            lines,
            Is.EqualTo(
                new[]
                {
                    "    at inner (http://localhost/app.js:1:7)",
                    "    at <anonymous> (http://localhost/app.js:1:7)",
                    "    at poll (pptr:internal:1:7)",
                }
            )
        );
    }

    [
        Test,
        PuppeteerTest(
            "util.test",
            "util getEvaluationStackLines",
            "keeps the innermost frames if there are more than the limit"
        )
    ]
    public void KeepsTheInnermostFramesIfThereAreMoreThanTheLimit()
    {
        var callFrames = Enumerable
            .Range(0, 15)
            .Select(index => CreateCallFrame($"f{index}", "http://localhost/app.js"));

        var lines = EvaluationStackHelper.GetEvaluationStackLines(callFrames).ToArray();

        Assert.That(lines, Has.Length.EqualTo(10));
        Assert.That(lines[0], Does.Contain("at f0 "));
    }

    [
        Test,
        PuppeteerTest(
            "util.test",
            "util getEvaluationStackLines",
            "returns no lines without call frames"
        )
    ]
    public void ReturnsNoLinesWithoutCallFrames() =>
        Assert.That(EvaluationStackHelper.GetEvaluationStackLines(null), Is.Empty);

    private static ConsoleMessageLocation CreateCallFrame(string functionName, string url) =>
        new()
        {
            FunctionName = functionName,
            URL = url,
            LineNumber = 0,
            ColumnNumber = 6,
        };
}
