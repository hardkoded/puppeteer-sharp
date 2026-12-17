---
title: "NetworkRestrictions"
description: "Network restrictions that can be applied to a browser at runtime using RestrictNetworkAsync(NetworkRestrictions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "NetworkRestrictions"
  hidden: true
---

<a id="PuppeteerSharp_NetworkRestrictions"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
public class NetworkRestrictions
```


Network restrictions that can be applied to a browser at runtime using [RestrictNetworkAsync(NetworkRestrictions)](/api/PuppeteerSharp/IBrowser/#PuppeteerSharp_IBrowser_RestrictNetworkAsync_PuppeteerSharp_NetworkRestrictions_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/NetworkRestrictions.cs#L6)

## Properties

<a id="PuppeteerSharp_NetworkRestrictions_Allowlist_"></a>
<a id="PuppeteerSharp_NetworkRestrictions_Allowlist"></a>

### Allowlist


```csharp
public string[] Allowlist { get; set; }
```


A list of [URLPattern](https://urlpattern.spec.whatwg.org/) strings to allow.
Mutually exclusive with [BlockList](#PuppeteerSharp_NetworkRestrictions_BlockList).
Passing an empty array or `null` means no restriction.

**Value:** [string\[\]](https://learn.microsoft.com/dotnet/api/system.string)

URL patterns do not apply to WebRTC and P2P traffic. Setting an allowlist
sets `blockP2P` (requires Chrome 161+) and blocks all WebRTC and P2P
traffic.
See [Allowlist](/api/PuppeteerSharp/ConnectOptions/#PuppeteerSharp_ConnectOptions_Allowlist).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/NetworkRestrictions.cs#L29)

<a id="PuppeteerSharp_NetworkRestrictions_BlockList_"></a>
<a id="PuppeteerSharp_NetworkRestrictions_BlockList"></a>

### BlockList


```csharp
public string[] BlockList { get; set; }
```


A list of [URLPattern](https://urlpattern.spec.whatwg.org/) strings to block.
Mutually exclusive with [Allowlist](#PuppeteerSharp_NetworkRestrictions_Allowlist).
Passing an empty array or `null` means no restriction.

**Value:** [string\[\]](https://learn.microsoft.com/dotnet/api/system.string)

URL patterns do not apply to WebRTC and P2P traffic. Setting a blocklist
sets `blockP2P` (requires Chrome 161+) and blocks all WebRTC and P2P
traffic.
See [BlockList](/api/PuppeteerSharp/ConnectOptions/#PuppeteerSharp_ConnectOptions_BlockList).

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/NetworkRestrictions.cs#L17)
