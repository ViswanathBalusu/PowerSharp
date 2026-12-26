// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// The page of the sample. It starts the .NET WebAssembly runtime and runs the program once for each step (see Program.cs). Files go through the file system that the runtime
// has in memory, `Module.FS` of Emscripten.

import { dotnet } from './_framework/dotnet.js';

const input = document.getElementById('file');
const pdf = document.getElementById('pdf');
const status = document.getElementById('status');
const list = document.getElementById('slides');

let errors = [];
let name = 'deck';

const runtime = await dotnet
    .withDiagnosticTracing(false)
    .withModuleConfig({ printErr: (line) => errors.push(line) })
    .create();
const files = runtime.Module.FS;

/** Runs one step of the program, and throws what it wrote as an error. */
async function run(...args) {
    errors = [];
    const code = await runtime.runMain(undefined, args);
    if (code !== 0) {
        throw new Error(errors.join('\n') || `The program ended with ${code}.`);
    }
}

/** Takes a file out of the memory of the runtime as something that the page can show or save. */
function take(path, type) {
    const url = URL.createObjectURL(new Blob([files.readFile(path)], { type }));
    files.unlink(path);
    return url;
}

/** There is one thread, so the page can only draw between two steps. */
const letThePageDraw = () => new Promise((resolve) => setTimeout(resolve));

function clear() {
    for (const image of list.querySelectorAll('img')) {
        URL.revokeObjectURL(image.src);
    }
    list.replaceChildren();
}

async function open(file) {
    status.textContent = `Opening ${file.name}…`;
    await letThePageDraw();
    files.writeFile('/deck.pptx', new Uint8Array(await file.arrayBuffer()));
    try {
        await run('open', '/deck.pptx', '/titles.txt');
    } finally {
        files.unlink('/deck.pptx');
    }
    clear();
    name = file.name.replace(/\.pptx$/i, '');
    // Every line has an end, the last one too.
    const titles = files.readFile('/titles.txt', { encoding: 'utf8' }).split('\n').slice(0, -1);
    for (const [index, title] of titles.entries()) {
        status.textContent = `Drawing slide ${index + 1} of ${titles.length}…`;
        await letThePageDraw();
        await run('slide', String(index + 1), '/slide.png');
        const image = document.createElement('img');
        image.src = take('/slide.png', 'image/png');
        image.alt = title === '' ? `Slide ${index + 1}` : `Slide ${index + 1}: ${title}`;
        const item = document.createElement('li');
        item.append(image);
        list.append(item);
    }
    status.textContent = titles.length === 1 ? '1 slide' : `${titles.length} slides`;
}

async function save() {
    const before = status.textContent;
    status.textContent = 'Writing the PDF…';
    await letThePageDraw();
    await run('pdf', '/deck.pdf');
    const link = document.createElement('a');
    link.href = take('/deck.pdf', 'application/pdf');
    link.download = `${name}.pdf`;
    link.click();
    // The browser has begun to read the file by then.
    setTimeout(() => URL.revokeObjectURL(link.href), 60_000);
    status.textContent = before;
}

/** Does one thing at a time, and says what went wrong. */
async function work(action) {
    input.disabled = true;
    pdf.disabled = true;
    try {
        await action();
    } catch (error) {
        status.textContent = `That did not work: ${error instanceof Error ? error.message : error}`;
    } finally {
        input.disabled = false;
        pdf.disabled = list.childElementCount === 0;
    }
}

input.addEventListener('change', () => {
    const [file] = input.files;
    if (file !== undefined) {
        void work(() => open(file));
    }
});
pdf.addEventListener('click', () => void work(save));

await work(async () => {
    await run('license', '/OFL.txt');
    document.getElementById('license').href = take('/OFL.txt', 'text/plain');
    status.textContent = 'Ready';
});
