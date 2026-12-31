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
                var functionName = string.IsNullOrEmpty(frame.FunctionName)
                    ? "<anonymous>"
                    : frame.FunctionName;

                // The protocols report 0-based positions.
                return $"    at {functionName} ({frame.URL}:{frame.LineNumber + 1}:{frame.ColumnNumber + 1})";
            });
}
