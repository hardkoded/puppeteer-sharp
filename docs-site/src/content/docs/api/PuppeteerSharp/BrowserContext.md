---
title: "BrowserContext"
description: "Supports all classes in the .NET class hierarchy and provides low-level services to derived classes. This is the ultimate base class of all .NET classes; it..."
editUrl: false
prev: false
next: false
sidebar:
  label: "BrowserContext"
  hidden: true
---

<a id="PuppeteerSharp_BrowserContext"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
public abstract class BrowserContext : IBrowserContext, IDisposable, IAsyncDisposable
```


Supports all classes in the .NET class hierarchy and provides low-level services to derived classes. This is the ultimate base class of all .NET classes; it is the root of the type hierarchy.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IBrowserContext](/api/PuppeteerSharp/IBrowserContext/), [IDisposable](https://learn.microsoft.com/dotnet/api/system.idisposable), [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

**Derived:** [BidiBrowserContext](/api/PuppeteerSharp.Bidi/BidiBrowserContext/), [CdpBrowserContext](/api/PuppeteerSharp.Cdp/CdpBrowserContext/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L9)

## Properties

<a id="PuppeteerSharp_BrowserContext_Browser_"></a>
<a id="PuppeteerSharp_BrowserContext_Browser"></a>

### Browser


```csharp
public Browser Browser { get; protected init; }
```


**Value:** [Browser](/api/PuppeteerSharp/Browser/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L45)

<a id="PuppeteerSharp_BrowserContext_Id_"></a>
<a id="PuppeteerSharp_BrowserContext_Id"></a>

### Id


```csharp
public string Id { get; protected init; }
```


Browser Context Id.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L39)

<a id="PuppeteerSharp_BrowserContext_IsClosed_"></a>
<a id="PuppeteerSharp_BrowserContext_IsClosed"></a>

### IsClosed


```csharp
public bool IsClosed { get; }
```


Whether this [IBrowserContext](/api/PuppeteerSharp/IBrowserContext/) is closed.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L42)

## Events

<a id="PuppeteerSharp_BrowserContext_Console"></a>

### Console


```csharp
public event EventHandler<ConsoleEventArgs> Console
```


Raised when JavaScript within any page or worker in the browser context calls one of the console API methods, e.g. `console.log` or `console.dir`.
Only messages from pages and workers that PuppeteerSharp has attached to are delivered, e.g. via `PageAsync()` or `PagesAsync()`. `Targets()` only lists targets and does not attach to them.
Service and shared workers are not attached automatically: their messages are only delivered after `WorkerAsync()` has been called for their target.
With WebDriver BiDi, service and shared worker console messages are not reported.

**Value:** [EventHandler&lt;ConsoleEventArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L12)

<a id="PuppeteerSharp_BrowserContext_Request"></a>

### Request


```csharp
public event EventHandler<RequestEventArgs> Request
```


Raised when any page in the browser context issues a request. Contains an [IRequest](/api/PuppeteerSharp/IRequest/) instance.
Use [IPage](/api/PuppeteerSharp/IPage/) or [IFrame](/api/PuppeteerSharp/IFrame/) from the request to identify the originating context.
Events are only delivered for pages that have an [IPage](/api/PuppeteerSharp/IPage/) instance, for example one created via [PagesAsync(bool)](/api/PuppeteerSharp/IBrowserContext/#PuppeteerSharp_IBrowserContext_PagesAsync_System_Boolean_).
These listeners only observe requests. Do not call `Continue`, `Abort` or `Respond` from them. To intercept requests, use [SetRequestInterceptionAsync(bool)](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_SetRequestInterceptionAsync_System_Boolean_) with an [Request](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_Request) listener.

**Value:** [EventHandler&lt;RequestEventArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L36)

<a id="PuppeteerSharp_BrowserContext_RequestFailed"></a>

### RequestFailed


```csharp
public event EventHandler<RequestEventArgs> RequestFailed
```


Raised when a request issued by any page in the browser context fails, for example by timing out.
HTTP error responses, such as 404 or 503, complete with [RequestFinished](/api/PuppeteerSharp/IBrowserContext/#PuppeteerSharp_IBrowserContext_RequestFinished) instead.

**Value:** [EventHandler&lt;RequestEventArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L30)

<a id="PuppeteerSharp_BrowserContext_RequestFinished"></a>

### RequestFinished


```csharp
public event EventHandler<RequestEventArgs> RequestFinished
```


Raised when a request issued by any page in the browser context finishes successfully.

**Value:** [EventHandler&lt;RequestEventArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L33)

<a id="PuppeteerSharp_BrowserContext_RequestServedFromCache"></a>

### RequestServedFromCache


```csharp
public event EventHandler<RequestEventArgs> RequestServedFromCache
```


Raised when a request issued by any page in the browser context is served from the memory cache.

**Value:** [EventHandler&lt;RequestEventArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L24)

<a id="PuppeteerSharp_BrowserContext_Response"></a>

### Response


```csharp
public event EventHandler<ResponseCreatedEventArgs> Response
```


Raised when a response is received for a request issued by any page in the browser context.
Use [Request](/api/PuppeteerSharp/IResponse/#PuppeteerSharp_IResponse_Request) to access the originating request.

**Value:** [EventHandler&lt;ResponseCreatedEventArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L27)

<a id="PuppeteerSharp_BrowserContext_TargetChanged"></a>

### TargetChanged


```csharp
public event EventHandler<TargetChangedArgs> TargetChanged
```


Raised when the URL or the [Subtype](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_Subtype) of a target changes

**Value:** [EventHandler&lt;TargetChangedArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L15)

<a id="PuppeteerSharp_BrowserContext_TargetCreated"></a>

### TargetCreated


```csharp
public event EventHandler<TargetChangedArgs> TargetCreated
```


Raised when a target is created, for example when a new page is opened by `window.open` [https://developer.mozilla.org/en-US/docs/Web/API/Window/open](https://developer.mozilla.org/en-US/docs/Web/API/Window/open) or [NewPageAsync(CreatePageOptions)](/api/PuppeteerSharp/IBrowserContext/#PuppeteerSharp_IBrowserContext_NewPageAsync_PuppeteerSharp_CreatePageOptions_).

**Value:** [EventHandler&lt;TargetChangedArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

With CDP, this event is also emitted for `"tab"` targets and for targets with a [Subtype](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_Subtype), such as prerendered pages.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L18)

<a id="PuppeteerSharp_BrowserContext_TargetDestroyed"></a>

### TargetDestroyed


```csharp
public event EventHandler<TargetChangedArgs> TargetDestroyed
```


Raised when a target is destroyed, for example when a page is closed

**Value:** [EventHandler&lt;TargetChangedArgs&gt;](https://learn.microsoft.com/dotnet/api/system.eventhandler-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L21)

## Methods

<a id="PuppeteerSharp_BrowserContext_ClearPermissionOverridesAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_ClearPermissionOverridesAsync"></a>

### ClearPermissionOverridesAsync()


```csharp
public abstract Task ClearPermissionOverridesAsync()
```


Clears all permission overrides for the browser context.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — The task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L87)

<a id="PuppeteerSharp_BrowserContext_CloseAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_CloseAsync"></a>

### CloseAsync()


```csharp
public abstract Task CloseAsync()
```


Closes the browser context. All the targets that belong to the browser context will be closed.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — Task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L72)

<a id="PuppeteerSharp_BrowserContext_DeleteCookieAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_DeleteCookieAsync_PuppeteerSharp_CookieParam___"></a>

### DeleteCookieAsync(params CookieParam[])


```csharp
public Task DeleteCookieAsync(params CookieParam[] cookies)
```


Removes cookies from the browser context.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cookies` | `CookieParam[]` | Complete [CookieParam](/api/PuppeteerSharp/CookieParam/) objects to be removed. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — Task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L96)

<a id="PuppeteerSharp_BrowserContext_DeleteMatchingCookiesAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_DeleteMatchingCookiesAsync_PuppeteerSharp_DeleteCookiesRequest___"></a>

### DeleteMatchingCookiesAsync(params DeleteCookiesRequest[])


```csharp
public Task DeleteMatchingCookiesAsync(params DeleteCookiesRequest[] filters)
```


Deletes cookies matching the provided filters in this browser context.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `filters` | `DeleteCookiesRequest[]` | Filters to match cookies against. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — Task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L120)

<a id="PuppeteerSharp_BrowserContext_Dispose_"></a>
<a id="PuppeteerSharp_BrowserContext_Dispose"></a>

### Dispose()


```csharp
public void Dispose()
```


Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L183)

<a id="PuppeteerSharp_BrowserContext_Dispose_System_Boolean_"></a>

### Dispose(bool)


```csharp
protected virtual void Dispose(bool disposing)
```


Closes the browser context. All the targets that belong to the browser context will be closed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `disposing` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Indicates whether disposal was initiated by [Dispose()](#PuppeteerSharp_BrowserContext_Dispose) operation. |

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L238)

<a id="PuppeteerSharp_BrowserContext_DisposeAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Closes the browser context. All the targets that belong to the browser context will be closed.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask) — ValueTask.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L193)

<a id="PuppeteerSharp_BrowserContext_GetCookiesAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_GetCookiesAsync"></a>

### GetCookiesAsync()


```csharp
public abstract Task<CookieParam[]> GetCookiesAsync()
```


Gets all cookies in the browser context.

**Returns:** [Task&lt;CookieParam\[\]&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Task which resolves to an array of [CookieParam](/api/PuppeteerSharp/CookieParam/).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L90)

<a id="PuppeteerSharp_BrowserContext_NewPageAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_NewPageAsync_PuppeteerSharp_CreatePageOptions_"></a>

### NewPageAsync(CreatePageOptions)


```csharp
public abstract Task<IPage> NewPageAsync(CreatePageOptions options = null)
```


Creates a new page.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [CreatePageOptions](/api/PuppeteerSharp/CreatePageOptions/) | Options for creating the page. |

**Returns:** [Task&lt;IPage&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Task which resolves to a new [IPage](/api/PuppeteerSharp/IPage/) object.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L69)

<a id="PuppeteerSharp_BrowserContext_OverridePermissionsAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_OverridePermissionsAsync_System_String_System_Collections_Generic_IEnumerable_PuppeteerSharp_OverridePermission__"></a>

### `OverridePermissionsAsync(string, IEnumerable<OverridePermission>)`


```csharp
public abstract Task OverridePermissionsAsync(string origin, IEnumerable<OverridePermission> permissions)
```


Overrides the browser context permissions.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `origin` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The origin to grant permissions to, e.g. "https://example.com". |
| `permissions` | [IEnumerable&lt;OverridePermission&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1) | An array of permissions to grant. All permissions that are not listed here will be automatically denied. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — The task.

**Example**

var context = browser.DefaultContext;
await context.OverridePermissionsAsync("https://html5demos.com", new[] { OverridePermission.Geolocation });

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L75)

<a id="PuppeteerSharp_BrowserContext_PagesAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_PagesAsync_System_Boolean_"></a>

### PagesAsync(bool)


```csharp
public abstract Task<IPage[]> PagesAsync(bool includeAll = false)
```


An array of all pages inside the browser context.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `includeAll` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Experimental. When true, includes all kinds of pages. |

**Returns:** [Task&lt;IPage\[\]&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Task which resolves to an array of all open pages.
    Non visible pages, such as `"background_page"`, will not be listed here.
    You can find them using [PageAsync()](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_PageAsync).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L66)

<a id="PuppeteerSharp_BrowserContext_SetCookieAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_SetCookieAsync_PuppeteerSharp_CookieData___"></a>

### SetCookieAsync(params CookieData[])


```csharp
public abstract Task SetCookieAsync(params CookieData[] cookies)
```


Sets cookies in the browser context.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cookies` | `CookieData[]` | Cookies to set. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — Task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L93)

<a id="PuppeteerSharp_BrowserContext_SetPermissionAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_SetPermissionAsync_System_String_PuppeteerSharp_PermissionEntry___"></a>

### SetPermissionAsync(string, params PermissionEntry[])


```csharp
public abstract Task SetPermissionAsync(string origin, params PermissionEntry[] permissions)
```


Sets the permission for a specific origin.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `origin` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The origin to set the permission for, e.g. "https://example.com". Use "*" for all origins (CDP only). |
| `permissions` | `PermissionEntry[]` | The permissions to set. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — The task.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L81)

<a id="PuppeteerSharp_BrowserContext_Targets_"></a>
<a id="PuppeteerSharp_BrowserContext_Targets"></a>

### Targets()


```csharp
public abstract ITarget[] Targets()
```


Gets an array of all active targets inside the browser context.

**Returns:** `ITarget[]` — An array of all active targets inside the browser context.

With CDP, this includes `"tab"` targets and targets with a [Subtype](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_Subtype), such as prerendered pages.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L53)

<a id="PuppeteerSharp_BrowserContext_WaitForTargetAsync_"></a>
<a id="PuppeteerSharp_BrowserContext_WaitForTargetAsync_System_Func_PuppeteerSharp_ITarget_System_Boolean__PuppeteerSharp_WaitForOptions_"></a>

### `WaitForTargetAsync(Func<ITarget, bool>, WaitForOptions)`


```csharp
public Task<ITarget> WaitForTargetAsync(Func<ITarget, bool> predicate, WaitForOptions options = null)
```


This searches for a target in this specific browser context.

&lt;example&gt;


```csharp
await page.EvaluateAsync("() => window.open('https://www.example.com/')");
var newWindowTarget = await browserContext.WaitForTargetAsync((target) =>
target.Type == TargetType.Page && target.Subtype == null && target.Url == "https://www.example.com/");
```


&lt;/example&gt;

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;ITarget, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) | A function to be run for every target. |
| `options` | [WaitForOptions](/api/PuppeteerSharp/WaitForOptions/) | options. |

**Returns:** [Task&lt;ITarget&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — Resolves to the first target found that matches the predicate function.

With CDP, a tab has a `"tab"` target and a `"page"` target with the same URL, and a prerendered page has a `"page"` target
with the `"prerender"` [Subtype](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_Subtype). Check the type and the subtype in the predicate, as the example shows.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/BrowserContext.cs#L56)
