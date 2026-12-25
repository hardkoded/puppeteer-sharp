namespace PuppeteerSharp.QueryHandlers
{
    internal class XPathQueryHandler : QueryHandler
    {
        internal XPathQueryHandler()
        {
            QuerySelector =
                @"(element, selector, {xpathQuerySelectorAll}) => {
                for (const result of xpathQuerySelectorAll(element, selector, 1)) {
                    return result;
                }
                return null;
            }";

            QuerySelectorAll =
                @"(element, selector, {xpathQuerySelectorAll}) => {
                return xpathQuerySelectorAll(element, selector);
            }";
        }
    }
}
