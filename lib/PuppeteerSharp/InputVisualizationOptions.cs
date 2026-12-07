namespace PuppeteerSharp
{
    /// <summary>
    /// Options for <see cref="IBrowser.VisualizeInputAsync(InputVisualizationOptions)"/> and <see cref="IPage.VisualizeInputAsync(InputVisualizationOptions)"/>.
    /// </summary>
    /// <remarks>
    /// This is an experimental API.
    /// </remarks>
    public class InputVisualizationOptions
    {
        /// <summary>
        /// Whether to visualize mouse clicks. Defaults to <c>false</c>.
        /// </summary>
        public bool Clicks { get; set; }
    }
}
