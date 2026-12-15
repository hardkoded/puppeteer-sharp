using System;
using System.Threading.Tasks;
using PuppeteerSharp.Helpers;

namespace PuppeteerSharp.Cdp
{
    /// <summary>
    /// Page target.
    /// </summary>
    public class CdpPageTarget : CdpTarget
    {
        private readonly object _pageLock = new();
        private readonly ViewPortOptions _defaultViewport;

        internal CdpPageTarget(
            TargetInfo targetInfo,
            CDPSession session,
            BrowserContext context,
            ITargetManager targetManager,
            Func<bool, Task<CDPSession>> sessionFactory,
            ViewPortOptions defaultViewport,
            CdpTarget parentTarget = null
        )
            : base(
                targetInfo,
                (CdpCDPSession)session,
                (CdpBrowserContext)context,
                targetManager,
                sessionFactory,
                parentTarget
            )
        {
            _defaultViewport = defaultViewport;
            PageTask = null;
        }

        internal Task<Page> PageTask { get; set; }

        /// <inheritdoc/>
        public override async Task<IPage> AsPageAsync()
        {
            if (Subtype == "prerender")
            {
                throw new PuppeteerException("Cannot create a page for a prerender target.");
            }

            AdoptExistingPage();
            if (PageTask != null)
            {
                var page = await PageTask.ConfigureAwait(false);
                if (page != null)
                {
                    return page;
                }
            }

            return await base.AsPageAsync().ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public override async Task<IPage> PageAsync()
        {
            if (Subtype == "prerender")
            {
                return null;
            }

            // Assigned synchronously under a lock, so concurrent calls share one page.
            Task<Page> pageTask;
            lock (_pageLock)
            {
                AdoptExistingPage();
                PageTask ??= CreatePageAsync();
                pageTask = PageTask;
            }

            return await pageTask.ConfigureAwait(false);
        }

        internal override void AdoptExistingPage()
        {
            if (PageTask != null)
            {
                return;
            }

            var page = FindExistingPage();
            if (page != null)
            {
                PageTask = page.ReadyTaskWrapper.Task;
            }
        }

        internal override void Initialize()
        {
            _ = InitializedTaskWrapper.Task.ContinueWith(
                async initializedTask =>
                {
                    var success = initializedTask.Result;
                    if (success != InitializationStatus.Success)
                    {
                        return;
                    }

                    var opener = Opener as CdpPageTarget;
                    opener?.AdoptExistingPage();

                    var openerPageTask = opener?.PageTask;
                    if (openerPageTask == null || Type != TargetType.Page)
                    {
                        return;
                    }

                    var openerPage = await openerPageTask.ConfigureAwait(false);
                    if (!openerPage.HasPopupEventListeners)
                    {
                        return;
                    }

                    var popupPage = await PageAsync().ConfigureAwait(false);
                    if (popupPage != null)
                    {
                        openerPage.OnPopup(popupPage);
                    }
                },
                TaskScheduler.Default
            );
            CheckIfInitialized();
        }

        /// <inheritdoc/>
        protected internal override void CheckIfInitialized()
        {
            if (IsInitialized)
            {
                return;
            }

            IsInitialized = !string.IsNullOrEmpty(TargetInfo.Url);
            if (IsInitialized)
            {
                InitializedTaskWrapper.TrySetResult(InitializationStatus.Success);
            }
        }

        private async Task<Page> CreatePageAsync()
        {
            var session = (CdpCDPSession)(
                Session ?? await SessionFactory(false).ConfigureAwait(false)
            );

            return await CdpPage.CreateAsync(session, this, _defaultViewport).ConfigureAwait(false);
        }
    }
}
