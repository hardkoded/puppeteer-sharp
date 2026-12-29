using System;
using NUnit.Framework;
using PuppeteerSharp.Bidi;

namespace PuppeteerSharp.Tests.UtilitiesTests;

public class BidiCookieHelperTests
{
    private const long Expires = 1893456000;

    private static readonly DateTime _expectedExpires = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Test]
    public void ShouldConvertExpiresToAUtcDateTime()
    {
        var result = BidiCookieHelper.ConvertExpiresToUtcDateTime(Expires + 0.5);

        Assert.That(result, Is.EqualTo(_expectedExpires));

        // DateTime equality ignores the kind, and a wrong one shifts the expiry only outside UTC.
        Assert.That(result.Kind, Is.EqualTo(DateTimeKind.Utc));
    }

    [Test]
    public void ShouldKeepTheExpiresOfACookieParam()
    {
        var cookie = BidiCookieHelper.PuppeteerToBidiCookie(
            new CookieParam
            {
                Name = "name",
                Value = "value",
                Expires = Expires,
            },
            "localhost"
        );

        Assert.That(cookie.Expires, Is.EqualTo(_expectedExpires));
    }

    [Test]
    public void ShouldKeepTheExpiresOfACookieData()
    {
        var cookie = BidiCookieHelper.PuppeteerCookieDataToBidiCookie(
            new CookieData
            {
                Name = "name",
                Value = "value",
                Expires = Expires,
            },
            "localhost"
        );

        Assert.That(cookie.Expires, Is.EqualTo(_expectedExpires));
    }
}
