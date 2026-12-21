using System;
using System.Threading;
using System.Threading.Tasks;

namespace PuppeteerSharp.Locators
{
    /// <summary>
    /// A locator that filters elements using a handle-based predicate function.
    /// </summary>
    internal class HandleFilteredLocator : DelegatedLocator
    {
        private readonly Func<IJSHandle, Task<bool>> _predicate;

        internal HandleFilteredLocator(Locator source, Func<IJSHandle, Task<bool>> predicate)
            : base(source)
        {
            _predicate = predicate;
        }

        internal override Locator CloneCore()
        {
            return new HandleFilteredLocator(Delegate.Clone(), _predicate).CopyOptions(this);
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
                var matches = await _predicate(handle).ConfigureAwait(false);

                if (!matches)
                {
                    throw new PuppeteerException("HandleFilteredLocator: predicate did not match.");
                }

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
