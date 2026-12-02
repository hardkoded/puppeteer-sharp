#if !CDP_ONLY
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PuppeteerSharp.Bidi;

/// <summary>
/// WebDriver BiDi implementation of <see cref="Extension"/>. <c>webExtension.install</c> only
/// returns the extension ID, so name and version are not available.
/// </summary>
internal class BidiExtension(string id, string path)
    : Extension(id, string.Empty, string.Empty, path, true)
{
    /// <inheritdoc/>
    public override Task<IReadOnlyList<WebWorker>> WorkersAsync() =>
        throw new NotSupportedException("Extension workers are not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override Task<IReadOnlyList<IPage>> PagesAsync() =>
        throw new NotSupportedException("Extension pages are not supported in WebDriver BiDi.");

    /// <inheritdoc/>
    public override Task TriggerActionAsync(IPage page) =>
        throw new NotSupportedException("Extension actions are not supported in WebDriver BiDi.");
}

#endif
