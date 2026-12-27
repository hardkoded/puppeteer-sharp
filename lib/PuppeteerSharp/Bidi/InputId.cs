#if !CDP_ONLY

namespace PuppeteerSharp.Bidi;

/// <summary>
/// IDs of the input sources, as upstream's <c>InputId</c> in <c>bidi/Input.ts</c>.
/// The browser tracks the pressed keys and buttons per source ID.
/// </summary>
internal static class InputId
{
    public const string Mouse = "__puppeteer_mouse";
    public const string Keyboard = "__puppeteer_keyboard";
    public const string Wheel = "__puppeteer_wheel";
    public const string Finger = "__puppeteer_finger";
}

#endif
