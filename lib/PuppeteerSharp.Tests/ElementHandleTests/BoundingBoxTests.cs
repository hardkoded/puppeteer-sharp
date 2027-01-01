using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.ElementHandleTests
{
    public class BoundingBoxTests : PuppeteerPageBaseTest
    {
        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.boundingBox",
                "should work"
            )
        ]
        public async Task ShouldWork()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.GoToAsync(TestConstants.ServerUrl + "/grid.html");
            var elementHandle = await Page.QuerySelectorAsync(".box:nth-of-type(13)");
            var box = await elementHandle.BoundingBoxAsync();
            Assert.That(box, Is.EqualTo(new BoundingBox(100, 50, 50, 50)));
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.boundingBox",
                "should handle nested frames"
            )
        ]
        public async Task ShouldHandleNestedFrames()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.GoToAsync(
                TestConstants.ServerUrl + "/frames/nested-frames.html",
                WaitUntilNavigation.Networkidle0
            );
            var childFrame = Page.Frames.First(f => f.Url.Contains("two-frames.html"));
            var nestedFrame = childFrame.ChildFrames.Last();
            var elementHandle = await nestedFrame.QuerySelectorAsync("div");
            var box = await elementHandle.BoundingBoxAsync();

            if (TestConstants.IsChrome)
            {
                Assert.That(box, Is.EqualTo(new BoundingBox(28, 182, 264, 18)));
            }
            else
            {
                Assert.That(box, Is.EqualTo(new BoundingBox(28, 182, 254, 18)));
            }
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.boundingBox",
                "should return null for invisible elements"
            )
        ]
        public async Task ShouldReturnNullForInvisibleElements()
        {
            await Page.SetContentAsync("<div style='display:none'>hi</div>");
            var elementHandle = await Page.QuerySelectorAsync("div");
            Assert.That(await elementHandle.BoundingBoxAsync(), Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.boundingBox",
                "should force a layout"
            )
        ]
        public async Task ShouldForceALayout()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync("<div style='width: 100px; height: 100px'>hello</div>");
            var elementHandle = await Page.QuerySelectorAsync("div");
            await Page.EvaluateFunctionAsync(
                "element => element.style.height = '200px'",
                elementHandle
            );
            var box = await elementHandle.BoundingBoxAsync();
            Assert.That(box, Is.EqualTo(new BoundingBox(8, 8, 100, 200)));
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.boundingBox",
                "should work in frames with fractional padding"
            )
        ]
        public async Task ShouldWorkInFramesWithFractionalPadding()
        {
            await Page.SetContentAsync(
                @"<style>
                    body {
                        margin: 0;
                    }
                </style>
                <iframe
                    style=""border: 5px solid; padding: 10.75px""
                    srcdoc=""<div style='position: absolute; left: 30px; top: 40px; width: 20px; height: 10px'></div>""
                ></iframe>"
            );
            var frame = Page.Frames[1];
            await using var divHandle = await frame.QuerySelectorAsync("div");
            Assert.That(
                await divHandle.BoundingBoxAsync(),
                Is.EqualTo(
                    new BoundingBox(
                        5 + 10.75m + 30, // frame.border + frame.padding + div.left
                        5 + 10.75m + 40,
                        20,
                        10
                    )
                )
            );
            Assert.That(
                await divHandle.ClickablePointAsync(),
                Is.EqualTo(
                    new BoxModelPoint
                    {
                        X = 5 + 10.75m + 30 + (20 / 2), // ... + div.width / 2
                        Y = 5 + 10.75m + 40 + (10 / 2),
                    }
                )
            );
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.boundingBox",
                "should work with SVG nodes"
            )
        ]
        public async Task ShouldWorkWithSVGNodes()
        {
            await Page.SetContentAsync(
                @"
                <svg xmlns=""http://www.w3.org/2000/svg"" width=""500"" height=""500"">
                  <rect id=""theRect"" x=""30"" y=""50"" width=""200"" height=""300""></rect>
                </svg>
            "
            );

            var element = await Page.QuerySelectorAsync("#therect");
            var pptrBoundingBox = await element.BoundingBoxAsync();
            var webBoundingBox = await Page.EvaluateFunctionAsync<BoundingBox>(
                @"e =>
            {
                const rect = e.getBoundingClientRect();
                return { x: rect.x, y: rect.y, width: rect.width, height: rect.height};
            }",
                element
            );
            Assert.That(pptrBoundingBox, Is.EqualTo(webBoundingBox));
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.boundingBox",
                "should handle scaled frames"
            )
        ]
        public async Task ShouldHandleScaledFrames()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                @"<style>
                    body {
                        margin: 0;
                    }
                </style>
                <iframe
                    style=""border: none; transform: scale(2); transform-origin: 0 0""
                    srcdoc=""<div style='position: absolute; left: 30px; top: 40px; width: 20px; height: 10px'></div>""
                ></iframe>"
            );
            var frame = Page.Frames[1];
            await using var elementHandle = await frame.QuerySelectorAsync("div");
            var box = await elementHandle.BoundingBoxAsync();
            Assert.That(box, Is.EqualTo(new BoundingBox(60, 80, 40, 20)));
        }

        [
            Test,
            PuppeteerTest(
                "elementhandle.spec",
                "ElementHandle specs ElementHandle.boundingBox",
                "should not divide by zero for frames with a zero layout size"
            )
        ]
        public async Task ShouldNotDivideByZeroForFramesWithAZeroLayoutSize()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync(
                @"<style>
                    body {
                        margin: 0;
                    }
                </style>
                <iframe
                    style=""display: block; border: none; width: 0.4px; height: 0.4px; transform: scale(10); transform-origin: 0 0""
                    srcdoc=""<div style='position: absolute; left: 0; top: 0; width: 20px; height: 10px'></div>""
                ></iframe>"
            );
            var frame = Page.Frames[1];
            await using var elementHandle = await frame.QuerySelectorAsync("div");

            // `offsetWidth` and `offsetHeight` round to 0 here, so the frame is
            // treated as unscaled instead of dividing by zero.
            var box = await elementHandle.BoundingBoxAsync();
            Assert.That(box, Is.EqualTo(new BoundingBox(0, 0, 20, 10)));
        }
    }
}
