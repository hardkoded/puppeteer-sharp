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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PuppeteerSharp.Helpers;
using WebDriverBiDi.Browser;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;
using CloseCommandParameters = WebDriverBiDi.Browser.CloseCommandParameters;

namespace PuppeteerSharp.Bidi.Core;

internal sealed class Browser(Session session) : IDisposable
{
    private readonly ConcurrentDictionary<string, UserContext> _userContexts = new();
    private int _disposed;

    public event EventHandler<ClosedEventArgs> Closed;

    public event EventHandler<ClosedEventArgs> Disconnected;

    public Session Session { get; } = session;

    public bool IsClosed { get; private set; }

    public bool IsDisconnected => Reason != null;

    public string Reason { get; private set; }

    internal UserContext DefaultUserContext =>
        _userContexts.TryGetValue(UserContext.DEFAULT, out var context)
            ? context
            : _userContexts.Values.FirstOrDefault();

    internal ICollection<UserContext> UserContexts => _userContexts.Values;

    public static async Task<Browser> From(Session session)
    {
        var browser = new Browser(session);
        await browser.InitializeAsync().ConfigureAwait(false);
        return browser;
    }

    public async Task CloseAsync()
    {
        try
        {
            await Session
                .Driver.Browser.CloseAsync(new CloseCommandParameters())
                .ConfigureAwait(false);
        }
        finally
        {
            Dispose("Browser already closed.", true);
        }
    }

    public void Dispose() => Dispose(null);

    public async Task<UserContext> CreateUserContextAsync(BrowserContextOptions options = null)
    {
        var parameters = new CreateUserContextCommandParameters();
        if (options?.ProxyServer != null)
        {
            var proxy = new ManualProxyConfiguration
            {
                HttpProxy = options.ProxyServer,
                SslProxy = options.ProxyServer,
            };

            // The list is read-only, and an empty one is left out of the command.
            if (options.ProxyBypassList != null)
            {
                proxy.NoProxyAddresses.AddRange(options.ProxyBypassList);
            }

            parameters.Proxy = proxy;
        }

        var downloadBehavior = options?.DownloadBehavior;
        var result = await Session
            .Driver.Browser.CreateUserContextAsync(parameters)
            .ConfigureAwait(false);
        var userContext = CreateUserContext(result.UserContextId);
        if (downloadBehavior != null)
        {
            try
            {
                await SetDownloadBehaviorAsync(downloadBehavior, [result.UserContextId])
                    .ConfigureAwait(false);
            }
            catch
            {
                // Do not leak the user context when the download policy cannot be applied.
                try
                {
                    await userContext.RemoveAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Preserve the original failure.
                }

                throw;
            }
        }

        return userContext;
    }

    /// <summary>
    /// Sets the download behavior for the given user contexts. If no user
    /// contexts are provided, the behavior is applied globally.
    /// </summary>
    public async Task SetDownloadBehaviorAsync(
        DownloadBehavior downloadBehavior,
        IEnumerable<string> userContexts = null
    )
    {
        WebDriverBiDi.Browser.DownloadBehavior bidiBehavior;
        switch (downloadBehavior.Policy)
        {
            case DownloadPolicy.AllowAndName:
                throw new NotSupportedException(
                    "`allowAndName` is not supported in WebDriver BiDi"
                );
            case DownloadPolicy.Allow:
                if (downloadBehavior.DownloadPath == null)
                {
                    throw new NotSupportedException(
                        "`downloadPath` is required in `allow` download behavior"
                    );
                }

                bidiBehavior = new DownloadBehaviorAllowed(downloadBehavior.DownloadPath);
                break;
            case DownloadPolicy.Deny:
                bidiBehavior = new DownloadBehaviorDenied();
                break;
            default:
                return;
        }

        var parameters = new SetDownloadBehaviorCommandParameters
        {
            DownloadBehavior = bidiBehavior,
        };
        if (userContexts != null)
        {
            parameters.UserContexts.AddRange(userContexts);
        }

        await Session.Driver.Browser.SetDownloadBehaviorAsync(parameters).ConfigureAwait(false);
    }

    public async Task RemoveInterceptAsync(string intercept)
    {
        await Session
            .Driver.Network.RemoveInterceptAsync(
                new WebDriverBiDi.Network.RemoveInterceptCommandParameters(intercept)
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Disposes the browser. It only has effect the first time it is called.
    /// </summary>
    /// <param name="reason">Why the browser is being disposed.</param>
    /// <param name="closed">Whether the browser is closed, and not just disconnected.</param>
    internal void Dispose(string reason, bool closed = false)
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        IsClosed = closed;
        Reason = reason ?? "Browser was disconnected, probably because the session ended.";

        if (closed)
        {
            Closed?.Invoke(this, new ClosedEventArgs(Reason));
        }

        Disconnected?.Invoke(this, new ClosedEventArgs(Reason));

        if (closed)
        {
            Session.Dispose(Reason);
        }
    }

    private async Task InitializeAsync()
    {
        Session.Ended += OnSessionEnded;
        Session.Driver.OnEventReceived.AddObserver(OnEventReceived);

        await SyncUserContextsAsync().ConfigureAwait(false);
        await SyncBrowsingContextsAsync().ConfigureAwait(false);
    }

    private async Task SyncBrowsingContextsAsync()
    {
        // In case contexts are created or destroyed during `getTree`, we use this
        // set to detect them.
        var contextIds = new ConcurrentSet<string>();

        void OnContextCreated(object sender, BrowsingContextEventArgs info)
        {
            contextIds.Add(info.BrowsingContextId);
        }

        Session.BrowsingContextContextCreated += OnContextCreated;

        try
        {
            var tree = await Session
                .Driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters())
                .ConfigureAwait(false);
            // The tree is read-only, so the children to visit are queued in a copy.
            var contexts = new List<BrowsingContextInfo>(tree.ContextTree);

            // Simulating events so contexts are created naturally.
            for (var i = 0; i < contexts.Count; i++)
            {
                var info = contexts[i];
                if (!contextIds.Contains(info.BrowsingContextId))
                {
                    Session.OnBrowsingContextContextCreated(new BrowsingContextEventArgs(info));
                }

                contexts.AddRange(info.Children);
            }
        }
        finally
        {
            Session.BrowsingContextContextCreated -= OnContextCreated;
        }
    }

    private async Task SyncUserContextsAsync()
    {
        var result = await Session
            .Driver.Browser.GetUserContextsAsync(new GetUserContextsCommandParameters())
            .ConfigureAwait(false);

        foreach (var context in result.UserContexts)
        {
            CreateUserContext(context.UserContextId);
        }
    }

    private UserContext CreateUserContext(string id)
    {
        var userContext = UserContext.Create(this, id);
        _userContexts.TryAdd(userContext.Id, userContext);
        userContext.Closed += (sender, args) => _userContexts.TryRemove(userContext.Id, out _);

        return userContext;
    }

    private void OnEventReceived(EventReceivedEventArgs e)
    {
        switch (e.EventName)
        {
            case "script.realmCreated":
                var realInfo = e.EventData as RealmInfo;

                if (realInfo.Type != RealmType.SharedWorker)
                {
                    return;
                }

                break;
            default:
                return;
        }
    }

    private void OnSessionEnded(object sender, SessionEndArgs e)
    {
        Dispose(e.Reason);
    }
}

#endif
