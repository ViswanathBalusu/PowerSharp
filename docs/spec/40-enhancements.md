# 40. Enhancements beyond parity

Status: Draft 0.1 · Area code: ENH · Epic: [E40](../backlog/E40-enhancements.md) · Depends on: [07](07-document-model.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [27](27-pdf-export.md), [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)

## 1. Scope

The inventoried Aspose.Slides surface is PowerSharp's floor ([00](00-overview.md#11-parity-is-the-floor-not-the-goal)). This chapter specifies cross-cutting capabilities beyond that floor, chosen because they matter for AI-driven document work, modern compliance, or developer productivity:

| ID | Enhancement | Package | Pri | MS |
|---|---|---|---|---|
| EN-01 | Deck diff (structural and visual) and three-way merge | `PowerSharp`, `PowerSharp.Rendering` | P1 | M3 |
| EN-02 | Deck-as-code: lossless, git-friendly text representation | `PowerSharp` | P2 | M6 |
| EN-03 | Template data binding for document generation | `PowerSharp` | P1 | M2 |
| EN-04 | Markdown to deck, and back | `PowerSharp.Import.Markdown`, `PowerSharp.Export.Web` | P1 | M3 |
| EN-05 | Document inspector and sanitization (hidden data, personal information, PII redaction) | `PowerSharp` | P1 | M3 |
| EN-06 | Brand kits and design rules with auto-fix | `PowerSharp`, `PowerSharp.Rendering` | P1 | M3 |
| EN-07 | Slide-size change with content reflow | `PowerSharp`, `PowerSharp.Rendering` | P2 | M4 |
| EN-08 | Localization workflow: XLIFF 2.1, pseudo-localization, RTL mirroring | `PowerSharp`, `PowerSharp.Rendering` | P1 | M4 |
| EN-09 | Content provenance (C2PA) and AI-disclosure marking | `PowerSharp.Provenance`, `PowerSharp.Ai` | P1 | M6 |
| EN-10 | SARIF 2.1.0 reports for lint, inspection, security and conformance | `PowerSharp` | P1 | M2 |
| EN-11 | Security scanning (macros, OLE packages, links, fonts) | `PowerSharp` | P1 | M5 |
| EN-12 | Accessibility remediation and conformance report | `PowerSharp`, `PowerSharp.Rendering` | P1 | M3 |
| EN-13 | Template source generator (typed layouts and placeholders) | `PowerSharp.Generators` | P2 | M6 |
| EN-14 | Operation log, replay and audit | `PowerSharp` | P1 | M2 |
| EN-15 | Rehearsal estimates and speaker aids | `PowerSharp` | P2 | M6 |
| EN-16 | Agent skills and instruction files for coding agents | docs, `PowerSharp.Ai` | P1 | M3 |
| EN-17 | Browser (WASM) and serverless deployment profiles | samples, docs | P1 | M7 |
| EN-18 | Content-addressed render cache for fast agent loops | `PowerSharp.Rendering` | P1 | M3 |

Area-specific enhancements (variable and color fonts, PNG 3rd edition, WebP, glTF 3D-model fallbacks, PDF 2.0/PDF/A-4/PDF/UA-2, PAdES, MCP elicitation, subscriptions, tasks and the MCP Apps deck viewer, the agent host with its AG-UI and A2A adapters and the web app, accessible HTML) are specified in their own chapters.

## 2. Normative references

- C2PA Technical Specification 2.2 or later; IPTC Photo Metadata Standard (Digital Source Type vocabulary); Regulation (EU) 2024/1689 (AI Act) Article 50.
- SARIF 2.1.0 (OASIS Standard).
- XLIFF 2.1 (OASIS Standard).
- CommonMark Spec 0.31.2; GitHub Flavored Markdown Spec.
- WCAG 2.2; EN 301 549; Directive (EU) 2019/882 (European Accessibility Act).
- RFC 8259 (JSON), RFC 6902 (JSON Patch, used for diff output), RFC 9052/9053 (COSE, used by C2PA), RFC 8949 (CBOR).
- ISO/IEC 19566-5 (JUMBF) as referenced by C2PA.

## 3. Concepts and model

```csharp
// EN-01
public static DeckDiff Diff(Presentation before, Presentation after, DiffOptions? options = null);
public static MergeResult Merge(Presentation baseDeck, Presentation ours, Presentation theirs, MergeOptions? options = null);

// EN-03
public static BindResult Bind(this Presentation template, JsonElement data, BindOptions? options = null);

// EN-05
public static InspectionReport Inspect(this Presentation p, InspectionOptions? options = null);
public static SanitizeResult Sanitize(this Presentation p, SanitizeOptions options);   // NotRemoved says what stays and why

// EN-06
public sealed record BrandKit(
    IReadOnlyList<string> AllowedFonts, IReadOnlyList<ColorSpec> Palette, Length MinFontSize,
    Length GridSpacing, IReadOnlyList<LogoRule> Logos, IReadOnlyList<TitleRule> Titles);
public static BrandKit DeriveBrandKit(this Presentation template);

// EN-08
public static void ExportXliff(this Presentation p, Stream xliff, XliffOptions options);
public static ImportResult ImportXliff(this Presentation p, Stream xliff, XliffImportOptions? options = null);

// EN-10
public static void WriteSarif(this IEnumerable<Finding> findings, Stream output, SarifOptions? options = null);

// EN-14
public IReadOnlyList<OperationLogEntry> OperationLog { get; } // on Presentation when logging is enabled
public static ReplayResult Replay(this Presentation p, IEnumerable<OperationLogEntry> log, ReplayOptions? options = null, CancellationToken cancellationToken = default);
```

Every enhancement is reachable through operations or read-only tools ([38](38-ai-agent-interface.md)); section 12 lists them.

## 4. Functional requirements

### 4.1 EN-01 Deck diff and merge

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-001 | `Diff` MUST compare two presentations structurally and report added, removed, moved and changed slides, shapes, text, tables, charts, media, notes, comments, sections, theme and properties, each with element refs from both decks. | P1 | M3 | U |
| FR-ENH-002 | Slides and shapes MUST be matched by ID first, then by creation ID (`p14:creationId`, `a16:creationId`), then by content similarity above a configurable threshold (default 0.8). | P1 | M3 | U |
| FR-ENH-003 | Text changes MUST be reported at word granularity with run-level formatting changes listed separately. | P1 | M3 | U |
| FR-ENH-004 | `DeckDiff` MUST serialize to JSON and to RFC 6902 JSON Patch against `DeckView` `Full` documents. The JSON names every slide with a change (refs before and after, position, title), so that a summary needs no deck. | P2 | M3 | U |
| FR-ENH-005 | A visual diff MUST render changed slides side by side with highlighted regions, reusing the before/after renderer of [38](38-ai-agent-interface.md). | P1 | M3 | V |
| FR-ENH-006 | `Merge` MUST perform a three-way merge at element granularity, apply non-conflicting changes from both sides, and report conflicts with both values and refs. A copy of ours receives the changes of theirs that are in no conflict, and the saved result is compared with both sides, so a change that the merge cannot make is a conflict with both values, whatever the policy is, and is never lost silently. | P2 | M4 | U |
| FR-ENH-007 | Merge conflict policy MUST be selectable: `Fail`, `PreferOurs`, `PreferTheirs`, `KeepBoth` (duplicates conflicting shapes or slides with a suffix). | P2 | M4 | U |
| FR-ENH-008 | Diff and merge MUST be deterministic and MUST NOT modify their inputs. | P1 | M3 | U |
| FR-ENH-009 | A human-readable change summary (Markdown) MUST be producible from a `DeckDiff` without AI; `PowerSharp.Ai` MAY add a model-written summary. | P1 | M3 | U |
| FR-ENH-010 | `DiffOptions` MUST select the compared scopes (slides, masters and layouts, theme, properties, notes, comments, media), the similarity threshold, text comparison (case and whitespace sensitivity) and whether formatting-only changes are reported. | P1 | M3 | U |
| FR-ENH-011 | Merge MUST treat slide moves, reorders and deletions as structural changes (delete versus edit of the same element is a conflict; move versus edit applies both) and MUST remap IDs that collide between the two sides. | P2 | M4 | U |

### 4.2 EN-02 Deck-as-code

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-020 | A deck MUST be exportable to a folder layout: `deck.json` (presentation-level data), `slides/NNNN-<slideId>.json`, `masters/`, `layouts/`, `themes/`, `media/<sha256>.<ext>`, with stable key order and two-space indentation. Parts that several pages use are in `shared` of `deck.json`, and the names of the parts in `partNames`. | P2 | M6 | R |
| FR-ENH-021 | The text representation MUST be lossless: importing it and saving PPTX MUST produce a package semantically identical to saving the original (preserved payloads stored verbatim as strings). | P2 | M6 | R |
| FR-ENH-022 | Unchanged slides MUST serialize byte-identically across exports so version-control diffs show only real changes. | P2 | M6 | R |
| FR-ENH-023 | The format MUST carry a schema version and be validated against a published JSON schema on import. Names in the root of the folder that begin with a dot are ignored; every other name outside the layout, every link and every member that occurs twice MUST be refused. | P2 | M6 | C |
| FR-ENH-024 | A single-file JSON variant MUST exist for transport (APIs, agents). | P2 | M6 | U |
| FR-ENH-025 | The CLI MUST offer `powersharp code export <deck> <folder>` and `powersharp code import <folder> <deck>`, with `--single-file` for the transport variant. | P2 | M6 | U |

### 4.3 EN-03 Template data binding

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-040 | `Bind` MUST replace `{{path}}` tokens in text runs with values from a JSON document, keeping the formatting of the run where the token starts. | P1 | M2 | U |
| FR-ENH-041 | Placeholders and shapes MUST be bindable by name or alt-text key (`bind:path`) without tokens in the text. A marker is a word of the name or the alternative text: `bind:path[;fit=contain\|cover\|stretch]`, `bind:if=[!]path` or `bind:each=path`. It ends before white space outside of quotes. Binding removes the marker and keeps the other words. | P1 | M2 | U |
| FR-ENH-042 | Block constructs MUST be supported: `{{#each path}}…{{/each}}` within a text body (repeat paragraphs), table rows (repeat a template row), and slides (repeat a slide marked `bind:each=path`). | P1 | M2 | U |
| FR-ENH-043 | Conditional constructs `{{#if path}}…{{else}}…{{/if}}` MUST work for paragraphs, shapes (via `bind:if`) and slides. `bind:if` means the slide when it stands beside `bind:each`, or on a shape that is only a marker: no text, no placeholder, and hidden or without style, fill and outline. Shapes that are only markers are removed. A missing value is false. | P1 | M2 | U |
| FR-ENH-044 | Images MUST be bindable from data URIs or caller-resolved references, with fit `contain`/`cover`/`stretch`. A null or blank image removes the picture; an empty placeholder stays. Images have at most 32 MiB, SVG 8 MiB, and the pixel limits of `ResourceLimits`. | P1 | M2 | U |
| FR-ENH-045 | Charts MUST be bindable from arrays (categories and series) and update the embedded workbook and caches. | P1 | M4 | U |
| FR-ENH-046 | Formatting filters MUST be available: `number`, `percent`, `currency`, `date`, `upper`, `lower`, `truncate(n)`, with culture taken from `BindOptions.Culture` (default invariant). | P1 | M2 | U |
| FR-ENH-047 | The binder MUST NOT evaluate arbitrary code; expressions are limited to paths, filters, `#each`, `#if`, `else`, `@index`, `@first`, `@last`. | P0 | M2 | U |
| FR-ENH-048 | `ExtractBindingSchema` MUST produce a JSON schema of the data a template expects, so a model can generate valid data. | P1 | M2 | U |
| FR-ENH-049 | `BindResult` MUST report unresolved paths, overflowed shapes (via the layout service) and created slides with refs. | P1 | M2 | U |
| FR-ENH-050 | Binding MUST remove consumed tokens and binding markers from the output, and unresolved paths MUST follow `BindOptions.Unresolved` (`Keep`, `Blank`, or `Error` with `PSA4003`). When `BindOptions.Schema` holds a binding schema, data that does not follow it, such as a missing required path, fails with `PSA4003` whatever the policy says. | P1 | M2 | U |
| FR-ENH-051 | Tokens split across runs (for example after spell-check or editing) MUST be recognized by joining the run text of a paragraph before parsing; the replacement MUST take the formatting of the run where the token starts, and token fragments in the other runs MUST be removed. | P1 | M2 | U |
| FR-ENH-052 | Table-row repetition MUST clone the marked template row once per item with its height, cell formatting and borders, and MUST leave rows outside the block unchanged. | P1 | M2 | U |
| FR-ENH-053 | `Bind` MUST work on a copy unless `BindOptions.InPlace` is set, and MUST run on the operations engine so `bindTemplate` and the typed API behave identically (FR-ARC-090). | P1 | M2 | U |

### 4.4 EN-04 Markdown to deck

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-060 | A CommonMark 0.31.2 parser with GFM tables, strikethrough, task lists and autolinks MUST be implemented in `PowerSharp.Import.Markdown`. | P1 | M3 | U |
| FR-ENH-061 | Slides MUST be split on thematic breaks (`---`) or on level-1/level-2 headings (configurable). | P1 | M3 | U |
| FR-ENH-062 | YAML-style front matter (a documented key subset: title, template, theme, size, footer, paginate) MUST be parsed with a minimal built-in parser. A broken front matter fails the import with `PSA4004`; an unknown key or value is a note of the report. `size` is one of 16:9, 16:10, 4:3, A4, A3 and letter. | P1 | M3 | U |
| FR-ENH-063 | Content MUST map to the outline model of `DeckBuilder` ([38](38-ai-agent-interface.md) section 9): headings to titles, lists to bullets with levels, tables to tables, images to pictures, blockquotes to quote layouts, fenced code to monospace text with optional team-authored syntax highlighting (P2), `$$…$$` to equations via the LaTeX converter ([19](19-math.md)). A `$$` formula begins at the start of a line and ends at the end of the same or a later line, with no blank line in it; fenced code of the language `math` is one too. `$…$` in text is a formula only with `EnableInlineMath`: the first dollar sign has no white space behind it, the last one none before it and no digit behind it. LaTeX that cannot be read stays as monospace text with a note. A formula in a title, a subtitle or a table cell stays text with a note, because the outline has plain text there. | P1 | M3 | U |
| FR-ENH-064 | HTML comments of the form `<!-- notes: … -->` MUST become speaker notes; `<!-- layout: name -->` MUST select a layout. | P1 | M3 | U |
| FR-ENH-065 | Exporting a deck built from Markdown with the Markdown exporter ([30](30-web-exports.md)) in `PowerSharpRoundTrip` mode MUST re-import to an equivalent deck. The language of fenced code is kept in the shape tag `POWERSHARP.CODE` (`language:lines` for each block, separated by semicolons). A slide names its layout, so the import needs the same template. | P2 | M6 | R |
| FR-ENH-066 | Markdown import MUST return the `BuildReport` of [38](38-ai-agent-interface.md) section 9 extended with the source line range of each outline item. | P1 | M3 | U |

### 4.5 EN-05 Document inspector and sanitization

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-080 | `Inspect` MUST report: comments and authors, speaker notes, hidden slides, hidden shapes, off-slide content, shapes covered by other shapes, tiny or transparent text, document properties with personal information (author, last modified by, company, manager), custom properties and custom XML, embedded files and OLE packages, linked external files and URLs, macros, recordings and timings, embedded fonts, thumbnails, revision and creation IDs, unused masters/layouts/media, and sensitivity labels. The category `operationLog` reports the operation log that is embedded in the package or that the next save embeds, with the number of its entries and never a text of it. | P1 | M3 | U |
| FR-ENH-081 | Each inspection finding MUST carry a category, refs, a size or count, and the sanitize option that removes it. | P1 | M3 | U |
| FR-ENH-082 | `Sanitize` MUST remove exactly the categories selected in `SanitizeOptions` and report every removal. | P1 | M3 | U |
| FR-ENH-083 | Deterministic PII detectors MUST find e-mail addresses, phone numbers (E.164 and common national formats), payment card numbers (Luhn-checked), IBANs (checksum-checked), IP addresses, and configurable regex patterns, in all text including notes, comments, alt text, properties and chart data. | P1 | M3 | U |
| FR-ENH-084 | Redaction MUST replace matched text with a configurable mask while preserving run formatting, and MUST also redact cached copies (chart caches, SmartArt drawings, thumbnails regenerated or removed). Every place that holds text MUST be either redacted or named in the report as not covered, with the reason: not examined (pictures, media, fonts, macros, binary objects), a number that cannot hold a mask, not writable, or still in the saved file. The redaction searches the file that a save gives, embedded packages included, before it reports. In charts, the names of worksheets, the headers of tables and the captions that charts cache from them are masked, and the formulas follow the new names; the picture for programs that do not know an extended chart is replaced when anything of its chart was masked. | P1 | M3 | U |
| FR-ENH-085 | AI-based entity detection MAY be plugged in from `PowerSharp.Ai` through `IPiiDetector`. | P2 | M6 | U |

### 4.6 EN-06 Brand kits

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-100 | `BrandKit` MUST define allowed font families, a color palette (theme slots and extra colors with tolerance in ΔE2000, default 3.0), minimum font size, spacing grid, logo rules (image hash, allowed positions and sizes) and title rules (position and size per layout). | P1 | M3 | U |
| FR-ENH-101 | `DeriveBrandKit` MUST build a kit from a template's theme, layouts and master logo pictures. | P1 | M3 | U |
| FR-ENH-102 | Brand lint rules PSL4001–PSL4009 (section 12) MUST report violations with refs and suggested operations. | P1 | M3 | U |
| FR-ENH-103 | `applyBrandKit` MUST fix fonts, snap colors to the nearest palette color, snap positions to the grid within tolerance, and reposition titles, reporting each change. What it cannot or may not fix MUST be warned about with `PSA4013`. | P2 | M4 | U |
| FR-ENH-104 | Brand kits MUST serialize to and from JSON with a published schema. | P1 | M3 | U |

### 4.7 EN-07 Slide-size change with reflow

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-120 | Changing slide size MUST support `Scale` (uniform), `Fit` (letterbox), `Stretch` and `Reflow` modes; the first three cover the inventoried `SlideSizeScaleType` behaviours. | P0 | M2 | U |
| FR-ENH-121 | `Reflow` MUST re-anchor placeholders to the matching placeholders of the resized layouts, re-flow text with autofit, keep non-placeholder shapes relative to the nearest edge, and report shapes that could not be placed. A placeholder keeps its distance m to the nearer edge and its size is multiplied by (W' − 2m) ÷ (W − 2m), the room between two such margins; one that is further than a quarter of the smaller slide from both edges is placed in proportion to the slide. The crop of a picture placeholder changes so that the image is not distorted. Pictures, media, embedded objects, groups, turned shapes, shapes as wide as high and shapes with a locked aspect ratio keep their proportions: they get as large as fits into the mapped place, at the same edges. A picture that covers the slide goes on covering it, with another crop. A connector glued at both ends follows its shapes. After a resize, text without autofit that fitted before and does not fit any more gets normal autofit, and text with autofit is fitted again; text that never fitted keeps what it has. A shape with more than 10% of its area outside the slide or over a placeholder is reported with `PSA4007`, which says so when it was like that before the resize. Masters and layouts are not changed. | P2 | M4 | V |
| FR-ENH-122 | Reflow MUST be previewable through vision renders before applying. | P2 | M4 | V |

### 4.8 EN-08 Localization workflow

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-140 | `ExportXliff` MUST write XLIFF 2.1 with one unit per paragraph (configurable: per shape), inline codes for runs with distinct formatting, fields and line breaks, and notes, comments, alt text and chart text as optional groups. Runs that differ in fill, outline or effects are spans of their own, so an import keeps them. | P1 | M4 | C |
| FR-ENH-141 | `ImportXliff` MUST map translated units back by unit ID, restore inline codes to runs, set language tags, and report missing, extra or malformed units. | P1 | M4 | U |
| FR-ENH-142 | Pseudo-localization MUST expand text by a configurable factor (default 1.4), add accented characters and brackets, and run overflow lint to find layout risks before translation. | P1 | M4 | U |
| FR-ENH-143 | RTL mirroring MUST flip slide geometry horizontally for RTL target languages (positions, flips, connector routes, table column order, chart axes where meaningful) while keeping images and logos unmirrored unless flagged. | P2 | M4 | V |
| FR-ENH-144 | PowerSharp MUST NOT implement translation memories; XLIFF MUST be the interchange point with external translation tools. | P1 | M4 | A |
| FR-ENH-145 | XLIFF unit IDs MUST be stable across exports of an unchanged deck (derived from slide ID, shape ID and paragraph index), so translation tools can match updated files. | P1 | M4 | U |

### 4.9 EN-09 Content provenance and AI disclosure

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-160 | `PowerSharp.Provenance` MUST create and sign C2PA manifests (claims, assertions incl. `c2pa.actions` with `c2pa.created`/`c2pa.edited`, digital source type, ingredients) with caller-supplied X.509 credentials, using COSE signatures. | P1 | M6 | C |
| FR-ENH-161 | Manifests MUST be embeddable in exported JPEG (APP11 JUMBF), PNG (`caBX` chunk) and PDF (embedded file per C2PA), and attachable as a sidecar `.c2pa` file for any output. | P1 | M6 | C |
| FR-ENH-162 | For PPTX, PowerSharp MUST store the manifest store in the entry that C2PA defines for ZIP-based formats (appendix A.6: `META-INF/content_credential.c2pa`, stored, not encrypted, bound by the hash of the collection), and MUST preserve it on round-trip. Until that is built and PowerPoint was seen to open such a file, a custom part with a documented content type and relationship holds it (decision D-014): its data hash covers the bytes of the whole file and leaves out the content of the part and the two CRC-32 fields of its ZIP entry, and a verifier MUST compare both fields with the content. | P2 | M6 | R |
| FR-ENH-163 | Images and slides generated or edited by `PowerSharp.Ai` MUST be marked: IPTC Digital Source Type in image XMP (`trainedAlgorithmicMedia` or `compositeWithTrainedAlgorithmicMedia`), an AI-generation record in the deck's provenance part, and optional visible disclosure text per `DisclosureOptions`. | P1 | M6 | U |
| FR-ENH-164 | Reading and verifying C2PA manifests in imported images MUST be supported, with results exposed in `DeckView` `Full` and in inspection reports. | P2 | M6 | U |
| FR-ENH-165 | `Inspect` MUST flag AI-generated content without disclosure when a policy requires it (PSL4020). | P1 | M6 | U |
| FR-ENH-166 | Signing MUST go through a caller-supplied `IProvenanceSigner` (certificate chain plus a signing callback, so keys can stay in a hardware module or key vault) supporting the C2PA algorithms ES256, ES384, ES512, PS256, PS384 and PS512. | P1 | M6 | U |
| FR-ENH-167 | Manifests MUST include a hard binding to the output bytes (data-hash assertion with exclusion ranges for the embedded manifest) and MAY include an RFC 3161 timestamp from a caller-supplied TSA client. | P1 | M6 | C |

### 4.10 EN-10 SARIF reports

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-180 | Lint findings, inspection findings, security findings and conformance results MUST be writable as SARIF 2.1.0 with rule metadata (ID, name, help text from the code catalog), levels, and locations using element refs as logical locations and part paths as physical locations. | P1 | M2 | C |
| FR-ENH-181 | SARIF output MUST validate against the SARIF 2.1.0 schema and be deterministic. | P1 | M2 | C |
| FR-ENH-182 | The CLI MUST offer `--sarif <path>` on `lint`, `inspect`, `scan` and `validate`. | P1 | M3 | U |
| FR-ENH-183 | The SARIF `tool.driver` MUST carry name `PowerSharp`, the package version, `informationUri`, and every rule that produced a result with `shortDescription`, `fullDescription`, `helpUri` into the code catalog and `defaultConfiguration.level`; results MUST be sorted by rule ID, then by location. | P1 | M2 | U |
| FR-ENH-184 | SARIF logical locations MUST use canonical element refs as `fullyQualifiedName` with a `kind` (`slide`, `shape`, `text`, `cell`, `chart`, `comment`), and physical locations MUST use the package part name without its first slash (`ppt/slides/slide3.xml`), which would leave the base, relative to an `originalUriBaseIds` entry for the input file. | P1 | M2 | U |
| FR-ENH-185 | Findings with suggested operations MUST be written as SARIF `fixes` with a description, carrying the operations as JSON in the fix's property bag. | P2 | M2 | U |

### 4.11 EN-11 Security scanning

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-200 | `ScanSecurity` MUST report: VBA auto-run entry points and risky API patterns (using the static report of [33](33-vba.md)), OLE packages containing executables or scripts (by signature and extension), ActiveX controls, external links and their schemes, `javascript:`/`file:`/`vbscript:` hyperlinks, links whose display text differs from the target domain, embedded fonts with restricted licensing, and oversized or malformed parts. | P1 | M5 | U |
| FR-ENH-201 | Scanning MUST be static: no code execution, no network access, no OLE activation. | P0 | M5 | U |
| FR-ENH-202 | Each finding MUST have a severity, a rule (PSL40xx, or a rule name `security.*` or of the macro scan where no PSL code fits) and the sanitize category that removes the risk, or none when no category does, as for an oversized or malformed part. | P1 | M5 | U |
| FR-ENH-203 | `ScanSecurity` MUST build on the per-format reports instead of re-analysing: `VbaProject.Analyze` and its `MacroRiskReport` ([33](33-vba.md) FR-VBA-160) for macros, `OleRiskFlags` ([32](32-security.md) FR-SEC-210) for embedded objects, and the shared `ConversionReport` of [22](22-ppt-binary-io.md) §3.3 for content dropped or changed when a legacy file was loaded; each source finding MUST keep its original code next to the PSL40xx rule it maps to. | P1 | M5 | U |

### 4.12 EN-12 Accessibility remediation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-220 | An accessibility report MUST map lint findings to WCAG 2.2 success criteria and EN 301 549 clauses, with pass/fail/not-applicable per criterion. | P1 | M3 | U |
| FR-ENH-221 | `fixReadingOrder` MUST compute a visual reading order (top-to-bottom, left-to-right, RTL-aware, title first) and reorder the shape tree or set the reading-order extension, reporting changes. | P1 | M3 | U |
| FR-ENH-222 | `fixTableHeaders` MUST set header rows on tables whose first row is visually distinct. | P1 | M3 | U |
| FR-ENH-223 | `fixContrast` MUST propose the nearest theme or palette color meeting WCAG 2.2 AA against the effective background. | P1 | M3 | U |
| FR-ENH-224 | Alt text generation is delegated to `PowerSharp.Ai` ([39](39-ai-services-mcp.md)); without it, `fixAltText` MUST only mark obviously decorative elements (lines, background shapes) and report the rest. | P1 | M3 | U |

### 4.13 EN-13 Template source generator

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-240 | `PowerSharp.Generators` (an incremental Roslyn source generator, build-time only) MUST read `.potx`/`.pptx` files declared as `AdditionalFiles` and generate typed classes per layout with properties per placeholder (by name and type). | P2 | M6 | U |
| FR-ENH-241 | Generated code MUST be NativeAOT compatible and MUST NOT use reflection. | P2 | M6 | C |
| FR-ENH-242 | Mismatches between generated types and the template at run time MUST raise a clear exception naming the layout and placeholder. | P2 | M6 | U |

### 4.14 EN-14 Operation log, replay and audit

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-260 | With `EnableOperationLog`, every applied operation batch MUST be recorded with timestamp (from `TimeProvider`), actor (caller-supplied), versions before and after, and the operations. | P1 | M2 | U |
| FR-ENH-261 | The log MUST export and import as JSON Lines with a published schema. | P1 | M2 | U |
| FR-ENH-262 | `Replay` MUST re-apply a log to a deck at the matching version and fail with `PSA4001` on version mismatch unless `AllowRebase` is set. Without `AllowRebase` the versions of the whole log are checked before anything is applied. Each entry is atomic; the entries before one that fails stay applied, and the `ReplayResult` lists applied and conflicting entries. | P1 | M2 | U |
| FR-ENH-263 | The log MAY be embedded in the deck (custom part) when `EmbedOperationLog` is set, and is otherwise kept outside the file. The option is `PptxSaveOptions.EmbedOperationLog`. `LoadOptions.EnableOperationLog` restores the entries, and new ones go on with their numbers. A damaged log or one over 64 MiB is not read and stays in the package; it is no reason to refuse the deck. A save of some of the slides writes no log. The log holds texts that the deck no longer shows and the names of actors, so `Inspect` MUST report it, `Sanitize` MUST remove it, and a redaction MUST remove or redact it (T40.30.07). The batch that removes the log is not recorded in it, because its entry would keep the name of the actor in a cleaned file; one sequence number is left out instead, so that a reader sees that something is missing. The log that an agent host keeps beside the deck is another one (D-171). | P2 | M4 | R |

### 4.15 EN-15 Rehearsal estimates

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-280 | `EstimateRehearsal` MUST estimate per-slide speaking time from notes word count (configurable words per minute, default 130), animation and transition durations, and media lengths. Media count only with what they play longer than the effects of their step, so that nothing counts twice; media that go on over other slides count nothing, and media that repeat count once. Media whose duration is not known are listed. A step that only starts a sound or a video counts one millisecond as animation and the rest of its time as media. The tool `estimateRehearsal` answers with the schema `rehearsal-report`; hidden slides are listed and are not in the total, and a value out of range is `PSA3806`. | P2 | M6 | U |
| FR-ENH-281 | Notes readability metrics (sentence length, words per slide) MUST be reported as info findings. The finding has the rule ID `notesReadability` and no code. The limits are 25 words for the average sentence and 200 words for a slide. | P2 | M6 | U |

### 4.16 EN-16 Agent skills

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-300 | The repository MUST ship agent instruction files describing how to use PowerSharp correctly: a skill folder for Claude Code-style agents (`SKILL.md` + references), GitHub Copilot custom instructions, and `llms.txt` ([38](38-ai-agent-interface.md)). | P1 | M3 | M |
| FR-ENH-301 | Instruction files MUST be generated or checked against the public API and operation schemas in CI so they cannot drift. | P1 | M3 | C |
| FR-ENH-302 | The skill folder MUST contain task recipes (create from outline, edit with operations, fix lint findings, translate, export) whose operation JSON is validated against the published schemas in CI. | P1 | M3 | C |

### 4.17 EN-17 Deployment profiles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-320 | A browser sample (Blazor WebAssembly) MUST load a PPTX, render a slide with the managed backend and export PDF entirely client-side. | P1 | M7 | C |
| FR-ENH-321 | A serverless sample (NativeAOT container) MUST convert PPTX to PDF with cold start under 300 ms on linux-x64 (excluding the conversion itself). | P1 | M7 | B |
| FR-ENH-322 | Trimming profiles MUST be documented with measured sizes for the core, core+rendering, and full feature sets. | P1 | M7 | B |

### 4.18 EN-18 Render cache

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-340 | Rendering MUST offer a content-addressed cache keyed by a hash of the slide's effective content, fonts and render options, so unchanged slides are not re-rendered between agent iterations. | P1 | M3 | B |
| FR-ENH-341 | Cache storage MUST be pluggable (memory default, caller-supplied distributed store) and bounded. | P1 | M3 | U |
| FR-ENH-342 | Cache hits MUST be byte-identical to fresh renders. | P1 | M3 | V |

## 5. Serialization mapping

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ENH-001 | The provenance part (EN-09) MUST use content type `application/vnd.powersharp.c2pa+cbor` (pending decision D-014) at `/powersharp/provenance/manifest.c2pa` with a relationship of type `http://schemas.powersharp.dev/2026/relationships/provenance` from the package root. | P2 | M6 | R |
| SR-ENH-002 | The embedded operation log (EN-14) MUST use `/powersharp/oplog/log.jsonl` with content type `application/x-ndjson` and a package-root relationship of type `http://schemas.powersharp.dev/2026/relationships/oplog`. | P2 | M4 | R |
| SR-ENH-003 | Binding markers (EN-03) MUST be stored only in shape names, alt text or text tokens, so templates remain ordinary PPTX files that PowerPoint opens unchanged. | P1 | M2 | R |
| SR-ENH-004 | PowerSharp-defined parts MUST be ignorable by Office: unknown relationship types and parts are preserved by PowerPoint, and PowerSharp MUST NOT require them to open a deck. | P1 | M4 | R |

## 6. Behaviour and algorithms

- **Similarity for diff matching (FR-ENH-002):** weighted score of text Jaccard similarity on word shingles (0.5), geometry overlap IoU (0.3) and kind/style equality (0.2). Hungarian assignment over the score matrix per slide.
- **Visual reading order (FR-ENH-221):** cluster shapes into rows by vertical overlap ≥ 50% of the smaller height, order rows top-down, order shapes within a row by x (reversed for RTL), place the title placeholder first. All other shapes, placeholders or not, follow by their place, so that the order is the one that PSL3811 measures (FR-SCN-408); with an order of their own for placeholders, the fix could leave the finding.
- **Brand-kit derivation (FR-ENH-101):** allowed fonts are the Latin and East Asian theme fonts of the masters; the palette is the twelve theme slots; the minimum size is the smallest first-level default size of the layout body placeholders; the grid is the greatest common divisor of the layout placeholder edge positions in whole points, at least 4 pt; a picture placeholder is not a logo. convert to CIELAB (D65), pick the palette entry with the smallest ΔE2000, snap only when ΔE ≤ the kit tolerance, otherwise report. The suggestion of PSL4002 therefore carries the kit with `colorTolerance` raised to the measured ΔE.
- **Grid and title fixes (FR-ENH-103):** the grid starts at the top left of the slide. PSL4004 reports an edge more than 0.5 pt (threshold `maxOffsetPt`) from a grid line; a fix moves the edges within the kit's snap tolerance. Titles that a title rule places and glued connectors are not held to the grid. PSL4003 has no automatic fix.
- **Binding scope rules (FR-ENH-042):** inside `#each`, paths resolve against the current item first, then parents; `@index` is zero-based; `../` walks up one scope.
- **Pseudo-localization (FR-ENH-142):** map ASCII letters to accented look-alikes, pad with `~` characters to reach the expansion factor, wrap in `[` `]`, keep placeholders and fields intact.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-ENH-001 | Visual diffs MUST highlight changed regions with a semi-transparent overlay drawn as a display-list layer and list changed refs in a legend. | P1 | M3 | V |
| RR-ENH-002 | Reflow and RTL-mirroring previews MUST render through the normal scene pipeline without modifying the deck. | P2 | M4 | V |
| RR-ENH-003 | Optional visible AI-disclosure text MUST render as a normal text shape placed per `DisclosureOptions` (default bottom-right of the slide, 8 pt, theme text color at 70% opacity). | P1 | M6 | V |

## 8. Errors, limits and security

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-400 | Template binding MUST bound repetition (default 10,000 generated paragraphs, 1,000 generated slides) and nesting depth (default 16) and fail with `PSA4002` beyond them. Each repetition inside a paragraph counts as a generated paragraph. One binding inserts at most 64 Mi UTF-16 units; more fails with `PSA4002` (`MaxInsertedCharacters`). The tables of charts, categories times series, are counted over the whole binding against `ResourceLimits.MaxChartDataPoints` before they are made, and a chart has at most `ResourceLimits.MaxChartSeries` series. | P0 | M2 | U |
| FR-ENH-401 | Markdown import MUST bound input size, nesting depth and generated slides, and MUST NOT fetch remote images except through the resource resolver ([05](05-diagnostics-limits-resources.md)). | P0 | M3 | U |
| FR-ENH-402 | Sanitize MUST never leave dangling relationships or orphaned parts; the result MUST pass the round-trip validator. | P0 | M3 | R |
| FR-ENH-403 | C2PA signing keys MUST be supplied by the caller; PowerSharp MUST NOT generate, store or log private keys. | P0 | M6 | A |
| FR-ENH-404 | XLIFF import MUST reject documents with DTDs or external entities. | P0 | M4 | U |
| FR-ENH-405 | Diff and merge MUST bound comparison work (default 2,000 slides per deck, 10,000 shapes per slide pair, 1,000,000 similarity cells) and fall back to ID-only matching with a warning beyond it. `DiffOptions.Limits` sets the limits and `DiffOptions.Diagnostics` receives the warning (PS4001). | P1 | M3 | U |
| FR-ENH-406 | Deck-as-code import MUST validate against the schema before building any model, bound file count and file sizes, and reject paths that escape the folder. | P0 | M6 | U |
| FR-ENH-407 | XLIFF export and import MUST bound unit count and inline-code nesting and use the safe XML reader settings of [06](06-packaging.md). | P0 | M4 | U |
| FR-ENH-408 | C2PA manifest reading MUST bound JUMBF box nesting, CBOR nesting depth and manifest size (default 16 MiB), and MUST report malformed manifests as invalid results, never as exceptions escaping the API. | P0 | M6 | F |
| FR-ENH-409 | The render cache MUST bound memory (default 256 MiB, LRU eviction) and include the PowerSharp version, font-set identity and render options in its key. The font faces and images are part of the key through the content hash of the display list. A slide is taken as unchanged without building it only when nothing outside the model can change it (no overlay, resolver, diagnostics sink, date field, live zoom or font options of the caller). | P1 | M3 | U |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-ENH-001 | `Diff` of two 50-slide decks MUST finish in under 150 ms after warm-up, excluding rendering. | P1 | M3 | B |
| NFR-ENH-002 | `Bind` of a 20-slide template with 500 tokens MUST finish in under 50 ms excluding layout services. | P1 | M2 | B |
| NFR-ENH-003 | `Inspect` of a 100-slide deck MUST finish in under 200 ms without reading media payloads. | P1 | M3 | B |
| NFR-ENH-004 | Render-cache lookups MUST add under 1 ms per slide. | P1 | M3 | B |
| NFR-ENH-005 | `Sanitize` with every category on a 100-slide deck MUST finish in under 500 ms excluding thumbnail regeneration. | P2 | M3 | B |
| NFR-ENH-006 | Markdown import of a 50-slide document MUST finish in under 100 ms excluding layout services and image decoding. | P2 | M3 | B |
| NFR-ENH-007 | XLIFF export of a 100-slide deck MUST finish in under 200 ms. | P2 | M4 | B |
| NFR-ENH-008 | `ScanSecurity` of a 100-slide deck MUST finish in under 300 ms, reading at most the first 64 KiB of each embedded object for signature checks (FR-SEC-212 says what happens when they are not enough). | P2 | M5 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-ENH-001 | Diff and merge MUST have a fixture suite of deck pairs/triples covering every change kind and conflict policy. | P1 | M3 | U |
| TR-ENH-002 | Deck-as-code MUST round-trip the full M1 corpus losslessly. | P2 | M6 | R |
| TR-ENH-003 | Binding MUST have fixtures for every construct, filter, limit and error. | P1 | M2 | U |
| TR-ENH-004 | Markdown import MUST pass the CommonMark 0.31.2 spec examples (parser level) and a slide-mapping fixture suite. | P1 | M3 | C |
| TR-ENH-005 | Inspector and sanitizer MUST have seeded decks containing every hidden-data category and PII pattern. | P1 | M3 | U |
| TR-ENH-006 | SARIF output MUST validate against the official schema in CI. | P1 | M2 | C |
| TR-ENH-007 | C2PA output MUST verify with the C2PA reference tooling in CI (external tool). | P1 | M6 | C |
| TR-ENH-008 | XLIFF output MUST validate against the XLIFF 2.1 schemas. | P1 | M4 | C |
| TR-ENH-009 | Brand kits MUST have fixtures for every brand rule, derivation from three templates, and verification that applying the suggested operations clears the finding. | P1 | M3 | U |
| TR-ENH-010 | Security scanning MUST have seeded decks for every PSL4030–PSL4034 case and benign look-alikes that MUST NOT be flagged. | P1 | M5 | U |
| TR-ENH-011 | Accessibility remediation MUST have fixtures for reading order, table headers, contrast and decorative marking with expected results. | P1 | M3 | U |
| TR-ENH-012 | The template source generator MUST have generator snapshot tests and a compile-and-run test against a sample template. | P2 | M6 | U |
| TR-ENH-013 | Operation-log tests MUST cover exact replay, version mismatch, rebase and JSON Lines schema validation. | P1 | M2 | U |
| TR-ENH-014 | Render-cache tests MUST prove byte-identical hits, invalidation by every input that affects output (content, fonts, options, version) and the memory bound. | P1 | M3 | U |
| TR-ENH-015 | Every operation and tool of section 12 MUST have tests for valid apply, each error code, dry run and rollback, as TR-AIX-002 requires. | P1 | M2–M6 | U |
| TR-ENH-016 | Reflow and RTL mirroring MUST have visual fixtures comparing previews with expected renders. | P2 | M4 | V |
| TR-ENH-017 | Rehearsal estimates MUST have fixtures with known notes length, animation and media durations. | P2 | M6 | U |
| TR-ENH-018 | Lint rules PSL4001–PSL4044 MUST each have positive and negative fixtures, and their suggested fixes MUST be verified to resolve the finding (TR-AIX-004). | P1 | M3–M6 | U |
| TR-ENH-019 | Deployment samples MUST run in CI: the Blazor WebAssembly sample in a headless browser and the serverless sample's cold-start measurement. | P1 | M7 | C |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| — | New capabilities with no inventoried counterpart | FR-ENH-001..342 | P1 | Slide-size scale modes (FR-ENH-120) also satisfy the inventoried `SlideSizeScaleType`, which is mapped in [07](07-document-model.md) |

## 12. AI surface

Operations (envelope and validation per [38](38-ai-agent-interface.md)):

| Operation / tool | Parameters | Errors |
|---|---|---|
| `diffDecks` (read-only tool) | `before` handle, `after` handle, `includeVisual` | PSA4010 deck not open |
| `mergeDecks` | `base`, `ours`, `theirs` handles, `policy` | PSA4011 unresolved conflicts with `Fail` |
| `bindTemplate` | `data` (JSON), `culture`, `unresolved`, `fit`, `schema`, `maxGeneratedParagraphs`, `maxGeneratedSlides`, `maxNestingDepth` (limits can only be lowered); `asNewDeck` is `BindTemplateOperation.RunAsNewDeck`, because the engine changes one open deck | PSA4002 limit exceeded, PSA4003 unresolved required path |
| `importMarkdown` | `markdown`, `template`, `splitOn` | PSA4004 parse failure (with line/column) |
| `inspectDocument` (read-only tool) | categories | — |
| `sanitizeDocument` | categories, PII patterns, mask | PSA4005 unknown category |
| `checkBrandKit` (read-only tool) / `applyBrandKit` | kit JSON or `fromTemplate` | PSA4006 invalid kit, PSA4013 violation not fixed (warning) |
| `resizeSlides` | `size` (preset name, or `width` and `height`), `mode` (`scale`/`fit`/`stretch`/`reflow`), both required | PSA3806 size out of range, or `reflow` without the layout services of PowerSharp.Rendering; PSA4007 reflow left shapes unplaced (warning) |
| `exportXliff` / `importXliff` | language, unit granularity | PSA4008 malformed XLIFF |
| `pseudoLocalize` | factor, targets, `asNewDeck` (default true; a batch changes the open deck and needs false) | PSA3806 factor not from 1.0 to 3.0, or a new deck asked of a batch |
| `mirrorForRtl` | target language, keep-unmirrored refs, slides (default: the whole deck with layouts and masters) | PSA3806 target language not written from right to left |
| `addProvenance` / `readProvenance` | assertions (a list of `{kind: created, edited or author, digitalSourceType, description, name, isOrganization}`), credential handle. The operation is in PowerSharp.Provenance; a host adds it to a session with its signers, and the tool `add_provenance` exists only in such a session | PSA4009 no credential configured |
| `scanSecurity` (read-only tool) | categories | — |
| `fixReadingOrder`, `fixTableHeaders`, `fixContrast`, `fixAltText` | targets or whole deck | — |
| `exportOperationLog` / `replayOperationLog` | range, allowRebase | PSA4001 version mismatch |
| `estimateRehearsal` (read-only tool) | words per minute | — |
| `exportDeckAsCode` (read-only tool) / `importDeckAsCode` | single-file JSON document | PSA4012 deck-as-code document fails schema validation (with JSON Pointer) |
| `extractBindingSchema` (read-only tool) | template handle | — |
| `deriveBrandKit` (read-only tool) | template handle | — |
| `previewReflow` (read-only tool) | size, mode, slides | PSA4007 (warning) as for `resizeSlides` |
| `checkAccessibility` (read-only tool) | standard (`wcag22`, `en301549`), `format` | — |

Lint rules owned by this chapter:

| Rule | Severity | Checks |
|---|---|---|
| PSL4001 | warning | Font family not in the brand kit |
| PSL4002 | warning | Color outside the palette tolerance |
| PSL4003 | warning | Required logo missing or outside allowed bounds |
| PSL4004 | info | Shape position off the spacing grid beyond tolerance |
| PSL4005 | info | Title position differs from the kit's title rule for its layout |
| PSL4010 | warning | Pseudo-localized text overflows (translation risk) |
| PSL4011 | info | Manual line breaks inside localizable sentences |
| PSL4020 | warning | AI-generated content without disclosure where policy requires it |
| PSL4030 | error | VBA auto-run entry point present |
| PSL4031 | error | OLE package contains an executable or script |
| PSL4032 | warning | External link is relative or uses a scheme other than HTTPS; `mailto:`, `tel:` and `sms:` are not reported |
| PSL4033 | error | `javascript:`, `vbscript:`, `data:` or `file:` hyperlink, or a link to a program |
| PSL4034 | warning | Link text domain differs from the target domain; a sub or parent domain does not count as different |
| PSL4040 | info | Hidden slide or hidden shape contains content |
| PSL4041 | info | Content outside the slide area |
| PSL4042 | warning | Personal information in document properties |
| PSL4043 | info | Comments present |
| PSL4044 | warning | PII pattern detected (category and count; values are never echoed) |

FR rows for the AI surface:

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ENH-900 | Every operation and tool in this section MUST have a JSON schema, validator and tests per [38](38-ai-agent-interface.md). | P1 | M2–M6 | U |
| FR-ENH-901 | PII findings and redaction results returned to agents MUST NOT include the matched values, only categories, counts and refs. | P0 | M3 | U |
| FR-ENH-902 | The MCP server ([39](39-ai-services-mcp.md)) MUST expose `diffDecks`, `inspectDocument`, `sanitizeDocument`, `scanSecurity`, `bindTemplate`, `importMarkdown` and `checkBrandKit` as tools. | P1 | M3–M6 | C |
| FR-ENH-903 | The AI surface MUST also include the read-only tools `exportDeckAsCode` (single-file variant, FR-ENH-024), `extractBindingSchema`, `deriveBrandKit`, `previewReflow` (vision render of a proposed resize) and `checkAccessibility` (the report of FR-ENH-220), and the operation `importDeckAsCode` (error `PSA4012` when the document fails schema validation). | P1 | M2–M6 | U |
| FR-ENH-904 | Operations that produce a new deck (`mergeDecks`, `importMarkdown`, `importDeckAsCode`, `bindTemplate` with `asNewDeck`) MUST return a new deck handle and leave their inputs unchanged; operations that change the open deck MUST run in the operations engine's transaction with atomic rollback. | P1 | M2 | U |
| FR-ENH-905 | Read-only tools MUST be annotated read-only and idempotent; `sanitizeDocument`, `mergeDecks`, `applyBrandKit`, `resizeSlides`, `mirrorForRtl`, `importXliff` and `replayOperationLog` MUST be annotated destructive and support dry run. | P1 | M3 | U |
| FR-ENH-906 | Report-producing tools (`diffDecks`, `inspectDocument`, `scanSecurity`, `checkBrandKit`, `checkAccessibility`) MUST return compact JSON with refs and MUST offer a SARIF variant through `format: "sarif"`. | P1 | M3 | U |
| FR-ENH-907 | Every PSA40xx and PSL40xx code MUST have a catalog entry with remediation text (FR-AIX-091). | P1 | M2 | C |
| FR-ENH-908 | `DeckView` `Full` MUST include a `provenance` summary (manifest present, validation state, AI-generated markers) and, when `DescribeOptions` requests it, an `inspection` summary with counts per hidden-data category. | P2 | M6 | U |
| FR-ENH-910 | Brand rules PSL4001–PSL4005 MUST run only when a brand kit is supplied in `LintOptions`, report measured values (font family, ΔE2000, offset in points) and suggest `applyBrandKit` scoped to the offending refs. | P1 | M3 | U |
| FR-ENH-911 | PSL4010 MUST run on a pseudo-localized copy without modifying the deck and report the overflow per shape; PSL4011 MUST flag manual line breaks inside sentences that continue on the next line. PSL4010 is off by default, because it lays the whole deck out a second time and matters only for a deck that is to be translated; a host turns it on in `LintOptions`. | P1 | M4 | U |
| FR-ENH-912 | Security rules PSL4030–PSL4034 MUST suggest `sanitizeDocument` with the matching category and MUST NOT include script source or payload bytes in messages. | P1 | M5 | U |
| FR-ENH-913 | Inspector rules PSL4040–PSL4044 MUST be derived from inspection findings and suggest `sanitizeDocument` with the matching category; PSL4044 MUST report category and count only. | P1 | M3 | U |
| FR-ENH-914 | PSL4020 MUST be off by default and enabled by a disclosure policy in `LintOptions`. | P1 | M6 | U |

## 13. Open questions

1. D-014: PPTX embedding of C2PA manifests (custom part as specified, or wait for a C2PA-defined method). Default: custom part, revisit when C2PA publishes OOXML guidance. Owner decides.
2. D-015: Deck-as-code file format: JSON as specified, or offer YAML as well (needs an in-house YAML parser). Default: JSON only for 1.0. Owner decides.
3. D-016: Whether `PowerSharp.Provenance` may depend on `System.Formats.Cbor` (Microsoft, dotnet/runtime). Default: yes, add to the package-scoped allow-list. Owner decides.
4. Trust anchors for C2PA verification (threat model gap G-14). Chapter 40 §4.9 specifies how manifests are verified but not whether a valid signature from an unknown signer counts as trusted. Proposed: mirror NFR-NFR-181: "verified" never means "trusted" unless the caller supplies a trust list; verification results report the validity of the signature and the trust decision separately, and without a trust list the trust status is "unknown". Owner decides. Tracked as D-145.
5. Reporting ambiguous packages to scanners (threat model gap G-17). The inspector and the security scanner read the packages through the package layer, which keeps the first of duplicate part names (FR-PKG-034), so content that Office would load can stay invisible to a scan. Proposed: `ScanSecurity` reports every ambiguous package structure that the package layer flags (PS0612 and the related codes) as a finding, with the differential tests described in [06](06-packaging.md) §13 question 10. Decides: E40 with E06.
6. Slide-matching details that section 6 leaves open, implemented by T40.01.02 with these defaults: a shared slide id with different creation ids is two different slides; a creation id carried by more than one unmatched slide identifies none; geometry overlap for a whole slide is the intersection over union of 32 x 32 occupancy grids over the slide area; word shingles do not cross text-box boundaries, and text of one or two words gives one shorter shingle; the kind part compares multisets of shape kind and placeholder type; scores within 1e-9 below the threshold count as at it; the Hungarian assignment runs once per connected cluster of candidate pairs; and when a move cannot be attributed (two neighbours swapped) the slide that moved down is reported. E40 confirms or changes these in section 6.
7. Inspection model, found by T40.12.01. SanitizeCategory did not exist, so this task creates it with one member per inspection category plus PiiRedaction; T40.14.01 extends it. FR-ENH-081 says every finding carries a sanitize option, but nothing can sanitize AI content without disclosure; it maps to AiGenerationRecords, which removes the markers, and the chapter should confirm that or allow no option. Embedded files and OLE packages, comments and authors, and recordings and timings each stay one category, while unused masters, layouts and media are three. Comment author counts go in a Detail string that never holds names. There is no MaxFindings limit.
8. Content and metadata detectors, found by T40.12.02 and T40.12.04. Tags are reported under CustomXmlParts, there being no tags category; T40.14 must confirm that sanitizing that category removes tags. Speaker-note counts go in Detail, and a deck with comment authors but no comments gets one deck-level finding. The model has no speaker notes yet (T07.11.01, T07.11.02), so none are found. Thumbnail and revision-info parts are found only among preserved parts, which may miss a thumbnail the loader models; the revision-info relationship types and content types are unverified against MS-PPTX. Shapes have no customer data yet.
9. Package and unused-parts detectors, found by T40.12.05 and T40.12.06. Slides are linked to their layouts, so unused masters and layouts are found in the model. `Presentation` keeps the package that it was loaded from, and the inspector (T40.12.07) takes external links, unused media and the sizes of parts from it; a deck without a file has none. Unused media means no relationship leads to it, not no element uses it. FR-ENH-080 has no category for digital signatures, ActiveX or preserved unknown parts, so none are reported. Findings group parts per category.
10. Operation log, found by T40.30.01. FR-ENH-260 names a caller-supplied actor but no channel and the JSON envelope has no actor member, so ApplyOptions.Actor and ApplyJson overloads with an actor are added. Batches that change nothing are not logged, and partial batches log only the applied operations. The log is unbounded and in memory, since eviction would break replay; hosts should export it (T40.30.02). Actors are 1 to 256 characters without control characters or unpaired surrogates. Undo does not remove entries. Presentation.OperationLog is always present and empty when logging is off. A batch whose operations cannot be written to JSON is rolled back with PSA3809.
11. XLIFF segmentation, found by T40.19.01. No production shape owns a text body, there is no table or chart model and slides do not link to notes (T07.11.01), so real decks yield no shape, table or chart units and notes come from an optional resolver. Spec 40 does not define IDs for comments, notes, alt text or groups, nor how a paragraph holding only a field or math is treated; such paragraphs are skipped. Comment IDs use position on the slide, so deleting a comment shifts later IDs.
12. Inline codes, found by T40.19.02. FR-ENH-140 defines no originalData layout, so key=value entries escaped with %XXXX are used and the merge task must parse them. XLIFF defines subtypes only for bold, italic, underline and line break, so fields, paragraph breaks, math and preserved content use ps: subtypes. Highlight colours are written lossily, since there is no canonical colour literal, and hyperlink tooltips are kept in data but not offered for translation, which spec 40 does not settle.
13. XLIFF writer, found by T40.19.03. Spec 40 names no class for ExportXliff, so it is an extension method in XliffExtensions. A deck without units writes one empty group, because a file needs a unit or a group. Group types use an undeclared ps prefix, unchecked against the schema, and no original attribute is written. Notes wait for the slide-to-notes link (T07.11.01).
14. XLIFF reader, found by T40.19.04. The chapter does not say how strict reading is; a missing srcLang, version 2.x or file, core elements in the wrong place, foreign elements inside source, target or data, and duplicate unit or data IDs are refused with PSA4008, and other foreign content is skipped. The nesting limit counts pc and mrk together. PSA4008 covers a DTD, an entity and other malformed XML alike, without a line for a DTD, and has no remediation text in codes.json.
15. XLIFF import, found by T40.19.05. A unit whose source no longer matches the deck is not overwritten, so importing a file twice reports SourceChanged. Permitted moves of inline codes are applied and only moves of codes marked canReorder="no" are reported. Targets without a valid trgLang refuse the document with PSA4008, a target without text counts as missing, a unit ID used twice is not applied, translate="no" is respected, and a left-to-right target does not clear a right-to-left setting. The result type is XliffImportResult, where the chapter sketches ImportResult.
16. Matching of shapes, found by T40.01.03: groups are compared by similarity only with groups, every unmatched shape is reported, also inside an added or removed group, and the limit of 10,000 shapes holds for each slide.
17. Brand font and color rules, found by T40.16.01. There is no applyBrandKit operation before T40.16.05, so PSL4001 and PSL4002 suggest no operation yet. A scheme color is never reported. Fill, line and text colors of preset shapes and connectors and the text of table cells are judged; table cell fills, backgrounds, effects and chart or SmartArt content are not.
18. Sanitize model, found by T40.14.01. The chapter names no members of SanitizeOptions: Categories is empty by default and must not be empty, PiiRedaction holds the kinds, further patterns (run without backtracking) and the mask, "[redacted]" by default. A removal carries category, refs, part names and bytes freed, never the removed data.
19. Pseudo-localization, found by T40.20.01. The brackets stand around each paragraph, and the padding is shared among the words so that it wraps like text. Numbers, tokens such as `{{name}}`, `{0}` and `{1:N2}`, fields and paragraphs without a letter are not changed.
20. RTL mirroring, found by S40.21. The chapter does not say what happens to layouts: without `slides` they and the masters are mirrored too, so that placeholders follow them; with `slides` a placeholder that inherits its place gets one of its own. The text styles of masters stay, so every paragraph gets direction and alignment itself. A shape is flipped when its outline is not its own mirror image, except signs such as the question mark of a button and "not equal". In charts with horizontal bars the value axis is reversed and the category axis moves to the right. Diagrams change their direction. Notes, motion paths and guides stay.
21. Template generator, found by S40.29. The types of the placeholders are generated beside the layout classes, because EN-13 has no public runtime API; only `TemplateMismatchException` is in the library (`PowerSharp.Templates`). It derives from `InvalidOperationException`, since only generated code throws it and no code is registered for it. Date, footer and slide number get no property. The limit of PS4023 is 64 MiB and is set with the MSBuild property `PowerSharpTemplateMaxBytes`.
22. The browser sample and Blazor. A Blazor project needs `Microsoft.AspNetCore.Components.WebAssembly`, which is not on the list of [02](02-platform-build-packaging.md) section 2.1. `samples/PowerSharp.Samples.BrowserWasm` does the same with the .NET WebAssembly SDK alone. Tracked as D-183.
