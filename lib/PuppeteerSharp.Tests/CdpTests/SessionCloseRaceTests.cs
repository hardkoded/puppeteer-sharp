using System;
using System.Threading.Tasks;
using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Helpers;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.CdpTests;

// Upstream runs on one thread, so a session cannot close while a command is being sent.
public class SessionCloseRaceTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(5);

    [Test]
    public void ShouldFailACommandWhenTheSessionClosesWhileItIsBeingSent()
    {
        using var transport = new UnloadedTabsTests.MockTransport();
        using var connection = Connection.CreateFromTransport(transport, new ConnectOptions());
        var session = new CdpCDPSession(connection, TargetType.Page, "session", null);

        Assert.ThrowsAsync<TargetClosedException>(() =>
            session
                .SendAsync("Runtime.enable", new CloseOnSerialize(() => session.Close("closed")))
                .WithTimeout(_timeout)
        );
    }

    [Test]
    public void ShouldFailACommandWhenTheConnectionClosesWhileItIsBeingSent()
    {
        using var transport = new UnloadedTabsTests.MockTransport();
        using var connection = Connection.CreateFromTransport(transport, new ConnectOptions());

        Assert.ThrowsAsync<TargetClosedException>(() =>
            connection
                .SendAsync(
                    "Browser.getVersion",
                    new CloseOnSerialize(() => connection.Close("closed"))
                )
                .WithTimeout(_timeout)
        );
    }

    // The arguments are serialized between the closed check and the registration of the command.
    private sealed class CloseOnSerialize(Action close)
    {
        public bool Closed
        {
            get
            {
                close();
                return true;
            }
        }
    }
}
