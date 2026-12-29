#if !CDP_ONLY

using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Bidi.Core;
using PuppeteerSharp.Helpers;
using WebDriverBiDi.BrowsingContext;

namespace PuppeteerSharp.Bidi;

internal sealed class BidiScreenRecording : ScreenRecording
{
    private readonly IScreencastBrowsingContext _context;
    private string _screencastId;
    private string _path;

    internal BidiScreenRecording(BidiPage page, RecordOptions options, ILogger logger)
        : this(page, page.BidiMainFrame.BrowsingContext, options, logger) { }

    // Test seam: lets tests supply a mock browsing context (upstream mocks BidiPage).
    internal BidiScreenRecording(
        Page page,
        IScreencastBrowsingContext context,
        RecordOptions options,
        ILogger logger
    )
        : base(page, options, logger)
    {
        _context = context;
        _context.Closed += OnBrowsingContextClosed;
    }

    /// <inheritdoc/>
    public override async Task StopAsync()
    {
        if (Stopped)
        {
            return;
        }

        Stopped = true;
        _context.Closed -= OnBrowsingContextClosed;

        try
        {
            if (string.IsNullOrEmpty(_screencastId))
            {
                return;
            }

            StopScreencastCommandResult result = null;

            try
            {
                result = await _context.StopScreencastAsync(_screencastId).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Logger.FailedToStopScreencast(ex);
            }

            if (!string.IsNullOrEmpty(result?.Error))
            {
                Logger.FailedToStopScreencastWithError(result.Error);
            }

            var filePath = result?.Path ?? _path;
            if (!string.IsNullOrEmpty(filePath))
            {
                try
                {
#if NETSTANDARD2_0
                    var buffer = File.ReadAllBytes(filePath);
#else
                    var buffer = await File.ReadAllBytesAsync(filePath).ConfigureAwait(false);
#endif
                    EnqueueChunk(buffer);
                }
                catch (Exception ex)
                {
                    Logger.FailedToReadScreencastFile(ex);
                }
            }
        }
        finally
        {
            await CloseDestinationsAsync().ConfigureAwait(false);
        }
    }

    internal override async Task StartAsync()
    {
        if (Options.BrowserWindow == true)
        {
            throw new NotSupportedException("`browserWindow` is not supported in WebDriver BiDi.");
        }

        var frameRate = Options.FrameRate ?? Options.Fps;
        MediaTrackConstraints video = null;

        if (Options.MaxWidth != null || Options.MaxHeight != null || frameRate != null)
        {
            video = new MediaTrackConstraints
            {
                Width = checked((ulong?)Options.MaxWidth),
                Height = checked((ulong?)Options.MaxHeight),
                FrameRate = checked((ulong?)frameRate),
            };
        }

        var result = await _context
            .StartScreencastAsync(
                new StartScreencastCommandParameters(_context.Id)
                {
                    Audio = Options.Audio,
                    Video = video,
                }
            )
            .ConfigureAwait(false);

        _screencastId = result.ScreencastId;
        _path = result.Path;
    }

    private void OnBrowsingContextClosed(object sender, Core.ClosedEventArgs e)
    {
        _ = StopAsync();
    }
}

#endif
