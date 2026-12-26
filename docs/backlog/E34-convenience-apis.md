# E34 — Convenience APIs and utilities

- Status: todo
- Milestones: M6, M7
- Priority: P1
- Spec: [34-convenience-apis.md](../spec/34-convenience-apis.md)
- Depends on: E07, E21, E25, E27, E38
- Goal: One-call conversion, merging, compression, iteration, query and text-extraction helpers and the `powersharp` CLI exist on top of the library and the operations engine, so common jobs take one line of code or one command.

## Scope

`ExportFormat` dispatch, `Converter`, `PresentationMerger`, `PresentationCompressor`, traversal and query helpers, `PresentationText`, the CLI with its commands and entry points to chapter 40 features, the compression operations and size lint rules, and their tests, benchmarks, docs and distribution. Exporters, importers, the importer behind merging, text replacement, alignment and font subsetting belong to their own epics.

## Exit criteria

1. The conversion matrix test passes for every input and output format (TR-LOW-002).
2. Merge, compression and text-extraction tests pass, including prefix stability (TR-LOW-003..006).
3. Every CLI command passes its integration and security tests (TR-LOW-007, TR-LOW-008).
4. NFR-LOW-001..006 meet their budgets.

## Stories

### S34.01 — Format enumeration and dispatch

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S21.02, S27.01, S25.07
- Spec: FR-LOW-001..007, IR-LOW-001, IR-LOW-004
- Story: As an application developer, I want one enum and one dispatch point for every format, so that I can convert between any formats without knowing which package implements them.
- Acceptance criteria:
  1. Every format has an extension mapping, kind and package name.
  2. Dispatch reaches the right reader, writer or exporter, or fails with the documented exception.

#### T34.01.01 — ExportFormat and ExportFormats

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-LOW-001, FR-LOW-003, FR-LOW-007
- Files: src/PowerSharp.Conversion/ExportFormat.cs, src/PowerSharp.Conversion/ExportFormats.cs
- Done when: The enum, `GetKind`, `GetDefaultExtension` and `GetPackageName` exist for every format of chapter 34 §3.2.
- Tests: tests/PowerSharp.Conversion.Tests/ExportFormatsTests.cs covers every member.

#### T34.01.02 — Extension and source-format mapping

- Status: done
- Estimate: XS
- Depends on: T34.01.01, T01.09.01
- Spec: FR-LOW-002, FR-LOW-004
- Files: src/PowerSharp.Conversion/ExportFormats.cs
- Done when: `FromExtension`, `TryFromExtension` and `ToExportFormat(DocumentFormat)` follow chapter 34 §6.1 and FR-LOW-004.
- Tests: tests/PowerSharp.Conversion.Tests/ExtensionMappingTests.cs covers every extension in mixed case and unknown extensions.

#### T34.01.03 — Dispatch for document formats, PDF and raster

- Status: done
- Estimate: M
- Depends on: T34.01.02, S21.02, S27.01, S25.07
- Spec: FR-LOW-005, FR-LOW-006, IR-LOW-004
- Files: src/PowerSharp.Conversion/FormatDispatch.cs
- Done when: One static switch routes PPTX-family, PDF and raster formats to their writers and exporters with their own option records; SWF throws `FeatureNotSupportedException`; formats whose epics have not landed throw `FeatureNotSupportedException` naming the package.
- Tests: tests/PowerSharp.Conversion.Tests/FormatDispatchTests.cs converts a small deck to each routed format.

#### T34.01.04 — Dispatch for the remaining formats

- Status: done
- Estimate: S
- Depends on: T34.01.03, S22.19, S23.16, S28.02, S29.02, S29.13, S30.02, S30.17, S30.18, S30.23, S30.24
- Spec: FR-LOW-005
- Files: src/PowerSharp.Conversion/FormatDispatch.cs
- Done when: PPT, ODP, XPS, SVG, EMF, HTML, HTML5, Markdown, XAML and GIF formats are routed.
- Tests: tests/PowerSharp.Conversion.Tests/FormatDispatchTests.cs extended to every format.

### S34.02 — One-call conversion

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S34.01
- Spec: FR-LOW-020..033
- Story: As a server developer, I want to convert files, streams and loaded decks in one call with slide selection and safe output naming, so that conversion jobs are short and robust.
- Acceptance criteria:
  1. Path, stream and presentation overloads give identical bytes.
  2. Per-slide outputs are named, written atomically and never overwrite files unexpectedly.
  3. Batch conversion continues after failures and reports per input.

#### T34.02.01 — ConvertOptions and SlideSelection

- Status: done
- Estimate: S
- Depends on: T34.01.01
- Spec: FR-LOW-022, FR-LOW-026
- Files: src/PowerSharp.Conversion/ConvertOptions.cs, src/PowerSharp.Conversion/SlideSelection.cs
- Done when: Options validate, `SlideSelection.Parse` accepts lists and open ranges, out-of-range numbers fail, and options for other formats report PS3401.
- Tests: tests/PowerSharp.Conversion.Tests/SlideSelectionTests.cs and ConvertOptionsTests.cs.

#### T34.02.02 — Document and fixed-layout conversion

- Status: done
- Estimate: M
- Depends on: T34.02.01, T34.01.03
- Spec: FR-LOW-020, FR-LOW-021, FR-LOW-023, FR-LOW-027, FR-LOW-030, FR-LOW-031
- Files: src/PowerSharp.Conversion/Converter.cs, src/PowerSharp.Conversion/ConversionResult.cs
- Done when: Conversion follows chapter 34 §6.2 for document and fixed-layout formats with hidden-slide rules, passwords and verbatim same-format saves.
- Tests: tests/PowerSharp.Conversion.Tests/ConverterTests.cs compares overload outputs byte for byte and checks hidden-slide handling.

#### T34.02.03 — Per-slide outputs and naming

- Status: done
- Estimate: M
- Depends on: T34.02.02
- Spec: FR-LOW-024, FR-LOW-025, FR-LOW-033
- Files: src/PowerSharp.Conversion/OutputNaming.cs, src/PowerSharp.Conversion/AtomicOutputSet.cs
- Done when: Name patterns and `OutputNamer` produce sanitized names, existing outputs fail early without `Overwrite`, and all files appear only when every slide succeeds.
- Tests: tests/PowerSharp.Conversion.Tests/OutputNamingTests.cs covers every token, numeric formats, traversal attempts and a failure on the last slide.

#### T34.02.04 — Parallel per-slide rendering

- Status: done
- Estimate: S
- Depends on: T34.02.03
- Spec: FR-LOW-028
- Files: src/PowerSharp.Conversion/Converter.cs
- Done when: Raster per-slide outputs render in parallel up to `MaxDegreeOfParallelism` with byte-identical results, falling back to sequential on browser-wasm.
- Tests: tests/PowerSharp.Conversion.Tests/ConverterTests.cs hashes outputs of sequential and parallel runs.

#### T34.02.05 — Async, cancellation and progress

- Status: done
- Estimate: S
- Depends on: T34.02.02
- Spec: FR-LOW-029
- Files: src/PowerSharp.Conversion/Converter.Async.cs
- Done when: Async overloads honour cancellation (leaving no outputs) and report progress per page.
- Tests: tests/PowerSharp.Conversion.Tests/ConverterTests.cs cancels mid-conversion.

#### T34.02.06 — Batch conversion

- Status: done
- Estimate: M
- Depends on: T34.02.03
- Spec: FR-LOW-032
- Files: src/PowerSharp.Conversion/BatchConverter.cs
- Done when: `ConvertBatch` processes inputs with bounded parallelism, continues after failures with PS3405, and returns per-input results with error codes.
- Tests: tests/PowerSharp.Conversion.Tests/BatchConverterTests.cs mixes valid, corrupt and encrypted inputs.

### S34.03 — Merging presentations

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S34.02, S07.14, S07.13
- Spec: FR-LOW-040..047
- Story: As a deck assembler, I want to merge several decks with a clear formatting policy, so that combined decks look right and open without repair.
- Acceptance criteria:
  1. The three formatting modes, slide-size scaling and sections behave as specified.
  2. Merges are deterministic and never modify their inputs.

#### T34.03.01 — Sources and options

- Status: done
- Estimate: S
- Depends on: T34.02.01
- Spec: FR-LOW-040
- Files: src/PowerSharp.Conversion/Merging/MergeSource.cs, src/PowerSharp.Conversion/Merging/MergeOptions.cs
- Done when: Sources accept paths, streams or presentations with password, selection and section name; options validate.
- Tests: tests/PowerSharp.Conversion.Tests/Merging/MergeOptionsTests.cs.

#### T34.03.02 — Base selection and import

- Status: done
- Estimate: M
- Depends on: T34.03.01, S07.14
- Spec: FR-LOW-041, FR-LOW-044
- Files: src/PowerSharp.Conversion/Merging/PresentationMerger.cs
- Done when: The base is chosen and further sources imported with the chapter 07 importer per formatting mode, honouring notes and comments options, without modifying input presentations.
- Tests: tests/PowerSharp.Conversion.Tests/Merging/MergerImportTests.cs asserts master counts per mode and input immutability.

#### T34.03.03 — Slide-size scaling

- Status: done
- Estimate: M
- Depends on: T34.03.02, S07.13
- Spec: FR-LOW-042
- Files: src/PowerSharp.Conversion/Merging/MergeScaler.cs
- Done when: Imported slides and copied masters and layouts are scaled per chapter 34 §6.3 step 3 with PS3404.
- Tests: tests/PowerSharp.Conversion.Tests/Merging/MergeScalerTests.cs merges 4:3 into 16:9 in both scaling modes.

#### T34.03.04 — Sections

- Status: done
- Estimate: S
- Depends on: T34.03.02
- Spec: FR-LOW-043
- Files: src/PowerSharp.Conversion/Merging/PresentationMerger.cs
- Done when: Sections are created per source or recreated from source sections.
- Tests: tests/PowerSharp.Conversion.Tests/Merging/MergeSectionTests.cs.

#### T34.03.05 — Output and result

- Status: done
- Estimate: S
- Depends on: T34.03.04
- Spec: FR-LOW-045..047
- Files: src/PowerSharp.Conversion/Merging/MergeResult.cs, src/PowerSharp.Conversion/Merging/PresentationMerger.cs
- Done when: Results are written in any `ExportFormat` through `Converter`, are byte-identical across runs, and `MergeResult` reports per-source counts.
- Tests: tests/PowerSharp.Conversion.Tests/Merging/MergeOutputTests.cs merges to PPTX and PDF twice and compares bytes.

### S34.04 — Compressing presentations

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S34.01, S07.10, S14.02, S14.03, S12.06
- Spec: FR-LOW-060..069
- Story: As a user sharing decks, I want one call that shrinks a deck without visible change, so that files are easy to send and store.
- Acceptance criteria:
  1. Each compression step runs per options and reports bytes saved.
  2. Rendering after compression stays within SSIM 0.98.

#### T34.04.01 — Orchestration and report

- Status: done
- Estimate: S
- Depends on: T34.01.01
- Spec: FR-LOW-060, FR-LOW-068, FR-LOW-069
- Files: src/PowerSharp.Conversion/Compression/PresentationCompressor.cs, src/PowerSharp.Conversion/Compression/CompressionReport.cs
- Done when: Steps run in the specified order per options and the report gives per-category bytes and counts; repeated runs are deterministic.
- Tests: tests/PowerSharp.Conversion.Tests/Compression/CompressorOrchestrationTests.cs with fake steps.

#### T34.04.02 — Unused masters, layouts and media

- Status: done
- Estimate: S
- Depends on: T34.04.01, S07.10
- Spec: FR-LOW-061, FR-LOW-067
- Files: src/PowerSharp.Conversion/Compression/StructureCleanup.cs
- Done when: Unused masters and layouts are removed through chapter 07 and unreferenced media, OLE and image blobs are dropped.
- Tests: tests/PowerSharp.Conversion.Tests/Compression/StructureCleanupTests.cs.

#### T34.04.03 — Image use analysis

- Status: done
- Estimate: M
- Depends on: T34.04.01, S09.06
- Spec: FR-LOW-062
- Files: src/PowerSharp.Conversion/Compression/ImageUseAnalyzer.cs
- Done when: Every use of each raster blob is found and its needed pixel size computed per chapter 34 §6.4 steps 1–2.
- Tests: tests/PowerSharp.Conversion.Tests/Compression/ImageUseAnalyzerTests.cs covers cropped, scaled, tiled and multiply used images.

#### T34.04.04 — Downsampling and re-encoding

- Status: done
- Estimate: M
- Depends on: T34.04.03, S14.02, S14.03
- Spec: FR-LOW-062, FR-LOW-064, FR-LOW-065
- Files: src/PowerSharp.Conversion/Compression/ImageRecompressor.cs
- Done when: Images are resampled and re-encoded per steps 3 and 5, skipping vector, animated, fallback and not-smaller cases with PS3402.
- Tests: tests/PowerSharp.Conversion.Tests/Compression/ImageRecompressorTests.cs checks dimensions, codecs and skip reasons.

#### T34.04.05 — Deleting cropped areas

- Status: done
- Estimate: S
- Depends on: T34.04.04
- Spec: FR-LOW-063
- Files: src/PowerSharp.Conversion/Compression/CropApplier.cs
- Done when: Images with only cropped uses are cropped to the union of visible regions and crop rectangles rewritten so rendering is unchanged.
- Tests: tests/PowerSharp.Conversion.Tests/Compression/CropApplierTests.cs compares effective visible regions before and after.

#### T34.04.06 — Font subsetting

- Status: done
- Estimate: S
- Depends on: T34.04.01, S12.06
- Spec: FR-LOW-066
- Files: src/PowerSharp.Conversion/Compression/FontSubsetStep.cs
- Done when: Embedded fonts are subset through chapter 12, keeping fonts that forbid subsetting with PS3403.
- Tests: tests/PowerSharp.Conversion.Tests/Compression/FontSubsetStepTests.cs.

### S34.05 — Iteration helpers

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S07.01, S09.01, S11.01
- Spec: FR-LOW-080..084
- Story: As a content-processing developer, I want simple enumerations over slides, shapes, paragraphs and runs, so that bulk edits and audits are short loops.
- Acceptance criteria:
  1. Order and options follow FR-LOW-080 and FR-LOW-081.
  2. Callers may mutate during enumeration without exceptions.

#### T34.05.01 — Enumerations

- Status: done
- Estimate: M
- Depends on: S09.01, S11.01
- Spec: FR-LOW-080, FR-LOW-081, FR-LOW-084
- Files: src/PowerSharp.Conversion/Traversal/PresentationTraversal.cs, src/PowerSharp.Conversion/Traversal/TraversalItems.cs
- Done when: Slides, masters, layouts, shapes, paragraphs and runs enumerate in the specified order with item records carrying owners.
- Tests: tests/PowerSharp.Conversion.Tests/Traversal/TraversalOrderTests.cs uses a deck with groups, notes, layouts and masters.

#### T34.05.02 — Snapshot semantics

- Status: done
- Estimate: S
- Depends on: T34.05.01
- Spec: FR-LOW-082
- Files: src/PowerSharp.Conversion/Traversal/PresentationTraversal.cs
- Done when: Collections are snapshotted when reached, removed elements are skipped, and caller mutations never throw.
- Tests: tests/PowerSharp.Conversion.Tests/Traversal/TraversalMutationTests.cs deletes and inserts during enumeration.

#### T34.05.03 — ForEach methods

- Status: done
- Estimate: S
- Depends on: T34.05.01
- Spec: FR-LOW-083
- Files: src/PowerSharp.Conversion/Traversal/PresentationTraversal.ForEach.cs
- Done when: `ForEachSlide`, `ForEachMaster`, `ForEachLayout`, `ForEachShape`, `ForEachParagraph` and `ForEachRun` pass elements with container indexes.
- Tests: tests/PowerSharp.Conversion.Tests/Traversal/ForEachTests.cs.

### S34.06 — Query helpers

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S34.05, S07.02
- Spec: FR-LOW-100..107
- Story: As an application developer, I want ready-made queries for shapes, placeholders and text, so that common lookups and replacements need no custom traversal.
- Acceptance criteria:
  1. Queries return results in traversal order with the documented matching rules.
  2. Presentation-wide replacement covers masters and layouts on request.

#### T34.06.01 — Shapes by alternative text and placeholders

- Status: done
- Estimate: S
- Depends on: T34.05.01
- Spec: FR-LOW-100, FR-LOW-101
- Files: src/PowerSharp.Conversion/Queries/PresentationQueries.cs
- Done when: `FindShapeByAltText` (page and presentation) and `FindPlaceholders` work in traversal order with ordinal matching.
- Tests: tests/PowerSharp.Conversion.Tests/Queries/ShapeQueryTests.cs.

#### T34.06.02 — Text bodies

- Status: done
- Estimate: S
- Depends on: T34.05.01
- Spec: FR-LOW-102..104
- Files: src/PowerSharp.Conversion/Queries/TextBodyQueries.cs
- Done when: `GetTextBodies` (page and presentation with masters) and `FindTextBodies` honour `TextBodyQuery` and placeholder-prompt options.
- Tests: tests/PowerSharp.Conversion.Tests/Queries/TextBodyQueryTests.cs.

#### T34.06.03 — Replace everywhere

- Status: done
- Estimate: S
- Depends on: T34.06.02, S11.15
- Spec: FR-LOW-105
- Files: src/PowerSharp.Conversion/Queries/ReplaceEverywhere.cs
- Done when: Replacement calls chapter 11's replace on slides and optionally layouts and masters, applies an optional run format and returns counts.
- Tests: tests/PowerSharp.Conversion.Tests/Queries/ReplaceEverywhereTests.cs.

#### T34.06.04 — Alignment delegation

- Status: done
- Estimate: XS
- Depends on: S09.12
- Spec: FR-LOW-106
- Files: src/PowerSharp.Conversion/Queries/AlignmentShortcuts.cs
- Done when: Alignment shortcuts forward to the chapter 09 alignment API without logic of their own.
- Tests: tests/PowerSharp.Conversion.Tests/Queries/AlignmentShortcutTests.cs compares with direct calls.

#### T34.06.05 — Path conversions

- Status: done
- Estimate: S
- Depends on: S09.04, S03.03
- Spec: FR-LOW-107
- Files: src/PowerSharp.Conversion/Queries/ShapePathConversions.cs
- Done when: Custom geometry paths convert to and from `PathGeometry` within a frame, preserving segment kinds and closing.
- Tests: tests/PowerSharp.Conversion.Tests/Queries/ShapePathConversionTests.cs round-trips arcs, curves and multiple figures.

### S34.07 — Text extraction

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S34.05, T21.13.02
- Spec: FR-LOW-120..131
- Story: As a search and AI developer, I want all slide text in a predictable order and stable form, so that indexing and prompting are reliable and cache-friendly.
- Acceptance criteria:
  1. Document-order and reading-order outputs match golden files, including right-to-left decks.
  2. The fast path matches the model path, and prompt text is prefix-stable.

#### T34.07.01 — Document-order extraction

- Status: done
- Estimate: M
- Depends on: T34.05.01
- Spec: FR-LOW-120..122
- Files: src/PowerSharp.Conversion/Text/PresentationText.cs, src/PowerSharp.Conversion/Text/SlideText.cs, src/PowerSharp.Conversion/Text/DocumentOrderExtractor.cs
- Done when: Slide text follows chapter 34 §6.5 rules 1–2 and 5, and `SlideText` records are filled per slide.
- Tests: tests/PowerSharp.Conversion.Tests/Text/DocumentOrderTests.cs with golden outputs.

#### T34.07.02 — Reading-order extraction

- Status: done
- Estimate: M
- Depends on: T34.07.01, S09.06
- Spec: FR-LOW-123
- Files: src/PowerSharp.Conversion/Text/ReadingOrderExtractor.cs
- Done when: Items sort per chapter 34 §6.6 with title first and right-to-left mirroring.
- Tests: tests/PowerSharp.Conversion.Tests/Text/ReadingOrderTests.cs covers columns, rotated shapes, groups and RTL decks.

#### T34.07.03 — Master, layout, notes and comment text

- Status: done
- Estimate: S
- Depends on: T34.07.01, S07.04
- Spec: FR-LOW-124, FR-LOW-125
- Files: src/PowerSharp.Conversion/Text/AuxiliaryTextExtractor.cs
- Done when: Master and layout text includes only drawn non-placeholder shapes, notes text is the body text, and comments are formatted with indented replies.
- Tests: tests/PowerSharp.Conversion.Tests/Text/AuxiliaryTextTests.cs.

#### T34.07.04 — Tables, SmartArt, charts and alternative text

- Status: done
- Estimate: S
- Depends on: T34.07.01, S13.01, S18.01, S16.01
- Spec: FR-LOW-126
- Files: src/PowerSharp.Conversion/Text/StructuredContentText.cs
- Done when: Table, SmartArt, chart and alternative-text options follow chapter 34 §6.5 rules 3–4.
- Tests: tests/PowerSharp.Conversion.Tests/Text/StructuredContentTextTests.cs.

#### T34.07.05 — Output forms and normalization

- Status: done
- Estimate: S
- Depends on: T34.07.03
- Spec: FR-LOW-128, FR-LOW-129
- Files: src/PowerSharp.Conversion/Text/TextFormatters.cs
- Done when: Plain text, Markdown and JSON follow chapter 34 §6.7 with LF line endings, trailing-space removal and optional NFC.
- Tests: tests/PowerSharp.Conversion.Tests/Text/TextFormatterTests.cs validates JSON against the schema.

#### T34.07.06 — Fast path

- Status: done
- Estimate: S
- Depends on: T34.07.05, T21.13.05
- Spec: FR-LOW-127
- Files: src/PowerSharp.Conversion/Text/FastTextExtractor.cs
- Done when: PPTX inputs use chapter 21's scanner when options allow, and otherwise fall back with PS3406.
- Tests: tests/PowerSharp.Conversion.Tests/Text/FastPathParityTests.cs compares fast and model paths on the text corpus.

#### T34.07.07 — Prefix-stable prompt text and hashes

- Status: done
- Estimate: S
- Depends on: T34.07.05
- Spec: FR-LOW-130, FR-LOW-131
- Files: src/PowerSharp.Conversion/Text/PromptTextWriter.cs
- Done when: `ToPromptText` follows chapter 34 §6.8 with chapter 38 delimiters and `ContentHash` is SHA-256 of each slide block.
- Tests: tests/PowerSharp.Conversion.Tests/Text/PrefixStabilityTests.cs edits random slides and checks unchanged prefixes (TR-LOW-006).

### S34.08 — CLI foundation

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S34.02
- Spec: FR-LOW-140..144, FR-LOW-154..158
- Story: As a command-line user, I want consistent options, exit codes, JSON output and safe handling of passwords and outputs, so that the tool is predictable in scripts.
- Acceptance criteria:
  1. Global options, exit codes and JSON output behave the same for every command.
  2. Passwords are never taken from arguments and never printed.

#### T34.08.01 — Tool project and parser

- Status: done
- Estimate: M
- Depends on: T01.01.01
- Spec: FR-LOW-140, FR-LOW-158
- Files: src/PowerSharp.Cli/PowerSharp.Cli.csproj, src/PowerSharp.Cli/Program.cs, src/PowerSharp.Cli/Parsing/CommandLineParser.cs
- Done when: The tool packs as `powersharp`, parses POSIX-style options per chapter 34 §6.9 (parser choice per open question 1) and loads `--options` files validated against schemas.
- Tests: tests/PowerSharp.Cli.Tests/ParserTests.cs covers long and short forms, `--`, unknown options and precedence.

#### T34.08.02 — Global options and limits

- Status: done
- Estimate: S
- Depends on: T34.08.01
- Spec: FR-LOW-141
- Files: src/PowerSharp.Cli/GlobalOptions.cs
- Done when: Every global option maps to library options (fonts, renderer, diagnostics, memory and time limits).
- Tests: tests/PowerSharp.Cli.Tests/GlobalOptionsTests.cs.

#### T34.08.03 — Exit codes and error mapping

- Status: done
- Estimate: S
- Depends on: T34.08.01
- Spec: FR-LOW-142
- Files: src/PowerSharp.Cli/ExitCodes.cs, src/PowerSharp.Cli/ErrorMapper.cs
- Done when: Exceptions and results map to the codes of chapter 34 §6.10.
- Tests: tests/PowerSharp.Cli.Tests/ExitCodeTests.cs triggers each code.

#### T34.08.04 — Output formatting

- Status: done
- Estimate: S
- Depends on: T34.08.01
- Spec: FR-LOW-143, FR-LOW-155
- Files: src/PowerSharp.Cli/Output/ConsoleOutput.cs
- Done when: `--json` writes schema-valid JSON to standard output and diagnostics to standard error; text output is deterministic across platforms.
- Tests: tests/PowerSharp.Cli.Tests/OutputTests.cs compares golden outputs on Windows and Linux.

#### T34.08.05 — Passwords and output safety

- Status: done
- Estimate: S
- Depends on: T34.08.02
- Spec: FR-LOW-144, FR-LOW-154
- Files: src/PowerSharp.Cli/Security/PasswordSource.cs, src/PowerSharp.Cli/Security/OutputGuard.cs
- Done when: Passwords come only from `--password-env` or `--password-stdin` and are redacted in all output; output paths are confined and overwrite-protected.
- Tests: tests/PowerSharp.Cli.Tests/SecurityTests.cs covers redaction, traversal attempts and overwrite refusal.

#### T34.08.06 — Cancellation and shared engine

- Status: done
- Estimate: S
- Depends on: T34.08.03
- Spec: FR-LOW-156, FR-LOW-157
- Files: src/PowerSharp.Cli/CancellationHandler.cs
- Done when: Ctrl+C cancels the token, partial outputs are removed and the exit code is 130; commands call library APIs only.
- Tests: tests/PowerSharp.Cli.Tests/CancellationTests.cs sends a cancel signal during conversion.

### S34.09 — CLI commands: convert, inspect, render, validate

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S34.08, S25.07, S38.05
- Spec: FR-LOW-145..148
- Story: As an operator, I want to convert, inspect, render and validate decks from the shell, so that I can automate pipelines without code.
- Acceptance criteria:
  1. Each command supports its documented options and JSON output.
  2. `inspect --hidden-data` calls the chapter 40 document inspector.

#### T34.09.01 — convert

- Status: done
- Estimate: M
- Depends on: T34.08.04, T34.02.06
- Spec: FR-LOW-145
- Files: src/PowerSharp.Cli/Commands/ConvertCommand.cs
- Done when: Files and directories (optionally recursive) convert with every option of FR-LOW-145 through `Converter` and `ConvertBatch`.
- Tests: tests/PowerSharp.Cli.Tests/Commands/ConvertCommandTests.cs.

#### T34.09.02 — inspect

- Status: done
- Estimate: S
- Depends on: T34.08.04, T34.07.05, T40.12.07
- Spec: FR-LOW-146
- Files: src/PowerSharp.Cli/Commands/InspectCommand.cs
- Done when: `inspect` prints `PresentationInfo`, `--parts`, `--properties`, `--text` and `--hidden-data` (chapter 40 inspector).
- Tests: tests/PowerSharp.Cli.Tests/Commands/InspectCommandTests.cs.

#### T34.09.03 — render

- Status: done
- Estimate: M
- Depends on: T34.08.04, S25.07, S38.05
- Spec: FR-LOW-147
- Files: src/PowerSharp.Cli/Commands/RenderCommand.cs
- Done when: Slides render to raster or SVG with size options, and `--vision`, `--marks` and `--contact-sheet` produce chapter 38 outputs with mark maps as JSON.
- Tests: tests/PowerSharp.Cli.Tests/Commands/RenderCommandTests.cs checks image sizes and mark-map files.

#### T34.09.04 — validate

- Status: done
- Estimate: M
- Depends on: T34.08.04, S36.05
- Spec: FR-LOW-148
- Files: src/PowerSharp.Cli/Commands/ValidateCommand.cs
- Done when: Validation reports load repairs as findings that the output-format table can render (chapter 40 adds SARIF through it), and applies the severity threshold to the exit code.
- Tests: tests/PowerSharp.Cli.Tests/Commands/ValidateCommandTests.cs uses repair fixtures and checks JSON findings and exit codes.

#### T34.09.05 — validate --schema

- Status: todo
- Estimate: M
- Depends on: T34.09.04
- Spec: FR-LOW-148
- Files: src/PowerSharp.Cli/Commands/ValidateCommand.cs
- Done when: D-087 is decided, and `validate --schema` checks the parts against the schemas that the tool may ship and reports what it finds like the other findings; until then the option ends with exit code 5 and says why.
- Tests: tests/PowerSharp.Cli.Tests/Commands/ValidateCommandTests.cs with a damaged part.

### S34.10 — CLI commands: describe, apply, lint, merge, compress and chapter 40 hooks

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S34.08, T38.02.05, T38.02.08, S38.03, S38.04
- Spec: FR-LOW-149..153
- Story: As an agent developer working from the shell, I want describe, apply and lint commands that match the agent tools, and a CLI that chapter 40 can extend with diff and SARIF, so that I can script and debug agent workflows.
- Acceptance criteria:
  1. `describe`, `apply` and `lint` match the chapter 39 tools' results for the same inputs.
  2. Chapter 40 can add the `diff` command and the SARIF output format through the command and output-format tables without changing the parser.

#### T34.10.01 — describe

- Status: done
- Estimate: S
- Depends on: T38.02.05, T38.02.08, T38.07.05
- Spec: FR-LOW-149
- Files: src/PowerSharp.Cli/Commands/DescribeCommand.cs
- Done when: `DeckView` and `TemplateView` print in JSON or prompt form with detail, scope and token budget options.
- Tests: tests/PowerSharp.Cli.Tests/Commands/DescribeCommandTests.cs compares with library output.

#### T34.10.02 — apply

- Status: done
- Estimate: S
- Depends on: S38.03
- Spec: FR-LOW-150
- Files: src/PowerSharp.Cli/Commands/ApplyCommand.cs
- Done when: Batches read from a file or standard input apply with dry-run, version guard, non-atomic and no-lint options, printing `ApplyResult`; rejected batches exit with code 1.
- Tests: tests/PowerSharp.Cli.Tests/Commands/ApplyCommandTests.cs.

#### T34.10.03 — lint

- Status: done
- Estimate: S
- Depends on: S38.04
- Spec: FR-LOW-151
- Files: src/PowerSharp.Cli/Commands/LintCommand.cs
- Done when: Lint runs with rule selection, severity threshold and config files, `--fix` applies suggested operations to an output file, and findings go through the output-format table (chapter 40's CLI SARIF task adds `--sarif` there).
- Tests: tests/PowerSharp.Cli.Tests/Commands/LintCommandTests.cs.

#### T34.10.04 — Command and output-format tables for chapter 40

- Status: done
- Estimate: S
- Depends on: T34.08.01, T34.08.04
- Spec: FR-LOW-152, FR-LOW-148, FR-LOW-151
- Files: src/PowerSharp.Cli/Commands/CommandTable.cs, src/PowerSharp.Cli/Output/OutputFormatTable.cs
- Done when: Commands and finding output formats are static tables, so chapter 40 adds the `diff` command (its CLI diff task) and the SARIF format for `validate` and `lint` (its CLI SARIF task) by adding entries, without changing the parser or other commands.
- Tests: tests/PowerSharp.Cli.Tests/Commands/CommandTableTests.cs registers a fake command and a fake output format and runs them.

#### T34.10.05 — merge and compress

- Status: done
- Estimate: S
- Depends on: T34.03.05, T34.04.06
- Spec: FR-LOW-153
- Files: src/PowerSharp.Cli/Commands/MergeCommand.cs, src/PowerSharp.Cli/Commands/CompressCommand.cs
- Done when: Both commands expose the library options and print reports.
- Tests: tests/PowerSharp.Cli.Tests/Commands/MergeCompressCommandTests.cs.

#### T34.10.06 — Tool parity check

- Status: done
- Estimate: S
- Depends on: T34.10.01, T34.10.02, T34.10.03
- Spec: FR-LOW-157
- Files: tests/PowerSharp.Cli.Tests/ToolParityTests.cs
- Done when: For the same inputs, `describe`, `apply` and `lint` outputs equal the chapter 39 tool results.
- Tests: The parity test.

### S34.11 — AI surface: compression operations and size lint

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S38.03, S38.04, S34.04
- Spec: FR-LOW-200..202
- Story: As an AI agent, I want to compress decks and see size findings through operations and lint, so that I can keep outputs small.
- Acceptance criteria:
  1. The four operations have schema, validation, apply, dry-run and rollback tests.
  2. PSL3401–PSL3403 report findings with fixes that reduce them.

#### T34.11.01 — Compression operations

- Status: done
- Estimate: M
- Depends on: S38.03, T34.04.06
- Spec: FR-LOW-200
- Files: src/PowerSharp/Agent/Operations/Compression/
- Done when: The operations of section 12.2 validate and apply through the appliers of the single operations, reporting changes.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/CompressPresentationOperationTests.cs; the scenario heavy-deck.json.

#### T34.11.02 — Size lint rules

- Status: done
- Estimate: S
- Depends on: S38.04, T34.04.03
- Spec: FR-LOW-201
- Files: src/PowerSharp.Conversion/Agents/OversizedImageRule.cs, src/PowerSharp.Conversion/Agents/UnsubsetFontRule.cs, src/PowerSharp.Conversion/Agents/DeckSizeRule.cs
- Done when: PSL3401–PSL3403 report measured values with suggested operations.
- Tests: The scenario fix-lint/compression.json applies the fixes and runs the rules again.

#### T34.11.03 — Catalog entries and CLI schemas

- Status: done
- Estimate: XS
- Depends on: T34.11.02
- Spec: FR-LOW-201, FR-LOW-202
- Files: docs/agents/catalog/PSL34xx.md, docs/agents/catalog/PSA34xx.md
- Done when: Every PSL34xx and PSA34xx code has a catalog entry, and the CLI's JSON schemas are listed with the chapter 38 schemas.
- Tests: The chapter 38 catalog completeness check passes for the 34xx codes.

### S34.12 — Conversion, merge, compression, text and CLI tests

- Status: todo
- Milestone: M6
- Priority: P0
- Depends on: S34.03, S34.04, S34.07, T34.10.02, T34.10.03, T34.10.04, T34.10.05, S36.05
- Spec: TR-LOW-001..008, RR-LOW-001..003
- Story: As the project owner, I want the convenience layer proven across formats and commands, so that users can rely on one-call operations.
- Acceptance criteria:
  1. The conversion matrix, merge, compression, text and CLI suites pass in CI.

#### T34.12.01 — Requirement traceability

- Status: done
- Estimate: XS
- Depends on: T36.01.01
- Spec: TR-LOW-001
- Files: tests/PowerSharp.Conversion.Tests/Traceability/ConvenienceTraceabilityTests.cs
- Done when: Every FR, RR and IR row of chapter 34 is cited by at least one test.
- Tests: The traceability test.

#### T34.12.02 — Conversion matrix

- Status: in-progress (the matrix passes without known issues; veraPDF was not run)
- Estimate: M
- Depends on: T34.01.04, S36.05
- Spec: TR-LOW-002, RR-LOW-001, RR-LOW-002
- Files: tests/PowerSharp.Conformance/Conversion/ConversionMatrixTests.cs
- Done when: Every input format converts to every output format on the small corpus and each output passes its validator; per-slide rasters equal `RenderToImage` results.
- Tests: The matrix test in the nightly conformance job.

#### T34.12.03 — Merge acceptance

- Status: in-progress (the check in PowerPoint and its record in docs/testing/manual/merge.md are missing)
- Estimate: S
- Depends on: T34.03.05
- Spec: TR-LOW-003
- Files: tests/PowerSharp.Conformance/Conversion/MergeAcceptanceTests.cs, docs/testing/manual/merge.md
- Done when: Merges in each mode with size mismatches and sections validate and the manual record shows PowerPoint opening them without repair.
- Tests: The acceptance test.

#### T34.12.04 — Compression visual check

- Status: done
- Estimate: S
- Depends on: T34.04.05, S36.04
- Spec: TR-LOW-004, RR-LOW-003
- Files: tests/PowerSharp.Conversion.Tests/Visual/CompressionVisualTests.cs
- Done when: Compressed corpus decks are smaller and render within SSIM 0.98 of the originals at 150 DPI.
- Tests: The visual test.

#### T34.12.05 — Text golden and property tests

- Status: done
- Estimate: S
- Depends on: T34.07.07
- Spec: TR-LOW-005, TR-LOW-006
- Files: tests/PowerSharp.Conversion.Tests/Text/TextGoldenTests.cs, tests/PowerSharp.Conversion.Tests/Text/Golden/
- Done when: Golden outputs cover every arrangement and option on the text corpus, including right-to-left decks, and the prefix property holds.
- Tests: The golden and property tests.

#### T34.12.06 — CLI integration and security suites

- Status: done
- Estimate: M
- Depends on: T34.10.06, T34.09.04
- Spec: TR-LOW-007, TR-LOW-008
- Files: tests/PowerSharp.Cli.Tests/Integration/CommandIntegrationTests.cs, tests/PowerSharp.Cli.Tests/Integration/CommandSecurityTests.cs, tests/PowerSharp.Cli.Tests/Integration/Snapshots/
- Done when: Every command runs in process with golden standard output, exit codes and schema-checked JSON, and the security cases pass.
- Tests: The integration suite.

#### T34.12.07 — Faults that the conversion matrix found

- Status: done
- Estimate: M
- Depends on: T34.12.02
- Spec: TR-LOW-002, RR-LOW-001
- Files: src/PowerSharp/Formats/Odf/Writer/FlatOdfWriter.cs, src/PowerSharp/Formats/Odf/Writer/OdfMetaWriter.cs, src/PowerSharp/Formats/Odf/Media/OdfDocumentContent.cs, src/PowerSharp/Formats/Pptx/Mapping/ModernCommentsMapper.cs, src/PowerSharp/Pictures/ImageCollection.Maintenance.cs
- Done when: A flat ODF file with a chart converts to flat ODF again; a comment without a date is written with a valid `created`; `meta:template` with an empty address names no file; the address of a linked media file stays the same over conversions between ODF files; `RemoveUnused` sees the images of charts. The four entries of the harness `conversion-matrix` are gone from corpus/known-issues.json.
- Tests: The conversion matrix passes without known issues; one regression test for each fault.

### S34.13 — Performance, documentation and samples

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S34.02, S34.07, T34.10.02, T34.10.03, T34.10.04, T34.10.05
- Spec: NFR-LOW-001, NFR-LOW-003, NFR-LOW-004, TR-LOW-009
- Story: As a new user and operator, I want fast helpers and clear guidance, so that I adopt the convenience APIs and CLI confidently.
- Acceptance criteria:
  1. Benchmarks meet NFR-LOW-001, NFR-LOW-003 and NFR-LOW-004.
  2. Docs and samples cover every helper and command.

#### T34.13.01 — Benchmarks

- Status: todo
- Estimate: S
- Depends on: T34.02.02, T34.07.06, T34.03.05
- Spec: NFR-LOW-001, NFR-LOW-003, NFR-LOW-004, TR-LOW-009
- Files: benchmarks/PowerSharp.Benchmarks/Conversion/ConversionBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Conversion/TextExtractionBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Conversion/MergeBenchmarks.cs
- Done when: The three budgets are measured nightly.
- Tests: The nightly budget check.

#### T34.13.02 — Documentation

- Status: done
- Estimate: S
- Depends on: T34.10.05
- Spec: FR-LOW-020, FR-LOW-140
- Files: docs/guides/conversion.md, docs/guides/cli.md
- Done when: The pages document every helper, command, option, exit code and example.
- Tests: The docs link checker passes and CLI examples run in CI.

#### T34.13.03 — Samples

- Status: done
- Estimate: XS
- Depends on: T34.07.07
- Spec: FR-LOW-120
- Files: samples/Conversion/ConvertFolder/Program.cs, samples/Conversion/ExtractTextForPrompt/Program.cs
- Done when: The samples convert a folder and produce prefix-stable prompt text, running in CI.
- Tests: CI runs the samples.

### S34.14 — Distribution and scale

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: none
- Spec: FR-LOW-159, NFR-LOW-002, NFR-LOW-005, NFR-LOW-006
- Story: As an operator of large conversion farms, I want native CLI binaries and proven scaling, so that the tool starts fast and uses machines fully.
- Acceptance criteria:
  1. NativeAOT CLI binaries exist for Tier 1 and Tier 2 RIDs.
  2. Batch scaling, startup and image-compression budgets are met.

#### T34.14.01 — NativeAOT CLI binaries

- Status: todo
- Estimate: M
- Depends on: T02.08.01
- Spec: FR-LOW-159
- Files: src/PowerSharp.Cli/PowerSharp.Cli.csproj, .github/workflows/release.yml
- Done when: Release builds publish single-file NativeAOT binaries per Tier 1 and Tier 2 RID with zero AOT warnings.
- Tests: The release workflow runs `powersharp --version` and `inspect` on each binary.

#### T34.14.02 — Batch scaling benchmark

- Status: todo
- Estimate: S
- Depends on: T34.02.06
- Spec: NFR-LOW-002
- Files: benchmarks/PowerSharp.Benchmarks/Conversion/BatchScalingBenchmarks.cs
- Done when: Throughput on 200 decks is measured for 1, 2, 4 and 8 workers against the scaling budget.
- Tests: The nightly budget check.

#### T34.14.03 — Startup and compression throughput

- Status: todo
- Estimate: S
- Depends on: T34.14.01, T34.04.04
- Spec: NFR-LOW-005, NFR-LOW-006
- Files: benchmarks/PowerSharp.Benchmarks/Conversion/CliStartupBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Conversion/ImageCompressionBenchmarks.cs
- Done when: CLI startup (JIT and NativeAOT) and image compression throughput are measured against their budgets.
- Tests: The nightly budget check.
