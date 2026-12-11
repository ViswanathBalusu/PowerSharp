// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// Runs the published browser-wasm smoke app (tests/PowerSharp.Smoke.Browser, T02.05.06, FR-PLT-015) in a headless Chromium and
// decides the result from the page console: the job passes only when the console shows "SMOKE DONE PASS" and "SMOKE no-threads PASS".
//
// No npm package is used (spec 02 section 2.4 confines npm to apps/web): this file needs Node.js 22 or newer, whose built-in
// http, child_process and WebSocket do everything, and speaks the Chrome DevTools Protocol to the browser itself.
//
//   dotnet publish tests/PowerSharp.Smoke.Browser -c Release
//   node tests/PowerSharp.Smoke.Browser/run-headless.mjs [options]
//
// Options (every option has an environment variable; the option wins):
//   --app <dir>        folder to serve: the wwwroot folder of the publish output
//                      (default tests/PowerSharp.Smoke.Browser/bin/Release/net10.0/publish/wwwroot)
//   --browser <file>   chrome-headless-shell or Chrome / Chromium executable        (POWERSHARP_SMOKE_BROWSER)
//   --timeout <ms>     give up after this long, default 180000                        (POWERSHARP_SMOKE_TIMEOUT_MS)
//   --require          a missing browser or app is a failure, not a skip              (POWERSHARP_SMOKE_REQUIRE=1, and CI=true)
//   --fixture          negative control: load the page with --fixture-start-thread, which adds a step that starts a Thread;
//                      the run must FAIL with a "fixture-start-thread FAIL" line (a green scenario is then the error)
//   --log <file>       also write every console line of the page to this file
//   --no-sandbox       start the browser without its sandbox (always on when CI=true: the runner images restrict user namespaces)
//
// The browser comes from the Chrome for Testing pin of chrome-for-testing.json next to this file (the weekly workflow downloads
// and verifies it; for a local run download the "chrome-headless-shell" zip of your platform from the pinned URL, check its SHA-256
// against the pin, unpack it outside the repository and pass the executable with --browser).
//
// Exit code: 0 passed, 1 failed (or, with --fixture, the negative control did not fail as expected), 77 skipped (browser or app
// not found, and --require not given). A skip prints one "SMOKE SKIPPED <reason>" line.

import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createReadStream, existsSync, mkdtempSync, rmSync, statSync, writeFileSync, appendFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { dirname, extname, join, normalize, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const EXIT_PASSED = 0;
const EXIT_FAILED = 1;
const EXIT_SKIPPED = 77;

const here = dirname(fileURLToPath(import.meta.url));

function parseArguments(argv) {
    const options = {
        app: process.env.POWERSHARP_SMOKE_APP ?? join(here, 'bin', 'Release', 'net10.0', 'publish', 'wwwroot'),
        browser: process.env.POWERSHARP_SMOKE_BROWSER ?? '',
        timeoutMs: Number(process.env.POWERSHARP_SMOKE_TIMEOUT_MS ?? 180000),
        require: process.env.POWERSHARP_SMOKE_REQUIRE === '1' || process.env.CI === 'true',
        fixture: false,
        log: '',
        noSandbox: process.env.CI === 'true',
    };
    for (let i = 0; i < argv.length; i++) {
        const name = argv[i];
        const value = () => {
            if (i + 1 >= argv.length) {
                throw new Error(`Option ${name} needs a value.`);
            }
            return argv[++i];
        };
        switch (name) {
            case '--app': options.app = value(); break;
            case '--browser': options.browser = value(); break;
            case '--timeout': options.timeoutMs = Number(value()); break;
            case '--log': options.log = value(); break;
            case '--require': options.require = true; break;
            case '--fixture': options.fixture = true; break;
            case '--no-sandbox': options.noSandbox = true; break;
            default: throw new Error(`Unknown option ${name}.`);
        }
    }
    if (!Number.isFinite(options.timeoutMs) || options.timeoutMs <= 0) {
        throw new Error('The timeout must be a positive number of milliseconds.');
    }
    return options;
}

function skipOrFail(options, reason) {
    if (options.require) {
        console.log(`SMOKE FAILED ${reason}`);
        return EXIT_FAILED;
    }
    console.log(`SMOKE SKIPPED ${reason}`);
    return EXIT_SKIPPED;
}

const mimeTypes = {
    '.html': 'text/html; charset=utf-8',
    '.js': 'text/javascript; charset=utf-8',
    '.mjs': 'text/javascript; charset=utf-8',
    '.json': 'application/json; charset=utf-8',
    '.wasm': 'application/wasm',
    '.map': 'application/json; charset=utf-8',
    '.css': 'text/css; charset=utf-8',
};

/** Serves a folder on 127.0.0.1 with the content types a WebAssembly app needs; no directory listing, no path outside the folder. */
async function startStaticServer(root) {
    const rootPath = resolve(root);
    const server = createServer((request, response) => {
        let pathname;
        try {
            pathname = decodeURIComponent(new URL(request.url ?? '/', 'http://localhost').pathname);
        } catch {
            response.writeHead(400).end();
            return;
        }
        if (pathname.endsWith('/')) {
            pathname += 'index.html';
        }
        const file = normalize(join(rootPath, pathname));
        if (file !== rootPath && !file.startsWith(rootPath + sep)) {
            response.writeHead(403).end();
            return;
        }
        let info;
        try {
            info = statSync(file);
        } catch {
            response.writeHead(404).end();
            return;
        }
        if (!info.isFile()) {
            response.writeHead(404).end();
            return;
        }
        response.writeHead(200, {
            'Content-Type': mimeTypes[extname(file).toLowerCase()] ?? 'application/octet-stream',
            'Content-Length': info.size,
            'Cache-Control': 'no-store',
        });
        createReadStream(file).pipe(response);
    });
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    return { server, port: server.address().port };
}

/** Starts the browser with a DevTools port and resolves with the HTTP endpoint of that port. */
async function startBrowser(options, userDataDir) {
    const args = [
        '--headless',
        '--remote-debugging-port=0',
        `--user-data-dir=${userDataDir}`,
        '--disable-gpu',
        '--disable-extensions',
        '--disable-background-networking',
        '--disable-component-update',
        '--no-first-run',
        '--no-default-browser-check',
        '--mute-audio',
    ];
    if (options.noSandbox) {
        args.push('--no-sandbox');
    }
    args.push('about:blank');
    const child = spawn(options.browser, args, { stdio: ['ignore', 'ignore', 'pipe'] });
    let stderr = '';
    const endpoint = await new Promise((resolveEndpoint, rejectEndpoint) => {
        const timer = setTimeout(() => rejectEndpoint(new Error(`The browser did not report a DevTools port within 30 s. stderr: ${stderr.slice(-500)}`)), 30000);
        child.on('error', (error) => { clearTimeout(timer); rejectEndpoint(error); });
        child.on('exit', (code) => { clearTimeout(timer); rejectEndpoint(new Error(`The browser exited with code ${code} before it was ready. stderr: ${stderr.slice(-500)}`)); });
        child.stderr.on('data', (chunk) => {
            stderr += chunk.toString();
            const match = /DevTools listening on ws:\/\/([\d.]+:\d+)\//.exec(stderr);
            if (match) {
                clearTimeout(timer);
                resolveEndpoint(match[1]);
            }
        });
    });
    return { child, endpoint };
}

/** A minimal DevTools Protocol client over the global WebSocket of Node.js. */
async function connect(webSocketUrl) {
    const socket = new WebSocket(webSocketUrl);
    await new Promise((resolveOpen, rejectOpen) => {
        socket.addEventListener('open', resolveOpen, { once: true });
        socket.addEventListener('error', () => rejectOpen(new Error(`Cannot connect to ${webSocketUrl}.`)), { once: true });
    });
    let nextId = 1;
    const pending = new Map();
    const listeners = [];
    socket.addEventListener('message', (event) => {
        const message = JSON.parse(String(event.data));
        if (message.id !== undefined) {
            const waiter = pending.get(message.id);
            pending.delete(message.id);
            if (waiter) {
                if (message.error) {
                    waiter.reject(new Error(`${waiter.method}: ${message.error.message}`));
                } else {
                    waiter.resolve(message.result);
                }
            }
        } else {
            for (const listener of listeners) {
                listener(message);
            }
        }
    });
    return {
        send(method, params = {}) {
            const id = nextId++;
            socket.send(JSON.stringify({ id, method, params }));
            return new Promise((resolveCall, rejectCall) => pending.set(id, { method, resolve: resolveCall, reject: rejectCall }));
        },
        onEvent(listener) { listeners.push(listener); },
        close() { socket.close(); },
    };
}

function remoteObjectText(argument) {
    if (argument.value !== undefined) {
        return typeof argument.value === 'string' ? argument.value : JSON.stringify(argument.value);
    }
    return argument.description ?? argument.type;
}

async function main() {
    const options = parseArguments(process.argv.slice(2));

    if (typeof WebSocket === 'undefined') {
        console.log(`SMOKE FAILED Node.js ${process.version} has no global WebSocket; use Node.js 22 or newer.`);
        return EXIT_FAILED;
    }
    if (options.browser === '') {
        return skipOrFail(options, 'no browser: pass --browser <chrome-headless-shell> or set POWERSHARP_SMOKE_BROWSER (see the header of run-headless.mjs).');
    }
    if (!existsSync(options.browser)) {
        return skipOrFail(options, `the browser '${options.browser}' does not exist.`);
    }
    if (!existsSync(join(options.app, 'index.html'))) {
        return skipOrFail(options, `no published app in '${options.app}': run 'dotnet publish tests/PowerSharp.Smoke.Browser -c Release' first.`);
    }

    const lines = [];
    const record = (text) => {
        lines.push(text);
        console.log(text.startsWith('SMOKE ') ? text : `[page] ${text}`);
        if (options.log) {
            appendFileSync(options.log, `${text}\n`);
        }
    };
    if (options.log) {
        writeFileSync(options.log, '');
    }

    const { server, port } = await startStaticServer(options.app);
    const userDataDir = mkdtempSync(join(tmpdir(), 'powersharp-smoke-browser-'));
    let browser;
    let client;
    try {
        browser = await startBrowser(options, userDataDir);
        const targets = await (await fetch(`http://${browser.endpoint}/json/list`)).json();
        const page = targets.find((target) => target.type === 'page');
        if (!page) {
            throw new Error('The browser has no page target.');
        }
        client = await connect(page.webSocketDebuggerUrl);

        let finish;
        const finished = new Promise((resolveFinished) => { finish = resolveFinished; });
        client.onEvent((message) => {
            if (message.method === 'Runtime.consoleAPICalled') {
                const text = message.params.args.map(remoteObjectText).join(' ');
                for (const line of text.split(/\r?\n/)) {
                    record(line);
                    if (/^SMOKE DONE (PASS|FAIL)\b/.test(line)) {
                        finish();
                    }
                }
            } else if (message.method === 'Runtime.exceptionThrown') {
                const details = message.params.exceptionDetails;
                record(`PAGE EXCEPTION ${details.exception?.description ?? details.text}`);
            } else if (message.method === 'Log.entryAdded' && message.params.entry.level === 'error') {
                record(`PAGE ERROR ${message.params.entry.text} ${message.params.entry.url ?? ''}`.trim());
            }
        });
        await client.send('Runtime.enable');
        await client.send('Log.enable');
        await client.send('Page.enable');

        const query = options.fixture ? '?arg=--fixture-start-thread' : '';
        const url = `http://127.0.0.1:${port}/index.html${query}`;
        console.log(`Loading ${url} in ${options.browser}`);
        await client.send('Page.navigate', { url });

        let timer;
        const timedOut = new Promise((resolveTimeout) => { timer = setTimeout(() => resolveTimeout('timeout'), options.timeoutMs); });
        const browserExited = new Promise((resolveExit) => browser.child.once('exit', () => resolveExit('exit')));
        const outcome = await Promise.race([finished.then(() => 'done'), timedOut, browserExited]);
        clearTimeout(timer);

        if (outcome === 'timeout') {
            console.log(`SMOKE FAILED no "SMOKE DONE" line within ${options.timeoutMs} ms.`);
            return EXIT_FAILED;
        }
        if (outcome === 'exit') {
            console.log('SMOKE FAILED the browser exited before the scenario finished.');
            return EXIT_FAILED;
        }

        const passed = lines.some((line) => line === 'SMOKE DONE PASS');
        const noThreadsPassed = lines.some((line) => /^SMOKE no-threads PASS \d+$/.test(line));
        const failLine = lines.find((line) => /^SMOKE \S+ FAIL /.test(line));

        if (options.fixture) {
            // Negative control: starting a thread in the single-threaded runtime must break the run, and it must break it in the step
            // that starts the thread, not because the runtime could not be loaded.
            if (!passed && /^SMOKE fixture-start-thread FAIL PlatformNotSupportedException/.test(failLine ?? '')) {
                console.log('SMOKE FIXTURE OK the run failed in fixture-start-thread, as required.');
                return EXIT_PASSED;
            }
            console.log(`SMOKE FIXTURE FAILED the run was expected to fail in fixture-start-thread with PlatformNotSupportedException, but: ${failLine ?? (passed ? 'SMOKE DONE PASS' : 'no FAIL line')}`);
            return EXIT_FAILED;
        }

        if (!passed) {
            console.log(`SMOKE FAILED ${failLine ?? 'the console shows SMOKE DONE FAIL'}`);
            return EXIT_FAILED;
        }
        if (!noThreadsPassed) {
            console.log('SMOKE FAILED "SMOKE DONE PASS" without "SMOKE no-threads PASS": the no-thread step did not run.');
            return EXIT_FAILED;
        }
        console.log('SMOKE BROWSER PASS');
        return EXIT_PASSED;
    } catch (error) {
        console.log(`SMOKE FAILED ${error instanceof Error ? error.message : String(error)}`);
        return EXIT_FAILED;
    } finally {
        client?.close();
        if (browser) {
            browser.child.kill();
        }
        server.close();
        server.closeAllConnections();
        // The browser may still hold files for a moment; a leftover temporary profile must not change the result.
        try {
            rmSync(userDataDir, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
        } catch {
            // Ignored on purpose.
        }
    }
}

process.exitCode = await main();
