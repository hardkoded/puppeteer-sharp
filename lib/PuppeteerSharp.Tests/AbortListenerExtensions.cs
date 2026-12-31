using System;
using System.Reflection;
using System.Threading;

namespace PuppeteerSharp.Tests;

internal static class AbortListenerExtensions
{
    private const BindingFlags _fieldFlags =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// .NET version of upstream's <c>getEventListeners(signal, 'abort')</c>: the number of
    /// callbacks registered on the token. .NET has no public API for it, so it reads the
    /// runtime's private list.
    /// </summary>
    /// <param name="source">The source of the token.</param>
    /// <returns>The number of registrations that were not disposed.</returns>
    internal static int GetAbortListenerCount(this CancellationTokenSource source)
    {
        var registrations = GetField(source, "_registrations");

        if (registrations == null)
        {
            return 0;
        }

        var count = 0;

        for (
            var node = GetField(registrations, "Callbacks");
            node != null;
            node = GetField(node, "Next")
        )
        {
            count++;
        }

        return count;
    }

    private static object GetField(object instance, string name) =>
        (
            instance.GetType().GetField(name, _fieldFlags)
            ?? throw new InvalidOperationException(
                $"{instance.GetType().Name}.{name} was not found. Did the runtime change?"
            )
        ).GetValue(instance);
}
