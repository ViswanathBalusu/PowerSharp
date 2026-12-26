// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// A static file server, a headless Chromium and a client of the Chrome DevTools Protocol, with nothing but what Node.js 22 has. Used by run-headless.mjs next to this file and by
// samples/PowerSharp.Samples.BrowserWasm/e2e/run-headless.mjs.

import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createReadStream, statSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, join, normalize, resolve, sep } from 'node:path';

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
export async function startStaticServer(root) {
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
export async function startBrowser(options, userDataDir) {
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
export async function connect(webSocketUrl) {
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
