using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Input;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.ClickTests
{
    public class ClickTests : PuppeteerPageBaseTest
    {
        [
            Test,
            PuppeteerTest("click.spec", "Page.click", "should click a fixed element in quirks mode")
        ]
        public async Task ShouldClickAFixedElementInQuirksMode()
        {
            await Page.SetContentAsync(
                @"
      <p>text</p>
      <button
        style=""position: fixed; bottom: 10px; right: 10px""
        onclick=""globalThis.result = 'Clicked'""
      >
        Click
      </button>
    "
            );
            Assert.That(
                await Page.EvaluateFunctionAsync<string>("() => document.compatMode"),
                Is.EqualTo("BackCompat")
            );
            await Page.ClickAsync("button");
            Assert.That(
                await Page.EvaluateFunctionAsync<string>("() => globalThis.result"),
                Is.EqualTo("Clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click an element in a fixed iframe of a quirks mode page"
            )
        ]
        public async Task ShouldClickAnElementInAFixedIframeOfAQuirksModePage()
        {
            await Page.SetContentAsync(
                @"
      <style>
        iframe {
          position: fixed;
          bottom: 10px;
          left: 10px;
        }
      </style>
      <p>text</p>
    "
            );
            var frame = await FrameUtils.AttachFrameAsync(
                Page,
                "frame1",
                TestConstants.ServerUrl + "/input/button.html"
            );
            await frame.ClickAsync("button");
            Assert.That(
                await frame.EvaluateFunctionAsync<string>("() => globalThis.result"),
                Is.EqualTo("Clicked")
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should click the button")]
        public async Task ShouldClickTheButton()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/button.html");
            await Page.ClickAsync("button");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("result"),
                Is.EqualTo("Clicked")
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should click svg")]
        public async Task ShouldClickSvg()
        {
            await Page.SetContentAsync(
                $@"
                <svg height=""100"" width=""100"">
                  <circle onclick=""javascript:window.__CLICKED=42"" cx=""50"" cy=""50"" r=""40"" stroke=""black"" stroke-width=""3"" fill=""red""/>
                </svg>
            "
            );
            await Page.ClickAsync("circle");
            Assert.That(
                await Page.EvaluateFunctionAsync<int>("() => window.__CLICKED"),
                Is.EqualTo(42)
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click the button if window.Node is removed"
            )
        ]
        public async Task ShouldClickTheButtonIfWindowNodeIsRemoved()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/button.html");
            await Page.EvaluateExpressionAsync("delete window.Node");
            await Page.ClickAsync("button");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("result"),
                Is.EqualTo("Clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click on a span with an inline element inside"
            )
        ]
        [Ignore("See https://github.com/GoogleChrome/puppeteer/issues/4281")]
        public async Task ShouldClickOnASpanWithAnInlineElementInside()
        {
            await Page.SetContentAsync(
                $@"
                <style>
                span::before {{
                    content: 'q';
                }}
                </style>
                <span onclick='javascript:window.CLICKED=42'></span>
            "
            );
            await Page.ClickAsync("span");
            Assert.That(
                await Page.EvaluateFunctionAsync<int>("() => window.CLICKED"),
                Is.EqualTo(42)
            );
        }

        /// <summary>
        /// This test is called ShouldNotThrowUnhandledPromiseRejectionWhenPageCloses in puppeteer.
        /// </summary>
        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should not throw UnhandledPromiseRejection when page closes"
            )
        ]
        [Ignore("We don't need this test")]
        public async Task ShouldGracefullyFailWhenPageCloses()
        {
            var newPage = await Browser.NewPageAsync();
            await Task.WhenAll(newPage.CloseAsync(), newPage.Mouse.ClickAsync(1, 2));
        }

        [
            Test,
            PuppeteerTest("click.spec", "Page.click", "should click the button after navigation")
        ]
        public async Task ShouldClickTheButtonAfterNavigation()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/button.html");
            await Page.ClickAsync("button");
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/button.html");
            await Page.ClickAsync("button");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("result"),
                Is.EqualTo("Clicked")
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should click with disabled javascript")]
        public async Task ShouldClickWithDisabledJavascript()
        {
            await Page.SetJavaScriptEnabledAsync(false);
            await Page.GoToAsync(TestConstants.ServerUrl + "/wrappedlink.html");
            await Task.WhenAll(Page.ClickAsync("a"), Page.WaitForNavigationAsync());
            Assert.That(
                Page.Url,
                Is.EqualTo(TestConstants.ServerUrl + "/wrappedlink.html#clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should scroll and click with disabled javascript"
            )
        ]
        public async Task ShouldScrollAndClickWithDisabledJavascript()
        {
            await Page.SetJavaScriptEnabledAsync(false);
            await Page.GoToAsync(TestConstants.ServerUrl + "/wrappedlink.html");
            var body = await Page.WaitForSelectorAsync("body");
            await body.EvaluateFunctionAsync("body => body.style.paddingTop = '3000px'", body);
            await Task.WhenAll(Page.ClickAsync("a"), Page.WaitForNavigationAsync());
            Assert.That(
                Page.Url,
                Is.EqualTo(TestConstants.ServerUrl + "/wrappedlink.html#clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click when one of inline box children is outside of viewport"
            )
        ]
        public async Task ShouldClickWhenOneOfInlineBoxChildrenIsOutsideOfViewport()
        {
            await Page.SetContentAsync(
                $@"
            <style>
            i {{
                position: absolute;
                top: -1000px;
            }}
            </style>
            <span onclick='javascript:window.CLICKED = 42;'><i>woof</i><b>doggo</b></span>
            "
            );

            await Page.ClickAsync("span");
            Assert.That(
                await Page.EvaluateFunctionAsync<int>("() => window.CLICKED"),
                Is.EqualTo(42)
            );
        }

        [
            Test,
            PuppeteerTest("click.spec", "Page.click", "should select the text by triple clicking")
        ]
        public async Task ShouldSelectTheTextByTripleClicking()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/textarea.html");
            await Page.FocusAsync("textarea");
            const string text =
                "This is the text that we are going to try to select. Let's see how it goes.";
            await Page.Keyboard.TypeAsync(text);
            await Page.ClickAsync("textarea");
            await Page.ClickAsync("textarea", new ClickOptions { Count = 2 });
            await Page.ClickAsync("textarea", new ClickOptions { Count = 3 });
            Assert.That(
                await Page.EvaluateFunctionAsync<string>(
                    @"() => {
                const textarea = document.querySelector('textarea');
                return textarea.value.substring(
                    textarea.selectionStart,
                    textarea.selectionEnd
                );
            }"
                ),
                Is.EqualTo(text)
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should click offscreen buttons")]
        public async Task ShouldClickOffscreenButtons()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/offscreenbuttons.html");
            var messages = new List<string>();
            Page.Console += (_, e) => messages.Add(e.Message.Text);

            for (var i = 0; i < 11; ++i)
            {
                // We might've scrolled to click a button - reset to (0, 0).
                await Page.EvaluateFunctionAsync("() => window.scrollTo(0, 0)");

                // The console event can arrive after the click resolves.
                var expectedMessage = $"button #{i} clicked";
                var consoleTcs = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                void OnConsole(object sender, ConsoleEventArgs e)
                {
                    if (e.Message.Text == expectedMessage)
                    {
                        consoleTcs.TrySetResult(true);
                    }
                }

                Page.Console += OnConsole;
                try
                {
                    await Task.WhenAll(consoleTcs.Task, Page.ClickAsync($"#btn{i}"));
                }
                finally
                {
                    Page.Console -= OnConsole;
                }
            }

            Assert.That(
                messages,
                Is.EqualTo(
                    new List<string>
                    {
                        "button #0 clicked",
                        "button #1 clicked",
                        "button #2 clicked",
                        "button #3 clicked",
                        "button #4 clicked",
                        "button #5 clicked",
                        "button #6 clicked",
                        "button #7 clicked",
                        "button #8 clicked",
                        "button #9 clicked",
                        "button #10 clicked",
                    }
                )
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should click wrapped links")]
        public async Task ShouldClickWrappedLinks()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/wrappedlink.html");
            await Page.ClickAsync("a");
            Assert.That(await Page.EvaluateExpressionAsync<bool>("window.__clicked"), Is.True);
        }

        [
            Test,
            PuppeteerTest("click.spec", "Page.click", "should click on checkbox input and toggle")
        ]
        public async Task ShouldClickOnCheckboxInputAndToggle()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/checkbox.html");
            Assert.That(await Page.EvaluateExpressionAsync<bool?>("result.check"), Is.Null);
            await Page.ClickAsync("input#agree");
            Assert.That(await Page.EvaluateExpressionAsync<bool>("result.check"), Is.True);
            Assert.That(
                await Page.EvaluateExpressionAsync<string[]>("result.events"),
                Is.EqualTo(
                    new[]
                    {
                        "mouseover",
                        "mouseenter",
                        "mousemove",
                        "mousedown",
                        "mouseup",
                        "click",
                        "input",
                        "change",
                    }
                )
            );
            await Page.ClickAsync("input#agree");
            Assert.That(await Page.EvaluateExpressionAsync<bool>("result.check"), Is.False);
        }

        [
            Test,
            PuppeteerTest("click.spec", "Page.click", "should click on checkbox label and toggle")
        ]
        public async Task ShouldClickOnCheckboxLabelAndToggle()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/checkbox.html");
            Assert.That(await Page.EvaluateExpressionAsync<bool?>("result.check"), Is.Null);
            await Page.ClickAsync("label[for=\"agree\"]");
            Assert.That(await Page.EvaluateExpressionAsync<bool>("result.check"), Is.True);
            Assert.That(
                await Page.EvaluateExpressionAsync<string[]>("result.events"),
                Is.EqualTo(new[] { "click", "input", "change" })
            );
            await Page.ClickAsync("label[for=\"agree\"]");
            Assert.That(await Page.EvaluateExpressionAsync<bool>("result.check"), Is.False);
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should fail to click a missing button")]
        public async Task ShouldFailToClickAMissingButton()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/button.html");
            var exception = Assert.ThrowsAsync<SelectorException>(() =>
                Page.ClickAsync("button.does-not-exist")
            );
            Assert.That(
                exception.Message,
                Is.EqualTo("No node found for selector: button.does-not-exist")
            );
            Assert.That(exception.Selector, Is.EqualTo("button.does-not-exist"));
        }

        // https://github.com/GoogleChrome/puppeteer/issues/161
        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should not hang with touch-enabled viewports"
            )
        ]
        public async Task ShouldNotHangWithTouchEnabledViewports()
        {
            await Page.SetViewportAsync(TestConstants.IPhone.ViewPort);
            await Page.Mouse.DownAsync();
            await Page.Mouse.MoveAsync(100, 10);
            await Page.Mouse.UpAsync();
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should scroll and click the button")]
        public async Task ShouldScrollAndClickTheButton()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/scrollable.html");
            await Page.ClickAsync("#button-5");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector(\"#button-5\").textContent"
                ),
                Is.EqualTo("clicked")
            );
            await Page.ClickAsync("#button-80");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector(\"#button-80\").textContent"
                ),
                Is.EqualTo("clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should scroll the element into view when a sticky element covers it"
            )
        ]
        public async Task ShouldScrollTheElementIntoViewWhenAStickyElementCoversIt()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 800, Height = 400 });
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    body { margin: 0; height: 3000px; }
                    #sticky { position: sticky; top: 0; height: 100px; }
                    #spacer { height: 430px; }
                    #target { display: block; margin-left: 50px; width: 120px; height: 40px; }
                </style>
                <div id="sticky">sticky header</div>
                <div id="spacer"></div>
                <button id="target">target</button>
                <script>
                    window.clicked = [];
                    document.addEventListener('click', event => { window.clicked.push(event.target.id); }, true);
                </script>
                """
            );
            // The button is fully inside the viewport, but behind the sticky header.
            await Page.EvaluateFunctionAsync("() => window.scrollTo(0, 500)");
            Assert.That(
                await Page.EvaluateFunctionAsync<decimal>(
                    "() => document.querySelector('#target').getBoundingClientRect().top"
                ),
                Is.EqualTo(30)
            );

            await Page.ClickAsync("#target");
            Assert.That(
                await Page.EvaluateFunctionAsync<string[]>("() => window.clicked"),
                Is.EqualTo(new[] { "target" })
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should not scroll when the element is not covered"
            )
        ]
        public async Task ShouldNotScrollWhenTheElementIsNotCovered()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 800, Height = 400 });
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    body { margin: 0; height: 3000px; }
                    #target { position: absolute; top: 300px; left: 50px; width: 120px; height: 40px; }
                </style>
                <button id="target">target</button>
                """
            );
            await Page.ClickAsync("#target");
            Assert.That(await Page.EvaluateFunctionAsync<int>("() => window.scrollY"), Is.Zero);
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should throw when the element is still covered after scrolling"
            )
        ]
        public async Task ShouldThrowWhenTheElementIsStillCoveredAfterScrolling()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 800, Height = 400 });
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    body { margin: 0; }
                    #overlay { position: fixed; inset: 0; }
                    #target { position: absolute; top: 200px; left: 50px; width: 120px; height: 40px; }
                </style>
                <button id="target">target</button>
                <div id="overlay"></div>
                <script>
                    window.clicked = [];
                    document.addEventListener('click', event => { window.clicked.push(event.target.id); }, true);
                </script>
                """
            );
            var exception = Assert.ThrowsAsync<ElementCoveredException>(() =>
                Page.ClickAsync("#target")
            );
            Assert.That(
                exception!.Message,
                Is.EqualTo("Node is covered by <div#overlay> at the click point")
            );
            Assert.That(
                await Page.EvaluateFunctionAsync<string[]>("() => window.clicked"),
                Is.Empty
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should reject a click intercepted by a fixed overlay on an ancestor"
            )
        ]
        public async Task ShouldRejectAClickInterceptedByAFixedOverlayOnAnAncestor()
        {
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    #container::after {
                        content: '';
                        position: fixed;
                        inset: 0 0 auto;
                        height: 54px;
                        z-index: 1;
                    }
                    #target {
                        position: absolute;
                        top: 14px;
                        left: 86px;
                        width: 83px;
                        height: 42px;
                    }
                </style>
                <div id="container">
                    <button id="target">Save</button>
                </div>
                <script>
                    document.addEventListener('click', event => {
                        document.title = event.target.id;
                    });
                </script>
                """
            );

            var initialTitle = await Page.GetTitleAsync();
            var exception = Assert.ThrowsAsync<ElementCoveredException>(() =>
                Page.ClickAsync("#target")
            );
            Assert.That(await Page.GetTitleAsync(), Is.EqualTo(initialTitle));
            Assert.That(
                exception!.Message,
                Is.EqualTo("Node is covered by <div#container> at the click point")
            );

            await Page.ClickAsync("#target", new ClickOptions { CheckCoverage = false });
            Assert.That(await Page.GetTitleAsync(), Is.EqualTo("container"));

            await Page.EvaluateFunctionAsync(
                "() => document.querySelector('#container').removeAttribute('id')"
            );
            await Page.Locator("#target").ClickAsync();
            Assert.That(await Page.GetTitleAsync(), Is.EqualTo("target"));
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click a checkbox that is covered by an element in its label"
            )
        ]
        public async Task ShouldClickACheckboxThatIsCoveredByAnElementInItsLabel()
        {
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    label { position: relative; display: inline-block; width: 60px; height: 30px; }
                    input { position: absolute; inset: 0; opacity: 0; margin: 0; }
                    span { position: absolute; inset: 0; }
                </style>
                <label><input id="checkbox" type="checkbox" /><span></span></label>
                """
            );
            await Page.ClickAsync("#checkbox");
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('#checkbox').checked"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should check the click point given by the offset"
            )
        ]
        public async Task ShouldCheckTheClickPointGivenByTheOffset()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 800, Height = 400 });
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    body { margin: 0; height: 3000px; }
                    #target { position: absolute; top: 200px; left: 50px; width: 200px; height: 40px; }
                    #overlay { position: absolute; top: 200px; left: 140px; width: 120px; height: 40px; }
                </style>
                <button id="target">target</button>
                <div id="overlay"></div>
                <script>
                    window.clicked = [];
                    document.addEventListener('click', event => { window.clicked.push(event.target.id); }, true);
                </script>
                """
            );
            await using var handle = await Page.QuerySelectorAsync("#target");
            await handle.ClickAsync(new ClickOptions { OffSet = new Offset(10, 10) });
            Assert.That(
                await Page.EvaluateFunctionAsync<string[]>("() => window.clicked"),
                Is.EqualTo(new[] { "target" })
            );
            var exception = Assert.ThrowsAsync<ElementCoveredException>(() => handle.ClickAsync());
            Assert.That(
                exception!.Message,
                Is.EqualTo("Node is covered by <div#overlay> at the click point")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click an element that has slotted content in a shadow root"
            )
        ]
        public async Task ShouldClickAnElementThatHasSlottedContentInAShadowRoot()
        {
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <div id="host"><span id="slotted">slotted</span></div>
                <script>
                    const shadowRoot = document.querySelector('#host').attachShadow({ mode: 'open' });
                    shadowRoot.innerHTML = '<button id="inner"><slot></slot></button>';
                    window.clicked = [];
                    shadowRoot.querySelector('#inner').addEventListener('click', () => {
                        window.clicked.push('inner');
                    });
                </script>
                """
            );
            await using var handle = await Page.EvaluateFunctionHandleAsync(
                "() => document.querySelector('#host').shadowRoot.querySelector('#inner')"
            );
            await ((IElementHandle)handle).ClickAsync();
            Assert.That(
                await Page.EvaluateFunctionAsync<string[]>("() => window.clicked"),
                Is.EqualTo(new[] { "inner" })
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click a label that is covered by its control"
            )
        ]
        public async Task ShouldClickALabelThatIsCoveredByItsControl()
        {
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    label { position: absolute; top: 20px; left: 20px; width: 100px; height: 30px; }
                    input { position: absolute; top: 20px; left: 20px; width: 100px; height: 30px; margin: 0; opacity: 0; }
                </style>
                <label for="checkbox">label</label>
                <input id="checkbox" type="checkbox" />
                """
            );
            await Page.ClickAsync("label");
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('#checkbox').checked"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click an element in an iframe that is clipped by the parent"
            )
        ]
        public async Task ShouldClickAnElementInAnIframeThatIsClippedByTheParent()
        {
            await Page.SetViewportAsync(new ViewPortOptions { Width = 400, Height = 300 });
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    body { margin: 0; }
                    iframe { position: absolute; top: 0; left: 0; width: 700px; height: 200px; border: 0; }
                </style>
                <iframe
                    srcdoc='<style>body{margin:0}button{position:absolute;left:300px;top:50px;width:350px;height:40px}</style><button id="target" onclick="window.clicked=true">target</button>'
                ></iframe>
                """
            );
            var frame = Page.Frames[1];
            await frame.WaitForSelectorAsync("#target");
            await frame.ClickAsync("#target");
            Assert.That(await frame.EvaluateFunctionAsync<bool>("() => window.clicked"), Is.True);
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click an element that has slotted content in a closed shadow root"
            )
        ]
        public async Task ShouldClickAnElementThatHasSlottedContentInAClosedShadowRoot()
        {
            await Page.SetContentAsync(
                """<!DOCTYPE html><div id="host"><span id="slotted">slotted</span></div>"""
            );
            await using var handle = await Page.EvaluateFunctionHandleAsync(
                """
                () => {
                    const host = document.querySelector('#host');
                    const shadowRoot = host.attachShadow({ mode: 'closed' });
                    shadowRoot.innerHTML = '<button id="inner"><slot></slot></button>';
                    const button = shadowRoot.querySelector('#inner');
                    globalThis.clicked = [];
                    button.addEventListener('click', () => {
                        globalThis.clicked.push('inner');
                    });
                    return button;
                }
                """
            );
            await ((IElementHandle)handle).ClickAsync();
            Assert.That(
                await Page.EvaluateFunctionAsync<string[]>("() => window.clicked"),
                Is.EqualTo(new[] { "inner" })
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click an element in a label that is covered by the control"
            )
        ]
        public async Task ShouldClickAnElementInALabelThatIsCoveredByTheControl()
        {
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    label { position: relative; display: block; width: 100px; height: 30px; }
                    input { position: absolute; inset: 0; margin: 0; opacity: 0; z-index: 1; }
                    #checkmark { position: absolute; inset: 0; }
                </style>
                <label>
                    <input id="checkbox" type="checkbox" />
                    <span id="checkmark"></span>
                </label>
                """
            );
            await Page.ClickAsync("#checkmark");
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>(
                    "() => document.querySelector('#checkbox').checked"
                ),
                Is.True
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click a covered element when the covered check is turned off"
            )
        ]
        public async Task ShouldClickACoveredElementWhenTheCoveredCheckIsTurnedOff()
        {
            await Page.SetContentAsync(
                """
                <!DOCTYPE html>
                <style>
                    #overlay { position: absolute; top: 0; left: 0; width: 100%; height: 100%; }
                </style>
                <button id="target">target</button>
                <div id="overlay"></div>
                """
            );
            await using var button = await Page.QuerySelectorAsync("#target");
            await button.ClickAsync(new ClickOptions { CheckCoverage = false });
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should double click the button")]
        public async Task ShouldDoubleClickTheButton()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/button.html");
            await Page.EvaluateExpressionAsync(
                @"{
               window.double = false;
               const button = document.querySelector('button');
               button.addEventListener('dblclick', event => {
                 window.double = true;
               });
            }"
            );
            var button = await Page.QuerySelectorAsync("button");
            await button.ClickAsync(new ClickOptions { Count = 2 });
            Assert.That(await Page.EvaluateExpressionAsync<bool>("double"), Is.True);
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("result"),
                Is.EqualTo("Clicked")
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should click half-offscreen elements")]
        public async Task ShouldClickHalfOffscreenElements()
        {
            await Page.SetContentAsync(
                @"<!DOCTYPE html>
                <style>
                    body {
                        overflow: hidden;
                    }
                    #target {
                        width: 200px;
                        height: 200px;
                        background: red;
                        position: fixed;
                        left: -150px;
                        top: -150px;
                    }
                </style>
                <div
                    id=""target""
                    onclick=""window.CLICKED=true;""
                ></div>"
            );
            await Page.ClickAsync("#target");
            Assert.That(
                await Page.EvaluateFunctionAsync<bool>("() => globalThis.CLICKED"),
                Is.True
            );
            var element = await Page.QuerySelectorAsync("#target");
            var boundingBox = await element.BoundingBoxAsync();
            Assert.That(boundingBox.Height, Is.EqualTo(200));
            Assert.That(boundingBox.Width, Is.EqualTo(200));
            Assert.That(boundingBox.X, Is.EqualTo(-150));
            Assert.That(boundingBox.Y, Is.EqualTo(-150));
            var clickablePoint = await element.ClickablePointAsync();
            Assert.That(clickablePoint.X, Is.EqualTo(25));
            Assert.That(clickablePoint.Y, Is.EqualTo(25));
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should double multiple times")]
        public async Task ShouldDoubleMultipleTimes()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/button.html");
            await Page.EvaluateExpressionAsync(
                @"{
                window.count = 0;
                const button = document.querySelector('button');
                button.addEventListener('dblclick', () => {
                    window.count++;
                });
            }"
            );
            var button = await Page.QuerySelectorAsync("button");
            await button.ClickAsync(new ClickOptions { Count = 2 });
            await button.ClickAsync(new ClickOptions { Count = 2 });
            Assert.That(await Page.EvaluateExpressionAsync<int>("count"), Is.EqualTo(2));
        }

        [
            Test,
            PuppeteerTest("click.spec", "Page.click", "should click a partially obscured button")
        ]
        public async Task ShouldClickAPartiallyObscuredButton()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/button.html");
            await Page.EvaluateExpressionAsync(
                @"{
                const button = document.querySelector('button');
                button.textContent = 'Some really long text that will go offscreen';
                button.style.position = 'absolute';
                button.style.left = '368px';
            }"
            );
            await Page.ClickAsync("button");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("result"),
                Is.EqualTo("Clicked")
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should click a rotated button")]
        public async Task ShouldClickARotatedButton()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/rotatedButton.html");
            await Page.ClickAsync("button");
            Assert.That(
                await Page.EvaluateExpressionAsync<string>("result"),
                Is.EqualTo("Clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should fire contextmenu event on right click"
            )
        ]
        public async Task ShouldFireContextmenuEventOnRightClick()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/scrollable.html");
            await Page.ClickAsync("#button-8", new ClickOptions { Button = MouseButton.Right });
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector('#button-8').textContent"
                ),
                Is.EqualTo("context menu")
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should fire aux event on middle click")]
        public async Task ShouldFireAuxEventOnMiddleClick()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/scrollable.html");
            await Page.ClickAsync("#button-8", new ClickOptions { Button = MouseButton.Middle });
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector('#button-8').textContent"
                ),
                Is.EqualTo("aux click")
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should fire back click")]
        public async Task ShouldFireBackClick()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/scrollable.html");
            await Page.ClickAsync("#button-8", new ClickOptions { Button = MouseButton.Back });
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector('#button-8').textContent"
                ),
                Is.EqualTo("back click")
            );
        }

        [Test, PuppeteerTest("click.spec", "Page.click", "should fire forward click")]
        public async Task ShouldFireForwardClick()
        {
            await Page.GoToAsync(TestConstants.ServerUrl + "/input/scrollable.html");
            await Page.ClickAsync("#button-8", new ClickOptions { Button = MouseButton.Forward });
            Assert.That(
                await Page.EvaluateExpressionAsync<string>(
                    "document.querySelector('#button-8').textContent"
                ),
                Is.EqualTo("forward click")
            );
        }

        // @see https://github.com/GoogleChrome/puppeteer/issues/206
        [
            Test,
            PuppeteerTest("click.spec", "Page.click", "should click links which cause navigation")
        ]
        public async Task ShouldClickLinksWhichCauseNavigation()
        {
            await Page.SetContentAsync($"<a href=\"{TestConstants.EmptyPage}\">empty.html</a>");
            // This await should not hang.
            await Page.ClickAsync("a");
        }

        [
            Test,
            PuppeteerTest("click.spec", "Page.click", "should click the button inside an iframe")
        ]
        public async Task ShouldClickTheButtonInsideAnIframe()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.SetContentAsync("<div style=\"width:100px;height:100px\">spacer</div>");
            await FrameUtils.AttachFrameAsync(
                Page,
                "button-test",
                TestConstants.ServerUrl + "/input/button.html"
            );
            var frame = await Page.FirstChildFrameAsync();
            var button = await frame.QuerySelectorAsync("button");
            await button.ClickAsync();
            Assert.That(
                await frame.EvaluateExpressionAsync<string>("window.result"),
                Is.EqualTo("Clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click the button with fixed position inside an iframe"
            )
        ]
        [Ignore("see https://github.com/GoogleChrome/puppeteer/issues/4110")]
        public async Task ShouldClickTheButtonWithFixedPositionInsideAnIframe()
        {
            await Page.GoToAsync(TestConstants.EmptyPage);
            await Page.SetViewportAsync(new ViewPortOptions { Width = 500, Height = 500 });
            await Page.SetContentAsync("<div style=\"width:100px;height:2000px\">spacer</div>");
            await FrameUtils.AttachFrameAsync(
                Page,
                "button-test",
                TestConstants.ServerUrl + "/input/button.html"
            );
            var frame = await Page.FirstChildFrameAsync();
            await frame
                .QuerySelectorAsync("button")
                .EvaluateFunctionAsync("button => button.style.setProperty('position', 'fixed')");
            await frame.ClickAsync("button");
            Assert.That(
                await frame.EvaluateExpressionAsync<string>("window.result"),
                Is.EqualTo("Clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click the button with deviceScaleFactor set"
            )
        ]
        public async Task ShouldClickTheButtonWithDeviceScaleFactorSet()
        {
            await Page.SetViewportAsync(
                new ViewPortOptions
                {
                    Width = 400,
                    Height = 400,
                    DeviceScaleFactor = 5,
                }
            );
            Assert.That(
                await Page.EvaluateExpressionAsync<int>("window.devicePixelRatio"),
                Is.EqualTo(5)
            );
            await Page.SetContentAsync("<div style=\"width:100px;height:100px\">spacer</div>");
            await FrameUtils.AttachFrameAsync(
                Page,
                "button-test",
                TestConstants.ServerUrl + "/input/button.html"
            );
            var frame = await Page.FirstChildFrameAsync();
            var button = await frame.QuerySelectorAsync("button");
            await button.ClickAsync();
            Assert.That(
                await frame.EvaluateExpressionAsync<string>("window.result"),
                Is.EqualTo("Clicked")
            );
        }

        [
            Test,
            PuppeteerTest(
                "click.spec",
                "Page.click",
                "should click the button inside a scaled iframe"
            )
        ]
        public async Task ShouldClickTheButtonInsideAScaledIframe()
        {
            const string srcdoc =
                "<button style='position: absolute; left: 100px; top: 100px; width: 50px; height: 50px' onclick='window.result = 1'></button>";

            foreach (var style in new[] { "zoom: 2", "transform: scale(1.5)" })
            {
                await Page.SetContentAsync(
                    $@"<iframe style=""{style}; width: 300px; height: 300px"" srcdoc=""{srcdoc}""></iframe>"
                );
                var frame = Page.Frames[1];
                await using var button = await frame.QuerySelectorAsync("button");
                await button.ClickAsync();
                Assert.That(
                    await frame.EvaluateFunctionAsync<int>("() => globalThis.result"),
                    Is.EqualTo(1)
                );
            }
        }
    }
}
