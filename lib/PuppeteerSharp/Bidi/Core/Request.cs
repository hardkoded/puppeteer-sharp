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
using WebDriverBiDi.Network;

namespace PuppeteerSharp.Bidi.Core;

internal class Request : IDisposable
{
    // Redirect statuses as defined by the Fetch standard.
    // See https://fetch.spec.whatwg.org/#redirect-status
    private static readonly HashSet<int> RedirectStatuses = [301, 302, 303, 307, 308];

    private readonly BrowsingContext _browsingContext;
    private readonly BeforeRequestSentEventArgs _eventArgs;
    private Action _unsubscribe;
    private bool _isBlocked;
    private string _error;
    private volatile bool _succeeded;
    private IList<ReadOnlyHeader> _headers;
    private Request _redirect;
    private WebDriverBiDi.Network.ResponseData _response;
    private Task<byte[]> _responseContentPromise;
    private Task<byte[]> _requestContentPromise;

    private Request(BrowsingContext browsingContext, BeforeRequestSentEventArgs args)
    {
        _browsingContext = browsingContext;
        _eventArgs = args;
        _isBlocked = args.IsBlocked;
        _headers = args.Request.Headers;
        Timings = args.Request.Timings;
    }

    public event EventHandler<RequestEventArgs> Redirect;

    public event EventHandler<ErrorEventArgs> Error;

    public event EventHandler Authenticate;

    internal event EventHandler<ResponseEventArgs> Success;

    internal event EventHandler<ResponseEventArgs> ResponseStarted;

    public bool IsDisposed { get; set; }

    public string Id => _eventArgs.Request.RequestId;

    public string Navigation => _eventArgs.NavigationId;

    public FetchTimingInfo Timings { get; private set; }

    public Request LastRedirect
    {
        get
        {
            var redirect = _redirect;
            while (redirect?._redirect != null)
            {
                redirect = redirect._redirect;
            }

            return redirect;
        }
    }

    public string Url => _eventArgs.Request.Url;

    public string Method => _eventArgs.Request.Method;

    public IList<ReadOnlyHeader> Headers => _headers;

    public WebDriverBiDi.Network.ResponseData Response => _response;

    public bool HasError => _error != null;

    /// <summary>Gets whether the final response, not the one of a redirect hop, is complete.</summary>
    public bool HasSucceeded => _succeeded;

    public bool IsBlocked => _isBlocked;

    public string ErrorText => _error;

    public ulong RedirectCount => _eventArgs.RedirectCount;

    public WebDriverBiDi.Network.InitiatorType? InitiatorType => _eventArgs.Initiator?.Type;

    public bool HasPostData => (_eventArgs.Request.BodySize ?? 0) > 0;

    // Non-standard attribute.
    public string ResourceType => GetGoogRequestValue("goog:resourceType");

    // Non-standard attribute.
    public string PostData => GetGoogRequestValue("goog:postData");

    // Non-standard attribute.
    public IReadOnlyDictionary<string, object> ResourceInitiator =>
        _eventArgs.Request.AdditionalData.TryGetValue("goog:resourceInitiator", out var value)
            ? value as IReadOnlyDictionary<string, object>
            : null;

    public WebDriverBiDi.Network.Initiator Initiator => _eventArgs.Initiator;

    private Session Session => _browsingContext.UserContext.Browser.Session;

    public static Request From(BrowsingContext browsingContext, BeforeRequestSentEventArgs args)
    {
        var request = new Request(browsingContext, args);
        request.Initialize();
        return request;
    }

    public void Dispose()
    {
        IsDisposed = true;

        // Like upstream, a disposed request stops listening, so closing its context later
        // does not report a finished request as failed.
        _unsubscribe?.Invoke();
        _unsubscribe = null;
    }

    internal async Task ContinueRequestAsync(
        string url = null,
        string method = null,
        List<Header> headers = null,
        BytesValue body = null
    )
    {
        var commandParams = new ContinueRequestCommandParameters(Id)
        {
            Url = url,
            Method = method,
            Headers = headers,
            Body = body,
        };
        await Session.Driver.Network.ContinueRequestAsync(commandParams).ConfigureAwait(false);
    }

    internal async Task FailRequestAsync()
    {
        var commandParams = new FailRequestCommandParameters(Id);
        await Session.Driver.Network.FailRequestAsync(commandParams).ConfigureAwait(false);
    }

    internal async Task ProvideResponseAsync(
        uint? statusCode = null,
        string reasonPhrase = null,
        List<Header> headers = null,
        BytesValue body = null
    )
    {
        var commandParams = new ProvideResponseCommandParameters(Id)
        {
            StatusCode = statusCode,
            ReasonPhrase = reasonPhrase,
            Headers = headers,
            Body = body,
        };
        await Session.Driver.Network.ProvideResponseAsync(commandParams).ConfigureAwait(false);
    }

    internal async Task ContinueWithAuthAsync(
        ContinueWithAuthActionType action,
        AuthCredentials credentials = null
    )
    {
        var commandParams = new ContinueWithAuthCommandParameters(Id) { Action = action };

        if (action == ContinueWithAuthActionType.ProvideCredentials && credentials != null)
        {
            commandParams.Credentials = credentials;
        }

        await Session.Driver.Network.ContinueWithAuthAsync(commandParams).ConfigureAwait(false);
    }

    internal async Task<byte[]> GetRequestContentAsync()
    {
        if (!HasPostData)
        {
            return null;
        }

        _requestContentPromise ??= GetRequestContentInternalAsync();
        return await _requestContentPromise.ConfigureAwait(false);
    }

    internal async Task<string> FetchPostDataAsync()
    {
        var content = await GetRequestContentAsync().ConfigureAwait(false);
        return content == null ? null : System.Text.Encoding.UTF8.GetString(content);
    }

    internal async Task<byte[]> GetResponseContentAsync()
    {
        _responseContentPromise ??= GetResponseContentInternalAsync();
        return await _responseContentPromise.ConfigureAwait(false);
    }

    private string GetGoogRequestValue(string name) =>
        _eventArgs.Request.AdditionalData.TryGetValue(name, out var value) ? value as string : null;

    private async Task<byte[]> GetRequestContentInternalAsync()
    {
        var commandParams = new GetDataCommandParameters(Id, DataType.Request);

        var result = await Session.Driver.Network.GetDataAsync(commandParams).ConfigureAwait(false);
        return result.Bytes.ValueAsByteArray;
    }

    private async Task<byte[]> GetResponseContentInternalAsync()
    {
        try
        {
            var commandParams = new GetDataCommandParameters(Id, DataType.Response);

            var result = await Session
                .Driver.Network.GetDataAsync(commandParams)
                .ConfigureAwait(false);
            return result.Bytes.ValueAsByteArray;
        }
        catch (WebDriverBiDi.WebDriverBiDiException ex)
            when (ex.Message.Contains("No resource with given identifier found")
                || ex.Message.Contains("no such network data")
            )
        {
            throw new BufferException(
                "Could not load response body for this request. This might happen if the request is a preflight request.",
                ex
            );
        }
    }

    private void Initialize()
    {
        void OnContextClosed(object sender, ClosedEventArgs args)
        {
            _error = args.Reason;
            OnError(_error);
            Dispose();
        }

        void OnBeforeRequestSent(object sender, BeforeRequestSentEventArgs args)
        {
            if (args.BrowsingContextId != _browsingContext.Id || args.Request.RequestId != Id)
            {
                return;
            }

            // This is a workaround to detect if a beforeRequestSent is for a request
            // sent after continueWithAuth. Currently, only emitted in Firefox.
            var previousRequestHasAuth = _eventArgs.Request.Headers.Any(header =>
                header.Name.Equals("authorization", StringComparison.OrdinalIgnoreCase)
            );
            var newRequestHasAuth = args.Request.Headers.Any(header =>
                header.Name.Equals("authorization", StringComparison.OrdinalIgnoreCase)
            );
            var isAfterAuth = newRequestHasAuth && !previousRequestHasAuth;

            if (args.RedirectCount != _eventArgs.RedirectCount + 1 && !isAfterAuth)
            {
                return;
            }

            _redirect = From(_browsingContext, args);
            OnRedirect(_redirect);
            Dispose();
        }

        void OnAuthRequired(object sender, AuthRequiredEventArgs args)
        {
            if (args.BrowsingContextId != _browsingContext.Id || args.Request.RequestId != Id)
            {
                return;
            }

            _isBlocked = args.IsBlocked;

            // Don't try to authenticate for events that are not blocked
            if (!args.IsBlocked)
            {
                return;
            }

            OnAuthenticate();
        }

        void OnFetchError(object sender, FetchErrorEventArgs args)
        {
            if (
                args.BrowsingContextId != _browsingContext.Id
                || args.Request.RequestId != Id
                || args.RedirectCount != _eventArgs.RedirectCount
            )
            {
                return;
            }

            _error = args.ErrorText;
            _isBlocked = args.IsBlocked;
            _headers = args.Request.Headers;
            Timings = args.Request.Timings;
            OnError(_error);
            Dispose();
        }

        void OnNetworkResponseStarted(object sender, ResponseStartedEventArgs args)
        {
            if (
                args.BrowsingContextId != _browsingContext.Id
                || args.Request.RequestId != Id
                || _eventArgs.RedirectCount != args.RedirectCount
            )
            {
                return;
            }

            _response = args.Response;
            _isBlocked = args.IsBlocked;
            _headers = args.Request.Headers;
            Timings = args.Request.Timings;
            OnResponseStarted(new ResponseEventArgs(_response));
        }

        void OnResponseComplete(object sender, ResponseCompletedEventArgs args)
        {
            if (
                args.BrowsingContextId != _browsingContext.Id
                || args.Request.RequestId != Id
                || _eventArgs.RedirectCount != args.RedirectCount
            )
            {
                return;
            }

            _response = args.Response;
            _isBlocked = args.IsBlocked;
            _headers = args.Request.Headers;
            Timings = args.Request.Timings;
            // A redirect continues as a new beforeRequestSent event with the next
            // redirect count, so the request is kept until then. A redirect status
            // without a Location header is a final response, and any other status,
            // including 304 Not Modified, completes the request.
            var isRedirect =
                RedirectStatuses.Contains((int)_response.Status)
                && _response.Headers.Any(header =>
                    header.Name.Equals("location", StringComparison.OrdinalIgnoreCase)
                );

            // Set before the event, so a subscriber that misses the event finds it.
            _succeeded = !isRedirect;
            OnSuccess(new ResponseEventArgs(_response));

            if (isRedirect)
            {
                return;
            }

            Dispose();
        }

        _browsingContext.Closed += OnContextClosed;
        Session.NetworkBeforeRequestSent += OnBeforeRequestSent;
        Session.NetworkAuthRequired += OnAuthRequired;
        Session.NetworkFetchError += OnFetchError;
        Session.NetworkResponseStarted += OnNetworkResponseStarted;
        Session.NetworkResponseComplete += OnResponseComplete;

        _unsubscribe = () =>
        {
            _browsingContext.Closed -= OnContextClosed;
            Session.NetworkBeforeRequestSent -= OnBeforeRequestSent;
            Session.NetworkAuthRequired -= OnAuthRequired;
            Session.NetworkFetchError -= OnFetchError;
            Session.NetworkResponseStarted -= OnNetworkResponseStarted;
            Session.NetworkResponseComplete -= OnResponseComplete;
        };
    }

    private void OnSuccess(ResponseEventArgs responseEventArgs) =>
        Success?.Invoke(this, responseEventArgs);

    private void OnResponseStarted(ResponseEventArgs responseEventArgs) =>
        ResponseStarted?.Invoke(this, responseEventArgs);

    private void OnAuthenticate() => Authenticate?.Invoke(this, EventArgs.Empty);

    private void OnRedirect(Request redirect) =>
        Redirect?.Invoke(this, new RequestEventArgs(redirect));

    private void OnError(string error) => Error?.Invoke(this, new ErrorEventArgs(error));
}

#endif
