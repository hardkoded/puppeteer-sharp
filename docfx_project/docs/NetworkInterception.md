# Request interception

Once request interception is enabled, every request stalls until it is continued, responded or aborted.

This interceptor aborts requests whose URLs end in `.png` or `.jpg`:

```cs
await using var browser = await Puppeteer.LaunchAsync(new LaunchOptions());
await using var page = await browser.NewPageAsync();
await page.SetRequestInterceptionAsync(true);

page.AddRequestInterceptor(async request =>
{
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    if (request.Url.EndsWith(".png") || request.Url.EndsWith(".jpg"))
    {
        await request.AbortAsync();
    }
    else
    {
        await request.ContinueAsync();
    }
});

await page.GoToAsync("https://example.com");
```

Register interceptors with `AddRequestInterceptor`. PuppeteerSharp awaits them one at a time, in the order you added them.
`RemoveRequestInterceptor` removes one, and adding the same delegate twice registers it once.

The `IPage.Request` event also lets you continue, respond to or abort a request. Its handlers run before the interceptors,
but they are not awaited: an `async` handler can still be running when the next one starts.

## Multiple intercept handlers and asynchronous resolutions

PuppeteerSharp throws `Request is already handled!` if `ContinueAsync`, `RespondAsync` or `AbortAsync` is called
without a `priority` after the request was already resolved.

Always assume that another handler, maybe from a library you use, may have resolved the request.
Check `IsInterceptResolutionHandled` before you call any of the three methods.

The request can also be resolved while your handler awaits something else. Check the property again after each `await`,
with no `await` between the check and the call:

```cs
page.AddRequestInterceptor(async request =>
{
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    await SomeLongOperationAsync();

    // Another handler may have resolved the request in the meantime.
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    await request.ContinueAsync();
});
```

For more detail, read `InterceptResolutionState`. Its `Action` is `AlreadyHandled` once the request is resolved,
and its `Priority` is the winning priority so far in Cooperative Intercept Mode.

## Cooperative Intercept Mode

`AbortAsync`, `ContinueAsync` and `RespondAsync` accept an optional `priority`. With a priority, the call is a vote:
the request is resolved after all the interceptors have run.

- Every resolution must pass a `priority`. A call without one (Legacy Mode) resolves the request immediately.
- Interceptors are awaited before the request is resolved.
- The highest priority wins.
- In a tie, abort wins over respond, and respond wins over continue.
- The overrides of `ContinueAsync`, the response of `RespondAsync` and the error code of `AbortAsync` are each taken
  from the call of that kind with the highest priority, or from the latest one if several calls share that priority.

Use `Puppeteer.DefaultInterceptResolutionPriority` (`0`) unless you have a reason to use another value.
Higher values win, and negative values are allowed.

A handler you don't control may still use Legacy Mode, so keep checking `IsInterceptResolutionHandled`.

### A call without a priority resolves immediately

```cs
// Final outcome: immediate abort
await page.SetRequestInterceptionAsync(true);

page.AddRequestInterceptor(async request =>
{
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    // Legacy Mode: the request is aborted now.
    await request.AbortAsync();
});

page.AddRequestInterceptor(async request =>
{
    // The request is already handled, so this handler does nothing.
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    await request.ContinueAsync(priority: 0);
});
```

```cs
// Final outcome: immediate continue
await page.SetRequestInterceptionAsync(true);

page.AddRequestInterceptor(async request =>
{
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    // Votes to abort at priority 0.
    await request.AbortAsync(RequestAbortErrorCode.Failed, 0);
});

page.AddRequestInterceptor(async request =>
{
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    // Action: Abort, Priority: 0
    Console.WriteLine(request.InterceptResolutionState.Action);

    // Legacy Mode: the request continues now.
    await request.ContinueAsync();
});

page.AddRequestInterceptor(request =>
{
    // Action: AlreadyHandled
    Console.WriteLine(request.InterceptResolutionState.Action);
    return Task.CompletedTask;
});
```

### The highest priority wins

```cs
// Final outcome: cooperative continue at priority 5
await page.SetRequestInterceptionAsync(true);

page.AddRequestInterceptor(async request =>
{
    if (!request.IsInterceptResolutionHandled)
    {
        await request.AbortAsync(RequestAbortErrorCode.Failed, 0);
    }
});

page.AddRequestInterceptor(async request =>
{
    if (!request.IsInterceptResolutionHandled)
    {
        await request.ContinueAsync(request.ContinueRequestOverrides, 5);
    }
});

page.AddRequestInterceptor(request =>
{
    // Action: Continue, Priority: 5
    Console.WriteLine(request.InterceptResolutionState.Action);
    return Task.CompletedTask;
});
```

### Ties

```cs
// Final outcome: cooperative respond at priority 15
await page.SetRequestInterceptionAsync(true);

page.AddRequestInterceptor(async request =>
{
    if (!request.IsInterceptResolutionHandled)
    {
        await request.AbortAsync(RequestAbortErrorCode.Failed, 10);
    }
});

page.AddRequestInterceptor(async request =>
{
    if (!request.IsInterceptResolutionHandled)
    {
        await request.ContinueAsync(request.ContinueRequestOverrides, 15);
    }
});

page.AddRequestInterceptor(async request =>
{
    if (!request.IsInterceptResolutionHandled)
    {
        await request.RespondAsync(new ResponseData { Status = HttpStatusCode.OK, Body = "mocked" }, 15);
    }
});

page.AddRequestInterceptor(async request =>
{
    if (!request.IsInterceptResolutionHandled)
    {
        await request.RespondAsync(new ResponseData { Status = HttpStatusCode.NotFound }, 12);
    }
});

page.AddRequestInterceptor(request =>
{
    // Action: Respond, Priority: 15
    Console.WriteLine(request.InterceptResolutionState.Action);
    return Task.CompletedTask;
});
```

## Cooperative request continuation

A request hangs unless some handler resolves it, so `ContinueAsync` must be called even if your handler has nothing
to do with the request. In Cooperative Intercept Mode there are two kinds of continuation:

- **Unopinionated** (the common case): continue if nobody has a better idea. Use
  `Puppeteer.DefaultInterceptResolutionPriority`.
- **Opinionated** (rare): force the request to continue over a lower priority abort or respond. Use a higher priority.

A handler can have both cases.

A `ContinueAsync` call also replaces the overrides set by earlier calls with the same or a lower priority,
even when you pass no `Payload`. Pass `request.ContinueRequestOverrides` to keep them.

`ContinueRequestOverrides` is the stored object, not a copy. A change to it applies even if a higher priority call
keeps your `ContinueAsync` from replacing it. To add your own changes, copy it first:

```cs
page.AddRequestInterceptor(async request =>
{
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    var pending = request.ContinueRequestOverrides;

    // No headers are set until a handler overrides them.
    var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var header in pending.Headers is { Count: > 0 } ? pending.Headers : request.Headers)
    {
        headers[header.Key] = header.Value;
    }

    headers["x-my-header"] = "value";

    var overrides = new Payload
    {
        Url = pending.Url,
        Method = pending.Method,
        PostData = pending.PostData,
        Headers = headers,
    };

    await request.ContinueAsync(overrides, Puppeteer.DefaultInterceptResolutionPriority);
});
```

## Reading the pending resolution

In Cooperative Intercept Mode a handler can read what earlier handlers asked for:

- `ContinueRequestOverrides`: the overrides used if the request continues. It is empty when no handler has set any.
- `ResponseForRequest`: the response used if the request is responded to, or `null`.
- `AbortErrorReason`: the error code used if the request is aborted, or `null`.

## Upgrading to Cooperative Intercept Mode in a library

Suppose your library has this interceptor:

```cs
page.AddRequestInterceptor(async request =>
{
    if (request.IsInterceptResolutionHandled)
    {
        return;
    }

    if (request.Url.EndsWith(".png"))
    {
        await request.AbortAsync();
    }
    else
    {
        await request.ContinueAsync();
    }
});
```

Adding a fixed priority to both calls switches it to Cooperative Intercept Mode, but it has two problems.
Other handlers that use Legacy Mode still resolve the request first, so upgrading your library can change what your
users see. Your users also can't choose how your handler ranks against theirs.

Let them opt in instead. A `null` priority keeps Legacy Mode:

```cs
public static class ImageBlocker
{
    public static void Register(IPage page, int? priority = null) =>
        page.AddRequestInterceptor(async request =>
        {
            if (request.IsInterceptResolutionHandled)
            {
                return;
            }

            if (request.Url.EndsWith(".png"))
            {
                await request.AbortAsync(RequestAbortErrorCode.Failed, priority);
            }
            else
            {
                // Unopinionated continuation in Cooperative Intercept Mode.
                await request.ContinueAsync(
                    request.ContinueRequestOverrides,
                    priority is null ? null : Puppeteer.DefaultInterceptResolutionPriority);
            }
        });
}
```

If you need finer control, accept one priority per decision, such as `abortPriority` and `continuePriority`.
