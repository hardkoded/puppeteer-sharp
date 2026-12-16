---
title: "LoadTargetOptions"
description: "Options for LoadAsync(LoadTargetOptions). This API is experimental."
editUrl: false
prev: false
next: false
sidebar:
  label: "LoadTargetOptions"
  hidden: true
---

<a id="PuppeteerSharp_LoadTargetOptions"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
public class LoadTargetOptions
```


Options for [LoadAsync(LoadTargetOptions)](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_LoadAsync_PuppeteerSharp_LoadTargetOptions_). This API is experimental.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/LoadTargetOptions.cs#L8)

## Properties

<a id="PuppeteerSharp_LoadTargetOptions_CancellationToken_"></a>
<a id="PuppeteerSharp_LoadTargetOptions_CancellationToken"></a>

### CancellationToken


```csharp
public CancellationToken CancellationToken { get; set; }
```


Gets or sets a [CancellationToken](#PuppeteerSharp_LoadTargetOptions_CancellationToken) that allows you to cancel the wait for the tab's primary child target.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/LoadTargetOptions.cs#L18)

<a id="PuppeteerSharp_LoadTargetOptions_Timeout_"></a>
<a id="PuppeteerSharp_LoadTargetOptions_Timeout"></a>

### Timeout


```csharp
public int? Timeout { get; set; }
```


Gets or sets the maximum time in milliseconds to wait for the tab's primary child target. It does not cover the page initialization that follows. Defaults to 30 seconds. Pass `0` to disable the timeout.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/LoadTargetOptions.cs#L13)
