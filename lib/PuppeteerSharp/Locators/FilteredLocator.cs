using System;
using System.Threading;
using System.Threading.Tasks;

namespace PuppeteerSharp.Locators
{
    /// <summary>
    /// A locator that filters elements based on a JavaScript predicate.
    /// The predicate is evaluated in the page context. If the predicate does not
    /// match, the locator will retry until it matches or the timeout is reached.
    /// </summary>
    internal class FilteredLocator : DelegatedLocator
    {
        private readonly string _predicate;
        private readonly object[] _args;

        internal FilteredLocator(Locator @base, string predicate, object[] args)
            : base(@base)
        {
            _predicate = predicate;
            _args = args;
        }

        internal override Locator CloneCore()
        {
            return new FilteredLocator(Delegate.Clone(), _predicate, _args).CopyOptions(this);
        }

        internal override async Task<IJSHandle> WaitHandleCoreAsync(
            LocatorActionOptions options,
            CancellationToken cancellationToken
        )
        {
            var handle = await Delegate
                .WaitHandleCoreAsync(options, cancellationToken)
                .ConfigureAwait(false);

            var handled = false;
            try
            {
                if (handle is not IElementHandle elementHandle)
                {
                    // Upstream coerces the predicate result with Boolean(...).
                    var result = await handle
                        .EvaluateFunctionAsync<bool>(
                            $"async (...args) => Boolean(await ({_predicate})(...args))",
                            _args
                        )
                        .ConfigureAwait(false);
                    if (!result)
                    {
                        throw new PuppeteerException("FilteredLocator: predicate did not match.");
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    handled = true;
                    return handle;
                }

                await elementHandle
                    .Frame.WaitForFunctionAsync(
                        _predicate,
                        new WaitForFunctionOptions { Timeout = Timeout },
                        [handle, .. _args]
                    )
                    .ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();
                handled = true;
                return handle;
            }
            finally
            {
                if (!handled)
                {
                    await DisposeQuietlyAsync(handle).ConfigureAwait(false);
                }
            }
        }

        private static async Task DisposeQuietlyAsync(IJSHandle handle)
        {
            try
            {
                await handle.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Mirrors upstream's `handle.dispose().catch(log)`: do not mask the original error.
            }
        }
    }
}
