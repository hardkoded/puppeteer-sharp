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

        // .NET only: null is how an unset template looks here, upstream uses undefined.
        [Test]
        public void SendsEmptyTemplatesWhenTheyAreNotSet()
        {
            var options = new PdfOptions { DisplayHeaderFooter = true };
            var parsed = CdpPage.ParsePDFOptions(options);

            Assert.That(options.HeaderTemplate, Is.Null);
            Assert.That(options.FooterTemplate, Is.Null);
            Assert.That(parsed.HeaderTemplate, Is.EqualTo(string.Empty));
            Assert.That(parsed.FooterTemplate, Is.EqualTo(string.Empty));
        }
    }
}
