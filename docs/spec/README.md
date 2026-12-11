# PowerSharp specification

PowerSharp is an AI-first .NET 10 library for creating, reading, editing, converting and rendering presentations (PowerPoint and OpenDocument). Everything it can do is also available to AI agents through addressable, schema-described operations ([38](38-ai-agent-interface.md)). It depends only on .NET and Microsoft-published .NET packages, and can use an optional Rust rendering core.

Status: Draft 0.1 (2026-11-07). Every chapter is a draft until its epic's first story is accepted.

## How to read this spec

- Start with [00-overview](00-overview.md) (goals, scope, milestones), [01-architecture](01-architecture.md) (modules, data flow, cross-cutting design) and [02-platform-build-packaging](02-platform-build-packaging.md) (dependency policy, platforms, build).
- [03-display-list](03-display-list.md) is the contract between layout and every output backend. Read it before touching rendering or export.
- Each area chapter (04–37) stands alone and links to the chapters it depends on. Each is implemented by the epic with the same number (chapter 13 ↔ epic E13), described in [../backlog](../backlog/README.md).
- Chapters 38–41 are what makes PowerSharp AI-first: the agent interface every area plugs into ([38](38-ai-agent-interface.md)), the tool functions, model-powered features and MCP server ([39](39-ai-services-mcp.md)), enhancements beyond parity ([40](40-enhancements.md)), and the agent host with its AG-UI and A2A adapters and the web app ([41](41-agent-host-web-app.md)).
- [../research/aspose-slides-inspection](../research/aspose-slides-inspection/README.md) holds the feature inventory used to size the scope. Follow its clean-room rules.

## Chapters

| # | Chapter | Area code | Epic |
|---|---|---|---|
| 00 | [Overview, goals and milestones](00-overview.md) | GEN | E00 |
| 01 | [Architecture](01-architecture.md) | ARC | E01 |
| 02 | [Platform, dependencies, build, packaging and CI](02-platform-build-packaging.md) | PLT | E02 |
| 03 | [Display list and rendering contract](03-display-list.md) | DLS | E03 |
| 04 | [Core primitives: units, geometry, color](04-core-primitives.md) | CORE | E04 |
| 05 | [Diagnostics, limits, cancellation and resource loading](05-diagnostics-limits-resources.md) | DIA | E05 |
| 06 | [Packaging: OPC, ZIP, CFB, markup compatibility](06-packaging.md) | PKG | E06 |
| 07 | [Presentation document model](07-document-model.md) | DOM | E07 |
| 08 | [Themes, color mapping and style matrix](08-themes-styles.md) | THM | E08 |
| 09 | [Shapes and geometry](09-shapes-geometry.md) | SHP | E09 |
| 10 | [Fill, line, effects and 3D](10-fill-line-effects-3d.md) | FMT | E10 |
| 11 | [Text model](11-text-model.md) | TXT | E11 |
| 12 | [Fonts and text layout engine](12-fonts-text-layout.md) | LYT | E12 |
| 13 | [Tables](13-tables.md) | TBL | E13 |
| 14 | [Pictures and imaging: codecs, metafiles, SVG](14-pictures-imaging.md) | IMG | E14 |
| 15 | [Media, OLE, ActiveX, ink and zoom objects](15-media-ole-ink-zoom.md) | MED | E15 |
| 16 | [Charts: model, data and workbook](16-charts-model-data.md) | CHM | E16 |
| 17 | [Charts: layout and rendering](17-charts-rendering.md) | CHR | E17 |
| 18 | [SmartArt](18-smartart.md) | SMA | E18 |
| 19 | [Math (OMML)](19-math.md) | MTH | E19 |
| 20 | [Animation, timing and transitions](20-animation-transitions.md) | ANI | E20 |
| 21 | [PPTX / PresentationML I/O](21-pptx-io.md) | PPTX | E21 |
| 22 | [PPT binary I/O](22-ppt-binary-io.md) | PPT | E22 |
| 23 | [OpenDocument presentation I/O](23-odp-io.md) | ODP | E23 |
| 24 | [Scene construction and page layouts](24-scene-construction.md) | SCN | E24 |
| 25 | [Managed raster backend and image outputs](25-raster-backend.md) | RAS | E25 |
| 26 | [Rust native rendering core](26-native-core.md) | NAT | E26 |
| 27 | [PDF export](27-pdf-export.md) | PDF | E27 |
| 28 | [XPS export](28-xps-export.md) | XPS | E28 |
| 29 | [SVG and EMF export](29-svg-emf-export.md) | SVG | E29 |
| 30 | [HTML, HTML5, Markdown, XAML, GIF and frame player](30-web-exports.md) | WEB | E30 |
| 31 | [Import: PDF, HTML, Excel](31-import.md) | IMP | E31 |
| 32 | [Security: encryption, protection, signatures, labels](32-security.md) | SEC | E32 |
| 33 | [VBA projects](33-vba.md) | VBA | E33 |
| 34 | [Convenience APIs and utilities](34-convenience-apis.md) | LOW | E34 |
| 35 | [Non-functional requirements and performance](35-nfr-performance.md) | NFR | E35 |
| 36 | [Testing and conformance strategy](36-testing-conformance.md) | TST | E36 |
| 37 | [Compatibility facade and out-of-scope list](37-compat-out-of-scope.md) | CMP | E37 |
| 38 | [AI-first agent interface](38-ai-agent-interface.md) | AIX | E38 |
| 39 | [AI services and MCP server](39-ai-services-mcp.md) | AIS | E39 |
| 40 | [Enhancements beyond parity](40-enhancements.md) | ENH | E40 |
| 41 | [Agent host, protocol adapters and web app](41-agent-host-web-app.md) | AGT | E41 |

Architecture decision records live in [adr/](adr/README.md).

## Conventions

### Normative language

MUST, MUST NOT, SHOULD, SHOULD NOT and MAY follow RFC 2119. A requirement without one of these words is informative.

### Requirement IDs

`<KIND>-<AREA>-<NNN>`, for example `FR-TXT-042`.

- KIND: `FR` functional, `NFR` non-functional, `IR` interface (public API shape), `SR` serialization mapping, `RR` rendering rule, `TR` test requirement.
- AREA: the chapter's area code from the table above.
- NNN: three digits, unique within KIND+AREA, never reused after deletion. Leave gaps of 10 between groups so new requirements can be inserted.

Each requirement row has these columns:

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|

- Pri: `P0` required for 1.0, `P1` should ship in 1.0, `P2` could ship later, `P3` deferred or won't do.
- MS: milestone `M0`–`M7` (see [00-overview](00-overview.md#7-milestones)).
- Verify: `U` unit test, `R` round-trip test, `V` visual regression, `C` conformance validator (schema, veraPDF, …), `B` benchmark, `F` fuzzing, `A` API review, `M` manual.

### Diagnostic, error, lint and analyzer codes

| Prefix | Meaning | Format | Owner |
|---|---|---|---|
| `PS` | Runtime diagnostics and warnings (`IDiagnosticsSink`) | `PS<NN><xx>`, NN = chapter, for example `PS0902` | Each chapter; registry in [05](05-diagnostics-limits-resources.md) |
| `PSA` | Operation errors returned by the operations engine | `PSA<NN><xx>`, for example `PSA3801` | Each chapter's AI surface; envelope in [38](38-ai-agent-interface.md) |
| `PSL` | Lint rules | `PSL<NN><xx>`, for example `PSL3801` | Each chapter's AI surface; engine in [38](38-ai-agent-interface.md) |
| `PSR` | Repository Roslyn analyzers that enforce the API and build rules | `PSR<nnn>`, for example `PSR001` | E01 and E04 |
| `PSMIG` | Migration analyzers for code that used Aspose.Slides | `PSMIG<nnn>` | [37](37-compat-out-of-scope.md) |
| `PSCMP` | `[Obsolete]` diagnostic IDs in the compatibility facade | `PSCMP<nnn>` | [37](37-compat-out-of-scope.md) |

Codes are never reused. A test (E05) parses the chapters and fails when a `PS`, `PSA` or `PSL` code is defined twice or missing from the registry.

### Standards citations

Cite the exact clause: `ECMA-376-1:2016 §20.1.2.3.14`, `[MS-PPT] 2.4.14`, `ISO 32000-2 §8.7.4.5`, `UAX #14 rule LB21`. Use ECMA-376 Part 1 5th edition (2016) / ISO/IEC 29500-1:2016 unless a chapter says otherwise.

### API sketches

C# in chapters is illustrative. It fixes names, shapes and semantics, but signatures may change in API review (E01 owns the review process). Follow the Framework Design Guidelines and the rules in [01-architecture](01-architecture.md#12-public-api-rules).

### Feature coverage matrices

Every area chapter ends with a coverage matrix mapping each public Aspose.Slides type in its scope to a PowerSharp equivalent, requirement IDs, or an explicit "out of scope" with a reason. Name the Aspose type exactly as it appears in the research catalog (for example `Charts.IChartSeries`). This is how 100% of the inventoried surface is accounted for. The matrix records coverage only; it never prescribes copying Aspose's API.

### Chapter template

```markdown
# NN. Title

Status: Draft 0.1 · Area code: XXX · Epic: [ENN](../backlog/ENN-slug.md) · Depends on: chapters …

## 1. Scope
In scope. Out of scope (with pointers to where it is covered).

## 2. Normative references
Standards with clause numbers used by this chapter.

## 3. Concepts and model
Terms, invariants, units, and the PowerSharp model types (C# sketches).

## 4. Functional requirements
Grouped tables of FR-XXX-NNN rows.

## 5. Serialization mapping
SR-XXX-NNN rows: model member ↔ PresentationML/DrawingML element or attribute, defaults, inheritance; [MS-PPT] and ODF mappings where relevant.

## 6. Behaviour and algorithms
Exact rules: inheritance resolution, layout math, edge cases, PowerPoint compatibility quirks (cite [MS-OI29500] where it documents them).

## 7. Rendering rules
RR-XXX-NNN rows (if the area renders).

## 8. Errors, limits and security
What is rejected, clamped, warned or preserved; resource limits.

## 9. Non-functional requirements
NFR-XXX-NNN rows: performance budgets, memory, threading.

## 10. Test and acceptance
TR-XXX-NNN rows: corpus, round-trip, visual and conformance checks, and the exit criteria for the epic.

## 11. Feature coverage matrix
| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |

## 12. AI surface
How this area is exposed to agents (chapter 38): the DeckView fields it contributes per detail level, its operations
(name, parameters, validation rules, error codes), ref steps it adds, and lint rules it owns. FR-XXX rows for these
live in section 4 like any other requirement.

## 13. Open questions
Numbered; each names who decides.
```

### AI-first rule for every chapter

PowerSharp is AI-first ([38](38-ai-agent-interface.md)). Each area chapter's AI-surface section must cover every user-visible capability of the area: if the typed API can do it, an operation can do it. The operation names and parameters are specified in the area chapter, and the envelope, validation pipeline, refs and results follow chapter 38.
