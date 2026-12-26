using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PuppeteerSharp;

/// <summary>
/// Device request prompts let you respond to the page requesting for a device
/// through an API like WebBluetooth.
/// </summary>
/// <remarks><see cref="DeviceRequestPrompt"/> instances are returned via the <see cref="IPage.WaitForDevicePromptAsync"/>.</remarks>
/// <example>
/// <code source="../PuppeteerSharp.Tests/DeviceRequestPromptTests/WaitForDevicePromptTests.cs" region="DeviceRequestPromptUsage" lang="csharp"/>
/// </example>
public abstract class DeviceRequestPrompt
{
    internal DeviceRequestPrompt() { }

    /// <summary>
    /// Current list of selectable devices.
    /// </summary>
    public List<DeviceRequestPromptDevice> Devices { get; } = [];

    /// <summary>
    /// Select a device in the prompt's list.
    /// </summary>
    /// <param name="device">The device to select.</param>
    /// <returns>A task that resolves after the select message is processed by the browser.</returns>
    public abstract Task SelectAsync(DeviceRequestPromptDevice device);

    /// <summary>
    /// Resolve to the first device in the prompt matching a filter.
    /// </summary>
    /// <param name="filter">The filter to apply.</param>
    /// <param name="options">The options.</param>
    /// <returns>A task that resolves to the first device matching the filter.</returns>
    public abstract Task<DeviceRequestPromptDevice> WaitForDeviceAsync(
        Func<DeviceRequestPromptDevice, bool> filter,
        WaitForOptions options = default
    );

    /// <summary>
    /// Cancel the prompt.
    /// </summary>
    /// <returns>A task that resolves after the cancel message is processed by the browser.</returns>
    public abstract Task CancelAsync();
}
