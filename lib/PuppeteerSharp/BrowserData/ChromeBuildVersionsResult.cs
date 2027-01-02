using System.Collections.Generic;

namespace PuppeteerSharp.BrowserData
{
    internal class ChromeBuildVersionsResult
    {
        public Dictionary<
            string,
            ChromeGoodVersionsResult.ChromeGoodVersionsResultVersion
        > Builds { get; set; }
    }
}
