#if !CDP_ONLY

using System.Text.Json.Serialization;
using WebDriverBiDi;

namespace PuppeteerSharp.Bidi.Core;

internal sealed record GoogCdpResolveRealmResult : CommandResult
{
    [JsonPropertyName("executionContextId")]
    public int ExecutionContextId { get; init; }
}

#endif
