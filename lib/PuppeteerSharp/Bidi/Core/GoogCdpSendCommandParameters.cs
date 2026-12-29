#if !CDP_ONLY

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi;

namespace PuppeteerSharp.Bidi.Core;

internal sealed class GoogCdpSendCommandParameters : CommandParameters<GoogCdpSendCommandResult>
{
    public GoogCdpSendCommandParameters(string method, JsonElement? parameters, string session)
    {
        Method = method;
        Params = parameters;
        Session = session;
    }

    [JsonIgnore]
    public override string MethodName => "goog:cdp.sendCommand";

    [JsonPropertyName("method")]
    public string Method { get; }

    [JsonPropertyName("params")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Params { get; }

    [JsonPropertyName("session")]
    public string Session { get; }
}

#endif
