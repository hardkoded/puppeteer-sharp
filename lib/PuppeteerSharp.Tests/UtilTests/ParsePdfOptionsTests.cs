using NUnit.Framework;
using PuppeteerSharp.Cdp;
using PuppeteerSharp.Nunit;

namespace PuppeteerSharp.Tests.UtilTests
{
    public class ParsePdfOptionsTests
    {
        [
            Test,
            PuppeteerTest(
                "util.test",
                "util parsePDFOptions",
                "does not send empty header and footer templates (#2027)"
            )
        ]
        public void DoesNotSendEmptyHeaderAndFooterTemplates()
        {
            var parsed = CdpPage.ParsePDFOptions(
                new PdfOptions
                {
                    DisplayHeaderFooter = true,
                    HeaderTemplate = string.Empty,
                    FooterTemplate = string.Empty,
                }
            );

            Assert.That(parsed.HeaderTemplate, Is.Not.EqualTo(string.Empty));
            Assert.That(parsed.FooterTemplate, Is.Not.EqualTo(string.Empty));
        }
    }
}
