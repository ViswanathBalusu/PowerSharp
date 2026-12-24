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
npm run build             # static files in dist/
npm run dev               # Vite development server
npm run check             # npm policy: allow-list, licenses, install scripts, advisories, import graph
npm run test:policy       # tests of the policy checks and of the lint rules against HTML (node --test)
npm run test:e2e          # Playwright: the built app against the agent server, in Chromium, Firefox and WebKit
npm run test:interop      # the official AG-UI and A2A clients against the agent server
```

The last two start the agent server themselves, on loopback, with a scripted model (`tests/support/scriptedModel.ts`: a small server that speaks the chat-completions format, so no model and no key is needed). Before them, build the server in Release (`dotnet build apps/agent-server -c Release`, or set `AGENT_SERVER_DLL` to a published `PowerSharp.AgentServer.dll`), run `npm run build`, and once `npx --no-install playwright install chromium firefox webkit`. One engine: `npm run test:e2e -- --project=webkit`.

To look at the app without a model, start `node tests/support/scriptedModel.ts --port 5301` and the agent server with `--web dist` and the settings `POWERSHARP_AGENT_SERVER_Model__Address=http://127.0.0.1:5301/v1`, `POWERSHARP_AGENT_SERVER_Model__Name=scripted` and any text as `POWERSHARP_AGENT_SERVER_Model__Key`, then open the address that the server prints. "Make me a deck", "shorter", "delete", "who is it for", "ask me", "export", "long answer", "what would you change" and "fail" have scripts.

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
| `src/lib/chat/`, `markdown/`, `interactions/`, `canvas/`, `strip/`, `toolbar/`, `files/`, `exports/`, `workspaces/`, `shell/` | The parts of the page. |
| `src/lib/schemas/` | JSON Schemas that the server exports (`--export-schemas`); do not edit them. |
| `tests/` | `e2e/` (flows, accessibility, keyboard), `interop/` and `support/`. |
| `dist/` | Build output, not committed. |

Rules that the lint and the tests enforce:

- Text of decks, models and other people never becomes HTML: no `{@html}`, no `innerHTML` and its relatives. The Markdown renderer builds elements and allows `https:` and `mailto:` links only.
- Nothing comes from another origin, and nothing breaks the content security policy: a violation in any end-to-end test fails it.
- Logic lives in plain modules with unit tests under Node.js; components are tested in the browser, against the real server.

## License

MIT, like the rest of the repository. The built files contain compiled Svelte code (MIT); the third-party notices file that the build writes into its output is T41.09.04.
