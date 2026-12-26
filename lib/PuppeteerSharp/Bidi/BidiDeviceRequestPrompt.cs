#if !CDP_ONLY

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PuppeteerSharp.Bidi.Core;
using WebDriverBiDi.Bluetooth;

namespace PuppeteerSharp.Bidi;

internal class BidiDeviceRequestPrompt : DeviceRequestPrompt
{
    private readonly Session _session;
    private readonly string _promptId;
    private readonly string _contextId;

    internal BidiDeviceRequestPrompt(
        string contextId,
        string promptId,
        Session session,
        IEnumerable<RequestDeviceInfo> devices
    )
    {
        _session = session;
        _promptId = promptId;
        _contextId = contextId;

        Devices.AddRange(
            devices.Select(d => new DeviceRequestPromptDevice(
                d.DeviceName ?? "UNKNOWN",
                d.DeviceId
            ))
        );
    }

    /// <inheritdoc/>
    public override Task CancelAsync() =>
        _session.Driver.Bluetooth.HandleRequestDevicePromptAsync(
            new HandleRequestDevicePromptCancelCommandParameters(_contextId, _promptId)
        );

    /// <inheritdoc/>
    public override Task SelectAsync(DeviceRequestPromptDevice device)
    {
        if (device == null)
        {
            throw new ArgumentNullException(nameof(device));
        }

        return _session.Driver.Bluetooth.HandleRequestDevicePromptAsync(
            new HandleRequestDevicePromptAcceptCommandParameters(_contextId, _promptId, device.Id)
        );
    }

    /// <inheritdoc/>
    public override Task<DeviceRequestPromptDevice> WaitForDeviceAsync(
        Func<DeviceRequestPromptDevice, bool> filter,
        WaitForOptions options = default
    ) => throw new PuppeteerException("Not supported");
}

#endif
