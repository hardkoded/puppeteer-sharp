#if !CDP_ONLY

using System;
using System.Threading;
using System.Threading.Tasks;
using PuppeteerSharp.Bidi.Core;
using PuppeteerSharp.Helpers;
using WebDriverBiDi.Bluetooth;

namespace PuppeteerSharp.Bidi;

internal class BidiDeviceRequestPromptManager(
    string contextId,
    Session session,
    TimeoutSettings timeoutSettings
) : DeviceRequestPromptManager
{
    private int _enabled;

    internal override async Task<DeviceRequestPrompt> WaitForDevicePromptAsync(
        WaitForOptions options = default
    )
    {
        var cancellationToken = options?.CancellationToken ?? default;
        cancellationToken.ThrowIfCancellationRequested();

        var timeout = options?.Timeout ?? timeoutSettings.Timeout;
        var deferred = new TaskCompletionSource<DeviceRequestPrompt>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var registration = cancellationToken.Register(() =>
            deferred.TrySetCanceled(cancellationToken)
        );

        session.BluetoothRequestDevicePromptUpdated += OnRequestDevicePromptUpdated;

        try
        {
            // The timeout starts before the subscription, as upstream's deferred does.
            var task = deferred.Task.WithTimeout(timeout, t => new TimeoutException(
                $"Waiting for `DeviceRequestPrompt` failed: {t.TotalMilliseconds}ms exceeded"
            ));

            await EnableIfNeededAsync().ConfigureAwait(false);

            return await task.ConfigureAwait(false);
        }
        finally
        {
            session.BluetoothRequestDevicePromptUpdated -= OnRequestDevicePromptUpdated;

            // Ends the timeout wait when the subscription failed.
            deferred.TrySetCanceled();
        }

        void OnRequestDevicePromptUpdated(object sender, RequestDevicePromptUpdatedEventArgs args)
        {
            if (args.BrowsingContextId == contextId)
            {
                deferred.TrySetResult(
                    new BidiDeviceRequestPrompt(contextId, args.PromptId, session, args.Devices)
                );
            }
        }
    }

    private async Task EnableIfNeededAsync()
    {
        if (Interlocked.Exchange(ref _enabled, 1) == 0)
        {
            await session
                .SubscribeAsync(["bluetooth.requestDevicePromptUpdated"], [contextId])
                .ConfigureAwait(false);
        }
    }
}

#endif
