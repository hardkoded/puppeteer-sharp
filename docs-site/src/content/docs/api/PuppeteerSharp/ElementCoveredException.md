---
title: "ElementCoveredException"
description: "Exception thrown when ClickAsync(ClickOptions) finds that another element covers the click point, even after the element has been scrolled to the center of t..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElementCoveredException"
  hidden: true
---

<a id="PuppeteerSharp_ElementCoveredException"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
[Serializable]
public class ElementCoveredException : PuppeteerException, ISerializable
```


Exception thrown when [ClickAsync(ClickOptions)](/api/PuppeteerSharp/IElementHandle/#PuppeteerSharp_IElementHandle_ClickAsync_PuppeteerSharp_Input_ClickOptions_) finds that
another element covers the click point, even after the element has been scrolled to the
center of the viewport.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Exception](https://learn.microsoft.com/dotnet/api/system.exception) → [PuppeteerException](/api/PuppeteerSharp/PuppeteerException/)

**Implements:** [ISerializable](https://learn.microsoft.com/dotnet/api/system.runtime.serialization.iserializable)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ElementCoveredException.cs#L10)

## Constructors

<a id="PuppeteerSharp_ElementCoveredException__ctor_"></a>
<a id="PuppeteerSharp_ElementCoveredException__ctor"></a>

### ElementCoveredException()


```csharp
public ElementCoveredException()
```


Initializes a new instance of the [ElementCoveredException](./) class.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ElementCoveredException.cs#L16)

<a id="PuppeteerSharp_ElementCoveredException__ctor_System_String_"></a>

### ElementCoveredException(string)


```csharp
public ElementCoveredException(string message)
```


Initializes a new instance of the [ElementCoveredException](./) class.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Message. |

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ElementCoveredException.cs#L22)

<a id="PuppeteerSharp_ElementCoveredException__ctor_System_String_System_Exception_"></a>

### ElementCoveredException(string, Exception)


```csharp
public ElementCoveredException(string message, Exception innerException)
```


Initializes a new instance of the [ElementCoveredException](./) class.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Message. |
| `innerException` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) | Inner exception. |

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ElementCoveredException.cs#L30)
