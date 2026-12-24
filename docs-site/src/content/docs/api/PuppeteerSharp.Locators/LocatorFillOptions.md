---
title: "LocatorFillOptions"
description: "Options for locator fill actions."
editUrl: false
prev: false
next: false
sidebar:
  label: "LocatorFillOptions"
  hidden: true
---

<a id="PuppeteerSharp_Locators_LocatorFillOptions"></a>

Namespace: [PuppeteerSharp.Locators](/api/PuppeteerSharp.Locators/)


```csharp
public class LocatorFillOptions : LocatorActionOptions
```


Options for locator fill actions.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [LocatorActionOptions](/api/PuppeteerSharp.Locators/LocatorActionOptions/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Locators/LocatorFillOptions.cs#L6)

## Properties

<a id="PuppeteerSharp_Locators_LocatorFillOptions_TypingThreshold_"></a>
<a id="PuppeteerSharp_Locators_LocatorFillOptions_TypingThreshold"></a>

### TypingThreshold


```csharp
public int TypingThreshold { get; set; }
```


Gets or sets the number of characters to type before switching to a faster fill-out method.
A value shorter than this is typed, any other value is set directly.
The default is `100`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Locators/LocatorFillOptions.cs#L13)
