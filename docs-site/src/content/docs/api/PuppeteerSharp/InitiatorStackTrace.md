---
title: "InitiatorStackTrace"
description: "Stack trace information for the Initiator."
editUrl: false
prev: false
next: false
sidebar:
  label: "InitiatorStackTrace"
  hidden: true
---

<a id="PuppeteerSharp_InitiatorStackTrace"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
public class InitiatorStackTrace
```


Stack trace information for the [Initiator](/api/PuppeteerSharp/Initiator/).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/InitiatorStackTrace.cs#L28)

## Properties

<a id="PuppeteerSharp_InitiatorStackTrace_CallFrames_"></a>
<a id="PuppeteerSharp_InitiatorStackTrace_CallFrames"></a>

### CallFrames


```csharp
public CallFrame[] CallFrames { get; set; }
```


Gets or sets the call frames in the stack trace.

**Value:** `CallFrame[]`

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/InitiatorStackTrace.cs#L33)

<a id="PuppeteerSharp_InitiatorStackTrace_Parent_"></a>
<a id="PuppeteerSharp_InitiatorStackTrace_Parent"></a>

### Parent


```csharp
public InitiatorStackTrace Parent { get; set; }
```


Gets or sets the asynchronous JavaScript stack trace that preceded this stack, if available.

**Value:** [InitiatorStackTrace](./)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/InitiatorStackTrace.cs#L38)
