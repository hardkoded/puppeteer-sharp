#if !CDP_ONLY

using System.Text.Json.Serialization;
using WebDriverBiDi;

namespace PuppeteerSharp.Bidi.Core;

internal sealed record GoogCdpGetSessionResult : CommandResult
{
    [JsonPropertyName("session")]
    public string Session { get; init; }
}

#endif
