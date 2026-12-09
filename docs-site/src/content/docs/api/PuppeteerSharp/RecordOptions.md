---
title: "RecordOptions"
description: "Options for RecordAsync(RecordOptions)."
editUrl: false
prev: false
next: false
sidebar:
  label: "RecordOptions"
  hidden: true
---

<a id="PuppeteerSharp_RecordOptions"></a>

Namespace: [PuppeteerSharp](/api/PuppeteerSharp/)


```csharp
public class RecordOptions
```


Options for [RecordAsync(RecordOptions)](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_RecordAsync_PuppeteerSharp_RecordOptions_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L6)

## Properties

<a id="PuppeteerSharp_RecordOptions_Audio_"></a>
<a id="PuppeteerSharp_RecordOptions_Audio"></a>

### Audio


```csharp
public bool? Audio { get; set; }
```


Whether to record audio.
Defaults to `false`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L23)

<a id="PuppeteerSharp_RecordOptions_BrowserWindow_"></a>
<a id="PuppeteerSharp_RecordOptions_BrowserWindow"></a>

### BrowserWindow


```csharp
public bool? BrowserWindow { get; set; }
```


Records the browser window that shows this page, instead of only the page's content area.
The recording includes the browser UI, for example the tab strip and the omnibox.
If DevTools is docked in the window, the recording also includes DevTools.
Requires Chrome 159 or later. Not supported in WebDriver BiDi, where
[RecordAsync(RecordOptions)](/api/PuppeteerSharp/IPage/#PuppeteerSharp_IPage_RecordAsync_PuppeteerSharp_RecordOptions_) throws a [NotSupportedException](https://learn.microsoft.com/dotnet/api/system.notsupportedexception).
Defaults to `false`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

- The recording shows what the window shows. If this page is not the active tab of its window, the recording shows the active tab.
- Chrome shows a screen sharing notification while it records. If the user stops the capture from the notification, the video stops at that point. the recorded chunks are still available through enumeration or a registered destination after [StopAsync()](/api/PuppeteerSharp/ScreenRecording/#PuppeteerSharp_ScreenRecording_StopAsync).
- Not available in `chrome-headless-shell` (`HeadlessMode = HeadlessMode.Shell`). In headless mode, the recording uses the size of the browser window. Use the `--window-size` argument to change it.
- Chrome returns an error when the target is an undocked DevTools window or when the `ScreenCaptureAllowed` policy blocks screen capture.
- Audio (with [Audio](#PuppeteerSharp_RecordOptions_Audio) set to `true`) comes from this page only.

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L70)

<a id="PuppeteerSharp_RecordOptions_BufferForEnumeration_"></a>
<a id="PuppeteerSharp_RecordOptions_BufferForEnumeration"></a>

### BufferForEnumeration


```csharp
public bool? BufferForEnumeration { get; set; }
```


Whether to buffer recording chunks for asynchronous enumeration.
Defaults to `true`. Set to `false` when writing only to a path or piped destination
to avoid retaining recording chunks in an unread queue.
Enumeration is unavailable when buffering is disabled.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L31)

<a id="PuppeteerSharp_RecordOptions_Fps_"></a>
<a id="PuppeteerSharp_RecordOptions_Fps"></a>

### Fps


```csharp
public int? Fps { get; set; }
```


Frame rate in frames per second (alias for [FrameRate](#PuppeteerSharp_RecordOptions_FrameRate)).

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L51)

<a id="PuppeteerSharp_RecordOptions_FrameRate_"></a>
<a id="PuppeteerSharp_RecordOptions_FrameRate"></a>

### FrameRate


```csharp
public int? FrameRate { get; set; }
```


Maximum frame rate in frames per second.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L46)

<a id="PuppeteerSharp_RecordOptions_MaxHeight_"></a>
<a id="PuppeteerSharp_RecordOptions_MaxHeight"></a>

### MaxHeight


```csharp
public int? MaxHeight { get; set; }
```


Maximum frame height in pixels.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L41)

<a id="PuppeteerSharp_RecordOptions_MaxWidth_"></a>
<a id="PuppeteerSharp_RecordOptions_MaxWidth"></a>

### MaxWidth


```csharp
public int? MaxWidth { get; set; }
```


Maximum frame width in pixels.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L36)

<a id="PuppeteerSharp_RecordOptions_Overwrite_"></a>
<a id="PuppeteerSharp_RecordOptions_Overwrite"></a>

### Overwrite


```csharp
public bool? Overwrite { get; set; }
```


Specifies whether to overwrite the output file if it already exists.
Defaults to `true`. When `false`, an existing file causes an [IOException](https://learn.microsoft.com/dotnet/api/system.io.ioexception).

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L17)

<a id="PuppeteerSharp_RecordOptions_Path_"></a>
<a id="PuppeteerSharp_RecordOptions_Path"></a>

### Path


```csharp
public string Path { get; set; }
```


File path to save the recording to.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

[View source](https://github.com/hardkoded/puppeteer-sharp/blob/master/lib/PuppeteerSharp/RecordOptions.cs#L11)
