# PowerSharp web app

The web app of [spec 41](../../docs/spec/41-agent-host-web-app.md) section 4.13 and [ADR-0010](../../docs/spec/adr/0010-agent-host-and-web-app.md): a Svelte 5 and TypeScript single-page application that Vite builds to static files. There is no server-side rendering, no SvelteKit and no Node.js at run time; the agent server serves the built files. Routing is hash-based and written in this repository (`src/lib/router.ts`).

Node.js and npm are used only in this folder. No .NET project runs them during restore, build, test or pack, and `PowerSharp.slnx` builds on a machine without Node.js (FR-PLT-080).

## Toolchain

| What | Rule |
|---|---|
| Node.js | The LTS release in `.nvmrc` (also `engines` in `package.json`; `engine-strict` is on). |
| Packages | Exact versions in `package.json`, resolved from registry.npmjs.org only, locked in the committed `package-lock.json`. |
| Install scripts | Off (`ignore-scripts=true` in `.npmrc`). A package that needs one is not allowed. |
| Allow-list | Spec 02 section 2.4: `svelte` and `@ag-ui/client` ship; `typescript`, `vite`, `@sveltejs/vite-plugin-svelte`, `svelte-check`, `eslint` with its Svelte and TypeScript plugins, `vitest`, `@playwright/test` and `@axe-core/playwright` are development only. |
| Licenses | MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, ISC or 0BSD for the whole closure, plus MPL-2.0 and BlueOak-1.0.0 in the development closure only (D-152). |

Add a package only with `npm install --save-exact --ignore-scripts <name>@<version>`, and only when spec 02 section 2.4 names it or an approved ADR adds it.

## Commands

```bash
npm ci --ignore-scripts   # install exactly what the lock file says
npm run typecheck         # svelte-check with TypeScript strict mode
npm run lint              # eslint (TypeScript and Svelte)
npm test                  # vitest
npm run build             # static files in dist/; fails when the first page takes more than 150 KiB of script or 30 KiB of style (gzip)
npm run build:viewer      # the deck viewer of MCP Apps, written to src/PowerSharp.Mcp, where it is committed
npm run check:viewer      # fails when the committed deck viewer is not a fresh build
npm run dev               # Vite development server
npm run check             # npm policy: allow-list, licenses, install scripts, advisories, import graph; and texts outside of the message catalogs
npm run test:policy       # tests of the policy checks and of the lint rules against HTML (node --test)
npm run test:viewer       # Playwright: the committed deck viewer in a scripted host of MCP Apps; needs no server
npm run test:e2e          # Playwright: the built app against the agent server, in Chromium, Firefox and WebKit
npm run test:perf         # how fast the built app answers a person, in Chromium, one test after the other (nightly)
npm run test:interop      # the official AG-UI and A2A clients against the agent server
```

The last three start the agent server themselves, on loopback, with a scripted model (`tests/support/scriptedModel.ts`: a small server that speaks the chat-completions format, so no model and no key is needed). Before them, build the server in Release (`dotnet build apps/agent-server -c Release`, or set `AGENT_SERVER_DLL` to a published `PowerSharp.AgentServer.dll`), run `npm run build`, and once `npx --no-install playwright install chromium firefox webkit`. One engine: `npm run test:e2e -- --project=webkit`.

On a Mac where Firefox stops with "Could not find profile folder", set `CFFIXED_USER_HOME` to an empty folder.

To look at the app without a model, start `node tests/support/scriptedModel.ts --port 5301` and the agent server with `--web dist` and the settings `POWERSHARP_AGENT_SERVER_Model__Address=http://127.0.0.1:5301/v1`, `POWERSHARP_AGENT_SERVER_Model__Name=scripted` and any text as `POWERSHARP_AGENT_SERVER_Model__Key`, then open the address that the server prints. "Make me a deck", "shorter", "delete", "who is it for", "ask me", "export", "long answer", "what would you change" and "fail" have scripts.

The build writes `sbom.cdx.json` (CycloneDX 1.6 of the production closure) and `THIRD-PARTY-NOTICES.txt` into `dist/`. The same sources, lock file and Node.js version give the same bytes: the `web` workflow builds in two jobs and compares them with `scripts/compare-builds.mjs`.

After a change to `src/viewer/`, to anything that it imports, or to the lock file, run `npm run build:viewer` and commit `src/PowerSharp.Mcp/Apps/deck-viewer.html` and `src/PowerSharp.Mcp/THIRD-PARTY-NOTICES.txt` with it. The workflow fails when they are not a fresh build.

`policy/allowlist.json` is the machine-readable form of spec 02 section 2.4. `npm run check:policy` computes the production and development closures from `package-lock.json` and fails on a package outside the allow-list, a license outside the list (MPL-2.0 and BlueOak-1.0.0 are allowed in the development closure only, D-152), an install script, a version that is not exact, a package that is not from registry.npmjs.org, or a high or critical `npm audit` advisory (it needs network access; `--no-audit` skips it). `npm run check:imports` walks the imports from the shipped entry points and fails when shipped code imports a development package.

## Layout

| Path | Content |
|---|---|
| `index.html`, `src/main.ts` | Entry point; no inline script or style, so the Content-Security-Policy of spec 41 section 8.2 holds. |
| `src/App.svelte`, `src/routes/` | Sign-in, the list of decks and the page of one deck. |
| `src/styles/` | `tokens.css` has the design tokens for light and dark (FR-AGT-422), `base.css` the elements and the shared classes. |
| `src/lib/router.ts` | Hash router: pure parsing, matching and formatting, plus a thin browser binding. A fragment that is not `#/...` (for example the loopback token of FR-AGT-413) is not a route. |
| `src/lib/auth/` | Loopback token, OpenID Connect code flow with PKCE, tokens in memory. `signInSettings.ts` is the one place that knows where the authority and the client ID come from. |
| `src/lib/api/` | Client of the REST API, problem documents, pictures through `blob:` URLs, and the types of the contracts (checked against `src/lib/schemas/`). |
| `src/lib/state/` | The one state store, JSON Patch and the event stream of a workspace. Nothing else holds facts about the deck. |
| `src/lib/transport/` | `AgentTransport` with two implementations: the official AG-UI client, and a streaming `fetch` that can take its place. |
| `src/lib/i18n/` | The message catalogs and `t()`, with the locale for numbers and times (FR-AGT-421). |
| `src/lib/edits/` | The quick edits (FR-AGT-430). `operations.ts` makes the batches, `geometry.ts` moves and resizes, and `deckEditor.svelte.ts` is the one way to the server for each change of a person: one batch with the version that the person saw, and a refusal is shown with what changed meanwhile (`src/lib/state/conflicts.ts`, FR-AGT-433). |
| `src/lib/lint/`, `src/lib/versions/` | The check of the deck with its fixes, and the changes, snapshots and comparisons (FR-AGT-431, FR-AGT-432). |
| `src/lib/present/` | The slides on the full screen (FR-AGT-438). |
| `src/lib/chat/`, `markdown/`, `interactions/`, `canvas/`, `strip/`, `toolbar/`, `files/`, `exports/`, `workspaces/`, `shell/` | The parts of the page. |
| `src/viewer/` | The deck viewer of MCP Apps (spec 41 section 6.9), an entry of its own that shares the canvas, the tokens and the texts. `protocol/` speaks to the host, `data.ts` holds what it knows of the deck, and `scripts/build-viewer.mjs` puts everything into one file. It only reads. |
| `src/lib/schemas/` | JSON Schemas that the server exports (`--export-schemas`); do not edit them. |
| `tests/` | `e2e/` (flows, accessibility, keyboard), `viewer/` (the deck viewer in a scripted host), `interop/` and `support/`. |
| `dist/` | Build output, not committed. |

Rules that the lint and the tests enforce:

- Text of decks, models and other people never becomes HTML: no `{@html}`, no `innerHTML` and its relatives. The Markdown renderer builds elements and allows `https:` and `mailto:` links only.
- Nothing comes from another origin, and nothing breaks the content security policy: a violation in any end-to-end test fails it.
- Every text that a person reads comes from a catalog, and styles use the logical sides (`inline-start`, not `left`). `npm run check:messages` finds what does not.
- The app changes a deck only with operations, and never on its own: what it shows is the state and the pictures of the server. While something is dragged, only its frame moves.
- Logic lives in plain modules with unit tests under Node.js; components are tested in the browser, against the real server.

## Languages

English ships. For another language, add `src/lib/i18n/messages.<language>.json` with the same keys and `{names}`, name it in `CATALOGS` of `src/lib/i18n/t.ts` and run `npm run check:messages`; a text with a `count` is an object with the plural forms of the language. The languages of the browser choose the catalog. The locales `en-XA` (longer texts) and `ar-XB` (from right to left) show what is not in a catalog and what does not fit; the browser tests use both. Requests to the agent (`src/lib/lint/fixRequests.v1.ts`) are read by a model and stay English.

## License

MIT, like the rest of the repository. The built files contain compiled Svelte code (MIT); the third-party notices file that the build writes into its output is T41.09.04.
