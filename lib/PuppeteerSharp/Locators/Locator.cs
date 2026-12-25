using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PuppeteerSharp.Input;
using ReactiveExtensionsSharp;
using ReactiveExtensionsSharp.Extras;
using RxSharp = ReactiveExtensionsSharp;

namespace PuppeteerSharp.Locators
{
    /// <summary>
    /// Locators describe a strategy of locating elements and performing an action on
    /// them. If the action fails because the element is not ready for the action,
    /// the whole operation is retried. Various preconditions for a successful action
    /// are checked automatically.
    /// If the operation times out or is canceled, the error of the last failed
    /// attempt, if any, is available as the inner exception of the thrown exception.
    /// </summary>
    public abstract class Locator
    {
        /// <summary>
        /// For observables coming from promises, a delay is needed, otherwise the retry will
        /// never yield in a permanent failure for a promise.
        /// </summary>
        internal const int RetryDelay = 100;

        // Handles passed to IElementHandle.AsLocator belong to the caller, so a failed
        // attempt must not dispose them: the next attempt uses the same handle.
        private static readonly ConditionalWeakTable<IJSHandle, object> _callerOwnedHandles = new();

        private bool _ensureElementIsInTheViewport = true;
        private bool _waitForEnabled = true;
        private bool _waitForStableBoundingBox = true;

        /// <summary>
        /// Emitted every time before the locator performs an action on the located element(s).
        /// </summary>
        public event EventHandler Action;

        /// <summary>
        /// Gets the timeout in milliseconds that determines when the locator times out for actions.
        /// </summary>
        public int Timeout { get; protected internal set; } = 30_000;

        /// <summary>
        /// Gets or sets the visibility option.
        /// </summary>
        protected internal VisibilityOption? Visibility { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether to ensure the element is in the viewport.
        /// </summary>
        protected internal bool EnsureElementIsInTheViewport
        {
            get => _ensureElementIsInTheViewport;
            set => _ensureElementIsInTheViewport = value;
        }

        /// <summary>
        /// Gets or sets a value indicating whether to wait for the element to be enabled.
        /// </summary>
        protected internal bool WaitForEnabled
        {
            get => _waitForEnabled;
            set => _waitForEnabled = value;
        }

        /// <summary>
        /// Gets or sets a value indicating whether to wait for a stable bounding box.
        /// </summary>
        protected internal bool WaitForStableBoundingBox
        {
            get => _waitForStableBoundingBox;
            set => _waitForStableBoundingBox = value;
        }

        /// <summary>
        /// Creates a new locator that races multiple locators, returning the first one to resolve.
        /// </summary>
        /// <param name="locators">The locators to race.</param>
        /// <returns>A new locator that resolves to the first matching locator's result.</returns>
        public static Locator Race(params Locator[] locators)
        {
            if (locators == null)
            {
                throw new ArgumentNullException(nameof(locators));
            }

            return new RaceLocator(locators);
        }

        /// <summary>
        /// Sets the timeout for the locator.
        /// </summary>
        /// <param name="timeout">Timeout in milliseconds.</param>
        /// <returns>A new locator instance with the timeout changed.</returns>
        public virtual Locator SetTimeout(int timeout)
        {
            var locator = CloneCore();
            locator.Timeout = timeout;
            return locator;
        }

        /// <summary>
        /// Sets the visibility option for the locator.
        /// </summary>
        /// <param name="visibility">The visibility option.</param>
        /// <returns>A new locator instance with the visibility changed.</returns>
        public virtual Locator SetVisibility(VisibilityOption? visibility)
        {
            var locator = CloneCore();
            locator.Visibility = visibility;
            return locator;
        }

        /// <summary>
        /// Sets whether to wait for the element to be enabled before acting.
        /// </summary>
        /// <param name="value">Whether to wait for enabled.</param>
        /// <returns>A new locator instance with the setting changed.</returns>
        public virtual Locator SetWaitForEnabled(bool value)
        {
            var locator = CloneCore();
            locator._waitForEnabled = value;
            return locator;
        }

        /// <summary>
        /// Sets whether to ensure the element is scrolled into the viewport.
        /// </summary>
        /// <param name="value">Whether to ensure the element is in the viewport.</param>
        /// <returns>A new locator instance with the setting changed.</returns>
        public virtual Locator SetEnsureElementIsInTheViewport(bool value)
        {
            var locator = CloneCore();
            locator._ensureElementIsInTheViewport = value;
            return locator;
        }

        /// <summary>
        /// Sets whether to wait for a stable bounding box before acting.
        /// </summary>
        /// <param name="value">Whether to wait for a stable bounding box.</param>
        /// <returns>A new locator instance with the setting changed.</returns>
        public virtual Locator SetWaitForStableBoundingBox(bool value)
        {
            var locator = CloneCore();
            locator._waitForStableBoundingBox = value;
            return locator;
        }

        /// <summary>
        /// Clones the locator.
        /// </summary>
        /// <returns>A new locator with the same options.</returns>
        public Locator Clone()
        {
            return CloneCore();
        }

        /// <summary>
        /// Creates a new locator that filters elements using the provided predicate.
        /// If the predicate does not match, the locator will retry.
        /// </summary>
        /// <param name="predicate">A JavaScript function expression that takes an element and returns a boolean.</param>
        /// <param name="args">Additional serializable values or handles forwarded to the predicate after the element.</param>
        /// <returns>A new locator that filters based on the predicate.</returns>
        public Locator Filter(string predicate, params object[] args)
        {
            return new FilteredLocator(this, predicate, args);
        }

        /// <summary>
        /// Maps the locator using the provided mapper.
        /// </summary>
        /// <param name="mapper">A JavaScript function expression that transforms the element.</param>
        /// <param name="args">Additional serializable values or handles forwarded to the mapper after the element.</param>
        /// <returns>A new locator that maps the element.</returns>
        public Locator Map(string mapper, params object[] args)
        {
            return new MappedLocator(this, mapper, args);
        }

        /// <summary>
        /// Creates a new locator that filters elements using a handle-based predicate.
        /// If the predicate does not match, the locator will retry.
        /// </summary>
        /// <param name="predicate">A function that takes a handle and returns whether it matches.</param>
        /// <returns>A new locator that filters based on the predicate.</returns>
        public Locator FilterHandle(Func<IJSHandle, Task<bool>> predicate)
        {
            return new HandleFilteredLocator(this, predicate);
        }

        /// <summary>
        /// Maps the locator using a handle-based mapper.
        /// </summary>
        /// <param name="mapper">A function that takes a handle and returns a new handle.</param>
        /// <returns>A new locator that maps the element.</returns>
        public Locator MapHandle(Func<IJSHandle, Task<IJSHandle>> mapper)
        {
            return new HandleMappedLocator(this, mapper);
        }

        /// <summary>
        /// Waits for the locator to get a handle from the page.
        /// </summary>
        /// <param name="options">Optional action options.</param>
        /// <returns>A task that resolves to a handle for the located element.</returns>
        public async Task<IJSHandle> WaitHandleAsync(LocatorActionOptions options = null)
        {
            return await RunWithRetryAsync(
                    ct => WaitHandleCoreAsync(options, ct),
                    options?.CancellationToken ?? default
                )
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Waits for the locator to get a value from the page.
        /// Note this requires the value to be JSON-serializable.
        /// </summary>
        /// <typeparam name="T">The type of the return value.</typeparam>
        /// <param name="options">Optional action options.</param>
        /// <returns>A task that resolves to the serialized value.</returns>
        public async Task<T> WaitAsync<T>(LocatorActionOptions options = null)
        {
            var handle = await WaitHandleAsync(options).ConfigureAwait(false);

            if (handle == null)
            {
                return default;
            }

            try
            {
                return await handle.JsonValueAsync<T>().ConfigureAwait(false);
            }
            finally
            {
                await handle.DisposeAsync().ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Waits for the locator to locate an element.
        /// </summary>
        /// <param name="options">Optional action options.</param>
        /// <returns>A task that completes when the element is located.</returns>
        public async Task WaitAsync(LocatorActionOptions options = null)
        {
            var handle = await WaitHandleAsync(options).ConfigureAwait(false);

            if (handle != null)
            {
                await handle.DisposeAsync().ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Clicks the located element.
        /// </summary>
        /// <param name="options">Optional click options.</param>
        /// <returns>A task that completes when the click is performed.</returns>
        public Task ClickAsync(LocatorClickOptions options = null)
        {
            return PerformActionAsync(
                async (handle, ct) =>
                {
                    var clickOptions = new ClickOptions
                    {
                        Button = options?.Button ?? MouseButton.Left,
                        Count = options?.Count ?? 1,
                        Delay = options?.Delay ?? 0,
                        OffSet = options?.OffSet,
                    };
                    await handle.ClickAsync(clickOptions).ConfigureAwait(false);
                },
                true,
                options?.CancellationToken ?? default
            );
        }

        /// <summary>
        /// Hovers over the located element.
        /// </summary>
        /// <param name="options">Optional action options.</param>
        /// <returns>A task that completes when the hover is performed.</returns>
        public Task HoverAsync(LocatorActionOptions options = null)
        {
            return PerformActionAsync(
                async (handle, ct) => await handle.HoverAsync().ConfigureAwait(false),
                false,
                options?.CancellationToken ?? default
            );
        }

        /// <summary>
        /// Scrolls the located element.
        /// </summary>
        /// <param name="options">Optional scroll options.</param>
        /// <returns>A task that completes when the scroll is performed.</returns>
        public Task ScrollAsync(LocatorScrollOptions options = null)
        {
            return PerformActionAsync(
                async (handle, ct) =>
                {
                    await handle
                        .EvaluateFunctionAsync(
                            @"(el, scrollTop, scrollLeft) => {
                            if (scrollTop !== undefined) { el.scrollTop = scrollTop; }
                            if (scrollLeft !== undefined) { el.scrollLeft = scrollLeft; }
                        }",
                            options?.ScrollTop,
                            options?.ScrollLeft
                        )
                        .ConfigureAwait(false);
                },
                false,
                options?.CancellationToken ?? default
            );
        }

        /// <summary>
        /// Fills the located element with the provided value. The type of the element is
        /// determined at runtime and the appropriate fill-out method is chosen based on the type.
        /// <c>contenteditable</c>, select, textarea and input elements are supported.
        /// For checkboxes, radio buttons and switches use <see cref="FillAsync(bool, LocatorActionOptions)"/>.
        /// On those elements an empty string requests the unchecked state and any other string the
        /// checked state. A checked native radio button stays checked.
        /// </summary>
        /// <param name="value">The value to fill.</param>
        /// <param name="options">Optional action options.</param>
        /// <returns>A task that completes when the fill is performed.</returns>
        public Task FillAsync(string value, LocatorActionOptions options = null) =>
            FillCoreAsync(value, options);

        /// <summary>
        /// Fills the located element with the provided value, like
        /// <see cref="FillAsync(string, LocatorActionOptions)"/>, with options specific to filling.
        /// </summary>
        /// <param name="value">The value to fill.</param>
        /// <param name="options">Fill options.</param>
        /// <returns>A task that completes when the fill is performed.</returns>
        public Task FillAsync(string value, LocatorFillOptions options) =>
            FillCoreAsync(value, options);

        /// <summary>
        /// Sets the checked state of the located checkbox, radio button or switch by clicking it. Native inputs and
        /// elements with the <c>checkbox</c>, <c>radio</c> or <c>switch</c> role are supported.
        /// The element is clicked only when its state differs from <paramref name="value"/>.
        /// An element in the mixed (indeterminate) state is clicked once.
        /// The resulting state is not verified. Clicking a checked native radio button does not
        /// uncheck it, so <c>false</c> leaves it checked and the call still succeeds.
        /// </summary>
        /// <param name="value">Whether the element should be checked.</param>
        /// <param name="options">Optional action options.</param>
        /// <returns>A task that completes when the fill is performed.</returns>
        public Task FillAsync(bool value, LocatorActionOptions options = null) =>
            FillCoreAsync(value, options);

        /// <summary>
        /// Marks a handle passed to <see cref="IElementHandle.AsLocator"/> as owned by the caller.
        /// </summary>
        /// <param name="handle">The caller's handle.</param>
        internal static void AddCallerOwnedHandle(IJSHandle handle) =>
            _callerOwnedHandles.GetValue(handle, _ => new object());

        /// <summary>
        /// Disposes the handle unless the caller owns it. Locator composition, retry cleanup and
        /// failed actions go through here. As upstream, a failed filter still disposes the handle,
        /// and so do <c>WaitAsync</c> and <c>WaitAsync&lt;T&gt;</c>.
        /// </summary>
        /// <param name="handle">A handle returned by <see cref="WaitHandleCoreAsync"/>.</param>
        /// <returns>A task that completes when the handle is disposed.</returns>
        internal static async Task DisposeIfOwnedAsync(IJSHandle handle)
        {
            if (_callerOwnedHandles.TryGetValue(handle, out _))
            {
                return;
            }

            try
            {
                await handle.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Mirrors upstream's `handle.dispose().catch(log)`: do not mask the original error.
            }
        }

        /// <summary>
        /// Copies options from another locator.
        /// </summary>
        /// <param name="other">The locator to copy options from.</param>
        internal Locator CopyOptions(Locator other)
        {
            Timeout = other.Timeout;
            Visibility = other.Visibility;
            _waitForEnabled = other._waitForEnabled;
            _ensureElementIsInTheViewport = other._ensureElementIsInTheViewport;
            _waitForStableBoundingBox = other._waitForStableBoundingBox;
            return this;
        }

        /// <summary>
        /// Creates a copy of this locator (upstream <c>_clone</c>).
        /// </summary>
        /// <returns>A new locator with the same options.</returns>
        internal abstract Locator CloneCore();

        /// <summary>
        /// Waits for the element and returns a handle.
        /// </summary>
        /// <param name="options">Optional action options.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that resolves to a handle for the located element.</returns>
        internal abstract Task<IJSHandle> WaitHandleCoreAsync(
            LocatorActionOptions options,
            CancellationToken cancellationToken
        );

        private static async Task WaitForStableBoundingBoxAsync(IElementHandle handle)
        {
            var result = await handle
                .EvaluateFunctionAsync<bool>(
                    @"(element) => {
                    return new Promise(resolve => {
                        window.requestAnimationFrame(() => {
                            const rect1 = element.getBoundingClientRect();
                            window.requestAnimationFrame(() => {
                                const rect2 = element.getBoundingClientRect();
                                resolve(
                                    rect1.x === rect2.x && rect1.y === rect2.y &&
                                    rect1.width === rect2.width && rect1.height === rect2.height
                                );
                            });
                        });
                    });
                }"
                )
                .ConfigureAwait(false);

            if (!result)
            {
                throw new PuppeteerException("Bounding box is not stable.");
            }
        }

        private static async Task FillDirectlyAsync(IElementHandle handle, string value)
        {
            await handle.FocusAsync().ConfigureAwait(false);
            await handle
                .EvaluateFunctionAsync(
                    @"(input, value) => {
                    const element = input;
                    const currentValue = element.isContentEditable
                        ? element.innerText
                        : element.value;
                    if (currentValue === value) {
                        return;
                    }
                    if (element.isContentEditable) {
                        element.innerText = value;
                    } else {
                        element.value = value;
                    }
                    element.dispatchEvent(new Event('input', {bubbles: true}));
                    element.dispatchEvent(new Event('change', {bubbles: true}));
                }",
                    value
                )
                .ConfigureAwait(false);
        }

        private static async Task ToggleIfNeededAsync(IElementHandle handle, bool value)
        {
            var currentState = await handle
                .EvaluateFunctionAsync<string>(
                    @"(toggleEl) => {
                    if (toggleEl.indeterminate || toggleEl.getAttribute('aria-checked') === 'mixed') {
                        return 'mixed';
                    }
                    return String(toggleEl.checked || toggleEl.getAttribute('aria-checked') === 'true');
                }"
                )
                .ConfigureAwait(false);

            if (currentState == "mixed" || currentState == "true" != value)
            {
                await handle.ClickAsync().ConfigureAwait(false);
            }
        }

        private Task FillCoreAsync(object value, LocatorActionOptions options)
        {
            // The type is checked at run time so that fill options held as LocatorActionOptions still apply.
            var typingThreshold = (options as LocatorFillOptions)?.TypingThreshold ?? 100;

            return PerformActionAsync(
                async (handle, ct) =>
                {
                    var inputType = await handle
                        .EvaluateFunctionAsync<string>(
                            @"(el, newValue) => {
                            if (el instanceof HTMLSelectElement) {
                                if (!Array.from(el.options).some(option => option.value === newValue)) {
                                    throw new Error(`Element has no option with the value ""${newValue}"".`);
                                }
                                return 'select';
                            }
                            if (el instanceof HTMLTextAreaElement) {
                                if (el.readOnly) throw new Error('Element is read-only.');
                                return 'typeable-input';
                            }
                            if (el instanceof HTMLInputElement) {
                                if (el.type === 'checkbox' || el.type === 'radio') return 'checkable-input';
                                if (el.readOnly && ['text','search','url','tel','email','password','number','date','month','week','time','datetime-local'].includes(el.type)) {
                                    throw new Error('Element is read-only.');
                                }
                                if (el.type !== 'file' && String(newValue) !== '') {
                                    const probe = document.createElement('input');
                                    probe.type = el.type;
                                    probe.value = String(newValue);
                                    if (probe.value === '') {
                                        throw new Error(`Element did not accept the value ""${newValue}"".`);
                                    }
                                }
                                if (new Set(['textarea','text','url','tel','search','password','number','email']).has(el.type))
                                    return 'typeable-input';
                                else return 'other-input';
                            }
                            switch (el.getAttribute('role')) {
                                case 'checkbox':
                                case 'radio':
                                case 'switch':
                                    return 'checkable-input';
                            }
                            if (el.isContentEditable) return 'contenteditable';
                            return 'unknown';
                        }",
                            value
                        )
                        .ConfigureAwait(false);

                    // Upstream passes `string | boolean` and coerces it with `String(value)`.
                    var text = value is bool boolValue
                        ? (boolValue ? "true" : "false")
                        : (string)value;

                    switch (inputType)
                    {
                        case "checkable-input":
                            var isChecked = value is bool shouldCheck
                                ? shouldCheck
                                : !string.IsNullOrEmpty(text);
                            await ToggleIfNeededAsync(handle, isChecked).ConfigureAwait(false);
                            break;
                        case "select":
                            // A boolean never matches an option, so the check above already threw.
                            await handle.SelectAsync(text).ConfigureAwait(false);
                            break;
                        case "contenteditable":
                        case "typeable-input":
                            if (value is not bool && text.Length < typingThreshold)
                            {
                                var textToType = await handle
                                    .EvaluateFunctionAsync<string>(
                                        @"(input, newValue) => {
                                        const currentValue = input.isContentEditable ? input.innerText : input.value;

                                        if (currentValue === newValue) {
                                            return '';
                                        }

                                        // Clear the input if the current value does not match the filled
                                        // out value. Setting innerText does not move the caret to the
                                        // end, so contenteditable elements are always typed out in full.
                                        if (input.isContentEditable || !newValue.startsWith(currentValue) || !currentValue) {
                                            if (input.isContentEditable) { input.innerText = ''; } else { input.value = ''; }
                                            return newValue;
                                        }

                                        // If the value is partially filled out, only type the rest. Move
                                        // cursor to the end of the common prefix.
                                        input.value = '';
                                        input.value = currentValue;
                                        return newValue.substring(currentValue.length);
                                    }",
                                        text
                                    )
                                    .ConfigureAwait(false);
                                if (!string.IsNullOrEmpty(textToType))
                                {
                                    await handle.TypeAsync(textToType).ConfigureAwait(false);
                                }
                            }
                            else
                            {
                                await FillDirectlyAsync(handle, text).ConfigureAwait(false);
                            }

                            break;
                        case "other-input":
                            await FillDirectlyAsync(handle, text).ConfigureAwait(false);
                            break;
                        default:
                            throw new PuppeteerException("Element cannot be filled out.");
                    }
                },
                true,
                options?.CancellationToken ?? default
            );
        }

        private async Task PerformActionAsync(
            Func<IElementHandle, CancellationToken, Task> action,
            bool waitForEnabled,
            CancellationToken cancellationToken
        )
        {
            await RunWithRetryAsync(
                    async ct =>
                    {
                        var handle = await WaitHandleCoreAsync(null, ct).ConfigureAwait(false);
                        var elementHandle = handle as IElementHandle;

                        if (elementHandle == null)
                        {
                            if (handle != null)
                            {
                                await handle.DisposeAsync().ConfigureAwait(false);
                            }

                            throw new PuppeteerException("Locator did not resolve to an element.");
                        }

                        try
                        {
                            if (EnsureElementIsInTheViewport)
                            {
                                var isInViewport = await elementHandle
                                    .IsIntersectingViewportAsync()
                                    .ConfigureAwait(false);
                                if (!isInViewport)
                                {
                                    await elementHandle.ScrollIntoViewAsync().ConfigureAwait(false);
                                }
                            }

                            if (WaitForStableBoundingBox)
                            {
                                await WaitForStableBoundingBoxAsync(elementHandle)
                                    .ConfigureAwait(false);
                            }

                            if (waitForEnabled && WaitForEnabled)
                            {
                                await WaitForEnabledAsync(elementHandle).ConfigureAwait(false);
                            }

                            Action?.Invoke(this, EventArgs.Empty);

                            await action(elementHandle, ct).ConfigureAwait(false);
                            return handle;
                        }
                        catch
                        {
                            await DisposeIfOwnedAsync(handle).ConfigureAwait(false);

                            throw;
                        }
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        private async Task<IJSHandle> RunWithRetryAsync(
            Func<CancellationToken, Task<IJSHandle>> operation,
            CancellationToken cancellationToken
        )
        {
            // timeoutCts/linkedCts still give each attempt a token that aborts in-flight CDP calls
            // promptly on timeout, which RetryAndRaceWithSignalAndTimer's own timeout branch (below)
            // cannot do by itself - it only stops listening to the losing attempt, it doesn't cancel it.
            // The two timers race independently: if linkedCts's timeoutCts fires a moment before the
            // combinator's own timer, the in-flight operation throws OperationCanceledException, which
            // Retry() treats as just another retryable error and immediately attempts again - wasting at
            // most one RetryDelay before the combinator's own timer wins the race and produces the real
            // TimeoutException. Acceptable: it only affects Timeout()-vs-Timeout() jitter, never allows
            // retries to continue indefinitely past the deadline.
            using var timeoutCts =
                Timeout > 0 ? new CancellationTokenSource(Timeout) : new CancellationTokenSource();

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                timeoutCts.Token,
                cancellationToken
            );

            var linkedToken = linkedCts.Token;
            Exception lastError = null;

            // The timeout and cancellation exceptions only tell when the locator gave up,
            // so keep why the last attempt failed. Attempts that fail because the locator
            // already gave up are not recorded.
            async Task<IJSHandle> AttemptAsync()
            {
                try
                {
                    return await operation(linkedToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (!linkedToken.IsCancellationRequested)
                {
                    lastError = ex;
                    throw;
                }
            }

            try
            {
                return await Observable
                    .Defer(() => Observable.From(AttemptAsync()))
                    .RetryAndRaceWithSignalAndTimer(
                        Timeout > 0 ? TimeSpan.FromMilliseconds(Timeout) : TimeSpan.Zero,
                        causeFactory: null,
                        retryDelay: TimeSpan.FromMilliseconds(RetryDelay),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException($"Timed out after waiting {Timeout}ms", lastError);
            }
            catch (OperationCanceledException)
            {
                // Retry() never lets the retried operation's own OperationCanceledException (e.g. from
                // linkedCts's internal timeout) escape - it just retries. So any OperationCanceledException
                // reaching here can only have come from the combinator's cancellationToken race branch,
                // i.e. genuine caller cancellation. Rethrow with the caller's token attached, matching what
                // callers of the pre-ReactiveExtensionsSharp implementation could already rely on.
                throw new OperationCanceledException(
                    "The operation was canceled.",
                    lastError,
                    cancellationToken
                );
            }
        }

        private async Task WaitForEnabledAsync(IElementHandle handle)
        {
            var isEnabled = await handle
                .EvaluateFunctionAsync<bool>(
                    @"(element) => {
                    if (!(element instanceof HTMLElement)) {
                        return true;
                    }
                    const isNativeFormControl = [
                        'BUTTON',
                        'INPUT',
                        'SELECT',
                        'TEXTAREA',
                        'OPTION',
                        'OPTGROUP',
                    ].includes(element.nodeName);
                    // `:disabled` also covers controls in a disabled <fieldset>.
                    return !isNativeFormControl || !element.matches(':disabled');
                }"
                )
                .ConfigureAwait(false);

            if (!isEnabled)
            {
                throw new PuppeteerException("Element is disabled.");
            }
        }
    }
}
