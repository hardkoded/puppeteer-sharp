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
                    var result = await handle
                        .EvaluateFunctionAsync<bool>(_predicate, _args)
                        .ConfigureAwait(false);
                    if (!result)
                    {
                        throw new PuppeteerException("FilteredLocator: predicate did not match.");
                    }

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

                handled = true;
                return handle;
            }
            finally
            {
                if (!handled)
                {
                    await handle.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }
}
