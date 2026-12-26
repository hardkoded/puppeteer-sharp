using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace PuppeteerSharp
{
    /// <summary>
    /// <see cref="IResponse"/> class represents responses which are received by page.
    /// </summary>
    /// <seealso cref="IPage.GoForwardAsync(NavigationOptions)"/>
    /// <seealso cref="IPage.ReloadAsync(int?, WaitUntilNavigation[])"/>
    /// <seealso cref="IPage.Response"/>
    /// <seealso cref="IPage.WaitForResponseAsync(System.Func{PuppeteerSharp.IResponse,bool}, WaitForOptions)"/>
    public interface IResponse
    {
        /// <summary>
        /// Contains the URL of the response.
        /// </summary>
        string Url { get; }

        /// <summary>
        /// An object with HTTP headers associated with the response. All header names are lower-case.
        /// Duplicate header values are combined into a single comma-separated list except for
        /// <c>Set-Cookie</c> that is separated by <c>\n</c>.
        /// </summary>
        /// <value>The headers.</value>
        Dictionary<string, string> Headers { get; }

        /// <summary>
        /// Contains the status code of the response.
        /// </summary>
        /// <value>The status.</value>
        HttpStatusCode Status { get; }

        /// <summary>
        /// Contains a boolean stating whether the response was successful (status in the range 200-299) or not.
        /// </summary>
        /// <value><c>true</c> if ok; otherwise, <c>false</c>.</value>
        bool Ok { get; }

        /// <summary>
        /// A matching <see cref="Request"/> object.
        /// </summary>
        /// <value>The request.</value>
        IRequest Request { get; }

        /// <summary>
        /// True if the response was served from either the browser's disk cache or memory cache.
        /// </summary>
        bool FromCache { get; }

        /// <summary>
        /// Gets or sets the security details.
        /// </summary>
        /// <value>The security details.</value>
        /// <exception cref="System.NotSupportedException">The browser is driven over WebDriver BiDi without CDP, as in Firefox.</exception>
        SecurityDetails SecurityDetails { get; }

        /// <summary>
        /// Gets a value indicating whether the <see cref="IResponse"/> was served by a service worker.
        /// </summary>
        /// <value><c>true</c> if the <see cref="IResponse"/> was served by a service worker; otherwise, <c>false</c>.</value>
        bool FromServiceWorker { get; }

        /// <summary>
        /// Contains the status text of the response (e.g. usually an "OK" for a success).
        /// </summary>
        /// <value>The status text.</value>
        string StatusText { get; }

        /// <summary>
        /// Remove server address.
        /// </summary>
        RemoteAddress RemoteAddress { get; }

        /// <summary>
        /// A <see cref="Frame"/> that initiated this request. Or null if navigating to error pages.
        /// </summary>
        IFrame Frame { get; }

        /// <summary>
        /// Resource timing information for this response.
        /// </summary>
        ResourceTiming Timing { get; }

        /// <summary>
        /// Total number of bytes received for this request over the network.
        /// </summary>
        /// <remarks>
        /// The value is updated when the response finishes loading. During the <c>Response</c> event, it only covers
        /// the bytes received up to the response headers. To get the total encoded transfer size (headers + compressed
        /// body), read it in a <c>RequestFinished</c> handler. Awaiting <see cref="IResponse.BufferAsync"/> does not guarantee the final size is available.
        /// If the request fails after the response is received, the value is not updated. If the browser does not
        /// report a size, e.g. for <c>data:</c> or <c>file:</c> URLs, the value is <c>0</c>.
        /// </remarks>
        long EncodedDataLength { get; }

        /// <summary>
        /// Returns a Task which resolves to a buffer with response body.
        /// </summary>
        /// <returns>A Task which resolves to a buffer with response body.</returns>
        ValueTask<byte[]> BufferAsync();

        /// <summary>
        /// Returns a Task which resolves to a stream of the response body, with chunks delivered as they arrive from the network.
        /// </summary>
        /// <remarks>
        /// Call this from the <see cref="Page.Response"/> event to receive the body while it is still loading.
        /// If the body has already finished loading, the stream contains the whole body as a single chunk.
        /// </remarks>
        /// <exception cref="NotSupportedException">When the response belongs to a WebDriver BiDi browser, which cannot stream response bodies.</exception>
        /// <returns>A Task which resolves to a stream of the response body.</returns>
        Task<Stream> StreamAsync();

        /// <summary>
        /// Returns a Task which resolves to a text representation of response body.
        /// </summary>
        /// <returns>A Task which resolves to a text representation of response body.</returns>
        Task<string> TextAsync();

        /// <summary>
        /// Returns a Task which resolves to a <see cref="JsonDocument"/> representation of response body.
        /// </summary>
        /// <param name="options">Parsing options.</param>
        /// <seealso cref="JsonAsync{T}"/>
        /// <returns>A Task which resolves to a <see cref="JsonDocument"/> representation of response body.</returns>
        Task<JsonDocument> JsonAsync(JsonDocumentOptions options = default);

        /// <summary>
        /// Returns a Task which resolves to a <typeparamref name="T"/> representation of response body.
        /// </summary>
        /// <param name="options">Parsing options.</param>
        /// <typeparam name="T">The type of the response.</typeparam>
        /// <seealso cref="JsonAsync"/>
        /// <returns>A Task which resolves to a <typeparamref name="T"/> representation of response body.</returns>
        Task<T> JsonAsync<T>(JsonSerializerOptions options = default);

        /// <summary>
        /// Converts the response to an <see cref="HttpResponseMessage"/> instance.
        /// </summary>
        /// <remarks>
        /// Headers are copied to the new response, with multi-line <c>set-cookie</c> headers split into
        /// individual header entries. For responses with null body statuses (101, 204, 205, 304), the body is omitted.
        /// </remarks>
        /// <returns>A Task which resolves to an <see cref="HttpResponseMessage"/> representation of the response.</returns>
        Task<HttpResponseMessage> AsFetchResponseAsync();
    }
}
