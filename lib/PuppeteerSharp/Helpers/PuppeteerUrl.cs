using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace PuppeteerSharp.Helpers;

/// <summary>
/// Upstream's <c>PuppeteerURL</c>: the <c>sourceURL</c> of an evaluation script, which holds the
/// method that was called and its call site.
/// </summary>
internal sealed class PuppeteerUrl
{
    public const string InternalUrl = "pptr:internal";

    private const string Scheme = "pptr:";

    // Upstream attaches the URL to the function object. A .NET script is a string, so the URL
    // travels with the async flow and only applies to the script it was created for.
    private static readonly AsyncLocal<Source> _source = new();

    private PuppeteerUrl(string functionName, string siteString)
    {
        FunctionName = functionName;
        SiteString = siteString;
    }

    public string FunctionName { get; }

    public string SiteString { get; }

    public static PuppeteerUrl FromCallSite(string functionName, string siteString) =>
        new(functionName, siteString);

    public static PuppeteerUrl Parse(string url)
    {
        var parts = url.Substring(Scheme.Length).Split(';');
        return new PuppeteerUrl(
            parts[0],
            parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty
        );
    }

    public static bool IsPuppeteerUrl(string url) =>
        url?.StartsWith(Scheme, StringComparison.Ordinal) == true;

    /// <summary>
    /// Upstream's <c>withSourcePuppeteerURLIfNone</c>. Public evaluation methods call it before
    /// their first <c>await</c>, while their caller is still on the stack. Nothing is recorded if
    /// the script already has a URL, if the caller is PuppeteerSharp itself or if
    /// <see cref="ExecutionContext.EvaluationScriptUrl"/> was changed.
    /// </summary>
    /// <param name="script">The script to evaluate.</param>
    /// <param name="functionName">The public method that was called.</param>
    /// <param name="stackTrace">The stack to find the caller in, instead of the current one.</param>
    /// <returns>A scope that ends when disposed.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Scope WithSourcePuppeteerUrlIfNone(
        string script,
        [CallerMemberName] string functionName = null,
        StackTrace stackTrace = null
    )
    {
        if (
            !ExecutionContext.IsDefaultEvaluationScriptUrl
            || GetSourcePuppeteerUrlIfAvailable(script) != null
        )
        {
            return default;
        }

        // File and line are only resolved for the caller's frame, because that is the slow part.
        stackTrace ??= new StackTrace(1, false);
        var index = FindCallerFrame(stackTrace, out var type, out var member);

        if (index < 0)
        {
            return default;
        }

        var frame = new StackFrame(index + 1, true);
        var fileName = frame.GetFileName();
        var siteString =
            fileName == null
                ? $"{type}.{member}"
                : $"{type}.{member} ({fileName}:{frame.GetFileLineNumber()}:{frame.GetFileColumnNumber()})";

        var previous = _source.Value;
        _source.Value = new Source(script, FromCallSite(functionName, siteString));
        return new Scope(previous);
    }

    public static PuppeteerUrl GetSourcePuppeteerUrlIfAvailable(string script) =>
        _source.Value is { } source && ReferenceEquals(source.Script, script) ? source.Url : null;

    public override string ToString() =>
        $"{Scheme}{FunctionName};{Uri.EscapeDataString(SiteString)}";

    // Gets the index of the frame that called the public evaluation method, or -1.
    private static int FindCallerFrame(StackTrace stackTrace, out string type, out string member)
    {
        type = null;
        member = null;

        for (var index = 0; index < stackTrace.FrameCount; index++)
        {
            var frame = stackTrace.GetFrame(index);
#if NET
            var method = DiagnosticMethodInfo.Create(frame);
            var typeName = method?.DeclaringTypeName;
            var assemblyName = method?.DeclaringAssemblyName;
            var isLibrary =
                assemblyName?.StartsWith("PuppeteerSharp,", StringComparison.Ordinal) == true;
#else
            var method = frame.GetMethod();
            var typeName = method?.DeclaringType?.FullName;
            var isLibrary = method?.DeclaringType?.Assembly == typeof(PuppeteerUrl).Assembly;
#endif

            // The frames that start an async method are between it and its caller.
            if (
                typeName == null
                || typeName.StartsWith("System.Runtime.CompilerServices.", StringComparison.Ordinal)
            )
            {
                continue;
            }

            var (callerType, callerMember) = Demangle(typeName, method.Name);

            if (isLibrary)
            {
                // Only the public evaluation methods can be between this one and the user.
                if (callerMember.Contains("Evaluate"))
                {
                    continue;
                }

                return -1;
            }

            type = callerType;
            member = callerMember;
            return index;
        }

        return -1;
    }

    // Gets the names written in the source code for a lambda, a local function or a state machine.
    private static (string Type, string Member) Demangle(string typeName, string methodName)
    {
        var type = typeName;
        var member = methodName;
        var generatedType = typeName.IndexOf("+<", StringComparison.Ordinal);

        if (generatedType >= 0)
        {
            type = typeName.Substring(0, generatedType);
        }

        // "<Method>b__0", "<Method>g__Local|0_0" or a state machine type such as "<Method>d__1".
        var generatedName =
            methodName.StartsWith("<", StringComparison.Ordinal) ? methodName
            : generatedType >= 0 ? typeName.Substring(generatedType + 1)
            : null;

        if (generatedName != null)
        {
            var start = generatedName.LastIndexOf('<') + 1;
            var end = generatedName.IndexOf('>', start);

            if (end > start)
            {
                member = generatedName.Substring(start, end - start);
            }
        }

        return (type.Replace('+', '.'), member);
    }

    internal readonly struct Scope : IDisposable
    {
        private readonly Source _previous;
        private readonly bool _restore;

        internal Scope(Source previous)
        {
            _previous = previous;
            _restore = true;
        }

        public void Dispose()
        {
            if (_restore)
            {
                _source.Value = _previous;
            }
        }
    }

    internal sealed class Source(string script, PuppeteerUrl url)
    {
        public string Script { get; } = script;

        public PuppeteerUrl Url { get; } = url;
    }
}
