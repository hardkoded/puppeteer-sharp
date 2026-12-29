#if !CDP_ONLY

using System;
using System.Threading.Tasks;
using PuppeteerSharp.Bidi.Core;
using WebDriverBiDi.BrowsingContext;

namespace PuppeteerSharp.Bidi;

/// <summary>
/// The part of a browsing context that <see cref="BidiScreenRecording"/> uses.
/// .NET-only test seam: upstream mocks the browsing context through TypeScript duck typing.
/// </summary>
internal interface IScreencastBrowsingContext
{
    /// <summary>Raised when the context closes.</summary>
    event EventHandler<ClosedEventArgs> Closed;

    /// <summary>Gets the context id.</summary>
    string Id { get; }

    /// <summary>Starts a screencast.</summary>
    /// <param name="options">Parameters.</param>
    /// <returns>The result.</returns>
    Task<StartScreencastCommandResult> StartScreencastAsync(
        StartScreencastCommandParameters options
    );

    /// <summary>Stops a screencast.</summary>
    /// <param name="screencast">The screencast id.</param>
    /// <returns>The result.</returns>
    Task<StopScreencastCommandResult> StopScreencastAsync(string screencast);
}

#endif
