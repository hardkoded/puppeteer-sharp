# PuppeteerSharp Codebase Overview

PuppeteerSharp is a C# library for automating Chromium-based browsers and Firefox. It provides a high-level API to control browsers via the DevTools Protocol (CDP) and WebDriver BiDi protocol.

## Goal

The goal of this project is to be a port of the popular Node.js Puppeteer library to .NET.
Everything in PuppeteerSharp is inspired by the original Puppeteer library, but adapted to C# idioms and .NET practices.

## C# Code Style

When editing C# files, always place static members before non-static members (SA1204/SA1202 style rules). Never place a static method after instance methods.

StyleCop enforces a strict member ordering inside a class, applied in this priority: (1) member *kind* - fields, then constructors, then properties/indexers/events, then methods (SA1201: "a method should not follow a field/property/event"); (2) within each kind, *accessibility* - public, then internal, then protected internal, then protected, then private (SA1202); (3) within each accessibility group, *static before instance* (SA1204). When adding a new private helper method, it does not belong near the top of the class or next to the fields/properties it supports logically - it belongs in the private-methods section, after all public/internal/protected methods, grouped with other private statics before private instance methods.

## Git Workflow

Always verify which git branch you are on before making commits or creating PRs. Never commit to main/master. If the task requires a new branch, create it immediately and confirm with `git branch --show-current` before proceeding.

Claude must not show up as a contributor (issue #4289). This rule wins over the default attribution of an agent session:

- Author and commit as the GitHub account that opens the PR, with its `users.noreply.github.com` address, not as `Claude <noreply@anthropic.com>`. Cloud sessions set Claude in the global git config, so set `user.name` and `user.email` in the clone before the first commit.
- Do not add a `Co-Authored-By` trailer for Claude or another AI model to a commit or a PR. A `Claude-Session` link is fine.

## Formatting

CSharpier owns formatting. Run `dotnet csharpier format .` from the repo root before every commit/push. The Husky.Net pre-push hook runs `dotnet csharpier check .` and blocks unformatted pushes. Do not run `dotnet format whitespace` or a plain `dotnet format`, because their whitespace pass fights CSharpier. Use `dotnet format style` / `dotnet format analyzers` only.

- CSharpier and Husky.Net are local tools pinned in `.config/dotnet-tools.json`. Run `dotnet tool restore` once to get them.
- The hook is installed automatically by the `Husky` MSBuild target in `lib/PuppeteerSharp/PuppeteerSharp.csproj` on restore/build. It is skipped when `CI=true`, when `HUSKY=0`, or when there is no `.git`.
- CI runs `dotnet csharpier check .` in the `csharpier` job of `.github/workflows/dotnet.yml`.
- Files CSharpier must not touch are listed in `.csharpierignore`.

## Upstream Porting Conventions

When porting upstream TypeScript/Puppeteer changes to PuppeteerSharp (.NET), translate API naming conventions: camelCase → PascalCase, Promise<T> → Task<T>, interfaces prefixed with I, events use C# event patterns. Use `ReloadOptions`-style single parameter objects rather than creating redundant overloads.

Upstream's `error.stack` of an evaluation error is the `Message` of `EvaluationFailedException`: keep the JavaScript frames in it. Upstream's `error.message` of a `pageerror` is `PageErrorEventArgs.Message`: it has no frames, which are in `StackTrace`.

Upstream's `PuppeteerURL` is `Helpers/PuppeteerUrl.cs`. Upstream attaches the call site to the function object; here a script is a string, so every public evaluation method calls `PuppeteerUrl.WithSourcePuppeteerUrlIfNone(script)` before its first `await`, while the caller is still on the stack. A new public evaluation method does the same, and its name must contain `Evaluate`. Upstream's `evaluate` in a frame is the .NET method name, such as `EvaluateFunctionAsync`. A changed `ExecutionContext.EvaluationScriptUrl` turns the call sites off.

### AbortSignal maps to CancellationToken

- Upstream removes its `abort` listener when a wait settles. Here, dispose the `CancellationTokenRegistration` of every `CancellationToken.Register` (`using var`). Tests check it with `GetAbortListenerCount()` in `PuppeteerSharp.Tests/AbortListenerExtensions.cs`, upstream's `getEventListeners(signal, 'abort')`.
- A `CancellationToken` has no reason and no cause, so upstream changes to `signal.reason` (for example puppeteer#16046) do not port as written. What matches "rejects with the caller's reason" is that the `OperationCanceledException` carries the caller's token, not a linked or empty one.

## External Sources:
These external sources are referenced or used as inspiration in the codebase. Feel free to explore them for deeper understanding.
You are allowed to run git commands to update these repositories locally.

- Original Puppeteer repository: ../../puppeteer/puppeteer. Every time "upstream" is mentioned we are referring to this code.
- Bidi Driver: ../../webdriverbidi-net/webdriverbidi-net

## chromium-bidi Mapper Version

Chrome BiDi support uses the chromium-bidi mapper (downloaded at build time from npm). The version is tracked in `lib/PuppeteerSharp/Bidi/chromium-bidi.version`. When syncing with upstream Puppeteer, check if the chromium-bidi version has changed in `packages/puppeteer-core/package.json` (`"chromium-bidi": "X.Y.Z"`) and update our version file accordingly.

## Upstream code structure

- Code in upstream puppeteer-core/src/api/* are our abstract class. For instance our public abstract class Frame.
- Code in upstream puppeteer-core/src/bidi/* are our Bidi* classes.
- Code in upstream puppeteer-core/src/cdp/* are our Cdp* classes.

## Project Structure

```
lib/
├── PuppeteerSharp/                 # Main library
│   ├── Bidi/                       # WebDriver BiDi protocol implementation
│   ├── Cdp/                        # Chrome DevTools Protocol implementation
│   ├── Transport/                  # Communication layer (WebSocket, etc.)
│   ├── Helpers/                    # Utility functions and extensions
│   ├── Input/                      # Keyboard, Mouse, Touchscreen input handling
│   ├── Media/                      # Screenshot, PDF, viewport options
│   ├── Mobile/                     # Device descriptors and emulation
│   ├── PageAccessibility/          # Accessibility tree and ARIA handling
│   ├── PageCoverage/               # Code coverage tracking
│   ├── QueryHandlers/              # CSS, XPath, Pierce, Text selectors
│   ├── BrowserData/                # Browser version and channel management
│   ├── States/                     # Process state machine
│   ├── Injected/                   # JavaScript to be injected into pages
│   └── *.cs                        # Core classes (Browser, Page, Frame, etc.)
├── PuppeteerSharp.Tests/           # Test categories
├── PuppeteerSharp.Nunit/           # NUnit test framework integration
├── PuppeteerSharp.TestServer/      # Local HTTP server for testing
├── PuppeteerSharp.TestServer/wwwroot/ # Test fixtures and assets
├── demo/                           # Demo application
└── PuppeteerSharp.sln              # Solution file
```

### Protocol Abstraction Pattern

The library uses a base class pattern with protocol-specific implementations:

- **Interface Level**: `IBrowser`, `IPage`, `IFrame`, `IRequest`, `IResponse`
- **Abstract Base Classes**: `Browser`, `Page`, `Frame`, `Request<TResponse>`, `Response<TRequest>`
- **Protocol Implementations**: `CdpBrowser`/`BidiBrowser`, `CdpPage`/`BidiPage`, etc.

## Testing Infrastructure

### Test Infrastructure

#### PuppeteerSharp.Nunit (`PuppeteerSharp.Nunit/`)
- `PuppeteerTestAttribute`: Decorates tests with upstream metadata
- Test expectations system (skip/fail/timeout conditions)
- Platform-specific expectations (Win32, Linux, Darwin)
- Browser-specific expectations (Chrome, Firefox)
- Protocol-specific expectations (CDP, WebDriver BiDi)
- Headless mode variations (headless, headful, headless-shell)
- Local and upstream expectation merging
- Tests should always match the code in upstream. Tests should never be changed to match the code local code.
- `PuppeteerSharp.TestServer` sends the same headers as upstream's `packages/testserver`, including `charset=utf-8` on text, JavaScript and JSON files. Without it, Firefox really requests a page's stylesheet twice. When a test sees other requests or events than upstream does, compare the server's response headers before you change the library.
- Every test method has a timeout, as in upstream's `.mocharc.js`: 15 s, 30 s on Windows, none with a debugger attached. When the upstream test or its `describe` calls `this.timeout(N)`, set `Timeout = N` on `PuppeteerTest`. `test.runsettings` has a longer `DefaultTimeout` as a backstop for a hung `SetUp` or `TearDown`.
- Each async `SetUp` and `TearDown` runs in `RunHookAsync`, which applies the same timeout, as mocha does for hooks. A hook that launches a browser calls `AdjustBrowserLaunchTimeout`, upstream's `adjustBrowserLaunchTimeout`.
- `PuppeteerBrowserBaseTest` shares browsers as upstream's mocha-utils does. All the classes without their own `DefaultOptions` share one browser for the whole run (`setupTestBrowserHooks`), which closes after the last test. A class that sets `DefaultOptions` shares one browser between its own tests (`setupSeparateTestBrowserHooks`): set it in a class whose upstream suite uses that hook. Each test gets its own context and page, which are closed after it. A test must not close or disconnect `Browser`, and must close what it opens in the default context, because other classes see it. A test that needs to do that launches its own browser.
- A test launches a browser with `LaunchAsync` of `PuppeteerBaseTest` (upstream's `launch`), not with `Puppeteer.LaunchAsync`. It closes a browser that a failed or timed-out test left open, and fails the test.

**IMPORTANT: Test Expectations Files Rules:**
- `TestExpectations.upstream.json`: This file should NEVER be edited unless syncing with the upstream Puppeteer project. It contains expectations that match the upstream Puppeteer test expectations.
- `TestExpectations.canary.json`: Mirrors upstream's `CanaryTestExpectations.json`. Contains expectations for known browser bugs in newer/canary versions that also affect our current browser versions. Sync this file with upstream's canary expectations when tests fail due to browser-level bugs (not PuppeteerSharp code issues). Do not copy an upstream canary entry that only expects `PASS`: these files apply to every run, so it would override the `FAIL` entry that the pinned browser still needs. For the same reason, do not copy a `FAIL` entry for a bug that only a browser newer than the pinned one has: it skips a test that passes on the pinned browser. Leave it to the roll to that browser, and track it in an issue (for example #4305).
- `TestExpectations.local.json`: Use this file for local overrides and PuppeteerSharp-specific test expectations. Add entries here to skip or mark tests that fail due to .NET-specific issues or features not yet implemented. Never add entries to this file that are meant to match upstream expectations and never add entries without explicit confirmation.

### Building and Running Tests

The test projects only compile `net10.0`. Before you push a library change, also run `dotnet build lib/PuppeteerSharp/PuppeteerSharp.csproj`, which compiles `netstandard2.0` too.

When running tests, always build first and then use the `--no-build` flag to avoid rebuilding during test execution. This provides faster and more reliable test runs:
Always be explicit with the browser and protocol you want to test using ENV variables BROWSER=FIREFOX|CHROME and PROTOCOL=bidi|cdp

**IMPORTANT: Chrome should ALWAYS use CDP protocol. Firefox can use either CDP or BiDi.**

```bash
# Build the test project first with Firefox and BiDi
BROWSER=FIREFOX PROTOCOL=bidi dotnet build PuppeteerSharp.Tests/PuppeteerSharp.Tests.csproj

# Then run tests with --no-build flag
BROWSER=FIREFOX PROTOCOL=bidi dotnet test PuppeteerSharp.Tests/PuppeteerSharp.Tests.csproj --filter "FullyQualifiedName~TestName" --no-build -- NUnit.TestOutputXml=TestResults

# Chrome should ALWAYS use CDP protocol
BROWSER=CHROME PROTOCOL=cdp dotnet build PuppeteerSharp.Tests/PuppeteerSharp.Tests.csproj && BROWSER=CHROME PROTOCOL=cdp dotnet test PuppeteerSharp.Tests/PuppeteerSharp.Tests.csproj --filter "FullyQualifiedName~TestName" --no-build -- NUnit.TestOutputXml=TestResults

# Firefox should ALWAYS use bidi protocol
BROWSER=FIREFOX PROTOCOL=bidi dotnet build PuppeteerSharp.Tests/PuppeteerSharp.Tests.csproj && BROWSER=FIREFOX PROTOCOL=cdp dotnet test PuppeteerSharp.Tests/PuppeteerSharp.Tests.csproj --filter "FullyQualifiedName~TestName" --no-build -- NUnit.TestOutputXml=TestResults
```

You can switch between CDP and Bidi by changing the PuppeteerTestAttribute.IsCdp property.
You can switch between Chrome and Firefox by changing the PuppeteerTestAttribute.IsChrome property.
If you are fixing one single test, then you must run the entire test suite to confirm that you didn't break other tests.

## Testing & Debugging

When investigating flaky tests, always look for root causes (race conditions, non-deterministic ordering like ConcurrentDictionary enumeration, frame ordering assumptions) rather than skipping the test or adding it to expected failures.

### Known flake: headful Chrome quits after its last page closes

`ShouldKeepConnectedAfterTheLastPageIsClosed` can fail on headful Linux with `Failed to open a new tab` or `Target closed`. Chrome itself quits when its last window closes, so the test passes only if `NewPageAsync` reaches the browser first. Upstream Puppeteer fails the same way with the same Chrome binary, and relies on retries. Keep the test and page-close behavior as upstream has them: do not change the test, add a launch argument, or add a Linux expectation (issue #4132). Re-run the job if every retry fails.

### Known flake: Chrome can drop a click right after a cross-site navigation

`ShouldEvaluateBeforeMouseEvent` can time out on any platform. The click reaches the page before the `Runtime.callFunctionOn` that adds the listener, so the promise never resolves. Upstream Puppeteer hangs the same way with the same Chrome binary (about 1 in 10 repeats), and relies on retries. Keep the test as upstream has it: do not add a wait or an expectation (issue #4142). Re-run the job if every retry fails.

### Known flake: Chrome can hang while closing a service worker that is still starting

`ShouldCloseAServiceWorker` can time out on headless Linux, and `ShouldCloseAServiceWorkerTarget` takes the same path. `Target.closeTarget` succeeds, the worker session gets `Inspector.targetCrashed`, Puppeteer detaches it, and Chrome never sends `Target.targetDestroyed`, so `CloseAsync()` stays pending. Upstream Puppeteer hangs the same way with the same Chrome binary (7 of 600 repeats on Chrome 161.0.8219.4; PuppeteerSharp: 8 of 400). Neither hung in 1500 repeats when an evaluation on the worker ran before the close, so the trigger is a close that reaches Chrome while the worker is still starting. Keep the library and the tests as upstream has them: do not add a wait, a retry, or an expectation (issue #4161). Re-run the job if every retry fails.

### Known flake: over BiDi, Chrome can hang on a request that a worker makes while interception is on

`ShouldContinueInterceptedWorkerModuleImport` can time out with `PROTOCOL=webdriverbidi` on Chrome. The chromium-bidi mapper gets `Fetch.requestPaused` for the module from the page session before `Network.requestWillBeSent` from the worker session. It then moves the request to the worker target, which the page's intercept does not cover, so it never emits `network.beforeRequestSent` and the request stays paused. Upstream Puppeteer hangs the same way with the same Chrome and mapper (12 of 500 repeats on Chrome 161.0.8219.4 and chromium-bidi 161.0.8219-4; PuppeteerSharp: 7 of 200). Keep the library and the test as they are: do not add a wait, a retry, or an expectation (issue #4217).

### Known flake: Chrome can reject `requestDevice` for a missing user gesture

`CanBeSelected` of the Bluetooth emulation tests can fail with `Waiting for DeviceRequestPrompt failed`. The evaluation rejects first, with `SecurityError: Must be handling a user gesture to show a permission request.`, although PuppeteerSharp sends it with `userActivation` (`userGesture` over CDP), as upstream does. So no prompt is shown. Upstream Puppeteer 26.3.0 fails the same way with the same Chrome binary (4 of 150 repeats over WebDriver BiDi and 4 of 150 over CDP on Chrome 161.0.8219.4; PuppeteerSharp over BiDi: 2 to 3 of 150), and relies on retries. No failure was seen in 300 repeats when the evaluation started 300 ms later. Keep the test as upstream has it: do not add a wait or an expectation (issue #4234). Re-run the job if every retry fails.

### Known limitation: over BiDi, Chrome returns large results more slowly than upstream

Upstream runs the chromium-bidi mapper in Node. PuppeteerSharp runs it in a Chrome tab, so a large result crosses the browser twice. On a 4 CPU Linux container, a 100 MB string takes about 12 s (upstream: 2 s), and `ShouldTransfer100MbOfDataFromPage` can exceed the 14 s command timeout (issues #4217 and #4234). About 8 of the 12 s pass while Chrome delivers the CDP response to the mapper tab, so PuppeteerSharp cannot remove them. Register the `sendDebugMessage` binding only when the mapper messages are logged: with it, the mapper also formats and sends a copy of every CDP message.

### Known upstream limitation: over BiDi, same-process frames share one CDP session ID

The chromium-bidi mapper gives a same-process child frame its parent's CDP target, so `goog:cdp.getSession` returns the same ID for both. `BidiCdpSession` keeps one receiver per ID, as upstream's `bidi/CDPSession.ts` does, so only one of the frames gets the CDP events. For example, JS coverage on a page with a same-process iframe can return no entries. Upstream Puppeteer 26.3.0 does the same with Chrome 159. PuppeteerSharp requests the ID on a frame's first CDP command, so a child frame takes the events only after it sends one; upstream requests it when the frame is created. Keep the single-entry map: do not send an event to several sessions unless upstream does (issue #4169).

### Known upstream limitations of custom browser providers

`BrowserFetcher` behaves as upstream's `packages/browsers/src/install.ts` in these cases (issue #4314). Keep them: change one only when upstream does.

- A custom provider's executable path is written to `.metadata` before the download starts, and stays when that provider fails. If the default provider installs the same build, `GetExecutablePath` still returns the stored path, and the next `DownloadAsync` reports an incomplete installation. `Uninstall` removes the entry.
- A fresh installation is not checked for its executable, so a provider with a wrong path succeeds once and the next `DownloadAsync` fails.
- The archive file name is the last `/` segment of the whole URL, so a query string breaks a `.zip`, `.exe` or `.dmg` download. A `.tar.bz2` or `.tar.xz` one fails too, because `UnpackArchiveAsync` picks the format by the end of the name, case-sensitive, as upstream's `unpackArchive` does.
- An archive left by `DownloadArchiveAsync` is reused by file name, even if another provider downloaded it.
- `CanDownloadAsync` does not catch a provider's exception, while `DownloadAsync` goes on to the next provider.

## Continuous improvement

Every time you find a code style error during builds, for instance rules failures like "SA1648". Update this document to include the new rule and a brief description of how the codebase adheres to it. This will help maintain a high standard of code quality and consistency throughout the project.

### StyleCop rules turned off because of CSharpier

CSharpier owns layout, so these StyleCop layout rules are set to `none` in `lib/.editorconfig`. Do not turn them back on, and do not hand-format code to satisfy them; run `dotnet csharpier format .` instead.

- SA1003: Symbols should be spaced correctly. CSharpier breaks a cast before a wrapped operand.
- SA1009: Closing parenthesis should be spaced correctly. CSharpier puts the closing parenthesis of a wrapped argument or parameter list on its own line.
- SA1111: Closing parenthesis should be on the line of the last parameter. Same cause as SA1009.
- SA1118: Parameter should not span multiple lines. CSharpier wraps long arguments, such as lambdas and multi-line strings.
- SA1500: Braces for multi-line statements should not share a line. CSharpier writes `} while (...);`.
- SA1501: Statement should not be on a single line. CSharpier writes empty blocks such as `catch { }` on one line.
- SA1502: Element should not be on a single line. CSharpier writes empty bodies as `{ }`.
- SA1504: All accessors should be single-line or multi-line. CSharpier collapses short accessors.
- SA1513: Closing brace should be followed by a blank line. CSharpier controls the blank lines around wrapped expressions and patterns.
- SA1515: Single-line comment should be preceded by a blank line. CSharpier removes blank lines inside attribute lists.
- SA1516: Elements should be separated by a blank line. CSharpier removes blank lines between accessors.

Rules that stay on and that CSharpier output still meets:

- SA1507: Code should not contain multiple blank lines in a row. CSharpier collapses them, so a double blank line means the file was not formatted.
- SA1116: Parameters should begin on the line after the declaration when they span multiple lines. Do not put a `#pragma` inside a parameter list, because CSharpier then keeps the list as written. Put the `#pragma warning disable` before the member instead.

### Analyzer rules

- SA1214: Readonly fields should appear before non-readonly fields. Declare a new lock or collection with the other `readonly` fields, not next to the mutable field it protects.
- CA2000: Dispose objects before losing scope. It also applies to test code. Declare disposable test doubles with `using`. When ownership moves to another object or something else ends the object's lifetime (for example a `CdpBrowser` created on a test connection that is disposed on its own), wrap the allocation in `#pragma warning disable CA2000` and `restore`, with a comment explaining why, in one shared helper if several tests need it.
