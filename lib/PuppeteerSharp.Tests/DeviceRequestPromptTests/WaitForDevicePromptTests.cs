using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Cdp.Messaging;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.DeviceRequestPromptTests
{
    public class WaitForDevicePromptTests : PuppeteerPageBaseTest
    {
        public async Task Usage()
        {
            #region devicerequestprompt_usage
            var promptTask = Page.WaitForDevicePromptAsync();
            await Task.WhenAll(promptTask, Page.ClickAsync("#connect-bluetooth"));

            var devicePrompt = await promptTask;
            await devicePrompt.SelectAsync(
                await devicePrompt
                    .WaitForDeviceAsync(device => device.Name.Contains("My Device"))
                    .ConfigureAwait(false)
            );
            #endregion
        }

        public async Task PageUsage()
        {
            #region ipagewaitfordevicepromptasync_usage
            var promptTask = Page.WaitForDevicePromptAsync();
            await Task.WhenAll(promptTask, Page.ClickAsync("#connect-bluetooth"));

            var devicePrompt = await promptTask;
            await devicePrompt.SelectAsync(
                await devicePrompt
                    .WaitForDeviceAsync(device => device.Name.Contains("My Device"))
                    .ConfigureAwait(false)
            );
            #endregion
        }

        public async Task FrameUsage()
        {
            var frame = Page.MainFrame;
            #region iframewaitfordevicepromptasync_usage
            var promptTask = frame.WaitForDevicePromptAsync();
            await Task.WhenAll(promptTask, Page.ClickAsync("#connect-bluetooth"));

            var devicePrompt = await promptTask;
            await devicePrompt.SelectAsync(
                await devicePrompt
                    .WaitForDeviceAsync(device => device.Name.Contains("My Device"))
                    .ConfigureAwait(false)
            );
            #endregion
        }

        [
            Test,
            PuppeteerTest(
                "DeviceRequestPrompt.test.ts",
                "waitForDevicePrompt",
                "should return prompt"
            )
        ]
        public async Task ShouldReturnPrompt()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);
            var promptTask = manager.WaitForDevicePromptAsync();
            var promptData = new DeviceAccessDeviceRequestPromptedResponse()
            {
                Id = "00000000000000000000000000000000",
            };

            client.OnMessage(
                new ConnectionResponse()
                {
                    Method = "DeviceAccess.deviceRequestPrompted",
                    Params = promptData.ToJsonElement(),
                }
            );

            await promptTask;
        }

        [
            Test,
            PuppeteerTest(
                "DeviceRequestPrompt.test.ts",
                "waitForDevicePrompt",
                "should respect timeout"
            )
        ]
        public void ShouldRespectTimeout()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);
            Assert.ThrowsAsync<TimeoutException>(() =>
                manager.WaitForDevicePromptAsync(new WaitForOptions(1))
            );
        }

        [
            Test,
            PuppeteerTest(
                "DeviceRequestPrompt.test.ts",
                "waitForDevicePrompt",
                "should respect default timeout when there is no custom timeout"
            )
        ]
        public void ShouldRespectDefaultTimeoutWhenThereIsNoCustomTimeout()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);
            timeoutSettings.Timeout = 1;
            Assert.ThrowsAsync<TimeoutException>(() => manager.WaitForDevicePromptAsync());
        }

        [
            Test,
            PuppeteerTest(
                "DeviceRequestPrompt.test.ts",
                "waitForDevicePrompt",
                "should prioritize exact timeout over default timeout"
            )
        ]
        public void ShouldPrioritizeExactTimeoutOverDefaultTimeout()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);
            timeoutSettings.Timeout = 0;
            Assert.ThrowsAsync<TimeoutException>(() =>
                manager.WaitForDevicePromptAsync(new WaitForOptions(1))
            );
        }

        [
            Test,
            PuppeteerTest(
                "DeviceRequestPrompt.test.ts",
                "waitForDevicePrompt",
                "should work with no timeout"
            )
        ]
        public async Task ShouldWorkWithNoTimeout()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);
            var promptTask = manager.WaitForDevicePromptAsync(new WaitForOptions(0));
            var promptData = new DeviceAccessDeviceRequestPromptedResponse()
            {
                Id = "00000000000000000000000000000000",
            };

            await Task.Delay(50);

            client.OnMessage(
                new ConnectionResponse()
                {
                    Method = "DeviceAccess.deviceRequestPrompted",
                    Params = promptData.ToJsonElement(),
                }
            );

            await promptTask;
        }

        [
            Test,
            PuppeteerTest(
                "DeviceRequestPrompt.test.ts",
                "waitForDevicePrompt",
                "should reject immediately when the signal is already aborted"
            )
        ]
        public void ShouldRejectImmediatelyWhenTheSignalIsAlreadyAborted()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);

            Assert.CatchAsync<OperationCanceledException>(() =>
                manager.WaitForDevicePromptAsync(
                    new WaitForOptions
                    {
                        CancellationToken = new CancellationToken(true),
                        Timeout = 1000,
                    }
                )
            );
            Assert.That(client.SentCount, Is.Zero);
        }

        [
            Test,
            PuppeteerTest(
                "DeviceRequestPrompt.test.ts",
                "waitForDevicePrompt",
                "should return the same prompt when there are many watchdogs simultaneously"
            )
        ]
        public async Task ShouldReturnTheSamePromptWhenThereAreManyWatchdogsSimultaneously()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);
            var promptTask = manager.WaitForDevicePromptAsync();
            var promptTask2 = manager.WaitForDevicePromptAsync();
            var promptData = new DeviceAccessDeviceRequestPromptedResponse()
            {
                Id = "00000000000000000000000000000000",
            };

            client.OnMessage(
                new ConnectionResponse()
                {
                    Method = "DeviceAccess.deviceRequestPrompted",
                    Params = promptData.ToJsonElement(),
                }
            );

            await Task.WhenAll(promptTask, promptTask2);
            Assert.That(promptTask2.Result, Is.EqualTo(promptTask.Result));
        }

        [
            Test,
            PuppeteerTest(
                "DeviceRequestPrompt.test.ts",
                "waitForDevicePrompt",
                "should listen and shortcut when there are no watchdogs"
            )
        ]
        public void ShouldListenAndShortcutWhenThereAreNoWatchdogs()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);
            client.OnMessage(
                new ConnectionResponse()
                {
                    Method = "DeviceAccess.deviceRequestPrompted",
                    Params = new DeviceAccessDeviceRequestPromptedResponse()
                    {
                        Id = "00000000000000000000000000000000",
                    }.ToJsonElement(),
                }
            );
            Assert.That(manager, Is.Not.Null);
        }

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp.spec.ts",
                "PuppeteerSharp",
                "should not cancel the other device prompt waits"
            )
        ]
        public async Task ShouldNotCancelTheOtherDevicePromptWaits()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);
            using var cts = new CancellationTokenSource();
            var canceledTask = manager.WaitForDevicePromptAsync(
                new WaitForOptions { CancellationToken = cts.Token }
            );
            var promptTask = manager.WaitForDevicePromptAsync();

            cts.Cancel();
            Assert.CatchAsync<OperationCanceledException>(() => canceledTask);
            client.OnMessage(
                new ConnectionResponse()
                {
                    Method = "DeviceAccess.deviceRequestPrompted",
                    Params = new DeviceAccessDeviceRequestPromptedResponse()
                    {
                        Id = "00000000000000000000000000000000",
                    }.ToJsonElement(),
                }
            );

            Assert.That(await promptTask, Is.Not.Null);
        }

        [
            Test,
            PuppeteerTest(
                "puppeteer-sharp.spec.ts",
                "PuppeteerSharp",
                "should not build a prompt when there are no watchdogs"
            )
        ]
        public void ShouldNotBuildAPromptWhenThereAreNoWatchdogs()
        {
            var client = new MockCDPSession();
            var timeoutSettings = new TimeoutSettings();
            var manager = new CdpDeviceRequestPromptManager(client, timeoutSettings);

            // A wait that has ended is not a watchdog anymore.
            using var cts = new CancellationTokenSource();
            var canceledTask = manager.WaitForDevicePromptAsync(
                new WaitForOptions { CancellationToken = cts.Token }
            );
            cts.Cancel();
            Assert.CatchAsync<OperationCanceledException>(() => canceledTask);

            client.OnMessage(
                new ConnectionResponse()
                {
                    Method = "DeviceAccess.deviceRequestPrompted",
                    Params = new DeviceAccessDeviceRequestPromptedResponse()
                    {
                        Id = "00000000000000000000000000000000",
                    }.ToJsonElement(),
                }
            );
            // Only the manager listens. A prompt would have subscribed too.
            Assert.That(client.SubscriberCount, Is.EqualTo(1));
        }
    }
}
