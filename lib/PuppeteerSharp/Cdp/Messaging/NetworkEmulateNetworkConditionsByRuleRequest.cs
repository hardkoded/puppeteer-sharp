namespace PuppeteerSharp.Cdp.Messaging
{
    internal class NetworkEmulateNetworkConditionsByRuleRequest
    {
        public MatchedNetworkCondition[] MatchedNetworkConditions { get; set; }

        public bool? Offline { get; set; }

        public bool? BlockP2P { get; set; }
    }
}
