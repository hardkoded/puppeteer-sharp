# Files

## Upload files

To upload a file, locate a file input element and call `UploadFileAsync`.

```cs
var fileElement = await page.WaitForSelectorAsync("input[type=file]");
await fileElement.UploadFileAsync("./path-to-local-file");
```

Relative paths are resolved against the current working directory. To upload several files, pass each path as an argument. The input must have the `multiple` attribute.

```cs
await fileElement.UploadFileAsync("./first-file", "./second-file");
```

When you connect to a browser on another machine, the paths must exist on that machine. Pass `false` as the first argument to send them as you wrote them.

```cs
await fileElement.UploadFileAsync(false, "/path-on-the-browser-machine/file");
```

## Use the file chooser

If a button or a script opens the file picker, wait for the file chooser and accept it. Start to wait before the click, so you don't miss the chooser.

```cs
var fileChooserTask = page.WaitForFileChooserAsync();
await Task.WhenAll(
    fileChooserTask,
    page.ClickAsync("#upload-file-button"));

var fileChooser = await fileChooserTask;
await fileChooser.AcceptAsync("./path-to-local-file");
```

Call `CancelAsync` instead of `AcceptAsync` to close the file chooser without a file.

## Download files

Puppeteer Sharp has no API to follow a file download. You can set what the browser does with downloads with the `DownloadBehavior` option of `LaunchOptions`, `ConnectOptions` or `BrowserContextOptions`.

```cs
var options = new LaunchOptions
{
    DownloadBehavior = new DownloadBehavior
    {
        Policy = DownloadPolicy.Allow,
        DownloadPath = "/path-to-download-folder",
    },
};
```
