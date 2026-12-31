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
using WebDriverBiDi.BrowsingContext;

namespace PuppeteerSharp.Bidi.Core;

internal class Navigation
{
    private readonly BrowsingContext _browsingContext;
    private readonly HashSet<string> _committedNavigations = [];
    private readonly List<Action> _disposables = [];
    private Navigation _navigation;
    private Request _request;

    private Navigation(BrowsingContext browsingContext, string id)
    {
        _browsingContext = browsingContext;
        Id = id;
    }

    public event EventHandler Committed;

    public event EventHandler<NavigationEventArgs> Failed;

    public event EventHandler<NavigationEventArgs> Fragment;

    public event EventHandler<NavigationEventArgs> Aborted;

    public event EventHandler<RequestEventArgs> RequestCreated;

    public string Id { get; private set; }

    public Request Request
    {
        get
        {
            var request = _request
                ?? (Id != null ? _browsingContext.GetNavigationRequest(Id) : null);
            return request?.LastRedirect ?? request;
        }
    }

    public Session Session => _browsingContext.UserContext.Browser.Session;

    public bool IsDisposed { get; private set; }

    // We have some race conditions puppeteer doesn't have.
    // We might receive a fragment before the BidiFrame sets up the listener.
    public bool FragmentReceived { get; set; }

    internal Navigation NestedNavigation => _navigation;

    public static Navigation From(BrowsingContext context, string id = null)
    {
        var navigation = new Navigation(context, id);
        navigation.Initialize();
        return navigation;
    }

    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        IsDisposed = true;

        foreach (var disposable in _disposables)
        {
            disposable();
        }

        _disposables.Clear();
    }

    protected virtual void OnFailed(NavigationEventArgs e) => Failed?.Invoke(this, e);

    private void Initialize()
    {
        if (Id != null && _browsingContext.GetNavigationRequest(Id) is { } navigationRequest)
        {
            SetRequest(navigationRequest);
        }

        void OnContextClosed(object sender, ClosedEventArgs args)
        {
            OnFailed(new NavigationEventArgs(_browsingContext.Url));
            Dispose();
        }

        void OnContextRequest(object sender, RequestEventArgs args)
        {
            // If a request with a navigation ID comes in, then the navigation ID is
            // for this navigation.
            if (args.Request.Navigation == null || !Matches(args.Request.Navigation))
            {
                return;
            }

            SetRequest(args.Request);
        }

        _browsingContext.Closed += OnContextClosed;
        _browsingContext.Request += OnContextRequest;
        _disposables.Add(() => _browsingContext.Closed -= OnContextClosed);
        _disposables.Add(() => _browsingContext.Request -= OnContextRequest);

        var session = Session;
        session.BrowsingContextNavigationStarted += OnSessionNavigationStarted;
        session.BrowsingContextDomContentLoaded += OnSessionPageLoaded;
        session.BrowsingContextLoad += OnSessionPageLoaded;
        session.BrowsingContextNavigationCommitted += OnSessionNavigationCommitted;
        session.BrowsingContextFragmentNavigated += OnSessionFragmentNavigated;
        session.BrowsingContextNavigationFailed += OnSessionNavigationFailed;
        session.BrowsingContextNavigationAborted += OnSessionNavigationAborted;

        _disposables.Add(() =>
        {
            session.BrowsingContextNavigationStarted -= OnSessionNavigationStarted;
            session.BrowsingContextDomContentLoaded -= OnSessionPageLoaded;
            session.BrowsingContextLoad -= OnSessionPageLoaded;
            session.BrowsingContextNavigationCommitted -= OnSessionNavigationCommitted;
            session.BrowsingContextFragmentNavigated -= OnSessionFragmentNavigated;
            session.BrowsingContextNavigationFailed -= OnSessionNavigationFailed;
            session.BrowsingContextNavigationAborted -= OnSessionNavigationAborted;
        });
    }

    private void SetRequest(Request request)
    {
        _request = request.LastRedirect ?? request;
        OnRequestCreated(_request);
    }

    private void OnSessionNavigationStarted(
        object sender,
        WebDriverBiDi.BrowsingContext.NavigationEventArgs args
    )
    {
        if (args.BrowsingContextId != _browsingContext.Id || _navigation is { IsDisposed: false })
        {
            return;
        }

        var nested = From(_browsingContext, args.NavigationId);
        _navigation = nested;

        void OnNestedCommitted(object source, EventArgs e)
        {
            nested.Committed -= OnNestedCommitted;
            OnCommitted();
            Dispose();
        }

        nested.Committed += OnNestedCommitted;
        _disposables.Add(() => nested.Committed -= OnNestedCommitted);
    }

    private void OnSessionFragmentNavigated(
        object sender,
        WebDriverBiDi.BrowsingContext.NavigationEventArgs args
    ) => HandleNavigation(args, () => OnFragment(new NavigationEventArgs(args.Url)));

    private void OnSessionNavigationFailed(
        object sender,
        WebDriverBiDi.BrowsingContext.NavigationEventArgs args
    ) => HandleNavigation(args, () => OnFailed(new NavigationEventArgs(args.Url)));

    private void OnSessionNavigationAborted(
        object sender,
        WebDriverBiDi.BrowsingContext.NavigationEventArgs args
    ) => HandleNavigation(args, () => OnAborted(new NavigationEventArgs(args.Url)));

    private void HandleNavigation(
        WebDriverBiDi.BrowsingContext.NavigationEventArgs args,
        Action action
    )
    {
        // Skip if this navigation is already disposed
        if (IsDisposed)
        {
            return;
        }

        if (args.BrowsingContextId != _browsingContext.Id || !Matches(args.NavigationId))
        {
            return;
        }

        action();
        Dispose();
    }

    private void OnFragment(NavigationEventArgs args)
    {
        FragmentReceived = true;
        Fragment?.Invoke(this, args);
    }

    private void OnAborted(NavigationEventArgs args) => Aborted?.Invoke(this, args);

    private void OnCommitted() => Committed?.Invoke(this, EventArgs.Empty);

    private void OnSessionNavigationCommitted(
        object sender,
        WebDriverBiDi.BrowsingContext.NavigationEventArgs e
    )
    {
        if (e.BrowsingContextId != _browsingContext.Id || e.NavigationId == null)
        {
            return;
        }

        // Record the commit even if it does not match this navigation. A
        // nested navigation can commit and then finish this navigation.
        lock (_committedNavigations)
        {
            _committedNavigations.Add(e.NavigationId);
        }

        if (!Matches(e.NavigationId))
        {
            return;
        }

        OnCommitted();
        Dispose();
    }

    private void OnSessionPageLoaded(
        object sender,
        WebDriverBiDi.BrowsingContext.NavigationEventArgs e
    )
    {
        bool committed;
        lock (_committedNavigations)
        {
            committed = e.NavigationId != null && _committedNavigations.Contains(e.NavigationId);
        }

        // Lifecycle events that come before the commit are from the
        // previous document. Browsers can report them with the ID of the
        // new navigation (e.g. the error page of a failed navigation).
        if (
            e.BrowsingContextId != _browsingContext.Id
            || e.NavigationId == null
            || !committed
            || !Matches(e.NavigationId)
        )
        {
            return;
        }

        Dispose();
    }

    private void OnRequestCreated(Request request) =>
        RequestCreated?.Invoke(this, new RequestEventArgs(request));

    private bool Matches(string navigation)
    {
        if (_navigation is { IsDisposed: false })
        {
            return false;
        }

        if (Id == null)
        {
            Id = navigation;
            return true;
        }

        return Id == navigation;
    }
}

#endif
