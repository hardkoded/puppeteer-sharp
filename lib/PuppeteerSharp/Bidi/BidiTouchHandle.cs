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

internal class BidiTouchHandle : ITouchHandle
{
    private readonly BidiTouchscreen _touchScreen;
    private readonly BidiPage _page;
    private readonly string _bidiId;
    private readonly TaskQueue _actionsQueue;
    private readonly ulong _width;
    private readonly ulong _height;
    private readonly double _pressure;

    internal BidiTouchHandle(
        BidiTouchscreen touchScreen,
        BidiPage page,
        string bidiId,
        TaskQueue actionsQueue,
        ulong width,
        ulong height,
        double pressure
    )
    {
        _touchScreen = touchScreen;
        _page = page;
        _bidiId = bidiId;
        _actionsQueue = actionsQueue;
        _width = width;
        _height = height;
        _pressure = pressure;
    }

    /// <inheritdoc />
    public Task MoveAsync(decimal x, decimal y)
    {
        return _actionsQueue.Enqueue(async () =>
        {
            var touchSource = CreateSource(_bidiId);
            touchSource.Actions.Add(
                new PointerMoveAction(
                    (double)MathHelper.RoundHalfUp(x),
                    (double)MathHelper.RoundHalfUp(y)
                )
                {
                    Width = _width,
                    Height = _height,
                    Pressure = _pressure,
                }
            );

            await _page
                .BidiMainFrame.BrowsingContext.PerformActionsAsync([touchSource])
                .ConfigureAwait(false);
        });
    }

    /// <inheritdoc />
    public Task EndAsync()
    {
        return _actionsQueue.Enqueue(async () =>
        {
            var touchSource = CreateSource(_bidiId);
            touchSource.Actions.Add(new PointerUpAction(0));

            await _page
                .BidiMainFrame.BrowsingContext.PerformActionsAsync([touchSource])
                .ConfigureAwait(false);
            _touchScreen.RemoveHandle(this);
        });
    }

    internal static PointerSourceActions CreateSource(string bidiId) =>
        new(bidiId)
        {
            Parameters = new PointerParameters
            {
                PointerType = WebDriverBiDi.Input.PointerType.Touch,
            },
        };
}

#endif
