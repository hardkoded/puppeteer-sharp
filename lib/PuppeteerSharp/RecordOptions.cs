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
        /// Requires Chrome 159 or later. Not supported in WebDriver BiDi, where
        /// <see cref="IPage.RecordAsync(RecordOptions)"/> throws a <see cref="System.NotSupportedException"/>.
        /// Defaults to <c>false</c>.
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item><description>The recording shows what the window shows. If this page is not the active tab of its window, the recording shows the active tab.</description></item>
        /// <item><description>Chrome shows a screen sharing notification while it records. If the user stops the capture from the notification, the video stops at that point. the recorded chunks are still available through enumeration or a registered destination after <see cref="ScreenRecording.StopAsync"/>.</description></item>
        /// <item><description>Not available in <c>chrome-headless-shell</c> (<c>HeadlessMode = HeadlessMode.Shell</c>). In headless mode, the recording uses the size of the browser window. Use the <c>--window-size</c> argument to change it.</description></item>
        /// <item><description>Chrome returns an error when the target is an undocked DevTools window or when the <c>ScreenCaptureAllowed</c> policy blocks screen capture.</description></item>
        /// <item><description>Audio (with <see cref="Audio"/> set to <c>true</c>) comes from this page only.</description></item>
        /// </list>
        /// </remarks>
        public bool? BrowserWindow { get; set; }
    }
}
