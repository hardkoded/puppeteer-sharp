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
        var device = await prompt.WaitForDeviceAsync(device => device.Name == "My Device 1");
        Assert.That(device.Id, Is.EqualTo("0001"));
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

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should be able to abort"
        )
    ]
    public void ShouldBeAbleToAbort()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000", Devices = [] }
        );
        using var cts = new CancellationTokenSource();
        var task = prompt.WaitForDeviceAsync(
            _ => false,
            new WaitForOptions { CancellationToken = cts.Token }
        );
        cts.Cancel();
        Assert.CatchAsync<OperationCanceledException>(() => task);
    }

    [
        Test,
        PuppeteerTest(
            "DeviceRequestPrompt.test.ts",
            "DeviceRequestPrompt.waitForDevice",
            "should return same device from multiple watchdogs"
        )
    ]
    public async Task ShouldReturnSameDeviceFromMultipleWatchdogs()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000", Devices = [] }
        );
        var promptTask = prompt.WaitForDeviceAsync(device => device.Name == "My Device 1");
        var promptTask2 = prompt.WaitForDeviceAsync(device => device.Name == "My Device 1");
        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = new DeviceAccessDeviceRequestPromptedResponse()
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
                }.ToJsonElement(),
            }
        );
        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = new DeviceAccessDeviceRequestPromptedResponse()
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
                }.ToJsonElement(),
            }
        );
        Assert.That(await promptTask2, Is.SameAs(await promptTask));
    }

    [
        Test,
        PuppeteerTest(
            "puppeteer-sharp.spec.ts",
            "PuppeteerSharp",
            "should find a device that arrives while the known devices are filtered"
        )
    ]
    public async Task ShouldFindADeviceThatArrivesWhileTheKnownDevicesAreFiltered()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000", Devices = [] }
        );
        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = new DeviceAccessDeviceRequestPromptedResponse()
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
                }.ToJsonElement(),
            }
        );
        var device = await prompt.WaitForDeviceAsync(
            device =>
            {
                if (device.Name == "My Device 1")
                {
                    return true;
                }

                // A device that arrives in the middle of the scan, on another thread as the
                // connection does. The scan must not block it.
                Assert.That(Task.Run(() => EmitSecondDevice(client)).Wait(500), Is.True);
                return false;
            },
            new WaitForOptions(1000)
        );

        Assert.That(device.Name, Is.EqualTo("My Device 1"));
    }

    [
        Test,
        PuppeteerTest(
            "puppeteer-sharp.spec.ts",
            "PuppeteerSharp",
            "should fail only the wait whose device filter throws"
        )
    ]
    public async Task ShouldFailOnlyTheWaitWhoseDeviceFilterThrows()
    {
        var client = new MockCDPSession();
        var timeoutSettings = new TimeoutSettings();
        var prompt = new CdpDeviceRequestPrompt(
            client,
            timeoutSettings,
            new DeviceAccessDeviceRequestPromptedResponse() { Id = "000", Devices = [] }
        );
        var failingTask = prompt.WaitForDeviceAsync(
            _ => throw new InvalidOperationException("filter failed"),
            new WaitForOptions(1000)
        );
        var deviceTask = prompt.WaitForDeviceAsync(_ => true, new WaitForOptions(1000));

        EmitSecondDevice(client);

        Assert.ThrowsAsync<InvalidOperationException>(() => failingTask);
        Assert.That((await deviceTask).Name, Is.EqualTo("My Device 1"));
    }

    private static void EmitSecondDevice(MockCDPSession client) =>
        client.OnMessage(
            new ConnectionResponse()
            {
                Method = "DeviceAccess.deviceRequestPrompted",
                Params = new DeviceAccessDeviceRequestPromptedResponse()
                {
                    Id = "000",
                    Devices =
                    [
                        new DeviceAccessDeviceRequestPromptedResponse.DeviceAccessDevice()
                        {
                            Name = "My Device 1",
                            Id = "0001",
                        },
                    ],
                }.ToJsonElement(),
            }
        );
}
