using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Input;
using PuppeteerSharp.QueryHandlers;

namespace PuppeteerSharp
{
    /// <inheritdoc cref="PuppeteerSharp.IElementHandle" />
    public abstract class ElementHandle : JSHandle, IElementHandle
    {
        private ElementHandle _isolatedHandle;

        internal ElementHandle(JSHandle handle)
        {
            Handle = handle;
        }

        /// <inheritdoc/>
        IFrame IElementHandle.Frame => Frame;

        internal abstract CustomQuerySelectorRegistry CustomQuerySelectorRegistry { get; }

        /// <summary>
        /// Base handle.
        /// </summary>
        internal JSHandle Handle { get; }

        internal override string Id => Handle.Id;

        /// <summary>
        /// Element's page.
        /// </summary>
        protected abstract Page Page { get; }

        /// <inheritdoc/>
        public override string ToString() => Handle.ToString();

        /// <inheritdoc/>
        public Task ScreenshotAsync(string file) =>
            ScreenshotAsync(file, new ElementScreenshotOptions());

        /// <inheritdoc/>
        public async Task ScreenshotAsync(string file, ElementScreenshotOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var fileOptions = (ElementScreenshotOptions)options.Copy();
            fileOptions.Type ??= ScreenshotOptions.GetScreenshotTypeFromFile(file);

            var data = await ScreenshotDataAsync(fileOptions).ConfigureAwait(false);

            using var fs = AsyncFileHelper.CreateStream(file, FileMode.Create);
            await fs.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task<Stream> ScreenshotStreamAsync() =>
            ScreenshotStreamAsync(new ElementScreenshotOptions());

        /// <inheritdoc/>
        public async Task<Stream> ScreenshotStreamAsync(ElementScreenshotOptions options) =>
            new MemoryStream(await ScreenshotDataAsync(options).ConfigureAwait(false));

        /// <inheritdoc/>
        public Task<byte[]> ScreenshotDataAsync() =>
            ScreenshotDataAsync(new ElementScreenshotOptions());

        /// <inheritdoc/>
        public async Task<IElementHandle> WaitForSelectorAsync(
            string selector,
            WaitForSelectorOptions options = null
        )
        {
            if (string.IsNullOrEmpty(selector))
            {
                throw new ArgumentNullException(nameof(selector));
            }

            var (updatedSelector, queryHandler, polling) =
                CustomQuerySelectorRegistry.GetQueryHandlerAndSelector(selector);
            return await BindIsolatedHandleAsync<IElementHandle, ElementHandle>(handle =>
                    queryHandler.WaitForAsync(null, handle, updatedSelector, options, polling)
                )
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<byte[]> ScreenshotDataAsync(ElementScreenshotOptions options) =>
            Convert.FromBase64String(await ScreenshotBase64Async(options).ConfigureAwait(false));

        /// <inheritdoc/>
        public Task<string> ScreenshotBase64Async() =>
            ScreenshotBase64Async(new ElementScreenshotOptions());

        /// <inheritdoc/>
        public Task<string> ScreenshotBase64Async(ElementScreenshotOptions options) =>
            BindIsolatedHandleAsync<string, ElementHandle>(async handle =>
            {
                if (options == null)
                {
                    throw new ArgumentNullException(nameof(options));
                }

                var userClip = options.Clip;
                var elementClip = await handle
                    .NonEmptyVisibleBoundingBoxAsync()
                    .ConfigureAwait(false);
                var page = handle.Page;

                if (options.ScrollIntoView)
                {
                    await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);

                    // We measure again just in case.
                    elementClip = await handle
                        .NonEmptyVisibleBoundingBoxAsync()
                        .ConfigureAwait(false);
                }

                var points = await ((Frame)page.MainFrame)
                    .IsolatedRealm.EvaluateFunctionAsync<decimal[]>(
                        @"() => {
                    if (!window.visualViewport) {
                        throw new Error('window.visualViewport is not supported.');
                    }
                    return [
                        window.visualViewport.pageLeft,
                        window.visualViewport.pageTop,
                    ];
                }"
                    )
                    .ConfigureAwait(false);

                elementClip.X += decimal.Floor(points[0]);
                elementClip.Y += decimal.Floor(points[1]);

                if (userClip != null)
                {
                    elementClip.X += userClip.X;
                    elementClip.Y += userClip.Y;
                    elementClip.Height = userClip.Height;
                    elementClip.Width = userClip.Width;
                }

                var pageOptions = options.Copy();
                pageOptions.Clip = elementClip.ToClip();

                return await page.ScreenshotBase64Async(pageOptions).ConfigureAwait(false);
            });

        /// <inheritdoc/>
        public Task HoverAsync() =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var clickablePoint = await handle.ClickablePointAsync().ConfigureAwait(false);
                await Page
                    .Mouse.MoveAsync(clickablePoint.X, clickablePoint.Y)
                    .ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task ClickAsync(ClickOptions options = null) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                var checkCovered = options?.CheckCoverage != false;
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var (point, coveredBy) = await handle
                    .ClickablePointInternalAsync(options?.OffSet, checkCovered)
                    .ConfigureAwait(false);
                if (coveredBy != null)
                {
                    // Scroll the element to the center of the viewport. ScrollIntoView()
                    // cannot be used here: on CDP it calls DOM.scrollIntoViewIfNeeded,
                    // which does not scroll when the element is already in the viewport
                    // even if it is covered by another element.
                    await handle
                        .EvaluateFunctionAsync(
                            @"element => {
                                element.scrollIntoView({
                                    block: 'center',
                                    inline: 'center',
                                    behavior: 'instant',
                                });
                            }"
                        )
                        .ConfigureAwait(false);
                    (point, coveredBy) = await handle
                        .ClickablePointInternalAsync(options?.OffSet, checkCovered)
                        .ConfigureAwait(false);
                    if (coveredBy != null)
                    {
                        throw new ElementCoveredException(
                            $"Node is covered by {coveredBy} at the click point"
                        );
                    }
                }

                await Page.Mouse.ClickAsync(point.X, point.Y, options).ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task UploadFileAsync(params string[] filePaths) => UploadFileAsync(true, filePaths);

        /// <inheritdoc/>
        public abstract Task UploadFileAsync(bool resolveFilePaths, params string[] filePaths);

        /// <inheritdoc/>
        public Task TapAsync() =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var clickablePoint = await handle.ClickablePointAsync().ConfigureAwait(false);
                await Page
                    .Touchscreen.TapAsync(clickablePoint.X, clickablePoint.Y)
                    .ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task<ITouchHandle> TouchStartAsync() =>
            BindIsolatedHandleAsync<ITouchHandle, ElementHandle>(async handle =>
            {
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var clickablePoint = await handle.ClickablePointAsync().ConfigureAwait(false);
                return await Page
                    .Touchscreen.TouchStartAsync(clickablePoint.X, clickablePoint.Y)
                    .ConfigureAwait(false);
            });

        /// <inheritdoc/>
        public Task TouchMoveAsync(ITouchHandle touch = null) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var clickablePoint = await handle.ClickablePointAsync().ConfigureAwait(false);
                if (touch != null)
                {
                    await touch.MoveAsync(clickablePoint.X, clickablePoint.Y).ConfigureAwait(false);
                }
                else
                {
                    await Page
                        .Touchscreen.TouchMoveAsync(clickablePoint.X, clickablePoint.Y)
                        .ConfigureAwait(false);
                }

                return handle;
            });

        /// <inheritdoc/>
        public Task TouchEndAsync() =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                await Page.Touchscreen.TouchEndAsync().ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task FocusAsync() =>
            BindIsolatedHandleAsync<JsonElement?, ElementHandle>(handle =>
                handle.EvaluateFunctionAsync(
                    @"element => {
                        if (!(element instanceof HTMLElement || element instanceof SVGElement)) {
                            throw new Error('Cannot focus non-HTMLElement');
                        }
                        return element.focus();
                    }"
                )
            );

        /// <inheritdoc/>
        public Task TypeAsync(string text, TypeOptions options = null) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.FocusAsync().ConfigureAwait(false);
                await Page.Keyboard.TypeAsync(text, options).ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task PressAsync(string key, PressOptions options = null) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.FocusAsync().ConfigureAwait(false);
                await Page.Keyboard.PressAsync(key, options).ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task<IElementHandle> QuerySelectorAsync(string selector) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(handle =>
            {
                if (string.IsNullOrEmpty(selector))
                {
                    throw new ArgumentNullException(nameof(selector));
                }

                var (updatedSelector, queryHandler, _) =
                    CustomQuerySelectorRegistry.GetQueryHandlerAndSelector(selector);
                return queryHandler.QueryOneAsync(handle, updatedSelector);
            });

        /// <inheritdoc/>
        public Task<IElementHandle[]> QuerySelectorAllAsync(string selector) =>
            QuerySelectorAllAsync(selector, null);

        /// <inheritdoc/>
        public Task<IElementHandle[]> QuerySelectorAllAsync(string selector, QueryOptions options)
        {
            if (options?.Isolate == false)
            {
                return QuerySelectorAllImplAsync(selector);
            }

            return BindIsolatedHandleAsync<IElementHandle[], ElementHandle>(handle =>
                handle.QuerySelectorAllImplAsync(selector)
            );
        }

        /// <inheritdoc/>
        public async Task<IJSHandle> QuerySelectorAllHandleAsync(string selector)
        {
            if (string.IsNullOrEmpty(selector))
            {
                throw new ArgumentNullException(nameof(selector));
            }

            var handles = await QuerySelectorAllAsync(selector).ConfigureAwait(false);

            var elements =
                await EvaluateFunctionHandleAsync(
                        @"(_, ...elements) => {
                    return elements;
                }",
                        handles
                    )
                    .ConfigureAwait(false) as JSHandle;

            elements!.DisposeAction = async () =>
            {
                // We can't use Task.WhenAll with ValueTask :(
                foreach (var item in handles)
                {
                    await item.DisposeAsync().ConfigureAwait(false);
                }
            };

            return elements;
        }

        /// <inheritdoc/>
        public Task<IElementHandle[]> XPathAsync(string expression)
        {
            if (expression is null)
            {
                throw new ArgumentNullException(nameof(expression));
            }

            if (expression.StartsWith("//", StringComparison.Ordinal))
            {
                expression = $".{expression}";
            }

            // Not an "xpath/" selector: a custom handler named "xpath" takes precedence over the built-in one.
            return BindIsolatedHandleAsync<IElementHandle[], ElementHandle>(handle =>
                handle.QueryAllWithHandlerAsync(
                    CustomQuerySelectorRegistry.InternalQueryHandlers["xpath"],
                    expression
                )
            );
        }

        /// <inheritdoc/>
        public Task<BoundingBox> BoundingBoxAsync() =>
            BindIsolatedHandleAsync<BoundingBox, ElementHandle>(async handle =>
            {
                var box = await handle
                    .EvaluateFunctionAsync<BoundingBox>(
                        @"element => {
                    if (!(element instanceof Element)) {
                        return null;
                    }
                    // Element is not visible.
                    if (element.getClientRects().length === 0) {
                        return null;
                    }
                    const rect = element.getBoundingClientRect();
                    return {x: rect.x, y: rect.y, width: rect.width, height: rect.height};
                }"
                    )
                    .ConfigureAwait(false);

                if (box == null)
                {
                    return null;
                }

                var offset = await handle.GetTopLeftCornerOfFrameAsync().ConfigureAwait(false);

                if (offset == null)
                {
                    return null;
                }

                return new BoundingBox()
                {
                    X = (box.X * offset.ScaleX) + offset.Left,
                    Y = (box.Y * offset.ScaleY) + offset.Top,
                    Height = box.Height * offset.ScaleY,
                    Width = box.Width * offset.ScaleX,
                };
            });

        /// <inheritdoc/>
        public Task<BoxModel> BoxModelAsync() =>
            BindIsolatedHandleAsync<BoxModel, ElementHandle>(async handle =>
            {
                var model = await handle
                    .EvaluateFunctionAsync<BoxModel>(
                        @"element => {
                    if (!(element instanceof Element)) {
                        return null;
                    }
                    // Element is not visible.
                    if (element.getClientRects().length === 0) {
                        return null;
                    }
                    const rect = element.getBoundingClientRect();
                    const style = window.getComputedStyle(element);
                    const offsets = {
                        padding: {
                          left: parseInt(style.paddingLeft, 10),
                          top: parseInt(style.paddingTop, 10),
                          right: parseInt(style.paddingRight, 10),
                          bottom: parseInt(style.paddingBottom, 10),
                        },
                        margin: {
                          left: -parseInt(style.marginLeft, 10),
                          top: -parseInt(style.marginTop, 10),
                          right: -parseInt(style.marginRight, 10),
                          bottom: -parseInt(style.marginBottom, 10),
                        },
                        border: {
                          left: parseInt(style.borderLeft, 10),
                          top: parseInt(style.borderTop, 10),
                          right: parseInt(style.borderRight, 10),
                          bottom: parseInt(style.borderBottom, 10),
                        },
                      };
                  const border = [
                    {x: rect.left, y: rect.top},
                    {x: rect.left + rect.width, y: rect.top},
                    {x: rect.left + rect.width, y: rect.top + rect.height},
                    {x: rect.left, y: rect.top + rect.height},
                  ];
                  const padding = transformQuadWithOffsets(border, offsets.border);
                  const content = transformQuadWithOffsets(padding, offsets.padding);
                  const margin = transformQuadWithOffsets(border, offsets.margin);
                  return {
                    content,
                    padding,
                    border,
                    margin,
                    width: rect.width,
                    height: rect.height,
                  };

                  function transformQuadWithOffsets(
                    quad,
                    offsets
                  ) {
                    return [
                      {
                        x: quad[0].x + offsets.left,
                        y: quad[0].y + offsets.top,
                      },
                      {
                        x: quad[1].x - offsets.right,
                        y: quad[1].y + offsets.top,
                      },
                      {
                        x: quad[2].x - offsets.right,
                        y: quad[2].y - offsets.bottom,
                      },
                      {
                        x: quad[3].x + offsets.left,
                        y: quad[3].y - offsets.bottom,
                      },
                    ];
                  }
                }"
                    )
                    .ConfigureAwait(false);

                if (model == null)
                {
                    return null;
                }

                var offset = await handle.GetTopLeftCornerOfFrameAsync().ConfigureAwait(false);

                if (offset == null)
                {
                    return null;
                }

                foreach (
                    var quad in new[] { model.Content, model.Padding, model.Border, model.Margin }
                )
                {
                    foreach (var point in quad)
                    {
                        point.X = (point.X * offset.ScaleX) + offset.Left;
                        point.Y = (point.Y * offset.ScaleY) + offset.Top;
                    }
                }

                model.Width *= offset.ScaleX;
                model.Height *= offset.ScaleY;

                return model;
            });

        /// <inheritdoc/>
        public abstract Task<IFrame> ContentFrameAsync();

        /// <inheritdoc/>
        public Task<bool> IsIntersectingViewportAsync(decimal threshold) =>
            BindIsolatedHandleAsync<bool, ElementHandle>(async handle =>
            {
                await handle.AssertConnectedElementAsync().ConfigureAwait(false);
                var svgHandle = await AsSVGElementHandleAsync(handle).ConfigureAwait(false);
                var ownerSVGElement =
                    svgHandle == null
                        ? null
                        : await svgHandle.GetOwnerSVGElementAsync().ConfigureAwait(false);
                var target = ownerSVGElement ?? handle;

                return await target
                    .Realm.EvaluateFunctionAsync<bool>(
                        @"async (element, threshold) => {
                        const visibleRatio = await new Promise(resolve => {
                            const observer = new IntersectionObserver(entries => {
                                resolve(entries[0].intersectionRatio);
                                observer.disconnect();
                            });
                            observer.observe(element);
                        });
                        return threshold === 1 ? visibleRatio === 1 : visibleRatio > threshold;
                    }",
                        target,
                        threshold
                    )
                    .ConfigureAwait(false);
            });

        /// <inheritdoc/>
        public Task<string[]> SelectAsync(params string[] values)
        {
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            foreach (var value in values)
            {
                if (value == null)
                {
                    throw new ArgumentException(
                        $"Values must be strings. Found value \"null\" of type \"null\""
                    );
                }
            }

            return BindIsolatedHandleAsync<string[], ElementHandle>(handle =>
                handle.EvaluateFunctionAsync<string[]>(
                    @"(element, vals) => {
                    const values = new Set(vals);
                    if (!(element instanceof HTMLSelectElement)) {
                        throw new Error('Element is not a <select> element.');
                    }

                    const selectedValues = new Set();
                    if (!element.multiple) {
                        for (const option of element.options) {
                            option.selected = false;
                        }
                        for (const option of element.options) {
                            if (values.has(option.value)) {
                                option.selected = true;
                                selectedValues.add(option.value);
                                break;
                            }
                        }
                    } else {
                        for (const option of element.options) {
                            option.selected = values.has(option.value);
                            if (option.selected) {
                                selectedValues.add(option.value);
                            }
                        }
                    }
                    element.dispatchEvent(new Event('input', { bubbles: true }));
                    element.dispatchEvent(new Event('change', { bubbles: true }));
                    return [...selectedValues.values()];
                }",
                    new object[] { values }
                )
            );
        }

        /// <inheritdoc/>
        public Task<DragData> DragAsync(decimal x, decimal y) =>
            BindIsolatedHandleAsync<DragData, ElementHandle>(async handle =>
            {
#pragma warning disable CS0618 // Type or member is obsolete
                if (Page.IsDragInterceptionEnabled)
                {
                    await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                    var start = await handle.ClickablePointAsync().ConfigureAwait(false);
                    return await Page.Mouse.DragAsync(start.X, start.Y, x, y).ConfigureAwait(false);
                }
#pragma warning restore CS0618 // Type or member is obsolete

                // The button is down either because an earlier DragAsync pressed it, or
                // because this call is about to.
                var isMouseDown = Page.IsDragging;
                try
                {
                    await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                    if (!Page.IsDragging)
                    {
                        Page.IsDragging = true;
                        await handle.HoverAsync().ConfigureAwait(false);
                        await Page.Mouse.DownAsync().ConfigureAwait(false);
                        isMouseDown = true;
                    }

                    await Page.Mouse.MoveAsync(x, y).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Page.IsDragging = false;
                    if (isMouseDown)
                    {
                        // DropAsync is the only thing that releases the button and it will never
                        // run now, so without this the button stays pressed for the rest of the
                        // session. It must not mask the error that got us here.
                        try
                        {
                            await Page.Mouse.UpAsync().ConfigureAwait(false);
                        }
                        catch
                        {
                            // Ignore - must not mask the original error.
                        }
                    }

                    throw new PuppeteerException("Failed to process drag.", ex);
                }

                return null;
            });

        /// <inheritdoc/>
        public Task<DragData> DragAsync(IElementHandle target) =>
            BindIsolatedHandleAsync<DragData, ElementHandle>(async handle =>
            {
                if (target == null)
                {
                    throw new ArgumentNullException(nameof(target), "Target cannot be null");
                }

                if (Page.IsDragInterceptionEnabled)
                {
                    await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                    var start = await handle.ClickablePointAsync().ConfigureAwait(false);
                    var targetPoint = await target.ClickablePointAsync().ConfigureAwait(false);
                    return await Page
                        .Mouse.DragAsync(start.X, start.Y, targetPoint.X, targetPoint.Y)
                        .ConfigureAwait(false);
                }

                // The button is down either because an earlier DragAsync pressed it, or
                // because this call is about to.
                var isMouseDown = Page.IsDragging;
                try
                {
                    await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                    if (!Page.IsDragging)
                    {
                        Page.IsDragging = true;
                        await handle.HoverAsync().ConfigureAwait(false);
                        await Page.Mouse.DownAsync().ConfigureAwait(false);
                        isMouseDown = true;
                    }

                    await target.HoverAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Page.IsDragging = false;
                    if (isMouseDown)
                    {
                        // DropAsync is the only thing that releases the button and it will never
                        // run now, so without this the button stays pressed for the rest of the
                        // session. It must not mask the error that got us here.
                        try
                        {
                            await Page.Mouse.UpAsync().ConfigureAwait(false);
                        }
                        catch
                        {
                            // Ignore - must not mask the original error.
                        }
                    }

                    throw new PuppeteerException("Failed to process drag.", ex);
                }

                return null;
            });

        /// <inheritdoc/>
        public Task DragEnterAsync(DragData data) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var clickablePoint = await handle.ClickablePointAsync().ConfigureAwait(false);
                await Page
                    .Mouse.DragEnterAsync(clickablePoint.X, clickablePoint.Y, data)
                    .ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task DragOverAsync(DragData data) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var clickablePoint = await handle.ClickablePointAsync().ConfigureAwait(false);
                await Page
                    .Mouse.DragOverAsync(clickablePoint.X, clickablePoint.Y, data)
                    .ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task DropAsync(DragData data) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var clickablePoint = await handle.ClickablePointAsync().ConfigureAwait(false);
                await Page
                    .Mouse.DropAsync(clickablePoint.X, clickablePoint.Y, data)
                    .ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public async Task DropAsync(IElementHandle target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }
#pragma warning disable CS0618 // Type or member is obsolete
            await target.DragAsync(this).ConfigureAwait(false);
#pragma warning restore CS0618 // Type or member is obsolete
            Page.IsDragging = false;
            await Page.Mouse.UpAsync().ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public Task DragAndDropAsync(IElementHandle target, int delay = 0) =>
            BindIsolatedHandleAsync<IElementHandle, ElementHandle>(async handle =>
            {
                if (target == null)
                {
                    throw new ArgumentException("Target cannot be null", nameof(target));
                }

                if (!Page.IsDragInterceptionEnabled)
                {
                    throw new PuppeteerException("Drag Interception is not enabled!");
                }

                await handle.ScrollIntoViewIfNeededAsync().ConfigureAwait(false);
                var clickablePoint = await handle.ClickablePointAsync().ConfigureAwait(false);
                var targetPoint = await target.ClickablePointAsync().ConfigureAwait(false);
                await Page
                    .Mouse.DragAndDropAsync(
                        clickablePoint.X,
                        clickablePoint.Y,
                        targetPoint.X,
                        targetPoint.Y,
                        delay
                    )
                    .ConfigureAwait(false);
                return handle;
            });

        /// <inheritdoc/>
        public Task<BoxModelPoint> ClickablePointAsync(Offset? offset = null) =>
            BindIsolatedHandleAsync<BoxModelPoint, ElementHandle>(async handle =>
            {
                var (point, _) = await handle
                    .ClickablePointInternalAsync(offset, false)
                    .ConfigureAwait(false);
                return point;
            });

        /// <inheritdoc/>
        public Task<bool> IsVisibleAsync() =>
            BindIsolatedHandleAsync<bool, ElementHandle>(handle =>
                CheckVisibilityAsync(handle, true)
            );

        /// <inheritdoc/>
        public Task<bool> IsHiddenAsync() =>
            BindIsolatedHandleAsync<bool, ElementHandle>(handle =>
                CheckVisibilityAsync(handle, false)
            );

        /// <inheritdoc/>
        public override Task<IJSHandle> GetPropertyAsync(string propertyName) =>
            BindIsolatedHandleAsync<IJSHandle, ElementHandle>(element =>
                element.Handle.GetPropertyAsync(propertyName)
            );

        /// <inheritdoc/>
        public override async Task<Dictionary<string, IJSHandle>> GetPropertiesAsync()
        {
            ThrowIfDisposed();

            return await BindIsolatedHandleAsync<Dictionary<string, IJSHandle>, ElementHandle>(
                    element => element.Handle.GetPropertiesAsync()
                )
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public override Task<T> JsonValueAsync<T>() =>
            BindIsolatedHandleAsync<T, ElementHandle>(element =>
                element.Handle.JsonValueAsync<T>()
            );

        /// <inheritdoc />
        public override async ValueTask DisposeAsync()
        {
            if (Disposed || CheckAndResetMoved())
            {
                return;
            }

            Disposed = true;

            await Handle.DisposeAsync().ConfigureAwait(false);
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc/>
        public abstract Task<int> BackendNodeIdAsync();

        /// <inheritdoc/>
        public abstract Task AutofillAsync(AutofillData data);

        /// <inheritdoc/>
        public Locators.Locator AsLocator()
        {
            return new Locators.HandleLocator(this);
        }

        /// <inheritdoc/>
        public virtual Task ScrollIntoViewAsync() =>
            BindIsolatedHandleAsync<JsonElement?, ElementHandle>(handle =>
                handle.EvaluateFunctionAsync(
                    @"element => {
                            element.scrollIntoView({
                                block: 'center',
                                inline: 'center',
                                behavior: 'instant',
                            });
                        }"
                )
            );

        /// <summary>
        /// Checks whether the element is still connected to the browser.
        /// </summary>
        /// <exception cref="PuppeteerException">The exception if the element is not connected.</exception>
        /// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
        protected async Task AssertConnectedElementAsync()
        {
            var error = await EvaluateFunctionAsync<string>(
                    @"element => {
                if (!element.isConnected) {
                    return 'Node is detached from document';
                }

                if (element.nodeType !== Node.ELEMENT_NODE) {
                  return 'Node is not of type HTMLElement';
                }
                return;
            }"
                )
                .ConfigureAwait(false);

            if (!string.IsNullOrEmpty(error))
            {
                throw new PuppeteerException(error);
            }
        }

        /// <summary>
        /// Executes a function in the isolated context.
        /// </summary>
        /// <param name="action">Function to execute.</param>
        /// <typeparam name="TResult">Return type.</typeparam>
        /// <typeparam name="TElementHandle">Element handle type.</typeparam>
        /// <returns>Task which resolves to the result of the function.</returns>
        /// <exception cref="ArgumentNullException">Thrown if <paramref name="action"/> is <c>null</c>.</exception>
        protected async Task<TResult> BindIsolatedHandleAsync<TResult, TElementHandle>(
            Func<TElementHandle, Task<TResult>> action
        )
            where TElementHandle : ElementHandle
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            if (Realm == Frame.IsolatedRealm)
            {
                return await action((TElementHandle)this).ConfigureAwait(false);
            }

            ElementHandle adoptedThis;

            if (_isolatedHandle == null)
            {
                _isolatedHandle = adoptedThis =
                    await Frame.IsolatedRealm.AdoptHandleAsync(this).ConfigureAwait(false)
                    as ElementHandle;
            }
            else
            {
                adoptedThis = _isolatedHandle;
            }

            var result = await action((TElementHandle)adoptedThis).ConfigureAwait(false);

            if (result is IJSHandle jsHandleResult)
            {
                // If the function returns `adoptedThis`, then we return `this` and T is a IJSHandle.
                if (jsHandleResult == adoptedThis)
                {
                    return (TResult)(object)this;
                }

                return (TResult)
                    await Realm.TransferHandleAsync(jsHandleResult).ConfigureAwait(false);
            }

            // If the function returns an array of handlers, transfer them into the current realm.
            // Dynamic arrays using generics can be hard to translate
            if (typeof(TResult).IsArray && result is IEnumerable enumerable)
            {
                var resultArray = new List<object>();

                foreach (var item in enumerable)
                {
                    if (item is IJSHandle jsHandle)
                    {
                        resultArray.Add(
                            await Realm.TransferHandleAsync(jsHandle).ConfigureAwait(false)
                        );
                    }
                    else
                    {
                        resultArray.Add(item);
                    }
                }

                var elementType = typeof(TResult).GetElementType();
                if (elementType != null)
                {
                    var output = Array.CreateInstance(elementType, resultArray.Count);

                    for (var i = 0; i < resultArray.Count; i++)
                    {
                        // You can use Convert.ChangeType to convert values to the desired type
                        output.SetValue(resultArray[i], i);
                    }

                    return (TResult)(object)output;
                }
            }

            if (result is not IDictionary<string, IJSHandle> dictionaryResult)
            {
                return result;
            }

            foreach (var key in dictionaryResult.Keys)
            {
                dictionaryResult[key] = await Realm
                    .TransferHandleAsync(dictionaryResult[key])
                    .ConfigureAwait(false);
            }

            return result;
        }

        private async Task<IElementHandle[]> QuerySelectorAllImplAsync(string selector)
        {
            if (string.IsNullOrEmpty(selector))
            {
                throw new ArgumentNullException(nameof(selector));
            }

            var (updatedSelector, queryHandler, _) =
                CustomQuerySelectorRegistry.GetQueryHandlerAndSelector(selector);
            return await QueryAllWithHandlerAsync(queryHandler, updatedSelector)
                .ConfigureAwait(false);
        }

        private async Task<IElementHandle[]> QueryAllWithHandlerAsync(
            QueryHandler queryHandler,
            string selector
        )
        {
            var result = new List<IElementHandle>();
            await foreach (
                var item in queryHandler.QueryAllAsync(this, selector).ConfigureAwait(false)
            )
            {
                result.Add(item);
            }

            return result.ToArray();
        }

        private async Task<BoundingBox> NonEmptyVisibleBoundingBoxAsync()
        {
            var box = await BoundingBoxAsync().ConfigureAwait(false)
                ?? throw new PuppeteerException("Node is either not visible or not an HTMLElement");

            if (box.Width == 0)
            {
                throw new PuppeteerException("Node has 0 width.");
            }

            if (box.Height == 0)
            {
                throw new PuppeteerException("Node has 0 height.");
            }

            return box;
        }

        private async Task<ElementHandle> AsSVGElementHandleAsync(ElementHandle elementHandle)
        {
            if (
                await elementHandle
                    .EvaluateFunctionAsync<bool>(@"element => element instanceof SVGElement")
                    .ConfigureAwait(false)
            )
            {
                return elementHandle;
            }

            return null;
        }

        private async Task<ElementHandle> GetOwnerSVGElementAsync() =>
            await EvaluateFunctionHandleAsync(
                    @"element => {
                if (element instanceof SVGSVGElement) {
                    return element;
                }

                return element.ownerSVGElement;
            }"
                )
                .ConfigureAwait(false) as ElementHandle;

        private async Task ScrollIntoViewIfNeededAsync()
        {
            if (await IsIntersectingViewportAsync(1).ConfigureAwait(false))
            {
                return;
            }

            await ScrollIntoViewAsync().ConfigureAwait(false);
        }

        private Task<bool> CheckVisibilityAsync(IElementHandle handle, bool visibility) =>
            handle.EvaluateFunctionAsync<bool>(
                @"async (element, PuppeteerUtil, visibility) =>
                {
                    return Boolean(PuppeteerUtil.checkVisibility(element, visibility));
                }",
                new LazyArg(async context =>
                    await context.GetPuppeteerUtilAsync().ConfigureAwait(false)
                ),
                visibility
            );

        /// <summary>
        /// Returns the position of the frame's content area (inside padding and
        /// border) in the parent frame, and the scale the frame is rendered at.
        /// </summary>
        private Task<FrameOwnerBox> GetFrameOwnerBoxAsync() =>
            EvaluateFunctionAsync<FrameOwnerBox>(
                @"element => {
                    // Element is not visible.
                    if (element.getClientRects().length === 0) {
                        return null;
                    }
                    const rect = element.getBoundingClientRect();
                    const style = window.getComputedStyle(element);
                    // The frame can be scaled by CSS `zoom` or `transform`. The rendered
                    // size differs from the layout size then. `offsetWidth` is rounded,
                    // so differences below one pixel are not treated as scaling.
                    const getScale = (rendered, layout) => {
                        return layout > 0 && Math.abs(rendered - layout) >= 1
                            ? rendered / layout
                            : 1;
                    };
                    const scaleX = getScale(rect.width, element.offsetWidth);
                    const scaleY = getScale(rect.height, element.offsetHeight);
                    return {
                        left:
                            rect.left +
                            (parseInt(style.paddingLeft, 10) +
                                parseInt(style.borderLeftWidth, 10)) *
                                scaleX,
                        top:
                            rect.top +
                            (parseInt(style.paddingTop, 10) +
                                parseInt(style.borderTopWidth, 10)) *
                                scaleY,
                        scaleX,
                        scaleY,
                    };
                }"
            );

        private async Task<FrameOwnerBox> GetTopLeftCornerOfFrameAsync()
        {
            var point = new FrameOwnerBox { ScaleX = 1, ScaleY = 1 };

            var frame = Frame;
            var parentFrame = frame.ParentFrame;

            while (parentFrame != null)
            {
                var handle = await frame.FrameElementAsync().ConfigureAwait(false)
                    ?? throw new PuppeteerException("Unsupported frame type");

                var parentBox = await handle.GetFrameOwnerBoxAsync().ConfigureAwait(false);

                if (parentBox == null)
                {
                    return null;
                }

                point.Left = parentBox.Left + (point.Left * parentBox.ScaleX);
                point.Top = parentBox.Top + (point.Top * parentBox.ScaleY);
                point.ScaleX *= parentBox.ScaleX;
                point.ScaleY *= parentBox.ScaleY;
                frame = parentFrame;
                parentFrame = frame.ParentFrame;
            }

            return point;
        }

        private async Task<(BoxModelPoint Point, string CoveredBy)> ClickablePointInternalAsync(
            Offset? offset,
            bool checkCovered
        )
        {
            var box = await ClickableBoxAsync(offset, checkCovered).ConfigureAwait(false);

            if (offset != null)
            {
                return (
                    new BoxModelPoint() { X = box.X + offset.Value.X, Y = box.Y + offset.Value.Y },
                    box.CoveredBy
                );
            }

            return (
                new BoxModelPoint() { X = box.X + (box.Width / 2), Y = box.Y + (box.Height / 2) },
                box.CoveredBy
            );
        }

        private async Task<ClickableBox> ClickableBoxAsync(Offset? offset, bool checkCovered)
        {
            static PuppeteerException NotClickable(string reason) =>
                new($"Node is either not clickable or not an Element: {reason}");

            // The covered check is only reliable when the click point is computed in
            // the frame of the element itself. For elements in child frames the point
            // is also clipped by the parent frames, which is not known here.
            var shouldCheckCovered = checkCovered && Frame.ParentFrame == null;
            var result = await EvaluateFunctionAsync<ClickableBoxResult>(
                    @"(element, offset, checkCovered) => {
                if (!(element instanceof Element)) {
                    return {reason: 'the node is not an Element'};
                }
                const rects = [...element.getClientRects()];
                if (rects.length === 0) {
                    return {
                        reason:
                          'the element has no layout box (for example, display: none)',
                    };
                }
                if (
                    rects.every(rect => {
                        return rect.width < 1 || rect.height < 1;
                    })
                ) {
                    const {width, height} = rects[0];
                    return {
                        reason: `the element has a dimension smaller than 1px (${width}x${height})`,
                    };
                }
                const root = element.getRootNode();
                const viewport =
                    (document.compatMode === 'BackCompat' ? document.body : null) ??
                    document.documentElement;
                const viewportWidth = viewport.clientWidth;
                const viewportHeight = viewport.clientHeight;
                // Walks the flat tree, i.e. through slots and shadow hosts.
                const isFlatTreeAncestor = (ancestor, node) => {
                    let current = node;
                    while (current) {
                        if (current === ancestor) {
                            return true;
                        }
                        current =
                            current instanceof ShadowRoot
                                ? current.host
                                : ((current instanceof Element ? current.assignedSlot : null) ??
                                  current.parentNode);
                    }
                    // Element.assignedSlot returns null for slots in closed shadow
                    // roots, so the walk cannot see them. The slot assignment can
                    // still be checked from within the tree via assignedNodes.
                    if (ancestor instanceof Element) {
                        for (const slot of ancestor.querySelectorAll('slot')) {
                            if (slot.assignedNodes({flatten: true}).includes(node)) {
                                return true;
                            }
                        }
                    }
                    return false;
                };
                const boxes = [];
                for (const rect of rects) {
                    // Clip the rect to the viewport of the frame of the element. The
                    // click point and the covered check are computed from this box.
                    const x = Math.max(rect.x, 0);
                    const y = Math.max(rect.y, 0);
                    const width = Math.max(
                        Math.min(rect.x + rect.width, viewportWidth) - x,
                        0,
                    );
                    const height = Math.max(
                        Math.min(rect.y + rect.height, viewportHeight) - y,
                        0,
                    );
                    const box = {x, y, width, height, coveredBy: null};
                    boxes.push(box);
                    if (!checkCovered || width < 1 || height < 1) {
                        continue;
                    }
                    // elementFromPoint is only defined on Document and ShadowRoot. For
                    // other roots the covered check cannot run.
                    const topElement =
                        root instanceof Document || root instanceof ShadowRoot
                            ? root.elementFromPoint(
                                offset ? x + offset.x : x + width / 2,
                                offset ? y + offset.y : y + height / 2,
                            )
                            : null;
                    if (!topElement || isFlatTreeAncestor(element, topElement)) {
                        continue;
                    }
                    // A click on a label activates its control and the other way round.
                    if (
                        element instanceof HTMLLabelElement &&
                        element.control === topElement
                    ) {
                        continue;
                    }
                    // A click inside a label activates the labeled control.
                    if (element.closest('label')?.control === topElement) {
                        continue;
                    }
                    if (
                        element instanceof HTMLElement &&
                        'labels' in element &&
                        element.labels instanceof NodeList &&
                        [...element.labels].some(label => {
                            return label.contains(topElement);
                        })
                    ) {
                        continue;
                    }
                    const id = topElement.id ? `#${topElement.id}` : '';
                    box.coveredBy = `<${topElement.localName}${id}>`;
                }
                return {boxes};
            }",
                    offset == null ? null : new { x = offset.Value.X, y = offset.Value.Y },
                    shouldCheckCovered
                )
                .ConfigureAwait(false);

            if (result.Reason != null)
            {
                throw NotClickable(result.Reason);
            }

            var boxes = result.Boxes;
            if (!boxes.Any(box => box.Width >= 1 && box.Height >= 1))
            {
                throw NotClickable("the element is outside the viewport");
            }

            var frame = Frame;
            var parentFrame = frame.ParentFrame;
            while (parentFrame != null)
            {
                var handle = await frame.FrameElementAsync().ConfigureAwait(false)
                    ?? throw new PuppeteerException("Unsupported frame type");

                var parentBox = await handle.GetFrameOwnerBoxAsync().ConfigureAwait(false);

                if (parentBox == null)
                {
                    throw NotClickable("a frame element has no layout box");
                }

                foreach (var box in boxes)
                {
                    box.X = parentBox.Left + (box.X * parentBox.ScaleX);
                    box.Y = parentBox.Top + (box.Y * parentBox.ScaleY);
                    box.Width *= parentBox.ScaleX;
                    box.Height *= parentBox.ScaleY;
                }

                await handle.IntersectBoundingBoxesWithFrameAsync(boxes).ConfigureAwait(false);
                frame = parentFrame;
                parentFrame = frame.ParentFrame;
            }

            return boxes.FirstOrDefault(box => box.Width >= 1 && box.Height >= 1)
                ?? throw NotClickable("the element is outside the viewport of a parent frame");
        }

        private async Task IntersectBoundingBoxesWithFrameAsync(BoundingBox[] boxes)
        {
            var documentBox = await Frame
                .IsolatedRealm.EvaluateFunctionAsync<BoundingBox>(
                    @"() => {
                    const viewport =
                        (document.compatMode === 'BackCompat' ? document.body : null) ??
                        document.documentElement;
                    return {
                        width: viewport.clientWidth,
                        height: viewport.clientHeight,
                    };
                }"
                )
                .ConfigureAwait(false);

            foreach (var box in boxes)
            {
                IntersectBoundingBox(box, documentBox.Width, documentBox.Height);
            }
        }

        private void IntersectBoundingBox(BoundingBox box, decimal width, decimal height)
        {
            box.Width = Math.Max(
                box.X >= 0
                    ? Math.Min(width - box.X, box.Width)
                    : Math.Min(width, box.Width + box.X),
                0
            );
            box.Height = Math.Max(
                box.Y >= 0
                    ? Math.Min(height - box.Y, box.Height)
                    : Math.Min(height, box.Height + box.Y),
                0
            );
            box.X = Math.Max(box.X, 0);
            box.Y = Math.Max(box.Y, 0);
        }

        internal sealed class FrameOwnerBox
        {
            public decimal Left { get; set; }

            public decimal Top { get; set; }

            public decimal ScaleX { get; set; }

            public decimal ScaleY { get; set; }
        }

        internal sealed class ClickableBox : BoundingBox
        {
            public string CoveredBy { get; set; }
        }

        internal sealed class ClickableBoxResult
        {
            public string Reason { get; set; }

            public ClickableBox[] Boxes { get; set; }
        }
    }
}
