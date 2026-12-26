using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.DeviceRequestPromptTests;

public class DeviceRequestPromptWaitForDeviceTests : PuppeteerPageBaseTest
{
    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should reject immediately when the signal is already aborted"
        )
    ]
    public void ShouldRejectImmediatelyWhenTheSignalIsAlreadyAborted()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse()
            {
                Id = "00000000000000000000000000000000",
                Devices = [],
            }
        );

        Assert.CatchAsync<OperationCanceledException>(() =>
            prompt.WaitForDeviceAsync(
                _ => true,
                new WaitForOptions
                {
                    CancellationToken = new CancellationToken(true),
                    Timeout = 1000,
                }
            )
        );
    }

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should return first matching device"
        )
    ]
    public async Task ShouldReturnFirstMatchingDevice()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse()
            {
                Id = "00000000000000000000000000000000",
            }
        );
        var promptTask = prompt.WaitForDeviceAsync(device => device.Name == "My Device 1");

        var promptData = new DeviceAccessDeviceRequestPromptedResponse()
        {
            Id = "00000000000000000000000000000000",
            Devices =
            [
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 0",
                    Id = "0000",
                },
            ],
        };

        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = promptData.ToJsonElement(),
            }
        );

        promptData = new DeviceAccessDeviceRequestPromptedResponse()
        {
            Id = "00000000000000000000000000000000",
            Devices =
            [
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 0",
                    Id = "0000",
                },
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 1",
                    Id = "0001",
                },
            ],
        };

        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = promptData.ToJsonElement(),
            }
        );

        var device = await promptTask;
        Assert.That(device.Name, Is.EqualTo("My Device 1"));
    }

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should return first matching device from already known devices"
        )
    ]
    public async Task ShouldReturnFirstMatchingDeviceFromAlreadyKnownDevices()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse()
            {
                Id = "000",
                Devices =
                [
                    new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                    {
                        Name = "My Device 0",
                        Id = "0000",
                    },
                    new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                    {
                        Name = "My Device 1",
                        Id = "0001",
                    },
                ],
            }
        );
        await prompt.WaitForDeviceAsync(device => device.Name == "My Device 1");
    }

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should return device in the devices list"
        )
    ]
    public async Task ShouldReturnDeviceInTheDevicesList()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000" }
        );

        var promptTask = prompt.WaitForDeviceAsync(device => device.Name == "My Device 1");

        var promptData = new DeviceAccessDeviceRequestPromptedResponse()
        {
            Id = "000",
            Devices = new[]
            {
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 0",
                    Id = "0000",
                },
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 1",
                    Id = "0001",
                },
            },
        };

        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = promptData.ToJsonElement(),
            }
        );

        var device = await promptTask;
        Assert.That(prompt.Devices.ToArray(), Does.Contain(device));
    }

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should respect timeout"
        )
    ]
    public void ShouldRespectTimeout()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000" }
        );
        Assert.ThrowsAsync<TimeoutException>(() =>
            prompt.WaitForDeviceAsync(device => device.Name == "My Device 1", new WaitForOptions(1))
        );
    }

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should respect default timeout when there is no custom timeout"
        )
    ]
    public void ShouldRespectDefaultTimeoutWhenThereIsNoCustomTimeout()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000" }
        );
        timeoutSettings.Timeout = 1;
        Assert.ThrowsAsync<TimeoutException>(() =>
            prompt.WaitForDeviceAsync(device => device.Name == "My Device 1")
        );
    }

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should prioritize exact timeout over default timeout"
        )
    ]
    public void ShouldPrioritizeExactTimeoutOverDefaultTimeout()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000" }
        );
        timeoutSettings.Timeout = 0;
        Assert.ThrowsAsync<TimeoutException>(() =>
            prompt.WaitForDeviceAsync(device => device.Name == "My Device 1", new WaitForOptions(1))
        );
    }

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should work with no timeout"
        )
    ]
    public async Task ShouldWorkWithNoTimeout()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000" }
        );
        var deviceTask = prompt.WaitForDeviceAsync(
            device => device.Name == "My Device 1",
            new WaitForOptions(0)
        );

        var promptData = new DeviceAccessDeviceRequestPromptedResponse()
        {
            Id = "000",
            Devices =
            [
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 0",
                    Id = "0000",
                },
            ],
        };

        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = promptData.ToJsonElement(),
            }
        );

        promptData = new DeviceAccessDeviceRequestPromptedResponse()
        {
            Id = "000",
            Devices = new[]
            {
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 1",
                    Id = "0001",
                },
            },
        };

        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = promptData.ToJsonElement(),
            }
        );

        await deviceTask;
    }

    [
        Test,
        PuppeteerTest(
            "puppeteer-sharp.spec.ts",
            "PuppeteerSharp",
            "should not call the device filter again after a match"
        )
    ]
    public async Task ShouldNotCallTheDeviceFilterAgainAfterAMatch()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000" }
        );
        var filteredDevices = new List<string>();
        var deviceTask = prompt.WaitForDeviceAsync(device =>
        {
            filteredDevices.Add(device.Name);
            return true;
        });

        var promptData = new DeviceAccessDeviceRequestPromptedResponse()
        {
            Id = "000",
            Devices =
            [
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 0",
                    Id = "0000",
                },
                new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                {
                    Name = "My Device 1",
                    Id = "0001",
                },
            ],
        };

        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = promptData.ToJsonElement(),
            }
        );

        var matchedDevice = await deviceTask;
        Assert.That(matchedDevice.Name, Is.EqualTo("My Device 0"));
        Assert.That(filteredDevices, Is.EqualTo(new[] { "My Device 0" }));
    }
}
