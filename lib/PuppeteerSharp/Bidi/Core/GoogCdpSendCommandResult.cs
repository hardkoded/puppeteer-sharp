#if !CDP_ONLY

using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi;

namespace PuppeteerSharp.Bidi.Core;

internal sealed record GoogCdpSendCommandResult : CommandResult
{
    [JsonPropertyName("result")]
    public JsonElement Result { get; init; }
}

#endif
