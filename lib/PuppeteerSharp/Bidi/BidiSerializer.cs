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

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
#if !CDP_ONLY

using WebDriverBiDi.Script;

namespace PuppeteerSharp.Bidi;

/// <summary>
/// Serializes .NET values into BiDi local values.
/// Maps to upstream's BidiSerializer in bidi/Serializer.ts.
/// </summary>
internal static class BidiSerializer
{
    public static LocalValue Serialize(object arg) => Serialize(arg, null);

    /// <summary>
    /// Serializes a value. <paramref name="resolved"/> maps deferred values
    /// (TaskCompletionSource, LazyArg) found inside collections to their results.
    /// </summary>
    /// <param name="arg">The value.</param>
    /// <param name="resolved">Already resolved deferred values, by reference.</param>
    /// <returns>The BiDi local value.</returns>
    public static LocalValue Serialize(object arg, IDictionary<object, object> resolved) =>
        Serialize(arg, [], resolved);

    private static LocalValue Serialize(
        object arg,
        List<object> seen,
        IDictionary<object, object> resolved
    )
    {
        while (arg != null && resolved != null && resolved.TryGetValue(arg, out var next))
        {
            arg = next;
        }

        switch (arg)
        {
            case null:
                return LocalValue.Null;
            case IJSHandle:
                throw new PuppeteerException(
                    "Unable to make function call. Are you passing a nested JSHandle?"
                );
            case BigInteger big:
                return LocalValue.BigInt(big);
            case decimal decimalValue:
                return LocalValue.Number(decimalValue);
            case double d:
                return SerializeNumber(d);
            case string stringValue:
                return LocalValue.String(stringValue);
            case int intValue:
                return LocalValue.Number(intValue);
            case bool boolValue:
                return LocalValue.Boolean(boolValue);
            case long longValue:
                return LocalValue.Number(longValue);
            case float floatValue:
                return LocalValue.Number(floatValue);
            case Regex regex:
                return SerializeRegex(regex);
            case IDictionary dictionary:
                return SerializeDictionary(dictionary, seen, resolved);
            case IEnumerable enumerable:
                return SerializeEnumerable(enumerable, seen, resolved);
        }

        if (arg.GetType().IsClass || IsAnonymousType(arg.GetType()))
        {
            return SerializePlainObject(arg, seen, resolved);
        }

        return LocalValue.Null;
    }

    private static LocalValue SerializeNumber(double d)
    {
        if (double.IsPositiveInfinity(d))
        {
            return LocalValue.Infinity;
        }

        if (double.IsNegativeInfinity(d))
        {
            return LocalValue.NegativeInfinity;
        }

        if (double.IsNaN(d))
        {
            return LocalValue.NaN;
        }

        return LocalValue.Number(d);
    }

    private static LocalValue SerializeRegex(Regex regex)
    {
        var flags = string.Empty;
        if (regex.Options.HasFlag(RegexOptions.IgnoreCase))
        {
            flags += "i";
        }

        if (regex.Options.HasFlag(RegexOptions.Multiline))
        {
            flags += "m";
        }

        if (regex.Options.HasFlag(RegexOptions.Singleline))
        {
            flags += "s";
        }

        return LocalValue.RegExp(regex.ToString(), flags.Length > 0 ? flags : null);
    }

    private static LocalValue SerializeDictionary(
        IDictionary dictionary,
        List<object> seen,
        IDictionary<object, object> resolved
    )
    {
        Enter(dictionary, seen);
        try
        {
            var dict = new Dictionary<string, LocalValue>();
            foreach (DictionaryEntry entry in dictionary)
            {
                var key = entry.Key?.ToString();
                if (key == null)
                {
                    continue;
                }

                dict[key] = Serialize(entry.Value, seen, resolved);
            }

            return LocalValue.Object(dict);
        }
        finally
        {
            Leave(seen);
        }
    }

    private static LocalValue SerializeEnumerable(
        IEnumerable enumerable,
        List<object> seen,
        IDictionary<object, object> resolved
    )
    {
        Enter(enumerable, seen);
        try
        {
            var list = new List<LocalValue>();
            foreach (var item in enumerable)
            {
                list.Add(Serialize(item, seen, resolved));
            }

            return LocalValue.Array(list);
        }
        finally
        {
            Leave(seen);
        }
    }

#if NET8_0_OR_GREATER
    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2075",
        Justification = "Plain objects and result types are user types. Like System.Text.Json, trimmed apps must keep the public members they pass."
    )]
#endif
    private static LocalValue SerializePlainObject(
        object arg,
        List<object> seen,
        IDictionary<object, object> resolved
    )
    {
        Enter(arg, seen);
        try
        {
            var dict = new Dictionary<string, LocalValue>();
            var properties = arg.GetType()
                .GetProperties(BindingFlags.Public | BindingFlags.Instance);

            foreach (var prop in properties)
            {
                dict[ToCamelCase(prop.Name)] = Serialize(prop.GetValue(arg), seen, resolved);
            }

            return LocalValue.Object(dict);
        }
        finally
        {
            Leave(seen);
        }
    }

    private static void Enter(object arg, List<object> seen)
    {
        foreach (var item in seen)
        {
            if (ReferenceEquals(item, arg))
            {
                throw new PuppeteerException("Recursive objects are not allowed.");
            }
        }

        seen.Add(arg);
    }

    // Only objects on the current path are recursive. Shared references are fine.
    private static void Leave(List<object> seen) => seen.RemoveAt(seen.Count - 1);

    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name) || char.IsLower(name[0]))
        {
            return name;
        }

        return char.ToLowerInvariant(name[0]) + name.Substring(1);
    }

    private static bool IsAnonymousType(Type type)
    {
        // Anonymous types in C# are generic, sealed, compiler generated and named "AnonymousType".
#if NET8_0_OR_GREATER
        var nameContainsAnonymousType = type.Name.Contains(
            "AnonymousType",
            StringComparison.Ordinal
        );
#else
        var nameContainsAnonymousType =
            type.Name.IndexOf("AnonymousType", StringComparison.Ordinal) >= 0;
#endif
        return type.IsGenericType
            && type.IsSealed
            && nameContainsAnonymousType
            && type.GetCustomAttributes(
                typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute),
                false
            ).Length > 0;
    }
}

#endif
