#if !CDP_ONLY

using System.Text.Json.Serialization;
using WebDriverBiDi;

namespace PuppeteerSharp.Bidi.Core;

internal sealed class GoogCdpGetSessionParameters : CommandParameters<GoogCdpGetSessionResult>
{
    public GoogCdpGetSessionParameters(string context)
    {
        Context = context;
    }

    [JsonIgnore]
    public override string MethodName => "goog:cdp.getSession";

    [JsonPropertyName("context")]
    public string Context { get; }
}

#endif
