// * MIT License
//  *
//  * Copyright (c) Dario Kondratiuk
//  *
//  * Permission is hereby granted, free of charge, to any person obtaining a copy
//  * of this software and associated documentation files (the "Software"), to deal
//  * in the Software without restriction, including without limitation the rights
//  * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
//  * copies of the Software, and to permit persons to whom the Software is
//  * furnished to do so, subject to the following conditions:
//  *
//  * The above copyright notice and this permission notice shall be included in all
//  * copies or substantial portions of the Software.
//  *
//  * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
//  * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
//  * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
//  * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
//  * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
//  * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
//  * SOFTWARE.

#if !CDP_ONLY

using System;
using System.Threading.Tasks;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Input;
using WebDriverBiDi.Input;

namespace PuppeteerSharp.Bidi;

internal class BidiTouchscreen(BidiPage page) : Touchscreen, IDisposable
{
    private readonly TaskQueue _actionsQueue = new();
    private int _lastTouchId;

    public override Task<ITouchHandle> TouchStartAsync(decimal x, decimal y)
    {
        return _actionsQueue.Enqueue(async () =>
        {
            // As in upstream, each finger is its own input source.
            var touchSource = new PointerSourceActions($"__puppeteer_finger_{++_lastTouchId}")
            {
                Parameters = new PointerParameters
                {
                    PointerType = WebDriverBiDi.Input.PointerType.Touch,
                },
            };
            // Width and height are 2 times the default touch radius.
            const ulong width = 1;
            const ulong height = 1;
            const double pressure = 0.5;

            // Math.Floor(value + 0.5) rounds as upstream's Math.round does.
            touchSource.Actions.Add(
                new PointerMoveAction
                {
                    X = (long)Math.Floor(x + 0.5m),
                    Y = (long)Math.Floor(y + 0.5m),
                }
            );
            touchSource.Actions.Add(
                new PointerDownAction(0)
                {
                    Width = width,
                    Height = height,
                    Pressure = pressure,
                }
            );

            await page
                .BidiMainFrame.BrowsingContext.PerformActionsAsync([touchSource])
                .ConfigureAwait(false);
            touchSource.Actions.Clear();

            var handle = new BidiTouchHandle(
                this,
                page,
                touchSource,
                _actionsQueue,
                width,
                height,
                pressure
            );
            Touches.Add(handle);
            return (ITouchHandle)handle;
        });
    }

    public void Dispose()
    {
        _actionsQueue.Dispose();
        GC.SuppressFinalize(this);
    }
}

#endif
