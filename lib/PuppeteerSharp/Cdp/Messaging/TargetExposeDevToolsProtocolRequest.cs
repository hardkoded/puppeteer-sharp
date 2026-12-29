namespace PuppeteerSharp.Cdp.Messaging
{
    internal class TargetExposeDevToolsProtocolRequest
    {
        public string TargetId { get; set; }

        public string BindingName { get; set; }

        public bool InheritPermissions { get; set; }
    }
}
