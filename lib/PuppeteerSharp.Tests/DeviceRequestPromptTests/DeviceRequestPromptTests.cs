using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.DeviceRequestPromptTests;

public class DeviceRequestPromptTests : PuppeteerPageBaseTest
{
    public DeviceRequestPromptTests()
        : base()
    {
        DefaultOptions = TestConstants.DefaultBrowserOptions();
        DefaultOptions.AcceptInsecureCerts = true;
        DefaultOptions.Args =
        [
            .. DefaultOptions.Args,
            "--enable-features=WebBluetoothNewPermissionsBackend",
        ];
    }

    [
        Test,
        PuppeteerTest(
            "device-request-prompt.spec",
            "device request prompt",
            "does not crash",
            Timeout = 1_000
        )
    ]
    public async Task DoesNotCrash()
    {
        await Page.GoToAsync($"{TestConstants.HttpsPrefix}/empty.html");

        Assert.ThrowsAsync<TimeoutException>(() =>
            Page.WaitForDevicePromptAsync(new WaitForOptions(10))
        );
    }

    [Test, PuppeteerTest("device-request-prompt.spec", "device request prompt", "can be aborted")]
    public void CanBeAborted()
    {
        using var cts = new CancellationTokenSource();
        var task = Page.WaitForDevicePromptAsync(
            new WaitForOptions { CancellationToken = cts.Token }
        );

        cts.Cancel();

        Assert.CatchAsync<OperationCanceledException>(async () => await task);
    }

    [
        Test,
        PuppeteerTest(
            "device-request-prompt.spec",
            "device request prompt",
            "rejects immediately when the signal is already aborted"
        )
    ]
    public void RejectsImmediatelyWhenTheSignalIsAlreadyAborted()
    {
        Assert.CatchAsync<OperationCanceledException>(() =>
            Page.WaitForDevicePromptAsync(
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
            "device-request-prompt.spec",
            "device request prompt",
            "removes the abort listener once the wait settles"
        )
    ]
    public async Task RemovesTheAbortListenerOnceTheWaitSettles()
    {
        await Page.GoToAsync($"{TestConstants.HttpsPrefix}/empty.html");

        using var cts = new CancellationTokenSource();
        Assert.ThrowsAsync<TimeoutException>(() =>
            Page.WaitForDevicePromptAsync(
                new WaitForOptions { CancellationToken = cts.Token, Timeout = 10 }
            )
        );

        Assert.That(cts.GetAbortListenerCount(), Is.Zero);
    }
}
