# How to test a Chrome Extension
_Contributors: [Dario Kondratiuk](https://github.com/kblok)_

## Problem

You need to download an use an specific browser version.

## Solution

Thank to [Google for testing](https://developer.chrome.com/docs/automation-and-testing/chrome-for-testing). Now finding and downloading a specific version of Chrome is easy.

You will find the available versions [here](https://googlechromelabs.github.io/chrome-for-testing/known-good-versions.json).
Once you have the version you want, you can download it using the `BrowserFetcher` class.

```cs
<!-- snippet: customversions_example -->
<a id='snippet-customversions_example'></a>
```cs
Console.WriteLine("Downloading browsers");

var browserFetcher = new BrowserFetcher(SupportedBrowser.Chrome);
var chrome118 = await browserFetcher.DownloadAsync("118.0.5993.70");
var chrome119 = await browserFetcher.DownloadAsync("119.0.5997.0");

Console.WriteLine("Navigating");
await using (
    var browser = await Puppeteer.LaunchAsync(
        new() { ExecutablePath = chrome118.GetExecutablePath() }
    )
)
{
    await using var page = await browser.NewPageAsync();
    await page.GoToAsync("https://www.whatismybrowser.com/");

    Console.WriteLine("Generating PDF");
    await page.PdfAsync(Path.Combine(Directory.GetCurrentDirectory(), "118.pdf"));

    Console.WriteLine("Export completed");
}

await using (
    var browser = await Puppeteer.LaunchAsync(
        new() { ExecutablePath = chrome119.GetExecutablePath() }
    )
)
{
    await using var page = await browser.NewPageAsync();
    await page.GoToAsync("https://www.whatismybrowser.com/");

    Console.WriteLine("Generating PDF");
    await page.PdfAsync(Path.Combine(Directory.GetCurrentDirectory(), "119.pdf"));

    Console.WriteLine("Export completed");
}
```
<sup><a href='https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp.Tests/Browsers/Chrome/ChromeDataTests.cs#L49-L86' title='Snippet source file'>snippet source</a> | <a href='#snippet-customversions_example' title='Start of snippet'>anchor</a></sup>
<!-- endSnippet -->
```

## ChromeDriver

`BrowserFetcher` can also download ChromeDriver, for tools that drive Chrome through WebDriver. PuppeteerSharp does not launch it.

```cs
var browserFetcher = new BrowserFetcher(SupportedBrowser.ChromeDriver);
var chromeDriver = await browserFetcher.DownloadAsync(BrowserTag.Stable);

Console.WriteLine(chromeDriver.GetExecutablePath());
```

## Command line tool

If you just need to download a browser without writing code, install the `PuppeteerSharp.Browsers` dotnet tool, the .NET counterpart of `@puppeteer/browsers`:

```bash
dotnet tool install --global PuppeteerSharp.Browsers

# Download the latest Chrome for Testing binary of the Stable channel (Chrome Headless Shell is installed separately: chrome-headless-shell@stable).
puppeteer-browsers install chrome@stable

# Download a specific version.
puppeteer-browsers install chrome@116.0.5793.0

# Other browsers and tags.
puppeteer-browsers install firefox@nightly
puppeteer-browsers install chromedriver@stable

# Use a custom cache directory.
puppeteer-browsers install chrome@stable --path ./browsers

puppeteer-browsers list
puppeteer-browsers uninstall chrome@116.0.5793.0
```
