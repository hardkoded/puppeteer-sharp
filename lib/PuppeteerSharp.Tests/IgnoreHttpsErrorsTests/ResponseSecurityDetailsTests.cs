using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Connections.Features;
using NUnit.Framework;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.IgnoreHttpsErrorsTests
{
    public class ResponseSecurityDetailsTests : PuppeteerPageBaseTest
    {
        public ResponseSecurityDetailsTests()
            : base()
        {
            DefaultOptions = TestConstants.DefaultBrowserOptions();
            DefaultOptions.AcceptInsecureCerts = true;
        }

        [
            Test,
            PuppeteerTest(
                "acceptInsecureCerts.spec",
                "acceptInsecureCerts Response.securityDetails",
                "should work"
            )
        ]
        public async Task ShouldWork()
        {
            // Checking for the TLS socket is it is in upstreams proves to be flaky in .NET Framework.
            // We don't need to test that here.

            var response = await Page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");
            Assert.Multiple(() =>
            {
                Assert.That(response.Status, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(response.SecurityDetails, Is.Not.Null);
            });
            Assert.That(response.SecurityDetails.Protocol, Does.Contain("TLS"));
        }

        [
            Test,
            PuppeteerTest(
                "acceptInsecureCerts.spec",
                "acceptInsecureCerts Response.securityDetails",
                "should be |null| for non-secure requests"
            )
        ]
        public async Task ShouldBeNullForNonSecureRequests()
        {
            var response = await Page.GoToAsync(TestConstants.EmptyPage);
            Assert.That(response.SecurityDetails, Is.Null);
        }

        [
            Test,
            PuppeteerTest(
                "acceptInsecureCerts.spec",
                "acceptInsecureCerts Response.securityDetails",
                "Network redirects should report SecurityDetails"
            )
        ]
        public async Task NetworkRedirectsShouldReportSecurityDetails()
        {
            HttpsServer.SetRedirect("/plzredirect", "/empty.html");
            var responses = new List<IResponse>();
            Page.Response += (_, e) =>
            {
                // Chrome asks for the favicon after the load event. On a cold .NET process,
                // that response can arrive before GoToAsync returns.
                if (!TestUtils.IsFavicon(e.Response.Request))
                {
                    responses.Add(e.Response);
                }
            };

            var requestTask = HttpsServer.WaitForRequest("/plzredirect", request =>
                request.HttpContext.Features.Get<ITlsHandshakeFeature>().Protocol
            );
            await Task.WhenAll(
                requestTask,
                Page.GoToAsync(TestConstants.HttpsPrefix + "/plzredirect")
            );

            Assert.That(responses, Has.Count.EqualTo(2));
            Assert.That(responses[0].Status, Is.EqualTo(HttpStatusCode.Found));
            var securityDetails = responses[0].SecurityDetails;
            Assert.That(
                TestUtils.CurateProtocol(securityDetails.Protocol),
                Is.EqualTo(TestUtils.CurateProtocol(requestTask.Result.ToString()))
            );
        }
    }
}
