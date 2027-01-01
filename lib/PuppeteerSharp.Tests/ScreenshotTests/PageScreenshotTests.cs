using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Media;
using PuppeteerSharp.Nunit;
using SixLabors.ImageSharp;

namespace PuppeteerSharp.Tests.ScreenshotTests
{
    public class PageScreenshotTests : PuppeteerBrowserContextBaseTest
    {
        [Test, Ignore("previously not marked as a test")]
        public async Task ShouldWorkWithFile()
        {
            var outputFile = Path.Combine(BaseDirectory, "output.png");
            var fileInfo = new FileInfo(outputFile);

            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });

            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");

            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }

            await page.ScreenshotAsync(outputFile);

            fileInfo = new FileInfo(outputFile);
            Assert.That(new FileInfo(outputFile).Length, Is.GreaterThan(0));
            Assert.That(ScreenshotHelper.PixelMatch("screenshot-sanity.png", outputFile), Is.True);

            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }
        }

        [Test, Retry(2)]
        public async Task Usage()
        {
            var outputFile = Path.Combine(BaseDirectory, "Usage.png");
            var fileInfo = new FileInfo(outputFile);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }
            #region screenshotasync_example
            var browserFetcher = new BrowserFetcher();
            await browserFetcher.DownloadAsync();
            await using var browser = await Puppeteer.LaunchAsync(
                new LaunchOptions { Headless = true }
            );
            await using var page = await browser.NewPageAsync();
            await page.GoToAsync("http://www.google.com");
            await page.ScreenshotAsync(outputFile);
            #endregion
            Assert.That(File.Exists(outputFile), Is.True);
        }

        [Test, PuppeteerTest("screenshot.spec", "Screenshots Page.screenshot", "should work")]
        public async Task ShouldWork()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync();
            Assert.That(ScreenshotHelper.PixelMatch("screenshot-sanity.png", screenshot), Is.True);
        }

        [Test, PuppeteerTest("screenshot.spec", "Screenshots Page.screenshot", "should clip rect")]
        public async Task ShouldClipRect()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    Clip = new Clip
                    {
                        X = 50,
                        Y = 100,
                        Width = 150,
                        Height = 100,
                    },
                }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-clip-rect.png", screenshot),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should round halves of the clip as Math.round"
            )
        ]
        public async Task ShouldRoundHalvesOfTheClipAsMathRound()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    Clip = new Clip
                    {
                        X = -0.5m,
                        Y = 0,
                        Width = 10,
                        Height = 10,
                    },
                }
            );

            // x rounds to -0, so the width is round(10 - 0.5 - 0).
            using var image = Image.Load(screenshot);
            Assert.That((image.Width, image.Height), Is.EqualTo((10, 10)));
        }

        [Test, PuppeteerTest("screenshot.spec", "Screenshots Cdp", "should use scale for clip")]
        public async Task ShouldUseScaleForClip()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    Clip = new Clip
                    {
                        X = 50,
                        Y = 100,
                        Width = 150,
                        Height = 100,
                        Scale = 2,
                    },
                }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-clip-rect-scale2.png", screenshot),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Cdp",
                "should use scale for clip without \"captureBeyondViewport\""
            )
        ]
        public async Task ShouldUseScaleForClipWithoutCaptureBeyondViewport()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    CaptureBeyondViewport = false,
                    Clip = new Clip
                    {
                        X = 50,
                        Y = 100,
                        Width = 150,
                        Height = 100,
                        Scale = 2,
                    },
                }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-clip-rect-scale2.png", screenshot),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest("screenshot.spec", "Screenshots Cdp", "should use scale for element clip")
        ]
        public async Task ShouldUseScaleForElementClip()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            await using var elementHandle = await page.QuerySelectorAsync("body");
            var screenshot = await elementHandle.ScreenshotDataAsync(
                new ElementScreenshotOptions
                {
                    Clip = new Clip
                    {
                        X = 50,
                        Y = 100,
                        Width = 150,
                        Height = 100,
                        Scale = 2,
                    },
                }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-clip-rect-scale2.png", screenshot),
                Is.True
            );
        }

        [Test, Ignore("previously not marked as a test")]
        public async Task ShouldClipScale()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    Clip = new Clip
                    {
                        X = 50,
                        Y = 100,
                        Width = 150,
                        Height = 100,
                        Scale = 2,
                    },
                }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-clip-rect-scale.png", screenshot),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should get screenshot bigger than the viewport"
            )
        ]
        public async Task ShouldClipElementsToTheViewport()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 50, Height = 50 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    Clip = new Clip
                    {
                        X = 25,
                        Y = 25,
                        Width = 100,
                        Height = 100,
                    },
                }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-offscreen-clip.png", screenshot),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should clip clip bigger than the viewport without \"captureBeyondViewport\""
            )
        ]
        public async Task ShouldClipClipBiggerThanTheViewportWithoutCaptureBeyondViewport()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 50, Height = 50 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    CaptureBeyondViewport = false,
                    Clip = new Clip
                    {
                        X = 25,
                        Y = 25,
                        Width = 100,
                        Height = 100,
                    },
                }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-offscreen-clip-2.png", screenshot),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should run in parallel"
            )
        ]
        public async Task ShouldRunInParallel()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");

            var tasks = new List<Task<byte[]>>();
            for (var i = 0; i < 3; ++i)
            {
                tasks.Add(
                    page.ScreenshotDataAsync(
                        new ScreenshotOptions
                        {
                            Clip = new Clip
                            {
                                X = 50 * i,
                                Y = 0,
                                Width = 50,
                                Height = 50,
                            },
                        }
                    )
                );
            }

            await Task.WhenAll(tasks);
            Assert.That(ScreenshotHelper.PixelMatch("grid-cell-1.png", tasks[0].Result), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should take fullPage screenshots"
            )
        ]
        public async Task ShouldTakeFullPageScreenshots()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions { FullPage = true }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-grid-fullpage.png", screenshot),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should take fullPage screenshots without captureBeyondViewport"
            )
        ]
        public async Task ShouldTakeFullPageScreenshotsWithoutCaptureBeyondViewport()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions { FullPage = true, CaptureBeyondViewport = false }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-grid-fullpage-2.png", screenshot),
                Is.True
            );
            Assert.That(page.Viewport.Width, Is.EqualTo(500));
            Assert.That(page.Viewport.Height, Is.EqualTo(500));
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should take fullPage screenshots when defaultViewport is null"
            )
        ]
        public async Task ShouldTakeFullPageScreenshotsWhenDefaultViewportIsNull()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.DefaultViewport = null;

            await using var browser = await LaunchAsync(options);
            await using var page = await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            Assert.That(
                await page.ScreenshotDataAsync(new ScreenshotOptions { FullPage = true }),
                Is.Not.Empty
            );
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should restore to original viewport size after taking fullPage screenshots when defaultViewport is null"
            )
        ]
        public async Task ShouldRestoreToOriginalViewportSizeAfterTakingFullPageScreenshotsWhenDefaultViewportIsNull()
        {
            var options = TestConstants.DefaultBrowserOptions();
            options.DefaultViewport = null;

            await using var browser = await LaunchAsync(options);
            await using var page = await browser.NewPageAsync();
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var originalSize = await page.EvaluateFunctionAsync<ViewPortOptions>(
                @"() => {
                return {width: window.innerWidth, height: window.innerHeight};
            }"
            );
            await page.GoToAsync(TestConstants.ServerUrl + "/scrollbar.html");
            await page.ScreenshotDataAsync(
                new ScreenshotOptions { FullPage = true, CaptureBeyondViewport = false }
            );
            var size = await page.EvaluateFunctionAsync<ViewPortOptions>(
                @"() => {
                return {width: window.innerWidth, height: window.innerHeight};
            }"
            );
            Assert.That(page.Viewport, Is.Null);
            Assert.That(size.Width, Is.EqualTo(originalSize.Width));
            Assert.That(size.Height, Is.EqualTo(originalSize.Height));
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should run in parallel in multiple pages"
            )
        ]
        public async Task ShouldRunInParallelInMultiplePages()
        {
            const int n = 2;
            var pageTasks = new List<Task<IPage>>();
            for (var i = 0; i < n; i++)
            {
                pageTasks.Add(Func());
                continue;

                async Task<IPage> Func()
                {
                    var page = await Context.NewPageAsync();
                    await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
                    return page;
                }
            }

            await Task.WhenAll(pageTasks);

            var screenshotTasks = new List<Task<byte[]>>();
            for (var i = 0; i < n; i++)
            {
                screenshotTasks.Add(
                    pageTasks[i]
                        .Result.ScreenshotDataAsync(
                            new ScreenshotOptions
                            {
                                // Not in upstream. On Windows, Chrome can fail to answer a capture beyond the
                                // viewport on a background tab. Upstream Puppeteer hangs the same way (#4106).
                                CaptureBeyondViewport = false,
                                Clip = new Clip
                                {
                                    X = 50 * i,
                                    Y = 0,
                                    Width = 50,
                                    Height = 50,
                                },
                            }
                        )
                );
            }

            await Task.WhenAll(screenshotTasks);

            for (var i = 0; i < n; i++)
            {
                Assert.That(
                    ScreenshotHelper.PixelMatch($"grid-cell-{i}.png", screenshotTasks[i].Result),
                    Is.True
                );
            }

            var closeTasks = new List<Task>();
            for (var i = 0; i < n; i++)
            {
                closeTasks.Add(pageTasks[i].Result.CloseAsync());
            }

            await Task.WhenAll(closeTasks);
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots ElementHandle.screenshot",
                "should run in parallel in multiple pages"
            )
        ]
        public async Task ShouldRunInParallelInMultiplePagesElementHandle()
        {
            await using var context = await Browser.CreateBrowserContextAsync();

            const int n = 2;
            var pageTasks = new List<Task<IPage>>();
            for (var i = 0; i < n; i++)
            {
                pageTasks.Add(Func());
                continue;

                async Task<IPage> Func()
                {
                    var page = await context.NewPageAsync();
                    await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
                    return page;
                }
            }

            await Task.WhenAll(pageTasks);

            var screenshotTasks = new List<Task<byte[]>>();
            for (var i = 0; i < n; i++)
            {
                screenshotTasks.Add(
                    pageTasks[i]
                        .Result.ScreenshotDataAsync(
                            new ScreenshotOptions
                            {
                                // Not in upstream. On Windows, Chrome can fail to answer a capture beyond the
                                // viewport on a background tab. Upstream Puppeteer hangs the same way (#4106).
                                CaptureBeyondViewport = false,
                                Clip = new Clip
                                {
                                    X = 50 * i,
                                    Y = 0,
                                    Width = 50,
                                    Height = 50,
                                },
                            }
                        )
                );
            }

            await Task.WhenAll(screenshotTasks);

            for (var i = 0; i < n; i++)
            {
                Assert.That(
                    ScreenshotHelper.PixelMatch($"grid-cell-{i}.png", screenshotTasks[i].Result),
                    Is.True
                );
            }

            var closeTasks = new List<Task>();
            for (var i = 0; i < n; i++)
            {
                closeTasks.Add(pageTasks[i].Result.CloseAsync());
            }

            await Task.WhenAll(closeTasks);
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots ElementHandle.screenshot",
                "should run in parallel with page.close()"
            )
        ]
        public async Task ShouldRunInParallelWithPageClose()
        {
            await using var context = await Browser.CreateBrowserContextAsync();

            var page1 = await context.NewPageAsync();
            var page2 = await context.NewPageAsync();

            var screen1 = page1.ScreenshotDataAsync();
            var screen2 = page2.ScreenshotDataAsync();

            var close1 = screen1.ContinueWith(_ => page1.CloseAsync()).Unwrap();
            var close2 = screen2.ContinueWith(_ => page2.CloseAsync()).Unwrap();

            await screen1;
            var page3 = await Browser.NewPageAsync();
            await page3.ScreenshotDataAsync();
            var close3 = page3.CloseAsync();

            await Task.WhenAll(close1, close2, close3);
        }

        [Test, PuppeteerTest("screenshot.spec", "Screenshots Cdp", "should allow transparency")]
        public async Task ShouldAllowTransparency()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 100, Height = 100 });
            await page.GoToAsync(TestConstants.EmptyPage);
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions { OmitBackground = true }
            );

            Assert.That(ScreenshotHelper.PixelMatch("transparent.png", screenshot), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Cdp",
                "should render white background on jpeg file"
            )
        ]
        public async Task ShouldRenderWhiteBackgroundOnJpegFile()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 100, Height = 100 });
            await page.GoToAsync(TestConstants.EmptyPage);
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions { OmitBackground = true, Type = ScreenshotType.Jpeg }
            );
            Assert.That(ScreenshotHelper.PixelMatch("white.jpg", screenshot), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots ElementHandle.screenshot",
                "should work with webp"
            )
        ]
        public async Task ShouldWorkWithWebp()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 100, Height = 100 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions { Type = ScreenshotType.Webp }
            );
            Assert.That(screenshot, Is.Not.Empty);
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Page.screenshot",
                "should work with odd clip size on Retina displays"
            )
        ]
        public async Task ShouldWorkWithOddClipSizeOnRetinaDisplays()
        {
            await using var page = await Context.NewPageAsync();
            // Make sure documentElement height is at least 11px.
            await page.SetContentAsync("<div style=\"width: 11px; height: 11px;\"></div>");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    Clip = new Clip
                    {
                        X = 0,
                        Y = 0,
                        Width = 11,
                        Height = 11,
                    },
                }
            );

            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-clip-odd-size.png", screenshot),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest("screenshot.spec", "Screenshots Page.screenshot", "should return base64")
        ]
        public async Task ShouldReturnBase64()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotBase64Async();

            Assert.That(
                ScreenshotHelper.PixelMatch(
                    "screenshot-sanity.png",
                    Convert.FromBase64String(screenshot)
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "Screenshots Cdp",
                "should work in \"fromSurface: false\" mode"
            )
        ]
        public async Task ShouldWorkInFromSurfacedFalseMode()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotBase64Async(
                new ScreenshotOptions { FromSurface = false }
            );

            Assert.That(screenshot, Is.Not.Empty);
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "PuppeteerSharp",
                "should infer the screenshot type from the file name"
            )
        ]
        public void ShouldInferScreenshotTypeFromName()
        {
            Assert.That(
                ScreenshotOptions.GetScreenshotTypeFromFile("Test.jpg"),
                Is.EqualTo(ScreenshotType.Jpeg)
            );
            Assert.That(
                ScreenshotOptions.GetScreenshotTypeFromFile("Test.jpe"),
                Is.EqualTo(ScreenshotType.Jpeg)
            );
            Assert.That(
                ScreenshotOptions.GetScreenshotTypeFromFile("Test.jpeg"),
                Is.EqualTo(ScreenshotType.Jpeg)
            );
            Assert.That(
                ScreenshotOptions.GetScreenshotTypeFromFile("Test.png"),
                Is.EqualTo(ScreenshotType.Png)
            );
            Assert.That(
                ScreenshotOptions.GetScreenshotTypeFromFile("Test.webp"),
                Is.EqualTo(ScreenshotType.Webp)
            );
            Assert.That(
                ScreenshotOptions.GetScreenshotTypeFromFile("Test.WEBP"),
                Is.EqualTo(ScreenshotType.Webp)
            );
            Assert.That(ScreenshotOptions.GetScreenshotTypeFromFile("Test.exe"), Is.Null);
        }

        [
            Test,
            PuppeteerTest("screenshot.spec", "PuppeteerSharp", "should apply the quality to webp")
        ]
        public async Task ShouldApplyQualityToWebp()
        {
            await using var page = await Context.NewPageAsync();
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");

            var low = await page.ScreenshotDataAsync(
                new ScreenshotOptions { Type = ScreenshotType.Webp, Quality = 10 }
            );
            var high = await page.ScreenshotDataAsync(
                new ScreenshotOptions { Type = ScreenshotType.Webp, Quality = 90 }
            );

            Assert.That(high.Length, Is.GreaterThan(low.Length));
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "PuppeteerSharp",
                "should reject quality for png screenshots"
            )
        ]
        public async Task ShouldRejectQualityForPng()
        {
            await using var page = await Context.NewPageAsync();
            var exception = Assert.ThrowsAsync<ArgumentException>(() =>
                page.ScreenshotDataAsync(new ScreenshotOptions { Quality = 50 })
            );

            Assert.That(exception.Message, Is.EqualTo("png screenshots do not support 'quality'."));
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "PuppeteerSharp",
                "should reject a clip without a positive size"
            )
        ]
        [TestCase(0, 10, "'width' in 'clip' must be positive.")]
        [TestCase(-10, 10, "'width' in 'clip' must be positive.")]
        [TestCase(10, 0, "'height' in 'clip' must be positive.")]
        [TestCase(10, -10, "'height' in 'clip' must be positive.")]
        public async Task ShouldRejectAClipWithoutAPositiveSize(
            int width,
            int height,
            string message
        )
        {
            await using var page = await Context.NewPageAsync();
            var exception = Assert.ThrowsAsync<PuppeteerException>(() =>
                page.ScreenshotDataAsync(
                    new ScreenshotOptions
                    {
                        Clip = new Clip
                        {
                            X = 20,
                            Y = 20,
                            Width = width,
                            Height = height,
                        },
                    }
                )
            );

            Assert.That(exception.Message, Is.EqualTo(message));
        }

        [
            Test,
            PuppeteerTest("screenshot.spec", "PuppeteerSharp", "should reject clip with fullPage")
        ]
        public async Task ShouldRejectClipWithFullPage()
        {
            await using var page = await Context.NewPageAsync();
            var exception = Assert.ThrowsAsync<NotSupportedException>(() =>
                page.ScreenshotDataAsync(
                    new ScreenshotOptions
                    {
                        FullPage = true,
                        Clip = new Clip { Width = 10, Height = 10 },
                    }
                )
            );

            Assert.That(
                exception.Message,
                Is.EqualTo("'clip' and 'fullPage' are mutually exclusive")
            );
        }

        [Test, PuppeteerTest("screenshot.spec", "PuppeteerSharp", "should not modify the options")]
        public async Task ShouldNotModifyTheOptions()
        {
            await using var page = await Context.NewPageAsync();
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var clip = new Clip
            {
                X = 10.4m,
                Y = 10.4m,
                Width = 20.4m,
                Height = 20.4m,
            };
            var options = new ScreenshotOptions { Clip = clip };
            var jpegFile = Path.Combine(BaseDirectory, "reused-options.jpg");
            var pngFile = Path.Combine(BaseDirectory, "reused-options.png");

            await page.ScreenshotAsync(jpegFile, options);
            await page.ScreenshotAsync(pngFile, options);

            var data = await File.ReadAllBytesAsync(pngFile);
            Assert.That(Encoding.ASCII.GetString(data, 1, 3), Is.EqualTo("PNG"));
            Assert.That(options.Type, Is.Null);
            Assert.That(options.FromSurface, Is.Null);
            Assert.That(options.CaptureBeyondViewport, Is.True);
            Assert.That(options.Clip, Is.SameAs(clip));
            Assert.That(clip.X, Is.EqualTo(10.4m));
            Assert.That(clip.Width, Is.EqualTo(20.4m));
        }

        [Test, PuppeteerTest("screenshot.spec", "PuppeteerSharp", "should save a webp file")]
        public async Task ShouldSaveWebpFile()
        {
            await using var page = await Context.NewPageAsync();
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var file = Path.Combine(BaseDirectory, "screenshot.webp");

            await page.ScreenshotAsync(file);

            var data = await File.ReadAllBytesAsync(file);
            Assert.That(Encoding.ASCII.GetString(data, 8, 4), Is.EqualTo("WEBP"));
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "PuppeteerSharp",
                "should not set a default quality for jpeg files"
            )
        ]
        public async Task ShouldNotSetDefaultQualityForJpegFiles()
        {
            await using var page = await Context.NewPageAsync();
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var file = Path.Combine(BaseDirectory, "screenshot.jpg");
            var options = new ScreenshotOptions();

            await page.ScreenshotAsync(file, options);

            Assert.That(options.Quality, Is.Null);
            var lowest = await page.ScreenshotDataAsync(
                new ScreenshotOptions { Type = ScreenshotType.Jpeg, Quality = 0 }
            );
            Assert.That(new FileInfo(file).Length, Is.GreaterThan(lowest.Length));
        }

        [
            Test,
            PuppeteerTest(
                "screenshot.spec",
                "PuppeteerSharp",
                "should keep the full page viewport until burst mode is off"
            )
        ]
        public async Task ShouldKeepTheFullPageViewportUntilBurstModeIsOff()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var options = new ScreenshotOptions
            {
                FullPage = true,
                CaptureBeyondViewport = false,
                BurstMode = true,
            };

            var first = await page.ScreenshotDataAsync(options);
            var second = await page.ScreenshotDataAsync(options);
            // A shot without FullPage must not make burst mode forget the original viewport.
            await page.ScreenshotDataAsync(new ScreenshotOptions { BurstMode = true });
            await page.SetBurstModeOffAsync();

            Assert.That(GetPngHeight(first), Is.GreaterThan(500));
            Assert.That(GetPngHeight(second), Is.EqualTo(GetPngHeight(first)));
            Assert.That(page.Viewport.Height, Is.EqualTo(500));
            Assert.That(
                await page.EvaluateExpressionAsync<int>("window.innerHeight"),
                Is.EqualTo(500)
            );
        }

        [Test, Ignore("previously not marked as a test")]
        public async Task ShouldWorkWithQuality()
        {
            await using var page = await Context.NewPageAsync();
            await page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var screenshot = await page.ScreenshotDataAsync(
                new ScreenshotOptions
                {
                    Type = ScreenshotType.Jpeg,
                    FullPage = true,
                    Quality = 100,
                }
            );
            Assert.That(
                ScreenshotHelper.PixelMatch("screenshot-grid-fullpage.png", screenshot),
                Is.True
            );
        }

        // The height is the big-endian integer at byte 20 of the IHDR chunk.
        private static int GetPngHeight(byte[] png) =>
            BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
    }
}
