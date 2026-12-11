# PowerSharp web app

The web app of [spec 41](../../docs/spec/41-agent-host-web-app.md) section 4.13 and [ADR-0010](../../docs/spec/adr/0010-agent-host-and-web-app.md): a Svelte 5 and TypeScript single-page application that Vite builds to static files. There is no server-side rendering, no SvelteKit and no Node.js at run time; the agent server serves the built files. Routing is hash-based and written in this repository (`src/lib/router.ts`).

Node.js and npm are used only in this folder. No .NET project runs them during restore, build, test or pack, and `PowerSharp.slnx` builds on a machine without Node.js (FR-PLT-080).

## Toolchain

| What | Rule |
|---|---|
| Node.js | The LTS release in `.nvmrc` (also `engines` in `package.json`; `engine-strict` is on). |
| Packages | Exact versions in `package.json`, resolved from registry.npmjs.org only, locked in the committed `package-lock.json`. |
| Install scripts | Off (`ignore-scripts=true` in `.npmrc`). A package that needs one is not allowed. |
| Allow-list | Spec 02 section 2.4: `svelte` ships; `typescript`, `vite`, `@sveltejs/vite-plugin-svelte`, `svelte-check`, `eslint` with its Svelte and TypeScript plugins, and `vitest` are development only. |
| Licenses | MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, ISC or 0BSD (the policy check is T41.09.02). |

Add a package only with `npm install --save-exact --ignore-scripts <name>@<version>`, and only when spec 02 section 2.4 names it or an approved ADR adds it.

## Commands

```bash
npm ci --ignore-scripts   # install exactly what the lock file says
npm run typecheck         # svelte-check with TypeScript strict mode
npm run lint              # eslint (TypeScript and Svelte)
npm test                  # vitest
npm run build             # static files in dist/
npm run dev               # Vite development server
```

## Layout

| Path | Content |
|---|---|
| `index.html`, `src/main.ts` | Entry point; no inline script or style, so the Content-Security-Policy of spec 41 section 8.2 holds. |
| `src/App.svelte` | Application shell. |
| `src/lib/router.ts` | Hash router: pure parsing, matching and formatting, plus a thin browser binding. A fragment that is not `#/...` (for example the loopback token of FR-AGT-413) is not a route. |
| `src/app.css` | Design tokens as CSS custom properties (FR-AGT-422). |
| `dist/` | Build output, not committed. |

The policy checks, workflow, reproducible build, SBOM and third-party notices are later tasks of story S41.09 (T41.09.02 to T41.09.04).

## License

MIT, like the rest of the repository. The built files contain compiled Svelte code (MIT); the third-party notices file that the build writes into its output is T41.09.04.
