using System.Text.Json.Serialization;
using PuppeteerSharp.Helpers.Json;
using PuppeteerSharp.Media;

namespace PuppeteerSharp
{
    /// <summary>
    /// Options to be used in <see cref="IPage.PdfAsync(string, PdfOptions)"/>, <see cref="IPage.PdfStreamAsync(PdfOptions)"/> and <see cref="IPage.PdfDataAsync(PdfOptions)"/>.
    /// </summary>
    public record PdfOptions
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="PuppeteerSharp.PdfOptions"/> class.
        /// </summary>
        public PdfOptions() { }

        /// <summary>
        /// Scale of the webpage rendering. Defaults to <c>1</c>. Scale amount must be between 0.1 and 2.
        /// </summary>
        public decimal Scale { get; set; } = 1;

        /// <summary>
        /// Display header and footer. Defaults to <c>false</c>.
        /// </summary>
        public bool DisplayHeaderFooter { get; set; }

        /// <summary>
        /// HTML template for the print header. Should be valid HTML markup with following classes used to inject printing values into them:
        ///   <c>date</c> - formatted print date
        ///   <c>title</c> - document title
        ///   <c>url</c> - document location
        ///   <c>pageNumber</c> - current page number
        ///   <c>totalPages</c> - total pages in the document.
        /// </summary>
        /// <remarks>
        /// Defaults to <c>null</c>, which uses the browser's default header. Set it to an empty string to leave the header blank.
        /// </remarks>
        public string HeaderTemplate { get; set; }

        /// <summary>
        /// HTML template for the print footer. Should be valid HTML markup with following classes used to inject printing values into them:
        ///   <c>date</c> - formatted print date
        ///   <c>title</c> - document title
        ///   <c>url</c> - document location
        ///   <c>pageNumber</c> - current page number
        ///   <c>totalPages</c> - total pages in the document.
        /// </summary>
        /// <remarks>
        /// Defaults to <c>null</c>, which uses the browser's default footer. Set it to an empty string to leave the footer blank.
        /// </remarks>
        public string FooterTemplate { get; set; }

        /// <summary>
        /// Print background graphics. Defaults to <c>false</c>.
        /// </summary>
        public bool PrintBackground { get; set; }

        /// <summary>
        /// Paper orientation.. Defaults to <c>false</c>.
        /// </summary>
        public bool Landscape { get; set; }

        /// <summary>
        /// Paper ranges to print, e.g., <c>1-5, 8, 11-13</c>. Defaults to the empty string, which means print all pages.
        /// </summary>
        public string PageRanges { get; set; } = string.Empty;

        /// <summary>
        /// Paper format. If set, takes priority over <see cref="Width"/> and <see cref="Height"/>.
        /// </summary>
        public PaperFormat Format { get; set; }

        /// <summary>
        /// Paper width, accepts values labeled with units.
        /// </summary>
        [JsonConverter(typeof(PrimitiveTypeConverter))]
        public object Width { get; set; }

        /// <summary>
        /// Paper height, accepts values labeled with units.
        /// </summary>
        [JsonConverter(typeof(PrimitiveTypeConverter))]
        public object Height { get; set; }

        /// <summary>
        /// Paper margins, defaults to none.
        /// </summary>
        public MarginOptions MarginOptions { get; set; } = new();

        /// <summary>
        /// Give any CSS <c>@page</c> size declared in the page priority over what is declared in <c>width</c> and <c>height</c> or <c>format</c> options.
        /// Defaults to <c>false</c>, which will scale the content to fit the paper size.
        /// </summary>
        public bool PreferCSSPageSize { get; set; }

        /// <summary>
        /// Hides default white background and allows generating pdfs with transparency.
        /// </summary>
        public bool OmitBackground { get; set; }

        /// <summary>
        /// Generate tagged (accessible) PDF.
        /// </summary>
        public bool Tagged { get; set; } = true;

        /// <summary>
        /// Generate document outline.
        /// </summary>
        /// <remarks>
        /// If this is enabled the PDF will also be tagged (accessible)
        /// Currently only works in old Headless (headless = true).
        /// </remarks>
        public bool Outline { get; set; } = false;

        /// <summary>
        /// If <c>true</c>, waits for <c>document.fonts.ready</c> to resolve. This might require
        /// activating the page using <see cref="IPage.BringToFrontAsync"/> if the page is in the
        /// background.
        /// </summary>
        /// <remarks>Defaults to <c>true</c>.</remarks>
        public bool WaitForFonts { get; set; } = true;

        /// <summary>
        /// Timeout in milliseconds. Pass <c>0</c> to disable timeout.
        /// </summary>
        /// <remarks>
        /// The default value can be changed by using the <see cref="IPage.DefaultTimeout"/> property.
        /// </remarks>
        [JsonIgnore]
        public int? Timeout { get; set; }
    }
}
