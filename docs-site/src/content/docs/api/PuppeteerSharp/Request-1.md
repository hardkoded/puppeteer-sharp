---
title: "Request<TResponse>"
description: "Supports all classes in the .NET class hierarchy and provides low-level services to derived classes. This is the ultimate base class of all .NET classes; it..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Request<TResponse>"
  hidden: true
---

<a id="PuppeteerSharp_Request_1"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
public abstract class Request<TResponse> : IRequest where TResponse : IResponse
```


Supports all classes in the .NET class hierarchy and provides low-level services to derived classes. This is the ultimate base class of all .NET classes; it is the root of the type hierarchy.

**Type parameters**

| Name | Description |
| --- | --- |
| `TResponse` |  |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IRequest](/api/PuppeteerSharp/IRequest/)

**Derived:** [BidiHttpRequest](/api/PuppeteerSharp.Bidi/BidiHttpRequest/), [CdpHttpRequest](/api/PuppeteerSharp.Cdp/CdpHttpRequest/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L10)

## Properties

<a id="PuppeteerSharp_Request_1_FailureText_"></a>
<a id="PuppeteerSharp_Request_1_FailureText"></a>

### FailureText


```csharp
public string FailureText { get; }
```


Gets the failure.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The failure.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L26)

<a id="PuppeteerSharp_Request_1_Frame_"></a>
<a id="PuppeteerSharp_Request_1_Frame"></a>

### Frame


```csharp
public IFrame Frame { get; }
```


Gets the frame.

**Value:** [IFrame](/api/PuppeteerSharp/IFrame/) — The frame.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L38)

<a id="PuppeteerSharp_Request_1_HasPostData_"></a>
<a id="PuppeteerSharp_Request_1_HasPostData"></a>

### HasPostData


```csharp
public bool HasPostData { get; }
```


True when the request has POST data. Note that [PostData](/api/PuppeteerSharp/IRequest/#PuppeteerSharp_IRequest_PostData) might still be null when this flag is true
when the data is too long or not readily available in the decoded form.
In that case, use [FetchPostDataAsync()](/api/PuppeteerSharp/IRequest/#PuppeteerSharp_IRequest_FetchPostDataAsync).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L71)

<a id="PuppeteerSharp_Request_1_Headers_"></a>
<a id="PuppeteerSharp_Request_1_Headers"></a>

### Headers


```csharp
public virtual Dictionary<string, string> Headers { get; protected set; }
```


Gets the HTTP headers.

**Value:** [Dictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.dictionary-2) — HTTP headers.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L56)

<a id="PuppeteerSharp_Request_1_Id_"></a>
<a id="PuppeteerSharp_Request_1_Id"></a>

### Id


```csharp
public string Id { get; }
```


Gets the request identifier.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The request identifier.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L20)

<a id="PuppeteerSharp_Request_1_Initiator_"></a>
<a id="PuppeteerSharp_Request_1_Initiator"></a>

### Initiator


```csharp
public Initiator Initiator { get; }
```


Information about the request initiator.

**Value:** [Initiator](/api/PuppeteerSharp/Initiator/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L65)

<a id="PuppeteerSharp_Request_1_InitiatorRequest_"></a>
<a id="PuppeteerSharp_Request_1_InitiatorRequest"></a>

### InitiatorRequest


```csharp
public abstract IRequest InitiatorRequest { get; }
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

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L68)

<a id="PuppeteerSharp_Request_1_InterceptResolutionState_"></a>
<a id="PuppeteerSharp_Request_1_InterceptResolutionState"></a>

### InterceptResolutionState


```csharp
public abstract InterceptResolutionState InterceptResolutionState { get; }
```


Gets the current intercept resolution state.

**Value:** [InterceptResolutionState](/api/PuppeteerSharp/InterceptResolutionState/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L77)

<a id="PuppeteerSharp_Request_1_InterceptionId_"></a>
<a id="PuppeteerSharp_Request_1_InterceptionId"></a>

### InterceptionId


```csharp
public string InterceptionId { get; }
```


Gets the interception identifier.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The interception identifier.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L23)

<a id="PuppeteerSharp_Request_1_IsInterceptResolutionHandled_"></a>
<a id="PuppeteerSharp_Request_1_IsInterceptResolutionHandled"></a>

### IsInterceptResolutionHandled


```csharp
public abstract bool IsInterceptResolutionHandled { get; protected set; }
```


Gets whether the intercept resolution has already been handled.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L74)

<a id="PuppeteerSharp_Request_1_IsNavigationRequest_"></a>
<a id="PuppeteerSharp_Request_1_IsNavigationRequest"></a>

### IsNavigationRequest


```csharp
public bool IsNavigationRequest { get; }
```


Gets whether this request is driving frame's navigation.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L47)

<a id="PuppeteerSharp_Request_1_Method_"></a>
<a id="PuppeteerSharp_Request_1_Method"></a>

### Method


```csharp
public HttpMethod Method { get; }
```


Gets the HTTP method.

**Value:** [HttpMethod](https://learn.microsoft.com/dotnet/api/system.net.http.httpmethod) — HTTP method.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L50)

<a id="PuppeteerSharp_Request_1_Page_"></a>
<a id="PuppeteerSharp_Request_1_Page"></a>

### Page


```csharp
public IPage Page { get; }
```


Gets the page that initiated the request, or null if navigating to error pages or the request is coming from a worker.

**Value:** [IPage](/api/PuppeteerSharp/IPage/) — The page.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L41)

<a id="PuppeteerSharp_Request_1_PendingResolutionState_"></a>
<a id="PuppeteerSharp_Request_1_PendingResolutionState"></a>

### PendingResolutionState


```csharp
protected InterceptResolutionState PendingResolutionState { get; }
```


Gets the resolution state built from the calls made with a priority.

**Value:** [InterceptResolutionState](/api/PuppeteerSharp/InterceptResolutionState/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L94)

<a id="PuppeteerSharp_Request_1_PostData_"></a>
<a id="PuppeteerSharp_Request_1_PostData"></a>

### PostData


```csharp
public string PostData { get; }
```


Gets the post data.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The post data.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L53)

<a id="PuppeteerSharp_Request_1_RedirectChain_"></a>
<a id="PuppeteerSharp_Request_1_RedirectChain"></a>

### RedirectChain


```csharp
public IRequest[] RedirectChain { get; }
```


A redirectChain is a chain of requests initiated to fetch a resource.
If there are no redirects and the request was successful, the chain will be empty.
If a server responds with at least a single redirect, then the chain will contain all the requests that were redirected.
redirectChain is shared between all the requests of the same chain.

**Value:** `IRequest[]` — The redirect chain.

**Example**

For example, if the website http://example.com has a single redirect to https://example.com, then the chain will contain one request:


```csharp
var response = await page.GoToAsync("http://example.com");
var chain = response.Request.RedirectChain;
Console.WriteLine(chain.Length); // 1
Console.WriteLine(chain[0].Url); // 'http://example.com'
```


If the website https://google.com has no redirects, then the chain will be empty:


```csharp
var response = await page.GoToAsync("https://google.com");
var chain = response.Request.RedirectChain;
Console.WriteLine(chain.Length); // 0
```

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L62)

<a id="PuppeteerSharp_Request_1_ResourceType_"></a>
<a id="PuppeteerSharp_Request_1_ResourceType"></a>

### ResourceType


```csharp
public ResourceType ResourceType { get; }
```


Gets the type of the resource.

**Value:** [ResourceType](/api/PuppeteerSharp/ResourceType/) — The type of the resource.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L35)

<a id="PuppeteerSharp_Request_1_Response_"></a>
<a id="PuppeteerSharp_Request_1_Response"></a>

### Response


```csharp
public virtual TResponse Response { get; }
```


**Value:** `TResponse`

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L29)

<a id="PuppeteerSharp_Request_1_Url_"></a>
<a id="PuppeteerSharp_Request_1_Url"></a>

### Url


```csharp
public string Url { get; }
```


Gets the URL.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The URL.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L59)

<a id="PuppeteerSharp_Request_1_Worker_"></a>
<a id="PuppeteerSharp_Request_1_Worker"></a>

### Worker


```csharp
public virtual WebWorker Worker { get; }
```


Gets the worker that initiated the request, or null if the request was not initiated by a worker.

**Value:** [WebWorker](/api/PuppeteerSharp/WebWorker/) — The worker.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L44)

## Methods

<a id="PuppeteerSharp_Request_1_AbortAsync_"></a>
<a id="PuppeteerSharp_Request_1_AbortAsync_PuppeteerSharp_RequestAbortErrorCode_System_Nullable_System_Int32__"></a>

### AbortAsync(RequestAbortErrorCode, int?)


```csharp
public Task AbortAsync(RequestAbortErrorCode errorCode = RequestAbortErrorCode.Failed, int? priority = null)
```


Aborts request. To use this, request interception should be enabled with [SetRequestInterceptionAsync(bool)](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_SetRequestInterceptionAsync_System_Boolean_).
Exception is immediately thrown if the request interception is not enabled.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `errorCode` | [RequestAbortErrorCode](/api/PuppeteerSharp/RequestAbortErrorCode/) | Optional error code. Defaults to [Failed](/api/PuppeteerSharp/RequestAbortErrorCode/#PuppeteerSharp_RequestAbortErrorCode_Failed). |
| `priority` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | Optional intercept abort priority. If provided, intercept will be resolved using cooperative handling rules. Otherwise, intercept will be resolved immediately. IMPORTANT: If you set the priority, you will need to attach Request listener using `IPage.AddRequestInterceptor()` instead of [Request](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_Request). |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — Task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L196)

<a id="PuppeteerSharp_Request_1_CanBeIntercepted_"></a>
<a id="PuppeteerSharp_Request_1_CanBeIntercepted"></a>

### CanBeIntercepted()


```csharp
protected abstract bool CanBeIntercepted()
```


Determines whether this request can be intercepted.

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean) — `true` if the request can be intercepted; otherwise, `false`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L304)

<a id="PuppeteerSharp_Request_1_ClaimInterceptionPayload_"></a>
<a id="PuppeteerSharp_Request_1_ClaimInterceptionPayload_PuppeteerSharp_InterceptResolutionAction_System_Int32_"></a>

### ClaimInterceptionPayload(InterceptResolutionAction, int)


```csharp
protected bool ClaimInterceptionPayload(InterceptResolutionAction action, int priority)
```


In Cooperative Intercept Mode, an action takes its payload (the overrides of Continue,
the response of Respond or the error reason of Abort) from the call with the highest priority,
or from the latest of the calls that share that priority.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `action` | [InterceptResolutionAction](/api/PuppeteerSharp/InterceptResolutionAction/) | The action whose payload is being provided. |
| `priority` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The priority of the call. |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean) — `false` if a call with a higher priority has already provided the payload of the action.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L314)

<a id="PuppeteerSharp_Request_1_ContentAsync_"></a>
<a id="PuppeteerSharp_Request_1_ContentAsync"></a>

### ContentAsync()


```csharp
public abstract Task<byte[]> ContentAsync()
```


Fetches the unmodified POST data bytes for the request from the browser.

**Returns:** [Task&lt;byte\[\]&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Task which resolves to the request's raw POST data, or `null` when there is none or fetching it fails.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L235)

<a id="PuppeteerSharp_Request_1_ContinueAsync_"></a>
<a id="PuppeteerSharp_Request_1_ContinueAsync_PuppeteerSharp_Payload_System_Nullable_System_Int32__"></a>

### ContinueAsync(Payload, int?)


```csharp
public Task ContinueAsync(Payload payloadOverrides = null, int? priority = null)
```


Continues request with optional request overrides. To use this, request interception should be enabled with [SetRequestInterceptionAsync(bool)](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_SetRequestInterceptionAsync_System_Boolean_). Exception is immediately thrown if the request interception is not enabled.
If the URL is set it won't perform a redirect. The request will be silently forwarded to the new url. For example, the address bar will show the original url.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `payloadOverrides` | [Payload](/api/PuppeteerSharp/Payload/) | Optional request overwrites. |
| `priority` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | Optional intercept abort priority. If provided, intercept will be resolved using cooperative handling rules. Otherwise, intercept will be resolved immediately. IMPORTANT: If you set the priority, you will need to attach Request listener using `IPage.AddRequestInterceptor()` instead of [Request](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_Request). |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — Task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L98)

<a id="PuppeteerSharp_Request_1_FetchPostDataAsync_"></a>
<a id="PuppeteerSharp_Request_1_FetchPostDataAsync"></a>

### FetchPostDataAsync()


```csharp
public abstract Task<string> FetchPostDataAsync()
```


Fetches the POST data for the request from the browser.

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Task which resolves to the request's POST data.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L232)

<a id="PuppeteerSharp_Request_1_RespondAsync_"></a>
<a id="PuppeteerSharp_Request_1_RespondAsync_PuppeteerSharp_ResponseData_System_Nullable_System_Int32__"></a>

### RespondAsync(ResponseData, int?)


```csharp
public Task RespondAsync(ResponseData response, int? priority = null)
```


Fulfills request with given response. To use this, request interception should be enabled with [SetRequestInterceptionAsync(bool)](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_SetRequestInterceptionAsync_System_Boolean_). Exception is thrown if request interception is not enabled.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `response` | [ResponseData](/api/PuppeteerSharp/ResponseData/) | Response that will fulfill this request. |
| `priority` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) | Optional intercept abort priority. If provided, intercept will be resolved using cooperative handling rules. Otherwise, intercept will be resolved immediately. IMPORTANT: If you set the priority, you will need to attach Request listener using `IPage.AddRequestInterceptor()` instead of [Request](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_Request). |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — Task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L147)

<a id="PuppeteerSharp_Request_1_VerifyInterception_"></a>
<a id="PuppeteerSharp_Request_1_VerifyInterception"></a>

### VerifyInterception()


```csharp
protected abstract void VerifyInterception()
```


Verifies that request interception is enabled and the request has not been handled yet.

**Exceptions**

| Type | Condition |
| --- | --- |
| [PuppeteerException](/api/PuppeteerSharp/PuppeteerException/) | Thrown when interception is not enabled or request is already handled. |

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Request.cs#L298)
