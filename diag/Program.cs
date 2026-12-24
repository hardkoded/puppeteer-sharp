using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using PuppeteerSharp;
using PuppeteerSharp.Media;

var root = Path.GetFullPath(args[0]);
var variant = args[1];
var headless = args[2] == "headless";
const string prefix = "http://localhost:8907/";
var server = new HttpListener();
server.Prefixes.Add(prefix);
server.Start();
_ = Task.Run(async () =>
{
    while (server.IsListening)
    {
        var ctx = await server.GetContextAsync();
        var file = Path.Combine(root, ctx.Request.Url.AbsolutePath.TrimStart('/'));
        if (File.Exists(file))
        {
            ctx.Response.ContentType = file.EndsWith(".html") ? "text/html" : "image/png";
            var bytes = File.ReadAllBytes(file);
            await ctx.Response.OutputStream.WriteAsync(bytes);
        }
        else
        {
            ctx.Response.StatusCode = 404;
        }

        ctx.Response.Close();
    }
});

var buildId = variant switch
{
    "chrome159" => "159.0.8154.59",
    "chrome158" => "158.0.8127.107",
    _ => PuppeteerSharp.BrowserData.Chrome.DefaultBuildId,
};
var installed = await new BrowserFetcher().DownloadAsync(buildId);
var executable = installed.GetExecutablePath();

var extra = new List<string> { "--disable-features=OrganizerPanel" };
string[] ignored = null;
if (variant == "upstreamargs")
{
    extra.Add("--disable-crash-reporter");
    ignored = new[] { "--enable-blink-features=IdleDetection" };
}

if (variant == "nogpu")
{
    extra.Add("--disable-gpu");
}

var total = Stopwatch.StartNew();
int done = 0, hangs = 0;
while (done < 150 && hangs < 6 && total.Elapsed < TimeSpan.FromMinutes(12))
{
    var options = new LaunchOptions
    {
        HeadlessMode = headless ? HeadlessMode.True : HeadlessMode.False,
        Args = extra.ToArray(),
        ExecutablePath = executable,
    };
    if (ignored != null)
    {
        options.IgnoredDefaultArgs = ignored;
    }

    var browser = await Puppeteer.LaunchAsync(options);
    for (var round = 0; round < 3; round++)
    {
        done++;
        var context = await browser.CreateBrowserContextAsync();
        var pages = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            var page = await context.NewPageAsync();
            await page.GoToAsync(prefix + "grid.html");
            return page;
        }));

        var shots = Enumerable.Range(0, 2).Select(async i =>
        {
            var shotOptions = new ScreenshotOptions { Clip = new Clip { X = 50 * i, Y = 0, Width = 50, Height = 50 } };
            if (variant == "nobeyond")
            {
                shotOptions.CaptureBeyondViewport = false;
            }

            if (variant == "bringtofront")
            {
                await pages[i].BringToFrontAsync();
            }

            var watch = Stopwatch.StartNew();
            await pages[i].ScreenshotDataAsync(shotOptions);
            return watch.ElapsedMilliseconds;
        });

        Task<long[]> all;
        if (variant == "bringtofront")
        {
            var times = new List<long>();
            all = Task.Run(async () =>
            {
                foreach (var shot in shots)
                {
                    times.Add(await shot);
                }

                return times.ToArray();
            });
        }
        else
        {
            all = Task.WhenAll(shots.ToArray());
        }

        if (await Task.WhenAny(all, Task.Delay(20000)) != all)
        {
            hangs++;
            Console.WriteLine($"HANG iteration {done} round {round}");
            for (var i = 0; i < 2; i++)
            {
                var state = pages[i].EvaluateExpressionAsync<string>(
                    "new Promise(r => { const s = document.visibilityState + ' focus=' + document.hasFocus(); const t = setTimeout(() => r(s + ' raf=no'), 3000); requestAnimationFrame(() => { clearTimeout(t); r(s + ' raf=yes'); }); })");
                Console.WriteLine($"  page{i}: {(await Task.WhenAny(state, Task.Delay(8000)) == state ? await state : "evaluate hung")}");
            }

            // Which action releases the stuck capture?
            foreach (var i in new[] { 0, 1 })
            {
                var front = pages[i].BringToFrontAsync();
                await Task.WhenAny(front, Task.Delay(5000));
                var released = await Task.WhenAny(all, Task.Delay(5000)) == all;
                Console.WriteLine($"  bringToFront(page{i}) done={front.IsCompleted} released={released}");
                if (released)
                {
                    break;
                }
            }

            break;
        }

        await all;
        await context.CloseAsync();
    }

    var close = browser.CloseAsync();
    if (await Task.WhenAny(close, Task.Delay(10000)) != close)
    {
        browser.Process?.Kill(true);
    }
}

Console.WriteLine($"RESULT variant={variant} headless={headless} iterations={done} hangs={hangs} elapsed={total.Elapsed}");
