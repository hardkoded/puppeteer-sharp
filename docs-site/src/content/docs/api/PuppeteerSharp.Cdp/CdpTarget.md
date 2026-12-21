---
title: "CdpTarget"
description: "Target."
editUrl: false
prev: false
next: false
sidebar:
  label: "CdpTarget"
  hidden: true
---

<a id="PuppeteerSharp_Cdp_CdpTarget"></a>

Namespace: [PuppeteerSharp.Cdp](/api/PuppeteerSharp.Cdp/)


```csharp
public class CdpTarget : Target, ITarget
```


Target.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Target](/api/PuppeteerSharp/Target/)

**Implements:** [ITarget](/api/PuppeteerSharp/ITarget/)

**Derived:** [CdpOtherTarget](/api/PuppeteerSharp.Cdp/CdpOtherTarget/), [CdpPageTarget](/api/PuppeteerSharp.Cdp/CdpPageTarget/), [CdpWorkerTarget](/api/PuppeteerSharp.Cdp/CdpWorkerTarget/)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L34)

## Properties

<a id="PuppeteerSharp_Cdp_CdpTarget_IsUnloaded_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_IsUnloaded"></a>

### IsUnloaded


```csharp
public override bool IsUnloaded { get; }
```


Gets a value indicating whether the target is a `"tab"` target and the tab has no loaded document,
for example after a discard, after session restore without a load, or after a renderer crash.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

An unloaded tab without a page target (for example, a discarded tab or a tab that session restore did not
load yet) returns `null` from [PageAsync()](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_PageAsync), throws from [AsPageAsync()](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_AsPageAsync), and is not
included in [PagesAsync(bool)](/api/PuppeteerSharp/IBrowser/#PuppeteerSharp_IBrowser_PagesAsync_System_Boolean_). A crashed tab keeps its page target, so [PageAsync()](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_PageAsync)
still returns its [IPage](/api/PuppeteerSharp/IPage/).




A [IPage](/api/PuppeteerSharp/IPage/) that is open when its tab is discarded closes. When the tab loads again, it gets a new
page target and a new [IPage](/api/PuppeteerSharp/IPage/).




Puppeteer Sharp emits [TargetChanged](/api/PuppeteerSharp/IBrowser/#PuppeteerSharp_IBrowser_TargetChanged) for the tab target when its unloaded state changes.




Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns `false`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L83)

<a id="PuppeteerSharp_Cdp_CdpTarget_Opener_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_Opener"></a>

### Opener


```csharp
public override ITarget Opener { get; }
```


Get the target that opened this target.

**Value:** [ITarget](/api/PuppeteerSharp/ITarget/)

Top-level targets return `null`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L89)

<a id="PuppeteerSharp_Cdp_CdpTarget_Parent_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_Parent"></a>

### Parent


```csharp
public override ITarget Parent { get; }
```


Gets the target that Puppeteer attached this target through. For example, the parent of a `"page"` target
is the `"tab"` target of its tab. `null` for top-level targets, such as `"tab"` targets.

**Value:** [ITarget](/api/PuppeteerSharp/ITarget/)

Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns `null`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L86)

<a id="PuppeteerSharp_Cdp_CdpTarget_Subtype_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_Subtype"></a>

### Subtype


```csharp
public override string Subtype { get; }
```


Gets the subtype of the target, as CDP reports it. For example, a prerendered page has the subtype `"prerender"`.
`null` if the target has no subtype.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

Only supported for Chrome and the CDP protocol. With WebDriver BiDi, returns `null`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L79)

<a id="PuppeteerSharp_Cdp_CdpTarget_TargetId_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_TargetId"></a>

### TargetId


```csharp
public string TargetId { get; }
```


Gets the target identifier.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The target identifier.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L76)

<a id="PuppeteerSharp_Cdp_CdpTarget_Type_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_Type"></a>

### Type


```csharp
public override TargetType Type { get; }
```


Gets the type. It will be [Type](/api/PuppeteerSharp/TargetInfo/#PuppeteerSharp_TargetInfo_Type).
Can be `"page"`, `"background_page"`, `"service_worker"`, `"shared_worker"`, `"browser"` or `"other"`.

**Value:** [TargetType](/api/PuppeteerSharp/TargetType/) — The type.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L70)

<a id="PuppeteerSharp_Cdp_CdpTarget_Url_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_Url"></a>

### Url


```csharp
public override string Url { get; }
```


Gets the URL.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string) — The URL.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L67)

## Methods

<a id="PuppeteerSharp_Cdp_CdpTarget_AsPageAsync_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_AsPageAsync"></a>

### AsPageAsync()


```csharp
public override Task<IPage> AsPageAsync()
```


Forcefully creates a page for a target of any type. It is useful if you
want to handle a CDP target of type `other` as a page. If you deal with a
regular page target, use [PageAsync()](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_PageAsync).

**Returns:** [Task&lt;IPage&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — A task that returns a [IPage](/api/PuppeteerSharp/IPage/).

For a `"tab"` target, forces a page for the child target that shows the content of the tab, and throws
if the tab has no such child yet. Throws for a target with the `"prerender"` [Subtype](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_Subtype).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L143)

<a id="PuppeteerSharp_Cdp_CdpTarget_CheckIfInitialized_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_CheckIfInitialized"></a>

### CheckIfInitialized()


```csharp
protected virtual void CheckIfInitialized()
```


Check is the target is not initialized.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L399)

<a id="PuppeteerSharp_Cdp_CdpTarget_CloseAsync_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_CloseAsync"></a>

### CloseAsync()


```csharp
public override Task CloseAsync()
```


Closes the target. This API is experimental.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) — A task that completes when the target is closed.

It does not create a [IPage](/api/PuppeteerSharp/IPage/) for the target, so it also closes a page target whose page
could not be created. It does not run `beforeunload` handlers.




Throws if the target does not support closing, for example the browser target, the target of a frame
or a dedicated worker.




Chrome destroys a service worker only after all CDP sessions attached to it detach. While a different
session, for example one from [CreateCDPSessionAsync()](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_CreateCDPSessionAsync), stays attached to a service worker,
the returned task might not complete.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L191)

<a id="PuppeteerSharp_Cdp_CdpTarget_CreateCDPSessionAsync_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_CreateCDPSessionAsync"></a>

### CreateCDPSessionAsync()


```csharp
public override Task<ICDPSession> CreateCDPSessionAsync()
```


Creates a Chrome Devtools Protocol session attached to the target.

**Returns:** [Task&lt;ICDPSession&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — A task that returns a [ICDPSession](/api/PuppeteerSharp/ICDPSession/).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L174)

<a id="PuppeteerSharp_Cdp_CdpTarget_LoadAsync_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_LoadAsync_PuppeteerSharp_LoadTargetOptions_"></a>

### LoadAsync(LoadTargetOptions)


```csharp
public override Task<IPage> LoadAsync(LoadTargetOptions options = null)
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

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L232)

<a id="PuppeteerSharp_Cdp_CdpTarget_PageAsync_"></a>
<a id="PuppeteerSharp_Cdp_CdpTarget_PageAsync"></a>

### PageAsync()


```csharp
public override Task<IPage> PageAsync()
```


Returns the [IPage](/api/PuppeteerSharp/IPage/) of the target, or `null` if the target has no page.

**Returns:** [Task&lt;IPage&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) — a task that returns a [IPage](/api/PuppeteerSharp/IPage/).

- A `"tab"` target and its primary `"page"` target return the same [IPage](/api/PuppeteerSharp/IPage/).
- A target with the `"prerender"` [Subtype](/api/PuppeteerSharp/ITarget/#PuppeteerSharp_ITarget_Subtype) returns `null`. After Chrome activates the prerendered page, the target returns the [IPage](/api/PuppeteerSharp/IPage/) of the tab.
- Targets that are not of type `"page"`, `"tab"`, `"webview"` or `"background_page"` return `null`.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/Cdp/CdpTarget.cs#L131)
