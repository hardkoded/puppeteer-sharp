---
title: "BrowserProvider"
description: "Utilities for IBrowserProvider implementations."
editUrl: false
prev: false
next: false
sidebar:
  label: "BrowserProvider"
  hidden: true
---

<a id="PuppeteerSharp_BrowserData_BrowserProvider"></a>

Namespace: [PuppeteerSharp.BrowserData](/api/PuppeteerSharp.BrowserData/)


```csharp
public static class BrowserProvider
```


Utilities for [IBrowserProvider](/api/PuppeteerSharp.BrowserData/IBrowserProvider/) implementations.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/BrowserProvider.cs#L8)

## Methods

<a id="PuppeteerSharp_BrowserData_BrowserProvider_BuildArchiveFilename_"></a>
<a id="PuppeteerSharp_BrowserData_BrowserProvider_BuildArchiveFilename_PuppeteerSharp_SupportedBrowser_PuppeteerSharp_Platform_System_String_System_String_"></a>

### BuildArchiveFilename(SupportedBrowser, Platform, string, string)


```csharp
public static string BuildArchiveFilename(SupportedBrowser browser, Platform platform, string buildId, string extension = "zip")
```


Utility function to build a standard archive filename, e.g. `chrome-linux_arm-131.0.6778.109.zip`.
The browser and platform names are the ones Puppeteer uses.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `browser` | [SupportedBrowser](/api/PuppeteerSharp/SupportedBrowser/) | Browser. |
| `platform` | [Platform](/api/PuppeteerSharp/Platform/) | Platform. |
| `buildId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Build ID. |
| `extension` | [string](https://learn.microsoft.com/dotnet/api/system.string) | File extension. |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The archive filename.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/BrowserProvider.cs#L19)
