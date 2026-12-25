using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Media;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.PageTests
{
    public class PdfTests : PuppeteerPageBaseTest
    {
        [Test]
        public async Task Usage()
        {
            var outputFile = Path.Combine(BaseDirectory, "Usage.pdf");
            var fileInfo = new FileInfo(outputFile);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }

            #region pdfasync_example

            var browserFetcher = new BrowserFetcher();
            await browserFetcher.DownloadAsync();
            await using var browser = await Puppeteer.LaunchAsync(
                new LaunchOptions { Headless = true }
            );
            await using var page = await browser.NewPageAsync();
            await page.GoToAsync("http://www.google.com"); // In case of fonts being loaded from a CDN, use WaitUntilNavigation.Networkidle0 as a second param.
            await page.EvaluateExpressionHandleAsync("document.fonts.ready"); // Wait for fonts to be loaded. Omitting this might result in no text rendered in pdf.
            await page.PdfAsync(outputFile);

            #endregion

            Assert.That(File.Exists(outputFile), Is.True);
        }

        [Test, PuppeteerTest("pdf.spec", "Page.pdf", "can print to PDF and save to file")]
        public async Task ShouldBeAbleToSaveFile()
        {
            var outputFile = Path.Combine(BaseDirectory, "output.pdf");
            var fileInfo = new FileInfo(outputFile);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }
            await Page.PdfAsync(outputFile);
            fileInfo = new FileInfo(outputFile);
            Assert.That(new FileInfo(outputFile).Length, Is.GreaterThan(0));
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }
        }

        [Test, PuppeteerTest("pdf.spec", "Page.pdf", "can print to PDF and stream the result")]
        public async Task CanPrintToPDFAndStreamTheResult()
        {
            // We test this differently compared to puppeteer.
            // We will compare that we can get to the same file using both PDF methods
            var outputFile = Path.Combine(BaseDirectory, "output.pdf");
            var fileInfo = new FileInfo(outputFile);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }
            await Page.PdfAsync(outputFile);

            var stream = await Page.PdfStreamAsync();

            // Firefox in Linux might generate and of by one result here.
            // If the difference is less than 2 bytes is good
            Assert.That(Math.Abs(new FileInfo(outputFile).Length - stream.Length), Is.LessThan(2));
        }

        [Test, PuppeteerTest("pdf.spec", "Page.pdf", "can print to PDF with accessible")]
        public async Task CanPrintToPdfWithAccessible()
        {
            // We test this differently compared to puppeteer.
            // We will compare that we can get to the same file using both PDF methods
            var outputFile = Path.Combine(BaseDirectory, "output.pdf");
            var fileInfo = new FileInfo(outputFile);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }

            var accessibleOutputFile = Path.Combine(BaseDirectory, "output-accessible.pdf");
            fileInfo = new FileInfo(accessibleOutputFile);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }
            await Page.GoToAsync(TestConstants.ServerUrl + "/pdf.html");
            await Page.PdfAsync(outputFile, new PdfOptions { Tagged = false });
            await Page.PdfAsync(accessibleOutputFile, new PdfOptions { Tagged = true });

            Assert.That(
                new FileInfo(accessibleOutputFile).Length,
                Is.GreaterThan(new FileInfo(outputFile).Length)
            );
        }

        [
            Test,
            PuppeteerTest(
                "pdf.spec",
                "Page.pdf",
                "can print to PDF with custom mm and pt dimensions"
            )
        ]
        public async Task CanPrintToPdfWithCustomMmAndPtDimensions()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/pdf.html");
            var mmPdf = await Page.PdfDataAsync(
                new PdfOptions { Width = "556.27mm", Height = "145.27mm" }
            );
            var mmText = System.Text.Encoding.Latin1.GetString(mmPdf);
            var mediaBox = System.Text.RegularExpressions.Regex.Match(
                mmText,
                @"/MediaBox \[0 0 ([\d.]+) ([\d.]+)\]"
            );
            Assert.That(mediaBox.Success, Is.True);
            Assert.That(
                Math.Round(
                    double.Parse(
                        mediaBox.Groups[1].Value,
                        System.Globalization.CultureInfo.InvariantCulture
                    )
                ),
                Is.EqualTo(1577)
            );
            Assert.That(
                Math.Round(
                    double.Parse(
                        mediaBox.Groups[2].Value,
                        System.Globalization.CultureInfo.InvariantCulture
                    )
                ),
                Is.EqualTo(412)
            );

            var ptPdf = await Page.PdfDataAsync(new PdfOptions { Width = "72pt", Height = "6pc" });
            Assert.That(
                System.Text.Encoding.Latin1.GetString(ptPdf),
                Does.Contain("/MediaBox [0 0 72 72]")
            );
        }

        [Test, PuppeteerTest("pdf.spec", "Page.pdf", "can print to PDF with outline")]
        public async Task CanPrintToPdfWithOutline()
        {
            var outputFile = Path.Combine(BaseDirectory, "output.pdf");
            var outputFileOutlined = Path.Combine(BaseDirectory, "output-outlined.pdf");
            var fileInfo = new FileInfo(outputFile);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }

            fileInfo = new FileInfo(outputFileOutlined);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }

            await Page.GoToAsync(TestConstants.ServerUrl + "/pdf.html");
            await Page.PdfAsync(outputFile, new PdfOptions { Tagged = false });
            await Page.PdfAsync(outputFileOutlined, new PdfOptions { Tagged = true });

            Assert.That(
                new FileInfo(outputFileOutlined).Length,
                Is.GreaterThan(new FileInfo(outputFile).Length)
            );
        }

        [Test]
        public void PdfOptionsShouldBeSerializable()
        {
            var pdfOptions = new PdfOptions
            {
                Width = 100,
                Height = 100,
                Format = PaperFormat.A4,
                DisplayHeaderFooter = true,
                MarginOptions = new MarginOptions
                {
                    Top = "20px",
                    Right = "20px",
                    Bottom = "40px",
                    Left = "20px",
                },
                FooterTemplate =
                    "<div id=\"footer-template\" style=\"font-size:10px !important; color:#808080; padding-left:10px\">- <span class=\"pageNumber\"></span> - </div>",
            };

            var serialized = JsonSerializer.Serialize(pdfOptions);
            var newPdfOptions = JsonSerializer.Deserialize<PdfOptions>(serialized);
            Assert.That(newPdfOptions, Is.EqualTo(pdfOptions));
        }

        [Test, PuppeteerTest("page.spec", "Page.pdf", "can print to PDF and save to file")]
        public async Task CanPrintToPdfAndSaveToFile()
        {
            var outputFile = Path.Combine(BaseDirectory, "output.pdf");
            var fileInfo = new FileInfo(outputFile);
            if (fileInfo.Exists)
            {
                fileInfo.Delete();
            }

            await Page.GoToAsync(TestConstants.ServerUrl + "/pdf.html");
            await Page.PdfAsync(outputFile);
            try
            {
                Assert.That(new FileInfo(outputFile).Length, Is.GreaterThan(0));
            }
            finally
            {
                if (File.Exists(outputFile))
                {
                    File.Delete(outputFile);
                }
            }
        }

        [Test, PuppeteerTest("page.spec", "Page.pdf", "can print to PDF and stream the result")]
        public async Task CanPrintToPdfAndStreamTheResult()
        {
            var stream = await Page.PdfStreamAsync();
            var size = 0L;
            var buffer = new byte[8192];
            int bytesRead;
            while ((bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
            {
                size += bytesRead;
            }

            Assert.That(size, Is.GreaterThan(0));
        }

        [Test, PuppeteerTest("page.spec", "Page.pdf", "should accept page ranges without spaces")]
        public async Task ShouldAcceptPageRangesWithoutSpaces()
        {
            await Page.SetContentAsync(
                @"
                <div style=""break-after: page"">1</div>
                <div style=""break-after: page"">2</div>
                <div>3</div>"
            );

            var pdf = await Page.PdfDataAsync(new PdfOptions { PageRanges = "1-2,3" });

            Assert.That(pdf, Is.Not.Empty);
        }

        [Test, PuppeteerTest("page.spec", "Page.pdf", "should respect timeout")]
        public async Task ShouldRespectTimeout()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/pdf.html");

            var exception = Assert.ThrowsAsync<TimeoutException>(async () =>
            {
                await Page.PdfDataAsync(new PdfOptions { Timeout = 1 });
            });

            Assert.That(exception, Is.Not.Null);
        }

        [Test, PuppeteerTest("page.spec", "Page.pdf", "should not modify the options")]
        public async Task ShouldNotModifyTheOptions()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/pdf.html");

            var options = new PdfOptions { Outline = true, Tagged = false };
            var pdf = await Page.PdfDataAsync(options);

            Assert.That(pdf, Is.Not.Empty);
            Assert.That(options.Outline, Is.True);
            Assert.That(options.Tagged, Is.False);
        }

        [
            Test,
            PuppeteerTest(
                "page.spec",
                "Page.pdf",
                "should not wait for fonts if waitForFonts is false"
            )
        ]
        public async Task ShouldNotWaitForFontsIfWaitForFontsIsFalse()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);

            // The font request never gets a response, so `document.fonts.ready`
            // does not resolve.
            Server.SetRoute("/never-loading-font.woff2", _ => Task.Delay(Timeout.Infinite));
            await Task.WhenAll(
                Server.WaitForRequest("/never-loading-font.woff2"),
                Page.EvaluateFunctionAsync(
                    @"url => {
                        const font = new FontFace('never-loading', `url(${url})`);
                        document.fonts.add(font);
                        void font.load();
                    }",
                    TestConstants.ServerUrl + "/never-loading-font.woff2"
                )
            );

            var pdf = await Page.PdfDataAsync(
                new PdfOptions { WaitForFonts = false, Timeout = 5_000 }
            );
            Assert.That(pdf, Is.Not.Empty);
        }

        [
            Test,
            PuppeteerTest(
                "pdf.spec",
                "Page.pdf",
                "should restore the default background if printing fails"
            )
        ]
        public async Task ShouldRestoreTheDefaultBackgroundIfPrintingFails()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 100, Height = 100 });
            await Page.SetContentAsync("<p>one page</p>");
            Assert.ThrowsAsync<MessageException>(() =>
                Page.PdfDataAsync(new PdfOptions { OmitBackground = true, PageRanges = "5" })
            );

            var screenshot = await Page.ScreenshotDataAsync();
            using var image =
                SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(
                    screenshot
                );
            Assert.That(image[0, 0].A, Is.EqualTo(255));
        }

        [Test]
        public void ConvertPrintParameterToInchesTests()
        {
            Assert.That(CdpPage.ConvertPrintParameterToInches("10"), Is.EqualTo(10m / 96));
            Assert.That(CdpPage.ConvertPrintParameterToInches("10px"), Is.EqualTo(10m / 96));
            Assert.That(CdpPage.ConvertPrintParameterToInches("0"), Is.EqualTo(0));
            Assert.That(CdpPage.ConvertPrintParameterToInches("0px"), Is.EqualTo(0));
            Assert.That(CdpPage.ConvertPrintParameterToInches("10in"), Is.EqualTo(10));
        }
    }
}
