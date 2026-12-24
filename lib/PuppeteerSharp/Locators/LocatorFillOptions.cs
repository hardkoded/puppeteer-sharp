namespace PuppeteerSharp.Locators
{
    /// <summary>
    /// Options for locator fill actions.
    /// </summary>
    public class LocatorFillOptions : LocatorActionOptions
    {
        /// <summary>
        /// Gets or sets the number of characters to type before switching to a faster fill-out method.
        /// A value shorter than this is typed, any other value is set directly.
        /// The default is <c>100</c>.
        /// </summary>
        public int TypingThreshold { get; set; } = 100;
    }
}
