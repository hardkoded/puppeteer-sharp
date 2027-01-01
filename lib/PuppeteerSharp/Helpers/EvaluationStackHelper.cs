using System.Collections.Generic;
using System.Linq;

namespace PuppeteerSharp.Helpers;

internal static class EvaluationStackHelper
{
    // Node's default Error.stackTraceLimit, which upstream uses.
    private const int StackTraceLimit = 10;

    /// <summary>
    /// Formats the call frames of an error thrown during an evaluation as stack lines, innermost call first.
    /// </summary>
    /// <param name="callFrames">Call frames with 0-based positions, innermost first.</param>
    /// <returns>The stack lines.</returns>
    internal static IEnumerable<string> GetEvaluationStackLines(
        IEnumerable<ConsoleMessageLocation> callFrames
    ) =>
        (callFrames ?? [])
            .Take(StackTraceLimit)
            .Select(frame =>
            {
                // The protocols report 0-based positions.
                var position = $"{frame.LineNumber + 1}:{frame.ColumnNumber + 1}";

                if (PuppeteerUrl.IsPuppeteerUrl(frame.URL) && frame.URL != PuppeteerUrl.InternalUrl)
                {
                    var url = PuppeteerUrl.Parse(frame.URL);
                    var name = string.IsNullOrEmpty(frame.FunctionName)
                        ? url.FunctionName
                        : frame.FunctionName;

                    return $"    at {name} ({url.FunctionName} at {url.SiteString}, <anonymous>:{position})";
                }

                var functionName = string.IsNullOrEmpty(frame.FunctionName)
                    ? "<anonymous>"
                    : frame.FunctionName;

                return $"    at {functionName} ({frame.URL}:{position})";
            });
}
