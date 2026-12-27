using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Connections.Features;
using NUnit.Framework;
using PuppeteerSharp.Helpers;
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
            var requestTask = HttpsServer.WaitForRequest("/empty.html", request =>
                request.HttpContext.Features.Get<ITlsHandshakeFeature>().Protocol
            );
            var responseTask = Page.GoToAsync(TestConstants.HttpsPrefix + "/empty.html");

            await Task.WhenAll(requestTask, responseTask).WithTimeout();

            // Upstream asserts the fields of its checked-in certificate. Ours is generated on
            // each machine, so read the expected values from it.
            using var certificate = X509CertificateLoader.LoadCertificateFromFile(
                Path.Combine(TestContext.CurrentContext.TestDirectory, "testCert.cer")
            );
            var alternativeNames = certificate
                .Extensions.OfType<X509SubjectAlternativeNameExtension>()
                .SelectMany(extension =>
                    extension
                        .EnumerateDnsNames()
                        .Concat(extension.EnumerateIPAddresses().Select(ip => ip.ToString()))
                );

            var securityDetails = responseTask.Result.SecurityDetails;
            Assert.Multiple(() =>
            {
                Assert.That(responseTask.Result.Status, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(
                    securityDetails.Issuer,
                    Is.EqualTo(certificate.GetNameInfo(X509NameType.SimpleName, true))
                );
                Assert.That(
                    TestUtils.CurateProtocol(securityDetails.Protocol),
                    Is.EqualTo(TestUtils.CurateProtocol(requestTask.Result.ToString()))
                );
                Assert.That(
                    securityDetails.SubjectName,
                    Is.EqualTo(certificate.GetNameInfo(X509NameType.SimpleName, false))
                );
                Assert.That(
                    securityDetails.ValidFrom,
                    Is.EqualTo(new DateTimeOffset(certificate.NotBefore).ToUnixTimeSeconds())
                );
                Assert.That(
                    securityDetails.ValidTo,
                    Is.EqualTo(new DateTimeOffset(certificate.NotAfter).ToUnixTimeSeconds())
                );
                Assert.That(
                    securityDetails.SubjectAlternativeNames,
                    Is.EquivalentTo(alternativeNames)
                );
            });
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
