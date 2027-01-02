using System;
using System.IO;
using NUnit.Framework;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace PuppeteerSharp.Tests
{
    public class ScreenshotHelper
    {
        public static bool PixelMatch(string screenShotFile, string fileName) =>
            PixelMatch(screenShotFile, File.ReadAllBytes(fileName));

        /// <summary>
        /// Upstream's <c>toBeGolden</c> for images (test/src/golden-utils.ts).
        /// </summary>
        /// <param name="screenShotFile">Name of the golden image.</param>
        /// <param name="screenshot">Image to compare with the golden image.</param>
        /// <returns>Whether both images have the same size and no mismatched pixel.</returns>
        public static bool PixelMatch(string screenShotFile, byte[] screenshot)
        {
            var browser = TestConstants.IsChrome ? "chromium" : "firefox";

            var expectedPath = Path.Combine(
                TestUtils.FindParentDirectory("Screenshots"),
                $"golden-{browser}",
                screenShotFile
            );
            var outputPath = Path.Combine(
                TestContext.CurrentContext.WorkDirectory,
                $"output-{browser}"
            );
            var actualPath = Path.Combine(outputPath, screenShotFile);

            if (!File.Exists(expectedPath))
            {
                Directory.CreateDirectory(outputPath);
                File.WriteAllBytes(actualPath, screenshot);
                TestContext.Out.WriteLine(
                    $"{screenShotFile} is missing in golden results. Output is saved in {outputPath}"
                );
                return false;
            }

            using var expected = Image.Load<Rgba32>(expectedPath);
            using var actual = Image.Load<Rgba32>(screenshot);

            if (expected.Width != actual.Width || expected.Height != actual.Height)
            {
                throw new InvalidOperationException(
                    $"Sizes differ: expected image {expected.Width}px X {expected.Height}px, but got {actual.Width}px X {actual.Height}px."
                );
            }

            var diff = new byte[expected.Width * expected.Height * 4];

            if (
                Pixelmatch.Match(
                    GetData(expected),
                    GetData(actual),
                    diff,
                    expected.Width,
                    expected.Height
                ) == 0
            )
            {
                return true;
            }

            Directory.CreateDirectory(outputPath);
            File.WriteAllBytes(actualPath, screenshot);
            File.Copy(expectedPath, AddSuffix(actualPath, "-expected"), true);
            using var diffImage = Image.LoadPixelData<Rgba32>(
                diff,
                expected.Width,
                expected.Height
            );
            diffImage.SaveAsPng(AddSuffix(actualPath, "-diff", ".png"));
            TestContext.Out.WriteLine(
                $"{screenShotFile} mismatch! Output is saved in {outputPath}"
            );
            return false;
        }

        private static string AddSuffix(
            string filePath,
            string suffix,
            string customExtension = null
        ) =>
            Path.Combine(
                Path.GetDirectoryName(filePath),
                Path.GetFileNameWithoutExtension(filePath)
                    + suffix
                    + (customExtension ?? Path.GetExtension(filePath))
            );

        private static byte[] GetData(Image<Rgba32> image)
        {
            var data = new byte[image.Width * image.Height * 4];
            image.CopyPixelDataTo(data);
            return data;
        }
    }
}
