#if !CDP_ONLY

using System.Collections.Generic;
using System.Linq;
using WebDriverBiDi.Script;

namespace PuppeteerSharp.Bidi;

internal static class BidiUtil
{
    public static ConsoleMessage GetConsoleMessage(
        WebDriverBiDi.Log.ConsoleEntryAddedEventArgs entry,
        IList<IJSHandle> args,
        IFrame frame = null,
        WebWorker worker = null
    )
    {
        var text = string.Join(
            " ",
            args.Select(arg =>
            {
                if (arg is BidiJSHandle { IsPrimitiveValue: true } jsHandle)
                {
                    return BidiDeserializer.Deserialize(jsHandle.RemoteValue)
                        ?? (
                            jsHandle.RemoteValue.Type == RemoteValueType.Undefined
                                ? "undefined"
                                : "null"
                        );
                }

                return (object)arg.ToString();
            })
        );

        return new ConsoleMessage(
            ConvertConsoleMessageLevel(entry.Method),
            text,
            args,
            GetStackTraceLocation(entry.StackTrace),
            GetStackTraceLocations(entry.StackTrace),
            frame: frame,
            worker: worker
        );
    }

    private static ConsoleType ConvertConsoleMessageLevel(string method) =>
        method switch
        {
            "group" => ConsoleType.StartGroup,
            "groupCollapsed" => ConsoleType.StartGroupCollapsed,
            "groupEnd" => ConsoleType.EndGroup,
            "log" => ConsoleType.Log,
            "debug" => ConsoleType.Debug,
            "info" => ConsoleType.Info,
            "error" => ConsoleType.Error,
            "warn" => ConsoleType.Warning,
            "dir" => ConsoleType.Dir,
            "dirxml" => ConsoleType.Dirxml,
            "table" => ConsoleType.Table,
            "trace" => ConsoleType.Trace,
            "clear" => ConsoleType.Clear,
            "assert" => ConsoleType.Assert,
            "profile" => ConsoleType.Profile,
            "profileEnd" => ConsoleType.ProfileEnd,
            "count" => ConsoleType.Count,
            "timeEnd" => ConsoleType.TimeEnd,
            "verbose" => ConsoleType.Verbose,
            "timeStamp" => ConsoleType.Timestamp,
            _ => ConsoleType.Log,
        };

    private static ConsoleMessageLocation GetStackTraceLocation(StackTrace stackTrace) =>
        GetStackTraceLocations(stackTrace).FirstOrDefault();

    private static List<ConsoleMessageLocation> GetStackTraceLocations(StackTrace stackTrace) =>
        stackTrace
            ?.CallFrames?.Select(callFrame => new ConsoleMessageLocation
            {
                URL = callFrame.Url,
                LineNumber = (int)callFrame.LineNumber,
                ColumnNumber = (int)callFrame.ColumnNumber,
                FunctionName = callFrame.FunctionName,
            })
            .ToList()
        ?? [];
}

#endif
