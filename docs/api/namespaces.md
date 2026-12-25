# Namespace table

Status: approved by the owner 2026-12-11 (D-006), chapter text aligned the same day · Task: [T01.01.04](../backlog/E01-architecture-skeleton.md) · Decision: [D-006](../decisions.md) · Requirement: IR-ARC-003 · Spec: [01 §3 and §12](../spec/01-architecture.md)

This table maps every planned public type family of chapters 04–41 (chapters 01–03 are added for completeness) to a namespace and an assembly. It follows the namespace each chapter already states. Where chapters disagree or are silent, section 4 records the choice. Section 5 lists the places where chapter text differed from this table; after the owner approved the table on 2026-12-11 the chapters were corrected (the table wins over any chapter sketch), and section 5 now records what was done and what remains open.

## 1. Rules

| ID | Rule |
|---|---|
| NS1 | **One namespace, one assembly.** No namespace is defined by two assemblies (no split namespaces). A namespace belongs to the assembly named in the index of section 3. |
| NS2 | **Assembly-owned prefixes.** Every assembly other than the document core owns its own name as a prefix: `PowerSharp.Graphics.*` lives only in `PowerSharp.Graphics`, `PowerSharp.Rendering.*` only in `PowerSharp.Rendering`, and so on. The owner may add sub-namespaces below its prefix without changing this table's rules, but should add them to section 3 in the same change. |
| NS3 | **Carve-outs below an owned prefix.** A sub-namespace belongs to another assembly only when that assembly is named after it: `PowerSharp.Rendering.Native` (assembly `PowerSharp.Rendering.Native`, not Rendering), `PowerSharp.Ai.Tokenizers`, `PowerSharp.Ai.TestKit`, `PowerSharp.Agents.AgUi`, `PowerSharp.Agents.A2A`, `PowerSharp.Agents.TestKit`, `PowerSharp.Mcp.Tool`, `PowerSharp.Graphics.Testing`, `PowerSharp.Text.Dictionaries` (optional, D-032), `PowerSharp.Extensions.Logging`. The parent assembly MUST NOT define types in a carved-out namespace. |
| NS4 | **The document core owns the root and a closed list.** Assembly `PowerSharp` owns the namespace `PowerSharp` and exactly the sub-namespaces listed for it in section 3, not a `PowerSharp.*` wildcard. A new core namespace needs a row in this table and API review. |
| NS5 | **Reserved first segments.** No document-core namespace may start with a first segment owned by another assembly: `Primitives`, `Graphics`, `Packaging`, `Text`, `Imaging`, `Rendering`, `Export`, `Import`, `Provenance`, `Ai`, `Conversion`, `Mcp`, `Cli`, `Agents`, `Agent`, `AgentServer`, `Generators`, `Migration`, `Compat`, `Extensions`, `Testing`. The document-core text namespace is therefore `PowerSharp.RichText`, not `PowerSharp.Text`. |
| NS6 | **A namespace segment never equals a type name** in the same parent namespace (for example no type `Shapes` in `PowerSharp`, no namespace `PowerSharp.Presentation`). |
| NS7 | **Reach through extension methods.** A feature that lives in a higher-layer assembly adds its API to core types as extension members in the namespace named for it (`RenderToImage` in `PowerSharp.Rendering`, `SaveAsPdf` in `PowerSharp.Export.Pdf`). The core never gains a namespace to host them. |
| NS8 | **Namespace follows layer.** A namespace owned by a lower layer is never re-declared by a higher one to "hide" the layering (this is why the image sniffing types are in `PowerSharp.Primitives.Imaging`, not `PowerSharp.Imaging`; section 4, C2). |
| NS9 | **Non-library projects** (apps, tools, tests, analyzers, generators, benchmarks) use their assembly name as namespace for internal code and expose no public library API, except the test kits listed in section 3. |

## 2. Type-family table

Assembly names are the module-map names of [01 §3](../spec/01-architecture.md#3-module-map). "core" means assembly `PowerSharp`. "Stated" means the chapter names the namespace in a `namespace` declaration or in prose; "chosen" means the chapter is silent or ambiguous and section 4 records the choice.

| Family | Ch | Namespace | Assembly | Notes |
|---|---|---|---|---|
| Architecture contracts: `IPresentationReader`, `IPresentationWriter`, `LayoutServices` record and the save-time service interfaces `ITextFitService`, `IFontEmbeddingService`, `IMathSnapshotService`, `IChartSnapshotService` | 01 | `PowerSharp.Formats` | core | Chosen (C9). `IPageExporter` is in `PowerSharp.Rendering.Export`. `IThumbnailService` is in `PowerSharp.Formats.Pptx` (ch 21), `IImageProcessingService` in `PowerSharp.Pictures`, `ISmartArtLayoutService` in `PowerSharp.SmartArt`, as the chapters state. Advanced members carry `[EditorBrowsable(Advanced)]`. |
| Entry points and options of the model root: `Presentation`, `LoadOptions`, `SaveOptions`, `CreateOptions`, `DocumentFormat`, `SourceAccess`, `RepairPolicy`, `LoadScope`, `CloneOptions`, cross-presentation `Importer`, `RestoredRegion`, `ViewScale` | 01, 07 | `PowerSharp` | core | Stated by ch 07 (`namespace PowerSharp;`). `SaveOptions`, `CreateOptions` and `Importer` are chosen to sit with `LoadOptions`. |
| Build, packaging and CI | 02 | — | — | No public types. `PowerSharp.All` is a meta-package without code. |
| Display list: `DisplayList`, `DisplayListBuilder`, commands, resource IDs (`PathId`, `PaintId` …), paints, strokes, layers (`LayerParams`), `IDisplayListBackend`, `BackendCapabilities`, glyph-run model | 03 | `PowerSharp.Graphics` | `PowerSharp.Graphics` | Chosen (C10): chapter names only the assembly. Sub-namespaces below are owned by Graphics. |
| Display list utilities: `PathGeometry`, stroker, reference paint evaluator, raster-island planner | 03 | `PowerSharp.Graphics.Geometry` | `PowerSharp.Graphics` | Chosen. Uses `DeterministicMath` of ch 04 (see C3). |
| Display list serializers: binary encoder/decoder, debug text and JSON | 03 | `PowerSharp.Graphics.Serialization` | `PowerSharp.Graphics` | Chosen. |
| Display-list test helpers | 03, 36 | `PowerSharp.Graphics.Testing` | `PowerSharp.Graphics.Testing` (test, never packed) | NS3 carve-out. |
| Units and scalars: `Length`, `LengthUnit`, `RoundingMode`, `Angle`, `Ratio`, `Rational` | 04 | `PowerSharp.Primitives` | `PowerSharp.Primitives` | Stated. |
| Geometry primitives: `Point2D`, `Size2D`, `Rect2D`, `Insets`, `RelativeRect`, `PointF`, `SizeF`, `RectangleF`, `Affine`, `DeterministicMath`, `EllipseMath`, `Tolerance` | 04 | `PowerSharp.Primitives.Geometry` | `PowerSharp.Primitives` | Stated. `RelativeRect` is declared only here (C4). |
| Color model: `ColorSpec`, `ColorTransform`, `SchemeColor`, `SystemColor`, `PresetColor(s)`, `Rgb24`, `Rgba32`, `ColorF`, `IColorContext`, `ColorResolver`, `ColorMetrics`, `ColorText` | 04 | `PowerSharp.Primitives.Colors` | `PowerSharp.Primitives` | Stated. The XML codec `DrawingColorCodec` is internal to core (`PowerSharp.Formats.Pptx`). |
| Value codecs: `OoxmlValues`, `ValueParseResult`, `ParseStrictness`, `W3cDateTime`, `InvariantFormat` | 04 | `PowerSharp.Primitives.Values` | `PowerSharp.Primitives` | Stated; `[EditorBrowsable(Advanced)]`. |
| Unicode data subset used by the core (General_Category, Script, East_Asian_Width, font-slot classifier) | 12 | `PowerSharp.Primitives.Unicode` | `PowerSharp.Primitives` | Chosen. Distinct from `PowerSharp.Text.Unicode` (full algorithms). |
| Diagnostics: `DiagnosticCode`, `Diagnostic`, `IDiagnosticsSink`, sinks, `DiagnosticsOptions`, `DiagnosticDescriptor(s)` | 05 | `PowerSharp.Primitives.Diagnostics` | `PowerSharp.Primitives` | Stated. |
| Exceptions: `PowerSharpException`, `UnsupportedFormatException`, `CorruptDocumentException`, `EncryptedDocumentException`, `InvalidPasswordException`, `ResourceLimitExceededException`, `FeatureNotSupportedException`, `DiagnosticAbortedException` | 01, 05 | `PowerSharp.Primitives.Diagnostics` | `PowerSharp.Primitives` | Chosen (C8): lower layers (Packaging, Graphics) must throw them. Area exceptions (`ChartException`, `PptException`) live with their area. |
| Limits and memory: `ResourceLimits`, `LimitId`, `ResourceBudget`, `BudgetedBufferPool`, `LimitAction` | 05 | `PowerSharp.Primitives.Limits` | `PowerSharp.Primitives` | Stated for the limit types; `BudgetedBufferPool` chosen. |
| Progress and cancellation: `ProgressInfo`, `ProgressReporter`, `CancellationCheckpoint`, `ProgressAdapters` | 05 | `PowerSharp.Primitives.Progress` | `PowerSharp.Primitives` | Stated. |
| Resources and streams: `IResourceResolver`, `ResourceRequest`, `ResourceResolution`, `ResourceResolvers`, `StreamAccess`, `LinkedResourceSavePolicy` | 05 | `PowerSharp.Primitives.Resources` | `PowerSharp.Primitives` | Stated. |
| Blob store: `BlobId`, `BlobStore`, `BlobStoreOptions` | 01, 05 | `PowerSharp.Primitives.Blobs` | `PowerSharp.Primitives` | Chosen: blob store is an L0 responsibility (01 §3); no chapter names the namespace. |
| `Microsoft.Extensions.Logging` bridge | 05 | `PowerSharp.Extensions.Logging` | `PowerSharp.Extensions.Logging` (optional, D-007) | NS3 carve-out. |
| ZIP: `ZipDirectory`, `ZipReader`, `DeterministicZipWriter`, options | 06 | `PowerSharp.Packaging.Zip` | `PowerSharp.Packaging` | Stated. |
| OPC: `OpcPackage`, `OpcPart`, `PartName`, `ContentType`, `Relationship`, `PackageWriteOptions`, `CorePropertiesData` | 06 | `PowerSharp.Packaging.Opc` | `PowerSharp.Packaging` | Stated. |
| Markup compatibility: `UnderstoodNamespaces`, `MceOptions`, `MceXmlReader`, `IMcePreservationSink` | 06 | `PowerSharp.Packaging.Mce` | `PowerSharp.Packaging` | Stated. |
| Compound files: `CompoundFile`, `CfbStorage`, `CfbStreamEntry`, `CfbWriteOptions` | 06 | `PowerSharp.Packaging.Cfb` | `PowerSharp.Packaging` | Stated. |
| Format detection: `FormatDetector`, `DetectionResult`, `DetectedFormat`, `MediaSniffer` | 06 | `PowerSharp.Packaging.Detection` | `PowerSharp.Packaging` | Stated. |
| Safe XML: `SafeXml`, `SafeXmlReaderOptions`, `SafeXmlWriterOptions`, `XmlDtdPolicy` | 06 | `PowerSharp.Packaging.Xml` | `PowerSharp.Packaging` | Stated. |
| Document model: `Presentation`, `SlideBase`, `Slide`, `SlideLayout`, `SlideMaster`, `NotesSlide`, `NotesMaster`, `HandoutMaster`, slide/layout/master collections, `SlideSize`, `Placeholder`, header/footer types, `Section`, `CommentAuthor`, `Comment`, `DocumentProperties`, `CustomXmlPart`, `Tag`, `Hyperlink`, `ViewProperties`, `SlideShowSettings`, `CustomShow`, `PresentationInfo` | 07 | `PowerSharp` | core | Stated (`namespace PowerSharp;`). 01 §3 mentions `PowerSharp.Slides`: not used (C1, S1). |
| Themes and styles: `Theme`, `ColorScheme`, `FontScheme`, `FormatScheme`, `ColorMap`, `ThemeOverride`, `ObjectDefaults`, `EffectiveTheme`, `BuiltInThemes` | 08 | `PowerSharp.Themes` | core | Stated. |
| Shapes: `Shape`, `AutoShape`, `GroupShape`, `Connector`, `GraphicFrame`, `ShapeTree`, `ShapeCollection`, `ShapeFrame`, locks, alignment, black-and-white mode | 09, 24 | `PowerSharp.Shapes` | core | Stated (ch 09 and `BlackWhiteMode` in ch 24). |
| Geometry model: `PresetShape`, `ShapeGeometry`, `CustomGeometry`, paths and commands, adjust handles, `CustomGeometryBuilder`, `GeometryEvaluator`, `PresetTextWarp` | 09 | `PowerSharp.Shapes.Geometry` | core | Stated. Not to be confused with `PowerSharp.Primitives.Geometry` (math). |
| Formatting: fills, gradients, pattern and picture fills, `LineProperties`, dashes, joins, ends, effects (shadow, glow, reflection, soft edge, blur), image effects, 3D (`Scene3D`, `Shape3D`), `ShapeFormat`, `SlideBackground`, effective formats | 10 | `PowerSharp.Formatting` | core | Stated. Its second `RelativeRect` is dropped (C4). |
| Text model: `TextBody`, `Paragraph`, `Run`, `LineBreak`, `TextField`, `PreservedInline`, `TextBodyProperties`, `ParagraphProperties`, `RunProperties`, `ListStyle`, bullets, autofit, `TextRange`, search and replace types, effective text properties | 11 | `PowerSharp.RichText` | core | Stated; `PowerSharp.Text` is reserved for the Text assembly (NS5). |
| Font data model in the core: `PresentationFonts`, `EmbeddedFont`, `TextSettings` (Kinsoku) | 12 | `PowerSharp.RichText` | core | Chosen (C11): chapter 12 says "document core" without a namespace. |
| Font-source contracts carried by core options: `FontOptions`, `FontSources`, `FontSubstitutionRule`, `FontFallbackRule`, `FontSubstitutionCondition` | 12 | `PowerSharp.Primitives.Fonts` | `PowerSharp.Primitives` | Chosen (C15, resolves S7): plain data records so `LoadOptions.Fonts` needs no reference to `PowerSharp.Text`. |
| Fonts: `FontFace`, `IFontProvider`, `FontProvider`, font loading, requests and resolutions, `FontSubstitutionInfo` | 12 | `PowerSharp.Text.Fonts` | `PowerSharp.Text` | Stated. `FontProvider.Create` takes the `FontOptions` of `PowerSharp.Primitives.Fonts`. `FontSubstitutionInfo` carries an `ElementRef` (core) and probably belongs in `PowerSharp.Rendering.Text` (open, ch 12 open question 13). |
| Unicode algorithms: `UnicodeData`, `BidiParagraph`, `LineBreakEnumerator`, `GraphemeEnumerator`, `ScriptItemizer` | 12 | `PowerSharp.Text.Unicode` | `PowerSharp.Text` | Stated. |
| Shaping: `TextShaper`, `ShapingRequest`, `ShapedText` | 12 | `PowerSharp.Text.Shaping` | `PowerSharp.Text` | Stated. |
| Paragraph layout: `TextLayoutInput`, `TextLayoutOptions`, `TextLayout`, `TextLayoutEngine` | 12 | `PowerSharp.Text.Layout` | `PowerSharp.Text` | Stated. |
| Font embedding formats: `WoffCodec`, `Woff2Codec`, `EotCodec`, `MtxDecoder`, `OdttfObfuscation`, `FontSubsetter` | 12 | `PowerSharp.Text.Embedding` | `PowerSharp.Text` | Stated. |
| Rendering-side text services: `TextLayoutExtensions`, `PresentationFontExtensions` (measurement, autofit recompute, `ExplainTextLayout`) | 12 | `PowerSharp.Rendering.Text` | `PowerSharp.Rendering` | Stated. |
| Optional word-list data for SA-script segmentation | 12 | `PowerSharp.Text.Dictionaries` | `PowerSharp.Text.Dictionaries` (optional, D-032) | NS3 carve-out; only if D-032 chooses a separate package. |
| Tables: `Table`, `TableColumn`, `TableRow`, `TableCell`, `CellFormat`, table styles (`TableStyle`, `TableStylePart`, `BuiltInTableStyle`), effective cell formats, `TableLayout`, `TableLayoutEngine` | 13 | `PowerSharp.Tables` | core | Stated. |
| Pictures: `PictureFrame`, `CropInsets`, `ImageReference`, `PresentationImage`, `ImageCollection`, `SvgImage`, `AddImageOptions`, `IImageProcessingService` | 14 | `PowerSharp.Pictures` | core | Stated (illustrative in chapter; fixed here). |
| Image sniffing: `ImageFormat`, `ImageInfo`, `ImageColorType`, `ExifOrientation`, `ImageSniffer`, `SniffOptions` | 14 | `PowerSharp.Primitives.Imaging` | `PowerSharp.Primitives` | Chosen (C2): chapter writes `namespace PowerSharp.Imaging` for types that live in Primitives. |
| Imaging: `RasterImage`, `PixelFormat`, `DecodeOptions`, encoders and their options, `TiffWriter`, `GifWriter`, `MetafileInterpreter`, `SvgDocument`, `VectorImage`, `IDisplayListRasterizer`, `ImageProcessor`, `IccProfile`, `IccTransform`, `CcittFax`, `ImageMaterializer`, `ImageLimits` | 14 | `PowerSharp.Imaging` | `PowerSharp.Imaging` | Stated. |
| Rendering-side image services: `SvgConversion`, image processing and thumbnail implementations | 14 | `PowerSharp.Rendering` | `PowerSharp.Rendering` | Chosen (extension members, NS7). |
| Media: `MediaAsset`, `MediaFrame`, `AudioFrame`, `VideoFrame`, `CameraFeedFrame`, `MediaSource`, trim/fade/volume/playback records, `IMediaTimingService`, caption tracks, `ICaptionGenerator` | 15 | `PowerSharp.Media` | core | Stated. `ICaptionGenerator` is implemented in `PowerSharp.Ai`. |
| OLE, ActiveX, zoom, ink and 3D models: `OleObjectFrame`, `ActiveXControl`, `LegacyDiagramFrame`, `ZoomFrame` family, `InkShape`, `InkTrace`, `Model3DFrame` | 15 | `PowerSharp.Objects` | core | Stated for OLE; zoom, ink and 3D follow the same block (chosen). |
| Chart model: `Chart`, `ChartFrame`, `PlotArea`, chart groups, `ChartSeries`, values and categories, axes, titles, legend, data labels, trendlines, error bars, markers, `View3D`, extended-chart settings, `ChartData`, chart style parts, `ChartException`, `ChartCombinationException`, `ChartSummary`, `ChartRecommender`, `ExternalWorkbookLinkOptions` | 16 | `PowerSharp.Charts` | core | Stated. `ChartSummary` and `ChartRecommender` are placed here (S11). |
| Chart workbook and formula engine: `ChartWorkbook`, `Worksheet`, `Cell`, `CellValue`, `CellReference`, `CellRange`, number formatting (`NumberFormatCode`, `NumberFormatter`), recalculation, `ChartWorkbookException` family, `ChartWorkbookOptions` | 16 | `PowerSharp.Spreadsheet` | core | Stated (IR-CHM-003: must not depend on `PowerSharp.Charts`). |
| Chart layout and rendering: `ChartLayout`, axis, legend, series, data-point, label, trendline and error-bar layouts, `ChartLayoutOptions`, `ChartSnapshotService`, `ChartReadability`, `ChartReadabilityScorer` | 17 | `PowerSharp.Rendering.Charts` | `PowerSharp.Rendering` | Stated. |
| SmartArt model: `SmartArtFrame`, `SmartArtDiagram`, `SmartArtNode`, layout, color and quick-style definitions, `SmartArtDrawing`, `SmartArtLibrary`, `ISmartArtLayoutService`, create, layout-change and accessibility options | 18 | `PowerSharp.SmartArt` | core | Stated. |
| SmartArt layout engine implementing `ISmartArtLayoutService` | 18 | `PowerSharp.Rendering.SmartArt` | `PowerSharp.Rendering` | Chosen (FR-SMA-150 names the assembly only). |
| Math model: `MathItem`, `MathContent`, `MathParagraph`, `MathZone`, `MathNode` family (fraction, radical, nary, matrix …), `MathBuilder`, `MathConverter`, LaTeX and MathML options | 19 | `PowerSharp.Equations` | core | Stated. `MathItem` is declared here only (C5). |
| Math layout: `MathLayoutEngine`, `MathLayoutContext` | 19 | `PowerSharp.Rendering.Equations` | `PowerSharp.Rendering` | Stated. |
| Animation model: `SlideTiming`, time nodes, conditions, behaviors, targets, build list, `AnimationSequence`, `MainSequence`, `AnimationEffect`, `EffectPreset(s)` | 20 | `PowerSharp.Animation` | core | Stated (prose, IR-ANI-001). |
| Slide transitions: `SlideTransition`, transition options records, `TransitionSound` | 20 | `PowerSharp.Transitions` | core | Stated. |
| Timeline engine: `SlideTimeline`, `PresentationTimeline`, `TimelineOptions`, `SlideAnimationState`, `AnimationFrame` | 20 | `PowerSharp.Animation` | core | Stated (IR-ANI-001); the engine draws nothing. |
| Animation frames: `TransitionComposer`, `FrameGenerator`, `SlideAnimationPlayer`, `RenderedFrame` | 20, 30 | `PowerSharp.Rendering.Animation` | `PowerSharp.Rendering` | Stated by ch 20 and ch 30. |
| PPTX I/O: `PptxSaveOptions`, `OoxmlConformance`, `ThumbnailPolicy`, `PartNamingPolicy`, `MacroPolicy`, `IThumbnailService`, `PreservedContentInventory`, part reader/writer extension points | 21 | `PowerSharp.Formats.Pptx` | core | Stated. |
| PPT I/O: `PptLoadOptions`, `PptSaveOptions`, `ConversionReport`, `ConversionLoss`, `IMediaLinkHandler`, `PptException` | 22 | `PowerSharp.Formats.Ppt` | core | Stated. |
| ODP I/O: `OdpLoadOptions`, `OdpSaveOptions`, `OdfVersion`, `OdfExtensions`, `OdfEncryptionOptions` | 23 | `PowerSharp.Formats.Odf` | core | Stated. |
| Scene and render session: `RenderSession`, `ScenePage`, `PageRef`, `PageSelection`, `RenderOptions`, page layout options, `SceneMetrics`, `SceneOverrides`, `IGraphicFrameRenderer`, `ISceneOverlay`, `RenderingExtensions` (`RenderToImage`), `RenderingLayoutServices` | 24 | `PowerSharp.Rendering` | `PowerSharp.Rendering` | Stated. |
| Managed raster backend: `ManagedRasterBackend`, `RasterOptions`, `RasterFormat`, `RenderedImage`, `RasterExportExtensions`, `IRasterBackendFactory` | 25 | `PowerSharp.Rendering.Raster` | `PowerSharp.Rendering` | Stated. `DeterministicMath` is not here (C3). |
| Native core bindings: `NativeRenderCore`, `NativeBackendOptions`, `NativeCoreStatus`, `NativeRasterBackend` | 26 | `PowerSharp.Rendering.Native` | `PowerSharp.Rendering.Native` | Stated; NS3 carve-out of the Rendering prefix. |
| Shared export pipeline: `ExportPageSelection`, `ExportRuntimeOptions`, `ExportProgress`, `IExportOutput` and outputs, `IPageExporter`, `ExportSummary`, `SlideFrameDecorator` | 27 | `PowerSharp.Rendering.Export` | `PowerSharp.Rendering` | Stated for the pipeline types; `IPageExporter` chosen (C7). The output and secret resolvers are not here: see the next row. |
| Export request contract for agents and hosts: `IPresentationExporter`, `ExportHostServices`, `IExportOutputResolver`, `IExportSecretResolver` | 27, 39 | `PowerSharp.Ai.Export` | `PowerSharp.Ai` | Chosen (C7, C16, resolves S8): declared in Ai (L5) so Ai never references Conversion; `ExportOperations` in `PowerSharp.Conversion` implements `IPresentationExporter`; Mcp and Agents set `ToolsetOptions.Exporter`. |
| PDF export: `PdfExport` (`SaveAsPdf`), `PdfExportOptions`, `PdfCompliance`, font, image, compression, navigation, metadata, accessibility, attachment, encryption and signature options, `PdfSigner`, `IPdfExportExtension`, `PdfExportResult` | 27 | `PowerSharp.Export.Pdf` | `PowerSharp.Export.Pdf` | Stated. |
| Export request execution: `ExportOperations` (`ExecuteAsync`, `DescribeFormats`, `Default`) | 27 | `PowerSharp.Conversion` | `PowerSharp.Conversion` | Stated by FR-PDF-480; implements `IPresentationExporter` of `PowerSharp.Ai.Export` (FR-PDF-494). |
| XPS export: `XpsExport`, `XpsExportOptions`, `XpsVariant`, font, image and thumbnail options, result and statistics | 28 | `PowerSharp.Export.Xps` | `PowerSharp.Export.Xps` | Stated. |
| SVG and EMF export: `SvgExport`, `SvgExportOptions`, profiles and modes, `SvgCallbacks`, deck options, `EmfExport`, `EmfExportOptions`, results | 29 | `PowerSharp.Export.Svg` | `PowerSharp.Export.Svg` | Stated. |
| HTML, HTML5, Markdown, XAML and GIF export, text-to-HTML (`TextHtml`), hooks, `WebResource`, `WebExportResult` | 30 | `PowerSharp.Export.Web` | `PowerSharp.Export.Web` | Stated for HTML; Markdown, XAML and GIF sketches sit under the Templating declaration in the chapter text but belong here (S10). `GifExport` uses the frame generator from `PowerSharp.Rendering.Animation`. |
| Web templating pipeline: `WebExportPipeline`, `WebTemplateSet`, `IWebTemplateEngine`, `WebModel`, `WebOutput`, `IWebOutputSink` | 30 | `PowerSharp.Export.Web.Templating` | `PowerSharp.Export.Web` | Stated. |
| PDF import: `PdfImporter`, `PdfImportOptions`, `PdfImportResult`, `ITextRecognizer`, `PdfSourceInfo`, `PdfPageInfo`, `PdfFontInfo` | 31 | `PowerSharp.Import.Pdf` | `PowerSharp.Import.Pdf` | Stated. `ImportReport` is not here (C14). |
| Import reports shared by PDF, HTML and workbook import: `ImportReport`, `ImportedUnitReport` | 31 | `PowerSharp.Formats` | core | Chosen (C14, S13): ch 31 declares them in the PDF block, but HTML import and the core workbook importer return them too. |
| HTML import: `HtmlImporter`, `HtmlImportOptions`, `HtmlSlideImportOptions`, result types | 31 | `PowerSharp.Import.Html` | `PowerSharp.Import.Html` | Stated. |
| Workbook view and Excel import: `Workbook`, `WorkbookCell`, `WorkbookImporter`, table and chart import options, `WorkbookOpenOptions`, `CsvOptions` | 31 | `PowerSharp.Spreadsheet.Import` | core | Chosen (C6): chapter proposes `PowerSharp.Spreadsheets`, open question 6. Duplicate `Worksheet` and `CellValue` names need reconciliation (S5). |
| Security: `SecuritySettings`, `EncryptionSettings`, `WriteProtection`, `DigitalSignature`, `SignatureCollection`, `ISecretProvider`, `SecretValue`, `ITimestampClient`, sensitivity labels | 32 | `PowerSharp.Security` | core | Stated. |
| VBA: `VbaProject`, `VbaModule`, `VbaReference` family, `VbaReadOptions`, `VbaWriteOptions`, `VbaRemovalPolicy` | 33 | `PowerSharp.Vba` | core | Stated. |
| Conversion and iteration: `Converter`, `ConvertOptions`, `ExportFormat`, `ExportFormats`, `ConversionResult`, `PresentationMerger`, `MergeOptions`, `PresentationCompressor`, `PresentationTraversal`, `PresentationQueries`, `PresentationText`, `SlideText`, `TextExtractionOptions` | 34 | `PowerSharp.Conversion` | `PowerSharp.Conversion` | Stated. |
| Benchmarks and performance tooling (`BenchmarkResult`, `EnvironmentInfo`, corpus generator) | 35 | — | `tools/` projects (`PowerSharp.Bench`, `PowerSharp.CorpusGen`) | No public library types (NS9). |
| Shared test utilities: `TestClock`, `TestTempDirectory`, `RecordingDiagnosticsSink`, `TestFonts`, `Snapshot`, `Corpus` | 36 | `PowerSharp.Testing` | `PowerSharp.TestUtilities` (test, never packed) | Stated. |
| Test harnesses: `XmlSemanticDiff`, `ImageComparer`, `IFuzzTarget`, `AgentScenario`, `AgentTaskSuite` | 36 | `PowerSharp.Testing.Harness` | `PowerSharp.TestUtilities` (test) | Stated. |
| Agent, AI and agent host test kits | 36, 38, 39, 41 | `PowerSharp.Agent.TestKit`, `PowerSharp.Ai.TestKit`, `PowerSharp.Agents.TestKit` | `PowerSharp.Agent.TestKit`, `PowerSharp.Ai.TestKit`, `PowerSharp.Agents.TestKit` (test) | NS3 carve-outs; `PowerSharp.Agent` is a reserved first segment (NS5). |
| Migration facade: `Presentation`, `SaveFormat` and the Aspose-shaped types of the facade | 37 | `PowerSharp.Compat.AsposeSlides` | `PowerSharp.Compat.AsposeSlides` (optional) | Stated. Its `Presentation` is a different type from `PowerSharp.Presentation`. |
| Migration analyzers and code fixes (`PSMIG`) | 37 | `PowerSharp.Migration.Analyzers` | `PowerSharp.Migration.Analyzers` (build-time) | No public runtime API. |
| Element addressing and shared agent types: `ElementRef`, `Presentation.Describe`, `Presentation.Apply`, `ApplyOptions`, `ApplyResult`, `OpError`, `Bounds` | 38 | `PowerSharp.AgentInterface` | core | Chosen (C12): chapter gives no namespace. `PowerSharp.Agent*` is reserved for the Agents assemblies, hence `AgentInterface`. |
| Representations: `DeckView`, `TemplateView`, `DescribeOptions`, `DetailLevel`, `ITokenEstimator`, `ILayoutProvider` | 38 | `PowerSharp.AgentInterface.Views` | core | Chosen. |
| Operations: `DeckOperation` hierarchy, shared value types, validators and appliers | 38 | `PowerSharp.AgentInterface.Operations` | core | Chosen. Area chapters add their operation records here (one namespace for the closed hierarchy). |
| History and operation log: `Presentation.History`, `HistoryOptions`, `OperationLogEntry`, `ReplayOptions` | 38, 40 | `PowerSharp.AgentInterface.History` | core | Chosen (EN-14). |
| Structural lint: `DeckLinter`, `LintOptions`, `LintFinding`, rule registry | 38 | `PowerSharp.AgentInterface.Lint` | core | Chosen. Layout and visual rules are in `PowerSharp.Rendering.Lint`. |
| Outline-to-deck: `DeckBuilder`, `DeckOutline`, `BuildOptions`, `BuildReport`, `OverflowPolicy` | 38 | `PowerSharp.AgentInterface.Building` | core | Chosen. |
| Chunking: `DeckChunker`, `ChunkOptions`, `DeckChunk` | 38 | `PowerSharp.AgentInterface.Chunking` | core | Chosen. |
| Vision and diffs: `RenderForVision`, `VisionRenderOptions`, `VisionImage`, `MarkMap`, `RenderContactSheet`, `RenderDiff` | 38 | `PowerSharp.Rendering.Vision` | `PowerSharp.Rendering` | Chosen; chapter marks them "PowerSharp.Rendering". |
| Layout and visual lint rules (PSL382x, brand and accessibility rules that need layout) | 38, 40 | `PowerSharp.Rendering.Lint` | `PowerSharp.Rendering` | Chosen. |
| AI tool set and sessions: `PowerSharpTools`, `ToolsetOptions` (with `Exporter`), `PresentationSession`, `IPresentationSessionProvider`, `IApprovalHandler`, `AiBudget`, `IRedactor`, `PowerSharpAiException` | 39 | `PowerSharp.Ai` | `PowerSharp.Ai` | Chosen; chapter names the assembly only. |
| Model-powered features: `PresentationAssistant` (generate, alt text, notes, translate, summarize, review, ask, embed) and option and result records, AI-disclosure marking | 39, 40 | `PowerSharp.Ai` | `PowerSharp.Ai` | Chosen. |
| Exact tokenizers | 39 | `PowerSharp.Ai.Tokenizers` | `PowerSharp.Ai.Tokenizers` | NS3 carve-out. |
| MCP server library: server host, options, sandbox, session provider wiring, MCP Apps resource | 39 | `PowerSharp.Mcp` | `PowerSharp.Mcp` | Chosen. |
| `powersharp-mcp` tool | 39 | `PowerSharp.Mcp.Tool` | `PowerSharp.Mcp.Tool` | NS3 carve-out; no public API. |
| EN-01 Deck diff and merge: `DeckDiff`, `DiffOptions`, `MergeResult`, `MergeOptions` | 40 | `PowerSharp.Diffing` | core | Chosen. Visual diff: `PowerSharp.Rendering.Vision`. |
| EN-02 Deck-as-code | 40 | `PowerSharp.DeckAsCode` | core | Chosen. |
| EN-03 Template data binding: `Bind`, `BindOptions`, `BindResult` | 40 | `PowerSharp.Binding` | core | Chosen. Not the web templating of ch 30. |
| EN-04 Markdown to deck | 40 | `PowerSharp.Import.Markdown` | `PowerSharp.Import.Markdown` | Stated by 01 §3. Markdown export is in `PowerSharp.Export.Web`. |
| EN-05 Inspector and sanitization: `InspectionReport`, `SanitizeOptions`, `SanitizeResult` | 40 | `PowerSharp.Inspection` | core | Chosen. |
| EN-06 Brand kits: `BrandKit`, `LogoRule`, `TitleRule`, `DeriveBrandKit` | 40 | `PowerSharp.Branding` | core | Chosen. Layout-dependent checks in `PowerSharp.Rendering.Lint`. |
| EN-07 Slide-size change with reflow | 40 | `PowerSharp.Rendering.Reflow` | `PowerSharp.Rendering` | Chosen. Scale modes (`SlideSizeScaling`) stay in `PowerSharp`. |
| EN-08 Localization: XLIFF, pseudo-localization, RTL mirroring | 40 | `PowerSharp.Localization` | core | Chosen. |
| EN-09 Content provenance: C2PA manifests | 40 | `PowerSharp.Provenance` | `PowerSharp.Provenance` | Stated (assembly). |
| EN-09 AI marks in a deck: `AiContentMarking`, `AiChangeSet`, `DisclosureStamper`, `DisclosureOptions`, `AiDisclosurePolicy` | 40 | `PowerSharp.Disclosure` | core | Chosen. `Provenance` is reserved for the assembly of the manifests (NS5). |
| EN-10 SARIF reports: `WriteSarif`, `SarifOptions` | 40 | `PowerSharp.Reporting` | core | Chosen. |
| EN-11 Security scanning | 40 | `PowerSharp.Security.Scanning` | core | Chosen; below the ch 32 core namespace. |
| EN-12 Accessibility remediation and report | 40 | `PowerSharp.Accessibility` | core | Chosen. Contrast and layout-dependent fixes use `PowerSharp.Rendering.Lint`. |
| EN-13 Template source generator | 40 | `PowerSharp.Generators`, `PowerSharp.Templates` | `PowerSharp.Generators` (build-time, `netstandard2.0`), core | The only public runtime API is `TemplateMismatchException` in `PowerSharp.Templates`; generated code lands in the consumer's namespace. |
| EN-15 Rehearsal estimates | 40 | `PowerSharp.Rehearsal` | core | Chosen. |
| EN-16 Agent skills, EN-17 deployment profiles | 40 | — | docs and samples | No public types. |
| EN-18 Render cache | 40 | `PowerSharp.Rendering.Caching` | `PowerSharp.Rendering` | Chosen. |
| Agent host: `AgentHost`, `AgentHostOptions`, `Principal`, `WorkspaceTemplate`, `RunRequest`, `ResumeRequest`, `AgentEvent` hierarchy, `Interaction`, `InteractionResponse`, stores (`IWorkspaceStore`, `IThreadStore`, `IArtifactStore`), `ApprovalPolicy`, `RunBudget`, `AgentUiState` | 41 | `PowerSharp.Agents` | `PowerSharp.Agents` | Stated (`// PowerSharp.Agents`). Sub-namespaces by area are the owner's choice (NS2). |
| AG-UI adapter: `MapPowerSharpAgUi` | 41 | `PowerSharp.Agents.AgUi` | `PowerSharp.Agents.AgUi` | Stated; NS3 carve-out. Protocol wire types are internal. |
| A2A adapter: `MapPowerSharpA2A` | 41 | `PowerSharp.Agents.A2A` | `PowerSharp.Agents.A2A` | Stated; NS3 carve-out. Wire types are internal. |
| Agent server application and web app | 41 | `PowerSharp.AgentServer` (internal) | `PowerSharp.AgentServer`, `apps/web` | Application; never packed; no public library API. |
| CLI | 34 | `PowerSharp.Cli` (internal) | `PowerSharp.Cli` | Tool; no public library API. |

## 3. Namespace index and collision check

Every namespace appears once, with its single owning assembly. This index is the source for the checks in section 3.2.

### 3.1 Index by assembly

| Assembly | Namespaces |
|---|---|
| `PowerSharp.Primitives` | `PowerSharp.Primitives`, `.Geometry`, `.Colors`, `.Values`, `.Unicode`, `.Diagnostics`, `.Limits`, `.Progress`, `.Resources`, `.Blobs`, `.Fonts`, `.Imaging` (all under `PowerSharp.Primitives`) |
| `PowerSharp.Graphics` | `PowerSharp.Graphics`, `.Geometry`, `.Serialization` |
| `PowerSharp.Packaging` | `PowerSharp.Packaging.Zip`, `.Opc`, `.Mce`, `.Cfb`, `.Detection`, `.Xml` |
| `PowerSharp.Text` | `PowerSharp.Text.Fonts`, `.Unicode`, `.Shaping`, `.Layout`, `.Embedding` |
| `PowerSharp.Imaging` | `PowerSharp.Imaging` |
| `PowerSharp` (core) | `PowerSharp`, `PowerSharp.Formats`, `.Formats.Pptx`, `.Formats.Ppt`, `.Formats.Odf`, `.Themes`, `.Shapes`, `.Shapes.Geometry`, `.Formatting`, `.RichText`, `.Tables`, `.Pictures`, `.Media`, `.Objects`, `.Charts`, `.Spreadsheet`, `.Spreadsheet.Import`, `.SmartArt`, `.Equations`, `.Animation`, `.Transitions`, `.Security`, `.Security.Scanning`, `.Vba`, `.AgentInterface`, `.AgentInterface.Views`, `.AgentInterface.Operations`, `.AgentInterface.History`, `.AgentInterface.Lint`, `.AgentInterface.Building`, `.AgentInterface.Chunking`, `.Diffing`, `.DeckAsCode`, `.Binding`, `.Inspection`, `.Disclosure`, `.Branding`, `.Localization`, `.Reporting`, `.Accessibility`, `.Rehearsal` |
| `PowerSharp.Rendering` | `PowerSharp.Rendering`, `.Text`, `.Charts`, `.SmartArt`, `.Equations`, `.Animation`, `.Raster`, `.Export`, `.Vision`, `.Lint`, `.Reflow`, `.Caching` |
| `PowerSharp.Rendering.Native` | `PowerSharp.Rendering.Native` |
| `PowerSharp.Export.Pdf` | `PowerSharp.Export.Pdf` |
| `PowerSharp.Export.Xps` | `PowerSharp.Export.Xps` |
| `PowerSharp.Export.Svg` | `PowerSharp.Export.Svg` |
| `PowerSharp.Export.Web` | `PowerSharp.Export.Web`, `.Templating` |
| `PowerSharp.Import.Pdf` | `PowerSharp.Import.Pdf` |
| `PowerSharp.Import.Html` | `PowerSharp.Import.Html` |
| `PowerSharp.Import.Markdown` | `PowerSharp.Import.Markdown` |
| `PowerSharp.Provenance` | `PowerSharp.Provenance` |
| `PowerSharp.Ai` | `PowerSharp.Ai`, `.Export` |
| `PowerSharp.Ai.Tokenizers` | `PowerSharp.Ai.Tokenizers` |
| `PowerSharp.Conversion` | `PowerSharp.Conversion` |
| `PowerSharp.Mcp` | `PowerSharp.Mcp` |
| `PowerSharp.Mcp.Tool` | `PowerSharp.Mcp.Tool` (no public API) |
| `PowerSharp.Cli` | `PowerSharp.Cli` (no public API) |
| `PowerSharp.Agents` | `PowerSharp.Agents` |
| `PowerSharp.Agents.AgUi` | `PowerSharp.Agents.AgUi` |
| `PowerSharp.Agents.A2A` | `PowerSharp.Agents.A2A` |
| `PowerSharp.AgentServer` | `PowerSharp.AgentServer` (no public API) |
| `PowerSharp.Generators` | `PowerSharp.Generators` (build-time, no public runtime API) |
| `PowerSharp.Migration.Analyzers` | `PowerSharp.Migration.Analyzers` (build-time) |
| `PowerSharp.Compat.AsposeSlides` | `PowerSharp.Compat.AsposeSlides` (optional) |
| `PowerSharp.Extensions.Logging` | `PowerSharp.Extensions.Logging` (optional, D-007) |
| `PowerSharp.Text.Dictionaries` | `PowerSharp.Text.Dictionaries` (optional, D-032) |
| `PowerSharp.TestUtilities` | `PowerSharp.Testing`, `PowerSharp.Testing.Harness` (test) |
| `PowerSharp.Graphics.Testing` | `PowerSharp.Graphics.Testing` (test) |
| `PowerSharp.Agent.Scenarios` | `PowerSharp.Agent.Scenarios` (test) |
| `PowerSharp.Agent.TestKit` | `PowerSharp.Agent.TestKit` (test) |
| `PowerSharp.Agent.Tests` | `PowerSharp.Agent.Tests` (test) |
| `PowerSharp.Ai.RedTeam` | `PowerSharp.Ai.RedTeam` (test) |
| `PowerSharp.Ai.TestKit` | `PowerSharp.Ai.TestKit` (test) |
| `PowerSharp.Agents.TestKit` | `PowerSharp.Agents.TestKit` (test) |

### 3.2 Collision checklist

Each line is a check a reviewer (or the layering test of T01.02.01 and a namespace-owner analyzer) can repeat mechanically from section 3.1.

1. **No namespace is defined by two assemblies.** Every row of 3.1 lists distinct namespaces; the only names that look alike are resolved in items 2 to 7.
2. **`PowerSharp.Text` (assembly) versus the document-core text model.** The core uses `PowerSharp.RichText`. No core namespace starts with `PowerSharp.Text`. The core's font data model is in `PowerSharp.RichText` as well. Checked.
3. **`PowerSharp.Imaging` (assembly) versus image sniffing in Primitives.** Sniffing types are in `PowerSharp.Primitives.Imaging`. `PowerSharp.Imaging` has one owner. Checked (C2).
4. **`PowerSharp.Rendering.*` versus `PowerSharp.Rendering.Native`.** `Rendering.Native` is the only Rendering sub-namespace owned elsewhere (NS3). `PowerSharp.Rendering.Export` (shared export pipeline, Rendering assembly) is a different prefix from `PowerSharp.Export.*` (exporter assemblies). The root `PowerSharp.Export` has no types. Checked.
5. **`PowerSharp.Graphics` versus `PowerSharp.Primitives.Geometry` and `PowerSharp.Shapes.Geometry`.** Three different prefixes, three owners; `DeterministicMath` is only in `PowerSharp.Primitives.Geometry` (C3). Checked.
6. **`PowerSharp.Spreadsheet` versus `PowerSharp.Spreadsheets`.** One namespace, `PowerSharp.Spreadsheet`, with `.Import` below it; the plural name is dropped (C6). Both in core. Checked.
7. **Prefix carve-outs.** `Ai.Tokenizers`, `Ai.TestKit`, `Agents.AgUi`, `Agents.A2A`, `Agents.TestKit`, `Mcp.Tool`, `Graphics.Testing`, `Text.Dictionaries` and `Rendering.Native` each have an assembly of that exact name, and the parent assembly has no types in them. Checked.
8. **Core versus reserved first segments (NS5).** First segments used by core namespaces: `Formats`, `Themes`, `Shapes`, `Formatting`, `RichText`, `Tables`, `Pictures`, `Media`, `Objects`, `Charts`, `Spreadsheet`, `SmartArt`, `Equations`, `Animation`, `Transitions`, `Security`, `Vba`, `AgentInterface`, `Diffing`, `DeckAsCode`, `Binding`, `Inspection`, `Disclosure`, `Branding`, `Localization`, `Reporting`, `Accessibility`, `Rehearsal`. None is reserved. `AgentInterface` differs from the reserved `Agent` and `Agents` as a whole segment. Checked.
9. **Segment versus type name (NS6).** No type in `PowerSharp` is named like a core sub-namespace (`Formats`, `Themes`, `Shapes`, `Formatting`, `Tables`, `Pictures`, `Media`, `Objects`, `Charts`, `Security` …). `Presentation`, `Slide` and the other root types have no namespace of the same name. Checked.
10. **Duplicate type names across namespaces** (the namespaces differ, but a consumer importing both would see an ambiguity): `RelativeRect` (one declaration, C4), `MathItem` (one declaration, C5), `DeterministicMath` (one declaration, C3), `Worksheet` and `CellValue` (`PowerSharp.Spreadsheet` versus `PowerSharp.Spreadsheet.Import`, open: S5), `Presentation` (`PowerSharp` versus `PowerSharp.Compat.AsposeSlides`, intended). `System.Drawing` types are not used (API12).
11. **Non-library projects (NS9).** Apps, tools, tests and analyzers expose no public namespace that library consumers can import, apart from the test kits of 3.1.
12. **Font contracts versus the font engine.** `PowerSharp.Primitives.Fonts` (options and rules, data only) and `PowerSharp.Text.Fonts` (faces, providers) have different prefixes and owners; the first never references the second (C15). Checked.
13. **`PowerSharp.Ai.Export` versus `PowerSharp.Export.*` and `PowerSharp.Rendering.Export`.** Three prefixes, three owners (Ai, the exporter assemblies, Rendering). `PowerSharp.Ai` has no reference to `PowerSharp.Conversion`; `ExportOperations` in Conversion implements the Ai interface (C16). Checked.

## 4. Choices and conflicts

Choices made where chapters disagree or are silent. S-numbers refer to section 5.

| ID | Subject | Choice | Reason |
|---|---|---|---|
| C1 | Namespaces of the model root | Presentation, slides, layouts, masters, sections, comments, properties and load options stay in `PowerSharp` (ch 07). There is no `PowerSharp.Slides` namespace. Domain areas have their own namespaces as the chapters state. | Chapter 07 declares `namespace PowerSharp;` for these types; 01 §3 lists `PowerSharp.Slides` as an example only. |
| C2 | Image sniffing types | `ImageFormat`, `ImageInfo`, `ImageColorType`, `ExifOrientation`, `ImageSniffer` are in `PowerSharp.Primitives.Imaging`. | They live in the Primitives assembly so the core can use them; declaring them as `PowerSharp.Imaging` would make two assemblies define one namespace (NS1, NS8). |
| C3 | `DeterministicMath` | Declared once, `PowerSharp.Primitives.Geometry` (ch 04). Chapters 03, 25 and 36 use that type. | Chapter 25 writes `PowerSharp.Graphics.DeterministicMath`; Graphics sits above Primitives and the ch 03/04 text already says "of [04]". |
| C4 | `RelativeRect` | One declaration, `PowerSharp.Primitives.Geometry.RelativeRect` (ch 04). Chapter 10 uses it. | Both chapters declare the same shape `(Ratio Left, Top, Right, Bottom)`. |
| C5 | `MathItem` | One declaration, `PowerSharp.Equations.MathItem`, deriving from `InlineItem` in `PowerSharp.RichText`. | Chapter 19 owns the math model; chapter 11 shows a stub of the same name. Both are in the core assembly, so the base class can live in a different core namespace. |
| C6 | Spreadsheet namespaces | `PowerSharp.Spreadsheet` for the chart workbook (ch 16) and `PowerSharp.Spreadsheet.Import` for the workbook view and Excel import (ch 31). `PowerSharp.Spreadsheets` is dropped. | One namespace family, singular, as IR-CHM-003 requires reuse by ch 31. Resolves ch 31 open question 6 as proposal. |
| C7 | Export plumbing | `IPageExporter` is in `PowerSharp.Rendering.Export` with the other shared export types (page selection, outputs, progress). The output and secret resolvers are not there: they move with the export request contract (C16). | Exporters already reference Rendering. The resolvers serve hosts and the Ai tool, not the exporters, so they sit with the contract that uses them. |
| C8 | Exception types | `PowerSharpException` and the exceptions of 01 §10 are in `PowerSharp.Primitives.Diagnostics`. | Packaging and Graphics (lower layers) throw them, and `DiagnosticAbortedException` already lives there. |
| C9 | Reader/writer contracts and layout services | `PowerSharp.Formats` holds the format-neutral contracts; each concrete format is a child (`Formats.Pptx`, `Formats.Ppt`, `Formats.Odf`). Interfaces named by an area chapter stay with that chapter's namespace. | Matches the chapter-stated format namespaces; 01 §5 and §3.2 give no namespace. |
| C10 | Graphics sub-namespaces | `PowerSharp.Graphics` for the display list, `.Geometry` for path utilities, `.Serialization` for binary and debug encodings. | Ch 03 names only the assembly; three namespaces keep the public surface browsable. |
| C11 | Font data model of the core | `PresentationFonts`, `EmbeddedFont` and `TextSettings` are in `PowerSharp.RichText`. | Fonts used by text belong with the text model; the parsing side is `PowerSharp.Text.Fonts`. |
| C12 | AI interface namespaces | Core types of ch 38 and the enhancements of ch 40 use descriptive namespaces (`PowerSharp.AgentInterface.*`, `Diffing`, `Binding`, `Inspection`, `Disclosure`, `Branding`, `Localization`, `Reporting`, `Accessibility`, `Rehearsal`, `DeckAsCode`), and rendering-side counterparts use `PowerSharp.Rendering.Vision`, `.Lint`, `.Reflow`, `.Caching`. | Chapters 38 and 40 give no namespaces. Each enhancement is one namespace so an area owner can grow it without touching a neighbour. |
| C14 | Import reports | `ImportReport` and `ImportedUnitReport` are in `PowerSharp.Formats` (core). | The report is returned by PDF, HTML and workbook import; the workbook importer is in the core, which cannot reference `PowerSharp.Import.Pdf`. |
| C13 | Test, tool and app projects | They keep their assembly name as namespace; none is public library surface (NS9). | Chapters 35, 36 and 41 already name them so. |
| C15 | Font-source contracts (resolves S7) | `FontOptions`, `FontSources`, `FontSubstitutionRule`, `FontFallbackRule` and `FontSubstitutionCondition` are in `PowerSharp.Primitives.Fonts` (assembly `PowerSharp.Primitives`). `IFontProvider`, `FontProvider`, `FontFace` and the rest of the font engine stay in `PowerSharp.Text.Fonts`; `FontProvider.Create` takes the Primitives `FontOptions`. | Option (a) of the earlier S7 text, approved with D-006. The records are plain data, so `LoadOptions.Fonts`, `SaveOptions` and `CreateOptions` in the core reference only Primitives (ch 12 IR-LYT-005, ch 07 FR-DOM-300). Option (b) would have put a provider abstraction in L0 for no benefit. |
| C16 | Export request contract (resolves S8) | `IPresentationExporter`, `ExportHostServices`, `IExportOutputResolver` and `IExportSecretResolver` are in `PowerSharp.Ai.Export` (assembly `PowerSharp.Ai`, L5). `ExportOperations` in `PowerSharp.Conversion` (L6) implements `IPresentationExporter`. `ToolsetOptions.Exporter` carries it; `PowerSharp.Mcp` and `PowerSharp.Agents`, which reference both Ai and Conversion, set it to `ExportOperations.Default`; the `export_presentation` tool is offered only when it is set. | Approved with D-006. Ai must not reference Conversion; Conversion already references everything below it, including Ai. A lower home (`PowerSharp.Rendering.Export`) would also have satisfied the layering, but the owner decided Ai exposes the interface, and the tool and its host services then live in one assembly. |

## 5. Spec text that differs from this table

Status 2026-12-11: after the owner approved this table (D-006), every location below was corrected in the chapters. S7 and S8 are resolved by C15 and C16. S5 is corrected for the namespace; the duplicate names and the undefined `Rect` are open questions of chapter 31 ("Decides: E31"). S12 is corrected in 01 §3.2 for the namespaces, and the declaration of the `LayoutServices` record is open question 4 of chapter 01 ("Decides: E01"). The "Text" column records what the chapter said before.

| ID | Where | Text | This table |
|---|---|---|---|
| S1 | 01 §3 (namespace sentence), §14 Q1 | Lists `PowerSharp.Slides` and `PowerSharp.Text` as document-core names. | `PowerSharp.Text` is owned by the Text assembly (NS5) and the core text namespace is `PowerSharp.RichText`; there is no `PowerSharp.Slides` (C1). |
| S2 | 14 §3.4 (line 232) | `namespace PowerSharp.Imaging;` for types that live in `PowerSharp.Primitives`. | `PowerSharp.Primitives.Imaging` (C2). |
| S3 | 25 §6.4 (line 376) | `PowerSharp.Graphics.DeterministicMath`. | `PowerSharp.Primitives.Geometry.DeterministicMath` (C3). |
| S4 | 10 §3 (line 128) and 11 §3.3 (line 152) | Chapter 10 declares a second `RelativeRect`; chapter 11 declares `MathItem` while chapter 19 declares it too. | One declaration each (C4, C5). |
| S5 | 31 §3.7 (line 227) | `PowerSharp.Spreadsheets` with `Workbook`, `Worksheet`, `CellValue`, which duplicate `Worksheet` and `CellValue` of ch 16. | `PowerSharp.Spreadsheet.Import` (C6). The duplicate type names still need an owner decision: rename the ch 31 view types (for example `WorkbookSheet`, `WorkbookValue`) or reuse the ch 16 types. Ch 31 also uses an undefined `Rect` in `WorkbookChartInfo` (likely `Rect2D`). |
| S6 | 31 open question 6 | Final namespace open. | Proposed here (C6); the chapter should cite this table. |
| S7 | 07 (`LoadOptions.Fonts` of type `FontOptions`) with 12 §3.3 and 01 §3 | `FontOptions`, `IFontProvider` and `FontSources` are declared in `PowerSharp.Text.Fonts` (assembly `PowerSharp.Text`), but `LoadOptions`, `SaveOptions` and `CreateOptions` in the core would have to reference them, and the core references only Primitives and Packaging. | **Resolved (C15).** Layering conflict settled by option (a): the font-source contracts that carry no parsing (`FontOptions`, `FontSources`, the substitution and fallback rules) move into `PowerSharp.Primitives` as `PowerSharp.Primitives.Fonts`; `IFontProvider` stays in Text. Chapter 07 `LoadOptions.Fonts` and ch 12 §3.3 are updated; 01 §3 lists the contracts in Primitives. The check for other core members typed with a Text or Imaging type found none; one reverse case (`FontSubstitutionInfo` in Text carrying a core `ElementRef`) is open question 13 of chapter 12. |
| S8 | 39 §4 and 27 §12 (line 1165) with 01 §3 | The `PowerSharp.Ai` tool `export_presentation` calls `ExportOperations.ExecuteAsync`, which lives in `PowerSharp.Conversion` (L6), but `PowerSharp.Ai` (L5) lists no reference to Conversion and may not reference a higher layer. | **Resolved (C16).** `ExportOperations` stays in Conversion and implements `IPresentationExporter`, declared with its host services and resolvers in `PowerSharp.Ai.Export`. Mcp and Agents wire it into `ToolsetOptions.Exporter`. Chapters 27 (§12.7, FR-PDF-494), 39 (§4.1, FR-AIS-211, FR-AIS-213), 41 and 01 §3 are updated. |
| S9 | 21 (`IThumbnailService` in `PowerSharp.Formats.Pptx`) with IR-PPTX-005 and 01 §3.2 | The interface is a member of the format-neutral `LayoutServices` record, yet declared in the PPTX namespace. | Kept where the chapter put it (same assembly). Reconsider `PowerSharp.Formats` if ODP or PPT saves also need thumbnails. |
| S10 | 30 §3.7 and §3.8 | The Markdown, XAML and GIF sketches follow `namespace PowerSharp.Export.Web.Templating;` in the text, while §1 says everything is in `PowerSharp.Export.Web` unless noted. | `PowerSharp.Export.Web` for those types; `Templating` for the pipeline types only. |
| S11 | 16 §3.19 (line 1070) | The code block declares `namespace PowerSharp.Spreadsheet;` before `ChartSummary`, `ChartRecommender` and related records, which use chart types, while IR-CHM-003 says Spreadsheet must not depend on Charts. | These types are in `PowerSharp.Charts`; `ChartWorkbookException` and its siblings are in `PowerSharp.Spreadsheet`. |
| S13 | 31 §3 (lines 141-143) | `ImportReport` is declared in the `PowerSharp.Import.Pdf` block but returned by HTML import and by the core `WorkbookImporter.Refresh`. | `PowerSharp.Formats` in core (C14). |
| S12 | 01 §3.2 | Names the save-time service interfaces but no chapter declares `LayoutServices`, `ITextFitService`, `IFontEmbeddingService`, `IMathSnapshotService` or `IChartSnapshotService`. | Placed in `PowerSharp.Formats` (C9); the chapters that own the behaviour (12, 19, 17) should declare them. |

## 6. Chapters without public library types

Chapters 02 (build, packaging), 35 (performance; benchmark and corpus tools only) and 36 (testing; test projects only) define no public library types in an application-visible namespace. Chapter 36's `PowerSharp.Testing*`, `PowerSharp.Graphics.Testing`, `PowerSharp.Agent.TestKit`, `PowerSharp.Ai.TestKit` and `PowerSharp.Agents.TestKit` are test assemblies that are never packed. Chapter 37's `PowerSharp.Migration.Analyzers` and chapter 40's `PowerSharp.Generators` are build-time only.

## 7. Review

The owner approved this table on 2026-12-11 and ruled on the two layering conflicts (S7: font-source contracts to Primitives; S8: export interface in Ai, implemented by Conversion). The sign-off is recorded in `docs/decisions.md` (D-006). Open items that remain are the owner-of-record questions listed in the status note of section 5.
