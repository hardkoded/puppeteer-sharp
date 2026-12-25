using System;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.NetworkRestrictionTests;

public class SpeculationRulesPrefetchTests : PuppeteerBaseTest
{
    private static readonly (string Status, string PrefetchStatus) Blocked = (
        "Failure",
        "PrefetchFailedNetError"
    );

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions Speculation Rules prefetch blocklist",
            "should block matching same-site and cross-site prefetches while allowing non-matching ones"
        )
    ]
    public async Task ShouldBlockMatchingSameSiteAndCrossSitePrefetchesWhileAllowingNonMatchingOnes()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/title.html*"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();
        await page.GoToAsync(TestConstants.ServerUrl + "/empty.html");

        Assert.That(
            await RunPrefetchAsync(page, TestConstants.ServerUrl + "/title.html?blocked-same"),
            Is.EqualTo(Blocked)
        );
        Assert.That(
            (
                await RunPrefetchAsync(page, TestConstants.ServerUrl + "/grid.html?allowed-same")
            ).Status,
            Is.EqualTo("Ready")
        );
        Assert.That(
            await RunPrefetchAsync(
                page,
                TestConstants.CrossProcessUrl + "/title.html?blocked-cross"
            ),
            Is.EqualTo(Blocked)
        );
        Assert.That(
            (
                await RunPrefetchAsync(
                    page,
                    TestConstants.CrossProcessUrl + "/grid.html?allowed-cross"
                )
            ).Status,
            Is.EqualTo("Ready")
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions Speculation Rules prefetch blocklist",
            "should block prefetches that redirect to a URL in the blocklist"
        )
    ]
    public async Task ShouldBlockPrefetchesThatRedirectToAUrlInTheBlocklist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.BlockList = ["*://*:*/title.html*"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();
        await page.GoToAsync(TestConstants.ServerUrl + "/empty.html");

        Server.SetRedirect(
            "/prefetch-redirect",
            TestConstants.ServerUrl + "/title.html?blocked-redirect"
        );

        Assert.That(
            await RunPrefetchAsync(page, TestConstants.ServerUrl + "/prefetch-redirect"),
            Is.EqualTo(Blocked)
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions Speculation Rules prefetch allowlist",
            "should only allow prefetches matching the allowlist"
        )
    ]
    public async Task ShouldOnlyAllowPrefetchesMatchingTheAllowlist()
    {
        var options = TestConstants.DefaultBrowserOptions();
        options.Allowlist = ["*://*:*/empty.html", "*://*:*/grid.html*"];

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();
        await page.GoToAsync(TestConstants.ServerUrl + "/empty.html");

        Assert.That(
            (
                await RunPrefetchAsync(
                    page,
                    TestConstants.ServerUrl + "/grid.html?allowlisted-same"
                )
            ).Status,
            Is.EqualTo("Ready")
        );
        Assert.That(
            (
                await RunPrefetchAsync(
                    page,
                    TestConstants.CrossProcessUrl + "/grid.html?allowlisted-cross"
                )
            ).Status,
            Is.EqualTo("Ready")
        );
        Assert.That(
            await RunPrefetchAsync(page, TestConstants.ServerUrl + "/title.html?denied-same"),
            Is.EqualTo(Blocked)
        );
        Assert.That(
            await RunPrefetchAsync(
                page,
                TestConstants.CrossProcessUrl + "/title.html?denied-cross"
            ),
            Is.EqualTo(Blocked)
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions Speculation Rules prefetch no restrictions",
            "should allow same-site and cross-site prefetches"
        )
    ]
    public async Task ShouldAllowSameSiteAndCrossSitePrefetches()
    {
        var options = TestConstants.DefaultBrowserOptions();

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();
        await page.GoToAsync(TestConstants.ServerUrl + "/empty.html");

        Assert.That(
            (
                await RunPrefetchAsync(
                    page,
                    TestConstants.ServerUrl + "/title.html?no-restrictions-same"
                )
            ).Status,
            Is.EqualTo("Ready")
        );
        Assert.That(
            (
                await RunPrefetchAsync(
                    page,
                    TestConstants.CrossProcessUrl + "/title.html?no-restrictions-cross"
                )
            ).Status,
            Is.EqualTo("Ready")
        );
    }

    [
        Test,
        PuppeteerTest(
            "network_restrictions.spec",
            "Network Restrictions Speculation Rules prefetch dynamic restrictions",
            "applies and clears restrictions on prefetches"
        )
    ]
    public async Task AppliesAndClearsRestrictionsOnPrefetches()
    {
        var options = TestConstants.DefaultBrowserOptions();

        await using var browser = await Puppeteer.LaunchAsync(options, TestConstants.LoggerFactory);
        await using var page = await browser.NewPageAsync();
        await page.GoToAsync(TestConstants.ServerUrl + "/empty.html");

        Assert.That(
            (
                await RunPrefetchAsync(page, TestConstants.ServerUrl + "/title.html?dynamic-1")
            ).Status,
            Is.EqualTo("Ready")
        );

        await browser.RestrictNetworkAsync(
            new NetworkRestrictions { BlockList = ["*://*:*/title.html*"] }
        );
        Assert.That(
            await RunPrefetchAsync(page, TestConstants.ServerUrl + "/title.html?dynamic-2"),
            Is.EqualTo(Blocked)
        );
        Assert.That(
            await RunPrefetchAsync(page, TestConstants.CrossProcessUrl + "/title.html?dynamic-3"),
            Is.EqualTo(Blocked)
        );

        await browser.RestrictNetworkAsync();
        Assert.That(
            (
                await RunPrefetchAsync(page, TestConstants.ServerUrl + "/title.html?dynamic-4")
            ).Status,
            Is.EqualTo("Ready")
        );
    }

    /// <summary>
    /// Triggers a Speculation Rules prefetch for <paramref name="url"/> and waits for the
    /// <c>Preload.prefetchStatusUpdated</c> CDP event to reach a terminal status
    /// (<c>Ready</c> or <c>Failure</c>).
    /// </summary>
    private static async Task<(string Status, string PrefetchStatus)> RunPrefetchAsync(
        IPage page,
        string url
    )
    {
        var client = await page.CreateCDPSessionAsync();
        try
        {
            await client.SendAsync("Preload.enable");
            var statusSource = new TaskCompletionSource<(string Status, string PrefetchStatus)>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
            client.MessageReceived += (_, e) =>
            {
                if (
                    e.MessageID == "Preload.prefetchStatusUpdated"
                    && e.MessageData.GetProperty("prefetchUrl").GetString() == url
                    && e.MessageData.GetProperty("status").GetString() is "Ready" or "Failure"
                )
                {
                    statusSource.TrySetResult(
                        (
                            e.MessageData.GetProperty("status").GetString(),
                            e.MessageData.GetProperty("prefetchStatus").GetString()
                        )
                    );
                }
            };
            await page.EvaluateFunctionAsync(
                @"prefetchUrl => {
                    const script = document.createElement('script');
                    script.type = 'speculationrules';
                    script.textContent = JSON.stringify({
                        prefetch: [{source: 'list', urls: [prefetchUrl]}],
                    });
                    document.head.appendChild(script);
                }",
                url
            );

            // Bounded, so a missing event fails this test instead of hanging the run.
            return await statusSource.Task.WaitAsync(
                TimeSpan.FromMilliseconds(TestConstants.DefaultPuppeteerTimeout)
            );
        }
        finally
        {
            await client.DetachAsync();
        }
    }
}
