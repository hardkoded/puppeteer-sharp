using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;

namespace PuppeteerSharp.Cdp
{
    internal sealed class CdpScreenRecording : ScreenRecording
    {
        private readonly CdpPage _page;
        private string _streamHandle;

        internal CdpScreenRecording(CdpPage page, RecordOptions options, ILogger logger)
            : base(page, options, logger)
        {
            _page = page;
            _page.Client.Disconnected += OnClientDisconnected;
        }

        /// <inheritdoc/>
        public override async Task StopAsync()
        {
            if (Stopped)
            {
                return;
            }

            Stopped = true;
            var client = _page.Client;
            client.Disconnected -= OnClientDisconnected;

            try
            {
                if (string.IsNullOrEmpty(_streamHandle))
                {
                    return;
                }

                try
                {
                    await client.SendAsync("Page.stopScreenRecording").ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.FailedToStopScreenRecording(ex);
                }

                await ProtocolStreamReader
                    .ReadProtocolStreamBytesAsync(client, _streamHandle, EnqueueChunk)
                    .ConfigureAwait(false);
            }
            finally
            {
                await CloseDestinationsAsync().ConfigureAwait(false);
            }
        }

        internal override async Task StartAsync()
        {
            var frameRate = Options.FrameRate ?? Options.Fps;
            var response = await _page
                .Client.SendAsync<PageStartScreenRecordingResponse>(
                    "Page.startScreenRecording",
                    new PageStartScreenRecordingRequest
                    {
                        Audio = Options.Audio,
                        MaxWidth = Options.MaxWidth,
                        MaxHeight = Options.MaxHeight,
                        FrameRate = frameRate,

                        // Only send `captureArea` when it is necessary, so that the request
                        // does not change for Chrome versions before 159.
                        CaptureArea = Options.BrowserWindow == true ? "browserWindow" : null,
                    }
                )
                .ConfigureAwait(false);

            _streamHandle = response.Stream;
        }

        private void OnClientDisconnected(object sender, EventArgs e)
        {
            _ = StopAsync();
        }
    }
}
