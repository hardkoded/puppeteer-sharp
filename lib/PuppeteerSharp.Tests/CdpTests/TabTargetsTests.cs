using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.CdpTests;

public class TabTargetsTests : PuppeteerPageBaseTest
{
    [
        Test,
        PuppeteerTest(
            "tabTargets.spec",
            "Tab targets",
            "should report the tab target as the parent of the page target"
        )
    ]
    [System.Obsolete]
    public void ShouldReportTheTabTargetAsTheParentOfThePageTarget()
    {
        var pageTarget = Page.Target;
        var tabTarget = pageTarget.Parent;

        Assert.That(tabTarget.Type, Is.EqualTo(TargetType.Tab));
        Assert.That(tabTarget.Parent, Is.Null);
        Assert.That(tabTarget.Subtype, Is.Null);
        Assert.That(pageTarget.Subtype, Is.Null);
        Assert.That(Browser.Targets(), Does.Contain(tabTarget));
        Assert.That(Context.Targets(), Does.Contain(tabTarget));
    }

    [
        Test,
        PuppeteerTest(
            "tabTargets.spec",
            "Tab targets",
            "should return the same page for the tab target and its page target"
        )
    ]
    [System.Obsolete]
    public async Task ShouldReturnTheSamePageForTheTabTargetAndItsPageTarget()
    {
        var tabTarget = Page.Target.Parent;

        Assert.That(await tabTarget.PageAsync(), Is.SameAs(Page));
        Assert.That(await tabTarget.AsPageAsync(), Is.SameAs(Page));
        Assert.That(await Context.PagesAsync(), Is.EqualTo(new[] { Page }));
    }

    [
        Test,
        PuppeteerTest(
            "tabTargets.spec",
            "Tab targets",
            "should emit target events for the tab target and its page target"
        )
    ]
    [System.Obsolete]
    public async Task ShouldEmitTargetEventsForTheTabTargetAndItsPageTarget()
    {
        var createdTargets = new List<ITarget>();
        var destroyedTargets = new List<ITarget>();
        Context.TargetCreated += (_, e) =>
        {
            lock (createdTargets)
            {
                createdTargets.Add(e.Target);
            }
        };

        var tabDestroyed = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        ITarget tabTarget = null;
        Context.TargetDestroyed += (_, e) =>
        {
            lock (destroyedTargets)
            {
                destroyedTargets.Add(e.Target);
            }

            if (e.Target == tabTarget)
            {
                tabDestroyed.TrySetResult(true);
            }
        };

        var newPage = await Context.NewPageAsync();
        var pageTarget = newPage.Target;
        tabTarget = pageTarget.Parent;
        Assert.That(createdTargets, Does.Contain(tabTarget));
        Assert.That(createdTargets, Does.Contain(pageTarget));

        await Task.WhenAll(tabDestroyed.Task.WithTimeout(), newPage.CloseAsync());
        Assert.That(destroyedTargets, Does.Contain(pageTarget));
        Assert.That(destroyedTargets, Does.Contain(tabTarget));
    }

    [
        Test,
        PuppeteerTest(
            "tabTargets.spec",
            "Tab targets",
            "should update tabTarget.url() when the page navigates"
        )
    ]
    [System.Obsolete]
    public async Task ShouldUpdateTabTargetUrlWhenThePageNavigates()
    {
        var tabTarget = Page.Target.Parent;

        Assert.That(tabTarget.Url, Is.EqualTo(Page.Url));

        await Page.GoToAsync(TestConstants.EmptyPage);
        Assert.That(tabTarget.Url, Is.EqualTo(TestConstants.EmptyPage));
        Assert.That(tabTarget.Url, Is.EqualTo(Page.Url));

        var crossProcessUrl = TestConstants.CrossProcessUrl + "/empty.html";
        await Page.GoToAsync(crossProcessUrl);
        Assert.That(tabTarget.Url, Is.EqualTo(crossProcessUrl));
        Assert.That(tabTarget.Url, Is.EqualTo(Page.Url));
    }

    [
        Test,
        PuppeteerTest(
            "tabTargets.spec",
            "Tab targets",
            "should return the live URL from tabTarget.url() for a new tab and popup"
        )
    ]
    [System.Obsolete]
    public async Task ShouldReturnTheLiveUrlFromTabTargetUrlForANewTabAndPopup()
    {
        var newPage = await Browser.NewPageAsync();
        try
        {
            var newTabTarget = newPage.Target.Parent;
            Assert.That(newTabTarget.Url, Is.EqualTo(TestConstants.AboutBlank));

            await newPage.GoToAsync(TestConstants.EmptyPage);
            Assert.That(newTabTarget.Url, Is.EqualTo(TestConstants.EmptyPage));
        }
        finally
        {
            await newPage.CloseAsync();
        }

        await Page.GoToAsync(TestConstants.EmptyPage);
        var popupUrl = TestConstants.CrossProcessUrl + "/empty.html";
        var popupTargetTask = Browser.WaitForTargetAsync(target =>
            target.Type == TargetType.Page && target.Url == popupUrl
        );
        await Task.WhenAll(
            popupTargetTask,
            Page.EvaluateFunctionAsync("url => { window.open(url); }", popupUrl)
        );
        var popupTarget = await popupTargetTask;
        var popupPage = await popupTarget.PageAsync();
        try
        {
            var popupTabTarget = popupTarget.Parent;
            Assert.That(popupTabTarget.Type, Is.EqualTo(TargetType.Tab));
            Assert.That(popupTabTarget.Url, Is.EqualTo(popupUrl));
            Assert.That(popupTabTarget.Url, Is.EqualTo(popupPage.Url));
        }
        finally
        {
            await popupPage.CloseAsync();
        }
    }
}
