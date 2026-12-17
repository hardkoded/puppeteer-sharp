namespace PuppeteerSharp
{
    /// <summary>
    /// Network restrictions that can be applied to a browser at runtime using <see cref="IBrowser.RestrictNetworkAsync(NetworkRestrictions)"/>.
    /// </summary>
    public class NetworkRestrictions
    {
        /// <summary>
        /// A list of <see href="https://urlpattern.spec.whatwg.org/">URLPattern</see> strings to block.
        /// Mutually exclusive with <see cref="Allowlist"/>.
        /// Passing an empty array or <c>null</c> means no restriction.
        /// </summary>
        /// <remarks>
        /// URL patterns do not apply to WebRTC and P2P traffic. Setting a blocklist
        /// sets <c>blockP2P</c> (requires Chrome 161+) and blocks all WebRTC and P2P
        /// traffic. See <see cref="ConnectOptions.BlockList"/>.
        /// </remarks>
        public string[] BlockList { get; set; }

        /// <summary>
        /// A list of <see href="https://urlpattern.spec.whatwg.org/">URLPattern</see> strings to allow.
        /// Mutually exclusive with <see cref="BlockList"/>.
        /// Passing an empty array or <c>null</c> means no restriction.
        /// </summary>
        /// <remarks>
        /// URL patterns do not apply to WebRTC and P2P traffic. Setting an allowlist
        /// sets <c>blockP2P</c> (requires Chrome 161+) and blocks all WebRTC and P2P
        /// traffic. See <see cref="ConnectOptions.Allowlist"/>.
        /// </remarks>
        public string[] Allowlist { get; set; }
    }
}
