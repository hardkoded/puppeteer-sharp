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
using System.Globalization;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.Bidi;

/// <inheritdoc />
public class BidiHttpResponse : Response<BidiHttpRequest>
{
    private readonly BidiHttpRequest _request;
    private WebDriverBiDi.Network.ResponseData _data;

    private BidiHttpResponse(
        WebDriverBiDi.Network.ResponseData data,
        BidiHttpRequest request,
        bool cdpSupported
    )
    {
        _data = data;
        _request = request;
        Request = request;
        Status = (HttpStatusCode)data.Status;
        StatusText = data.StatusText;
        Url = data.Url;
        FromCache = data.FromCache;

        // BiDi doesn't provide remote address information
        RemoteAddress = new RemoteAddress { IP = string.Empty, Port = -1 };

        // Map BiDi timing info to ResourceTiming
        var bidiTiming = request.Timings;
        Timing = new ResourceTiming
        {
            RequestTime = (decimal)bidiTiming.RequestTime,
            ProxyStart = -1,
            ProxyEnd = -1,
            DnsStart = (decimal)bidiTiming.DnsStart,
            DnsEnd = (decimal)bidiTiming.DnsEnd,
            ConnectStart = (decimal)bidiTiming.ConnectStart,
            ConnectEnd = (decimal)bidiTiming.ConnectEnd,
            SslStart = (decimal)bidiTiming.TlsStart,
            SslEnd = -1,
            WorkerStart = -1,
            WorkerReady = -1,
            WorkerFetchStart = -1,
            WorkerRespondWithSettled = -1,
            SendStart = (decimal)bidiTiming.RequestStart,
            SendEnd = -1,
            PushStart = -1,
            PushEnd = -1,
            ReceiveHeadersStart = (decimal)bidiTiming.ResponseStart,
            ReceiveHeadersEnd = (decimal)bidiTiming.ResponseEnd,
        };

        // Convert headers
        Headers = BuildHeaders(data.Headers);

        // Non-standard property.
        if (
            cdpSupported
            && data.AdditionalData.TryGetValue("goog:securityDetails", out var securityDetails)
            && securityDetails != null
        )
        {
            SecurityDetails = ToSecurityDetails(securityDetails);
        }
    }

    // Internal constructor for synthetic responses (e.g., cached history navigation)
    private BidiHttpResponse(string url, HttpStatusCode status, bool fromCache)
    {
        _data = null;
        _request = null;
        Url = url;
        Status = status;
        FromCache = fromCache;
    }

    // Constructor for creating response from raw data without a request
    // Used for Firefox reload workaround when we capture the response directly
    private BidiHttpResponse(WebDriverBiDi.Network.ResponseData data)
    {
        _data = data;
        _request = null;
        Status = (HttpStatusCode)data.Status;
        StatusText = data.StatusText;
        Url = data.Url;
        FromCache = data.FromCache;
        RemoteAddress = new RemoteAddress { IP = string.Empty, Port = -1 };

        Headers = BuildHeaders(data.Headers);
    }

    /// <inheritdoc />
    public override bool FromCache { get; }

    /// <inheritdoc />
    public override long EncodedDataLength => Math.Max((long)(_data?.BytesReceived ?? 0), 0L);

    /// <inheritdoc />
    public override async ValueTask<byte[]> BufferAsync()
    {
        if (_request == null)
        {
            throw new PuppeteerException("Response body is not available for this response type.");
        }

        return await _request.GetResponseContentAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Not supported in WebDriver BiDi. The returned task is always faulted with a <see cref="NotSupportedException"/>.
    /// </summary>
    /// <returns>A faulted task.</returns>
    public override Task<Stream> StreamAsync() =>
        Task.FromException<Stream>(
            new NotSupportedException("Response.StreamAsync is not supported in WebDriver BiDi.")
        );

    internal static BidiHttpResponse From(
        WebDriverBiDi.Network.ResponseData data,
        BidiHttpRequest request,
        bool cdpSupported
    )
    {
        var existingResponse = request.Response;
        if (existingResponse != null)
        {
            // Update existing response data with up-to-date data.
            existingResponse._data = data;
            return existingResponse;
        }

        var response = new BidiHttpResponse(data, request, cdpSupported);
        response.Initialize();
        return response;
    }

    // Creates a synthetic response for cached navigation (e.g., history navigation)
    // See: https://github.com/w3c/webdriver-bidi/issues/502
    internal static BidiHttpResponse FromCachedNavigation(string url)
    {
        return new BidiHttpResponse(url, HttpStatusCode.OK, fromCache: true);
    }

    // Creates a response from raw ResponseData when we don't have a tracked request
    // Used for Firefox reload workaround when we capture the response directly
    internal static BidiHttpResponse FromResponseData(WebDriverBiDi.Network.ResponseData data)
    {
        return new BidiHttpResponse(data);
    }

    // Combines duplicate header values with a newline before normalizing, so repeated
    // headers (e.g. multiple Set-Cookie entries) are preserved instead of the last one
    // silently overwriting the earlier ones.
    private static Dictionary<string, string> BuildHeaders(
        IEnumerable<WebDriverBiDi.Network.ReadOnlyHeader> headers
    )
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in headers)
        {
            var headerName = header.Name.ToLowerInvariant();
            var value = result.TryGetValue(headerName, out var existingValue)
                ? $"{existingValue}\n{header.Value.Value}"
                : header.Value.Value;
            result[headerName] = HttpUtils.NormalizeHeaderValue(headerName, value);
        }

        return result;
    }

    private static SecurityDetails ToSecurityDetails(object securityDetails)
    {
        if (securityDetails is JsonElement element)
        {
            return element.ToObject<SecurityDetails>();
        }

        if (securityDetails is not IReadOnlyDictionary<string, object> values)
        {
            return null;
        }

        object Get(string name) => values.TryGetValue(name, out var value) ? value : null;

        return new SecurityDetails
        {
            SubjectName = Get("subjectName") as string,
            Issuer = Get("issuer") as string,
            ValidFrom = Convert.ToInt64(Get("validFrom"), CultureInfo.InvariantCulture),
            ValidTo = Convert.ToInt64(Get("validTo"), CultureInfo.InvariantCulture),
            Protocol = Get("protocol") as string,
        };
    }

    private void Initialize()
    {
        if (_data.FromCache)
        {
            _request.FromMemoryCache = true;

            // Only fire RequestServedFromCache for the canonical request that actually emitted the
            // Request event. Firefox BiDi sends duplicate BeforeRequestSent events with different
            // request IDs for the same URL during navigation; on a cold load the phantom duplicate
            // can report fromCache=true even though the real request was served from the network.
            // Reporting that phantom would wrongly mark the resource as served from cache.
            if (_request.RequestEventEmitted && _request.BidiPage.TryMarkCacheEventFired(_request))
            {
                ((Page)_request.Frame.Page).OnRequestServedFromCache(
                    new RequestEventArgs(_request)
                );
            }
        }

        if (!_request.IsResolvedAsDuplicate)
        {
            _request.BidiPage.OnResponse(new ResponseCreatedEventArgs(this));
        }
    }
}

#endif
