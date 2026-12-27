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
using System.Threading;
using System.Threading.Tasks;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Helpers.Json;

namespace PuppeteerSharp.Cdp;

internal class CdpDeviceRequestPromptManager : DeviceRequestPromptManager
{
    private readonly TimeoutSettings _timeoutSettings;
    private readonly HashSet<
        TaskCompletionSource<DeviceRequestPrompt>
    > _deviceRequestPromptDeferreds = [];

    private ICDPSession _client;

    internal CdpDeviceRequestPromptManager(ICDPSession client, TimeoutSettings timeoutSettings)
    {
        _client = client;
        _timeoutSettings = timeoutSettings;
        _client.MessageReceived += OnMessageReceived;
    }

    internal override async Task<DeviceRequestPrompt> WaitForDevicePromptAsync(
        WaitForOptions options = default
    )
    {
        var client = _client
            ?? throw new PuppeteerException(
                "Cannot wait for device prompt through detached session!"
            );

        var cancellationToken = options?.CancellationToken ?? default;
        cancellationToken.ThrowIfCancellationRequested();

        var timeout = options?.Timeout ?? _timeoutSettings.Timeout;
        var deferred = new TaskCompletionSource<DeviceRequestPrompt>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        bool needsEnable;

        lock (_deviceRequestPromptDeferreds)
        {
            needsEnable = _deviceRequestPromptDeferreds.Count == 0;
            _deviceRequestPromptDeferreds.Add(deferred);
        }

        using var registration = cancellationToken.Register(() =>
        {
            // A canceled wait leaves the set at once, so no prompt is built for it.
            lock (_deviceRequestPromptDeferreds)
            {
                _deviceRequestPromptDeferreds.Remove(deferred);
            }

            deferred.TrySetCanceled(cancellationToken);
        });

        try
        {
            // The timeout starts before the command, as upstream's deferred does.
            var task = deferred.Task.WithTimeout(timeout, t => new TimeoutException(
                $"Waiting for `DeviceRequestPrompt` failed: {t.TotalMilliseconds}ms exceeded"
            ));
            var enableTask = needsEnable
                ? client.SendAsync("DeviceAccess.enable")
                : Task.CompletedTask;

            // Either task can still be running when the other ends the wait. A later failure
            // must not go unobserved.
            ObserveFault(task);
            ObserveFault(enableTask);

            await new[] { task, enableTask }.WhenAllFailFast().ConfigureAwait(false);

            return await task.ConfigureAwait(false);
        }
        finally
        {
            lock (_deviceRequestPromptDeferreds)
            {
                _deviceRequestPromptDeferreds.Remove(deferred);
            }

            // Ends the timeout wait when the command failed.
            deferred.TrySetCanceled();
        }
    }

    private static void ObserveFault(Task task) =>
        _ = task.ContinueWith(
            t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );

    private void OnMessageReceived(object sender, MessageEventArgs e)
    {
        try
        {
            switch (e.MessageID)
            {
                case "DeviceAccess.deviceRequestPrompted":
                    OnDeviceRequestPrompted(
                        e.MessageData.ToObject<DeviceAccessDeviceRequestPromptedResponse>()
                    );
                    break;
                case "Target.detachedFromTarget":
                    _client = null;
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

    private void OnDeviceRequestPrompted(DeviceAccessDeviceRequestPromptedResponse e)
    {
        lock (_deviceRequestPromptDeferreds)
        {
            if (_deviceRequestPromptDeferreds.Count == 0)
            {
                return;
            }

            if (_client == null)
            {
                foreach (var deferred in _deviceRequestPromptDeferreds)
                {
                    deferred.TrySetException(
                        new PuppeteerException(
                            "Session closed. Most likely the target has been closed."
                        )
                    );
                }
            }
            else
            {
                var devicePrompt = new CdpDeviceRequestPrompt(_client, _timeoutSettings, e);

                foreach (var deferred in _deviceRequestPromptDeferreds)
                {
                    deferred.TrySetResult(devicePrompt);
                }
            }

            _deviceRequestPromptDeferreds.Clear();
        }
    }
}
