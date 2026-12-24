// * MIT License
//  *
//  * Copyright (c) Darío Kondratiuk
//  *
//  * Permission is hereby granted, free of charge, to any person obtaining a copy
//  * of this software and associated documentation files (the "Software"), to deal
//  * in the Software without restriction, including without limitation the rights
//  * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
//  * copies of the Software, and to permit persons to whom the Software is
//  * furnished to do so, subject to the following conditions:
//  *
//  * The above copyright notice and this permission notice shall be included in all
//  * copies or substantial portions of the Software.
//  *
//  * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
//  * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
//  * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
//  * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
//  * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
//  * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
//  * SOFTWARE.

#if !CDP_ONLY

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Bidi.Core;
using PuppeteerSharp.Helpers;
using WebDriverBiDi.Script;

namespace PuppeteerSharp.Bidi;

internal class BidiWorkerRealm : BidiRealm
{
    private readonly DedicatedWorkerRealm _realm;
    private readonly BidiWebWorker _worker;
    private readonly TaskQueue _puppeteerUtilQueue = new();
    private IJSHandle _puppeteerUtil;
    private int _puppeteerUtilVersion;

    private BidiWorkerRealm(DedicatedWorkerRealm realm, BidiWebWorker worker)
        : base(
            realm,
            worker.TimeoutSettings,
            worker.Frame.Client.LoggerFactory.CreateLogger<BidiRealm>()
        )
    {
        _realm = realm;
        _worker = worker;
    }

    internal override IEnvironment Environment => _worker;

    internal BidiWebWorker Worker => _worker;

    public static BidiWorkerRealm From(DedicatedWorkerRealm realm, BidiWebWorker worker)
    {
        var workerRealm = new BidiWorkerRealm(realm, worker);
        workerRealm.Initialize();
        return workerRealm;
    }

    public override async Task<IJSHandle> GetPuppeteerUtilAsync()
    {
        var scriptInjector = _realm.Session.ScriptInjector;

        await _puppeteerUtilQueue
            .Enqueue(async () =>
            {
                _puppeteerUtilVersion = await scriptInjector
                    .InjectAsync(
                        async (script) =>
                        {
                            var previous = _puppeteerUtil;
                            _puppeteerUtil = await EvaluateExpressionHandleAsync(script)
                                .ConfigureAwait(false);

                            if (previous != null)
                            {
                                await previous.DisposeAsync().ConfigureAwait(false);
                            }
                        },
                        _puppeteerUtil == null ? null : _puppeteerUtilVersion
                    )
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);

        return _puppeteerUtil;
    }

    protected override void Initialize()
    {
        base.Initialize();

        _realm.Destroyed += (sender, args) => Dispose();
        _realm.Updated += (sender, args) =>
        {
            _puppeteerUtil = null;
            TaskManager.RerunAll();
        };
        _realm.Log += OnLog;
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

    private static ConsoleMessageLocation GetStackTraceLocation(StackTrace stackTrace)
    {
        if (stackTrace?.CallFrames?.Count > 0)
        {
            var callFrame = stackTrace.CallFrames[0];
            return new ConsoleMessageLocation
            {
                URL = callFrame.Url,
                LineNumber = (int)callFrame.LineNumber,
                ColumnNumber = (int)callFrame.ColumnNumber,
                FunctionName = callFrame.FunctionName,
            };
        }

        return null;
    }

    private static IList<ConsoleMessageLocation> GetStackTrace(StackTrace stackTrace)
    {
        if (stackTrace?.CallFrames?.Count > 0)
        {
            return stackTrace
                .CallFrames.Select(callFrame => new ConsoleMessageLocation
                {
                    URL = callFrame.Url,
                    LineNumber = (int)callFrame.LineNumber,
                    ColumnNumber = (int)callFrame.ColumnNumber,
                    FunctionName = callFrame.FunctionName,
                })
                .ToList();
        }

        return [];
    }

    private void OnLog(object sender, WebDriverBiDi.Log.EntryAddedEventArgs args)
    {
        var page = (BidiPage)_worker.Frame.Page;
        if (args.Type == "javascript")
        {
            var exception = new RemoteExceptionEventArgs(
                BidiRemoteException.Create(args.Text, args.StackTrace)
            );
            _worker.OnExceptionThrown(exception);

            // Match CDP: exceptions in dedicated workers are also reported on the page that owns the worker.
            page.OnPageError(BidiRemoteException.CreatePageError(args.Text, args.StackTrace));
            page.OnExceptionThrown(exception);
            return;
        }

        if (args.Type != "console")
        {
            return;
        }

        var context = (BrowserContext)page.BrowserContext;
        if (
            !_worker.HasConsoleListeners
            && !page.HasConsoleListeners
            && !context.HasConsoleListeners
            && !context.Browser.HasConsoleListeners
        )
        {
            return;
        }

        var handleArgs = args.Arguments?.Select(arg => (IJSHandle)CreateHandle(arg)).ToArray()
            ?? [];

        var logEntryText = args.Text;
        var text = string.Join(
                " ",
                handleArgs.Select(arg =>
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

                    if (
                        arg is BidiJSHandle { RemoteValue.Type: RemoteValueType.Error }
                        && !string.IsNullOrEmpty(logEntryText)
                    )
                    {
                        return (object)logEntryText.Split('\n')[0];
                    }

                    return arg.ToString();
                })
            )
            .Trim();

        var location = GetStackTraceLocation(args.StackTrace);
        var stackTrace = GetStackTrace(args.StackTrace);
        var consoleMessage = new ConsoleMessage(
            ConvertConsoleMessageLevel(args.Method),
            text,
            handleArgs,
            location,
            stackTrace,
            worker: _worker
        );
        var consoleEventArgs = new ConsoleEventArgs(consoleMessage);
        _worker.OnConsole(consoleEventArgs);
        page.OnConsole(consoleEventArgs);
    }
}

#endif
