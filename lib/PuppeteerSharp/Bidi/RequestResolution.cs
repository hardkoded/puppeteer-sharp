#if !CDP_ONLY

using System;
using System.Threading.Tasks;

namespace PuppeteerSharp.Bidi;

/// <summary>
/// How the request that emitted the Request event for a deduplication key was resolved, so Firefox duplicates
/// of it can be resolved the same way. Lives as long as the navigation tracker and the waiting
/// duplicates do, so the recorded response bodies can be collected afterwards.
/// </summary>
internal sealed class RequestResolution(BidiHttpRequest request)
{
    public BidiHttpRequest Request { get; } = request;

    // A null result means the request was never resolved, so there is nothing to copy.
    public TaskCompletionSource<Func<BidiHttpRequest, Task>> Completion { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

#endif
