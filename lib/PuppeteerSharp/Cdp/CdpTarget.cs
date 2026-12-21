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

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;

namespace PuppeteerSharp.Cdp;

/// <inheritdoc />
public class CdpTarget : Target
{
    // Pages for which this target is the tab target. A page keeps its tab target for its whole life,
    // but its primary target can change, for example when a prerendered page activates.
    private readonly ConcurrentSet<CdpPage> _tabPages = [];
    private TaskCompletionSource<bool> _closeOperation;
    private CdpTarget _parentTarget;

    internal CdpTarget(
        TargetInfo targetInfo,
        CdpCDPSession session,
        CdpBrowserContext context,
        ITargetManager targetManager,
        Func<bool, Task<CDPSession>> sessionFactory,
        CdpTarget parentTarget = null
    )
    {
        _parentTarget = parentTarget;
        TargetInfo = targetInfo;
        Session = session;
        BrowserContext = context;
        TargetManager = targetManager;
        SessionFactory = sessionFactory;

        if (session != null)
        {
            session.Target = this;
        }

        Initialize();
    }

    /// <inheritdoc/>
    public override string Url
    {
        get
        {
            // Chrome doesn't report URL changes of tab targets on navigations, so read the URL of the content.
            if (Type == TargetType.Tab && PrimaryChildTarget()?.Url is { Length: > 0 } url)
            {
                return url;
            }

            return TargetInfo.Url;
        }
    }

    /// <inheritdoc/>
    public override TargetType Type => TargetInfo.Type;

    /// <summary>
    /// Gets the target identifier.
    /// </summary>
    /// <value>The target identifier.</value>
    public string TargetId => TargetInfo.TargetId;

    /// <inheritdoc/>
    public override string Subtype =>
        string.IsNullOrEmpty(TargetInfo.Subtype) ? null : TargetInfo.Subtype;

    /// <inheritdoc/>
    public override bool IsUnloaded => Type == TargetType.Tab && Subtype == "unloaded";

    /// <inheritdoc/>
    public override ITarget Parent => _parentTarget;

    /// <inheritdoc/>
    public override ITarget Opener =>
        TargetInfo.OpenerId != null
            ? CdpBrowser.TargetManager.GetAvailableTargets().GetValueOrDefault(TargetInfo.OpenerId)
            : null;

    internal Task<InitializationStatus> InitializedTask => InitializedTaskWrapper.Task;

    internal TaskCompletionSource<InitializationStatus> InitializedTaskWrapper { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task CloseTask => CloseTaskWrapper.Task;

    internal TaskCompletionSource<bool> CloseTaskWrapper { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Func<bool, Task<CDPSession>> SessionFactory { get; private set; }

    internal ITargetManager TargetManager { get; }

    internal bool IsInitialized { get; set; }

    internal override Browser Browser => BrowserContext.Browser;

    internal override BrowserContext BrowserContext { get; }

    internal TargetInfo TargetInfo { get; set; }

    internal CDPSession Session { get; private set; }

    internal CdpBrowser CdpBrowser => Browser as CdpBrowser;

    /// <summary>
    /// Guards the state shared between <see cref="CloseAsync"/> and the targets that attach sessions.
    /// </summary>
    private protected object CloseLock { get; } = new();

    /// <summary>
    /// Whether <see cref="CloseAsync"/> is closing the target. Read it while holding <see cref="CloseLock"/>.
    /// </summary>
    private protected bool IsClosing => _closeOperation != null;

    /// <inheritdoc/>
    public override async Task<IPage> PageAsync()
    {
        if (Type == TargetType.Tab)
        {
            var child = PrimaryChildTarget();
            return child == null ? null : await child.PageAsync().ConfigureAwait(false);
        }

        return null;
    }

    /// <inheritdoc/>
    public override async Task<IPage> AsPageAsync()
    {
        if (Type == TargetType.Tab)
        {
            // Force a page for the content of the tab, like AsPageAsync() does for
            // other targets. The child can be a target that PageAsync() ignores.
            var child = PrimaryChildTarget();
            if (child == null)
            {
                throw new PuppeteerException("The tab target has no page.");
            }

            return await child.AsPageAsync().ConfigureAwait(false);
        }

        if (Subtype == "prerender")
        {
            throw new PuppeteerException("Cannot create a page for a prerender target.");
        }

        AdoptExistingPage();
        if (Session == null)
        {
            var session = (CdpCDPSession)await CreateCDPSessionAsync().ConfigureAwait(false);
            return await CdpPage.CreateAsync(session, this, null).ConfigureAwait(false);
        }

        return await CdpPage.CreateAsync((CdpCDPSession)Session, this, null).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task<ICDPSession> CreateCDPSessionAsync()
    {
        var session = await SessionFactory(false).ConfigureAwait(false);
        session.Target = this;

        // Worker-type sessions buffer their early method-events until flushed (see
        // CDPSession.BufferEarlyMessages), so an internal consumer that subscribes right after
        // attaching (e.g. CdpWebWorker) doesn't lose Chrome's replayed init events. This public
        // API returns the session before the caller has a chance to subscribe, so there is no
        // "internal listener" to protect here; flush immediately so future events (e.g.
        // Debugger.scriptParsed) reach the caller's MessageReceived handler instead of sitting in
        // the buffer forever.
        session.FlushEarlyMessages();
        return session;
    }

    /// <inheritdoc/>
    public override async Task CloseAsync()
    {
        // Chrome closes the whole page when it closes the target of a frame.
        if (TargetInfo.Type == TargetType.IFrame)
        {
            throw new PuppeteerException("The target of a frame does not support closing");
        }

        // Concurrent calls share one close operation, because a second
        // `Target.closeTarget` fails if the target is already gone.
        TaskCompletionSource<bool> operation;
        var isNewOperation = false;
        lock (CloseLock)
        {
            // Checked under the lock, so that a close which another thread just finished
            // is not started again.
            if (CloseTask.IsCompleted)
            {
                return;
            }

            if (_closeOperation == null)
            {
                _closeOperation = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously
                );
                isNewOperation = true;
            }

            operation = _closeOperation;
        }

        if (isNewOperation)
        {
            _ = CloseInternalAsync(operation);
        }

        await operation.Task.ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task<IPage> LoadAsync(LoadTargetOptions options = null)
    {
        if (Type != TargetType.Tab)
        {
            throw new PuppeteerException("Only tab targets can be loaded.");
        }

        var browser = CdpBrowser;
        if (CloseTask.IsCompleted || !browser.IsConnected)
        {
            throw new TargetClosedException("Target closed");
        }

        var existingChild = PrimaryChildTarget();
        if (existingChild != null)
        {
            return await GetPageOfLoadedChildAsync(existingChild).ConfigureAwait(false);
        }

        var timeout = options?.Timeout ?? 30_000;
        var cancellationToken = options?.CancellationToken ?? default;
        cancellationToken.ThrowIfCancellationRequested();
        var startTime = Stopwatch.StartNew();

        var childTarget = new TaskCompletionSource<CdpTarget>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        void OnTargetEvent(object sender, TargetChangedArgs e)
        {
            if (e.Target is CdpTarget { Subtype: null } target && target.Parent == this)
            {
                childTarget.TrySetResult(target);
            }
        }

        void OnClosed() => childTarget.TrySetException(new TargetClosedException("Target closed"));

        void OnDisconnected(object sender, EventArgs e) => OnClosed();

        using var timeoutSource = new CancellationTokenSource();
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token
        );
        using var registration = linkedSource.Token.Register(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                childTarget.TrySetCanceled(cancellationToken);
            }
            else
            {
                childTarget.TrySetException(
                    new TimeoutException($"Timeout of {timeout} ms exceeded")
                );
            }
        });

        browser.TargetCreated += OnTargetEvent;
        browser.TargetChanged += OnTargetEvent;
        browser.Disconnected += OnDisconnected;
        try
        {
            _ = CloseTask.ContinueWith(
                _ => OnClosed(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );

            if (timeout > 0)
            {
                timeoutSource.CancelAfter(timeout);
            }

            // The target could have been closed or the child could have appeared while subscribing.
            if (CloseTask.IsCompleted || !browser.IsConnected)
            {
                OnClosed();
            }
            else if (PrimaryChildTarget() is { } child)
            {
                childTarget.TrySetResult(child);
            }
            else
            {
                _ = browser
                    .LoadTargetAsync(TargetId)
                    .ContinueWith(
                        task => childTarget.TrySetException(task.Exception!.InnerExceptions),
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted
                            | TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
            }

            var loadedChild = await childTarget.Task.ConfigureAwait(false);
            var page =
                await loadedChild.PageAsync().ConfigureAwait(false) as CdpPage
                ?? throw new PuppeteerException("Failed to create a page for the tab target.");

            await WaitForInitialNavigationAsync(
                    loadedChild,
                    page,
                    options?.WaitUntil,
                    timeout == 0 ? 0 : Math.Max(1, timeout - (int)startTime.ElapsedMilliseconds),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return page;
        }
        finally
        {
            browser.TargetCreated -= OnTargetEvent;
            browser.TargetChanged -= OnTargetEvent;
            browser.Disconnected -= OnDisconnected;
        }
    }

    internal virtual void AdoptExistingPage() { }

    internal void AddTabPage(CdpPage page) => _tabPages.Add(page);

    internal void RemoveTabPage(CdpPage page) => _tabPages.Remove(page);

    /// <summary>
    /// If an open page already uses this target as its primary target, returns that page.
    /// This happens when a prerendered target activates: the page stays the same, but its
    /// primary target changes to this target. Chrome detaches the old primary target before it
    /// activates the prerendered target, so the old target cannot give its page to this target.
    /// </summary>
    /// <returns>The page that uses this target as its primary target, if any.</returns>
    internal CdpPage FindExistingPage() =>
        _parentTarget?._tabPages.FirstOrDefault(page => !page.IsClosed && page.Target == this);

    /// <summary>
    /// For a tab target, returns the child target that shows the content of the tab: the child
    /// without a subtype. Prerendered children have the <c>"prerender"</c> subtype.
    /// </summary>
    /// <returns>The child target that shows the content of the tab.</returns>
    internal CdpTarget PrimaryChildTarget() =>
        ((ITarget)this)
            .ChildTargets.OfType<CdpTarget>()
            .FirstOrDefault(child => child.Subtype == null);

    internal void SetParentTarget(CdpTarget parent) => _parentTarget ??= parent;

    internal void SetSession(CdpCDPSession session)
    {
        Session = session;
        session.Target = this;
    }

    internal void TargetInfoChanged(TargetInfo targetInfo)
    {
        TargetInfo = targetInfo;
        CheckIfInitialized();
    }

    /// <summary>
    /// Initializes the target.
    /// </summary>
    internal virtual void Initialize()
    {
        IsInitialized = true;
        InitializedTaskWrapper.TrySetResult(InitializationStatus.Success);
    }

    /// <summary>
    /// Returns the sessions that Puppeteer keeps attached to the target.
    /// </summary>
    /// <returns>A task that returns the attached sessions.</returns>
    internal virtual Task<IReadOnlyCollection<CdpCDPSession>> AttachedSessionsAsync() =>
        Task.FromResult(TargetManager.GetAttachedSessions(TargetId));

    /// <summary>
    /// Check is the target is not initialized.
    /// </summary>
    protected internal virtual void CheckIfInitialized()
    {
        IsInitialized = true;
        InitializedTaskWrapper.TrySetResult(InitializationStatus.Success);
    }

    private static async Task DetachAsync(CdpCDPSession session)
    {
        if (session.Detached)
        {
            return;
        }

        // `DetachAsync()` sends the command on the connection, which fails for a session
        // attached through a page. There is no parent connection if the parent session is
        // already gone.
        var parentConnection = session.ParentConnection;
        if (parentConnection == null)
        {
            return;
        }

        try
        {
            await parentConnection
                .SendAsync(
                    "Target.detachFromTarget",
                    new TargetDetachFromTargetRequest { SessionId = session.Id }
                )
                .ConfigureAwait(false);
        }
        catch (Exception) when (session.Detached)
        {
            // Chrome might have detached the session already, for example because
            // its page closed.
        }
    }

    private static async Task<IPage> GetPageOfLoadedChildAsync(CdpTarget child) =>
        await child.PageAsync().ConfigureAwait(false)
        ?? throw new PuppeteerException("Failed to create a page for the tab target.");

    private async Task WaitForInitialNavigationAsync(
        CdpTarget child,
        CdpPage page,
        WaitUntilNavigation[] waitUntil,
        int timeout,
        CancellationToken cancellationToken
    )
    {
        bool IsClosed() =>
            CloseTask.IsCompleted
            || child.CloseTask.IsCompleted
            || !CdpBrowser.IsConnected
            || page.IsClosed;

        if (IsClosed())
        {
            throw new TargetClosedException("Target closed");
        }

        var mainFrame = (CdpFrame)page.MainFrame;
        using var watcher = new LifecycleWatcher(
            mainFrame.FrameManager.NetworkManager,
            mainFrame,
            waitUntil,
            timeout,
            cancellationToken
        );

        var closed = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        void OnDisconnected(object sender, EventArgs e) => closed.TrySetResult(true);

        _ = CloseTask.ContinueWith(
            _ => closed.TrySetResult(true),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        var navigationTask = string.IsNullOrEmpty(mainFrame.LoaderId)
            ? watcher.NewDocumentNavigationTask
            : watcher.LifecycleTask;

        CdpBrowser.Disconnected += OnDisconnected;
        try
        {
            if (!CdpBrowser.IsConnected)
            {
                closed.TrySetResult(true);
            }

            var task = await Task.WhenAny(watcher.TerminationTask, closed.Task, navigationTask)
                .ConfigureAwait(false);
            if (task == closed.Task)
            {
                throw new TargetClosedException("Target closed");
            }

            await task.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not TargetClosedException && IsClosed())
        {
            throw new TargetClosedException("Target closed");
        }
        finally
        {
            CdpBrowser.Disconnected -= OnDisconnected;
        }
    }

    private async Task CloseInternalAsync(TaskCompletionSource<bool> operation)
    {
        try
        {
            await CdpBrowser.CloseTargetAsync(TargetId).ConfigureAwait(false);

            if (TargetInfo.Type == TargetType.ServiceWorker)
            {
                // Chrome reports a closed service worker as destroyed only after the
                // sessions attached to it detach.
                var sessions = await AttachedSessionsAsync().ConfigureAwait(false);
                await Task.WhenAll(sessions.Select(DetachAsync)).ConfigureAwait(false);
            }

            await CloseTask.ConfigureAwait(false);
            EndCloseOperation();
            operation.TrySetResult(true);
        }
        catch (Exception ex)
        {
            EndCloseOperation();
            operation.TrySetException(ex);
        }
    }

    private void EndCloseOperation()
    {
        lock (CloseLock)
        {
            _closeOperation = null;
        }
    }
}
