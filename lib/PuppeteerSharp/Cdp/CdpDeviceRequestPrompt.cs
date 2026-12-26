using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.Cdp;

[SuppressMessage(
    "Microsoft.Design",
    "CA1001:TypesThatOwnDisposableFieldsShouldBeDisposable",
    Justification = "Listener subscriptions are disposed in SelectAsync/CancelAsync via DisposableActionsStack."
)]
internal class CdpDeviceRequestPrompt : DeviceRequestPrompt
{
    private readonly string _id;
    private readonly TimeoutSettings _timeoutSettings;
    private readonly ICDPSession _client;
    private readonly DisposableActionsStack _subscriptions = new();
    private bool _handled;

    internal CdpDeviceRequestPrompt(
        ICDPSession client,
        TimeoutSettings timeoutSettings,
        DeviceAccessDeviceRequestPromptedResponse firstEvent
    )
    {
        _client = client;
        _timeoutSettings = timeoutSettings;
        _id = firstEvent.Id;

        _client.MessageReceived += OnMessageReceived;
        _subscriptions.Defer(() => _client.MessageReceived -= OnMessageReceived);

        UpdateDevices(firstEvent);
    }

    // Puppeteer uses a waitForDevicePromises instead of events.
    // I think this is more consistent with the rest of our code.
    internal event EventHandler<DeviceRequestPromptDevice> NewDevice;

    /// <inheritdoc/>
    public override Task SelectAsync(DeviceRequestPromptDevice device)
    {
        if (device == null)
        {
            throw new ArgumentNullException(nameof(device));
        }

        if (!Devices.Contains(device))
        {
            throw new PuppeteerException($"Cannot select unknown device!");
        }

        if (_handled)
        {
            throw new PuppeteerException(
                "Cannot select DeviceRequestPrompt which is already handled!"
            );
        }

        _subscriptions.Dispose();
        _handled = true;

        return _client.SendAsync(
            "DeviceAccess.selectPrompt",
            new DeviceAccessSelectPrompt { Id = _id, DeviceId = device.Id }
        );
    }

    /// <inheritdoc/>
    public override async Task<DeviceRequestPromptDevice> WaitForDeviceAsync(
        Func<DeviceRequestPromptDevice, bool> filter,
        WaitForOptions options = default
    )
    {
        var cancellationToken = options?.CancellationToken ?? default;
        cancellationToken.ThrowIfCancellationRequested();

        foreach (var device in Devices.Where(filter))
        {
            return device;
        }

        var tcs = new TaskCompletionSource<DeviceRequestPromptDevice>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var timeout = options?.Timeout ?? _timeoutSettings.Timeout;

        using var registration = cancellationToken.Register(() =>
            tcs.TrySetCanceled(cancellationToken)
        );

        NewDevice += OnNewDevice;

        try
        {
            return await tcs.Task.WithTimeout(timeout).ConfigureAwait(false);
        }
        finally
        {
            NewDevice -= OnNewDevice;
        }

        void OnNewDevice(object sender, DeviceRequestPromptDevice e)
        {
            if (filter(e))
            {
                // Unsubscribe now: the finally block runs asynchronously, and the rest of
                // this update must not reach the filter of a wait that already matched.
                NewDevice -= OnNewDevice;
                tcs.TrySetResult(e);
            }
        }
    }

    /// <inheritdoc/>
    public override Task CancelAsync()
    {
        if (_handled)
        {
            throw new PuppeteerException(
                "Cannot cancel DeviceRequestPrompt which is already handled!"
            );
        }

        _subscriptions.Dispose();
        _handled = true;

        return _client.SendAsync(
            "DeviceAccess.cancelPrompt",
            new DeviceAccessCancelPrompt { Id = _id }
        );
    }

    private void OnMessageReceived(object sender, MessageEventArgs e)
    {
        try
        {
            switch (e.MessageID)
            {
                case "DeviceAccess.deviceRequestPrompted":
                    // This is not upstream. But in upstream they have individual events.
                    if (!_handled)
                    {
                        UpdateDevices(
                            e.MessageData.ToObject<DeviceAccessDeviceRequestPromptedResponse>()
                        );
                    }

                    break;
            }
        }
        catch (Exception ex)
        {
            var message =
                $"Connection failed to process {e.MessageID}. {ex.Message}. {ex.StackTrace}";
            (_client as CDPSession)?.Close(message);
        }
    }

    private void UpdateDevices(DeviceAccessDeviceRequestPromptedResponse e)
    {
        if (e.Id != _id)
        {
            return;
        }

        foreach (var rawDevice in e.Devices)
        {
            if (Devices.Any(d => d.Id == rawDevice.Id))
            {
                continue;
            }

            var newDevice = new DeviceRequestPromptDevice(rawDevice.Name, rawDevice.Id);
            Devices.Add(newDevice);
            NewDevice?.Invoke(this, newDevice);
        }
    }
}
