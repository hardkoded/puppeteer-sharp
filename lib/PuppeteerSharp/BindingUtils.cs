using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp
{
    internal static class BindingUtils
    {
        internal const string CdpBindingPrefix = "puppeteer_";

        internal static string PageBindingInitString(string type, string name) =>
            EvaluationString(
                @"function addPageBinding(type, name, prefix) {
                    // Depending on the frame loading state either Runtime.evaluate or
                    // Page.addScriptToEvaluateOnNewDocument might succeed. Let's check that we
                    // don't re-wrap Puppeteer's binding.
                    if (globalThis[name]) {
                      return;
                    }

                    // We replace the CDP binding with a Puppeteer binding.
                    Object.assign(globalThis, {
                    [name](...args) {
                      // This is the Puppeteer binding.
                      // Needs to be the same as CdpBindingPrefix.
                      const callPuppeteer = globalThis[prefix + name];
                      callPuppeteer.args ??= new Map();
                      callPuppeteer.callbacks ??= new Map();

                      const seq = (callPuppeteer.lastSeq ?? 0) + 1;
                      callPuppeteer.lastSeq = seq;
                      callPuppeteer.args.set(seq, args);

                      callPuppeteer(
                        JSON.stringify({
                            type,
                            name,
                            seq,
                            args,
                            isTrivial: !args.some(value => {
                            return value instanceof Node;
                            }),
                        })
                      );

                      return new Promise((resolve, reject) => {
                        callPuppeteer.callbacks.set(seq, {
                          resolve(value) {
                            callPuppeteer.args.delete(seq);
                            resolve(value);
                          },
                          reject(value) {
                            callPuppeteer.args.delete(seq);
                            reject(value);
                          },
                        });
                      });
                    },
                  });
                }",
                type,
                name,
                CdpBindingPrefix
            );

        internal static string EvaluationString(string fun, params object[] args)
        {
            return $"({fun})({string.Join(",", args.Select(SerializeArgument))})";

            static string SerializeArgument(object arg)
            {
                switch (arg)
                {
                    case null:
                        return "undefined";

                    // JSON turns these into null or 0, or can't represent them. Write them as literals.
                    case double d:
                        return SerializeNumber(d);
                    case float f when float.IsNaN(f) || float.IsInfinity(f) || f == 0:
                        return SerializeNumber(f);
                    case BigInteger bigInteger:
                        return $"{bigInteger.ToString(CultureInfo.InvariantCulture)}n";
                    default:
                        return JsonHelper.Serialize(
                            arg,
                            JsonHelper.DefaultJsonSerializerSettings.Value
                        );
                }
            }

            static string SerializeNumber(double value)
            {
                if (value == 0 && BitConverter.DoubleToInt64Bits(value) < 0)
                {
                    return "-0";
                }

                if (double.IsNaN(value))
                {
                    return "NaN";
                }

                if (double.IsInfinity(value))
                {
                    return value > 0 ? "Infinity" : "-Infinity";
                }

                return JsonHelper.Serialize(value, JsonHelper.DefaultJsonSerializerSettings.Value);
            }
        }

        internal static async Task ExecuteBindingAsync(
            ExecutionContext context,
            BindingCalledResponse e,
            ConcurrentDictionary<string, Binding> pageBindings
        )
        {
            var binding = pageBindings[e.BindingPayload.Name];
            var methodParams = binding
                .Function.Method.GetParameters()
                .Select(parameter => parameter.ParameterType)
                .ToArray();

            var args = e
                .BindingPayload.Args.Select((token, i) => token.ToObject(methodParams[i]))
                .Cast<object>()
                .ToArray();

            await binding
                .RunAsync(context, e.BindingPayload.Seq, args, e.BindingPayload.IsTrivial)
                .ConfigureAwait(false);
        }

#if NET8_0_OR_GREATER
        [DynamicDependency("Result", typeof(Task<>))]
        [UnconditionalSuppressMessage(
            "Trimming",
            "IL2075",
            Justification = "The result of an awaited Task<T> is read through Task<T>.Result, which is kept by DynamicDependency."
        )]
#endif
        internal static async Task<object> ExecuteBindingAsync(Delegate binding, object[] rawArgs)
        {
            const string taskResultPropertyName = "Result";
            object result;
            var methodParams = binding
                .Method.GetParameters()
                .Select(parameter => parameter.ParameterType)
                .ToArray();

            var args = rawArgs
                .Select(
                    (arg, i) => arg is JsonElement token ? token.ToObject(methodParams[i]) : arg
                )
                .ToArray();

            result = binding.DynamicInvoke(args);
            if (result is Task taskResult)
            {
                await taskResult.ConfigureAwait(false);

                if (taskResult.GetType().IsGenericType)
                {
                    // the task is already awaited and therefore the call to property Result will not deadlock
                    result = taskResult
                        .GetType()
                        .GetProperty(taskResultPropertyName)
                        .GetValue(taskResult);
                }
            }

            return result;
        }
    }
}
