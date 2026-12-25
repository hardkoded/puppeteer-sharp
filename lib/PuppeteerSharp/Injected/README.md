# Injected

`injected.js` is the script upstream Puppeteer builds from `packages/puppeteer-core/src/injected/injected.ts`.
Do not edit it by hand. To bring in an upstream change, build the whole file again.

In a [Puppeteer](https://github.com/puppeteer/puppeteer) checkout, use the esbuild options of the
`generate:injected` task in `packages/puppeteer-core/Herebyfile.mjs`. Run this from `packages/puppeteer-core`,
with the esbuild version from upstream's root `package.json`:

```bash
npx esbuild src/injected/injected.ts --bundle --format=cjs --target=chrome125,firefox125 --minify --legal-comments=none --outfile=<puppeteer-sharp>/lib/PuppeteerSharp/Injected/injected.js
```

The C# code calls the script's exports by name, so check the callers when an export changes.

The current file was built from upstream commit `bc9321a`.
