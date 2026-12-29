#if !CDP_ONLY

using System.Collections.Generic;
using System.Text.Json.Serialization;
using WebDriverBiDi;
using WebDriverBiDi.Input;

namespace PuppeteerSharp.Bidi.Core;

// input.performActions with a wheel source. WebDriverBiDi.Input.WheelScrollAction declares the
// position and the deltas as long, and upstream sends the numbers it gets, fractions included.
internal sealed class PerformWheelActionsCommandParameters
    : CommandParameters<PerformActionsCommandResult>
{
    public PerformWheelActionsCommandParameters(WheelScrollAction action)
    {
        Actions = [new WheelSourceActions { Actions = [action] }];
    }

    [JsonIgnore]
    public override string MethodName => "input.performActions";

    [JsonPropertyName("context")]
    public string Context { get; set; }

    [JsonPropertyName("actions")]
    public List<WheelSourceActions> Actions { get; }

    internal sealed class WheelSourceActions
    {
        [JsonPropertyName("type")]
        public string Type => "wheel";

        [JsonPropertyName("id")]
        public string Id => InputId.Wheel;

        [JsonPropertyName("actions")]
        public List<WheelScrollAction> Actions { get; set; }
    }

    internal sealed class WheelScrollAction
    {
        [JsonPropertyName("type")]
        public string Type => "scroll";

        [JsonPropertyName("x")]
        public decimal X { get; set; }

        [JsonPropertyName("y")]
        public decimal Y { get; set; }

        [JsonPropertyName("deltaX")]
        public decimal DeltaX { get; set; }

        [JsonPropertyName("deltaY")]
        public decimal DeltaY { get; set; }
    }
}

#endif
