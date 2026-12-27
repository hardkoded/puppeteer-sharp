// * MIT License
//  *
//  * Copyright (c) Darío Kondratiuk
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
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PuppeteerSharp.Bidi.Core;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Input;
using WebDriverBiDi.Input;

namespace PuppeteerSharp.Bidi;

internal class BidiMouse(BidiPage page) : Mouse
{
    private readonly TaskQueue _actionsQueue = new();
    private readonly HashSet<MouseButton> _pressedButtons = [];
    private readonly MouseStateTracker _state = new();

    public override Task DropAsync(decimal x, decimal y, DragData data) =>
        throw new NotImplementedException();

    public override Task DragAndDropAsync(
        decimal startX,
        decimal startY,
        decimal endX,
        decimal endY,
        int delay = 0
    ) => throw new NotImplementedException();

    public override Task ResetAsync()
    {
        return _actionsQueue.Enqueue(async () =>
        {
            // BiDi uses releaseActions() which releases all buttons/keys automatically
            // The browser handles the release order (typically in reverse order of press)
            _pressedButtons.Clear();
            await _state
                .WithTransactionAsync(updateState =>
                {
                    updateState(
                        new MouseTransaction.TransactionData
                        {
                            Position = new Point { X = 0, Y = 0 },
                        }
                    );
                    return page.BidiMainFrame.BrowsingContext.ReleaseActionsAsync();
                })
                .ConfigureAwait(false);
        });
    }

    public override Task MoveAsync(decimal x, decimal y, MoveOptions options = null)
    {
        return _actionsQueue.Enqueue(async () =>
        {
            var from = _state.Position;
            var to = new Point { X = RoundHalfUp(x), Y = RoundHalfUp(y) };

            var steps = Math.Max(1, options?.Steps ?? 1);

            // Each step is sent on its own. The browser stops at the first action it rejects, and
            // the tracked position has to be the one of the last step that reached it.
            for (var i = 1; i <= steps; ++i)
            {
                var point =
                    i == steps
                        ? to
                        : new Point
                        {
                            X = (long)(from.X + ((to.X - from.X) * (i / (decimal)steps))),
                            Y = (long)(from.Y + ((to.Y - from.Y) * (i / (decimal)steps))),
                        };
                await MovePointerAsync(point).ConfigureAwait(false);
            }
        });
    }

    public override Task DownAsync(ClickOptions options = null)
    {
        return _actionsQueue.Enqueue(async () =>
        {
            var button = options?.Button ?? MouseButton.Left;
            var mouseSource = new PointerSourceActions(InputId.Mouse);
            mouseSource.Actions.Add(new PointerDownAction(GetBidiButton(button)));

            await PerformActionsAsync(mouseSource).ConfigureAwait(false);
            _pressedButtons.Add(button);
        });
    }

    public override Task UpAsync(ClickOptions options = null)
    {
        return _actionsQueue.Enqueue(async () =>
        {
            var button = options?.Button ?? MouseButton.Left;
            var mouseSource = new PointerSourceActions(InputId.Mouse);
            mouseSource.Actions.Add(new PointerUpAction(GetBidiButton(button)));

            await PerformActionsAsync(mouseSource).ConfigureAwait(false);
            _pressedButtons.Remove(button);
        });
    }

    public override Task WheelAsync(decimal deltaX, decimal deltaY)
    {
        return _actionsQueue.Enqueue(async () =>
        {
            var position = _state.Position;
            var parameters = new PerformWheelActionsCommandParameters(
                new PerformWheelActionsCommandParameters.WheelScrollAction
                {
                    X = position.X,
                    Y = position.Y,
                    DeltaX = deltaX,
                    DeltaY = deltaY,
                }
            );

            await page
                .BidiMainFrame.BrowsingContext.PerformActionsAsync(parameters)
                .ConfigureAwait(false);
        });
    }

    public override Task<DragData> DragAsync(
        decimal startX,
        decimal startY,
        decimal endX,
        decimal endY
    ) => throw new NotImplementedException();

    public override Task DragEnterAsync(decimal x, decimal y, DragData data) =>
        throw new NotImplementedException();

    public override Task DragOverAsync(decimal x, decimal y, DragData data) =>
        throw new NotImplementedException();

    public override Task ClickAsync(decimal x, decimal y, ClickOptions options = null)
    {
        return _actionsQueue.Enqueue(async () =>
        {
            var to = new Point { X = RoundHalfUp(x), Y = RoundHalfUp(y) };
            var mouseSource = new PointerSourceActions(InputId.Mouse);
            mouseSource.Actions.Add(new PointerMoveAction { X = (long)to.X, Y = (long)to.Y });

            var pointerDownAction = new PointerDownAction(
                GetBidiButton(options?.Button ?? MouseButton.Left)
            );
            var pointerUpAction = new PointerUpAction(
                GetBidiButton(options?.Button ?? MouseButton.Left)
            );

            for (var i = 1; i < (options?.Count ?? 1); ++i)
            {
                mouseSource.Actions.Add(pointerDownAction);
                mouseSource.Actions.Add(pointerUpAction);
            }

            mouseSource.Actions.Add(pointerDownAction);

            if (options?.Delay is > 0)
            {
                mouseSource.Actions.Add(
                    new PauseAction { Duration = TimeSpan.FromMilliseconds(options.Delay) }
                );
            }

            mouseSource.Actions.Add(pointerUpAction);

            await _state
                .WithTransactionAsync(updateState =>
                {
                    updateState(new MouseTransaction.TransactionData { Position = to });
                    return PerformActionsAsync(mouseSource);
                })
                .ConfigureAwait(false);
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _actionsQueue.Dispose();
        }
    }

    // Upstream's Math.round rounds halves up, but Math.Round rounds them to even.
    private static decimal RoundHalfUp(decimal value) => Math.Floor(value + 0.5m);

    private Task MovePointerAsync(Point position)
    {
        var mouseSource = new PointerSourceActions(InputId.Mouse);
        mouseSource.Actions.Add(
            new PointerMoveAction { X = (long)position.X, Y = (long)position.Y }
        );

        return _state.WithTransactionAsync(updateState =>
        {
            updateState(new MouseTransaction.TransactionData { Position = position });
            return PerformActionsAsync(mouseSource);
        });
    }

    private Task PerformActionsAsync(SourceActions source) =>
        page.BidiMainFrame.BrowsingContext.PerformActionsAsync([source]);

    private ulong GetBidiButton(MouseButton optionsButton)
    {
        return optionsButton switch
        {
            MouseButton.Left => 0,
            MouseButton.Middle => 1,
            MouseButton.Right => 2,
            MouseButton.Back => 3,
            MouseButton.Forward => 4,
            _ => throw new ArgumentOutOfRangeException(
                nameof(optionsButton),
                $"Unsupported mouse button: {optionsButton}"
            ),
        };
    }
}

#endif
