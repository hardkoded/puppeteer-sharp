using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PuppeteerSharp.Locators
{
    internal class RaceLocator : Locator
    {
        private readonly IReadOnlyList<Locator> _locators;

        internal RaceLocator(IReadOnlyList<Locator> locators)
        {
            _locators = locators;
            if (locators.Count > 0)
            {
                Timeout = locators.Any(locator => locator.Timeout == 0)
                    ? 0
                    : locators.Max(locator => locator.Timeout);
            }
        }

        internal override Locator CloneCore()
        {
            return new RaceLocator(
                _locators.Select(locator => locator.Clone()).ToArray()
            ).CopyOptions(this);
        }

        internal override async Task<IJSHandle> WaitHandleCoreAsync(
            LocatorActionOptions options,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();

            var tcs = new TaskCompletionSource<IJSHandle>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            var remaining = _locators.Count;
            Exception lastException = null;

            using var reg = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));

            var tasks = _locators
                .Select(locator =>
                    Task.Run(async () =>
                    {
                        try
                        {
                            var handle = await locator
                                .WaitHandleCoreAsync(options, cancellationToken)
                                .ConfigureAwait(false);
                            // Two branches can return the same handle object, which must then
                            // stay alive for the caller.
                            if (
                                !tcs.TrySetResult(handle)
                                && !(
                                    tcs.Task.Status == TaskStatus.RanToCompletion
                                    && ReferenceEquals(tcs.Task.Result, handle)
                                )
                            )
                            {
                                // Another locator won; dispose this handle.
                                await DisposeIfOwnedAsync(handle).ConfigureAwait(false);
                            }
                        }
                        catch (Exception ex)
                        {
                            lastException = ex;
                            if (Interlocked.Decrement(ref remaining) == 0)
                            {
                                tcs.TrySetException(lastException);
                            }
                        }
                    })
                )
                .ToArray();

            return await tcs.Task.ConfigureAwait(false);
        }
    }
}
