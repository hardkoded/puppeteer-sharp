// * MIT License
//  *
//  * Copyright (c) Dario Kondratiuk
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
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using PuppeteerSharp.Cdp.Messaging;

namespace PuppeteerSharp.Cdp;

/// <summary>
/// Represents a preload script that is added via Page.addScriptToEvaluateOnNewDocument.
/// This tracks the CDP identifiers for the script across multiple sessions,
/// since out-of-process frames get their own CDP session and identifier.
/// </summary>
internal class CdpPreloadScript
{
    // Upstream tracks an identifier per frame, and stores it once Chrome replies. A registration
    // belongs to a session, though: a frame gets a new one when it moves out of process again.
    // The pending task stops a second registration and lets a removal wait for the identifier.
    private readonly ConditionalWeakTable<CDPSession, Lazy<Task<string>>> _sessionToId = new();
    private readonly object _lock = new();
    private bool _isRemoved;

    /// <summary>
    /// Initializes a new instance of the <see cref="CdpPreloadScript"/> class.
    /// </summary>
    /// <param name="mainSession">The session of the main frame where the script was first registered.</param>
    /// <param name="id">The CDP identifier returned by Page.addScriptToEvaluateOnNewDocument.</param>
    /// <param name="source">The source code of the script.</param>
    internal CdpPreloadScript(CDPSession mainSession, string id, string source)
    {
        Id = id;
        Source = source;
        _sessionToId.Add(mainSession, new Lazy<Task<string>>(() => Task.FromResult(id)));
    }

    /// <summary>
    /// Gets the ID of the preload script returned by Page.addScriptToEvaluateOnNewDocument
    /// in the main frame. Sub-frames would get a different CDP ID because
    /// addScriptToEvaluateOnNewDocument is called for each subframe. But
    /// users only see this ID and subframe IDs are internal to Puppeteer.
    /// <see cref="FrameManager"/> adds a suffix to the ID that users see if an older script has it.
    /// </summary>
    internal string Id { get; }

    /// <summary>
    /// Gets the source code of the preload script.
    /// </summary>
    internal string Source { get; }

    /// <summary>
    /// Gets the CDP identifier for this script in the given session.
    /// </summary>
    /// <param name="session">The session to look up.</param>
    /// <returns>A task with the CDP identifier, or null if the script was not sent to this session.</returns>
    internal Task<string> GetIdForSession(CDPSession session) =>
        _sessionToId.TryGetValue(session, out var id) ? id.Value : null;

    /// <summary>
    /// Stops further registrations. Those made before this call can be found by their session.
    /// </summary>
    internal void MarkRemoved()
    {
        lock (_lock)
        {
            _isRemoved = true;
        }
    }

    /// <summary>
    /// Registers this script in the given session, unless it was already sent to it.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>A task with the CDP identifier for this session, or with null if the script was removed.</returns>
    internal Task<string> AddToSessionAsync(CDPSession session)
    {
        lock (_lock)
        {
            if (_isRemoved)
            {
                return Task.FromResult<string>(null);
            }

            // Only the value that the table keeps is evaluated, so concurrent callers send one command.
            return _sessionToId
                .GetValue(session, key => new Lazy<Task<string>>(() => SendAsync(key)))
                .Value;
        }
    }

    private async Task<string> SendAsync(CDPSession session)
    {
        try
        {
            var response = await session
                .SendAsync<PageAddScriptToEvaluateOnNewDocumentResponse>(
                    "Page.addScriptToEvaluateOnNewDocument",
                    new PageAddScriptToEvaluateOnNewDocumentRequest { Source = Source }
                )
                .ConfigureAwait(false);

            return response.Identifier;
        }
        catch
        {
            // Forgotten so that a later call can try again, as upstream stores nothing on failure.
            // After a timeout Chrome can still have the script, and its identifier is unknown.
            _sessionToId.Remove(session);
            throw;
        }
    }
}
