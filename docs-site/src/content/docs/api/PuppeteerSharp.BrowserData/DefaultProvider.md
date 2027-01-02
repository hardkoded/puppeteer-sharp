---
title: "DefaultProvider"
description: "Default provider implementation that uses default sources. This is the standard provider used by Puppeteer."
editUrl: false
prev: false
next: false
sidebar:
  label: "DefaultProvider"
  hidden: true
---

<a id="PuppeteerSharp_BrowserData_DefaultProvider"></a>

Namespace: [PuppeteerSharp.BrowserData](/api/PuppeteerSharp.BrowserData/)


```csharp
public sealed class DefaultProvider : IBrowserProvider
```


Default provider implementation that uses default sources.
This is the standard provider used by Puppeteer.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IBrowserProvider](/api/PuppeteerSharp.BrowserData/IBrowserProvider/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/DefaultProvider.cs#L10)

## Constructors

<a id="PuppeteerSharp_BrowserData_DefaultProvider__ctor_"></a>
<a id="PuppeteerSharp_BrowserData_DefaultProvider__ctor_System_String_"></a>

### DefaultProvider(string)


```csharp
public DefaultProvider(string baseUrl = null)
```


Initializes a new instance of the [DefaultProvider](./) class.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `baseUrl` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Download host. Uses the default host of each browser when `null`. |

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/DefaultProvider.cs#L18)

## Methods

<a id="PuppeteerSharp_BrowserData_DefaultProvider_GetDownloadUrlAsync_"></a>
<a id="PuppeteerSharp_BrowserData_DefaultProvider_GetDownloadUrlAsync_PuppeteerSharp_BrowserData_DownloadOptions_"></a>

### GetDownloadUrlAsync(DownloadOptions)


```csharp
public Task<Uri> GetDownloadUrlAsync(DownloadOptions options)
```


Gets the download URL of the default source. The build ID is used as it is, so it must be an exact build ID:
aliases such as "stable" are not resolved.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DownloadOptions](/api/PuppeteerSharp.BrowserData/DownloadOptions/) | Download options. |

**Returns:** [Task&lt;Uri&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Download URL.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/DefaultProvider.cs#L29)

<a id="PuppeteerSharp_BrowserData_DefaultProvider_GetExecutablePathAsync_"></a>
<a id="PuppeteerSharp_BrowserData_DefaultProvider_GetExecutablePathAsync_PuppeteerSharp_BrowserData_DownloadOptions_"></a>

### GetExecutablePathAsync(DownloadOptions)


```csharp
public Task<string> GetExecutablePathAsync(DownloadOptions options)
```


Get the relative path to the executable within the extracted archive.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DownloadOptions](/api/PuppeteerSharp.BrowserData/DownloadOptions/) | Browser, build ID, and platform. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Relative path to the executable.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/DefaultProvider.cs#L65)

<a id="PuppeteerSharp_BrowserData_DefaultProvider_GetName_"></a>
<a id="PuppeteerSharp_BrowserData_DefaultProvider_GetName"></a>

### GetName()


```csharp
public string GetName()
```


Get the name of this provider. Used for error messages and logging purposes.

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The provider name (e.g. "DefaultProvider", "CustomProvider").

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/DefaultProvider.cs#L78)

<a id="PuppeteerSharp_BrowserData_DefaultProvider_SupportsAsync_"></a>
<a id="PuppeteerSharp_BrowserData_DefaultProvider_SupportsAsync_PuppeteerSharp_BrowserData_DownloadOptions_"></a>

### SupportsAsync(DownloadOptions)


```csharp
public Task<bool> SupportsAsync(DownloadOptions options)
```


Check if this provider supports the given browser/platform.
Used for filtering before attempting downloads.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DownloadOptions](/api/PuppeteerSharp.BrowserData/DownloadOptions/) | Download options to check. |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — `true` if this provider supports the browser/platform combination.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserData/DefaultProvider.cs#L21)
