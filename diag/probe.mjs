import http from 'node:http';
import {readFileSync, existsSync} from 'node:fs';
import path from 'node:path';
import puppeteer from 'puppeteer';
import {Browser, detectBrowserPlatform, install} from '@puppeteer/browsers';

const [root, variant, mode] = process.argv.slice(2);
const server = http.createServer((req, res) => {
  const file = path.join(root, new URL(req.url, 'http://x').pathname);
  if (!existsSync(file)) {
    res.statusCode = 404;
    return res.end();
  }
  res.setHeader('content-type', file.endsWith('.html') ? 'text/html' : 'image/png');
  res.end(readFileSync(file));
});
await new Promise(resolve => server.listen(8907, resolve));
const url = 'http://localhost:8907/grid.html';

const sleep = ms => new Promise(r => setTimeout(() => r('timeout'), ms).unref());
const headless = variant === 'shell' ? 'shell' : mode === 'headless';
// The launch arguments of upstream's own test runner.
const args = ['--force-device-scale-factor=1', '--disable-features=OrganizerPanel'];

// chrome160 is the build upstream's main branch pins.
let executablePath;
if (variant === 'chrome160') {
  const installed = await install({
    browser: Browser.CHROME,
    buildId: '160.0.8195.19',
    cacheDir: path.resolve('.cache'),
    platform: detectBrowserPlatform(),
  });
  executablePath = installed.executablePath;
}

const start = Date.now();
let done = 0;
let hangs = 0;
let firstHangs = 0;
let launches = 0;
while (done < 150 && hangs < 6 && Date.now() - start < 8 * 60_000) {
  const browser = await puppeteer.launch({headless, args, executablePath});
  if (launches === 0) {
    console.log(`VERSION ${await browser.version()}`);
  }
  launches++;
  for (let round = 0; round < 3; round++) {
    done++;
    const context = await browser.createBrowserContext();
    const pages = await Promise.all(
      [0, 1].map(async () => {
        const page = await context.newPage();
        await page.goto(url);
        return page;
      }),
    );
    const shoot = i => {
      const options = {clip: {x: 50 * i, y: 0, width: 50, height: 50}};
      if (variant === 'nobeyond') {
        options.captureBeyondViewport = false;
      }
      return pages[i].screenshot(options);
    };
    let all;
    if (variant === 'bringtofront') {
      all = (async () => {
        for (const i of [0, 1]) {
          await pages[i].bringToFront();
          await shoot(i);
        }
      })();
    } else {
      all = Promise.all([shoot(0), shoot(1)]);
    }
    if ((await Promise.race([all.then(() => 'ok'), sleep(20_000)])) !== 'ok') {
      hangs++;
      firstHangs += round === 0 ? 1 : 0;
      console.log(`HANG iteration ${done} round ${round}`);
      for (const [i, page] of pages.entries()) {
        const state = await Promise.race([page.evaluate(() => document.visibilityState), sleep(5000)]);
        console.log(`  page${i}: ${state}`);
      }
      await pages[0].bringToFront();
      console.log(`  released by bringToFront: ${(await Promise.race([all.then(() => 'ok'), sleep(5000)])) === 'ok'}`);
      break;
    }
    await context.close();
  }
  if ((await Promise.race([browser.close().then(() => 'ok'), sleep(10_000)])) !== 'ok') {
    browser.process()?.kill();
  }
}
console.log(`RESULT variant=${variant} mode=${mode} iterations=${done} hangs=${hangs} firstRoundHangs=${firstHangs} launches=${launches}`);
process.exit(0);
