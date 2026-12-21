---
title: "CdpHttpRequest"
description: "Supports all classes in the .NET class hierarchy and provides low-level services to derived classes. This is the ultimate base class of all .NET classes; it..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CdpHttpRequest"
  hidden: true
---

<a id="PuppeteerSharp_Cdp_CdpHttpRequest"></a>

Namespace: [PuppeteerSharp.Cdp](/api/PuppeteerSharp.Cdp/)


```csharp
public class CdpHttpRequest : Request<CdpHttpResponse>, IRequest
```


Supports all classes in the .NET class hierarchy and provides low-level services to derived classes. This is the ultimate base class of all .NET classes; it is the root of the type hierarchy.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → `Request<CdpHttpResponse>`

**Implements:** [IRequest](/api/PuppeteerSharp/IRequest/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L17)

## Properties

<a id="PuppeteerSharp_Cdp_CdpHttpRequest_InitiatorRequest_"></a>
<a id="PuppeteerSharp_Cdp_CdpHttpRequest_InitiatorRequest"></a>

### InitiatorRequest


```csharp
public override IRequest InitiatorRequest { get; }
```


The earlier request that loaded the resource which started this request.

**Value:** [IRequest](/api/PuppeteerSharp/IRequest/) — The initiator request, or `null`.

The resource is the one named by the [Initiator](/api/PuppeteerSharp/IRequest/#PuppeteerSharp_IRequest_Initiator): the script on top of the initiator stack for script initiated requests,
the document or stylesheet for parser initiated requests. It is matched to a request by URL, the same way the Initiator tab of the
Chrome DevTools Network panel does, taking the first document, script or stylesheet request for that URL in the current document of
the request's frame, then in the current documents of its parent frames, then in the current documents of the other frames of the page.
The initiator can be in another frame, for example when a script creates an iframe, calls `fetch` of a child frame or navigates `top`.




Returns `null` when the initiator has no URL, or when no request for it is known, for example for an inline script in a document that
was loaded before PuppeteerSharp attached. Requests made by workers have no initiator request.




To keep memory bounded, when a frame navigates away from a document or is detached, the request for that document no longer links to its
initiator, and [InitiatorRequest](/api/PuppeteerSharp/IRequest/#PuppeteerSharp_IRequest_InitiatorRequest) returns `null` for it from then on. The requests made by the document keep their links.




The initiator request is always an earlier request, so following [InitiatorRequest](/api/PuppeteerSharp/IRequest/#PuppeteerSharp_IRequest_InitiatorRequest) repeatedly ends.

**Example**

If a page loads `a.js`, `a.js` adds `b.js` and `b.js` calls `fetch('/api')`:


```csharp
page.Request += (_, e) =>
{
    if (e.Request.Url.EndsWith("/api"))
    {
        var chain = new List<string>();
        for (var initiator = e.Request.InitiatorRequest; initiator != null; initiator = initiator.InitiatorRequest)
        {
            chain.Add(initiator.Url);
        }
        // ["https://example.com/b.js", "https://example.com/a.js", "https://example.com/"]
    }
};
```

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L79)

<a id="PuppeteerSharp_Cdp_CdpHttpRequest_InterceptResolutionState_"></a>
<a id="PuppeteerSharp_Cdp_CdpHttpRequest_InterceptResolutionState"></a>

### InterceptResolutionState


```csharp
public override InterceptResolutionState InterceptResolutionState { get; }
```


Gets the current intercept resolution state.

**Value:** [InterceptResolutionState](/api/PuppeteerSharp/InterceptResolutionState/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L82)

<a id="PuppeteerSharp_Cdp_CdpHttpRequest_IsInterceptResolutionHandled_"></a>
<a id="PuppeteerSharp_Cdp_CdpHttpRequest_IsInterceptResolutionHandled"></a>

### IsInterceptResolutionHandled


```csharp
public override bool IsInterceptResolutionHandled { get; protected set; }
```


Gets whether the intercept resolution has already been handled.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L98)

<a id="PuppeteerSharp_Cdp_CdpHttpRequest_Response_"></a>
<a id="PuppeteerSharp_Cdp_CdpHttpRequest_Response"></a>

### Response


```csharp
public override CdpHttpResponse Response { get; }
```


**Value:** [CdpHttpResponse](/api/PuppeteerSharp.Cdp/CdpHttpResponse/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L76)

## Methods

<a id="PuppeteerSharp_Cdp_CdpHttpRequest_CanBeIntercepted_"></a>
<a id="PuppeteerSharp_Cdp_CdpHttpRequest_CanBeIntercepted"></a>

### CanBeIntercepted()


```csharp
protected override bool CanBeIntercepted()
```


Determines whether this request can be intercepted.

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean) — `true` if the request can be intercepted; otherwise, `false`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L334)

<a id="PuppeteerSharp_Cdp_CdpHttpRequest_ContentAsync_"></a>
<a id="PuppeteerSharp_Cdp_CdpHttpRequest_ContentAsync"></a>

### ContentAsync()


```csharp
public override Task<byte[]> ContentAsync()
```


Fetches the unmodified POST data bytes for the request from the browser.

**Returns:** [Task&lt;byte\[\]&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Task which resolves to the request's raw POST data, or `null` when there is none or fetching it fails.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L122)

<a id="PuppeteerSharp_Cdp_CdpHttpRequest_FetchPostDataAsync_"></a>
<a id="PuppeteerSharp_Cdp_CdpHttpRequest_FetchPostDataAsync"></a>

### FetchPostDataAsync()


```csharp
public override Task<string> FetchPostDataAsync()
```


Fetches the POST data for the request from the browser.

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Task which resolves to the request's POST data.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L115)

<a id="PuppeteerSharp_Cdp_CdpHttpRequest_VerifyInterception_"></a>
<a id="PuppeteerSharp_Cdp_CdpHttpRequest_VerifyInterception"></a>

### VerifyInterception()


```csharp
protected override void VerifyInterception()
```


Verifies that request interception is enabled and the request has not been handled yet.

**Exceptions**

| Type | Condition |
| --- | --- |
| [PuppeteerException](/api/PuppeteerSharp/PuppeteerException/) | Thrown when interception is not enabled or request is already handled. |

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpHttpRequest.cs#L320)
