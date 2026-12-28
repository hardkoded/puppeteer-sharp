using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Input;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.ScreencastTests
{
    public class PageScreencastTests : PuppeteerBrowserContextBaseTest
    {
        [Test, PuppeteerTest("puppeteer-sharp", "Screencast", "can start screencast")]
        public async Task CanStartScreencast()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });

            var screencastFramesReceived = 0;
            var frameReceived = new TaskCompletionSource<bool>();
            var acks = new ConcurrentQueue<Task>();
            page.Client.MessageReceived += async (_, e) =>
            {
                if (e.MessageID == "Page.screencastFrame")
                {
                    Assert.That(
                        e.MessageData.GetProperty("data").GetString(),
                        Is.Not.Null.Or.Empty
                    );
                    Interlocked.Increment(ref screencastFramesReceived);

                    // acknowledge frame
                    var ack = page.Client.SendAsync(
                        "Page.screencastFrameAck",
                        new { sessionId = e.MessageData.GetProperty("sessionId").GetInt32() }
                    );
                    acks.Enqueue(ack);
                    frameReceived.TrySetResult(true);

                    try
                    {
                        await ack;
                    }
                    catch (PuppeteerException)
                    {
                        // The test awaits the acks of the frames that arrive before it stops the screencast.
                        // A later frame can fail its ack, and an exception that leaves this async void
                        // handler would crash the test host.
                    }
                }
            };

            await page.Client.SendAsync(
                "Page.startScreencast",
                new { format = "png", everyNthFrame = 1 }
            );

            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");

            // Wait for at least one frame to be received before stopping
            await frameReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await Task.WhenAll(acks.ToArray());

            await page.Client.SendAsync("Page.stopScreencast");

            Assert.That(screencastFramesReceived, Is.GreaterThan(0));
        }

        [Test, PuppeteerTest("puppeteer-sharp", "Screencast", "should normalize the crop region")]
        [Obsolete]
        public async Task ShouldNormalizeTheCropRegion()
        {
            await using var page = await Context.NewPageAsync();

            // A region with a negative size is valid, so the call gets as far as launching ffmpeg.
            var exception = Assert.ThrowsAsync<PuppeteerException>(() =>
                page.ScreencastAsync(
                    new ScreencastOptions
                    {
                        Crop = new BoundingBox(100, 100, -100, -100),
                        FfmpegPath = "non-existent-path",
                    }
                )
            );

            Assert.That(exception.Message, Does.StartWith("Failed to launch ffmpeg"));
        }

        [Test, PuppeteerTest("puppeteer-sharp", "Screencast", "should scale the crop region")]
        [Obsolete]
        public async Task ShouldScaleTheCropRegion()
        {
            if (!IsFfmpegInstalled())
            {
                Assert.Ignore("ffmpeg is not installed");
            }

            var filePath = Path.Combine(Path.GetTempPath(), $"test-video-{Guid.NewGuid()}.webm");

            try
            {
                var options = TestConstants.DefaultBrowserOptions();
                options.Args = [.. options.Args ?? [], "--force-device-scale-factor=2"];
                options.DefaultViewport = new ViewPortOptions
                {
                    Width = 500,
                    Height = 500,
                    DeviceScaleFactor = 2,
                };

                await using (var browser = await LaunchAsync(options))
                {
                    var page = await browser.NewPageAsync();

                    // The red block is the crop region, so it fills the video only if the
                    // origin is scaled too.
                    await page.SetContentAsync(
                        "<input><div style='position:fixed;left:50px;top:90px;"
                            + "width:100px;height:60px;background:red'></div>"
                    );

                    await using var recorder = await page.ScreencastAsync(
                        new ScreencastOptions
                        {
                            Path = filePath,
                            Crop = new BoundingBox(150.4m, 150.4m, -100, -60),
                        }
                    );

                    await page.TypeAsync("input", "ab", new TypeOptions { Delay = 100 });
                    await recorder.StopAsync();
                }

                using var ffmpeg = Process.Start(
                    new ProcessStartInfo(
                        "ffmpeg",
                        $"-hide_banner -i \"{filePath}\" -frames:v 1 -f rawvideo -pix_fmt rgb24 pipe:1"
                    )
                    {
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    }
                );
                var description = ffmpeg.StandardError.ReadToEndAsync();
                using var frame = new MemoryStream();
                await ffmpeg.StandardOutput.BaseStream.CopyToAsync(frame);
                var pixels = frame.ToArray();

                Assert.That(await description, Does.Contain("200x120"));
                Assert.That(pixels[0], Is.GreaterThan(200));
                Assert.That(pixels[1], Is.LessThan(60));
                Assert.That(pixels[2], Is.LessThan(60));
            }
            finally
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
        }

        private static bool IsFfmpegInstalled()
        {
            try
            {
                using var ffmpeg = Process.Start(
                    new ProcessStartInfo("ffmpeg", "-version")
                    {
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    }
                );
                ffmpeg.Kill();
                return true;
            }
            catch (Win32Exception)
            {
                return false;
            }
        }
    }
}
