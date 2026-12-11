// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// Boots the single-threaded .NET WebAssembly runtime and runs Program.Main of PowerSharp.Smoke.Browser. The managed code
// writes the "SMOKE <step> PASS <ms>" lines with Console.Out, which the runtime forwards to console.log; run-headless.mjs
// reads them from the page console. The page also records the outcome in window.__smoke for debugging in a real browser.

import { dotnet } from './_framework/dotnet.js';

window.__smoke = { done: false, exitCode: null, error: null };

try {
    const runtime = await dotnet
        .withDiagnosticTracing(false)
        .withExitOnUnhandledError()
        // ?arg=--fixture-start-thread reaches Main(string[] args); run-headless.mjs --fixture uses it for the negative control.
        .withApplicationArgumentsFromQuery()
        .create();
    const exitCode = await runtime.runMain();
    window.__smoke.exitCode = exitCode;
    console.log(`SMOKE HOST exit code ${exitCode}`);
} catch (error) {
    window.__smoke.error = String(error);
    // run-headless.mjs treats this line like a failed scenario, so a crash of the runtime itself fails the job.
    console.log(`SMOKE DONE FAIL runtime error: ${String(error).replace(/\s+/g, ' ')}`);
} finally {
    window.__smoke.done = true;
}
