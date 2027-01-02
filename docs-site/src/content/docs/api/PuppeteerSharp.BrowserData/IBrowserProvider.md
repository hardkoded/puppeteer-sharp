---
title: "IBrowserProvider"
description: "Interface for custom browser provider implementations. Allows users to implement alternative download sources for browsers."
editUrl: false
prev: false
next: false
sidebar:
  label: "IBrowserProvider"
  hidden: true
---

<a id="PuppeteerSharp_BrowserData_IBrowserProvider"></a>

Namespace: [PuppeteerSharp.BrowserData](/api/PuppeteerSharp.BrowserData/)


```csharp
public interface IBrowserProvider
```


Interface for custom browser provider implementations.
Allows users to implement alternative download sources for browsers.

**Derived:** [DefaultProvider](/api/PuppeteerSharp.BrowserData/DefaultProvider/)

Custom providers are NOT officially supported by Puppeteer. By implementing this interface, you accept full
responsibility for:



- Ensuring downloaded binaries are compatible with Puppeteer's expectations.
- Testing that browser launch and other features work with your binaries.
- Maintaining compatibility when Puppeteer or your download source changes.
- Version consistency across platforms if mixing sources.



Puppeteer only tests and guarantees Chrome for Testing binaries.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/IBrowserProvider.cs#L23)

## Methods

<a id="PuppeteerSharp_BrowserData_IBrowserProvider_GetDownloadUrlAsync_"></a>
<a id="PuppeteerSharp_BrowserData_IBrowserProvider_GetDownloadUrlAsync_PuppeteerSharp_BrowserData_DownloadOptions_"></a>

### GetDownloadUrlAsync(DownloadOptions)


```csharp
Task<Uri> GetDownloadUrlAsync(DownloadOptions options)
```


Get the download URL for the requested browser.
The build ID can be either an exact version (e.g. "131.0.6778.109") or an alias (e.g. "latest", "stable").
Custom providers should handle version resolution internally if they support aliases.
The URL is not validated: the download fails later if the URL doesn't exist.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DownloadOptions](/api/PuppeteerSharp.BrowserData/DownloadOptions/) | Download options. The build ID may be an alias or an exact version. |

**Returns:** [Task&lt;Uri&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Download URL, or `null` if the version cannot be resolved.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/IBrowserProvider.cs#L41)

<a id="PuppeteerSharp_BrowserData_IBrowserProvider_GetExecutablePathAsync_"></a>
<a id="PuppeteerSharp_BrowserData_IBrowserProvider_GetExecutablePathAsync_PuppeteerSharp_BrowserData_DownloadOptions_"></a>

### GetExecutablePathAsync(DownloadOptions)


```csharp
Task<string> GetExecutablePathAsync(DownloadOptions options)
```


Get the relative path to the executable within the extracted archive.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DownloadOptions](/api/PuppeteerSharp.BrowserData/DownloadOptions/) | Browser, build ID, and platform. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Relative path to the executable.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/IBrowserProvider.cs#L48)

<a id="PuppeteerSharp_BrowserData_IBrowserProvider_GetName_"></a>
<a id="PuppeteerSharp_BrowserData_IBrowserProvider_GetName"></a>

### GetName()


```csharp
string GetName()
```


Get the name of this provider. Used for error messages and logging purposes.

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The provider name (e.g. "DefaultProvider", "CustomProvider").

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/IBrowserProvider.cs#L54)

<a id="PuppeteerSharp_BrowserData_IBrowserProvider_SupportsAsync_"></a>
<a id="PuppeteerSharp_BrowserData_IBrowserProvider_SupportsAsync_PuppeteerSharp_BrowserData_DownloadOptions_"></a>

### SupportsAsync(DownloadOptions)


```csharp
Task<bool> SupportsAsync(DownloadOptions options)
```


Check if this provider supports the given browser/platform.
Used for filtering before attempting downloads.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DownloadOptions](/api/PuppeteerSharp.BrowserData/DownloadOptions/) | Download options to check. |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — `true` if this provider supports the browser/platform combination.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/IBrowserProvider.cs#L31)
