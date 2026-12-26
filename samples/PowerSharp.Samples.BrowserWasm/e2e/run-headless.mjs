// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// Drives the published browser sample in a headless Chromium (FR-ENH-320, TR-ENH-019): it opens a deck, waits for the pictures of the slides, saves the PDF and looks at the
// file. It also opens a file that is no deck, and fails when the page asks a server for anything after it has started. No npm package is used; it needs Node.js 22 or newer.
//
//   dotnet publish samples/PowerSharp.Samples.BrowserWasm -c Release
//   dotnet run --project samples/PowerSharp.Samples.MarkdownToDeck -c Release -- <folder>
//   node samples/PowerSharp.Samples.BrowserWasm/e2e/run-headless.mjs --deck <folder>/plan.pptx --browser <chrome-headless-shell>
//
// Options:
//   --deck <file>      the PPTX file to open
//   --browser <file>   chrome-headless-shell or Chrome / Chromium executable (POWERSHARP_SMOKE_BROWSER); see tests/PowerSharp.Smoke.Browser/chrome-for-testing.json
//   --app <dir>        folder to serve (default: the wwwroot folder of the publish output)
//   --picture <file>   also write a picture of the page with the slides
//   --timeout <ms>     the longest wait for one step, default 120000
//   --no-sandbox       start the browser without its sandbox (always on when CI=true)
//
// Exit code: 0 passed, 1 failed.

import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { connect, startBrowser, startStaticServer } from '../../../tests/PowerSharp.Smoke.Browser/headless.mjs';

const { values: options } = parseArgs({
    options: {
        deck: { type: 'string' },
        browser: { type: 'string', default: process.env.POWERSHARP_SMOKE_BROWSER ?? '' },
        app: { type: 'string', default: join(dirname(fileURLToPath(import.meta.url)), '..', 'bin', 'Release', 'net10.0', 'publish', 'wwwroot') },
        picture: { type: 'string' },
        timeout: { type: 'string', default: '120000' },
        'no-sandbox': { type: 'boolean', default: process.env.CI === 'true' },
    },
});

function check(condition, message) {
    if (!condition) {
        throw new Error(message);
    }
}

/** Asks again and again until the answer is something. */
async function until(what, ask) {
    const end = Date.now() + Number(options.timeout);
    for (;;) {
        const answer = await ask();
        if (answer) {
            return answer;
        }
        check(Date.now() < end, `Waited too long for ${what}.`);
        await new Promise((next) => setTimeout(next, 100));
    }
}

async function drive(page, folder, port) {
    const requests = [];
    const failures = [];
    page.onEvent(({ method, params }) => {
        if (method === 'Network.requestWillBeSent') {
            requests.push(params.request.url);
        } else if (method === 'Runtime.exceptionThrown') {
            failures.push(params.exceptionDetails.exception?.description ?? params.exceptionDetails.text);
        }
    });
    const evaluate = async (expression) => {
        const { result, exceptionDetails } = await page.send('Runtime.evaluate', { expression, returnByValue: true });
        check(exceptionDetails === undefined, exceptionDetails?.exception?.description ?? exceptionDetails?.text);
        return result.value;
    };
    const status = () => evaluate(`document.getElementById('status')?.textContent ?? ''`);
    /** Waits until the page can take a file again. */
    const isFree = async () => {
        check(failures.length === 0, failures[0]);
        return evaluate(`document.getElementById('file')?.disabled === false`);
    };
    const choose = async (file) => {
        const { root } = await page.send('DOM.getDocument');
        const { nodeId } = await page.send('DOM.querySelector', { nodeId: root.nodeId, selector: '#file' });
        await page.send('DOM.setFileInputFiles', { nodeId, files: [resolve(file)] });
        await until(`the end of ${basename(file)}`, isFree);
    };
    const slides = () => evaluate(`[...document.querySelectorAll('#slides img')].map((image) => ({ alt: image.alt, width: image.naturalWidth, height: image.naturalHeight, isDone: image.complete }))`);

    await page.send('Runtime.enable');
    await page.send('Network.enable');
    await page.send('Page.enable');
    await page.send('Browser.setDownloadBehavior', { behavior: 'allow', downloadPath: folder });
    await page.send('Page.navigate', { url: `http://127.0.0.1:${port}/index.html` });
    await until('the start of the runtime', isFree);
    check((await status()) === 'Ready', `The page started with "${await status()}".`);
    check(requests.every((url) => url.startsWith(`http://127.0.0.1:${port}/`) || /^(blob|data):/.test(url)), `The page loads from elsewhere: ${requests.join(' ')}`);
    requests.length = 0;

    await choose(options.deck);
    const shown = await until('the pictures', async () => {
        const all = await slides();
        return all.length > 0 && all.every((image) => image.isDone) ? all : null;
    });
    console.log(`BROWSER slides ${shown.length}: ${await status()}`);
    check(shown.every((image) => image.width === 480 && image.height > 0), `The pictures are not as wide as they should be: ${JSON.stringify(shown)}`);
    check(shown.every((image, index) => image.alt.startsWith(`Slide ${index + 1}`)), 'The pictures have no description.');
    if (options.picture !== undefined) {
        writeFileSync(options.picture, Buffer.from((await page.send('Page.captureScreenshot', { format: 'png' })).data, 'base64'));
    }

    const noDeck = join(folder, 'no-deck.pptx');
    writeFileSync(noDeck, 'This is no presentation.');
    await choose(noDeck);
    console.log(`BROWSER no deck: ${await status()}`);
    check((await status()).startsWith('That did not work: '), 'The page does not say that a file is no deck.');
    check((await slides()).length === shown.length, 'The deck before is gone.');

    await evaluate(`document.getElementById('pdf').click()`);
    const name = basename(options.deck).replace(/\.pptx$/i, '.pdf');
    const bytes = await until('the PDF', async () => {
        await isFree();
        return readdirSync(folder).includes(name) && readFileSync(join(folder, name));
    });
    const text = bytes.toString('latin1');
    console.log(`BROWSER pdf ${name}: ${bytes.length} bytes, ${text.slice(0, 8)}`);
    check(text.startsWith('%PDF-') && text.trimEnd().endsWith('%%EOF'), 'The file is no PDF.');

    const asked = requests.filter((url) => !/^(blob|data):/.test(url));
    check(asked.length === 0, `The page asked a server: ${asked.join(' ')}`);
}

async function main() {
    check(options.deck !== undefined && existsSync(options.deck), 'Name a PPTX file with --deck.');
    check(existsSync(options.browser), 'Name a Chromium with --browser or POWERSHARP_SMOKE_BROWSER.');
    check(existsSync(join(options.app, 'index.html')), `There is no published app in ${options.app}.`);
    const folder = mkdtempSync(join(tmpdir(), 'powersharp-browser-sample-'));
    const downloads = join(folder, 'downloads');
    mkdirSync(downloads);
    const { server, port } = await startStaticServer(options.app);
    let browser;
    let page;
    try {
        browser = await startBrowser({ browser: options.browser, noSandbox: options['no-sandbox'] }, join(folder, 'profile'));
        const targets = await (await fetch(`http://${browser.endpoint}/json/list`)).json();
        page = await connect(targets.find((target) => target.type === 'page').webSocketDebuggerUrl);
        await drive(page, downloads, port);
        console.log('BROWSER SAMPLE PASS');
    } finally {
        page?.close();
        browser?.child.kill();
        server.close();
        server.closeAllConnections();
        // The browser may still hold files for a moment; a folder that stays must not change the result.
        try {
            rmSync(folder, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
        } catch {
            // Ignored on purpose.
        }
    }
}

try {
    await main();
} catch (error) {
    console.log(`BROWSER SAMPLE FAILED ${error instanceof Error ? error.message : error}`);
    process.exitCode = 1;
}
