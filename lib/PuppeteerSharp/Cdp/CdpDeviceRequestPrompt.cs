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

    // Upstream is single-threaded. Here events arrive on the connection thread, so this guards
    // the devices and the pending waits.
    private readonly object _devicesLock = new();
    private readonly HashSet<WaitForDeviceHandle> _waitForDevicePromises = [];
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

    /// <inheritdoc/>
    public override Task SelectAsync(DeviceRequestPromptDevice device)
    {
        if (device == null)
        {
            throw new ArgumentNullException(nameof(device));
        }

        bool isListed;

        lock (_devicesLock)
        {
            isListed = Devices.Contains(device);
        }

        if (!isListed)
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

        var timeout = options?.Timeout ?? _timeoutSettings.Timeout;
        var handle = new WaitForDeviceHandle(
            filter,
            new TaskCompletionSource<DeviceRequestPromptDevice>(
                TaskCreationOptions.RunContinuationsAsynchronously
            )
        );

        // The filter runs outside the lock, so it cannot block the connection thread.
        // By index, because the list can grow meanwhile.
        for (var i = 0; ; i++)
        {
            DeviceRequestPromptDevice device;

            lock (_devicesLock)
            {
                if (i >= Devices.Count)
                {
                    // Registered under the same lock as the last check, so no device is missed.
                    _waitForDevicePromises.Add(handle);
                    break;
                }

                device = Devices[i];
            }

            if (filter(device))
            {
                return device;
            }
        }

        using var registration = cancellationToken.Register(() =>
            handle.Promise.TrySetCanceled(cancellationToken)
        );

        try
        {
            return await handle
                .Promise.Task.WithTimeout(timeout, t => new TimeoutException(
                    $"Waiting for `DeviceRequestPromptDevice` failed: {t.TotalMilliseconds}ms exceeded"
                ))
                .ConfigureAwait(false);
        }
        finally
        {
            lock (_devicesLock)
            {
                _waitForDevicePromises.Remove(handle);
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
            DeviceRequestPromptDevice newDevice;
            WaitForDeviceHandle[] handles;

            lock (_devicesLock)
            {
                if (Devices.Any(d => d.Id == rawDevice.Id))
                {
                    continue;
                }

                newDevice = new DeviceRequestPromptDevice(rawDevice.Name, rawDevice.Id);
                Devices.Add(newDevice);
                handles = [.. _waitForDevicePromises];
            }

            foreach (var handle in handles)
            {
                var isMatch = false;
                Exception filterError = null;

                try
                {
                    isMatch = handle.Filter(newDevice);
                }
                catch (Exception ex)
                {
                    // A filter that throws fails its own wait only. It must not reach the
                    // other waits, or close the session.
                    filterError = ex;
                }

                if (!isMatch && filterError == null)
                {
                    continue;
                }

                // Removed here: the wait resumes asynchronously, and the rest of this update
                // must not reach the filter of a wait that already matched.
                lock (_devicesLock)
                {
                    _waitForDevicePromises.Remove(handle);
                }

                if (filterError == null)
                {
                    handle.Promise.TrySetResult(newDevice);
                }
                else
                {
                    handle.Promise.TrySetException(filterError);
                }
            }
        }
    }

    private sealed class WaitForDeviceHandle(
        Func<DeviceRequestPromptDevice, bool> filter,
        TaskCompletionSource<DeviceRequestPromptDevice> promise
    )
    {
        public Func<DeviceRequestPromptDevice, bool> Filter { get; } = filter;

        public TaskCompletionSource<DeviceRequestPromptDevice> Promise { get; } = promise;
    }
}
