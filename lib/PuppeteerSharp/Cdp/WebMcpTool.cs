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
using System.Threading.Tasks;

namespace PuppeteerSharp.Cdp;

/// <summary>
/// Represents a registered WebMCP tool available on the page.
/// </summary>
public class WebMcpTool
{
    private IElementHandle _formElement;

    /// <summary>Emitted when invocation starts.</summary>
    public event EventHandler<WebMcpToolCall> ToolInvoked;

    /// <summary>Tool name.</summary>
    public string Name { get; init; }

    /// <summary>Tool description.</summary>
    public string Description { get; init; }

    /// <summary>Schema for the tool's input parameters.</summary>
    public object InputSchema { get; init; }

    /// <summary>Schema for the tool's output.</summary>
    public object OutputSchema { get; init; }

    /// <summary>Optional annotations for the tool.</summary>
    public WebMcpAnnotation Annotations { get; init; }

    /// <summary>Frame the tool was defined for.</summary>
    public IFrame Frame { get; init; }

    /// <summary>Source location that defined the tool (if available).</summary>
    public ConsoleMessageLocation Location { get; init; }

    internal string Id { get; init; }

    internal CdpWebMcp WebMcp { get; init; }

    internal int? BackendNodeId { get; init; }

    internal long Order { get; init; }

    /// <summary>
    /// The corresponding element handle when the tool was registered via a form.
    /// </summary>
    /// <returns>A task resolving to the form element, or <c>null</c> when the tool was not registered via a form.</returns>
    public async Task<IElementHandle> FormElementAsync()
    {
        if (_formElement is { Disposed: false })
        {
            return _formElement;
        }

        if (BackendNodeId is null or 0)
        {
            return null;
        }

        _formElement = await ((CdpFrame)Frame)
            .MainWorld.AdoptBackendNodeAsync(BackendNodeId.Value)
            .ConfigureAwait(false);
        return _formElement;
    }

    /// <summary>
    /// Executes the tool with the given input parameters.
    /// </summary>
    /// <param name="input">Input object matching the tool's <c>inputSchema</c>. Defaults to empty object.</param>
    /// <param name="options">Optional execution options, including a cancellation token.</param>
    /// <returns>A task resolving to the tool call result.</returns>
    public async Task<WebMcpToolCallResult> ExecuteAsync(
        object input = null,
        WebMcpToolExecuteOptions options = null
    )
    {
        options ??= new WebMcpToolExecuteOptions();

        var tcs = new TaskCompletionSource<WebMcpToolCallResult>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        // Upstream listens after it gets the invocation id, which is safe in JavaScript.
        // In .NET the response event can be dispatched before the awaited invocation
        // resumes, so listen first and keep the responses that arrive before the id.
        var sync = new object();
        var earlyResults = new List<WebMcpToolCallResult>();
        string invocationId = null;

        void OnToolResponded(object sender, WebMcpToolCallResult result)
        {
            lock (sync)
            {
                if (invocationId == null)
                {
                    earlyResults.Add(result);
                }
                else if (result.Id == invocationId)
                {
                    tcs.TrySetResult(result);
                }
            }
        }

        WebMcp.ToolResponded += OnToolResponded;

        try
        {
            var id = await WebMcp.InvokeToolAsync(this, input ?? new { }).ConfigureAwait(false);

            lock (sync)
            {
                invocationId = id;
                var earlyResult = earlyResults.Find(result => result.Id == id);
                if (earlyResult != null)
                {
                    tcs.TrySetResult(earlyResult);
                }

                // The other responses belong to other invocations.
                earlyResults.Clear();
            }

            // Register runs the callback right away when the token is already canceled.
            using var registration = options.CancellationToken.Register(() =>
                _ = WebMcp.CancelInvocationAsync(id)
            );

            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            WebMcp.ToolResponded -= OnToolResponded;
        }
    }

    internal void OnToolInvoked(WebMcpToolCall call) => ToolInvoked?.Invoke(this, call);
}
