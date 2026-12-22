using System;
using System.Threading;
using System.Threading.Tasks;

namespace PuppeteerSharp.Locators
{
    /// <summary>
    /// A locator that maps the located element using a handle-based mapper function.
    /// </summary>
    internal class HandleMappedLocator : DelegatedLocator
    {
        private readonly Func<IJSHandle, Task<IJSHandle>> _mapper;

        internal HandleMappedLocator(Locator source, Func<IJSHandle, Task<IJSHandle>> mapper)
            : base(source)
        {
            _mapper = mapper;
        }

        internal override Locator CloneCore()
        {
            return new HandleMappedLocator(Delegate.Clone(), _mapper).CopyOptions(this);
        }

        internal override async Task<IJSHandle> WaitHandleCoreAsync(
            LocatorActionOptions options,
            CancellationToken cancellationToken
        )
        {
            var handle = await Delegate
                .WaitHandleCoreAsync(options, cancellationToken)
                .ConfigureAwait(false);

            IJSHandle result = null;

            try
            {
                result = await _mapper(handle).ConfigureAwait(false);
                return result;
            }
            finally
            {
                // A mapper may hand back its input, which must then stay alive.
                if (!ReferenceEquals(result, handle) && !IsCallerHandle(handle))
                {
                    await handle.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }
}
