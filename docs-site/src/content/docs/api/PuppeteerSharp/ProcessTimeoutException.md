---
title: "ProcessTimeoutException"
description: "Exception thrown by Launcher when the browser does not launch within Timeout. This is upstream's TimeoutError for launch."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProcessTimeoutException"
  hidden: true
---

<a id="PuppeteerSharp_ProcessTimeoutException"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
[Serializable]
public class ProcessTimeoutException : ProcessException, ISerializable
```


Exception thrown by [Launcher](/api/PuppeteerSharp/Launcher/) when the browser does not launch within
[Timeout](/api/PuppeteerSharp/LaunchOptions/#PuppeteerSharp_LaunchOptions_Timeout). This is upstream's `TimeoutError` for `launch`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Exception](https://learn.microsoft.com/dotnet/api/system.exception) → [ProcessException](/api/PuppeteerSharp/ProcessException/)

**Implements:** [ISerializable](https://learn.microsoft.com/dotnet/api/system.runtime.serialization.iserializable)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ProcessTimeoutException.cs#L9)

## Constructors

<a id="PuppeteerSharp_ProcessTimeoutException__ctor_"></a>
<a id="PuppeteerSharp_ProcessTimeoutException__ctor"></a>

### ProcessTimeoutException()


```csharp
public ProcessTimeoutException()
```


Initializes a new instance of the [ProcessTimeoutException](./) class.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ProcessTimeoutException.cs#L15)

<a id="PuppeteerSharp_ProcessTimeoutException__ctor_System_String_"></a>

### ProcessTimeoutException(string)


```csharp
public ProcessTimeoutException(string message)
```


Initializes a new instance of the [ProcessTimeoutException](./) class.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Message. |

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ProcessTimeoutException.cs#L21)

<a id="PuppeteerSharp_ProcessTimeoutException__ctor_System_String_System_Exception_"></a>

### ProcessTimeoutException(string, Exception)


```csharp
public ProcessTimeoutException(string message, Exception innerException)
```


Initializes a new instance of the [ProcessTimeoutException](./) class.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Message. |
| `innerException` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) | Inner exception. |

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ProcessTimeoutException.cs#L29)
