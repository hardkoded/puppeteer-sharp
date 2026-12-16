using System.Collections.Generic;

namespace PuppeteerSharp.BrowserData
{
    internal class Metadata
    {
        // Maps an alias (canary/latest/dev/etc.) to a buildId.
        public Dictionary<string, string> Aliases { get; set; } = [];

        // Maps installation key (platform-buildId) to executable path.
        public Dictionary<string, string> ExecutablePaths { get; set; }
    }
}
