# 01. Architecture

Status: Draft 0.1 · Area code: ARC · Epic: [E01](../backlog/E01-architecture-skeleton.md) · Depends on: [00](00-overview.md)

## 1. Scope

The module structure, layering rules, data flow, document-model design, options and services, threading, memory, error handling and public API rules that every other chapter builds on. Platform, packaging and build are in [02](02-platform-build-packaging.md). The display-list contract is in [03](03-display-list.md).

## 2. Architectural principles

| ID | Principle |
|---|---|
| AP1 | **Model is format-agnostic.** The document model knows nothing about XML, records or ZIP. Formats translate to and from it. |
| AP2 | **Preserve what you do not understand.** Every reader keeps unknown elements, attributes, extensions and parts as opaque payloads anchored to their model owner. Writers re-emit them in place. |
| AP3 | **Declared versus effective.** The model stores only what the file declares. Inherited and default values are computed by one resolver (section 6.3), never copied into the model. |
| AP4 | **One rendering path.** All visual output (raster, PDF, XPS, SVG, EMF, HTML) goes model → scene → display list → backend. No exporter walks the model to draw. |
| AP5 | **Managed first.** Every capability exists in managed code. The Rust core is an optional accelerator with the same contract ([26](26-native-core.md)). |
| AP6 | **Explicit composition.** No reflection-based discovery, module initializers that register features, or service locators. Features are reached through extension methods and explicit options, which keeps trimming and NativeAOT effective. |
| AP7 | **Streaming where size is unbounded.** Media, embedded objects and large parts stay in a blob store and are read on demand. Exporters write page by page. |
| AP8 | **Bounded by default.** Every parser enforces limits from [05](05-diagnostics-limits-resources.md) and honours cancellation. |
| AP9 | **AI-first.** Every capability is reachable through an addressable, schema-described operation layer, and every read through a token-budgeted representation ([38](38-ai-agent-interface.md)). A feature is not done until its operations, `DeckView` fields and lint rules exist. Provider-specific AI stays out of the core ([39](39-ai-services-mcp.md)). |

## 3. Module map

Assemblies, lowest layer first. A module may reference only modules in lower layers or the same row's listed dependencies. Cycles are forbidden and checked in CI (E01).

| Layer | Assembly / package | Responsibility | References |
|---|---|---|---|
| L0 | `PowerSharp.Primitives` | Units, geometry math, color model and transforms, diagnostics and warning codes, limits, cancellation helpers, blob store, pooled buffers, invariant formatting, image header sniffing, font-source option records (`FontOptions` and its rules, so that `LoadOptions.Fonts` needs no Text reference) | BCL only |
| L1 | `PowerSharp.Graphics` | Display list ([03](03-display-list.md)), path model, stroker, paints, glyph-run model, effect descriptors, display-list binary and debug serializers | Primitives |
| L1 | `PowerSharp.Packaging` | ZIP/OPC packages, flat OPC, CFB (compound files), markup compatibility (MCE) processing, safe XML reader/writer factories | Primitives |
| L2 | `PowerSharp.Text` | Font parsing and embedding formats, font discovery and indexing, font providers (built from the `FontOptions` of Primitives), substitution and fallback resolution, Unicode algorithms, OpenType shaping, paragraph layout | Primitives, Graphics |
| L2 | `PowerSharp.Imaging` | Raster codecs, EMF/WMF/EMF+ interpreters, SVG interpreter, image processing, basic ICC color management | Primitives, Graphics, Text |
| L3 | `PowerSharp` | Document model, PPTX/PPT/ODP/flat-XML readers and writers, encryption, protection, signatures, VBA, chart workbook (SpreadsheetML subset and formula engine), editing operations, text search and extraction; agent interface core: element refs, `DeckView`/`TemplateView`, operations engine, history, structural lint, outline-to-deck builder, chunking, JSON schemas ([38](38-ai-agent-interface.md)) | Primitives, Packaging |
| L4 | `PowerSharp.Rendering` | Scene construction (geometry, tables, charts, SmartArt, math, page layouts), managed rasterizer, raster outputs, transition frames (the animation timeline is evaluated in `PowerSharp`, IR-ANI-001), thumbnails; layout lint, vision renders with marks, contact sheets, render diffs; the export types shared by every exporter (page selection, export options base, progress) | PowerSharp, Graphics, Text, Imaging |
| L4 | `PowerSharp.Rendering.Native` | Bindings to the Rust core and its per-RID native assets | Rendering, Graphics |
| L5 | `PowerSharp.Export.Pdf` | PDF writer, PDF/A, PDF/UA, encryption | Rendering, Text, Imaging |
| L5 | `PowerSharp.Export.Xps` | XPS (ECMA-388 and MS-XPS) writer | Rendering, Text, Imaging |
| L5 | `PowerSharp.Export.Svg` | SVG and EMF/EMF+ writers | Rendering, Text, Imaging |
| L5 | `PowerSharp.Export.Web` | HTML, HTML5, Markdown, XAML writers | Rendering, Export.Svg, Export.Xps (XAML reuses the XPS markup writer) |
| L5 | `PowerSharp.Import.Pdf` | PDF parser and page-to-slide conversion | PowerSharp, Graphics, Text, Imaging |
| L5 | `PowerSharp.Import.Html` | HTML subset parser and HTML-to-text-frame conversion | PowerSharp |
| L5 | `PowerSharp.Import.Markdown` | CommonMark/GFM parser and Markdown-to-deck conversion ([40](40-enhancements.md)) | PowerSharp |
| L5 | `PowerSharp.Provenance` | C2PA manifest creation, signing, embedding and verification ([40](40-enhancements.md)) | PowerSharp, `System.Formats.Cbor` (pending D-016) |
| L5 | `PowerSharp.Ai` | `AIFunction` tool set, model-powered features (generation, alt text, notes, translation, summary, review, Q&A, embeddings, caption generation), prompt safety, and the export contract (`IPresentationExporter` with its output and secret resolvers, which `PowerSharp.Conversion` implements; Ai never references Conversion) ([39](39-ai-services-mcp.md) §4.1, [27](27-pdf-export.md) §12.7) | PowerSharp, Rendering, `Microsoft.Extensions.AI.Abstractions` |
| L5 | `PowerSharp.Ai.Tokenizers` | Exact model tokenizers for token budgets ([39](39-ai-services-mcp.md) S39.20) | Ai, `Microsoft.ML.Tokenizers` |
| build | `PowerSharp.Generators` | Roslyn incremental source generator for typed templates; build-time only, `netstandard2.0` (ADR-0005) ([40](40-enhancements.md)) | Microsoft.CodeAnalysis (build-time) |
| build | `PowerSharp.Migration.Analyzers` | Roslyn analyzers and code fixes (`PSMIG`) for code migrating from Aspose.Slides; build-time only, `netstandard2.0` ([37](37-compat-out-of-scope.md)) | Microsoft.CodeAnalysis (build-time) |
| L6 | `PowerSharp.Conversion` | One-call conversion, merge, compress, iteration helpers, format-enum dispatch | All of the above |
| L6 | `PowerSharp.Mcp` | MCP server library; wires `ExportOperations` of Conversion into the Ai tool set as `ToolsetOptions.Exporter` ([39](39-ai-services-mcp.md)) | Ai, Conversion |
| L6 | `PowerSharp.Mcp.Tool` | `powersharp-mcp` dotnet tool and single-file NativeAOT binaries ([39](39-ai-services-mcp.md) S39.08) | Mcp |
| L6 | `PowerSharp.Cli` | `powersharp` dotnet tool (convert, inspect, render, validate, describe, apply, lint) | Conversion |
| L6 | `PowerSharp.Agents` | Agent host: workspaces, threads, runs, interactions (approvals, outline review, questions), shared state, change feed, canvas services, artifacts, stores, the deck agent loop and the A2UI surface generators; wires `ExportOperations` into the Ai tool set like Mcp ([41](41-agent-host-web-app.md)) | Ai, Conversion, `Microsoft.Extensions.AI.Abstractions` |
| L6 | `PowerSharp.Agents.AgUi` | AG-UI 1.0 server adapter ([41](41-agent-host-web-app.md)) | Agents, ASP.NET Core shared framework |
| L6 | `PowerSharp.Agents.A2A` | A2A 1.0 server adapter ([41](41-agent-host-web-app.md)) | Agents, ASP.NET Core shared framework |
| app | `PowerSharp.AgentServer` (`apps/agent-server`) | ASP.NET Core application that hosts the adapters, the MCP endpoint, a REST API and the web app's files; never packed ([41](41-agent-host-web-app.md)) | Agents, Agents.AgUi, Agents.A2A, Mcp, Conversion |
| app | `apps/web` | The web app and the source of the MCP Apps deck viewer: Svelte 5, TypeScript and Vite; not a .NET project and never referenced by one ([41](41-agent-host-web-app.md)) | The npm allow-list of [02](02-platform-build-packaging.md) §2.4 |
| — | `PowerSharp.All` | Meta-package referencing the library packages listed in [02](02-platform-build-packaging.md) FR-PLT-045 | — |
| opt | `PowerSharp.Compat.AsposeSlides` | Optional migration facade, legal-gated ([37](37-compat-out-of-scope.md)) | Conversion |
| opt | `PowerSharp.Extensions.Logging` | `IDiagnosticsSink` bridge to `Microsoft.Extensions.Logging` (pending D-007) | Primitives, `Microsoft.Extensions.Logging.Abstractions` |
| test | `PowerSharp.TestUtilities`, `PowerSharp.Graphics.Testing`, `PowerSharp.Agent.TestKit`, `PowerSharp.Ai.TestKit` | Shared test helpers ([36](36-testing-conformance.md) S36.01), display-list test helpers (E03), operation, lint and equivalence kits for area AI surfaces (E38), scripted chat client (E39); under `tests/`, never packed | The assemblies they test |

Namespace ↔ assembly: each assembly owns its namespace prefix (`PowerSharp.Graphics.*` lives only in `PowerSharp.Graphics`). The document core owns the root `PowerSharp` (model root, presentation, slides, layouts, masters) and a closed list of sub-namespaces such as `PowerSharp.Shapes`, `PowerSharp.Themes`, `PowerSharp.RichText` (the core text model; `PowerSharp.Text` belongs to the Text assembly) and `PowerSharp.Formats`, none of which collides with an assembly-owned prefix. There is no `PowerSharp.Slides` namespace. The namespace table, [docs/api/namespaces.md](../api/namespaces.md) (decision D-006), is authoritative; a chapter's code sketch that differs from it is wrong.

### 3.1 Why these boundaries

- `PowerSharp` (document core) has no dependency on fonts, imaging or rendering, so document-generation and text-processing apps stay small.
- Rendering and every exporter are separate packages reached through extension methods (`slide.RenderToImage(...)`, `presentation.SaveAsPdf(...)`), which keeps AP6.
- `PowerSharp.Conversion` is the only place with a format-enum switch over all exporters, so apps that do not reference it trim unused exporters.
- `PowerSharp.Agents` knows no web framework and no agent protocol. AG-UI and A2A are thin adapter packages on top of it, so a protocol revision, or a switch to a protocol SDK, never touches the host, and an application that uses PowerSharp only as a library pays nothing for them ([ADR-0010](adr/0010-agent-host-and-web-app.md)).

### 3.2 Layout services needed at save time

Some saves need layout or rendering: autofit scale (`normAutofit@fontScale`), SmartArt drawing regeneration, chart image fallbacks for ODP, equation fallback pictures, slide thumbnails (`docProps/thumbnail`), font embedding with subsetting, and image processing on insert. The document core defines interfaces for these (`ITextFitService`, `ITableFitService`, `ISmartArtLayoutService`, `IChartSnapshotService`, `IChartReadabilityScorer` (namespace `PowerSharp.Charts`), `IMathSnapshotService`, `IInkSnapshotService` (a PNG picture of ink and its place relative to the frame), `IThumbnailService`, `IFontEmbeddingService`, `IImageProcessingService`) on `SaveOptions.Layout` (the `LayoutServices` record). Namespaces: the `LayoutServices` record and `ITextFitService`, `ITableFitService`, `IFontEmbeddingService`, `IMathSnapshotService`, `IInkSnapshotService` and `IChartSnapshotService` are in `PowerSharp.Formats` (declared by the chapters that own the behaviour: 12, 19 and 17); `IThumbnailService` is in `PowerSharp.Formats.Pptx` ([21](21-pptx-io.md)), `ISmartArtLayoutService` in `PowerSharp.SmartArt` ([18](18-smartart.md)) and `IImageProcessingService` in `PowerSharp.Pictures` ([14](14-pictures-imaging.md)); all are in the core assembly. `PowerSharp.Rendering` provides implementations (`RenderingLayoutServices.Default`). Without them, the core keeps the declared values and marks dependent caches stale, which PowerPoint recomputes on open (each chapter states what is written when a service is absent).

## 4. Data flow

```
          Load                                   Save
  bytes ─► FormatDetector ─► Reader ─┐    ┌─► Writer ─► Packaging ─► bytes
                                      ▼    │
                              Document model (declared values + preserved payloads)
                                      │
                         Effective-value resolver (cached, versioned)
                                      │
                          Scene construction  (PowerSharp.Rendering)
         geometry · text layout · tables · charts · SmartArt · math · effects
                                      │
                                Display list   (PowerSharp.Graphics)
            ┌──────────────┬──────────────┼──────────────┬──────────────┐
      Managed raster   Native raster     PDF        XPS / SVG / EMF   HTML
```

### 4.1 Load pipeline

1. `FormatDetector` sniffs at most the first 64 KiB, plus for seekable input the ZIP central directory or CFB directory and at most 1 MiB of the entries needed to confirm the format (FR-PKG-401; rules in [06](06-packaging.md)): ZIP with `[Content_Types].xml`, CFB with `PowerPoint Document` or `EncryptionInfo`/`EncryptedPackage`, ODF `mimetype`, flat OPC `pkg:package`, FODP `office:document`.
2. If the container is encrypted, `PowerSharp` security ([32](32-security.md)) decrypts it with `LoadOptions.Password` into a temporary package backed by the blob store.
3. The format reader builds the model part by part. Parts the model does not consume are kept as preserved parts with their relationships.
4. Large binary parts (media, OLE data, embedded fonts, embedded workbooks) are registered in the blob store, not read into memory (AP7).
5. Diagnostics go to `LoadOptions.Diagnostics` (warning codes in [05](05-diagnostics-limits-resources.md)).

### 4.2 Save pipeline

1. The writer serializes each model owner to its format. For PPTX, a part that is unchanged since load and whose dependencies are unchanged is copied byte for byte from the source package (verbatim-copy optimization; turned off by `PptxSaveOptions.ForceRewrite`).
2. Preserved payloads are re-emitted at their anchors. Preserved parts are copied with relationship IDs remapped.
3. Output is deterministic (constraint C8): relationship IDs, part names, ZIP entry order, timestamps and GUIDs come from deterministic rules in [21](21-pptx-io.md).

### 4.3 Agent loop

```
agent ──describe (budgeted DeckView)──► PowerSharp
agent ──apply(ops, ifMatchVersion, dryRun)──► validate → transaction → lint → ApplyResult (refs, diff, findings)
agent ──render for vision (marks)──► image + MarkMap ──► agent verifies, fixes with more ops, or undoes
```

The same operations engine serves the typed API's convenience methods, the CLI, `PowerSharp.Ai` tools, the MCP server, and the agent host with its AG-UI and A2A adapters and the web app ([41](41-agent-host-web-app.md)), so behaviour cannot drift between them. The agent host adds what lies between a model and a person: who owns an open deck between requests, how a run streams to a screen, and how a person approves a change.

### 4.4 Render pipeline

1. A `RenderSession` snapshots the presentation version and the font provider.
2. Scene construction resolves effective values, lays out text and objects, and emits a display list per page ([24](24-scene-construction.md)).
3. A backend consumes the display list. Backends declare capabilities; unsupported features (for example blur in PDF) are rasterized in place by the shared raster-island service ([03](03-display-list.md#51-raster-islands)).

## 5. Formats, exporters and importers

```csharp
// Native document formats (read and write) live in the PowerSharp assembly.
public static class Presentation          // conceptual: entry points on the model root type
{
    public static Presentation Create(CreateOptions? options = null);
    public static Presentation Load(string path, LoadOptions? options = null);
    public static Presentation Load(Stream stream, LoadOptions? options = null);
    public static ValueTask<Presentation> LoadAsync(Stream stream, LoadOptions? options = null, CancellationToken ct = default);
    public static PresentationInfo Inspect(Stream stream, InspectOptions? options = null); // format, encryption, properties without full load
}
// presentation.Save(path) infers the format from the extension; presentation.Save(stream, DocumentFormat.Pptx, options).

// Exporters are extension methods in their own packages:
//   presentation.SaveAsPdf(stream, new PdfExportOptions { Compliance = PdfCompliance.PdfA2b });
//   slide.RenderToImage(new RasterOptions { Width = 1920, Format = RasterFormat.Png }).Save(stream);
// Importers likewise: PdfImporter.ImportPages(presentation, pdfStream, options).
```

Internally every reader, writer and exporter implements a narrow interface (`IPresentationReader`, `IPresentationWriter`, `IPageExporter`) so tests and the conversion layer can drive them uniformly (`IPresentationReader` and `IPresentationWriter` are in `PowerSharp.Formats`, `IPageExporter` in `PowerSharp.Rendering.Export`). These interfaces are public but marked advanced (`[EditorBrowsable(Advanced)]`).

## 6. Document model design

### 6.1 Ownership and identity

- The model is a tree rooted at `Presentation`. Every node has exactly one parent and knows its `Presentation`. Moving a node between parents is a remove plus insert.
- Nodes that PowerPoint identifies by ID (slides `sldId`, shapes `cNvPr@id`, comments, sections) keep the file's IDs. New nodes get IDs from per-scope allocators that never reuse an ID within a presentation's lifetime.
- Cross-presentation operations (clone slide into another deck, merge) go through an `Importer` that deep-copies nodes and remaps dependencies: masters, layouts, themes, images (deduplicated by content hash), fonts, custom XML, embedded objects, comment authors.
- Model types are sealed classes. Inheritance appears only where the domain has a real hierarchy (shape kinds). No interface-per-class pattern (ADR-0001).

### 6.2 Values, units and nullability

- Lengths are stored as EMU (`long`) and exposed through the `Length` value type ([04](04-core-primitives.md)). Angles use `Angle` (60,000ths of a degree). Percentages use `Ratio` (1/100,000 fractions, ECMA-376 ST_Percentage) where the file format does.
- A declared property is nullable when the format allows it to be absent (`Length? MarginLeft`). `null` means "inherit". Effective values are never null.
- Enumerations mirror the standard's simple types (`ST_*`). Each has an explicit `Unknown`/`Other` member that keeps the raw token for round-trip.
- Colors are stored unresolved (`ColorSpec`: scheme/system/preset/sRGB/scRGB/HSL plus the ordered transform list) and resolved by the theme and color map at render time ([08](08-themes-styles.md)).

### 6.3 Effective-value resolution

One resolver computes effective values for text, shape formatting, table cells, chart elements and SmartArt. For each property it walks a chain defined by the owning chapter, for example for a run property:

```
run rPr → paragraph-level list style (shape lstStyle) → placeholder chain lstStyle (layout, master)
→ master txStyles (title/body/other) → presentation defaultTextStyle → theme fonts → built-in default
```

Rules:

- Resolution is pure: same model version gives same result.
- Results are cached per (node, property group) with the presentation's version stamp. Any model mutation increments the version, which invalidates caches lazily.
- Every effective value can explain itself: `EffectiveValue<T>` carries the source level (`Declared`, `Placeholder`, `Master`, `Theme`, `Default`) for diagnostics and tests.
- The public API exposes effective values through `GetEffective()` methods returning immutable snapshots, so callers cannot accidentally write into an inherited level.

### 6.4 Preservation

- Each model node can hold `PreservedContent`: an ordered list of opaque payloads with anchors (`BeforeChild(n)`, `AfterChild(n)`, `Attributes`, `ExtensionList`) and the format that produced them (`Ooxml`, `Odf`, `Ppt`).
- OOXML payloads keep exact XML text including namespace declarations needed to re-emit them standalone, and the MCE context (`mc:Ignorable`, `mc:AlternateContent` choices) ([06](06-packaging.md)).
- When a node is deleted, its payloads go with it. When a node is cloned, payloads are cloned, and relationship references inside them are remapped where the reader recorded them (`r:id`, `r:embed`, `r:link` attributes).
- Writers emit payloads only into the same format. Saving to another format drops them and reports `PS0102 ContentNotConvertible` once per kind.

### 6.5 Blob store

- Binary content (images, media, OLE data, fonts, workbooks, VBA, preserved binary parts) is addressed by `BlobId` (content SHA-256) and stored in a `BlobStore` with three backings: source package (zero copy, read on demand), memory, temporary file.
- Policy comes from `LoadOptions.Blobs` (`MaxInMemoryBytes`, `AllowTemporaryFiles`, `TemporaryDirectory`). This covers Aspose's `BlobManagementOptions`.
- The source file or stream stays open while the presentation needs it. `Presentation` is `IDisposable` and `IAsyncDisposable`; disposal releases the source and deletes temporary files.
- File locking on the source follows `LoadOptions.SourceAccess` (`KeepOpen`, `CopyToTemp`, `LoadIntoMemory`), replacing Aspose's `PresentationLockingBehavior`.

### 6.6 Editing operations

Domain operations live on the owning node: `slides.InsertClone(index, slide)`, `shapes.AddAutoShape(PresetShape.RoundRectangle, bounds)`, `table.MergeCells(range)`, `chartData.SetValue(...)`. Each chapter specifies its operations, their inheritance effects, and what is invalidated.

## 7. Options and services

- Options are immutable `sealed record` types with `init` properties and validation in their constructors or `Validate()`. Derived options (`PdfExportOptions`) do not inherit from unrelated bases; shared settings are composed (`FontOptions Fonts`, `DiagnosticsOptions Diagnostics`).
- Font settings travel through options as the plain-data `FontOptions` of `PowerSharp.Primitives.Fonts` ([12](12-fonts-text-layout.md) §3.3); the `IFontProvider` built from them lives in `PowerSharp.Text` and is passed explicitly only to APIs of layers that reference it.
- Shared services passed through options: `IFontProvider` where the options belong to a layer that references `PowerSharp.Text`, `IResourceResolver` for external links and resources ([05](05-diagnostics-limits-resources.md)), `IDiagnosticsSink`, `TimeProvider` (fields such as date/time, document timestamps), `IProgress<ProgressInfo>`, `CancellationToken`.
- Library code reads the clock only through the `TimeProvider` in options (default `TimeProvider.System`). This replaces Aspose's `CurrentDateTime`. Saving never invents timestamps: core properties keep their loaded values unless `SaveOptions.UpdateModifiedTime` is set. Determinism (C8) holds for identical inputs including the `TimeProvider`; tests use a fixed one.
- There is no global mutable configuration. `PowerSharpDefaults` exposes read-only defaults (for example the default font provider).

## 8. Threading model

- A `Presentation` is not thread-safe for concurrent mutation. Mutating it from two threads at once is undefined behaviour; debug builds detect it (`PS0101 ConcurrentMutation`).
- Read-only operations on an unmodified presentation are thread-safe: reading properties, effective-value resolution, scene construction and rendering different pages in parallel. Internal caches use immutable snapshots published with `Interlocked.CompareExchange`.
- Rendering APIs take an optional `MaxDegreeOfParallelism` and parallelize across pages, never within a page in the managed backend (the native core may parallelize internally).
- Font providers and blob stores are thread-safe.
- A host that shares one presentation between several callers serializes them itself. The agent host does this with one writer or many readers per workspace deck ([41](41-agent-host-web-app.md) FR-AGT-022).

## 9. Memory and performance practices

- Parsers use `XmlReader` and span-based binary readers; no `XDocument`/`XmlDocument` in production paths.
- Hot paths avoid LINQ, closures and boxing; use `ArrayPool<T>`, `stackalloc` for small buffers, and `System.Numerics.Vector128/256/512` or `TensorPrimitives` for SIMD.
- Large pixel buffers come from a pooled allocator with a per-session budget ([05](05-diagnostics-limits-resources.md)).
- Budgets in [35](35-nfr-performance.md).

## 10. Error handling

| Exception | When |
|---|---|
| `PowerSharpException` | Base type for library failures |
| `UnsupportedFormatException` | Format not recognized or not supported for the operation |
| `CorruptDocumentException` | Structure cannot be repaired (carries part, offset, reason) |
| `EncryptedDocumentException` | Encrypted and no password given |
| `InvalidPasswordException` | Password wrong |
| `ResourceLimitExceededException` | A limit from [05](05-diagnostics-limits-resources.md) was hit (carries the limit name and value) |
| `FeatureNotSupportedException` | A requested operation is outside implemented scope (never thrown for preserved content) |
| `OperationCanceledException` | Cancellation (BCL type) |

Recoverable problems are warnings, not exceptions. Readers repair what PowerPoint repairs (documented per chapter) and warn with a stable code.

## 11. Observability

- `ActivitySource("PowerSharp")` emits spans for load, save, render page, export page, font resolution and decryption, with tags for format, page count and backend.
- `Meter("PowerSharp")` exposes counters and histograms: bytes read/written, pages rendered, glyph cache hits, blob-store spills, native-backend fallbacks.
- No logging framework dependency. Diagnostics go to `IDiagnosticsSink`; a bridge to `Microsoft.Extensions.Logging` may ship as a separate optional package (E05 decides).

## 12. Public API rules

| ID | Rule |
|---|---|
| API1 | Follow the .NET Framework Design Guidelines; PascalCase; no Hungarian prefixes; no abbreviations except standard ones (Pdf, Xps, Svg, Html, Rgb, Emu). |
| API2 | Nullable reference types on; public API never returns `null` collections. |
| API3 | Model types are sealed classes; small immutable values are `readonly record struct`. |
| API4 | Collections expose `IReadOnlyList<T>` plus explicit mutation methods (`Add…`, `Insert…`, `Remove…`, `Move…`). No settable collection properties. |
| API5 | Units are explicit in types (`Length`, `Angle`, `Ratio`), never bare `float` points in new API. Conversion helpers exist for points, inches, centimeters, millimeters and pixels at a DPI. |
| API6 | Long-running operations accept `CancellationToken` and report `IProgress<T>`. Async overloads exist only for I/O-bound entry points (load, save, export to stream). |
| API7 | Binary inputs accept `Stream`, `ReadOnlyMemory<byte>` and file paths. Outputs write to `Stream` or a path. |
| API8 | Options are records (section 7). Methods have at most one options parameter. |
| API9 | Every public member has XML documentation with at least `summary`; `remarks` cite the standard clause when behaviour follows it. |
| API10 | Public API is baselined with `Microsoft.CodeAnalysis.PublicApiAnalyzers`; changes need API review (E01). |
| API11 | Advanced or low-level APIs carry `[EditorBrowsable(EditorBrowsableState.Advanced)]`. Experimental APIs carry `[Experimental("PSEXP###")]`. |
| API12 | No public type from `System.Drawing`. Interop helpers for `System.Drawing.Color` may live in an optional package. |

## 13. Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-ARC-001 | Each assembly in section 3 MUST exist as its own project with the stated references and no others. | P0 | M0 | A |
| IR-ARC-002 | A CI check MUST fail on any reference that violates the layering in section 3. | P0 | M0 | U |
| IR-ARC-003 | Public API MUST follow rules API1–API12 in section 12; an analyzer or the API review checklist MUST check each rule. | P0 | M0 | A |
| IR-ARC-004 | Public API MUST be baselined with PublicApiAnalyzers, and every change MUST pass API review before merge. | P0 | M0 | C |
| IR-ARC-005 | Options MUST be immutable sealed records composed as in section 7, and MUST be validated on construction or by `Validate()`. | P0 | M0 | U |
| IR-ARC-006 | The exception types in section 10 MUST exist; recoverable problems MUST be reported as warnings rather than exceptions. | P0 | M0 | U |
| IR-ARC-007 | Readers, writers and exporters MUST implement the interfaces in section 5 and be reachable without reflection. | P0 | M0 | U |
| IR-ARC-008 | Save-time layout services (section 3.2) MUST be optional; without them writers MUST keep declared values and mark dependent caches stale as each chapter specifies. | P0 | M1 | U |
| IR-ARC-009 | Library code MUST read time only through the `TimeProvider` in options, and saving MUST NOT change core-property timestamps unless `UpdateModifiedTime` is set. | P0 | M1 | U |
| IR-ARC-010 | Model nodes MUST keep exactly one parent and expose their owning `Presentation`. | P0 | M1 | U |
| IR-ARC-011 | ID allocators MUST never reuse an ID within one presentation's lifetime and MUST preserve IDs read from the file. The one exception is an exact rollback (transaction, savepoint, dry run, failed or rejected batch): it restores the allocators, because the elements that got the IDs never came to exist. Undo and redo never change an allocator. | P0 | M1 | U |
| FR-ARC-020 | Readers MUST capture unknown elements, attributes, extensions and parts as preserved content, and writers MUST re-emit them at the same anchors when saving to the same format. | P0 | M1 | R |
| FR-ARC-021 | Saving preserved content to another format MUST drop it and emit `PS0102` once per content kind, with the arguments `kind` and `name` (record type, element name or, for a part, its content type) and nothing of the content. | P0 | M1 | U |
| FR-ARC-030 | The effective-value resolver MUST be the only code path that computes inherited values, and each result MUST report its source level. | P0 | M1 | U |
| FR-ARC-031 | Effective-value caches MUST be invalidated by any mutation of the presentation (version stamp). | P0 | M1 | U |
| FR-ARC-040 | Binary content MUST be stored in the blob store and MUST NOT be materialized in memory unless an operation needs its bytes. | P0 | M1 | B |
| FR-ARC-041 | The blob store MUST honour `MaxInMemoryBytes`, `AllowTemporaryFiles` and `TemporaryDirectory`, and MUST delete its temporary files on dispose. | P0 | M1 | U |
| FR-ARC-050 | Verbatim part copy MUST be used for unchanged PPTX parts unless `ForceRewrite` is set, and MUST be disabled for parts whose relationships or dependencies changed. | P1 | M1 | R |
| FR-ARC-060 | All visual output MUST go through scene construction and the display list (AP4). | P0 | M2 | A |
| FR-ARC-070 | Read-only operations on an unmodified presentation MUST be safe to run concurrently (section 8). | P0 | M2 | U |
| FR-ARC-071 | Debug builds MUST detect concurrent mutation and report `PS0101`. | P2 | M2 | U |
| FR-ARC-080 | No library code MAY use reflection-based discovery, `Reflection.Emit`, module-initializer feature registration or global mutable configuration. | P0 | M0 | C |
| FR-ARC-085 | `ActivitySource("PowerSharp")` and `Meter("PowerSharp")` MUST emit the spans and instruments listed in section 11. | P1 | M2 | U |
| FR-ARC-090 | Typed convenience APIs that mirror an agent operation MUST call the shared operations engine so both paths behave identically. | P0 | M1 | U |
| FR-ARC-091 | A feature MUST NOT be marked done until its operations, `DeckView` fields and lint rules from its chapter's AI-surface section exist (AP9). | P0 | M1–M7 | A |
| NFR-ARC-001 | Every library project MUST build with `IsAotCompatible=true` and produce zero trim/AOT warnings. | P0 | M0 | C |
| NFR-ARC-002 | Loading a presentation MUST NOT read media, OLE, font or workbook payload bytes unless requested. | P0 | M1 | B |
| TR-ARC-001 | A layering test MUST enumerate assembly references of every shipped assembly and compare them to section 3. | P0 | M0 | U |
| TR-ARC-002 | A preservation test MUST inject unknown elements at every anchor kind and verify byte-identical re-emission after round-trip. | P0 | M1 | R |

## 14. Open questions

1. Final namespace table for the document core (E01 API review). Resolved by D-006 (approved 2026-12-11): [docs/api/namespaces.md](../api/namespaces.md). Tracked as D-006.
2. Whether `Microsoft.Extensions.Logging` bridging ships in 1.0 (E05). Tracked as D-007.
3. Whether `PowerSharp.Text` and `PowerSharp.Imaging` are published as standalone packages for non-presentation users or kept internal-facing (E02). Tracked as D-008.
4. Exact declaration of the `LayoutServices` record (section 3.2): the member and property names (`SaveOptions.Layout.Images` in chapter 14 and `SaveOptions.Layout.RecomputeAutofit` in chapter 12 are the only names the chapters use so far), and which of chapters 12, 14, 17, 18, 19 and 21 declares each service interface. Proposed: the record and the common options in chapter 07 next to `SaveOptions`, each interface in the chapter that owns its behaviour. Decides: E01.
5. Ownership at the top of the model (section 6.1): `Presentation` is not a `ModelNode` (chapter 07 §3.4), so "exactly one parent" reads as "exactly one owner". `ModelNode.Parent` is null for nodes the presentation owns directly and for detached nodes, and `ModelNode.Presentation` is null while a node or an ancestor is detached (T01.04.01). Open: what stops a node detached from one presentation from being attached to another without the `Importer`. Proposed: the typed collections check it. Tracked as D-150.
6. Inspection, found by T21.12.01: HiddenSlideCount is always 0, because FR-PPTX-260 forbids opening slides while FR-DOM-309 asks for the count. The 15 ms target of NFR-PPTX-004 is not measured. Updating encrypted files waits for S32.01.
7. Layout input, found by T12.05.01: equations reserve one em square until T19.13.03. The wide circle numbers use Wingdings codes from the Unicode table, not checked against PowerPoint. Section 3.4 of chapter 12 is brought up to date with T12.05.02.
8. Tabs, found by T12.05.04: the decimal separators come from a small table in PowerSharp.Text, which has no CLDR data; CultureInfo would differ between machines.
8. addShape, found by T09.13.03: new shapes get no run color until T11.28.01; smart routing falls back to elbow with PSA0918 and snap is ignored; text takes no Markdown and no picture bullets.
9. Headers and footers, found by T07.06.06: showSpecialPlsOnTitleSld of p:presentation has no member. PowerPoint writes no p:hf on layouts while FR-DOM-128 requires it; the library follows the requirement. Notes pages could not be compared, since PowerPoint without a window does not set them.
10. Fonts, found by T12.12.04: the axes of a variable font are chosen for bold and italic, but glyph runs, IFontFaceRef and ShapingRequest carry no variation instance, so such a style is not drawn yet; FontResolver still reports PS1207 for it. The cache limits are constants without a public option. PS1218 for an unknown warp comes with T12.11.02.
11. Line breaking, found by T12.05.03: the widths of PowerPoint differ from the exact sums of the advances by up to about 0.2 pt, so a line at the limit can still break differently.
12. Objects, found by T15.11.02 and T15.13.02: returnToParent of a zoom defaults to true in the schema and to false in the model; MaxGlbJsonBytes is 64 MiB in spec 15 and 16 MiB in the validator; the spec does not define Box3D, which the code has as six doubles. A preview picture of an OLE object that is out of date is neither saved nor reported.
13. Native core, found by T26.04.04 and T26.04.06: NativeRenderCore.CreateFactory waits for the backend registry (T25.12.01); PSDL 1.0 embeds every glyph outline, so the core never asks for one; no workflow publishes the NativeAOT probe yet, and the binding was tried on Windows x64 only.
14. Backgrounds and placeholders, chosen by T24.01.05 and T24.01.06 because the spec is silent: a translucent background is drawn over white; a line break counts as content of a placeholder, and a placeholder with a picture fill is not empty. PowerPoint blends gradient stops on a curve of its own (work goes on) and scales the outline towards the focus of a shape gradient, where spec 03 uses distances.
15. SmartArt definitions, found by T18.03.04 and T18.03.06: ECMA-376 gives neither the value type nor a default of an algorithm parameter and does not list the parameters of each algorithm, so the types follow the names and the validator follows FR-SMA-170 to 179, with stElem under cycle, rtShortDist under conn, and chDir and alignTx under every algorithm.
12. Strict and preservation, found by T21.07.01 and T21.23.03: T21.07.04 lacks the list of first-edition constraints of [MS-OE376]; the integers of dgm:prSet are read as 1/1,000 percent, which is not verified; removing a slide does not release its customer data references.
13. Inspect of a small package of 100 slides took 12 to 15 ms at best and up to 62 ms on a busy machine (NFR-PPTX-004: 15 ms); measure it again on an idle one. A presentation loaded for its properties only cannot be saved and throws, which the spec does not say.
14. Text layout, found by T12.05.07 and T12.05.08: PowerPoint stretches joined Arabic letters in thaiDist and justLow, PowerSharp widens spaces only; upright glyphs in vertical text and the height of a digit cell were measured with one font and size each; the scale of small capitals and of superscript is not in the compatibility file yet.
15. Raster references, found by T25.14.01 and T25.14.04: TR-RAS-001 needs vertices on the 1/256 grid of section 6.3 and TR-RAS-004 a reference that rounds where the backend stores 8-bit surfaces; the spec says neither. A composite operator other than SourceOver inside a non-isolated group acts on the group alone.
12. Text, found by T11.11.01 and T11.08.04: RunFormatPatch has no fill or outline until T11.28.01. When text is copied to another presentation, relationship identifiers in the preserved XML of a run, extensions of a hyperlink and a whole body set by SetTextBody are not mapped yet. An empty noaction link read from a file is kept; Hyperlink.None assigned by a caller is omitted as SR-DOM-084 says.
12. SmartArt, found by T18.02.02: PowerPoint without a window makes no SmartArt, so these models are checked against ECMA-376 only. T18.18.01 and T18.06.05 need decks.
13. Default masters, chosen by T07.12.03 and T07.12.04: the names of 25 layout types, which the spec does not give; notes and handout masters take the built-in theme even when the slide master has another.
14. Views and brand rules, found by T12.18.03, T38.02.04 and T40.15.01: the script fonts of a theme are found only from the run language; DeckView has no text overflow until a layout provider exists; the brand kit takes 2 pt as tolerance of its snap and title rules, which the spec does not give.
