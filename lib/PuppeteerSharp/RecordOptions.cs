namespace PuppeteerSharp
{
    /// <summary>
    /// Options for <see cref="IPage.RecordAsync(RecordOptions)"/>.
    /// </summary>
    public class RecordOptions
    {
        /// <summary>
        /// File path to save the recording to.
        /// </summary>
        public string Path { get; set; }

        /// <summary>
        /// Specifies whether to overwrite the output file if it already exists.
        /// Defaults to <c>true</c>. When <c>false</c>, an existing file causes an <see cref="System.IO.IOException"/>.
        /// </summary>
        public bool? Overwrite { get; set; }

        /// <summary>
        /// Whether to record audio.
        /// Defaults to <c>false</c>.
        /// </summary>
        public bool? Audio { get; set; }

        /// <summary>
        /// Whether to buffer recording chunks for asynchronous enumeration.
        /// Defaults to <c>true</c>. Set to <c>false</c> when writing only to a path or piped destination
        /// to avoid retaining recording chunks in an unread queue.
        /// Enumeration is unavailable when buffering is disabled.
        /// </summary>
        public bool? BufferForEnumeration { get; set; }

        /// <summary>
        /// Maximum frame width in pixels.
        /// </summary>
        public int? MaxWidth { get; set; }

        /// <summary>
        /// Maximum frame height in pixels.
        /// </summary>
        public int? MaxHeight { get; set; }

        /// <summary>
        /// Maximum frame rate in frames per second.
        /// </summary>
        public int? FrameRate { get; set; }

        /// <summary>
        /// Frame rate in frames per second (alias for <see cref="FrameRate"/>).
        /// </summary>
        public int? Fps { get; set; }

        /// <summary>
        /// Records the browser window that shows this page, instead of only the page's content area.
        /// The recording includes the browser UI, for example the tab strip and the omnibox.
        /// If DevTools is docked in the window, the recording also includes DevTools.
        /// Requires Chrome 159 or later. Not supported in WebDriver BiDi.
        /// </summary>
        /// <remarks>
        /// The recording shows what the window shows. If this page is not the active tab of its window, the recording shows the active tab.
        /// Chrome shows a screen sharing notification while it records. If the user stops the capture from the notification, the video stops at that point.
        /// Not available in <c>chrome-headless-shell</c>. In headless mode, the recording uses the size of the browser window; use the <c>--window-size</c> argument to change it.
        /// Chrome returns an error when the target is an undocked DevTools window or when the <c>ScreenCaptureAllowed</c> policy blocks screen capture.
        /// Audio (with <see cref="Audio"/>) comes from this page only.
        /// Defaults to <c>false</c>.
        /// </remarks>
        public bool? BrowserWindow { get; set; }
    }
}
