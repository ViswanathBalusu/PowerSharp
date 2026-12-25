# 38. AI-first agent interface

Status: Draft 0.1 · Area code: AIX · Epic: [E38](../backlog/E38-ai-agent-interface.md) · Depends on: [01](01-architecture.md), [07](07-document-model.md), [21](21-pptx-io.md), [24](24-scene-construction.md)

## 1. Scope

PowerSharp is AI-first: anything a developer can do through the typed API, an AI agent can do through schema-described operations. This chapter defines the provider-neutral parts that live in the core and rendering packages:

- element addressing (`ElementRef`)
- deck and template representations for language models (`DeckView`, `TemplateView`)
- the operation language (`DeckOperation`) with validation, atomic batches, undo and concurrency control
- quality lint with suggested fixes
- vision renders with set-of-marks overlays, contact sheets and before/after diffs
- the outline-to-deck builder
- chunking for retrieval
- published JSON schemas and agent-facing documentation

Out of scope here: anything that calls a model or speaks MCP. That is [39](39-ai-services-mcp.md), built on this chapter.

## 2. Normative references

- RFC 8259 (JSON), RFC 6901 (JSON Pointer), JSON Schema 2020-12.
- WCAG 2.2 §1.1.1, §1.3.2, §1.4.3, §1.4.11, §2.4.6, §3.1.1 (accessibility lint rules).
- ECMA-376-1:2016 §19.3.1.12 (`cNvPr`: id, name, descr, title, hidden), §19.2.1.33 (`sldId`).

## 3. Principles

| ID | Principle |
|---|---|
| AI1 | **Operable.** Every model capability has an operation with a JSON schema. Area chapters list theirs in their "AI surface" section. |
| AI2 | **Addressable.** Every element has a stable, human-readable address that survives unrelated edits. |
| AI3 | **Progressive reads.** Representations come in detail levels and fit a token budget deterministically. |
| AI4 | **Safe writes.** Operations are validated before anything changes, applied atomically, reversible, and report exactly what changed. |
| AI5 | **Self-correcting.** Errors and lint findings say what was expected, what was found and how to fix it, often as ready-to-apply operations. |
| AI6 | **Checkable by eye.** Any result can be rendered for a vision model with element marks. |
| AI7 | **Deterministic.** The same operations on the same deck produce the same bytes. |
| AI8 | **Content is data.** Text inside documents is untrusted. Representations keep it in data fields with clear delimiters, and nothing in a document can trigger an operation. |
| AI9 | **Provider-neutral core.** Nothing in this chapter depends on a model provider or on `Microsoft.Extensions.AI`. |

## 4. Element addressing

### 4.1 Grammar

```
ref        = scope *( "/" step ) [ range ]
scope      = "deck" | "slide:" id | "layout:" id | "master:" id | "notes:" id | "notesMaster"
           | "handoutMaster" | "section:" id | "image:" hash8 | "theme:" name
step       = shape-step | text-step | cell-step | chart-step | diagram-step | timing-step | media-step | comment-step
shape-step = "shape:" id
text-step  = "text" | "para:" index | "run:" index | "math:" index                    ; [11], [19]
cell-step  = "cell:r" index "c" index                                               ; table cells [13]; worksheet cells under sheet: [16]
chart-step = "chart" | "series:" index | "point:" index
           | "axis:" ("category"|"value"|"secondaryValue"|"secondaryCategory"|"series")
           | "title" | "legend" | "legendEntry:" index | "dataLabels" | "trendline:" index | "errorBars:" ("x"|"y")
           | "plotArea" | "dataTable" | "floor" | "backWall" | "sideWall" | "upBars" | "downBars"
           | "workbook" | "sheet:" index                                                  ; [16]
diagram-step = "node:" key                                                          ; SmartArt nodes [18]
timing-step  = "transition" | "timing" | "main" | "interactive:" index | "effect:" index | "node:" id   ; [20]
media-step = "control:" id | "caption:" index | "bookmark:" index | "trace:" index | "zoomItem:" index   ; [15]
comment-step = "comment:" id                                                        ; [07]
key        = 1*( ALPHA | DIGIT | "-" | "{" | "}" )      ; SmartArt data-model ID as written ([18] §3.6)
range      = "@" index ".." index        ; UTF-16 offsets within the addressed text, end exclusive
id         = 1*DIGIT                     ; file IDs: sldId, cNvPr@id, comment id, SmartArt model id
index      = 1*DIGIT                     ; zero-based position
```

Examples: `slide:257/shape:4/text/para:1`, `slide:257/shape:9/cell:r0c2`, `slide:258/shape:3/chart/series:1/point:4`, `slide:257/shape:4/text@10..25`.

Aliases accepted on input only: `slide#3` (third slide by position), `slide:257/shape#2` (second shape in z-order), `slide:257/shape[name="Title 1"]`, `…/node#3` (third SmartArt node in pre-order, [18]). Output always uses canonical IDs.

### 4.2 Rules

- Shape IDs are `cNvPr@id`, unique within a slide's shape tree including groups, so nested shapes are addressed directly (`slide:257/shape:12`). Readers repair duplicate IDs (renumbering later duplicates and warning `PS0902`) so this invariant holds.
- Slide, shape, comment, section and SmartArt-node addresses use IDs and stay valid across edits until that element is deleted.
- Paragraph, run, cell, series and point steps are positional. Operations that target them accept `expectText` / `expectValue` guards (section 6.4).
- A step's meaning depends on its parent: `node:` under a SmartArt frame is a diagram node ([18](18-smartart.md)), under `timing` a time node by `p:cTn@id` ([20](20-animation-transitions.md)); `cell:` under a table is a table cell, under `sheet:` a worksheet cell. Area chapters resolve their steps through the step registry (T38.01.02) and specify them in their §12.2.
- `ElementRef.Parse`, `TryParse`, `ToString` and `Resolve(Presentation)` round-trip; resolution returns a typed model node or a `RefError` with the nearest existing ancestor.

## 5. Representations

### 5.1 `DeckView`

A JSON document (System.Text.Json source-generated contracts) describing a presentation. Every node carries `ref`.

| Detail level | Adds |
|---|---|
| `Outline` | Deck title, slide size, slide count, sections, per slide: ref, index, layout name, title text, hidden flag |
| `Content` | All text by placeholder role (title, body, subtitle…) with paragraph levels, notes, tables as row arrays, chart data summaries (type, categories, series names and values), SmartArt node trees, image alt text, hyperlinks, comments |
| `Layout` | Bounds (EMU and percent of slide), rotation, z-order, placeholder type/index, group structure, text overflow and autofit state |
| `Style` | Effective fonts, sizes, colors (theme slot name and hex), fills, lines, alignment, bullets |
| `Full` | Everything above plus animation and transition summaries, preserved-content markers, custom data and tags |

```csharp
public static DeckView Describe(this Presentation p, DescribeOptions? options = null);
public sealed record DescribeOptions(
    DetailLevel Detail = DetailLevel.Content,
    IReadOnlyList<ElementRef>? Scope = null,   // describe only these subtrees
    int? MaxTokens = null,                     // deterministic budgeted truncation
    ITokenEstimator? Tokens = null,            // default: heuristic (section 5.3)
    bool IncludeNotes = true,
    bool IncludeHidden = false,
    ILayoutProvider? Layout = null);           // PowerSharp.Rendering; enables layout-derived fields
```

Fields that need layout (text overflow and fitted size, chart element bounds, SmartArt node positions) come from `DescribeOptions.Layout`, which `PowerSharp.Rendering` implements. Without a provider those fields are omitted and the view reports `layout: "unavailable"`, so the core package stays free of rendering.

`DeckView.ToJson()` and `DeckView.ToPromptText()` are both deterministic. The prompt-text form is a compact, indented outline with refs in brackets, meant to be pasted into prompts.

### 5.2 `TemplateView`

Describes what a template or deck offers for generation: slide size; theme colors (slot names and hex) and fonts; each layout with its name, type (`SlideLayoutType` vocabulary), placeholders (role, index, bounds, default font size, estimated capacity in characters and lines at that size) and a usage hint (`title`, `section`, `bullets`, `twoColumn`, `comparison`, `picture`, `chart`, `table`, `quote`, `blank`, `closing`).

### 5.3 Token budgeting

- `ITokenEstimator.Count(ReadOnlySpan<char>)`. The default heuristic counts 1 token per CJK/Hangul/Kana code point, half a token per ASCII digit or punctuation mark, and a quarter per UTF-8 byte of the rest (four bytes a token alone was 20 % too low on the token corpus, because a quarter of the JSON of a view is punctuation), and must stay within ±15% of common BPE tokenizers on the token corpus ([36](36-testing-conformance.md)). `PowerSharp.Ai` can plug in exact tokenizers.
- With `MaxTokens`, truncation is deterministic and fair: slide outlines first, then content allocated round-robin per slide, cut at paragraph boundaries. Truncated nodes carry `"truncated": true` with the ref to request them separately.

### 5.4 Untrusted content

- Document text appears only in fields named `text`, `notes`, `altText`, `cells`, `values`, `name`. Field names never come from document content.
- `ToPromptText()` wraps all document-derived text in a `<document_content>` block and escapes any occurrence of that delimiter inside the content.
- Control characters other than tab and newline are escaped. Bidirectional override characters (U+202A–U+202E, U+2066–U+2069) are shown as escapes so they cannot visually reorder instructions.

## 6. Operations

### 6.1 Shape of an operation

Operations are JSON objects with an `op` discriminator, deserialized to the `DeckOperation` record hierarchy. Each has a JSON schema, a validator and an applier.

| Group | Operations |
|---|---|
| Deck | `setProperties`, `setSlideSize`, `addSection`, `renameSection`, `moveSlidesToSection`, `applyTheme`, `setThemeColors`, `setThemeFonts` |
| Slides | `addSlide` (layout, position, optional placeholder content), `duplicateSlide`, `deleteSlide`, `moveSlide`, `setSlideHidden`, `applyLayout`, `setBackground`, `setTransition`, `setNotes` |
| Text | `setText` (plain or paragraphs with levels and simple inline formatting), `replaceText` (literal or regex, scoped), `formatText` (range or whole), `insertParagraph`, `deleteParagraph`, `setBullets`, `setAutofit` |
| Shapes | `addShape` (text box, auto shape by preset name, line, connector), `deleteElement`, `setBounds`, `setRotation`, `setZOrder`, `group`, `ungroup`, `setFill`, `setLine`, `setEffects`, `setAltText`, `setDecorative`, `setHyperlink` |
| Pictures | `addPicture` (blob ref, data URI, or caller-resolved path; fit `contain`/`cover`/`stretch`, focal point), `replaceImage`, `cropImage` |
| Tables | `addTable` (headers + rows), `setCells` (rectangular block), `insertRows`, `insertColumns`, `deleteRows`, `deleteColumns`, `mergeCells`, `splitCell`, `setTableStyle` |
| Charts | `addChart` (type, categories, series), `setChartData`, `setChartType`, `setChartTitle`, `setLegend`, `setAxis`, `setDataLabels` |
| SmartArt | `addSmartArt` (layout, node tree), `setSmartArtNodes`, `setSmartArtStyle` |
| Media and other | `addMedia`, `setMediaPlayback`, `addComment`, `resolveComment`, `setAnimation` (preset effect on a target, trigger, timing) |

Area chapters own the exact parameters of their operations and list them in their AI-surface section. This chapter owns the envelope, validation pipeline and results.

### 6.2 Applying

```csharp
public static ApplyResult Apply(this Presentation p, IReadOnlyList<DeckOperation> ops, ApplyOptions? options = null);
public sealed record ApplyOptions(
    bool Atomic = true,          // all or nothing
    bool DryRun = false,         // validate and simulate; deck unchanged
    long? IfMatchVersion = null, // reject if the deck changed since the agent read it
    bool ReturnDiff = true,      // compact DeckView diff of changed refs
    bool Lint = true);           // run structural lint on changed slides
```

Pipeline: parse → schema validation → semantic validation against the current deck (targets exist and have the right kind, values in range, layout exists) → apply inside a transaction → structural lint of changed elements → result. With `Atomic`, any failure rolls the deck back to its pre-batch state.

### 6.3 Results and errors

`ApplyResult`: `status` (`applied`, `rejected`, `partial` when `Atomic=false`), deck `version` before and after, per-operation results (`created` refs, `changed` refs, `deleted` refs, warnings), optional diff, lint findings. The diff has one entry per reported ref (at most 100, then `hasMoreDiff`): a created element has its `Layout` view as `after`, a deleted one as `before`, and a changed one only the fields that differ between its two `Full` views; The `before` view of an element is taken when an operation first resolves or announces it (`ApplyContext.ReportChanging`), so nothing is undone and applied again and versions advance as without a diff; `before` is absent for an element that an operation changed without announcing it.

`OpError`: operation index, stable `code` (`PSA` + 4 digits), message, JSON Pointer into the operation (`/ops/3/bounds/width`), target ref, `expected` and `found` values, `hint`, and optional `suggestedOps`. Messages are written for a model to act on: "Shape `slide:257/shape:9` is a table; `setText` needs a text shape. Use `setCells` with target `slide:257/shape:9`."

### 6.4 Guards and concurrency

- `Presentation.Version` increments on every mutation. `ETag` combines presentation identity and version.
- `IfMatchVersion` rejects a whole batch made against a stale read (`PSA3801`).
- Positional targets accept `expectText` (exact or prefix) or `expectValue`; a mismatch rejects that operation (`PSA3802`) with the actual value in `found`.

### 6.5 History

`Presentation.History` (opt-in through `CreateOptions`/`LoadOptions.EnableHistory`) records each applied batch as a reversible change set. `Undo()`, `Redo()` and `Checkpoint(name)` work for API calls and operations alike. History is in memory only and bounded by `HistoryOptions.MaxBytes`.

### 6.6 Shared value types

Operation parameters use one definition per value type, published as JSON Schema `$defs` with the operation schemas (section 11). No chapter defines a second grammar for a type listed here.

| Type | Owner | Form |
|---|---|---|
| `Length`, `Angle`, `Ratio` | [04](04-core-primitives.md) §6.13 | Length: JSON integer (EMU) or a string with unit `emu`, `pt`, `in`, `cm`, `mm`, `pc` or `px`, percent only where the operation declares a reference dimension (FR-CORE-322); angle: number (degrees) or string with `deg`, `rad`, `turn` (FR-CORE-323); ratio: `"75%"` or a fraction (FR-CORE-324) |
| Color string | [04](04-core-primitives.md) §6.13 | The `color` literal (FR-CORE-325) |
| `ColorValue`, `FillSpec`, `LineSpec`, `EffectsSpec` | [10](10-fill-line-effects-3d.md) §12.3 | Colour strings are the [04] literal; [10] adds the object forms |
| `Bounds` | this chapter | Object {`x`, `y`, `width`, `height`} of `Length`; percentages refer to the slide width (`x`, `width`) and height (`y`, `height`); `width` and `height` are at least 0; in `setBounds`, omitted members keep their current values |
| Text range | [11](11-text-model.md) §6.5 | `@start..end` on a `text` or `para:` ref (section 4.1) |

The operation catalog is the union of this chapter's generic operations (section 6.1) and the operations each area chapter defines in its §12. Operation names are unique across chapters; the schema export (S38.10) fails on a duplicate.

## 7. Quality lint

`DeckLinter` checks a deck and returns findings. Structural rules live in the core package. Layout and visual rules need `PowerSharp.Rendering`.

| Rule | Severity | Package | Checks |
|---|---|---|---|
| PSL3801 | warning | core | Slide has no title (title placeholder empty or missing) |
| PSL3802 | info | core | Empty placeholder left on a slide |
| PSL3803 | info | core | Duplicate slide titles |
| PSL3810 | error | core | Non-decorative picture, chart, SmartArt or graphic without alt text (WCAG 1.1.1); for charts the suggested fix is `applyChartSummary` ([16](16-charts-model-data.md)). Until that operation exists, and for all other graphics, the fix is `setAltText` with the title of the alternative text when it has one. Without a title there is no suggested operation: the message says to look at the graphic first (`RenderForVision` with `Crop`) and then to write `setAltText`, or `setDecorative` only when it carries no information. `setDecorative` is never suggested, because it hides an informative graphic from blind readers and agents apply suggestions without looking. Alternative text on a group covers its members |
| PSL3811 | warning | core | Reading order differs from visual order by more than a threshold (WCAG 1.3.2). A slide runs from right to left when the presentation or most letters of the slide do |
| PSL3812 | warning | core | Table without a header row (WCAG 1.3.1) |
| PSL3813 | warning | core | Hyperlink text is not descriptive ("click here", bare URL) (WCAG 2.4.4); the phrases are a fixed English list |
| PSL3814 | info | core | Text without a language tag where the deck mixes languages (WCAG 3.1.2). Only languages that runs declare themselves count, and regions do not: `en-US` and `en-GB` are one language. Each shape is reported once |
| PSL3820 | error | rendering | Text overflows its shape or placeholder (amount in points and lines) |
| PSL3821 | warning | rendering | Shape fully or partly outside the slide |
| PSL3822 | warning | rendering | Text shapes overlap |
| PSL3823 | warning | rendering | Text contrast below WCAG 2.2 AA (4.5:1, or 3:1 for large text) against the effective background (WCAG 1.4.3); chart text is excluded and checked by the chart rules of [17](17-charts-rendering.md) |
| PSL3824 | info | rendering | Font size below the configured minimum (default 12 pt); footer placeholders, SmartArt text (PSL1804) and chart text are excluded and checked by the chart rules of [17](17-charts-rendering.md) |
| PSL3825 | info | rendering | Elements nearly aligned (within 2 pt) but not aligned |
| PSL3826 | warning | rendering | Picture distorted (aspect ratio changed more than 2%) |
| PSL3827 | info | rendering | Picture effective resolution below 150 DPI at slide size |
| PSL3828 | info | core | Too much text on a slide (configurable word count, default 120) |
| PSL3829 | info | core | Font or color outside the theme (off-brand) |

Code numbering (all chapters): diagnostics `PS<NN><xx>`, operation errors `PSA<NN><xx>`, lint rules `PSL<NN><xx>`, where NN is the owning chapter. Chapter 38 owns the generic rules above (`PSL38xx`) and generic operation errors (`PSA38xx`: `PSA3801` stale version, `PSA3802` guard mismatch, `PSA3803` unknown target, `PSA3804` wrong target kind, `PSA3805` schema violation, `PSA3806` value out of range); area chapters add their own.

Each finding: rule ID, severity, ref, message, measured values, and `suggestedOps` where a fix is mechanical (for example PSL3820 suggests `setAutofit` normal, then `formatText` with a smaller size, then `duplicateSlide` + split). Rules are configurable through `LintOptions` (enable, severity, thresholds).

## 8. Vision support

```csharp
public static VisionImage RenderForVision(this Slide slide, VisionRenderOptions? options = null); // PowerSharp.Rendering
public sealed record VisionRenderOptions(
    int MaxLongEdge = 1568, long MaxPixels = 1_150_000,
    VisionImageFormat Format = VisionImageFormat.Png, int JpegQuality = 85,
    bool Marks = true, MarkScope MarkScope = MarkScope.TopLevelShapes,
    ElementRef? Crop = null, int CropPaddingPx = 16);
```

- **Set-of-marks:** numbered badges, optionally with element outlines, drawn into the display list as an overlay layer. Badge placement is deterministic, avoids covering other badges, and uses a high-contrast style. The result includes a `MarkMap` (mark number → ref, element kind, pixel bounds).
- **Crops:** render one element's region with padding, at full budget resolution, for close inspection.
- **Contact sheet:** `RenderContactSheet(slides, columns, MaxLongEdge)` puts many slides in one image with slide labels, for cheap whole-deck review.
- **Before/after:** `RenderDiff(before, after)` highlights changed regions and lists changed refs.
- **Without marks:** with `Marks` false nothing is drawn over the slide, but the `MarkMap` is still returned for the requested `MarkScope`. A host can then show the clean image and use the map for hit testing, as the canvas of [41](41-agent-host-web-app.md) does.
- Vision images carry pixel size, scale (pixels per point) and the deck version they show.
- **Also in the options:** `MarkOutlines` turns the outlines off, `Render` holds the render options, and `VisionRenderOptions.ForProfile(name)` gives the budget of a named model profile. An outline has gaps where it would cross text, and a badge is left out of the picture when the image has no room for another one; its entry stays in the `MarkMap`.
- **Diff inputs:** `RenderDiff` compares two images of the same slide that were rendered without marks and with the same options.

## 9. Outline-to-deck builder

`DeckBuilder.Build(DeckOutline outline, BuildOptions options)` turns structured content into a finished deck deterministically. It is the target format for models that produce structured output ([39](39-ai-services-mcp.md)), and works without any AI.

- `DeckOutline` (JSON schema published): deck title, template or theme reference, optional sections, and slides. Each slide has a `kind` hint (`title`, `section`, `bullets`, `twoColumn`, `comparison`, `picture`, `chart`, `table`, `quote`, `blank`, `closing`), title, subtitle, bullets (nested), `body` in a Markdown subset (paragraphs, bold, italic, code, links, lists), notes, image (source, alt text, fit, focal point), table, chart and two-column content.
- Layout selection: use the hint, then score layouts from `TemplateView` by placeholder fit (roles, capacity vs content length). Ties break by layout order. In detail, a layout that has a place for all content goes before one that loses some, and a layout with vertical text comes last, because an outline cannot ask for vertical text and its large capacity would win otherwise. Then the hint, the coverage (pieces with a placeholder, divided by all pieces and all placeholders that stay empty), the capacity fit and the order decide. A closing slide that has only a title and a subtitle takes the layout of the title slide. When no layout holds all content, the last pieces go to continuation slides.
- Filling: the Markdown subset maps to paragraphs and runs; list depth maps to paragraph levels; links become hyperlinks.
- Overflow policy (`OverflowPolicy`): `Autofit` (normal autofit), then `Shrink` down to `MinFontSize`, then `Split` into continuation slides titled "<title> (cont.)", then `Error`. The order and limits are configurable. No step makes text smaller than `MinFontSize` (12 points, the limit of PSL3824): when autofit or shrinking would, the content is split at its full size. Continuation slides are split at the same size, sub-items stay with their parent, numbered lists go on counting, and tables repeat their header row. The notes stay with the first slide.
- Pictures fit `cover` or `contain` with focal-point cropping; charts and tables use the theme's styles. Until the chart operations exist (FR-AIX-184), a chart becomes a table of its data with a warning in the report.
- `BuildReport`: outline item → created refs, chosen layouts with scores, overflow actions taken, and lint findings.

## 10. Chunking for retrieval

`DeckChunker.Chunk(Presentation, ChunkOptions)` produces retrieval chunks: per slide (default), per section, or per shape group, with a `MaxTokens` limit and optional overlap. Each chunk has a stable ID (hash of deck identity, ref and content; the identity is `ChunkOptions.DeckId`, else the identifier of the core properties, else the creation date, and the content leaves out the deck title and the section name, so that renaming them changes no ID), text (title hierarchy, body, tables as text, chart summaries, alt text, notes when enabled; in the order of the shapes, or in visual order when PSL3811 would report that order) and metadata (deck title, slide ID and index, section, refs, language). Output is JSON. Embedding is done in [39](39-ai-services-mcp.md) or by the caller.

## 11. Schemas and agent documentation

- JSON schemas for `DeckView`, `TemplateView`, every `DeckOperation`, `ApplyResult`, `OpError`, lint findings, `MarkMap`, `DeckOutline`, `BuildReport` and chunks are generated at build time with `System.Text.Json.Schema.JsonSchemaExporter` (files `deck-outline`, `build-report`, `lint-report`, `template-view` and so on under schemas/agent; T39.01.03 to T39.01.05 added these four), versioned (`$id` with schema version), shipped inside the package and published in the docs.
- `docs/llms.txt` and `docs/llms-full.txt` summarize the API and operations for models. Every error and lint code has a catalog entry with a remediation paragraph.

## 12. Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-AIX-001 | `ElementRef` MUST implement the grammar in section 4.1 with parse, format and resolve that round-trip. | P0 | M1 | U |
| FR-AIX-002 | ID-based refs MUST stay valid across edits that do not delete the element. | P0 | M1 | U |
| FR-AIX-003 | Readers MUST repair duplicate shape IDs within a slide and warn `PS0902`. | P0 | M1 | R |
| FR-AIX-004 | Input aliases (`slide#n`, `shape#n`, `shape[name=…]`) MUST resolve; output MUST always be canonical. | P1 | M1 | U |
| FR-AIX-010 | `Describe` MUST produce the five detail levels of section 5.1 with a ref on every node. | P0 | M1 | U |
| FR-AIX-011 | `DeckView.ToJson()` and `ToPromptText()` MUST be deterministic and validate against the published schema. | P0 | M1 | U |
| FR-AIX-012 | With `MaxTokens`, truncation MUST follow section 5.3 and mark truncated nodes. | P0 | M1 | U |
| FR-AIX-013 | The default token estimator MUST stay within ±15% of reference tokenizers on the token corpus. | P1 | M1 | B |
| FR-AIX-014 | Representations MUST keep document text in data fields and apply the escaping in section 5.4. | P0 | M1 | U |
| FR-AIX-020 | `TemplateView` MUST list layouts, placeholder roles, bounds, default sizes, capacity estimates and usage hints. | P0 | M2 | U |
| FR-AIX-030 | Every operation in section 6.1 MUST have a JSON schema, a validator and an applier. | P0 | M1–M4 | U |
| FR-AIX-031 | `Apply` MUST validate the whole batch before changing anything and MUST roll back atomically on failure when `Atomic` is true. | P0 | M1 | U |
| FR-AIX-032 | `DryRun` MUST leave the deck and its version unchanged and return the same result as a real apply would. | P0 | M1 | U |
| FR-AIX-033 | `IfMatchVersion`, `expectText` and `expectValue` guards MUST reject stale or mismatched operations with `PSA3801`/`PSA3802`. | P0 | M1 | U |
| FR-AIX-034 | Operation errors MUST carry code, JSON Pointer, target, expected/found and a hint as in section 6.3. | P0 | M1 | U |
| FR-AIX-035 | `ApplyResult` MUST list created, changed and deleted refs and the version before and after. | P0 | M1 | U |
| FR-AIX-036 | Applying the same operations to the same deck MUST produce byte-identical saved output. | P0 | M1 | R |
| FR-AIX-040 | `History` MUST undo and redo both API mutations and operation batches within its memory bound. | P1 | M2 | U |
| FR-AIX-050 | Structural lint rules in section 7 marked "core" MUST run without `PowerSharp.Rendering`. | P0 | M1 | U |
| FR-AIX-051 | Layout lint rules marked "rendering" MUST use the same layout engine as rendering. | P0 | M2 | V |
| FR-AIX-052 | Findings MUST include `suggestedOps` for PSL3802 (`deleteElement`; none for an empty title, whose fix is to fill it, or for a shape that is locked against selection), PSL3810 when the graphic has an alternative-text title (without one an agent has to look at it first; a suggested `setDecorative` would hide informative graphics from blind readers), PSL3820, PSL3821, PSL3824 and PSL3826, and applying them MUST clear or reduce the finding. | P0 | M2 | U |
| FR-AIX-060 | `RenderForVision` MUST honour the pixel budget, and MUST return a `MarkMap` whose bounds match the drawn marks. | P0 | M2 | V |
| FR-AIX-061 | Contact sheets, element crops and before/after diffs MUST be available. | P1 | M2 | V |
| FR-AIX-070 | `DeckBuilder` MUST implement section 9, including layout scoring, the Markdown subset, overflow policy and `BuildReport`. | P0 | M2 | U |
| FR-AIX-071 | `DeckBuilder` output MUST be deterministic for the same outline, template and fonts. | P0 | M2 | R |
| FR-AIX-080 | `DeckChunker` MUST implement section 10 with stable chunk IDs. | P1 | M2 | U |
| FR-AIX-090 | Schemas in section 11 MUST be generated at build time, versioned, shipped and published. | P0 | M1 | C |
| FR-AIX-091 | Every `PSA` and `PSL` code MUST have a catalog entry with remediation text. | P0 | M2 | C |
| FR-AIX-092 | `llms.txt` and `llms-full.txt` MUST be generated from the public API and operation schemas. | P1 | M3 | C |
| NFR-AIX-001 | `Describe` at `Content` level MUST take under 30 ms for a 50-slide deck after warm-up. | P1 | M2 | B |
| NFR-AIX-002 | Validating and applying a 50-operation batch MUST take under 20 ms excluding image decoding. | P1 | M2 | B |
| NFR-AIX-003 | All AI-interface code MUST be NativeAOT compatible (source-generated JSON, no reflection serialization). | P0 | M1 | C |
| TR-AIX-001 | A golden corpus of decks MUST have snapshot tests for every detail level of `DeckView`. | P0 | M1 | U |
| TR-AIX-002 | Every operation MUST have tests for valid apply, each validation error, dry run and rollback. | P0 | M1–M4 | U |
| TR-AIX-003 | A prompt-injection test set (document text containing instructions, delimiter strings, bidi overrides) MUST verify section 5.4 escaping. | P0 | M1 | U |
| TR-AIX-004 | Lint rules MUST each have positive and negative fixtures, and suggested fixes MUST be verified to resolve their finding. | P0 | M2 | U |
| FR-AIX-100 | `ElementRef.Of(node)` MUST return the canonical ref of every addressable model node, and resolving that ref MUST return the same node. | P0 | M1 | U |
| FR-AIX-101 | Area epics MUST be able to add ref steps through explicitly registered step resolvers without changing the grammar parser. | P0 | M1 | U |
| FR-AIX-102 | `RefError` MUST carry the index of the failing step, a reason code, the nearest existing ancestor ref and, for name aliases, up to three closest names. | P0 | M1 | U |
| FR-AIX-103 | Text ranges MUST be validated against the addressed text length and MUST NOT split a surrogate pair; an invalid range MUST yield a `RefError` with the valid length. | P0 | M1 | U |
| FR-AIX-104 | `ElementRef` MUST serialize in JSON as its canonical string through a source-generated converter. | P0 | M1 | U |
| FR-AIX-110 | Area epics MUST contribute `DeckView` fields per detail level through explicitly registered contributors with static field names. | P0 | M1 | U |
| FR-AIX-111 | `DescribeOptions.Scope`, `IncludeNotes` and `IncludeHidden` MUST restrict the output to the requested subtrees and content. | P0 | M1 | U |
| FR-AIX-112 | Enhancement: `ToJson` and `ToPromptText` MUST be prefix-stable: deck-level content first, slides in order, volatile metadata (version, ETag) last, so that an edit to slide k does not change the output for slides before k and prompt caches stay valid. | P1 | M1 | U |
| FR-AIX-113 | `DeckView` MUST include the deck version and ETag so that agents can pass `IfMatchVersion`. | P0 | M1 | U |
| FR-AIX-114 | Enhancement: a `Compact` prompt profile MUST fit a 50-slide `Content` view of the golden corpus into 6,000 estimated tokens for small local models by omitting optional fields in a documented order. | P2 | M2 | U |
| FR-AIX-120 | Placeholder capacity estimates MUST use the placeholder's effective size, insets and default font size with the text layout engine when `PowerSharp.Rendering` is present, and a documented heuristic otherwise. | P0 | M2 | U |
| FR-AIX-121 | Usage hints MUST be derived from the layout type and placeholder set by documented, deterministic rules. | P0 | M2 | U |
| FR-AIX-122 | `TemplateView` MUST serialize to JSON and prompt text with the determinism and escaping rules of `DeckView`. | P0 | M2 | U |
| FR-AIX-130 | Operations MUST be registered through explicit `IOperationModule` implementations that contribute name, CLR type, source-generated JSON type information, schema, validator and applier; the registry MUST be AOT-safe and reject duplicate names. | P0 | M1 | U |
| FR-AIX-131 | JSON polymorphism on the `op` discriminator MUST be configured by a resolver modifier over source-generated contracts, without reflection-based serialization. | P0 | M1 | U |
| FR-AIX-132 | Unknown `op` names MUST be rejected with `PSA3807`, listing up to three closest known names in `expected`. | P0 | M1 | U |
| FR-AIX-133 | The JSON request envelope MUST carry `ifMatchVersion`, `atomic`, `dryRun`, `returnDiff`, `lint` and `ops`, mapping one-to-one to `ApplyOptions`. | P0 | M1 | U |
| FR-AIX-134 | Parsing MUST reject unknown properties, missing required properties and wrong JSON types with `PSA3805` and a JSON Pointer to the offending location. | P0 | M1 | U |
| FR-AIX-135 | Schema validation MUST check each operation against its published schema with a JSON Schema 2020-12 subset validator (type, enum, const, numeric bounds, string length, pattern, items, item counts, required, properties, additionalProperties, oneOf by discriminator) and report every violation. | P0 | M1 | U |
| FR-AIX-136 | Semantic validation MUST run against the transaction state left by the preceding operations, so that an operation can target content created earlier in the same batch. | P0 | M1 | U |
| FR-AIX-137 | Operations MAY declare a batch-local alias (`as`), later operations in the batch MUST be able to use `$alias` as a ref scope, and unknown or duplicate aliases MUST be rejected with `PSA3810`. | P1 | M1 | U |
| FR-AIX-138 | Requests with more than `MaxOperations` operations (default 1,000) or more than `MaxRequestBytes` (default 16 MiB) MUST be rejected with `PSA3808` before operations are parsed. | P1 | M1 | U |
| FR-AIX-139 | An unexpected exception inside an applier MUST roll back the batch (or the operation when `Atomic` is false) and return `PSA3809` with a correlation ID, never leaving a partially applied deck. | P0 | M1 | U |
| FR-AIX-140 | Transactions MUST record reversible change records for every model mutation, support nested savepoints, and on rollback restore the exact prior model, including preserved content and blob references. | P0 | M1 | U |
| FR-AIX-141 | Every `PSA` code MUST be registered with name, message template, default hint and documentation link, and operation error messages MUST be produced from those templates. | P0 | M1 | U |
| FR-AIX-142 | An operation test kit MUST let area epics assert valid apply, each validation error, dry-run equality and rollback for each operation with a few lines per case. | P0 | M1 | U |
| FR-AIX-143 | Long operations (imports, builds, contact sheets) MUST report progress through `IProgress<ProgressInfo>` and honour cancellation between and within operations. | P1 | M2 | U |
| FR-AIX-144 | Every typed convenience API that mirrors an operation MUST have an equivalence test proving it runs the same engine path (FR-ARC-090). | P0 | M1 | U |
| FR-AIX-150 | History MUST record each operation batch and each public mutating API call, or each explicit change-set scope, as one change set. | P1 | M2 | U |
| FR-AIX-151 | `Checkpoint(name)` MUST mark the current change set, and `UndoTo(name)` MUST undo back to that mark. | P1 | M2 | U |
| FR-AIX-152 | When `HistoryOptions.MaxBytes` is exceeded, the oldest change sets MUST be discarded with a diagnostic. | P1 | M2 | U |
| FR-AIX-153 | A new change after an undo MUST clear the redo stack, and undo and redo MUST increment `Presentation.Version`. | P1 | M2 | U |
| FR-AIX-160 | `DeckLinter` MUST compose rules from explicitly registered rule modules: core rules in `PowerSharp`, layout rules in `PowerSharp.Rendering`, area rules in their own packages. | P0 | M1 | U |
| FR-AIX-161 | `LintOptions` MUST enable or disable rules, override severities and thresholds per rule, and restrict linting to given refs. | P0 | M1 | U |
| FR-AIX-162 | Lint findings MUST serialize to JSON with rule ID, severity, ref, message, measured values, thresholds and suggested operations, ordered by slide order, ref and rule ID. | P0 | M1 | U |
| FR-AIX-163 | A lint fixture harness MUST let area epics verify positive and negative fixtures and that suggested operations clear or reduce each finding. | P0 | M1 | U |
| FR-AIX-170 | Vision renders MUST scale to satisfy both `MaxLongEdge` and `MaxPixels` and report the scale in pixels per point. | P0 | M2 | U |
| FR-AIX-171 | Mark placement MUST be deterministic, keep badges inside the image and off other badges, and use a style legible on any background. | P0 | M2 | V |
| FR-AIX-172 | `MarkScope` MUST support top-level shapes, all shapes including group members, text shapes, pictures and graphic frames, and the nodes of SmartArt diagrams (`SmartArtNodes`, with the refs and bounds of [18](18-smartart.md) RR-SMA-015). | P1 | M2 | U |
| FR-AIX-177 | `MarkScope.ChartElements` MUST mark chart elements (series, points, axes, titles, legend entries) with their chart ref steps in the `MarkMap`, using element bounds from chart layout ([17](17-charts-rendering.md)). | P1 | M4 | V |
| FR-AIX-173 | Element crops MUST render the element bounds plus `CropPaddingPx` at the full budget resolution, with marks limited to the crop. | P1 | M2 | V |
| FR-AIX-174 | Contact sheets MUST lay out slides in a grid of the given column count with slide index and ID labels within the pixel budget. | P1 | M2 | V |
| FR-AIX-175 | `RenderDiff` MUST compare two renders with a per-pixel tolerance, outline changed regions, and list the changed refs. | P1 | M2 | V |
| FR-AIX-176 | Named vision budget profiles (default `standard`: 1,568 px long edge and 1.15 MP) MUST be selectable by name (D-013). | P2 | M2 | U |
| FR-AIX-178 | With `Marks` false, `RenderForVision` MUST draw no badge and no outline and MUST still return the `MarkMap` for the requested `MarkScope`, with element bounds in image pixels and entries in shape-tree order (back to front), so that a host can use the image as a canvas with hit testing ([41](41-agent-host-web-app.md) FR-AGT-161). | P0 | M2 | U |
| FR-AIX-180 | The outline Markdown subset parser MUST support paragraphs, bold, italic, inline code, links and nested lists, and MUST treat all other syntax as literal text, also a link whose address is longer than 2,048 characters. The time MUST grow in proportion to the text. | P0 | M2 | U |
| FR-AIX-181 | Layout scoring MUST be deterministic and documented: hint match, then placeholder role coverage, then capacity fit, then layout order. | P0 | M2 | U |
| FR-AIX-182 | `DeckBuilder` MUST make its changes through the operations engine in one transaction, so a failure leaves no partial deck. | P0 | M2 | U |
| FR-AIX-183 | Pictures in outlines MUST be resolved only through the caller's resolver or blob references. | P0 | M2 | U |
| FR-AIX-184 | Chart content in outlines MUST become charts with the theme's default styles once the chart operations exist. | P1 | M4 | U |
| FR-AIX-190 | Chunk text MUST contain the slide title hierarchy, body text, tables as text, chart summaries, alt text and, when enabled, notes, in reading order. | P1 | M2 | U |
| FR-AIX-191 | Chunks above `MaxTokens` MUST split at paragraph boundaries with the configured overlap, each part repeating the title hierarchy as context. `ChunkOptions.Tokens` counts the tokens. A paragraph that is too long alone is split between words. The heading takes at most half of the limit: the deck and the section are given up before the title is cut. `OverlapTokens` is a maximum and smaller than `MaxTokens`. | P1 | M2 | U |
| FR-AIX-200 | Schemas MUST use JSON Schema 2020-12 with versioned `$id` values and MUST be self-contained (`$defs` only, no external references) so they can serve as MCP tool input and output schemas. | P0 | M1 | C |
| FR-AIX-201 | Generated schemas MUST be checked in, embedded in the assemblies, and compared with freshly generated ones in CI. | P0 | M1 | C |
| FR-AIX-202 | Schema changes MUST follow a compatibility policy (additions are minor, removals and type changes are major) checked against the previous release. | P1 | M7 | C |
| FR-AIX-203 | The agent developer guide MUST show the describe, apply, lint, render and undo loop with samples that run in CI. | P1 | M3 | C |
| FR-AIX-210 | `ElementRef` MUST parse, print and resolve every step of the section 4.1 grammar, with the parent-dependent meanings of section 4.2; area chapters MUST register their steps through the step registry and MUST NOT add steps that are not in the grammar. | P0 | M1–M4 | U |
| FR-AIX-211 | Every operation parameter of a type listed in section 6.6 MUST use that type's single definition and shared parser; the schema export MUST fail when a chapter defines a parallel grammar or when two chapters define operations with the same name. | P0 | M1 | U, A |
| FR-AIX-212 | `Bounds` MUST accept the object form of section 6.6, resolve percentages against the slide size, and reject negative width or height with an error that points at the member. | P0 | M1 | U |
| FR-AIX-213 | `DescribeOptions.Layout` MUST supply the layout-derived `DeckView` fields; without a provider those fields MUST be omitted and the view MUST report `layout: "unavailable"`, and the core package MUST NOT reference rendering. | P0 | M2 | U |
| NFR-AIX-004 | The engine overhead for an empty batch (parse, validate, transaction, result) MUST be at most 0.2 ms. | P2 | M2 | B |
| TR-AIX-005 | A scripted scenario suite MUST replay agent tasks (create from outline, edit text and layout, fix lint findings with suggested operations, undo) as operation scripts and assert the final decks and lint results. | P0 | M2 | U |

## 13. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| — | `ElementRef`, `DeckView`, `DeckOperation`, `DeckLinter`, `RenderForVision`, `DeckBuilder`, `DeckChunker` | FR-AIX-001..092 | P0 | New capability with no inventoried counterpart; Aspose's AI namespace is mapped in [39](39-ai-services-mcp.md) |

## 14. Open questions

1. Default vision budget profile (1568 px / 1.15 MP fits common multimodal models). Owner may add named profiles (D-013).
2. Whether `History` should persist across save/load. Default: not persisted in 1.0. Decides: owner. Tracked as D-128.
3. Schema generation, found by T38.10.01. docs/api/namespaces.md has no row for schema types, so SchemaConstraints and its element types live in PowerSharp.AgentInterface.Operations. FR-AIX-200 asks for self-contained documents while spec 04 §6.13 shows a cross-file `$ref` to `powersharp.primitives.schema.json`; the generator inlines shared definitions per document. The `$id` form is `https://schemas.powersharp.dev/agent/{name}/{major}.{minor}/{last segment}.schema.json`, which FR-AIX-200 leaves open.
4. Batch aliases, found by T38.03.05. `$alias` is not in the §4.1 ref grammar and ElementRefJsonConverter rejects it, so operation members that accept alias refs must be strings; either `$alias` joins the grammar and the shared `elementRef` schema text, or `target` members stay strings. Alias names default to 1 to 64 ASCII letters, digits, `_` or `-` starting with a letter or `_`, bound to the operation's first created ref, else its first changed ref. Validating operation k against the state earlier operations left (FR-AIX-031) means the engine applies while validating and rolls back on failure or dry run (FR-AIX-136); T38.03.07 settles that.
5. Operation records and source-generated JSON, found by T38.03.10. A source-generated record whose non-nullable `init` property has an initializer reads as null when the JSON omits it, and RequestReader reports no error, so operation records written with `init` and defaults hold nulls after a read. §6.2 could require `required` or `set` for such members, or the registry could check that reading `{}` leaves no non-nullable member null.
6. Embedded schemas, found by T38.10.02. FR-AIX-201 does not say how embedded schemas are named or read at runtime; they are `PowerSharp.Agent.Schemas.<path>` resources read by an internal AgentSchemas, and public access for hosts or the MCP server is a later API decision. Only the deck-view schema is generated until operation modules are registered in `SchemaSources.Default.Modules`, after which the drift check forces their schemas to be committed.
7. Schema validation, found by T38.03.04. FR-AIX-135 does not say which keywords give PSA3805 and which PSA3806; bounds give PSA3806 and multipleOf, pattern and uniqueItems PSA3805. NFR-NFR-173 asks for NonBacktracking regexes, but JSON Schema patterns need ECMAScript semantics, which NonBacktracking does not support, so patterns run in ECMAScript mode with a 200 ms timeout. A typed operation is validated with its defaults written out (open question 5), so each schema must accept its contract's defaults; T38.03.07 should choose the typed or raw route per entry point.
8. Schema compatibility, found by T38.10.03. The chapter says additions are minor, but adding a required property or a new limit breaks existing producers, so the policy in docs/agents/schema-versioning.md treats them as major; an unknown keyword that changes is also major, and removing a document is always reported. The chapter should state these rules. Until T38.10.05 delivers tools/CodeCatalog the generated llms-full.txt reads codes.json directly.
9. Apply pipeline, found by T38.03.07. ID allocators are restored by a rollback and a dry run since T38.16.02 (IR-ARC-011), so the real run returns the refs of the dry run; a batch with a change that cannot be rolled back (comment storage conversion, slide size) keeps its IDs. A dry run works on the deck itself, so the host must keep readers out, as for any change; the chapter does not say so yet. Restoring the version after an exact rollback (PresentationVersion.RestoreAfterExactRollback) changes the only-grows rule of FR-ARC-031, and spec 01 §6.3 should say so. An atomic batch stops at the first failing operation. §6.2's Presentation.Apply extension has no registry parameter, so the engine is an instance class. suggestedOps is not in the result yet. The diff (T38.11.03) holds the views of elements an applier resolved or announced; a third-party operation that changes a page without `ReportChanging` has no `before` for it. The PSA3809 text in eng/diagnostics/registry.json speaks only of appliers. After a dry run on a loaded deck, SourcePartTracker still marks parts dirty.
10. Operation test kit, found by T38.03.08. The public API cannot add slides or shapes and FirstSlideNumber is not journaled, so the kit uses only the public surface and its own tests and fake module live in PowerSharp.Tests; a public deck-building API for tests would let area projects use it fully. DeckStateDump duplicates the internal ModelStateDump by name, and the kit cannot assert that no transaction is left open because DeckTransaction is internal.
11. History options, found by T38.06.01. The chapter gives no MaxBytes default; 64 MiB is chosen as HistoryOptions.DefaultMaxBytes. Spec 07 §3.4 lists only LoadOptions.EnableHistory, so the History options on both records and CreateOptions.EnableHistory should be added to its sketch. Presentation.History is null when history is off rather than a disabled holder.
12. Change sets, found by T38.06.02. ChangeSet, ChangeSetSource and ChangeSetScope live in PowerSharp.AgentInterface, where existing transaction tests already use ChangeSet, not in .History. The chapter gives no size accounting; each set's estimate is fixed per record, a removed node counting 256 bytes without its descendants or blobs, so MaxBytes underestimates after large deletes. One set per public call is really one per version increment. FR-AIX-152's eviction diagnostic is left to T38.06.05, and batch sets carry no label yet.
13. Undo and redo, found by T38.06.03. §6.5 does not list CanUndo, CanRedo, UndoneChangeSets, the nullable ChangeSet results or whether undone sets count toward MaxBytes; they are added, and spec 07's sketch needs them. An irreversible set blocks undo of itself and everything older. A node removed by one call and edited while detached is restored in its edited state; doing both in one scope avoids it. Undoing a slide insertion creates its lazy comment collection, as rollback already does. Changes recorded but not yet stored as a set stay in the journal across undo and redo.
14. Checkpoints and the history budget, found by T38.06.04 and T38.06.05. FR-AIX-151 names no HistoryCheckpoint type or Checkpoints list; names are ordinal and 1 to 256 characters, reusing a name moves the mark to the end, and an unknown name throws ArgumentException. UndoTo over k sets raises Version by k, one per undo as FR-AIX-153 says. Eviction reports the new PS3801 through Presentation.EditDiagnostics, which nothing sets yet and CreateOptions cannot supply, so the warning reaches a sink only when a caller assigns one; §7 should list PS3801. Spec 07's sketch still lacks Checkpoint, Checkpoints, UndoTo, CanUndo, CanRedo and UndoneChangeSets.
15. Describe and the Outline level, found by T38.02.02. The ETag is only said to combine presentation identity and version; it is the first 8 bytes of SHA-256 over a fixed label and the ID seed in hex, then a hyphen and the version. Layout and hasNotes are emitted since T07.18.02. §5.4 limits document text to text, notes, altText, cells, values and name, yet §5.1 and 07 §12.1 put it in title; title is declared document text. DescribeOptions lacks MaxTokens, Tokens and Layout and adds Contributors. Defaults where the spec is silent: slideCount includes hidden slides, commentCount excludes replies, presets are camelCase member names, an unmatched scope gives the deck node alone, and sections is omitted when none is in scope.
16. Content level, found by T38.02.03. Notes, effective bullets, evaluated fields, math as LaTeX and picture, table, chart and SmartArt fields wait for the model (T07.11.01, S11.03, chapter 19 and the frame types), and AutoShape holds no text body yet. The slide-level hyperlinks list of spec 07 is emitted since T07.18.03 and also covers hover links and links in cells. Document text also appears in title, author, tooltip, hyperlink targets and unknown field types, beyond the fields §5.4 lists. Spec 09 names altTitle where spec 14 says title. Comment times are written in UTC, dropping the offset. T07.18.03, T09.16.01 and T11.17.01 declare the same fields under other paths and should extend ContentContributor. A scope ref to a shape inside a group drops the group, so the shape is never reached.
17. Lint engine, found by T38.04.01. The chapter does not say what happens when a rule throws (its findings are dropped, the run goes on and a note names the rule), where findings outside slides sort (deck, sections, slides with their notes, masters, layouts, the rest) or how many findings a rule may give (1,000 by default, with a note). Hidden slides are linted. Rule codes must be in the diagnostics registry, so hosts cannot add their own. Lint of a batch and of a build reports `ProgressPhase.Linting`. RefResolver still answers NotSupported for sections, although the model has them.
18. Title rules, found by T38.04.02. A slide is reported without a title even when its layout has none; the chapter gives no exemption. A placeholder with only white space counts as empty, which FR-SCN-044 leaves open for drawing. Of slides with the same title only the later ones are reported, with the first as a value.
19. Lint, found by T38.04.04, T38.04.06 and T38.04.07. Section 7 gives PSL3811 no threshold: it reports when more than 10 percent of the pairs are in another order than visually. Rows follow FR-ENH-221, measured against the first shape of each row. The title placeholder comes before all rows (FR-ENH-221), so a picture left of the title, as in the layout Picture with Caption, is no finding. Two columns of three shapes that are read column by column reach 20 percent and are reported, although authors may mean that order; detecting columns would avoid it. The suggested order is a list of shape IDs that is cut at 64 characters like every text value, and a suggested operation needs setZOrder (T09.14.03). The schema of findings is schemas/agent/lint-report.schema.json (T39.01.04). The measurements that rendering rules read are ILayoutMeasurement and SlideMeasurement until chapter 24 defines SceneMetrics (T24.21.03).
20. Core operations, found by T38.16.01. Section 6.2 does not say which registry Apply uses: it is OperationRegistry.Core, the list of all built-in modules; a host with operations of its own builds a registry with AddCore and its modules and runs the engine itself. Apply takes no cancellation token, because the sketch and the engine have none.
21. Results of operations, found by T38.11.01 to T38.11.05 and T05.07.01. Lint runs before the commit of a batch, so that a dry run reports the same findings. FR-DIA-192 and FR-DIA-196 disagree about cancellation; 196 is followed: the result has PSA0502, nothing is thrown, and everything is rolled back also when Atomic is false. The specification has no JSON form that tells an exact expectText from a prefix, so either passes, and an empty guard matches only empty text. IfMatchVersion does not identify the deck, so a host with several decks compares ETags. Each batch runs at a version of its own, so VersionAfter can be one higher than the number of changes suggests.
22. Template view, outline and chunk contracts, found by T38.07.01, T38.08.01 and T38.09.01. The extension method is DescribeTemplate, which the chapter does not name. TemplateView.Layouts is filled since T38.07.02; DescribeTemplate takes an IPlaceholderCapacityEstimator. Without one a character is half as wide as the font size and a line 1.2 times as high; LayoutCapacityEstimator of PowerSharp.Rendering lays text out. A layout of the type cust or without a type gets its hint from its placeholders, not counting date, footer, slide number and header; the first rule that holds wins: none is blank, a centered title or subtitle is title, two texts and two objects are comparison, then chart, table and picture by placeholder, two content placeholders are twoColumn, one is bullets, and a title alone is closing. The DeckOutline JSON schema is not published yet. The chapter gives no defaults for the smallest font size and the number of continuation slides of the overflow policy: 12 pt and 10 are used. The metadata of a section chunk takes its first slide.
