# 00. Overview, goals and milestones

Status: Draft 0.1 · Area code: GEN · Epic: [E00](../backlog/E00-program-setup.md) · Depends on: none

## 1. Product definition

PowerSharp is an AI-first library that lets .NET 10 applications and AI agents create, read, modify, convert and render presentations without Microsoft Office, on every platform .NET 10 supports. The feature target is the public feature surface of Aspose.Slides for .NET 26.11 (inventoried in [research](../research/aspose-slides-inspection/README.md)), reached through PowerSharp's own API and implemented from public standards.

AI-first means three things:

1. Every capability is reachable by an agent through stable element addresses, token-budgeted deck representations, and validated, atomic, reversible JSON operations, with lint findings and vision renders that let an agent check its own work ([38](38-ai-agent-interface.md)).
2. Model-powered features (generation, alt text, notes, translation, review, Q&A) ship as an optional package on caller-supplied `Microsoft.Extensions.AI` clients, an MCP server exposes PowerSharp to any agent ([39](39-ai-services-mcp.md)), and an agent host serves the same deck agent to people and to other agents through the open agent protocols, with a web app on top ([41](41-agent-host-web-app.md)).
3. The backlog is written so AI coding agents can implement it task by task ([backlog](../backlog/README.md)).

Package identity: NuGet `PowerSharp` (document core) plus component packages listed in [01-architecture](01-architecture.md#3-module-map). Root namespace `PowerSharp`. License: MIT ([ADR-0009](adr/0009-mit-license.md)).

### 1.1 Parity is the floor, not the goal

PowerSharp is not a re-implementation of another product. The inventoried Aspose.Slides surface sets the minimum, so users migrating from it lose nothing. Beyond that floor PowerSharp aims to be better where today's AI and platform capabilities allow:

- AI-first agent interface and AI services ([38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)), and an agent workspace: a web app in which a person builds and changes decks with an agent, with the same agent reachable over AG-UI, A2A and MCP ([41](41-agent-host-web-app.md)).
- Current standards by policy: PDF 2.0, PDF/A-4, PDF/UA-2, Unicode 17, PNG 3rd edition, variable and color fonts, MCP 2026-07-28, A2A 1.0, AG-UI 1.0 and A2UI 1.0 ([ADR-0008](adr/0008-latest-standards-policy.md)).
- Enhancements that no presentation library offers as a whole: deck diff and merge, deck-as-code text format, template data binding, Markdown-to-deck, document inspector and sanitization, brand kits, slide-size reflow, RTL mirroring and XLIFF localization, C2PA content provenance and AI-disclosure marking, SARIF reports, security scanning ([40](40-enhancements.md)).
- Engineering qualities: NativeAOT, WASM, deterministic output, streaming, no 40 MB native dependency, fuzzed parsers, OpenTelemetry.

## 2. Goals

| ID | Goal | Measured by |
|---|---|---|
| G1 | Lossless PPTX round-trip: load and save without changing what PowerPoint shows, including parts PowerSharp does not understand | Round-trip corpus: 100% of files open in PowerPoint without repair; zero semantic XML diffs outside documented normalizations ([36](36-testing-conformance.md)) |
| G2 | Feature coverage of the inventoried surface | Coverage matrices: every inventoried public type mapped; ≥ 95% of P0+P1 requirements done at 1.0 |
| G3 | High-fidelity rendering to raster, PDF, XPS and SVG | Visual corpus vs PowerPoint reference renders: median SSIM ≥ 0.97, p05 ≥ 0.92 at 1.0 ([36](36-testing-conformance.md)) |
| G4 | Runs everywhere .NET 10 runs, with no native dependency required | CI matrix green on every RID in [02](02-platform-build-packaging.md#3-platform-matrix), managed backend only |
| G5 | Only .NET and Microsoft-published .NET packages at runtime | Package dependency audit in CI ([02](02-platform-build-packaging.md#2-dependency-policy)) |
| G6 | Fast enough to replace Aspose.Slides in batch servers | Benchmark suite targets in [35](35-nfr-performance.md) |
| G7 | NativeAOT and trimming compatible | Zero AOT/trim warnings; AOT smoke tests on every desktop/server RID |
| G8 | Safe on hostile input | Fuzzing with no crashes or unbounded resource use; limits in [05](05-diagnostics-limits-resources.md) |
| G9 | AI-first: agents can do everything the API can | Every area's capabilities have operations ([38](38-ai-agent-interface.md)); agent task suite (create, edit, fix-lint, translate scenarios) passes with a scripted model; MCP conformance suite green ([39](39-ai-services-mcp.md)) |
| G10 | Better than parity | Every P0/P1 enhancement in [40](40-enhancements.md) shipped at 1.0; every chapter follows the current standards baseline ([ADR-0008](adr/0008-latest-standards-policy.md)) |
| G11 | An agent workspace people can use: a person creates and changes a deck with an agent in a browser, and other agents can delegate deck work | The end-to-end suite of [41](41-agent-host-web-app.md) passes in three browser engines with a scripted model; the official AG-UI client and an A2A client complete their scenarios; the web app meets WCAG 2.2 level AA |

## 3. Non-goals

- Binary or source compatibility with Aspose.Slides. An optional, legally reviewed migration facade is covered in [37](37-compat-out-of-scope.md).
- A full manual presentation editor that replaces PowerPoint, a slide show player, or PowerPoint automation. The web app of [41](41-agent-host-web-app.md) is an agent workspace (chat, a canvas to look at and point into, approvals, quick edits that are single operations, downloads). It is a separate application, and no library package depends on it ([ADR-0010](adr/0010-agent-host-and-web-app.md)).
- SWF (Flash) export, live geographic data for map charts, and built-in vendor AI clients (PowerSharp uses caller-supplied `Microsoft.Extensions.AI` clients instead). See [37](37-compat-out-of-scope.md).
- Video or audio encoding/transcoding. Media is stored and passed through; frame export produces images, not MP4.
- Running embedded VBA macros or ActiveX controls. They are preserved and editable as data only.
- .NET Framework, .NET Standard or pre-10 .NET targets.

## 4. Personas

| Persona | Needs |
|---|---|
| Server developer (batch conversion) | PPTX/PPT/ODP to PDF/PNG at scale; low memory; deterministic output; no Office or native install |
| Document-generation developer | Build decks from templates and data: placeholders, tables, charts, SmartArt, themes |
| Content-processing developer | Extract text, images and metadata; find/replace; redact; merge and split decks |
| Desktop/mobile developer | Thumbnails and previews on Windows, macOS, Linux, iOS, Android, browser (WASM) |
| Compliance engineer | PDF/A and PDF/UA output, encryption, signatures, sensitivity labels |
| Migrating Aspose.Slides user | Feature parity and a migration guide; optional compat facade |
| AI agent developer | Give an agent (Copilot, Claude, a Semantic Kernel or Agent Framework app) reliable presentation skills: describe, edit by operations, render for vision, lint, export; through `AIFunction` tools or MCP |
| AI agent (the agent itself) | Small, budgeted views; stable refs; schemas; errors and lint findings it can act on; previews it can look at |
| Person working with the agent | Describe a deck in words or hand over source documents, watch it being built, point at what to change, approve or decline risky changes, undo, and download the result, in a browser ([41](41-agent-host-web-app.md)) |
| Remote agent or third-party front end | Hand the deck agent a task over A2A, drive it from another application over AG-UI, or use the tools over MCP, and get structured results, approval requests and files back |

## 5. Scope summary

Each line links to the chapter that owns it.

- Formats in: PPTX, PPTM, PPSX, PPSM, POTX, POTM, flat OPC XML, PPT, PPS, POT (PowerPoint 97–2003), ODP, OTP, FODP ([21](21-pptx-io.md), [22](22-ppt-binary-io.md), [23](23-odp-io.md)). PowerPoint 95 read is P3.
- Formats out: all of the above plus PDF ([27](27-pdf-export.md)), XPS ([28](28-xps-export.md)), SVG and EMF ([29](29-svg-emf-export.md)), PNG, JPEG, BMP, GIF (static and animated), TIFF ([25](25-raster-backend.md)), HTML, HTML5, Markdown (24 dialects), XAML and frame sequences ([30](30-web-exports.md)).
- Import: PDF pages to slides, HTML to text, Excel ranges and charts ([31](31-import.md)).
- Document model: slides, masters, layouts, notes, handouts, sections, comments (legacy and modern), properties, custom XML, tags, view and show settings ([07](07-document-model.md)); themes and styles ([08](08-themes-styles.md)); shapes and 189 preset geometries ([09](09-shapes-geometry.md)); fills, lines, effects and 3D ([10](10-fill-line-effects-3d.md)); text ([11](11-text-model.md)); tables ([13](13-tables.md)); pictures ([14](14-pictures-imaging.md)); audio, video, OLE, ActiveX, ink and zoom ([15](15-media-ole-ink-zoom.md)); charts ([16](16-charts-model-data.md), [17](17-charts-rendering.md)); SmartArt ([18](18-smartart.md)); math ([19](19-math.md)); animation and transitions ([20](20-animation-transitions.md)); VBA ([33](33-vba.md)).
- Engines: fonts and text layout ([12](12-fonts-text-layout.md)), imaging codecs and metafiles ([14](14-pictures-imaging.md)), scene construction ([24](24-scene-construction.md)), managed rasterizer ([25](25-raster-backend.md)), optional Rust core ([26](26-native-core.md)).
- Security: OOXML and binary encryption, write protection, digital signatures, sensitivity labels ([32](32-security.md)).
- Convenience: one-call conversion, merge, compress, iteration helpers, text extraction ([34](34-convenience-apis.md)).
- AI-first: element refs, `DeckView`/`TemplateView`, operations with atomic batches and undo, quality lint with suggested fixes, vision renders with marks, outline-to-deck builder, retrieval chunking ([38](38-ai-agent-interface.md)); `PowerSharp.Ai` features and the `PowerSharp.Mcp` server ([39](39-ai-services-mcp.md)).
- Agent workspace: the agent host (workspaces, runs, approvals, shared state), the AG-UI and A2A adapters, A2UI surfaces, the agent server and the Svelte web app ([41](41-agent-host-web-app.md)).

## 6. Constraints

| ID | Constraint |
|---|---|
| C1 | Single target framework `net10.0`; C# 14; nullable enabled; warnings as errors |
| C2 | Runtime dependencies limited to the .NET 10 shared framework and the allow-list in [02](02-platform-build-packaging.md#2-dependency-policy) |
| C3 | No `System.Drawing.Common`, GDI/GDI+, Windows registry, COM, `Process.Start` or network I/O in library code |
| C4 | No `System.Reflection.Emit`, no runtime code generation, no reflection-based serialization; `IsAotCompatible=true` for every library project |
| C5 | Native code only in the optional Rust core; every feature works with the managed backend alone |
| C6 | Clean-room implementation (rules in [research README](../research/aspose-slides-inspection/README.md#clean-room-rules)) |
| C7 | Culture-invariant parsing and formatting everywhere; output never depends on the host culture or time zone unless the caller asks |
| C8 | Deterministic output: identical input, options (including the `TimeProvider`) and fonts produce byte-identical files; IDs and timestamps come from options, the source document or content hashes, never from randomness or the wall clock |
| C9 | Latest standards: the newest published edition of each standard is normative; older editions are supported for reading and compatibility ([ADR-0008](adr/0008-latest-standards-policy.md)) |
| C10 | MIT license for all PowerSharp code; dependencies and bundled data must be compatible ([ADR-0009](adr/0009-mit-license.md)) |

## 7. Milestones

Milestones are cumulative. An epic may span milestones; its stories carry their own milestone.

| MS | Name | Exit criteria |
|---|---|---|
| M0 | Foundations | Repository, build, CI matrix (all RIDs), analyzers, the corpus pipeline and the round-trip, visual, fuzzing and snapshot test harnesses in place (schema validation follows at M1, rasterizer parity at M3); core primitives, diagnostics and OPC packaging done; architecture skeleton compiles with empty modules |
| M1 | PPTX model and round-trip | Load/edit/save PPTX with slides, masters, layouts, notes, themes, shapes, text, tables, pictures, comments, sections and properties; unknown content preserved; G1 met on the M1 corpus; element refs, `DeckView` and operations for every M1 feature, with structural lint |
| M2 | Rendering to images | Display list, scene construction, fonts/text layout (Latin, Greek, Cyrillic, CJK, Arabic, Hebrew), geometry, fills/lines/effects, pictures (PNG/JPEG/GIF/BMP/TIFF/EMF/WMF/SVG), tables; PNG/JPEG/BMP/TIFF output; thumbnails; G3 interim target (median SSIM ≥ 0.95); vision renders with marks, layout lint, `TemplateView`, outline-to-deck builder |
| M3 | Fixed-layout export | PDF (incl. PDF/A, PDF/UA, encryption), XPS, SVG, EMF; notes, comments and handout layouts; font embedding and subsetting; `PowerSharp.Ai` tool functions and the MCP server; the agent host, the AG-UI adapter, the agent server and the first version of the web app ([41](41-agent-host-web-app.md)) |
| M4 | Rich content | Charts (all 82 types), SmartArt (model, layout engine, rendering), math, animation and transitions model with timeline evaluation, media/OLE/ActiveX/ink/zoom |
| M5 | Legacy formats and security | PPT read/write, ODP/OTP/FODP read/write, encryption (agile, standard, RC4 CryptoAPI, ODF), signatures, protection, sensitivity labels, VBA |
| M6 | Web, import, convenience and AI features | HTML, HTML5, Markdown, XAML, animated GIF, frame player; PDF/HTML/Excel import; convenience APIs; model-powered generation, alt text, notes, translation, review and Q&A; the A2A adapter, A2UI surfaces, the MCP Apps deck viewer, and quick edits, the lint panel and versions in the web app |
| M7 | Performance and 1.0 | Rust core on supported RIDs, performance targets met, fuzzing clean, documentation complete, public API frozen, agent server release archive and deployment guide, 1.0 release |

The native core track (E26) starts once the display list is frozen at M2 and runs in parallel through M3–M7.

## 8. Success metrics for 1.0

- G1–G8 met.
- Public API reviewed and baselined; no breaking changes after 1.0 RC.
- XML documentation on 100% of public API; samples for every persona in section 4.
- Zero known P0 bugs; no open security issues rated high or above.

## 9. Program requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-GEN-001 | The repository MUST ignore `Aspose.Slides/`, build outputs, test results and local caches, and MUST NOT contain third-party binaries other than licensed corpus files. | P0 | M0 | M |
| FR-GEN-002 | The pull-request template MUST include the clean-room attestation from ADR-0006 and links to the cited backlog task and requirements. | P0 | M0 | M |
| FR-GEN-003 | Owner decisions (license, CI host, dev-only tool exceptions, signing, legal review) MUST be recorded in `docs/decisions.md` with date and outcome. | P0 | M0 | M |
| FR-GEN-004 | CI MUST run `SpecTool spec validate` and `SpecTool backlog validate` and fail on findings. | P0 | M0 | C |
| FR-GEN-005 | `docs/standards/README.md` MUST list every normative reference cited by the spec with edition, source URL and SHA-256 of the copy the team uses; copies themselves are cached outside the repository unless their license allows redistribution. | P1 | M0 | M |
| FR-GEN-006 | Counsel MUST review the clean-room process and the Aspose EULA before the first public package is published. | P0 | M7 | M |
| FR-GEN-007 | `AGENTS.md` MUST stay current: rules, commands, where to start, and links to spec and backlog. | P0 | M0 | M |

## 10. Glossary

| Term | Meaning |
|---|---|
| EMU | English Metric Unit; 914,400 per inch, 12,700 per point (ECMA-376-1 §20.1.2.1) |
| Part | A named stream in an OPC package (ECMA-376-2 §9) |
| Declared value | A property value written on an element itself |
| Effective value | The value after resolving inheritance (placeholder chain, list styles, theme, defaults) |
| Display list | Backend-neutral sequence of drawing commands produced by scene construction ([03](03-display-list.md)) |
| Backend | Consumer of a display list: managed rasterizer, native rasterizer, PDF, XPS, SVG, EMF, HTML |
| Scene | The resolved, laid-out representation of one page (slide, notes page, handout page) |
| Round-trip | Load followed by save without edits |
| Corpus | The curated, licensed set of test documents ([36](36-testing-conformance.md)) |
| RID | .NET runtime identifier, such as `linux-musl-arm64` |
| Workspace | One open deck with its history, threads and files in the agent host ([41](41-agent-host-web-app.md)) |
| Run | One execution of the deck agent for a user message; it may pause for a person's answer and continue ([41](41-agent-host-web-app.md)) |
| Placeholder chain | Slide shape → layout placeholder → master placeholder used for inheritance ([07](07-document-model.md)) |
