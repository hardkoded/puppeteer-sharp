using System.Collections.Generic;

namespace PuppeteerSharp.BrowserData
{
    internal class ChromeMilestoneVersionsResult
    {
        public Dictionary<
            string,
            ChromeGoodVersionsResult.ChromeGoodVersionsResultVersion
        > Milestones { get; set; }
    }
}
