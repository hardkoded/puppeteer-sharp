using System;
using System.Threading.Tasks;

namespace PuppeteerSharp.Cdp
{
    /// <summary>
    /// Other target.
    /// </summary>
    public class CdpOtherTarget : CdpTarget
    {
        internal CdpOtherTarget(
            TargetInfo targetInfo,
            CDPSession session,
            BrowserContext context,
            ITargetManager targetManager,
            Func<bool, Task<CDPSession>> sessionFactory,
            CdpTarget parentTarget = null
        )
            : base(
                targetInfo,
                (CdpCDPSession)session,
                (CdpBrowserContext)context,
                targetManager,
                sessionFactory,
                parentTarget
            ) { }
    }
}
