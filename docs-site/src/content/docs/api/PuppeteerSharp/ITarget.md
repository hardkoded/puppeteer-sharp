---
title: "ITarget"
description: "Target."
editUrl: false
prev: false
next: false
sidebar:
  label: "ITarget"
  hidden: true
---

<a id="PuppeteerSharp_ITarget"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
public interface ITarget
```


Target.

**Derived:** [CdpDevToolsTarget](/api/PuppeteerSharp.Cdp/CdpDevToolsTarget/), [CdpOtherTarget](/api/PuppeteerSharp.Cdp/CdpOtherTarget/), [CdpPageTarget](/api/PuppeteerSharp.Cdp/CdpPageTarget/), [CdpTarget](/api/PuppeteerSharp.Cdp/CdpTarget/), [CdpWorkerTarget](/api/PuppeteerSharp.Cdp/CdpWorkerTarget/), [Target](/api/PuppeteerSharp/Target/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L10)

## Properties

<a id="PuppeteerSharp_ITarget_Browser_"></a>
<a id="PuppeteerSharp_ITarget_Browser"></a>

### Browser


```csharp
IBrowser Browser { get; }
```


Get the browser the target belongs to.

**Value:** [IBrowser](/api/PuppeteerSharp/IBrowser/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L15)

<a id="PuppeteerSharp_ITarget_BrowserContext_"></a>
<a id="PuppeteerSharp_ITarget_BrowserContext"></a>

### BrowserContext


```csharp
IBrowserContext BrowserContext { get; }
```


Get the browser context the target belongs to.

**Value:** [IBrowserContext](/api/PuppeteerSharp/IBrowserContext/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L20)

<a id="PuppeteerSharp_ITarget_ChildTargets_"></a>
<a id="PuppeteerSharp_ITarget_ChildTargets"></a>

### ChildTargets


```csharp
IEnumerable<ITarget> ChildTargets { get; }
```


Gets the target's child targets.

**Value:** [IEnumerable&lt;ITarget&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L88)

<a id="PuppeteerSharp_ITarget_IsUnloaded_"></a>
<a id="PuppeteerSharp_ITarget_IsUnloaded"></a>

### IsUnloaded


```csharp
bool IsUnloaded { get; }
```


Gets a value indicating whether the target is a `"tab"` target and the tab has no loaded document,
for example after a discard, after session restore without a load, or after a renderer crash.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

An unloaded tab without a page target (for example, a discarded tab or a tab that session restore did not
load yet) returns `null` from [PageAsync()](#PuppeteerSharp_ITarget_PageAsync), throws from [AsPageAsync()](#PuppeteerSharp_ITarget_AsPageAsync), and is not
included in [PagesAsync(bool)](/api/PuppeteerSharp/IBrowser/#PuppeteerSharp_IBrowser_PagesAsync_System_Boolean_). A crashed tab keeps its page target, so [PageAsync()](#PuppeteerSharp_ITarget_PageAsync)
still returns its [IPage](/api/PuppeteerSharp/IPage/).




A [IPage](/api/PuppeteerSharp/IPage/) that is open when its tab is discarded closes. When the tab loads again, it gets a new
page target and a new [IPage](/api/PuppeteerSharp/IPage/).




Puppeteer Sharp emits [TargetChanged](/api/PuppeteerSharp/IBrowser/#PuppeteerSharp_IBrowser_TargetChanged) for the tab target when its unloaded state changes.




Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns `false`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L74)

<a id="PuppeteerSharp_ITarget_Opener_"></a>
<a id="PuppeteerSharp_ITarget_Opener"></a>

### Opener


```csharp
ITarget Opener { get; }
```


Get the target that opened this target.

**Value:** [ITarget](./)

Top-level targets return `null`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L28)

<a id="PuppeteerSharp_ITarget_Parent_"></a>
<a id="PuppeteerSharp_ITarget_Parent"></a>

### Parent


```csharp
ITarget Parent { get; }
```


Gets the target that Puppeteer attached this target through. For example, the parent of a `"page"` target
is the `"tab"` target of its tab. `null` for top-level targets, such as `"tab"` targets.

**Value:** [ITarget](./)

Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns `null`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L83)

<a id="PuppeteerSharp_ITarget_Subtype_"></a>
<a id="PuppeteerSharp_ITarget_Subtype"></a>

### Subtype


```csharp
string Subtype { get; }
```


Gets the subtype of the target, as CDP reports it. For example, a prerendered page has the subtype `"prerender"`.
`null` if the target has no subtype.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns `null`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L50)

<a id="PuppeteerSharp_ITarget_Type_"></a>
<a id="PuppeteerSharp_ITarget_Type"></a>

### Type


```csharp
TargetType Type { get; }
```


Gets the type. It will be [Type](/api/PuppeteerSharp/TargetInfo/#PuppeteerSharp_TargetInfo_Type).
Can be `"page"`, `"background_page"`, `"service_worker"`, `"shared_worker"`, `"browser"` or `"other"`.

**Value:** [TargetType](/api/PuppeteerSharp/TargetType/) — The type.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L35)

<a id="PuppeteerSharp_ITarget_Url_"></a>
<a id="PuppeteerSharp_ITarget_Url"></a>

### Url


```csharp
string Url { get; }
```


Gets the URL.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The URL.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L41)

## Methods

<a id="PuppeteerSharp_ITarget_AsPageAsync_"></a>
<a id="PuppeteerSharp_ITarget_AsPageAsync"></a>

### AsPageAsync()


```csharp
Task<IPage> AsPageAsync()
```


Forcefully creates a page for a target of any type. It is useful if you
want to handle a CDP target of type `other` as a page. If you deal with a
regular page target, use [PageAsync()](#PuppeteerSharp_ITarget_PageAsync).

**Returns:** [Task&lt;IPage&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — A task that returns a [IPage](/api/PuppeteerSharp/IPage/).

For a `"tab"` target, forces a page for the child target that shows the content of the tab, and throws
if the tab has no such child yet. Throws for a target with the `"prerender"` [Subtype](#PuppeteerSharp_ITarget_Subtype).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L125)

<a id="PuppeteerSharp_ITarget_CloseAsync_"></a>
<a id="PuppeteerSharp_ITarget_CloseAsync"></a>

### CloseAsync()


```csharp
Task CloseAsync()
```


Closes the target. This API is experimental.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — A task that completes when the target is closed.

It does not create a [IPage](/api/PuppeteerSharp/IPage/) for the target, so it also closes a page target whose page
could not be created. It does not run `beforeunload` handlers.




Throws if the target does not support closing, for example the browser target, the target of a frame
or a dedicated worker.




Chrome destroys a service worker only after all CDP sessions attached to it detach. While a different
session, for example one from [CreateCDPSessionAsync()](#PuppeteerSharp_ITarget_CreateCDPSessionAsync), stays attached to a service worker,
the returned task might not complete.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L146)

<a id="PuppeteerSharp_ITarget_CreateCDPSessionAsync_"></a>
<a id="PuppeteerSharp_ITarget_CreateCDPSessionAsync"></a>

### CreateCDPSessionAsync()


```csharp
Task<ICDPSession> CreateCDPSessionAsync()
```


Creates a Chrome Devtools Protocol session attached to the target.

**Returns:** [Task&lt;ICDPSession&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — A task that returns a [ICDPSession](/api/PuppeteerSharp/ICDPSession/).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L94)

<a id="PuppeteerSharp_ITarget_LoadAsync_"></a>
<a id="PuppeteerSharp_ITarget_LoadAsync_PuppeteerSharp_LoadTargetOptions_"></a>

### LoadAsync(LoadTargetOptions)


```csharp
Task<IPage> LoadAsync(LoadTargetOptions options = null)
```


Loads an unloaded `"tab"` target without focusing the tab, waits for its initial navigation to finish, and returns its [IPage](/api/PuppeteerSharp/IPage/). This API is experimental.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [LoadTargetOptions](/api/PuppeteerSharp/LoadTargetOptions/) | Load options. |

**Returns:** [Task&lt;IPage&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — A task that returns the [IPage](/api/PuppeteerSharp/IPage/) of the loaded tab.

If the tab already has a primary page target (for example, it is already loaded or crashed), returns its
[IPage](/api/PuppeteerSharp/IPage/) without reloading or waiting for a navigation, even when the [CancellationToken](/api/PuppeteerSharp/LoadTargetOptions/#PuppeteerSharp_LoadTargetOptions_CancellationToken) is already canceled.




Throws if the target is not of type `"tab"` or is already closed. Rejects if the tab closes or the browser
disconnects while loading, if the load times out, or if the [CancellationToken](/api/PuppeteerSharp/LoadTargetOptions/#PuppeteerSharp_LoadTargetOptions_CancellationToken) is canceled
while waiting for the tab's primary child target or its initial navigation.




Only supported for Chrome and the CDP protocol. With WebDriver BiDi, throws [NotSupportedException](https://learn.microsoft.com/dotnet/api/system.notsupportedexception).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L167)

<a id="PuppeteerSharp_ITarget_PageAsync_"></a>
<a id="PuppeteerSharp_ITarget_PageAsync"></a>

### PageAsync()


```csharp
Task<IPage> PageAsync()
```


Returns the [IPage](/api/PuppeteerSharp/IPage/) of the target, or `null` if the target has no page.

**Returns:** [Task&lt;IPage&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — a task that returns a [IPage](/api/PuppeteerSharp/IPage/).

- A `"tab"` target and its primary `"page"` target return the same [IPage](/api/PuppeteerSharp/IPage/).
- A target with the `"prerender"` [Subtype](#PuppeteerSharp_ITarget_Subtype) returns `null`. After Chrome activates the prerendered page, the target returns the [IPage](/api/PuppeteerSharp/IPage/) of the tab.
- Targets that are not of type `"page"`, `"tab"`, `"webview"` or `"background_page"` return `null`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L107)

<a id="PuppeteerSharp_ITarget_WorkerAsync_"></a>
<a id="PuppeteerSharp_ITarget_WorkerAsync"></a>

### WorkerAsync()


```csharp
Task<WebWorker> WorkerAsync()
```


If the target is not of type `"service_worker"` or `"shared_worker"`, returns `null`.

**Returns:** [Task&lt;WebWorker&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — A task that returns a [WebWorker](/api/PuppeteerSharp/WebWorker/).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/ITarget.cs#L113)
