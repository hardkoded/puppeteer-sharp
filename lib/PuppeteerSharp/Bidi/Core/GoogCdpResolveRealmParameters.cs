#if !CDP_ONLY

using System.Text.Json.Serialization;
using WebDriverBiDi;

namespace PuppeteerSharp.Bidi.Core;

internal sealed class GoogCdpResolveRealmParameters : CommandParameters<GoogCdpResolveRealmResult>
{
    public GoogCdpResolveRealmParameters(string realm)
    {
        Realm = realm;
    }

    [JsonIgnore]
    public override string MethodName => "goog:cdp.resolveRealm";

    [JsonPropertyName("realm")]
    public string Realm { get; }
}

#endif
