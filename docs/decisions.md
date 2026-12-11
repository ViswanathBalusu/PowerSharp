# Owner decisions

Each decision has an ID, options, the default the spec and backlog assume, and its status. Tasks blocked on a decision reference its ID. Statuses: `pending`, `decided`, `approved` (for reviews).

| ID | Topic | Options | Default assumed | Status | Date |
|---|---|---|---|---|---|
| D-001 | License | MIT, Apache-2.0, commercial | MIT | decided: MIT ([ADR-0009](spec/adr/0009-mit-license.md)) | 2026-11-07 |
| D-002 | CI host | GitHub Actions, Azure Pipelines, other | GitHub Actions | pending | |
| D-003 | BenchmarkDotNet as dev-only exception | allow, in-house harness | in-house harness until decided ([ADR-0004](spec/adr/0004-test-and-benchmark-tooling.md)) | pending | |
| D-004 | SharpFuzz/libFuzzer as dev-only exception | allow, in-house fuzzer | in-house fuzzer until decided | pending | |
| D-005 | Code-signing certificate for packages and native binaries | owner supplies, unsigned pre-1.0 | unsigned pre-1.0 | pending | |
| D-006 | Namespace table for the document core | per E01 T01.01.04 proposal | proposal in `docs/api/namespaces.md` | pending | |
| D-007 | `Microsoft.Extensions.Logging` bridge package in 1.0 | ship, defer | defer | pending | |
| D-008 | Publish `PowerSharp.Text` and `PowerSharp.Imaging` as standalone packages | yes, internal-facing only | yes | pending | |
| D-009 | Bundled fallback fonts (OFL fonts such as Noto and STIX Two Math) | separate optional package, none | separate optional package | pending | |
| D-010 | PowerPoint reference-render runner (Windows with licensed Office) | CI runner, manual uploads | manual uploads until a runner exists | pending | |
| D-011 | Legal review of the clean-room process and the Aspose EULA | — | required before first public package (FR-GEN-006) | pending | |
| D-012 | MCP implementation | official `ModelContextProtocol` C# SDK 2.x (implements MCP revision 2026-07-28; Apache-2.0; maintained by the MCP project with Microsoft), in-house | official SDK, once T39.02.01 has confirmed its NativeAOT behaviour and dependency closure | pending | |
| D-013 | Named vision-budget profiles beyond the default 1568 px / 1.15 MP | add profiles, default only | default only | pending | |
| D-014 | PPTX embedding of C2PA manifests | custom part, wait for C2PA guidance | custom part | pending | |
| D-015 | Deck-as-code format | JSON only, JSON + YAML | JSON only | pending | |
| D-016 | `System.Formats.Cbor` for `PowerSharp.Provenance` | allow, in-house CBOR | allow | pending | |
| D-017 | Owner direction: AI-first library | — | adopted ([ADR-0007](spec/adr/0007-ai-first.md)) | decided | 2026-11-07 |
| D-018 | Owner direction: follow the latest standards | — | adopted ([ADR-0008](spec/adr/0008-latest-standards-policy.md)) | decided | 2026-11-07 |
| D-019 | Owner direction: parity is the floor; enhance beyond it | — | adopted ([00](spec/00-overview.md), [40](spec/40-enhancements.md)) | decided | 2026-11-07 |
| D-103 | Owner direction: a web UI in which a person generates decks with an agent, and integration with AG-UI, A2UI, MCP and A2A | — | adopted ([ADR-0010](spec/adr/0010-agent-host-and-web-app.md), [41](spec/41-agent-host-web-app.md)) | decided | 2026-12-05 |
| D-112 | SDK band for the build ([02 §10](spec/02-platform-build-packaging.md#10-open-questions) Q9) | .NET 10 SDK, .NET 11 SDK targeting `net10.0` | .NET 11 SDK; `TargetFramework` stays `net10.0` | decided: SDK 11, target net10.0 (owner, in session) | 2026-12-11 |
| D-104 | Front-end framework of the web app | Svelte, React with CopilotKit, Blazor | Svelte 5 with TypeScript and Vite, built to static files ([ADR-0010](spec/adr/0010-agent-host-and-web-app.md)) | decided: Svelte ("We will go with Svelte for the UI if we have to") | 2026-12-05 |

## Decisions from chapter open questions

Every open question that a chapter leaves to the owner is listed here, and the chapter's question ends with `Tracked as D-NNN`. Until the owner decides, the spec and backlog assume the default shown; where it says "see chapter", the default is stated in the question itself. Questions decided by API review or by an epic stay in their chapters.

| ID | Source | Question | Default assumed | Status |
|---|---|---|---|---|
| D-020 | [02 §10](spec/02-platform-build-packaging.md#10-open-questions) Q6 | API reference generator for the documentation site (FR-PLT-074). | docfx (dotnet/docfx, .NET Foundation, MIT) as an external build-time tool; fallback is an in-house generator over the XML documentation files. | pending |
| D-021 | [04 §13](spec/04-core-primitives.md#13-open-questions) Q8 | Whether `DeterministicMath` ports a permissively licensed reference implementation (with a notice) or derives its own polynomials. | derive from published methods. | pending |
| D-022 | [05 §13](spec/05-diagnostics-limits-resources.md#13-open-questions) Q5 | Localization of diagnostic messages. | English only in 1.0, with stable codes for callers to localize. | pending |
| D-023 | [06 §13](spec/06-packaging.md#13-open-questions) Q1 | ADR-0002 says OPC is implemented on `ZipArchive`. This chapter reads through `ZipArchive` but writes with its own deterministic writer (§3.2). | own writer. | pending |
| D-024 | [06 §13](spec/06-packaging.md#13-open-questions) Q4 | Default for non-ignorable unknown namespaces: preserve with a warning (lenient) or fail (ECMA-376-3 consumer conformance). | preserve. | pending |
| D-025 | [07 §13](spec/07-document-model.md#13-open-questions) Q1 | Default `CommentStorage` for new presentations: `Modern` (proposed, matches PowerPoint for Microsoft 365) or `Legacy` (readable by PowerPoint 2016 and earlier). | see chapter | pending |
| D-026 | [07 §13](spec/07-document-model.md#13-open-questions) Q4 | `Application` and `AppVersion` written for new presentations. | "PowerSharp" and the library version formatted as `MM.mmmm`. | pending |
| D-027 | [08 §13](spec/08-themes-styles.md#13-open-questions) Q4 | Default theme typefaces. | "Arial" for major and minor Latin (widely installed, metric-compatible open alternatives exist) and team-chosen script fonts per script. | pending |
| D-028 | [08 §13](spec/08-themes-styles.md#13-open-questions) Q6 | Built-in themes for 1.0. | "PowerSharp" with a light and a dark variant; more themes are M6 content work. | pending |
| D-029 | [09 §13](spec/09-shapes-geometry.md#13-open-questions) Q6 | Redistribution of data generated from the ECMA-376 attachments in an MIT package (FR-SHP-091). | ship generated tables with the Ecma notice in third-party notices. | pending |
| D-030 | [11 §13](spec/11-text-model.md#13-open-questions) Q6 | Default of `TextOptions.FieldCache`: `SlideNumbers` keeps output deterministic; `All` keeps caches fresh for other readers. | `SlideNumbers`. | pending |
| D-031 | [12 §13](spec/12-fonts-text-layout.md#13-open-questions) Q1 | Default fonts used when nothing declares a typeface (`Calibri`, `Yu Gothic`, `Segoe UI Symbol` proposed). | see chapter | pending |
| D-032 | [12 §13](spec/12-fonts-text-layout.md#13-open-questions) Q9 | Word lists for SA-script segmentation (FR-LYT-116): ship in `PowerSharp.Text` or in an optional data package. | Thai in `PowerSharp.Text`, Lao, Khmer and Myanmar in optional `PowerSharp.Text.Dictionaries`. | pending |
| D-033 | [12 §13](spec/12-fonts-text-layout.md#13-open-questions) Q12 | TrueType hinting, AAT `morx`/`kerx`, Graphite and Type 1 support stay out of 1.0 (P3). | see chapter | pending |
| D-034 | [14 §13](spec/14-pictures-imaging.md#13-open-questions) Q2 | Ship an in-house deterministic Deflate encoder so PNG bytes are stable across .NET runtime versions? | no for 1.0 (NFR-IMG-010). | pending |
| D-035 | [14 §13](spec/14-pictures-imaging.md#13-open-questions) Q7 | Transcode WebP on insertion (safe for every PowerPoint version) or keep it (Microsoft 365 displays it)? | transcode, keep loaded WebP parts unchanged. | pending |
| D-036 | [15 §13](spec/15-media-ole-ink-zoom.md#13-open-questions) Q8 | Whether new OLE objects and controls should also get the VML form for PowerPoint 2007 compatibility (SR-MED-026). | no. | pending |
| D-037 | [17 §13](spec/17-charts-rendering.md#13-open-questions) Q1 | Region-map geometry: the content of `cx:geoCache` is not described in a public specification the team has found. | treat it as opaque, draw the frame's fallback picture or the placeholder (FR-CHR-139), and implement decoding only if a public description is found. | pending |
| D-038 | [17 §13](spec/17-charts-rendering.md#13-open-questions) Q2 | Reference renderer for calibration of provisional constants. | PowerPoint for Microsoft 365 on Windows, current channel at corpus capture time, 96 DPI and 192 DPI renders. | pending |
| D-039 | [17 §13](spec/17-charts-rendering.md#13-open-questions) Q5 | Bevel geometry for 3D bars with `a:sp3d`. | face shading only (RR-CHR-157). | pending |
| D-040 | [17 §13](spec/17-charts-rendering.md#13-open-questions) Q10 | Default snapshot format for PPTX chartEx fallback pictures. | PNG at 192 DPI; EMF for PPT OLE presentations. | pending |
| D-041 | [17 §13](spec/17-charts-rendering.md#13-open-questions) Q11 | Localized default strings (`ChartStrings`) beyond English. | English only in 1.0, callers pass translations. | pending |
| D-042 | [17 §13](spec/17-charts-rendering.md#13-open-questions) Q13 | Whether hidden chart data tables default to on for PDF/UA and HTML exports. | `Auto` (on for backends with structure tags), switchable per export. | pending |
| D-043 | [18 §13](spec/18-smartart.md#13-open-questions) Q1 | Identifiers of team-authored definitions. Should library definitions carry PowerPoint's built-in `uniqueId` URNs (interoperability identifiers only, so PowerPoint treats them as the built-in entries) or PowerSharp URNs? | PowerPoint's identifiers, with no Microsoft definition text copied. | pending |
| D-044 | [18 §13](spec/18-smartart.md#13-open-questions) Q8 | Composition of the 1.0 layout subset (section 3.8). | the 32 layouts listed. | pending |
| D-045 | [18 §13](spec/18-smartart.md#13-open-questions) Q11 | Default tagging mode for PDF/UA-2 output. | `Figure` with alt text (the alt-text candidate when the author gave none), `StructuredList` opt-in until veraPDF and screen-reader tests (TR-SMA-022) show it reads better. | pending |
| D-046 | [19 §13](spec/19-math.md#13-open-questions) Q3 | Default fallback without `IMathSnapshotService`: `LinearText` (old readers see readable text) or `None` (smaller files). | `LinearText`. | pending |
| D-047 | [19 §13](spec/19-math.md#13-open-questions) Q7 | Line breaking of long display equations (FR-MTH-190) in 1.0. | P2, after 1.0 unless PowerPoint is shown to wrap. | pending |
| D-048 | [20 §13](spec/20-animation-transitions.md#13-open-questions) Q7 | **Chapter 38 changes.** Adopt the ref steps of section 12.2, list `removeAnimation`, `moveAnimation`, `clearAnimations`, `setAnimationTiming`, `setTextBuild`, `setMotionPath`, `setEffectBehaviors`, `normalizeTiming`, `removeTransition` and `applyTransitionToAll` in the operation groups, and add `transition` and `effectCount` to the `Outline` level. | adopt all three. | pending |
| D-049 | [20 §13](spec/20-animation-transitions.md#13-open-questions) Q9 | **Fidelity bar for p14 and p15 transitions.** Approximations (FR-ANI-540..562) are P2 at M6 with SSIM ≥ 0.75 against reference frames. | keep P2; raise individual kinds to P1 when users ask. | pending |
| D-050 | [20 §13](spec/20-animation-transitions.md#13-open-questions) Q10 | **Counsel review of preset templates.** PowerSharp is MIT-licensed. Preset templates are factual descriptions of timing structures observed in team-created files. | counsel confirms before 1.0 (with FR-GEN-006) that shipping them under MIT is acceptable. | pending |
| D-051 | [20 §13](spec/20-animation-transitions.md#13-open-questions) Q12 | **3D-model effect approximations.** RR-ANI-016 shows a static poster for Turntable, Swing and Jump & Turn. | keep static until a glTF renderer exists ([15](spec/15-media-ole-ink-zoom.md)); then animate the model. | pending |
| D-052 | [21 §13](spec/21-pptx-io.md#13-open-questions) Q2 | Default `Conformance`: `AsLoaded` (proposed) or always `Transitional`. | see chapter | pending |
| D-053 | [22 §13](spec/22-ppt-binary-io.md#13-open-questions) Q3 | PowerPoint 95 detection signatures and whether `ReadBestEffort` is ever implemented. | detect and reject only (P3). | pending |
| D-054 | [22 §13](spec/22-ppt-binary-io.md#13-open-questions) Q6 | Converting embedded MS Graph and Excel chart OLE objects to native charts, and Equation Editor objects to math. | P3, keep as OLE. | pending |
| D-055 | [23 §13](spec/23-odp-io.md#13-open-questions) Q4 | Decoding SVM replacement images (not an open standard). | P3, preserve only. | pending |
| D-056 | [23 §13](spec/23-odp-io.md#13-open-questions) Q5 | ODF 1.4 adoption (AES-GCM, Argon2id, multi-stop gradients) once OASIS publishes it. | enable `Odf14` in the first release after publication. | pending |
| D-057 | [23 §13](spec/23-odp-io.md#13-open-questions) Q9 | OpenPGP encryption needs an in-house OpenPGP implementation (no allowed package provides one). | P3. | pending |
| D-058 | [24 §13](spec/24-scene-construction.md#13-open-questions) Q9 | Comments-area default width and style. Proposed in section 6.13. | see chapter | pending |
| D-059 | [24 §13](spec/24-scene-construction.md#13-open-questions) Q10 | Default handout page size: `p:notesSz` or the printer paper size (Letter or A4). | `p:notesSz`. | pending |
| D-060 | [25 §13](spec/25-raster-backend.md#13-open-questions) Q5 | JPEG subsampling rule (4:4:4 at quality 90 and above). | see chapter | pending |
| D-061 | [25 §13](spec/25-raster-backend.md#13-open-questions) Q6 | Default PNG compression level for servers (`Optimal` versus `Fastest`). | see chapter | pending |
| D-062 | [25 §13](spec/25-raster-backend.md#13-open-questions) Q10 | Lossless WebP by default. | see chapter | pending |
| D-063 | [26 §13](spec/26-native-core.md#13-open-questions) Q3 | Whether native image decoding (FR-NAT-071) is worth its complexity. | no for 1.0. | pending |
| D-064 | [26 §13](spec/26-native-core.md#13-open-questions) Q4 | WebAssembly threads and SIMD for the browser build. | single-threaded `simd128` build at P3. | pending |
| D-065 | [26 §13](spec/26-native-core.md#13-open-questions) Q7 | One package with all RIDs or per-RID packages for size. | one package until it exceeds 50 MB. | pending |
| D-066 | [27 §13](spec/27-pdf-export.md#13-open-questions) Q1 | Default version: PDF 1.7 now (section 6.1); switch the default to PDF 2.0 at M7 if the consumer compatibility suite passes on every listed consumer. | see chapter | pending |
| D-067 | [27 §13](spec/27-pdf-export.md#13-open-questions) Q2 | CI tools beyond veraPDF (qpdf, pdfium, Poppler, MuPDF, an independent PAdES validator): chapter 02 §2.2 lists only veraPDF. | approve all as CI-only tools. | pending |
| D-068 | [27 §13](spec/27-pdf-export.md#13-open-questions) Q8 | Tagging on by default (FR-PDF-330) adds roughly 5–15% to file size and export time. | keep it on (accessible by default). | pending |
| D-069 | [28 §13](spec/28-xps-export.md#13-open-questions) Q1 | Default variant: MS XPS 1.0 (compatibility, section 6.1) or OpenXPS (newest standard). | MS XPS. | pending |
| D-070 | [28 §13](spec/28-xps-export.md#13-open-questions) Q4 | Print tickets, XPS digital signatures, discard control and story fragments: P3 unless users ask. | see chapter | pending |
| D-071 | [28 §13](spec/28-xps-export.md#13-open-questions) Q6 | WPF `XpsDocument` on the Windows runner as a test-only conformance consumer (not a package dependency). | see chapter | pending |
| D-072 | [29 §13](spec/29-svg-emf-export.md#13-open-questions) Q2 | Default SVG profile: Svg11 (compatibility) or Svg2 (newest standard). | Svg11 now, revisit at M6 with browser and tool support data. | pending |
| D-073 | [29 §13](spec/29-svg-emf-export.md#13-open-questions) Q3 | Playwright (`Microsoft.Playwright`, Microsoft-published) with Chromium, Firefox and WebKit as test-only tooling for browser rendering and accessibility checks. | see chapter | pending |
| D-074 | [29 §13](spec/29-svg-emf-export.md#13-open-questions) Q6 | WMF export (P3): not planned unless users ask. | see chapter | pending |
| D-075 | [30 §13](spec/30-web-exports.md#13-open-questions) Q2 | CI tools: Nu Html Checker, cmark-gfm, Playwright browsers with axe-core, and WPF `XamlReader` on Windows. | see chapter | pending |
| D-076 | [30 §13](spec/30-web-exports.md#13-open-questions) Q4 | EOT font embedding (P3) only matters for retired browsers; | drop unless a user asks. | pending |
| D-077 | [30 §13](spec/30-web-exports.md#13-open-questions) Q6 | XAML dialect: WPF only (P2), or also WinUI 3 and Avalonia. | WPF only. | pending |
| D-078 | [30 §13](spec/30-web-exports.md#13-open-questions) Q7 | The HTML5 player is JavaScript written by the team; its build needs a minifier. | a small in-house minifier written in C# (no Node.js toolchain). | pending |
| D-079 | [31 §13](spec/31-import.md#13-open-questions) Q2 | Bundled Adobe data: the Adobe Glyph List and the predefined CMap and CID-to-Unicode resources (BSD-3-Clause), and the Core 14 AFM metrics. | bundle the AGL and the CMap resources with notices in THIRD-PARTY-NOTICES; use substitute-font metrics instead of AFM files. | pending |
| D-080 | [31 §13](spec/31-import.md#13-open-questions) Q8 | Default `PdfPermissionPolicy`. | `Honor`. | pending |
| D-081 | [31 §13](spec/31-import.md#13-open-questions) Q9 | Legacy XLS (BIFF8) workbooks for Excel import. | not supported (P3). | pending |
| D-082 | [31 §13](spec/31-import.md#13-open-questions) Q12 | CMYK conversion without an output intent: the formula of section 6.3, or a bundled CMYK profile with a redistributable license. | the formula. | pending |
| D-083 | [32 §13](spec/32-security.md#13-open-questions) Q7 | Certificate-based agile encryption and PPT signing (P3). | see chapter | pending |
| D-084 | [33 §13](spec/33-vba.md#13-open-questions) Q1 | Whether VBA signing enters 1.0 or stays P3 (FR-VBA-126). | P3. | pending |
| D-085 | [33 §13](spec/33-vba.md#13-open-questions) Q5 | Whether the risk report should feed a deck-level security score. | no; chapter 40 aggregates. | pending |
| D-086 | [34 §13](spec/34-convenience-apis.md#13-open-questions) Q1 | CLI argument parsing: in-house parser (proposed, no new dependency) or `System.CommandLine` (Microsoft) through an ADR. | see chapter | pending |
| D-087 | [34 §13](spec/34-convenience-apis.md#13-open-questions) Q3 | Whether the CLI may ship ECMA-376 schema files for `validate --schema` (license review of the schema files). | see chapter | pending |
| D-088 | [34 §13](spec/34-convenience-apis.md#13-open-questions) Q4 | Whether `merge` and `compress` CLI commands ship in 1.0 (proposed: yes, as P2). | yes, as P2). | pending |
| D-089 | [35 §13](spec/35-nfr-performance.md#13-open-questions) Q1 | Exact R1 hardware model, owned by the project for stable numbers, or a fixed cloud instance type. | a dedicated desktop machine. | pending |
| D-090 | [35 §13](spec/35-nfr-performance.md#13-open-questions) Q3 | Whether the Aspose.Slides comparison suite is wanted at all, given the EULA and the clean-room rules. | not built. | pending |
| D-091 | [35 §13](spec/35-nfr-performance.md#13-open-questions) Q4 | Target SLSA build level for 1.0 (Level 2 or 3). | Level 3 using the CI provider's attestation support. | pending |
| D-092 | [35 §13](spec/35-nfr-performance.md#13-open-questions) Q5 | Whether PowerPoint 2007 SP3 stays in the compatibility matrix after 1.0 given its age. | keep for 1.0. | pending |
| D-093 | [36 §13](spec/36-testing-conformance.md#13-open-questions) Q3 | Corpus store location and access control (object storage with signed URLs, or a private package feed). | object storage with SHA-256 keys and signed read URLs for CI. | pending |
| D-094 | [36 §13](spec/36-testing-conformance.md#13-open-questions) Q5 | Coverage targets in FR-TST-441. | as written. | pending |
| D-095 | [36 §13](spec/36-testing-conformance.md#13-open-questions) Q6 | Whether LibreOffice cross-check results should ever gate merges. | no, informational only. | pending |
| D-096 | [36 §13](spec/36-testing-conformance.md#13-open-questions) Q7 | Whether the Open XML SDK may be used as an additional test-time validator (ADR-0002 allows it only with owner approval). | no; the schema harness covers validation. | pending |
| D-097 | [36 §13](spec/36-testing-conformance.md#13-open-questions) Q8 | OpenSSF Scorecard threshold (7.0). | as written. | pending |
| D-098 | [37 §13](spec/37-compat-out-of-scope.md#13-open-questions) Q1 | Whether tier 2 (the facade) is wanted at all, given the legal review. | tier 0 and tier 1 only. | pending |
| D-099 | [37 §13](spec/37-compat-out-of-scope.md#13-open-questions) Q3 | Source of usage counts for the facade scope (public code search, owner-provided customer data, or none). | none; owner picks the scope by judgment. | pending |
| D-100 | [37 §13](spec/37-compat-out-of-scope.md#13-open-questions) Q5 | Whether PowerPoint 95 read stays P3 or is dropped. | P3 as in [00](spec/00-overview.md) §5. | pending |
| D-101 | [16 §13](spec/16-charts-model-data.md#13-open-questions) Q11 | **Editing Xlsb or legacy BIFF workbooks.** | recover a new Xlsx from caches and replace the original, with PS1608. | pending |
| D-102 | [16 §13](spec/16-charts-model-data.md#13-open-questions) Q15 | **Summary languages.** Which alt-text template languages beyond English ship in 1.0? | see chapter | pending |
| D-105 | [39 §10](spec/39-ai-services-mcp.md#10-open-questions) Q3 | Deprecated MCP client features: revision 2026-07-28 deprecates sampling, roots and logging. Should a compatibility adapter use sampling or roots with 2025-11-25 clients? | no adapter; model-powered features run only on a host-configured chat client and the sandbox is defined only by configuration. | pending |
| D-106 | [39 §10](spec/39-ai-services-mcp.md#10-open-questions) Q4 | Skills over MCP (`io.modelcontextprotocol/skills`, an extension in beta): publish the agent documentation and task recipes as Agent Skills. | not in 1.0; revisit when the extension is stable. | pending |
| D-107 | [41 §13](spec/41-agent-host-web-app.md#13-open-questions) Q1 | Priority and milestones of the agent host and web app: the minimal path (host, AG-UI adapter, agent server, web app) as P0 at M3 and the rest (A2A adapter, A2UI, deck viewer, richer web app) as P1 at M6 and M7, or all of it P1 with the library first. | minimal path P0 at M3; the rest P1 at M6 and M7. | pending |
| D-108 | [41 §13](spec/41-agent-host-web-app.md#13-open-questions) Q2; [02 §10](spec/02-platform-build-packaging.md#10-open-questions) Q8 | AG-UI and A2A adapters: written in-house on the ASP.NET Core shared framework (which extends that framework's allowance to `PowerSharp.Agents.AgUi` and `PowerSharp.Agents.A2A`), or built on the `AGUI.*` and `A2A*` packages, which are not published by Microsoft and partly prerelease. | in-house. | pending |
| D-109 | [41 §13](spec/41-agent-host-web-app.md#13-open-questions) Q3; [02 §10](spec/02-platform-build-packaging.md#10-open-questions) Q7 | npm dependency policy for `apps/web`: lock file, no install scripts, license list, audit gate, SBOM, and an allow-list with `svelte`, the official AG-UI client (`@ag-ui/client`) at run time and the official A2UI renderer (`@a2ui/lit`) as an optional fallback; the deck viewer file embedded in `PowerSharp.Mcp` contains compiled Svelte code. | as [02 §2.4](spec/02-platform-build-packaging.md#24-web-app-npm-dependencies) says. | pending |
| D-110 | [41 §13](spec/41-agent-host-web-app.md#13-open-questions) Q4 | Model access in the agent server: (A) only a factory for any `IChatClient`; (B) the factory plus a generic client for the OpenAI-compatible chat-completions format inside the application, with no default endpoint and in no package; (C) Microsoft's `Microsoft.Extensions.AI.OpenAI`, which brings the non-Microsoft `OpenAI` package, by exception; (D) `Microsoft.Extensions.AI.AzureAIInference`. | B. Library packages still ship no vendor client (FR-CMP-009). | pending |
| D-111 | [41 §13](spec/41-agent-host-web-app.md#13-open-questions) Q5 | Deployment model of the agent server in 1.0: one instance per data root with file-system stores, bearer tokens or single-user loopback mode, a release archive and a container recipe; or also a multi-tenant, scaled-out service. | single instance; multi-tenant hosting and scale-out are out of 1.0. | pending |

## Adding decisions

Add new decisions with the next free ID (the highest ID in this file plus one) and end the chapter's open question with `Tracked as D-NNN`. E00 T00.02.02 keeps chapters and this file in sync.
