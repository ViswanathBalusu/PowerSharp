# E27 — PDF export

- Status: todo
- Milestones: M3, M4
- Priority: P0
- Spec: [27-pdf-export.md](../spec/27-pdf-export.md)
- Depends on: E03, E05, E07, E12, E14, E24, E25, E38
- Goal: `presentation.SaveAsPdf(...)` writes deterministic, streaming PDF 1.4–1.7 and PDF 2.0 files from display lists, with full font embedding, images, transparency, links, outline, metadata, PDF/A-1 to PDF/A-4, PDF/UA-1 and PDF/UA-2 with WTPDF, encryption and optional PAdES signatures, and agents can export and preflight through the shared `exportPresentation` request.

## Scope

The `PowerSharp.Export.Pdf` package (writer core, page emitter, fonts, images, transparency, navigation, metadata, conformance profiles, encryption, signing), the shared export pipeline types in `PowerSharp.Rendering.Export` used by E28–E30, the `exportPresentation` request envelope and PDF parameters in `PowerSharp.Conversion`, and export preflight lint. Scene construction and page layouts (E24), font parsing and subsetting (E12), image codecs and the raster-island renderer (E14, E25), PDF import (E31) and provenance marking (chapter 40) are out of scope.

## Exit criteria

1. Every corpus deck exports with default options and opens without repair in the conformance viewer set; RR-PDF-001 SSIM targets are met.
2. veraPDF reports zero failed rules for PDF/A-1a, 1b, 2a, 2b, 2u, 3a, 3b, 3u, 4, 4f, 4e, PDF/UA-1, PDF/UA-2 and WTPDF exports of the conformance corpus.
3. Unencrypted output is byte-identical across runs, Tier 1 RIDs and parallelism settings.
4. All four encryption algorithms decrypt with an independent implementation and enforce every permission bit.
5. Text extraction from the multilingual corpus reaches 99.5% character accuracy.
6. A 500-slide export stays within the NFR-PDF-002 memory budget; NFR-PDF-001 and NFR-PDF-008 are met.
7. `exportPresentation` and preflight lint pass their AI-surface tests (TR-PDF-029).

## Stories

### S27.01 — PDF writer core

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S03.01, S03.08, S01.09, T05.01.01
- Spec: FR-PDF-020..045, FR-PDF-050..067, SR-PDF-001..003, SR-PDF-020..031, TR-PDF-001
- Story: As an exporter implementer, I want a writer core that serializes PDF objects, streams, cross-reference sections and content streams deterministically, so that every PDF feature builds on one correct, streaming foundation.
- Acceptance criteria:
  1. A display list with paths, solid fills, strokes, transforms and clips exports to a PDF that qpdf `--check` accepts, with both classic and stream cross-reference sections.
  2. Two exports of the same input are byte-identical and their `/ID` equals the MD5 of the bytes before the cross-reference section.
  3. Exporting to a non-seekable stream produces the same bytes as exporting to a `MemoryStream`.

#### T27.01.01 — Project skeleton and value serializer

- Status: done
- Estimate: M
- Depends on: T01.01.01
- Spec: FR-PDF-030..034, IR-PDF-007
- Files: src/PowerSharp.Export.Pdf/PowerSharp.Export.Pdf.csproj, src/PowerSharp.Export.Pdf/Writer/PdfValueWriter.cs, src/PowerSharp.Export.Pdf/Writer/PdfName.cs, src/PowerSharp.Export.Pdf/Writer/PdfDate.cs
- Done when: `PdfValueWriter` writes integers, reals (1/10,000 rounding, 1/1,000,000 in function and ICC mode, no exponent, `-0` as `0`), names with `#hh` escapes and the 127-byte limit, literal strings with `\`, `(`, `)` and octal escapes, hex strings, ASCII-or-UTF-16BE text strings, PDF 1.x and 2.0 date forms, arrays and dictionaries into a pooled `IBufferWriter<byte>` without culture dependence; internals are visible only to the test project.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Writer/PdfValueWriterTests.cs (golden bytes for every value kind, rounding edges 0.00005 and -0.00004, 127/128-byte names, non-ASCII text strings, both date forms, InvariantGlobalization run).

#### T27.01.02 — Object writer, streams and counting output

- Status: done
- Estimate: M
- Depends on: T27.01.01
- Spec: FR-PDF-021..023, FR-PDF-038, FR-PDF-042
- Files: src/PowerSharp.Export.Pdf/Writer/PdfObjectWriter.cs, src/PowerSharp.Export.Pdf/Writer/PdfStreamWriter.cs, src/PowerSharp.Export.Pdf/Writer/CountingOutput.cs
- Done when: Object numbers are allocated on first reference with 1 and 2 reserved; `n 0 obj`/`endobj` framing uses LF only; streams are written with Flate (zlib via `ZLibStream`) or unfiltered with exact direct `/Length`; an encryption hook point exists (no-op until S27.18); the output is forward-only with an internal byte counter, so non-seekable streams work.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Writer/PdfObjectWriterTests.cs (allocation order, dense numbering, stream length after Flate, LF-only framing, identical bytes for seekable and non-seekable outputs).

#### T27.01.03 — Header, classic cross-reference table and trailer

- Status: done
- Estimate: S
- Depends on: T27.01.02
- Spec: FR-PDF-020, FR-PDF-024, FR-PDF-025, FR-PDF-039
- Files: src/PowerSharp.Export.Pdf/Writer/PdfFileStructure.cs, src/PowerSharp.Export.Pdf/Writer/CrossReferenceTable.cs
- Done when: The header with the binary comment, a single-subsection table of 20-byte entries ending in space and LF with entry 0 `0000000000 65535 f`, the trailer (`/Size`, `/Root`, `/ID`, `/Info`, `/Encrypt` when present), `startxref` and `%%EOF` plus one LF are written; no free entries other than 0 and no incremental sections exist.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Writer/CrossReferenceTableTests.cs (entry width, offsets match object positions, trailer keys, file ends with `%%EOF\n`).

#### T27.01.04 — Object streams and cross-reference streams

- Status: done
- Estimate: M
- Depends on: T27.01.03
- Spec: FR-PDF-026..028
- Files: src/PowerSharp.Export.Pdf/Writer/ObjectStreamPacker.cs, src/PowerSharp.Export.Pdf/Writer/CrossReferenceStream.cs
- Done when: Non-stream objects are packed in allocation order into `/ObjStm` streams of at most `MaxObjectsPerObjectStream`, flushed when full; excluded objects (encryption, signature dictionary and field) stay top-level; the cross-reference stream uses minimal `/W` widths, `/Index`, trailer keys and Flate with `/Predictor 12`; the mode is chosen per profile (off below PDF 1.5 and for PDF/A-1).
- Tests: tests/PowerSharp.Export.Pdf.Tests/Writer/ObjectStreamTests.cs (packing limits, exclusions, `/W` minimality, round-trip through a test decoder of the xref stream with predictor).

#### T27.01.05 — Deterministic file identifier and reachability check

- Status: done
- Estimate: S
- Depends on: T27.01.03
- Spec: FR-PDF-029, FR-PDF-045, FR-PDF-007
- Files: src/PowerSharp.Export.Pdf/Writer/FileIdentifier.cs, src/PowerSharp.Export.Pdf/Writer/ManagedMd5.cs, src/PowerSharp.Export.Pdf/Writer/ReachabilityCheck.cs
- Done when: An incremental MD5 over all bytes before the cross-reference section produces both `/ID` entries; a managed MD5 is used where `MD5.Create` throws `PlatformNotSupportedException`; a Debug/test-only check walks references from the trailer and reports unreachable objects.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Writer/FileIdentifierTests.cs (ID equals MD5 of prefix, managed MD5 matches BCL MD5 on RFC 1321 test vectors, an injected orphan object is reported).

#### T27.01.06 — Page tree, page objects and resource scopes

- Status: done
- Estimate: M
- Depends on: T27.01.02
- Spec: FR-PDF-012, FR-PDF-035..037, FR-PDF-040, FR-PDF-041, FR-PDF-044, SR-PDF-001..003
- Files: src/PowerSharp.Export.Pdf/Writer/PageTreeBuilder.cs, src/PowerSharp.Export.Pdf/Writer/PdfResourceScope.cs, src/PowerSharp.Export.Pdf/Writer/NumberTreeWriter.cs, src/PowerSharp.Export.Pdf/Writer/CatalogWriter.cs
- Done when: Page objects carry the required keys only; the page tree is balanced with at most 64 kids per node and correct `/Count`; resource scopes allocate short unique names per dictionary and list only used resources (no `/ProcSet`); number and name trees split into nodes of at most 64 entries with `/Limits`; deferred objects are written at `EndDocument` in the order of FR-PDF-040.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Writer/PageTreeTests.cs (1, 64, 65 and 5,000 pages; `/Count` sums), tests/PowerSharp.Export.Pdf.Tests/Writer/ResourceScopeTests.cs (names, minimality), number-tree splitting at 64/65 entries.

#### T27.01.07 — Content writer and graphics-state tracker

- Status: done
- Estimate: L
- Depends on: T27.01.01
- Spec: FR-PDF-050..058, FR-PDF-066, FR-PDF-067, SR-PDF-020, SR-PDF-021, SR-PDF-024, SR-PDF-025
- Files: src/PowerSharp.Export.Pdf/Content/PdfContentWriter.cs, src/PowerSharp.Export.Pdf/Content/GraphicsStateTracker.cs, src/PowerSharp.Export.Pdf/Content/PathWriter.cs
- Done when: The page flip `1 0 0 -1 0 H cm` starts each page; transforms, clips (`W n`, `W* n`), path verbs (quads as exact cubics, rectangles as `re`), fills (`f`, `f*`), strokes (`w J j M d S`), merged `B`/`B*`, and the dashed-stroke outline conversion when `CapsOnDashes` is false are written; redundant state operators are suppressed and restored on `Q`; the `q` depth is tracked against the profile limit; uncompressed mode writes one operator per line.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Content/PdfContentWriterTests.cs (golden operator text per command, redundant-state suppression, quad-to-cubic exactness, depth-limit fallback signal, dashed outline conversion).

#### T27.01.08 — Page emitter dispatch and minimal end-to-end export

- Status: done
- Estimate: M
- Depends on: T27.01.04, T27.01.05, T27.01.06, T27.01.07
- Spec: FR-PDF-059..065, SR-PDF-026..031, TR-PDF-001
- Files: src/PowerSharp.Export.Pdf/PdfPageEmitter.cs, src/PowerSharp.Export.Pdf/PdfDocumentWriter.cs
- Done when: `PdfDocumentWriter` implements `IDisplayListBackend` (BeginDocument, RenderPage, EndDocument); the emitter dispatches every display-list command, inlining `DrawList` and ignoring tags, artifacts and links until their stories land, and balancing marked content around whole text objects; a display list from the S03.12 conformance scenes exports end to end.
- Tests: tests/PowerSharp.Export.Pdf.Tests/EndToEnd/MinimalExportTests.cs (conformance scenes export; qpdf check in CI; byte-identical repeat export).

### S27.02 — Shared export pipeline types

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S03.01, S03.03, S01.08, S07.01, S38.01
- Spec: FR-PDF-008, FR-PDF-009, FR-PDF-015..018
- Story: As an implementer of any exporter, I want shared page selection, runtime options, output targets, slide frames and the rectangle-gradient decomposition, so that PDF, XPS, SVG and web exports behave the same way.
- Acceptance criteria:
  1. `ExportPageSelection.Parse("1-3,5,8-")` resolves correctly on a 10-slide deck and invalid inputs throw `FormatException`.
  2. `DirectoryExportOutput` rejects traversal, rooted and control-character paths and paths escaping through links.
  3. `RectGradientDecomposition` reproduces the max-norm gradient exactly in a raster comparison.

#### T27.02.01 — ExportPageSelection

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PDF-009, FR-PDF-017, FR-PDF-018
- Files: src/PowerSharp.Rendering/Export/ExportPageSelection.cs
- Done when: `All`, `FromPositions`, `FromRefs` (resolving slide refs, rejecting other scopes) and `Parse` (ranges, open-ended ranges, whitespace, de-duplication keeping first occurrence) exist; `IncludeHidden` filters hidden slides; `Resolve` returns positions in selection order.
- Tests: tests/PowerSharp.Rendering.Tests/Export/ExportPageSelectionTests.cs (valid and invalid range strings, ordering `5,1`, hidden filtering, foreign refs).

#### T27.02.02 — Runtime options, progress and summary

- Status: done
- Estimate: XS
- Depends on: none
- Spec: FR-PDF-432, IR-PDF-005
- Files: src/PowerSharp.Rendering/Export/ExportRuntimeOptions.cs, src/PowerSharp.Rendering/Export/ExportProgress.cs, src/PowerSharp.Rendering/Export/ExportSummary.cs
- Done when: The records of spec §3.3 exist with validation (`MaxDegreeOfParallelism` ≥ 1) and XML documentation.
- Tests: tests/PowerSharp.Rendering.Tests/Export/ExportRuntimeOptionsTests.cs (defaults, validation, `with` copies).

#### T27.02.03 — Export output targets

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-PDF-008
- Files: src/PowerSharp.Rendering/Export/IExportOutput.cs, src/PowerSharp.Rendering/Export/DirectoryExportOutput.cs, src/PowerSharp.Rendering/Export/ZipExportOutput.cs, src/PowerSharp.Rendering/Export/MemoryExportOutput.cs, src/PowerSharp.Rendering/Export/ExportPathValidator.cs
- Done when: Path validation rejects rooted paths, `..` and empty segments, backslashes, colons, NUL and control characters and paths over 260 UTF-16 units; the directory output resolves links and refuses targets outside its root and existing files unless `overwrite`; the ZIP output writes entries with fixed timestamps in creation order; the memory output exposes files.
- Tests: tests/PowerSharp.Rendering.Tests/Export/ExportOutputTests.cs (each rejected pattern, symlink escape on Linux and Windows legs, overwrite flag, deterministic ZIP bytes).

#### T27.02.04 — Slide frame decorator

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PDF-015, FR-PDF-016
- Files: src/PowerSharp.Rendering/Export/SlideFrameDecorator.cs, src/PowerSharp.Rendering/Export/SlideFrameStyle.cs
- Done when: `AddFrame` returns a new display list with the original content as a sub-list plus an inset stroke (flat caps, miter joins) inside a `Layout` artifact; the input list is unchanged.
- Tests: tests/PowerSharp.Rendering.Tests/Export/SlideFrameDecoratorTests.cs (debug-serializer snapshot, inset geometry for widths 1 and 4, artifact wrapping).

#### T27.02.05 — Rectangle-gradient decomposition

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-PDF-117, RR-PDF-003
- Files: src/PowerSharp.Rendering/Export/RectGradientDecomposition.cs, src/PowerSharp.Rendering/Export/RectGradientWedge.cs
- Done when: `Decompose` returns up to four wedges with axes per spec §6.6, extended to the cover bounds, dropping zero-margin wedges, each overlapping its neighbours by 0.05 pt along the shared diagonals; degenerate focus rectangles (point, line) work.
- Tests: tests/PowerSharp.Rendering.Tests/Export/RectGradientDecompositionTests.cs (wedge geometry for centered, off-center, point and full-size focus; raster comparison of four axial fills against a direct max-norm evaluation within 1/255).

### S27.03 — Options, profile resolution and entry points

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.01, S27.02, S24.01, S05.03
- Spec: IR-PDF-001..006, FR-PDF-001..007, FR-PDF-010..019
- Story: As a server developer, I want `SaveAsPdf` with validated options and a resolved conformance profile, so that I get a correct PDF or a clear error before anything is written.
- Acceptance criteria:
  1. Every invalid option value and every unsupported compliance combination fails before the first byte with the property or `PS2701`.
  2. Automatic adjustments are reported once each with `PS2702`.
  3. Path exports never leave partial files; exports never change `Presentation.Version`.

#### T27.03.01 — Options records and validation

- Status: done
- Estimate: M
- Depends on: T27.01.01
- Spec: IR-PDF-002, FR-PDF-377
- Files: src/PowerSharp.Export.Pdf/PdfExportOptions.cs, src/PowerSharp.Export.Pdf/PdfFontOptions.cs, src/PowerSharp.Export.Pdf/PdfImageOptions.cs, src/PowerSharp.Export.Pdf/PdfCompressionOptions.cs, src/PowerSharp.Export.Pdf/PdfNavigationOptions.cs, src/PowerSharp.Export.Pdf/PdfMetadataOptions.cs, src/PowerSharp.Export.Pdf/PdfAccessibilityOptions.cs, src/PowerSharp.Export.Pdf/PdfAttachmentOptions.cs, src/PowerSharp.Export.Pdf/PdfEncryptionOptions.cs
- Done when: The records and enums of spec §3.4 exist with defaults, `Validate()` enforces every range of IR-PDF-002 with the property name, and generated `ToString` output redacts passwords.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Options/PdfExportOptionsTests.cs (each range boundary, defaults, redaction).

#### T27.03.02 — PdfCompliance presets, parsing and formatting

- Status: done
- Estimate: S
- Depends on: T27.03.01
- Spec: IR-PDF-003, FR-PDF-443
- Files: src/PowerSharp.Export.Pdf/PdfCompliance.cs
- Done when: All presets exist; `Parse` accepts every token and `+` combination of spec §12.2 case-insensitively and `ToString` returns the canonical token; unknown tokens throw `FormatException` listing valid tokens.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Options/PdfComplianceTests.cs (round-trip of every preset and combination, error message).

#### T27.03.03 — Profile resolver

- Status: done
- Estimate: M
- Depends on: T27.03.02
- Spec: IR-PDF-004, FR-PDF-005, FR-PDF-290, FR-PDF-361, FR-PDF-362
- Files: src/PowerSharp.Export.Pdf/Profiles/PdfProfile.cs, src/PowerSharp.Export.Pdf/Profiles/PdfProfileResolver.cs
- Done when: The resolver applies the supported-combination list, the forced-settings table and the adjustment list of spec §6.1, returning the effective version, part, UA part, WTPDF level, forced settings, disabled features and reasons; conflicts throw `PdfExportException` with `PS2701` naming both settings.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/PdfProfileResolverTests.cs (table-driven over every combination and adjustment).

#### T27.03.04 — Entry points and exporter registration

- Status: done
- Estimate: M
- Depends on: T27.03.03, T27.01.08, T01.09.01
- Spec: IR-PDF-001, IR-PDF-006, FR-PDF-002..004, FR-PDF-006
- Files: src/PowerSharp.Export.Pdf/PdfExport.cs, src/PowerSharp.Export.Pdf/PdfPageExporter.cs
- Done when: `SaveAsPdf` (stream, path with temp-file move, async with asynchronous writes, single slide) and `ResolveProfile` exist; `PdfPageExporter` implements `IPageExporter`; the presentation version is unchanged after export; single-slide export drops links to other slides with `PS2721`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/PdfExportTests.cs (temp-file behaviour on failure, version unchanged, async path, single-slide link dropping).

#### T27.03.05 — Page sources from scene construction

- Status: done
- Estimate: M
- Depends on: T27.03.04, T27.02.01
- Spec: FR-PDF-010..014, FR-PDF-019, FR-PDF-400, FR-PDF-401
- Files: src/PowerSharp.Export.Pdf/PdfPageSource.cs
- Done when: Pages come from scene construction with the selection and `PageLayoutOptions`; hidden slides are excluded unless included; page sizes follow the display lists; backgrounds are painted in a Background artifact; `/UserUnit` or `PS2703` handles out-of-range sizes; an empty selection fails with `PS2704`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/PdfPageSourceTests.cs (hidden filtering, notes page size, 3 pt and 20,000 pt pages per profile, empty selection).

#### T27.03.06 — Result, statistics and diagnostic codes

- Status: done
- Estimate: S
- Depends on: T27.03.04, T05.01.01
- Spec: IR-PDF-005, FR-PDF-005
- Files: src/PowerSharp.Export.Pdf/PdfExportResult.cs, src/PowerSharp.Export.Pdf/PdfDiagnostics.cs, src/PowerSharp.Export.Pdf/PdfExportException.cs
- Done when: `PdfExportResult` and `PdfExportStatistics` are populated by the writer; codes PS2701–PS2738 are registered with severities and message templates in the diagnostics code registry; `PdfExportException` carries the code.
- Tests: tests/PowerSharp.Export.Pdf.Tests/PdfDiagnosticsTests.cs (registry completeness against spec §8.1, statistics counts on a fixture deck).

### S27.04 — Color spaces and ICC profiles

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.01, S04.03, S14.03
- Spec: FR-PDF-080..087, FR-PDF-300, FR-PDF-301
- Story: As a compliance engineer, I want colors and image color spaces written correctly and an sRGB output intent available, so that colors match on screen and in archival profiles.
- Acceptance criteria:
  1. Solid colors, gray, ICC-tagged, palette and CMYK images render with correct colors in the viewer set.
  2. The generated sRGB profile is byte-stable, under 4 KiB and accepted by veraPDF for every PDF/A part.

#### T27.04.01 — Device colors and alpha state

- Status: done
- Estimate: S
- Depends on: T27.01.07
- Spec: FR-PDF-080, FR-PDF-087, SR-PDF-040
- Files: src/PowerSharp.Export.Pdf/Content/ColorWriter.cs
- Done when: `rg`/`RG` with 1/10,000 rounding and clamping are written; alpha below 1 requests an interned ExtGState (`/ca`, `/CA`) from the transparency registry interface.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Content/ColorWriterTests.cs (rounding, clamping, alpha routing).

#### T27.04.02 — ICCBased and Indexed color spaces

- Status: done
- Estimate: S
- Depends on: T27.04.01
- Spec: FR-PDF-082, FR-PDF-083, FR-PDF-085, FR-PDF-086
- Files: src/PowerSharp.Export.Pdf/Color/ColorSpaceRegistry.cs
- Done when: ICC profiles are written once per hash as `ICCBased` streams with `/N` and `/Alternate`; palettes as `Indexed` lookups; invalid profiles are dropped with `PS2709`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Color/ColorSpaceRegistryTests.cs (dedupe, `/N` per component count, invalid profile path).

#### T27.04.03 — CMYK JPEG handling

- Status: done
- Estimate: S
- Depends on: T27.04.02
- Spec: FR-PDF-084, FR-PDF-153
- Files: src/PowerSharp.Export.Pdf/Color/CmykJpegPolicy.cs
- Done when: Adobe APP14 inverted CMYK/YCCK JPEGs get `/Decode [1 0 1 0 1 0 1 0]`; under PDF/A, CMYK images without a profile are routed to sRGB conversion.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Color/CmykJpegPolicyTests.cs plus a visual test on the CMYK JPEG fixtures (normal and inverted).

#### T27.04.04 — Generated sRGB ICC profile

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-PDF-301
- Files: src/PowerSharp.Export.Pdf/Color/SrgbProfileGenerator.cs
- Done when: The ICC v2.1 profile of spec §6.13 (header constants, `desc`, `cprt`, `wtpt`, Bradford-adapted colorants, shared 1,024-entry `curv`) is generated from constants into a cached byte array under 4 KiB.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Color/SrgbProfileGeneratorTests.cs (golden SHA-256, tag table offsets, parse by the ICC parser of PowerSharp.Imaging, transfer-curve values at 0, 0.04045 and 1).

### S27.05 — Transparency and raster islands

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.04, S03.05, S25.06
- Spec: FR-PDF-090..103, SR-PDF-023, SR-PDF-060, RR-PDF-007..009
- Story: As a user exporting designed slides, I want opacity, blend modes, soft masks and effects to look the same in PDF as on screen, so that exported decks keep their design.
- Acceptance criteria:
  1. The transparency conformance scenes match the raster backend (RR-PDF-007 and RR-PDF-008).
  2. Effects are raster islands confined to their layer bounds, with surrounding content and text still vector and searchable.

#### T27.05.01 — ExtGState registry

- Status: done
- Estimate: S
- Depends on: T27.04.01
- Spec: FR-PDF-090, FR-PDF-303
- Files: src/PowerSharp.Export.Pdf/Transparency/ExtGStateRegistry.cs
- Done when: ExtGState dictionaries are interned by (`/CA`, `/ca`, `/BM`, `/SMask`) and never contain `/TR`, `/TR2`, `/HT` or overprint keys.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Transparency/ExtGStateRegistryTests.cs (interning, forbidden keys absent).

#### T27.05.02 — Transparency groups for layers

- Status: done
- Estimate: M
- Depends on: T27.05.01
- Spec: FR-PDF-091, FR-PDF-092, FR-PDF-095, FR-PDF-099
- Files: src/PowerSharp.Export.Pdf/Transparency/LayerWriter.cs
- Done when: Layers become group Form XObjects with `/I`, `/K false`, `/CS /DeviceRGB` and a bounds-based `/BBox`, invoked inside the layer clip with the layer ExtGState; trivial layers are elided and single-command layers inline their opacity.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Transparency/LayerWriterTests.cs (group dictionary, elision cases, clip placement) and visual scenes for overlapping semi-transparent shapes.

#### T27.05.03 — Soft masks

- Status: done
- Estimate: M
- Depends on: T27.05.02
- Spec: FR-PDF-094, RR-PDF-008
- Files: src/PowerSharp.Export.Pdf/Transparency/SoftMaskWriter.cs
- Done when: Alpha and luminosity masks become `/SMask` dictionaries with a group of the mask sub-list (with `/CS /DeviceRGB` for luminosity), in the coordinate system active at `gs`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Transparency/SoftMaskWriterTests.cs and visual scenes for alpha and luminosity masks.

#### T27.05.04 — Blend modes and page groups

- Status: done
- Estimate: S
- Depends on: T27.05.02
- Spec: FR-PDF-093, FR-PDF-098
- Files: src/PowerSharp.Export.Pdf/Transparency/BlendModeMap.cs, src/PowerSharp.Export.Pdf/Transparency/PageTransparencyTracker.cs
- Done when: All 16 blend modes map to PDF names; pages that used any transparency construct get `/Group << /S /Transparency /CS /DeviceRGB >>`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Transparency/BlendModeTests.cs (16-mode visual grid scene, page group presence and absence).

#### T27.05.05 — Backend capabilities and raster islands

- Status: done
- Estimate: M
- Depends on: T27.05.02
- Spec: FR-PDF-096, FR-PDF-097, FR-PDF-100, FR-PDF-101, FR-PDF-103, RR-PDF-009
- Files: src/PowerSharp.Export.Pdf/Transparency/RasterIslandWriter.cs, src/PowerSharp.Export.Pdf/PdfBackendCapabilities.cs
- Done when: Capabilities are declared per profile; layers with effects are rendered through `IRasterIslandRenderer` per spec §6.17 (bounds, DPI, pixel-limit reduction with `PS2710`, un-premultiplied image plus SMask, pixel-hash dedupe); glyph runs inside islands are rewritten with rendering mode 3 when enabled.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Transparency/RasterIslandWriterTests.cs (island bounds, pixel-limit reduction, dedupe across pages, invisible text extractable) and visual scenes for shadow, glow, soft edge and reflection.

#### T27.05.06 — Luminosity masks with the luminance of BT.709

- Status: done
- Estimate: S
- Depends on: T27.05.03
- Spec: RR-PDF-008
- Files: src/PowerSharp.Export.Pdf/Transparency/SoftMaskWriter.cs
- Done when: The writer writes the solid colors and gradients of a luminosity mask as grays of their BT.709 luminance (D-177), so that a viewer that uses the luminosity of DeviceRGB shows the mask of the raster backend; pictures in a mask are converted too.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Transparency/SoftMaskWriterTests.cs (values of saturated colors), and the scene `composite-soft-mask-luminosity` in the comparison with viewers.

### S27.06 — Shadings and gradients

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.05, S03.04, S27.02
- Spec: FR-PDF-110..120, SR-PDF-041..044, RR-PDF-002, RR-PDF-003
- Story: As a user exporting gradient-filled shapes and text, I want gradients to stay vector and exact in PDF, so that files are small and sharp at any zoom.
- Acceptance criteria:
  1. Linear, radial and rectangle gradients with pad, repeat and reflect extension match the raster backend within RR-PDF-002.
  2. Gradients with transparent stops, gradient strokes and gradient text render correctly in the viewer set.
  3. Shape gradients are raster islands of the fill only.

#### T27.06.01 — Stop functions

- Status: done
- Estimate: S
- Depends on: T27.01.02
- Spec: FR-PDF-112, FR-PDF-113, FR-PDF-120
- Files: src/PowerSharp.Export.Pdf/Shading/StopFunctionBuilder.cs
- Done when: Two stops give one type 2 function, more give a type 3 stitching function with `/Bounds` and `/Encode`; equal offsets give hard edges; end colors are padded to 0 and 1; functions are interned structurally.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Shading/StopFunctionBuilderTests.cs (2, 3 and 10 stops, duplicate offsets, padding, interning).

#### T27.06.02 — Axial and radial shadings painted with sh

- Status: done
- Estimate: M
- Depends on: T27.06.01
- Spec: FR-PDF-110, FR-PDF-111, SR-PDF-041, SR-PDF-042
- Files: src/PowerSharp.Export.Pdf/Shading/GradientFillWriter.cs
- Done when: Gradient fills are written as `q path W n cm /Sh sh Q` with `/ShadingType 2` or `3`, `/Coords` in paint space and `/Extend [true true]` for pad.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Shading/GradientFillWriterTests.cs (operator snapshots) and visual scenes for rotated and scaled gradients.

#### T27.06.03 — Gradients with transparent stops

- Status: done
- Estimate: M
- Depends on: T27.06.02, T27.05.03
- Spec: FR-PDF-114
- Files: src/PowerSharp.Export.Pdf/Shading/AlphaGradientWriter.cs
- Done when: Stop alpha below 1 produces an opaque color shading plus a luminosity soft mask with a DeviceGray shading of the same geometry, whose group `/BBox` is the fill bounds in paint space.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Shading/AlphaGradientWriterTests.cs and a visual scene with a gradient fading to transparent over text.

#### T27.06.04 — Repeat and reflect extension

- Status: done
- Estimate: M
- Depends on: T27.06.02
- Spec: FR-PDF-115
- Files: src/PowerSharp.Export.Pdf/Shading/GradientExtension.cs
- Done when: Axial and radial domains are widened to cover the fill bounds with stitched repeated or alternately encoded segments per spec §6.5 steps 3–4; more than 1,024 repetitions fall back to a raster island with `PS2711`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Shading/GradientExtensionTests.cs (domain and coords math, limit fallback) and visual scenes for repeat and reflect.

#### T27.06.05 — Rectangle gradients

- Status: done
- Estimate: S
- Depends on: T27.06.02, T27.02.05
- Spec: FR-PDF-117, SR-PDF-043, RR-PDF-003
- Files: src/PowerSharp.Export.Pdf/Shading/RectGradientWriter.cs
- Done when: `RectGradientPaint` fills become up to four clipped axial shadings plus a solid focus fill, using the shared decomposition with its overlap.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Shading/RectGradientWriterTests.cs and visual scenes for the OOXML `path="rect"` fixtures with no visible seams at 800% zoom renders.

#### T27.06.06 — Shape gradients, gradient strokes and gradient text

- Status: done
- Estimate: M
- Depends on: T27.06.02, T27.05.05
- Spec: FR-PDF-118, FR-PDF-119, SR-PDF-044
- Files: src/PowerSharp.Export.Pdf/Shading/NonSolidPaintRouter.cs
- Done when: Shape gradients become fill-only raster islands clipped to the path; gradient strokes are outlined and filled; gradient glyph fills clip with rendering mode 7 then paint with `sh`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Shading/NonSolidPaintRouterTests.cs and visual scenes for gradient outline and WordArt-style gradient text.

#### T27.06.07 — Linear-light interpolation approximation

- Status: done
- Estimate: S
- Depends on: T27.06.01
- Spec: FR-PDF-116
- Files: src/PowerSharp.Export.Pdf/Shading/LinearSrgbStopExpander.cs
- Done when: Gradients with `LinearSrgb` interpolation get inserted stops until the maximum per-channel error against linear-light interpolation is at most 1/255.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Shading/LinearSrgbStopExpanderTests.cs (error bound sampled at 1,000 points for black-white and red-blue gradients).

### S27.07 — Patterns, Form XObjects and reuse

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.01, S03.04
- Spec: FR-PDF-130..136, SR-PDF-028, SR-PDF-045, SR-PDF-046
- Story: As a server developer, I want master graphics and repeated content written once, and pattern fills kept vector, so that PDFs stay small and accurate.
- Acceptance criteria:
  1. A 100-slide deck whose layout carries a logo contains exactly one Form XObject for that logo.
  2. Pattern presets and tiled picture fills match the raster backend.

#### T27.07.01 — Form XObjects for shared sub-lists

- Status: done
- Estimate: M
- Depends on: T27.01.08
- Spec: FR-PDF-061, FR-PDF-131, FR-PDF-135, FR-PDF-136
- Files: src/PowerSharp.Export.Pdf/Reuse/FormXObjectRegistry.cs
- Done when: Sub-lists drawn more than once in the document become one Form XObject each with own resources and `/BBox`, a pre-pass counts uses per document, single-use sub-lists are inlined, and sub-lists that contain structure tags are always inlined.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Reuse/FormXObjectRegistryTests.cs (use counting, tagged inlining, resource isolation).

#### T27.07.02 — Tiling patterns for pattern paints

- Status: done
- Estimate: M
- Depends on: T27.07.01
- Spec: FR-PDF-130, FR-PDF-132, SR-PDF-045
- Files: src/PowerSharp.Export.Pdf/Reuse/TilingPatternWriter.cs
- Done when: `PatternPaint` becomes a colored tiling pattern with `/BBox`, `/XStep`, `/YStep` and `/Matrix` equal to the paint transform times the CTM at use, interned by (paint, effective matrix).
- Tests: tests/PowerSharp.Export.Pdf.Tests/Reuse/TilingPatternWriterTests.cs (matrix under nested transforms) and visual scenes for all 56 preset patterns.

#### T27.07.03 — Image paints with tile and flip modes

- Status: done
- Estimate: M
- Depends on: T27.07.02, T27.08.01
- Spec: FR-PDF-133, SR-PDF-046
- Files: src/PowerSharp.Export.Pdf/Reuse/ImagePaintWriter.cs
- Done when: Tile, FlipX, FlipY and FlipXY become patterns with one, two or four image copies; mode None becomes a clipped `Do`; alignment and scale map to the pattern matrix.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Reuse/ImagePaintWriterTests.cs and visual scenes for each tile mode and alignment.

#### T27.07.04 — Pattern limits

- Status: done
- Estimate: XS
- Depends on: T27.07.02, T27.05.05
- Spec: FR-PDF-134
- Files: src/PowerSharp.Export.Pdf/Reuse/PatternLimits.cs
- Done when: Tiles under 0.5 pt or fills needing more than 1,000,000 tiles become raster islands with `PS2712`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Reuse/PatternLimitsTests.cs (both thresholds).

### S27.08 — Images

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.04, S03.06, S14.02, S14.03, S14.05, S25.04
- Spec: FR-PDF-140..161, SR-PDF-026, SR-PDF-070, RR-PDF-010, TR-PDF-025
- Story: As a server developer, I want pictures embedded once, at the right resolution and compression, so that PDFs are small, fast and faithful.
- Acceptance criteria:
  1. JPEG pictures pass through byte-identical when eligible.
  2. Downsampling, compression modes, alpha, color keys and metafile handling meet TR-PDF-025.
  3. An image used on 100 slides is written once.

#### T27.08.01 — Image registry, interning and deferral

- Status: done
- Estimate: M
- Depends on: T27.01.06
- Spec: FR-PDF-140, FR-PDF-141
- Files: src/PowerSharp.Export.Pdf/Images/PdfImageRegistry.cs
- Done when: Images are keyed by (blob ID, crop, effect hash, target size class, color handling, mask mode); object numbers are allocated on first use; the largest required pixel size across pages is recorded; encoding happens at `EndDocument` in allocation order.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Images/PdfImageRegistryTests.cs (same image on many pages, different crops, max size tracking, no image bytes retained during page streaming).

#### T27.08.02 — JPEG pass-through

- Status: done
- Estimate: S
- Depends on: T27.08.01
- Spec: FR-PDF-142, FR-PDF-143
- Files: src/PowerSharp.Export.Pdf/Images/JpegPassThrough.cs
- Done when: Eligibility checks `PassThroughJpeg`, `IsPassThroughEligible`, 8-bit baseline or progressive Huffman coding and 1, 3 or 4 components and no downsampling or conversion; other variants are re-encoded with `PS2713`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Images/JpegPassThroughTests.cs (byte-identical stream for eligible fixtures; 12-bit, arithmetic and lossless fixtures re-encoded).

#### T27.08.03 — Lossless encoding, soft masks and bit depths

- Status: done
- Estimate: M
- Depends on: T27.08.01
- Spec: FR-PDF-144, FR-PDF-145, FR-PDF-154, FR-PDF-157
- Files: src/PowerSharp.Export.Pdf/Images/FlateImageEncoder.cs, src/PowerSharp.Export.Pdf/Images/SoftMaskImageEncoder.cs
- Done when: Images are Flate-encoded with per-row PNG filter choice and `/DecodeParms`; alpha becomes an SMask (dropped when opaque, 1-bit when binary); 16-bit is reduced to 8; low bit depths are kept; forbidden image keys are never written.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Images/FlateImageEncoderTests.cs (decode round-trip, filter choice determinism, opaque alpha dropped, binary alpha 1-bit).

#### T27.08.04 — Compression modes

- Status: done
- Estimate: M
- Depends on: T27.08.02, T27.08.03
- Spec: FR-PDF-146..148, FR-PDF-159..161, FR-PDF-392
- Files: src/PowerSharp.Export.Pdf/Images/ImageCompressionPolicy.cs
- Done when: `Auto`, `Lossless`, `Jpeg` and `Smallest` behave as specified with the managed encoders, alpha always lossless, ties going to Flate, deterministic JPEG settings (optimized Huffman, subsampling by quality) and `SmallestSize` Flate for `Smallest`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Images/ImageCompressionPolicyTests.cs (table-driven over modes and source kinds; `Smallest` picks the smaller encoding).

#### T27.08.05 — Resolution reduction

- Status: done
- Estimate: M
- Depends on: T27.08.01
- Spec: FR-PDF-149, FR-PDF-150, FR-PDF-158
- Files: src/PowerSharp.Export.Pdf/Images/ResolutionPolicy.cs
- Done when: Effective resolution per axis is computed from the destination parallelogram; images above 1.1 × `SufficientResolution` at their largest use are downsampled to exactly that resolution with the high-quality resampler; sub-pixel images are skipped (`PS2715`); oversized images are capped (`PS2716`).
- Tests: tests/PowerSharp.Export.Pdf.Tests/Images/ResolutionPolicyTests.cs (rotated and skewed placements, threshold hysteresis, multi-use maximum, limits).

#### T27.08.06 — Color keys, interpolation and PDF/A image rules

- Status: done
- Estimate: S
- Depends on: T27.08.03, T27.04.03
- Spec: FR-PDF-151..153
- Files: src/PowerSharp.Export.Pdf/Images/ImageDictionaryPolicy.cs
- Done when: Color-key `/Mask` arrays with tolerance are written for opaque images and ignored with `PS2714` for alpha images; `/Interpolate` follows the interpolation mode except under PDF/A, where large upscales are pre-resampled; PDF/A color conversions are applied.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Images/ImageDictionaryPolicyTests.cs (mask arrays, PDF/A interpolate absence, conversion routing).

#### T27.08.07 — Vector images and metafiles as PNG

- Status: done
- Estimate: S
- Depends on: T27.07.01, T27.05.05
- Spec: FR-PDF-155, FR-PDF-156
- Files: src/PowerSharp.Export.Pdf/Images/VectorImageWriter.cs
- Done when: EMF, WMF and SVG image resources are written as interned Form XObjects of their sub-lists; with `MetafilesAsPng`, EMF and WMF are rasterized at `MetafileRasterDpi` for their placed size and embedded losslessly.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Images/VectorImageWriterTests.cs and visual scenes for EMF+ and WMF fixtures in both modes.

#### T27.08.08 — Image placement

- Status: done
- Estimate: S
- Depends on: T27.08.01
- Spec: FR-PDF-060, SR-PDF-026, RR-PDF-010
- Files: src/PowerSharp.Export.Pdf/Images/ImagePlacementWriter.cs
- Done when: `DrawImage` writes the image-space flip combined with the mapping matrix, a clip for non-unit source rectangles, and an opacity ExtGState.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Images/ImagePlacementWriterTests.cs (matrix math, source-rectangle clip) and visual scenes for cropped, rotated and flipped pictures.

### S27.09 — Font embedding

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.01, S12.01, S12.06
- Spec: FR-PDF-180..188, FR-PDF-195..201, FR-PDF-208..212
- Story: As a user exporting decks with any fonts, I want fonts embedded correctly and legally, so that PDFs look right everywhere and respect font licenses.
- Acceptance criteria:
  1. TrueType and CFF fonts embed as CIDFontType2 and CIDFontType0, subset or full, and pass veraPDF font rules.
  2. Restricted fonts are never embedded and their text still renders and extracts.
  3. One font object exists per face for the whole document.

#### T27.09.01 — Font registry and glyph accumulation

- Status: done
- Estimate: M
- Depends on: T27.01.06
- Spec: FR-PDF-186, FR-PDF-212
- Files: src/PowerSharp.Export.Pdf/Fonts/PdfFontRegistry.cs
- Done when: Fonts are interned by face identity (program hash, face index, variation coordinates) and embedding mode; glyph IDs accumulate across pages; Type 0 object numbers are allocated at first use and bodies are written at `EndDocument`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/PdfFontRegistryTests.cs (same family different files, accumulation across pages, deferred write).

#### T27.09.02 — CIDFontType2 embedding

- Status: done
- Estimate: M
- Depends on: T27.09.01
- Spec: FR-PDF-180, FR-PDF-181, FR-PDF-183, FR-PDF-184, FR-PDF-208, FR-PDF-211
- Files: src/PowerSharp.Export.Pdf/Fonts/TrueTypeEmbedder.cs
- Done when: TrueType outlines embed via the subsetter of PowerSharp.Text with glyph IDs kept, `/FontFile2`, `/CIDToGIDMap /Identity`, Identity-H encoding and Adobe-Identity-0 CIDSystemInfo; collections and variable instances embed as a single static face; subsetting failure falls back to full embedding (`PS2718`), unreadable programs to outlines (`PS2719`).
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/TrueTypeEmbedderTests.cs (subset validity by re-parsing, composite glyph closure, TTC face extraction, variable instance, failure paths).

#### T27.09.03 — CIDFontType0 embedding

- Status: done
- Estimate: L
- Depends on: T27.09.01
- Spec: FR-PDF-182, FR-PDF-183
- Files: src/PowerSharp.Export.Pdf/Fonts/CffEmbedder.cs
- Done when: CFF outlines embed as `/FontFile3 /Subtype /CIDFontType0C`, converting name-keyed CFF subsets to CID-keyed (ROS Adobe-Identity-0, FDArray, FDSelect, charset with CID equal to glyph ID); the `/OpenType` form is used only where allowed and requested by the profile policy.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/CffEmbedderTests.cs (conversion validity by re-parsing, glyph outlines identical before and after, PDF/A-1 path).

#### T27.09.04 — Widths and font descriptors

- Status: done
- Estimate: S
- Depends on: T27.09.02
- Spec: FR-PDF-187, FR-PDF-188, FR-PDF-210
- Files: src/PowerSharp.Export.Pdf/Fonts/WidthArrayBuilder.cs, src/PowerSharp.Export.Pdf/Fonts/FontDescriptorBuilder.cs
- Done when: `/W` uses consecutive and equal-width range forms with `/DW` the most frequent width (integers from `hmtx`); descriptors carry flags, box, angle, ascent, descent, cap height (fallback 70% of ascent), `StemV` from the weight table; under PDF/A-1 `WidthArrayBuilder.Partition` gives the runs a font splits into when `/W` would exceed 8,191 elements (writing the split fonts is T27.10.07).
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/WidthArrayBuilderTests.cs (compaction, DW choice, split threshold), descriptor goldens for Latin, CJK and symbol fonts.

#### T27.09.05 — Subset tags, full embedding and CIDSet

- Status: done
- Estimate: S
- Depends on: T27.09.02
- Spec: FR-PDF-184, FR-PDF-185, FR-PDF-209
- Files: src/PowerSharp.Export.Pdf/Fonts/SubsetTag.cs, src/PowerSharp.Export.Pdf/Fonts/CidSetWriter.cs
- Done when: Six-letter tags come from SHA-256 of identity and glyph set; full embedding (option or `fsType` 0x0100) omits tags; PDF/A-1 subsets carry an exact `/CIDSet`, other profiles omit it.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/SubsetTagTests.cs (determinism, distinct sets give distinct tags), CIDSet bit correctness.

#### T27.09.06 — Embedding permissions and restricted-font fallback

- Status: done
- Estimate: M
- Depends on: T27.09.02
- Spec: FR-PDF-195..197, FR-PDF-201
- Files: src/PowerSharp.Export.Pdf/Fonts/EmbeddingPermissionPolicy.cs, src/PowerSharp.Export.Pdf/Fonts/OutlineTextWriter.cs
- Done when: The `fsType` table of spec §6.9 decides embedding; restricted and bitmap-only fonts follow `Restricted` (outline paths with ActualText, raster island with invisible text in an embeddable fallback font, or `PS2717`); PDF/A, PDF/UA and WTPDF embed every font including invisible-text fonts.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/EmbeddingPermissionPolicyTests.cs (table-driven over fsType values including multi-bit legacy values) and an outline-fallback visual and text-extraction test.

#### T27.09.07 — Non-embedded common fonts for ASCII

- Status: done
- Estimate: S
- Depends on: T27.09.01
- Spec: FR-PDF-200, FR-PDF-201
- Files: src/PowerSharp.Export.Pdf/Fonts/CommonFontPolicy.cs
- Done when: When enabled and allowed, ASCII-only one-to-one runs in base-14 equivalents or `AdditionalCommonFamilies` use non-embedded simple fonts with WinAnsi encoding and `/Widths` 32–126; symbol fonts never qualify; profiles requiring embedding override with `PS2702`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/CommonFontPolicyTests.cs (qualifying and non-qualifying runs, base-14 name mapping, PDF/A override).

#### T27.09.08 — Variable faces through the static instancer

- Status: done
- Estimate: S
- Depends on: T27.09.03, T12.15.06
- Spec: FR-PDF-182, FR-PDF-183, FR-LYT-364
- Files: src/PowerSharp.Export.Pdf/Fonts/PdfFontRegistry.cs
- Done when: A run in a variable face at non-default coordinates embeds `StaticInstancer.Instantiate` of that face, cached per face and coordinates in the registry; the embedder is chosen from the instance's outline format, so a CFF2 face embeds as CIDFontType0C; widths and descriptors come from the instance.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/VariableFaceEmbeddingTests.cs embeds a gvar face and a CFF2 face at two instances each, re-parses the programs and compares outlines with `GetOutline` at the same coordinates.

### S27.10 — Text output

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.09, S03.07, S24.03
- Spec: FR-PDF-059, FR-PDF-192..194, FR-PDF-198, FR-PDF-199, FR-PDF-202..207, FR-PDF-213, SR-PDF-022, SR-PDF-027, SR-PDF-080, RR-PDF-005, RR-PDF-006, RR-PDF-013
- Story: As a user, I want text in PDFs positioned exactly as on the slide, including vertical text, synthetic styles and emoji, so that exports look identical and stay selectable.
- Acceptance criteria:
  1. Glyph positions are within 0.001 em of the display list for the text corpus.
  2. Synthetic bold and oblique, vertical text, clipping text and color emoji match the raster backend.

#### T27.10.01 — TJ positioning algorithm

- Status: done
- Estimate: M
- Depends on: T27.09.04
- Spec: FR-PDF-059, FR-PDF-203, SR-PDF-027, RR-PDF-005
- Files: src/PowerSharp.Export.Pdf/Text/GlyphRunWriter.cs, src/PowerSharp.Export.Pdf/Text/TjPositioner.cs
- Done when: Runs are written with `BT`, `Tf`, `Tm` and `TJ` per spec §6.8 using the integer `/W` widths, absolute targets and three-decimal adjustments, grouping consecutive glyphs into hex strings.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Text/TjPositionerTests.cs (error bound on 10,000-glyph justified runs, kerned runs, negative advances, zero-adjustment grouping).

#### T27.10.02 — Text matrix, vertical runs and vertical offsets

- Status: done
- Estimate: S
- Depends on: T27.10.01
- Spec: FR-PDF-194, FR-PDF-199, FR-PDF-204
- Files: src/PowerSharp.Export.Pdf/Text/TextMatrixBuilder.cs
- Done when: `Tm` uses the flipped form with skew for oblique; vertical runs use one rotated `Tm` per glyph with Identity-H; vertical offset changes start a new `Tm`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Text/TextMatrixBuilderTests.cs and visual scenes for vertical CJK text, superscripts and italic simulation.

#### T27.10.03 — Rendering modes, synthetic bold and glyph clipping

- Status: done
- Estimate: S
- Depends on: T27.10.01
- Spec: FR-PDF-198, FR-PDF-206, FR-PDF-207, FR-PDF-213, SR-PDF-022, RR-PDF-006
- Files: src/PowerSharp.Export.Pdf/Text/TextRenderModeWriter.cs
- Done when: Modes 0, 1, 2, 3 and 7 are chosen per run; synthetic bold uses mode 2 with round joins and the run's stroke width; `PushClipGlyphs` writes a mode 7 text object inside `q`; fully transparent unstroked runs use mode 3.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Text/TextRenderModeWriterTests.cs and visual scenes for outlined text, bold simulation and picture-filled text.

#### T27.10.04 — Outline fallback and .notdef handling

- Status: done
- Estimate: S
- Depends on: T27.10.01, T27.09.06
- Spec: FR-PDF-192, FR-PDF-197, RR-PDF-013
- Files: src/PowerSharp.Export.Pdf/Text/GlyphOutlineFallback.cs
- Done when: Glyph 0 under PDF/A-2, 3, 4 and PDF/UA and restricted fonts are drawn as outline paths with the run's paints, structure tag and ActualText.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Text/GlyphOutlineFallbackTests.cs (no `.notdef` in text operators, extraction through ActualText, visual identity).

#### T27.10.05 — Color glyphs

- Status: done
- Estimate: M
- Depends on: T27.10.04
- Spec: FR-PDF-202
- Files: src/PowerSharp.Export.Pdf/Text/ColorGlyphWriter.cs
- Done when: COLR v0 layers, COLR v1 paint graphs (through PowerSharp.Text conversion), CBDT and sbix bitmaps are drawn per spec §6.10 with ActualText; `ColorGlyphs = false` uses monochrome outlines with text operators.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Text/ColorGlyphWriterTests.cs and visual scenes with emoji from COLR and CBDT fixture fonts.

#### T27.10.06 — Synthetic style rendering modes

- Status: done
- Estimate: S
- Depends on: T27.10.03, T27.05.05
- Spec: FR-PDF-205
- Files: src/PowerSharp.Export.Pdf/Text/SyntheticStylePolicy.cs
- Done when: `Outlines` draws synthetic bold and oblique runs as outline paths with ActualText, and `Raster` as raster islands with invisible text.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Text/SyntheticStylePolicyTests.cs (mode selection, extraction in each mode).

#### T27.10.07 — PDF/A-1 font splitting

- Status: done
- Estimate: S
- Depends on: T27.09.04, T27.10.01
- Spec: FR-PDF-210
- Files: src/PowerSharp.Export.Pdf/Fonts/PdfFontRegistry.cs
- Done when: Under PDF/A-1 a font whose `/W` would exceed 8,191 elements is written as one Type 0 font per run of `WidthArrayBuilder.Partition`, each with its own subset, widths and descriptor, and the text writer selects the font of each glyph's run.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/PdfA1FontSplitTests.cs renders a run over more glyphs than one font allows and checks every `/W` stays within the limit and the text extracts in order.

#### T27.10.08 — Raster islands for restricted fonts

- Status: done
- Estimate: S
- Depends on: T27.09.06, S25.06, S27.08
- Spec: FR-PDF-196, FR-PDF-197
- Files: src/PowerSharp.Export.Pdf/Fonts/RestrictedRunRasterizer.cs
- Done when: Under `Restricted = Raster` a run in a font that may not be embedded is drawn as a raster island image with invisible text (render mode 3) in the embeddable fallback font chosen by `EmbeddingPermissionPolicy`, implementing `IRestrictedRunRasterizer`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Fonts/RestrictedRunRasterizerTests.cs compares the island with the rendered run (SSIM of at least 0.995, RR-PDF-013) and extracts the invisible text.

### S27.11 — Unicode mapping and text extraction

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.10, S12.03
- Spec: FR-PDF-189..191, FR-PDF-193, TR-PDF-024
- Story: As a user searching and copying text from exported PDFs, I want extraction to return the original text in logical order for every script, so that exports are searchable, accessible and PDF/A-2u compliant.
- Acceptance criteria:
  1. TR-PDF-024 reaches 99.5% character accuracy on the multilingual corpus, including ligatures, Indic clusters, Arabic and emoji.
  2. Every glyph shown with text operators has a Unicode mapping under level u, level a and PDF/UA.

#### T27.11.01 — ToUnicode CMap builder

- Status: done
- Estimate: M
- Depends on: T27.10.01
- Spec: FR-PDF-189
- Files: src/PowerSharp.Export.Pdf/Text/ToUnicodeBuilder.cs
- Done when: Cluster maps feed per-font mappings per spec §6.9 steps 1–4 and the CMap is written with codespace, `bfrange` and `bfchar` blocks of at most 100 entries and UTF-16BE values with surrogate pairs.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Text/ToUnicodeBuilderTests.cs (ligatures, multi-glyph clusters, supplementary planes, block splitting, golden CMap text).

#### T27.11.02 — ActualText spans

- Status: done
- Estimate: M
- Depends on: T27.11.01
- Spec: FR-PDF-190, FR-PDF-193
- Files: src/PowerSharp.Export.Pdf/Text/ActualTextPlanner.cs
- Done when: Conflicting glyph mappings, multi-glyph clusters and right-to-left runs (when enabled or tagged) are wrapped in `/Span << /ActualText >>` sequences around whole text objects with logical-order text.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Text/ActualTextPlannerTests.cs (conflict detection, RTL logical text, nesting with structure tags).

#### T27.11.03 — Unmapped glyphs and extraction suite

- Status: done
- Estimate: M
- Depends on: T27.11.02
- Spec: FR-PDF-191, TR-PDF-024
- Files: src/PowerSharp.Export.Pdf/Text/UnmappedGlyphPolicy.cs, tests/PowerSharp.Conformance/Pdf/TextExtractionTests.cs
- Done when: Unmapped glyphs map to cluster text or U+FFFD and get ActualText under level u, level a, PDF/UA and WTPDF; the extraction suite runs over the multilingual corpus with an independent extractor and the parser of chapter 31.
- Tests: tests/PowerSharp.Conformance/Pdf/TextExtractionTests.cs (per-script accuracy ≥ 99.5%, reported per corpus file).

### S27.12 — Links and destinations

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.03
- Spec: FR-PDF-064, FR-PDF-230..239, SR-PDF-031, SR-PDF-090
- Story: As a reader of an exported deck, I want hyperlinks, slide jumps and navigation buttons to work in the PDF, so that interactive decks stay usable.
- Acceptance criteria:
  1. URL, e-mail, slide-jump and next/previous/first/last links work in the viewer set.
  2. Dangerous schemes and links to unexported slides are dropped with diagnostics.

#### T27.12.01 — Link annotations

- Status: done
- Estimate: S
- Depends on: T27.01.08
- Spec: FR-PDF-064, FR-PDF-230, FR-PDF-236, FR-PDF-304, SR-PDF-031
- Files: src/PowerSharp.Export.Pdf/Navigation/LinkAnnotationWriter.cs
- Done when: Each `Link` command produces an annotation with `/Rect` in default user space, `/Border [0 0 0]`, `/F 4` and no appearance dictionary; zero-area regions are dropped with `PS2723`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/LinkAnnotationWriterTests.cs (rect transform under rotation and page flip, flags, zero-area case).

#### T27.12.02 — URI and e-mail actions

- Status: done
- Estimate: S
- Depends on: T27.12.01
- Spec: FR-PDF-231, FR-PDF-234
- Files: src/PowerSharp.Export.Pdf/Navigation/UriActionWriter.cs
- Done when: URIs are converted from IRIs with percent-encoding; `javascript:`, `vbscript:` and `data:` are dropped with `PS2720`; `file:` and relative URIs are kept; e-mail targets become `mailto:` URIs with encoded subject.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/UriActionWriterTests.cs (IRI with non-ASCII host and path, each forbidden scheme with mixed case and leading whitespace, mailto encoding).

#### T27.12.03 — Slide jumps and named actions

- Status: done
- Estimate: S
- Depends on: T27.12.01, T27.03.05
- Spec: FR-PDF-232, FR-PDF-233
- Files: src/PowerSharp.Export.Pdf/Navigation/DestinationResolver.cs
- Done when: Slide targets resolve to the page showing the slide in the current layout as `[page /Fit]`; unexported targets are dropped with `PS2721`; NextPage, PreviousPage, FirstPage and LastPage become named actions; EndShow is dropped with `PS2722`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/DestinationResolverTests.cs (slides, notes and handout layouts; hidden targets).

#### T27.12.04 — Quad points and named destinations

- Status: done
- Estimate: S
- Depends on: T27.12.03
- Spec: FR-PDF-235, FR-PDF-239
- Files: src/PowerSharp.Export.Pdf/Navigation/QuadPointsBuilder.cs, src/PowerSharp.Export.Pdf/Navigation/NamedDestinationWriter.cs
- Done when: Non-rectangular regions get `/QuadPoints` from PDF 1.6 on (never for PDF/A-1); `NamedDestinations` writes a `/Dests` name tree with `slide-<sldId>` keys in byte order.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/QuadPointsTests.cs, NamedDestinationWriterTests.cs (ordering of `slide-1000` before `slide-257`).

### S27.13 — Outline, page labels and viewer settings

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.03, S07.03
- Spec: FR-PDF-250..264, FR-PDF-443
- Story: As a reader, I want bookmarks for sections and slides, page labels matching slide numbers and sensible opening behaviour, so that long decks are easy to navigate.
- Acceptance criteria:
  1. The outline mirrors sections and slide titles, including for notes and handout layouts.
  2. Page labels equal slide numbers for any selection.

#### T27.13.01 — Slide outline

- Status: done
- Estimate: S
- Depends on: T27.03.05
- Spec: FR-PDF-250, FR-PDF-252
- Files: src/PowerSharp.Export.Pdf/Navigation/OutlineBuilder.cs
- Done when: One item per exported slide with folded, trimmed, 255-character titles or the formatted fallback; items carry the linked-list keys, `/Count` sign per `OutlineOpen` and `[page /Fit]` destinations.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/OutlineBuilderTests.cs (multi-line titles, empty titles, open and closed counts).

#### T27.13.02 — Sections and layout-aware destinations

- Status: done
- Estimate: S
- Depends on: T27.13.01
- Spec: FR-PDF-251, FR-PDF-253
- Files: src/PowerSharp.Export.Pdf/Navigation/OutlineBuilder.cs
- Done when: `SectionsAndSlides` builds section parents in deck order without empty sections; destinations point to notes pages or handout pages that show each slide.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/SectionOutlineTests.cs (sections with hidden-only slides, decks without sections, handout of six per page).

#### T27.13.03 — Page labels

- Status: done
- Estimate: S
- Depends on: T27.03.05, T27.01.06
- Spec: FR-PDF-260..262
- Files: src/PowerSharp.Export.Pdf/Navigation/PageLabelBuilder.cs
- Done when: Decimal ranges follow slide numbers including the first-slide-number offset and discontinuities; notes pages use slide numbers; handout pages use the `Handout ` prefix; redundant labels are omitted.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/PageLabelBuilderTests.cs (selection `3,4,7`, first slide number 0 and 5, handouts).

#### T27.13.04 — Viewer preferences, page mode and open action

- Status: done
- Estimate: XS
- Depends on: T27.13.01
- Spec: FR-PDF-254, FR-PDF-255, FR-PDF-263
- Files: src/PowerSharp.Export.Pdf/Navigation/ViewerSettingsWriter.cs
- Done when: `/PageMode` follows `Auto` or the explicit value; `/ViewerPreferences << /DisplayDocTitle true >>` is written when enabled or forced; slide layouts set `/OpenAction [first /Fit]` and `/PageLayout /SinglePage`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/ViewerSettingsWriterTests.cs.

#### T27.13.05 — Page transitions

- Status: done
- Milestone: M4
- Priority: P2
- Estimate: S
- Depends on: T27.13.04, S20.02
- Spec: FR-PDF-264
- Files: src/PowerSharp.Export.Pdf/Navigation/PageTransitionWriter.cs
- Done when: With `PageTransitions` outside PDF/A, slide transitions map to `/Trans` per the table of spec §6.15 with `/D`, and advance-after times to `/Dur`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/PageTransitionWriterTests.cs (table-driven over every mapped transition and the fallback, PDF/A suppression).

### S27.14 — Document metadata

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.01, S07.05
- Spec: FR-PDF-270..281, FR-PDF-286, SR-PDF-004..006, SR-PDF-008
- Story: As a compliance engineer, I want accurate, consistent metadata in the information dictionary and XMP, so that archives and search systems index exported decks correctly.
- Acceptance criteria:
  1. Information dictionary and XMP agree under veraPDF's consistency rules.
  2. No date is invented; the clock is never read for metadata.

#### T27.14.01 — Information dictionary

- Status: done
- Estimate: S
- Depends on: T27.01.06
- Spec: FR-PDF-270, FR-PDF-275, FR-PDF-276, SR-PDF-004
- Files: src/PowerSharp.Export.Pdf/Metadata/InfoDictionaryWriter.cs
- Done when: Keys map from options or document properties, empty values are omitted, dates come only from options or properties, and the producer default carries the informational version without build metadata.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Metadata/InfoDictionaryWriterTests.cs (property mapping, missing dates, a recording TimeProvider that must not be called).

#### T27.14.02 — XMP packet writer

- Status: done
- Estimate: M
- Depends on: T27.14.01
- Spec: FR-PDF-272..274, FR-PDF-280, FR-PDF-281, SR-PDF-005, SR-PDF-008
- Files: src/PowerSharp.Export.Pdf/Metadata/XmpWriter.cs
- Done when: An unfiltered XMP stream with fixed prefixes and property order carries the Dublin Core, PDF, XMP basic, media management and paged-text properties, identification schemas and declarations; disallowed XML characters are removed with `PS2725`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Metadata/XmpWriterTests.cs (golden packet, XML well-formedness, consistency with the information dictionary, control-character removal).

#### T27.14.03 — Document identifiers, custom properties and extension schemas

- Status: done
- Estimate: S
- Depends on: T27.14.02, T27.01.05
- Spec: FR-PDF-278, FR-PDF-279, FR-PDF-299
- Files: src/PowerSharp.Export.Pdf/Metadata/XmpIdentifiers.cs, src/PowerSharp.Export.Pdf/Metadata/CustomPropertyWriter.cs
- Done when: `DocumentID` and `InstanceID` are name-based UUIDs per spec; custom properties are written to the information dictionary and the PowerSharp custom schema with PDF/A extension schema declarations for parts 1–3.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Metadata/XmpIdentifiersTests.cs (determinism, stability across re-exports), custom-property veraPDF fixture.

#### T27.14.04 — Language and PDF 2.0 metadata rules

- Status: done
- Estimate: S
- Depends on: T27.14.02
- Spec: FR-PDF-271, FR-PDF-277, SR-PDF-006
- Files: src/PowerSharp.Export.Pdf/Metadata/LanguageResolver.cs, src/PowerSharp.Export.Pdf/Metadata/InfoDictionaryWriter.cs
- Done when: `/Lang` resolves from options or the deck default language; accessibility profiles without a language fail with `PS2724`; PDF 2.0 writes only date keys and PDF/A-4 at most `/ModDate` in the information dictionary.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Metadata/LanguageResolverTests.cs, PDF 2.0 information-dictionary tests.

#### T27.14.05 — Export extension hook

- Status: done
- Estimate: S
- Depends on: T27.14.02
- Spec: FR-PDF-286
- Files: src/PowerSharp.Export.Pdf/IPdfExportExtension.cs, src/PowerSharp.Export.Pdf/PdfExtensionContext.cs
- Done when: The hook is called once before metadata is written; it can add associated files and XMP properties only; additions forbidden by the profile fail with `PS2726`; the content digest covers the bytes written so far.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Metadata/ExtensionHookTests.cs (single call, allowed and forbidden additions per profile).

### S27.15 — PDF/A-1, PDF/A-2 and PDF/A-3

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.05, S27.08, S27.09, S27.11, S27.14
- Spec: FR-PDF-290..305, FR-PDF-102, SR-PDF-007, RR-PDF-014, TR-PDF-020
- Story: As a compliance engineer, I want PDF/A output that passes veraPDF with zero findings, so that exported decks can be archived under regulation.
- Acceptance criteria:
  1. veraPDF reports zero failed rules for 1a, 1b, 2a, 2b, 2u, 3a, 3b and 3u exports of the conformance corpus.
  2. PDF/A-1 pages with transparency are flattened and match the PDF/A-2b rendering (RR-PDF-014).
  3. PDF/A-3 exports carry associated files from the extension hook; OLE payloads join them once the OLE model exists (T27.19.02, M4).

#### T27.15.01 — Profile constraints and identification

- Status: done
- Estimate: M
- Depends on: T27.03.03, T27.14.02
- Spec: FR-PDF-290..293, FR-PDF-299, FR-PDF-305, SR-PDF-008
- Files: src/PowerSharp.Export.Pdf/Profiles/PdfAProfile.cs
- Done when: PDF/A parts force their version, embedding, XMP, output intent and no encryption; level a forces tagging and Unicode mapping, level u forces Unicode mapping; identification is written; the writer refuses to claim conformance when any profile rule was not met.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/PdfAProfileTests.cs (forced settings per part and level, refusal path).

#### T27.15.02 — Output intent

- Status: done
- Estimate: XS
- Depends on: T27.04.04
- Spec: FR-PDF-300, SR-PDF-007
- Files: src/PowerSharp.Export.Pdf/Profiles/OutputIntentWriter.cs
- Done when: Every PDF/A file has one `GTS_PDFA1` output intent with the generated sRGB profile.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/OutputIntentWriterTests.cs.

#### T27.15.03 — Transparency flattening for PDF/A-1

- Status: done
- Estimate: L
- Depends on: T27.05.05
- Spec: FR-PDF-102, FR-PDF-291, RR-PDF-014
- Files: src/PowerSharp.Export.Pdf/Profiles/TransparencyFlattener.cs
- Done when: The algorithm of spec §6.7 marks transparent nodes, merges regions, renders opaque islands up to the last transparent node per region and keeps later content vector and earlier text extractable; binary-alpha images use explicit masks.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/TransparencyFlattenerTests.cs (region merging, whole-page fallback, invisible text) and RR-PDF-014 visual comparisons.

#### T27.15.04 — Forbidden constructs and implementation limits

- Status: done
- Estimate: M
- Depends on: T27.15.01
- Spec: FR-PDF-043, FR-PDF-066, FR-PDF-291, FR-PDF-302..304
- Files: src/PowerSharp.Export.Pdf/Profiles/PdfAConstraintChecker.cs
- Done when: A writer-side checker guarantees no forbidden actions, keys, filters or post-1.4 features in PDF/A-1, enforces implementation limits with clamping or `PS2706`, and verifies annotation flags; violations in Debug builds throw.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/PdfAConstraintCheckerTests.cs (each forbidden construct injected through a test hook is caught).

#### T27.15.05 — Associated-file writer

- Status: done
- Estimate: M
- Depends on: T27.15.01
- Spec: FR-PDF-286, FR-PDF-296, FR-PDF-442
- Files: src/PowerSharp.Export.Pdf/Attachments/AssociatedFileWriter.cs, src/PowerSharp.Export.Pdf/Attachments/AssociatedFilePayload.cs, src/PowerSharp.Export.Pdf/Attachments/OleMediaTypes.cs
- Done when: Payload descriptors (name, media type, data, relationship, description, pages) are written per spec §6.14 (file specification, embedded file stream with media type and parameters, name-collision suffixes, deduplication by content, `/EmbeddedFiles` name tree, catalog and page `/AF`), with the profile deciding whether embedding is allowed (other parts ignore `EmbedOleData` with `PS2702`); the writer serves the extension hook, MathML files and OLE payloads (wired in T27.19.02).
- Tests: tests/PowerSharp.Export.Pdf.Tests/Attachments/AssociatedFileWriterTests.cs (ProgID media-type table, name collisions, page `/AF` lists, profile refusal paths).

#### T27.15.06 — veraPDF CI job for PDF/A-1 to PDF/A-3

- Status: todo
- Estimate: M
- Depends on: T27.15.03, T27.15.05
- Spec: TR-PDF-020, TR-PDF-030
- Files: tests/PowerSharp.Conformance/Pdf/VeraPdfTests.cs, .github/workflows/nightly.yml
- Done when: The nightly workflow exports the conformance corpus in every PDF/A-1–3 level, runs veraPDF with the matching flavour and fails on any failed rule, attaching the reports.
- Tests: The CI job itself; a deliberately non-conforming fixture (embedding disabled through a test hook) shows a failure.

### S27.16 — Tagged PDF and PDF/UA-1

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.10, S27.12, S24.01
- Spec: FR-PDF-062, FR-PDF-063, FR-PDF-237, FR-PDF-238, FR-PDF-330..341, FR-PDF-345..348, SR-PDF-029, SR-PDF-030, SR-PDF-100, TR-PDF-021
- Story: As a reader using assistive technology, I want exported PDFs tagged with correct structure, reading order, alternate text and language, so that decks are accessible and pass PDF/UA-1.
- Acceptance criteria:
  1. Tagged exports pass veraPDF PDF/UA-1 with zero failed rules and every automated Matterhorn checkpoint fixture.
  2. Missing alternate text, unknown language and skipped headings fail the export under accessibility profiles with actionable codes.

#### T27.16.01 — Structure tree builder

- Status: done
- Estimate: M
- Depends on: T27.01.08
- Spec: FR-PDF-330..333, FR-PDF-348
- Files: src/PowerSharp.Export.Pdf/Structure/PdfStructureBuilder.cs, src/PowerSharp.Export.Pdf/Structure/ParentTreeWriter.cs
- Done when: Tags build elements on a stack under one Document root; content segments get page-unique MCIDs; the parent tree maps `StructParents` keys to MCID arrays; Debug checks verify MCID references and `/Pg`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Structure/PdfStructureBuilderTests.cs (nesting, MCID allocation, parent-tree contents, reading order preserved).

#### T27.16.02 — Marked content and artifacts

- Status: done
- Estimate: S
- Depends on: T27.16.01
- Spec: FR-PDF-062, FR-PDF-063, FR-PDF-065, FR-PDF-340, SR-PDF-029, SR-PDF-030
- Files: src/PowerSharp.Export.Pdf/Structure/MarkedContentWriter.cs
- Done when: Tags become `BDC` with `/MCID` around whole text objects; artifacts become `/Artifact` sequences of the right type; untagged content under PDF/UA is wrapped as a Layout artifact with `PS2730`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Structure/MarkedContentWriterTests.cs (balancing, artifact types, untagged wrapping).

#### T27.16.03 — Structure attributes

- Status: done
- Estimate: M
- Depends on: T27.16.01
- Spec: FR-PDF-334, FR-PDF-335, FR-PDF-337, FR-PDF-338, FR-PDF-347, SR-PDF-100
- Files: src/PowerSharp.Export.Pdf/Structure/StructureAttributeWriter.cs
- Done when: Roles map per the role table; `/Alt`, `/ActualText`, `/Lang`, `/T`, Layout `/BBox`, Table `/Scope`, `/RowSpan`, `/ColSpan` and List `/ListNumbering` are written from tag attributes; language spans are added where languages differ.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Structure/StructureAttributeWriterTests.cs (each attribute kind, bullet-to-numbering mapping table).

#### T27.16.04 — Annotations in the structure tree

- Status: done
- Estimate: S
- Depends on: T27.16.01, T27.12.01
- Spec: FR-PDF-237, FR-PDF-238
- Files: src/PowerSharp.Export.Pdf/Structure/AnnotationStructureWriter.cs
- Done when: Link annotations get `/StructParent`, Link elements with marked content and an OBJR, `/Contents` from the screen tip or link text, structure-ordered `/Annots` and `/Tabs /S`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Structure/AnnotationStructureWriterTests.cs.

#### T27.16.05 — PDF/UA-1 identification and checks

- Status: done
- Estimate: M
- Depends on: T27.16.03, T27.14.04
- Spec: FR-PDF-336, FR-PDF-339, FR-PDF-341, FR-PDF-369
- Files: src/PowerSharp.Export.Pdf/Profiles/PdfUaProfile.cs
- Done when: PDF/UA-1 writes identification, `dc:title` and `DisplayDocTitle`; Figures and Formulas without alternate text fail with `PS2728` listing refs; skipped heading levels fail with `PS2729`; encryption forces the accessibility permission.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/PdfUaProfileTests.cs (each failure path, identification packet).

#### T27.16.06 — Notes and handout page tagging

- Status: done
- Estimate: S
- Depends on: T27.16.03
- Spec: FR-PDF-345, FR-PDF-346
- Files: src/PowerSharp.Export.Pdf/Structure/LayoutPageTagging.cs
- Done when: Slide images on notes and handout pages are Figures with the slide title as alternate text; notes text is wrapped per `TagNotesAsAside`; handout headers, footers and numbers are artifacts.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Structure/LayoutPageTaggingTests.cs and a PDF/UA-1 veraPDF fixture for each layout.

#### T27.16.07 — PDF/UA-1 conformance job

- Status: todo
- Estimate: M
- Depends on: T27.16.05, T27.16.06
- Spec: TR-PDF-020, TR-PDF-021
- Files: tests/PowerSharp.Conformance/Pdf/PdfUaTests.cs (the decks are built in code)
- Done when: Fixture decks cover every automated Matterhorn checkpoint; the nightly job runs veraPDF PDF/UA-1 on them and on the conformance corpus with zero failed rules.
- Tests: The conformance tests themselves; one deck per checkpoint, built in code by PdfUaTests.cs, with a recorded expected result.

### S27.17 — PDF 2.0, PDF/A-4, PDF/UA-2 and WTPDF

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T27.15.02, T27.15.03, T27.15.04, T27.15.05, T27.16.02, T27.16.04, T27.16.05, T27.16.06
- Spec: FR-PDF-297, FR-PDF-298, FR-PDF-342..344, FR-PDF-440..443, TR-PDF-020
- Story: As a compliance engineer following the latest standards, I want PDF 2.0 output with PDF/A-4, PDF/UA-2 and WTPDF, so that exports meet current archival and accessibility rules.
- Acceptance criteria:
  1. veraPDF reports zero failed rules for PDF/A-4, 4f, 4e, PDF/UA-2 and WTPDF exports of the conformance corpus.
  2. Formulas carry MathML associated files in tagged PDF 2.0 output.

#### T27.17.01 — PDF 2.0 writer mode

- Status: done
- Estimate: M
- Depends on: T27.03.03
- Spec: FR-PDF-440, FR-PDF-443
- Files: src/PowerSharp.Export.Pdf/Profiles/Pdf20Mode.cs
- Done when: PDF 2.0 output writes the 2.0 header, date form and metadata rules and never writes deprecated constructs; every other writer component consults the mode where behaviour differs.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/Pdf20ModeTests.cs (deprecated constructs absent on the conformance scenes).

#### T27.17.02 — PDF 2.0 structure namespace

- Status: done
- Estimate: S
- Depends on: T27.17.01, T27.16.03
- Spec: FR-PDF-334, FR-PDF-441
- Files: src/PowerSharp.Export.Pdf/Structure/StructureNamespaceWriter.cs
- Done when: Tagged PDF 2.0 output declares the namespace, sets `/NS` on every element and substitutes FENote for Note.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Structure/StructureNamespaceWriterTests.cs.

#### T27.17.03 — PDF/A-4, 4f and 4e

- Status: done
- Estimate: M
- Depends on: T27.17.01, T27.15.05
- Spec: FR-PDF-290, FR-PDF-292, FR-PDF-296..298
- Files: src/PowerSharp.Export.Pdf/Profiles/PdfA4Profile.cs
- Done when: PDF/A-4 identification with `pdfaid:rev`, 4f associated files, 4f without files written as 4 with `PS2702`, and 4e identification work.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/PdfA4ProfileTests.cs.

#### T27.17.04 — PDF/UA-2 and WTPDF declarations

- Status: done
- Estimate: S
- Depends on: T27.17.02, T27.16.05
- Spec: FR-PDF-342, FR-PDF-343
- Files: src/PowerSharp.Export.Pdf/Profiles/PdfUa2Profile.cs
- Done when: PDF/UA-2 identification with revision 2024 and WTPDF accessibility and reuse declarations are written, and WTPDF forces PDF 2.0 tagging.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Profiles/PdfUa2ProfileTests.cs (XMP packets for each WTPDF level).

#### T27.17.05 — MathML associated files

- Status: done
- Estimate: S
- Depends on: T27.17.02, T27.15.05
- Spec: FR-PDF-344, FR-PDF-442
- Files: src/PowerSharp.Export.Pdf/Structure/MathMlAssociatedFiles.cs
- Done when: Formula elements whose tag carries MathML get an `/AF` embedded file with `/AFRelationship /Supplement` and media type `application/mathml+xml`; formulas without MathML emit `PS2727`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Structure/MathMlAssociatedFilesTests.cs (embedded MathML equals the tag payload).

#### T27.17.06 — veraPDF job for PDF 2.0 profiles

- Status: todo
- Estimate: S
- Depends on: T27.17.03, T27.17.04, T27.17.05
- Spec: TR-PDF-020
- Files: tests/PowerSharp.Conformance/Pdf/VeraPdfTests.cs, .github/workflows/nightly.yml
- Done when: The nightly job also validates PDF/A-4, 4f, 4e, PDF/UA-2 and WTPDF exports with zero failed rules.
- Tests: The CI job; reports attached as artifacts.

### S27.18 — Encryption

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.01, S12.03
- Spec: FR-PDF-360..379, SR-PDF-009, SR-PDF-110, TR-PDF-022
- Story: As a compliance engineer, I want password protection and permissions with modern AES-256 by default and legacy algorithms when needed, so that sensitive decks are protected and still open in older viewers.
- Acceptance criteria:
  1. All four algorithms open with both passwords in qpdf and the chapter 31 parser.
  2. Each permission bit is set exactly as requested.
  3. No password appears in diagnostics, exceptions or results.

#### T27.18.01 — RC4 and revision 2–3 algorithms

- Status: done
- Estimate: M
- Depends on: T27.01.02
- Spec: FR-PDF-360, FR-PDF-363, FR-PDF-365, FR-PDF-372
- Files: src/PowerSharp.Export.Pdf/Security/Rc4.cs, src/PowerSharp.Export.Pdf/Security/StandardSecurityR2R4.cs
- Done when: A managed RC4 exists; padding, `/O`, `/U` and file-key algorithms for revisions 2 and 3 are implemented with PDFDocEncoding passwords and `PS2731` rejection.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Security/StandardSecurityR2R4Tests.cs (RC4 test vectors, known-answer `/O` and `/U` values for fixed IDs and passwords).

#### T27.18.02 — AES-128 crypt filters (revision 4)

- Status: done
- Estimate: S
- Depends on: T27.18.01
- Spec: FR-PDF-360, FR-PDF-363, FR-PDF-370
- Files: src/PowerSharp.Export.Pdf/Security/StandardSecurityR2R4.cs, src/PowerSharp.Export.Pdf/Security/AesCbc.cs
- Done when: Revision 4 writes `/CF << /StdCF << /CFM /AESV2 /Length 16 >> >>` with `/StmF` and `/StrF`; per-object keys include `sAlT`; data uses AES-128-CBC with a random IV and PKCS#7 padding.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Security/Aes128Tests.cs (known-answer per-object keys, decrypt round-trip).

#### T27.18.03 — AES-256 revision 6

- Status: done
- Estimate: M
- Depends on: T27.18.02
- Spec: FR-PDF-360, FR-PDF-364, FR-PDF-365, FR-PDF-370
- Files: src/PowerSharp.Export.Pdf/Security/StandardSecurityR6.cs, src/PowerSharp.Export.Pdf/Security/SaslPrep.cs
- Done when: Random file keys and salts, `/U`, `/UE`, `/O`, `/OE`, `/Perms` and the algorithm 2.B hash are implemented; passwords are prepared with SASLprep and truncated to 127 bytes.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Security/StandardSecurityR6Tests.cs (known-answer values with a deterministic random source, SASLprep mapping and prohibited characters).

#### T27.18.04 — Permissions and policy

- Status: done
- Estimate: S
- Depends on: T27.18.01
- Spec: FR-PDF-366..369, FR-PDF-378, SR-PDF-110
- Files: src/PowerSharp.Export.Pdf/Security/PermissionPolicy.cs
- Done when: `/P` is computed for revision 2 and 3–6; random owner passwords replace null; equal passwords warn `PS2732`; revision 2 ignored flags emit `PS2733`; high-quality without print warns `PS2734`; accessibility profiles force bit 10; RC4 warns `PS2736`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Security/PermissionPolicyTests.cs (table over every flag combination per revision).

#### T27.18.05 — Encryption hook in the writer core

- Status: done
- Estimate: M
- Depends on: T27.18.03, T27.01.04
- Spec: FR-PDF-361, FR-PDF-362, FR-PDF-371, FR-PDF-373..377, FR-PDF-379, SR-PDF-009
- Files: src/PowerSharp.Export.Pdf/Security/PdfSecurityHandler.cs, src/PowerSharp.Export.Pdf/Writer/PdfObjectWriter.cs
- Done when: Strings and streams are encrypted after compression and before `/Length`; exclusions (IDs, encryption dictionary, xref streams, signature contents, objects inside object streams) hold; XMP uses the Identity filter when metadata is not encrypted; versions are raised or conflicts rejected; the platform check emits `PS2735`; passwords never reach diagnostics.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Security/PdfSecurityHandlerTests.cs (exclusion list, metadata filter, version raise, redaction scan of all diagnostics).

#### T27.18.06 — Encryption interoperability suite

- Status: done
- Estimate: S
- Depends on: T27.18.05
- Spec: TR-PDF-022
- Files: tests/PowerSharp.Export.Pdf.Tests/Security/EncryptionInteropTests.cs (beside the internal writer until the public export options of S27.03 exist), .github/workflows/ci.yml
- Done when: Exports with each algorithm and permission set are decrypted with qpdf using user and owner passwords, and permissions are read back; the chapter 31 parser half is T31.05.07.
- Tests: The interop tests themselves on Tier 1 CI legs.

### S27.19 — Layout pages, OLE data, media and comments

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S27.03, S27.14, S07.04
- Spec: FR-PDF-400..406
- Story: As a presenter, I want notes, handout and comment pages, embedded documents and comments carried into the PDF, so that the export serves as a complete handout.
- Acceptance criteria:
  1. Notes, handout (1, 2, 3, 4, 6, 9 per page) and comment layouts export with the page sizes scene construction produces.
  2. OLE payloads are embedded once each outside PDF/A when requested.
  3. Comments appear as Text annotations when enabled.

#### T27.19.01 — Layout page integration tests

- Status: done
- Estimate: S
- Depends on: T27.03.05
- Spec: FR-PDF-400, FR-PDF-401
- Files: tests/PowerSharp.Export.Pdf.Tests/Layouts/LayoutPageExportTests.cs
- Done when: Tests export notes, every handout arrangement and both comment positions, and check page sizes, page order and that ink and ligature settings reach scene construction unchanged.
- Tests: The layout export tests (structure of each layout; visual baselines come with the visual test project).

#### T27.19.02 — OLE payloads as embedded and associated files

- Status: done
- Milestone: M4
- Estimate: S
- Depends on: T27.15.05, S15.08
- Spec: FR-PDF-295, FR-PDF-403
- Files: src/PowerSharp.Export.Pdf/Attachments/EmbeddedFilesWriter.cs
- Done when: OLE payloads from the OLE model are mapped to payload descriptors (ProgID media types and names of spec §6.14) and written by the associated-file writer: once each in `/EmbeddedFiles` outside PDF/A (also as associated files for PDF 2.0), and as associated files with catalog and page `/AF` for PDF/A-3 and PDF/A-4f.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Attachments/EmbeddedFilesWriterTests.cs (dedupe, names, PDF 1.7 and 2.0 forms).

#### T27.19.03 — Media posters

- Status: done
- Milestone: M4
- Estimate: XS
- Depends on: T27.03.06, S15.01
- Spec: FR-PDF-402
- Files: src/PowerSharp.Export.Pdf/PdfMediaPolicy.cs
- Done when: Media frames draw only their poster or placeholder, no media bytes are written, and `PS2737` is emitted once per export.
- Tests: tests/PowerSharp.Export.Pdf.Tests/PdfMediaPolicyTests.cs (file contains no media stream; single diagnostic).

#### T27.19.04 — File attachment annotations

- Status: done
- Milestone: M4
- Priority: P2
- Estimate: S
- Depends on: T27.19.02
- Spec: FR-PDF-404
- Files: src/PowerSharp.Export.Pdf/Attachments/FileAttachmentAnnotationWriter.cs
- Done when: With `FileAttachmentAnnotations`, each OLE frame gets a `/FileAttachment` annotation with `/FS`, `/Contents`, `/Name /Paperclip` and an appearance stream.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Attachments/FileAttachmentAnnotationWriterTests.cs (PDF/A-3 veraPDF fixture passes).

#### T27.19.05 — Comments as annotations

- Status: done
- Estimate: M
- Depends on: T27.12.01, T27.16.04
- Spec: FR-PDF-405
- Files: src/PowerSharp.Export.Pdf/Navigation/CommentAnnotationWriter.cs
- Done when: With `CommentsAsAnnotations`, each slide comment (with replies) becomes a `/Text` annotation with author, date, `/Name /Comment`, print flag and appearance stream, tagged as `Annot` when tagging is on.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Navigation/CommentAnnotationWriterTests.cs (legacy and modern comments, replies, PDF/UA-1 veraPDF fixture).

#### T27.19.06 — Page per build step

- Status: done
- Milestone: M4
- Priority: P2
- Estimate: M
- Depends on: T27.03.05, T27.16.01, S20.03
- Spec: FR-PDF-406
- Files: src/PowerSharp.Export.Pdf/Layouts/BuildStepPages.cs
- Done when: With `PagePerBuildStep`, each slide yields one page per settled step state from the timeline engine, sharing page label and outline entry, with structure tags only on the last step page and earlier step pages written as artifacts.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Layouts/BuildStepPagesTests.cs (page count per step, labels, outline targets, veraPDF PDF/UA-1 fixture with builds).

### S27.20 — Streaming, parallelism, cancellation and telemetry

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.03, S05.03
- Spec: FR-PDF-006, FR-PDF-007, FR-PDF-430..435, NFR-PDF-002, NFR-PDF-009, NFR-PDF-010
- Story: As a server developer, I want exports that stream page by page with bounded memory, optional parallel scene construction and prompt cancellation, so that batch servers convert large decks predictably.
- Acceptance criteria:
  1. A 500-slide export stays within NFR-PDF-002.
  2. Parallel and sequential exports are byte-identical.
  3. Cancellation stops within one page and cleans up temporary files.

#### T27.20.01 — Page pipeline with bounded parallel scene construction

- Status: done
- Estimate: M
- Depends on: T27.03.05
- Spec: FR-PDF-430, FR-PDF-431, FR-PDF-434, NFR-PDF-009
- Files: src/PowerSharp.Export.Pdf/PdfExportPipeline.cs
- Done when: Scene construction runs up to `MaxDegreeOfParallelism` pages ahead in a bounded queue while the writer consumes pages strictly in order; each display list is released after its page is written; serialized output is never buffered beyond 1 MiB except object streams and signing.
- Tests: tests/PowerSharp.Export.Pdf.Tests/PdfExportPipelineTests.cs (byte identity for parallelism 1, 2 and 8; ordering under random scene delays).

#### T27.20.02 — Cancellation and cleanup

- Status: done
- Estimate: S
- Depends on: T27.20.01
- Spec: FR-PDF-433, FR-PDF-002
- Files: src/PowerSharp.Export.Pdf/PdfExportPipeline.cs, src/PowerSharp.Export.Pdf/PdfExport.cs
- Done when: Cancellation is checked between pages and inside long image, font and island work; it throws `OperationCanceledException`, leaves caller streams open and deletes the path overload's temporary file.
- Tests: tests/PowerSharp.Export.Pdf.Tests/CancellationTests.cs (cancel at page 1, mid-font, mid-island; no temp files left).

#### T27.20.03 — Progress and telemetry

- Status: done
- Estimate: S
- Depends on: T27.20.01
- Spec: FR-PDF-432, FR-PDF-435
- Files: src/PowerSharp.Export.Pdf/PdfTelemetry.cs
- Done when: Progress is reported per page for scene and write and once for fonts and finish; `export page` activities and the byte, page, island and font instruments are emitted.
- Tests: tests/PowerSharp.Export.Pdf.Tests/PdfTelemetryTests.cs (ActivityListener and MeterListener capture).

#### T27.20.04 — Memory and latency budget tests

- Status: done
- Estimate: S
- Depends on: T27.20.01
- Spec: NFR-PDF-002, NFR-PDF-010, FR-PDF-141
- Files: tests/PowerSharp.Export.Pdf.Tests/Budgets/StreamingBudgetTests.cs
- Done when: A generated 500-slide deck exports under the memory budget with per-page bookkeeping below 2 KB, and the first page reaches the output before the second page's scene is built.
- Tests: The budget tests themselves using `GC.GetTotalAllocatedBytes` and a recording output stream.

### S27.21 — PAdES signatures (Enhancement)

- Status: todo
- Milestone: M3
- Priority: P2
- Depends on: T27.15.02, T27.15.03, T27.15.04, T27.15.05, T27.16.02, T27.16.04, T27.16.05, T27.16.06, S27.18
- Spec: FR-PDF-039, FR-PDF-460..469, TR-PDF-027
- Story: As a compliance engineer, I want exported PDFs signed with PAdES baseline signatures from my own key, HSM or cloud signer, so that recipients can verify origin and integrity long term.
- Acceptance criteria:
  1. B-B, B-T, B-LT and B-LTA signatures validate in an independent PAdES validator.
  2. Signed PDF/A and PDF/UA exports still pass veraPDF.
  3. No network call is made by the library.

#### T27.21.01 — Signature field, dictionary and placeholder patching

- Status: done
- Estimate: M
- Depends on: T27.01.04
- Spec: FR-PDF-461, FR-PDF-462, FR-PDF-467, FR-PDF-468
- Files: src/PowerSharp.Export.Pdf/Signing/SignatureFieldWriter.cs, src/PowerSharp.Export.Pdf/Signing/ByteRangePatcher.cs
- Done when: The invisible signature field, widget and dictionary with fixed-width `/ByteRange` and `/Contents` placeholders are written as top-level objects; after `%%EOF` the byte range is patched; non-seekable outputs are buffered in the blob store; an oversized CMS fails with `PS2738`.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Signing/ByteRangePatcherTests.cs (offsets, placeholder widths, buffering path).

#### T27.21.02 — CMS signed data

- Status: done
- Estimate: M
- Depends on: T27.21.01
- Spec: FR-PDF-460, FR-PDF-463
- Files: src/PowerSharp.Export.Pdf/Signing/PadesCmsBuilder.cs, src/PowerSharp.Export.Pdf/Signing/PdfSigner.cs, src/PowerSharp.Export.Pdf/PdfSignatureOptions.cs
- Done when: Detached `SignedData` with certificates, content-type, message-digest and signing-certificate-v2 (no signing-time) is built with `SignedCms` for local keys and from the callback signature for remote keys, for SHA-256, SHA-384 and SHA-512.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Signing/PadesCmsBuilderTests.cs (RSA and ECDSA test certificates, attribute set, `CheckSignature`).

#### T27.21.03 — Signature time-stamps (B-T)

- Status: done
- Estimate: S
- Depends on: T27.21.02
- Spec: FR-PDF-464
- Files: src/PowerSharp.Export.Pdf/Signing/SignatureTimestamper.cs
- Done when: An RFC 3161 request over the signature value is built with `Rfc3161TimestampRequest`, sent through the callback, verified and added as the signature time-stamp unsigned attribute.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Signing/SignatureTimestamperTests.cs (fake TSA callback with a test TSA certificate).

#### T27.21.04 — Long-term validation data (B-LT)

- Status: done
- Estimate: M
- Depends on: T27.21.03
- Spec: FR-PDF-465, FR-PDF-039
- Files: src/PowerSharp.Export.Pdf/Signing/DssIncrementalUpdate.cs
- Done when: An incremental update with `/DSS` (`/Certs`, `/OCSPs`, `/CRLs`), an updated catalog and a matching cross-reference section with `/Prev` is appended.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Signing/DssIncrementalUpdateTests.cs (original signature still validates, xref chain parses).

#### T27.21.05 — Document time-stamps (B-LTA)

- Status: done
- Estimate: S
- Depends on: T27.21.04
- Spec: FR-PDF-466
- Files: src/PowerSharp.Export.Pdf/Signing/DocumentTimestampUpdate.cs
- Done when: A second incremental update adds a document time-stamp field and `/DocTimeStamp` dictionary patched like the signature.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Signing/DocumentTimestampUpdateTests.cs.

#### T27.21.06 — Signature validation suite

- Status: todo
- Estimate: S
- Depends on: T27.21.05
- Spec: TR-PDF-027, FR-PDF-469
- Files: tests/PowerSharp.Conformance/Pdf/PadesValidationTests.cs
- Done when: Each level is validated by the independent validator CI tool, signed PDF/A-2b and PDF/UA-1 exports pass veraPDF, and a network-access guard shows no connection attempts.
- Tests: The validation tests themselves.

### S27.22 — AI surface: export request and PDF parameters

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.03, S38.01, T38.02.05, T38.02.08, S38.03
- Spec: FR-PDF-480..487, FR-PDF-490..493
- Story: As an AI agent, I want one validated `exportPresentation` request with PDF parameters, dry run and a compact result, so that I can export exactly what the typed API can and recover from errors myself.
- Acceptance criteria:
  1. Every `PdfExportOptions` capability except callbacks is reachable from the request.
  2. Every `PSA27xx` error carries a JSON Pointer, expected and found values and a hint.
  3. CLI, MCP and AI tool paths produce identical results.

#### T27.22.01 — Request envelope contracts and schema

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-PDF-481, FR-PDF-493
- Files: src/PowerSharp.Rendering/Export/Requests/ExportRequest.cs, src/PowerSharp.Rendering/Export/Requests/ExportLayoutRequest.cs, src/PowerSharp.Rendering/Export/Requests/ExportJsonContext.cs
- Done when: Source-generated System.Text.Json contracts exist for the envelope of spec §12.2 with format-object slots for every format; JSON schemas are generated at build time with versioned `$id`.
- Tests: tests/PowerSharp.Rendering.Tests/Export/ExportRequestSchemaTests.cs (schema snapshot, round-trip of sample requests, unknown property rejection).

#### T27.22.02 — PDF parameter contract and mapping

- Status: done
- Estimate: M
- Depends on: T27.22.01, T27.03.01
- Spec: FR-PDF-482
- Files: src/PowerSharp.Export.Pdf/Requests/PdfExportRequest.cs, src/PowerSharp.Export.Pdf/Requests/PdfRequestMapper.cs
- Done when: The `pdf` object of spec §12.2 maps to `PdfExportOptions` field by field, with ranges validated and JSON Pointers on errors; a reflection-free test enumerates option properties and fails when one has no request field.
- Tests: tests/PowerSharp.Export.Pdf.Tests/Requests/PdfRequestMapperTests.cs (each field, range errors with pointers, coverage test).

#### T27.22.03 — Execution and errors

- Status: done
- Estimate: M
- Depends on: T27.22.02
- Spec: FR-PDF-480, FR-PDF-489, FR-PDF-491, FR-PDF-492
- Files: src/PowerSharp.Conversion/Export/ExportOperations.cs, src/PowerSharp.Conversion/Export/ExportErrorCodes.cs
- Done when: `ExecuteAsync` runs the semantic validation order of spec §12.2, dispatches to the format exporter, maps failures to `PSA2701`–`PSA2710` with hints and suggested operations, honours `ifMatchVersion`, never mutates the deck, and is the single path used by the CLI and the MCP and AI tools.
- Tests: tests/PowerSharp.Conversion.Tests/Export/ExportOperationsTests.cs (each error code, stale version, deck unchanged, identical result through the CLI wrapper).

#### T27.22.04 — Secrets and output resolvers

- Status: done
- Estimate: S
- Depends on: T27.22.03
- Spec: FR-PDF-483, FR-PDF-484
- Files: src/PowerSharp.Ai/Export/IExportSecretResolver.cs, src/PowerSharp.Ai/Export/IExportOutputResolver.cs
- Done when: Passwords and certificates are referenced through the secret resolver; inline secrets are refused with `PSA2705` unless allowed; outputs go through the output resolver with `PSA2704` on refusal; secrets are redacted from results, errors and history.
- Tests: tests/PowerSharp.Conversion.Tests/Export/ExportSecretsTests.cs (redaction scan of every result field and diagnostic).

#### T27.22.05 — Dry run and result JSON

- Status: done
- Estimate: S
- Depends on: T27.22.03
- Spec: FR-PDF-485, FR-PDF-486
- Files: src/PowerSharp.Conversion/Export/ExportResultJson.cs
- Done when: Dry runs resolve the profile, run preflight and count pages without rendering; results carry every field of spec §12.6 with deterministic ordering.
- Tests: tests/PowerSharp.Conversion.Tests/Export/ExportResultJsonTests.cs (golden JSON for a real and a dry run).

#### T27.22.06 — describeExportFormats

- Status: done
- Estimate: XS
- Depends on: T27.22.03
- Spec: FR-PDF-487
- Files: src/PowerSharp.Conversion/Export/ExportFormatCatalog.cs
- Done when: The request lists formats available in the current composition with media types, schema IDs, layouts and PDF compliance tokens.
- Tests: tests/PowerSharp.Conversion.Tests/Export/ExportFormatCatalogTests.cs.

#### T27.22.07 — DeckView export summary

- Status: done
- Estimate: S
- Depends on: T27.22.03
- Spec: FR-PDF-490
- Files: src/PowerSharp.Rendering/Export/ExportDeckViewContributor.cs
- Done when: `Full` detail adds the `export` block of spec §12.1 with document strings in `text` and `name` fields and font embedding data when a font provider is present.
- Tests: tests/PowerSharp.Rendering.Tests/Export/ExportDeckViewContributorTests.cs (snapshot, prompt-injection fixture text stays in data fields).

### S27.23 — AI surface: export preflight lint

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T27.22.03, S38.04
- Spec: FR-PDF-488, FR-PDF-489, TR-PDF-029
- Story: As an AI agent, I want to preflight a deck for a target format and conformance level before exporting, so that I can fix issues with suggested operations instead of reading failures.
- Acceptance criteria:
  1. Each rule PSL2701–PSL2709 has positive and negative fixtures.
  2. Applying each rule's suggested operations clears its finding.

#### T27.23.01 — Export lint profiles

- Status: done
- Estimate: S
- Depends on: T27.22.03
- Spec: FR-PDF-488
- Files: src/PowerSharp/Agent/Lint/Export/ExportLintProfile.cs
- Done when: `LintOptions.Profile = export:<format>[:<compliance>]` selects the export rules and raises PSL3801, PSL3810 and PSL3812 to error under accessibility profiles.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Export/ExportLintProfileTests.cs (profile parsing, severity escalation).

#### T27.23.02 — Core preflight rules

- Status: done
- Estimate: M
- Depends on: T27.23.01
- Spec: FR-PDF-488
- Files: src/PowerSharp/Agent/Lint/Export/HiddenLinkTargetRule.cs, src/PowerSharp/Agent/Lint/Export/ForbiddenLinkSchemeRule.cs, src/PowerSharp/Agent/Lint/Export/MissingLanguageRule.cs, src/PowerSharp/Agent/Lint/Export/MissingDocumentTitleRule.cs, src/PowerSharp/Agent/Lint/Export/EmbeddedFilesForbiddenRule.cs, src/PowerSharp/Agent/Lint/Export/MediaNotExportedRule.cs
- Done when: PSL2703, PSL2704, PSL2706, PSL2707, PSL2708 and PSL2709 run without `PowerSharp.Rendering`, with the suggested operations of spec §12.5.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Export/CorePreflightRuleTests.cs (fixtures and fix verification per rule).

#### T27.23.03 — Rendering preflight rules

- Status: done
- Estimate: M
- Depends on: T27.23.01, T27.09.06
- Spec: FR-PDF-488
- Files: src/PowerSharp.Rendering/Export/Lint/FontNotEmbeddableRule.cs, src/PowerSharp.Rendering/Export/Lint/FlatteningRule.cs, src/PowerSharp.Rendering/Export/Lint/ExcessResolutionRule.cs
- Done when: PSL2701 (with `formatText` fixes to embeddable theme fonts), PSL2702 (region count and area) and PSL2705 (estimated saving) run on scene output.
- Tests: tests/PowerSharp.Rendering.Tests/Export/Lint/RenderingPreflightRuleTests.cs (fixtures and fix verification).

#### T27.23.04 — Code catalog entries

- Status: done
- Estimate: XS
- Depends on: T27.23.02, T27.23.03
- Spec: FR-PDF-489
- Files: docs/agents/codes/PSA27xx.md, docs/agents/codes/PSL27xx.md, docs/agents/codes/PS27xx.md
- Done when: Every `PS27xx`, `PSA27xx` and `PSL27xx` code has a catalog entry with cause and remediation, checked by the catalog completeness test.
- Tests: The FR-AIX-091 catalog completeness test passes for chapter 27 codes.

### S27.24 — Visual, structural and conformance testing

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T27.15.02, T27.15.03, T27.15.04, T27.15.05, T27.16.02, T27.16.04, T27.16.05, T27.16.06, S36.04, S36.06, S36.16
- Spec: TR-PDF-002, TR-PDF-003, TR-PDF-010, TR-PDF-023, TR-PDF-026, RR-PDF-001..014
- Story: As a maintainer, I want automated visual, structural, determinism and fuzz checks for PDF output, so that regressions are caught before release.
- Acceptance criteria:
  1. The visual corpus meets RR-PDF-001 in every viewer of the conformance set.
  2. Determinism and structural checks run on every PR leg; fuzzing runs nightly.

#### T27.24.01 — Conformance viewer harness

- Status: review (Poppler passes the corpus and the scenes (D-176); missing are PDFium and MuPDF, first run of the nightly job export-viewers)
- Estimate: M
- Depends on: none
- Spec: TR-PDF-010, RR-PDF-001
- Files: tests/PowerSharp.Export.Pdf.Tests/Visual/PdfViewerRenderers.cs, tests/PowerSharp.Export.Pdf.Tests/Visual/PdfVisualTests.cs
- Done when: The harness renders exported pages through each approved viewer CLI at 150 DPI and compares them with the managed rasterizer through the S36.04 comparison with the RR-PDF-001 thresholds.
- Tests: The visual tests over the visual corpus, with per-page reports.

#### T27.24.02 — Content-stream snapshot suite

- Status: done
- Estimate: S
- Depends on: T27.01.08
- Spec: TR-PDF-002
- Files: tests/PowerSharp.Export.Pdf.Tests/Snapshots/ContentStreamSnapshotTests.cs, tests/PowerSharp.Export.Pdf.Tests/Snapshots/*.txt
- Done when: Each S03.12 conformance scene exports with uncompressed content and matches its golden operator file; an update script regenerates goldens on request.
- Tests: The snapshot tests themselves.

#### T27.24.03 — Determinism across RIDs

- Status: todo
- Estimate: S
- Depends on: T27.20.01
- Spec: TR-PDF-023, FR-PDF-391
- Files: tests/PowerSharp.Conformance/Pdf/DeterminismTests.cs, .github/workflows/ci.yml
- Done when: Each Tier 1 leg exports the determinism corpus and publishes SHA-256 lists; a final job compares them and fails on any difference, also checking Flate stability.
- Tests: The cross-leg comparison job.

#### T27.24.04 — Structural checks

- Status: done
- Estimate: S
- Depends on: T27.01.08
- Spec: TR-PDF-003
- Files: tests/PowerSharp.Conformance/Pdf/StructuralCheckTests.cs
- Done when: Every corpus export passes qpdf `--check` (when approved) and reloads through the chapter 31 parser without errors.
- Tests: The structural check tests themselves.

#### T27.24.05 — Fuzzing display lists into PDF

- Status: done
- Estimate: S
- Depends on: T27.01.08
- Spec: TR-PDF-026
- Files: fuzz/PowerSharp.Fuzz.Pdf/PdfExportFuzzTarget.cs
- Done when: Random display lists from the S36.06 generator are exported; any unhandled exception or structurally invalid output is a finding; the target runs time-boxed in the nightly workflow.
- Tests: The fuzz target with a seed corpus; a regression test per fixed finding.

### S27.25 — Performance

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S27.20, S27.08, S27.09
- Spec: NFR-PDF-001, NFR-PDF-003..008, TR-PDF-028
- Story: As a server developer, I want PDF export fast and compact, so that it can replace existing converters in batch pipelines.
- Acceptance criteria:
  1. NFR-PDF-001 and NFR-PDF-003 to NFR-PDF-007 are met on the benchmark corpus.
  2. The trimmed AOT size budget of NFR-PDF-008 holds.

#### T27.25.01 — Export benchmarks

- Status: review (first night of the benchmarks with the new method)
- Estimate: M
- Depends on: none
- Spec: TR-PDF-028, NFR-PDF-001, NFR-PDF-004..007
- Files: benchmarks/PowerSharp.Benchmarks/Pdf/PdfExportBenchmarks.cs
- Done when: Benchmarks measure deck export time sequential and parallel, CJK subsetting, per-slide allocations and encryption overhead, with nightly trend storage and a 10% regression gate.
- Tests: The benchmark run in the nightly workflow.

#### T27.25.02 — File-size comparison

- Status: todo
- Estimate: S
- Depends on: T27.25.01
- Spec: NFR-PDF-003
- Files: tests/PowerSharp.Conformance/Pdf/FileSizeTests.cs
- Done when: Default and `Smallest` exports of the benchmark corpus are compared with the stored PowerPoint reference PDFs and the median ratios are reported and gated.
- Tests: The file-size test with its report.

#### T27.25.03 — Hot-path optimization

- Status: done
- Estimate: M
- Depends on: T27.25.01
- Spec: NFR-PDF-001, NFR-PDF-006
- Files: src/PowerSharp.Export.Pdf/Writer/PdfValueWriter.cs, src/PowerSharp.Export.Pdf/Content/PdfContentWriter.cs, src/PowerSharp.Export.Pdf/Text/TjPositioner.cs
- Done when: Number formatting, operator writing and TJ positioning avoid per-call allocations (span formatting, pooled buffers) and the allocation and time budgets pass.
- Tests: Benchmark deltas recorded in the PR; allocation assertions in tests/PowerSharp.Export.Pdf.Tests/Budgets/AllocationTests.cs.

#### T27.25.04 — AOT size check

- Status: done
- Estimate: XS
- Depends on: none
- Spec: NFR-PDF-008
- Files: tests/PowerSharp.Aot.Smoke/PdfSmoke.cs
- Done when: The AOT smoke app exports a deck to PDF with zero trim and AOT warnings, and the size delta with and without PDF export is recorded and gated at 3 MB.
- Tests: The AOT smoke job on Tier 1 RIDs.

#### T27.25.05 — Dashes near the page only

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PDF-056, NFR-PDF-003
- Files: src/PowerSharp.Export.Pdf/Content/PdfContentWriter.cs
- Done when: A dashed stroke that is written as an outline has only the dashes near the page, and a stroke with more than 50,000 dashes there is a raster island, as in the SVG, EMF and XPS exports; today every dash is outlined, up to 1,000,000 per subpath. The pages of the corpus look the same.
- Tests: tests/PowerSharp.Export.Pdf.Tests/ exports a long line with tiny dashes within a memory limit.

### S27.26 — Documentation and samples

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T27.17.03, T27.17.04, T27.17.05, S27.18, T27.22.02, T27.22.03
- Spec: IR-PDF-001, FR-PDF-305, FR-AIX-092
- Story: As a developer or agent author, I want guides and samples for PDF export, conformance levels and the export request, so that I can choose the right options quickly.
- Acceptance criteria:
  1. The PDF guide covers every option group, the profile table and the default-version rationale.
  2. Samples compile and run in CI.

#### T27.26.01 — PDF export guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: IR-PDF-001, FR-PDF-305
- Files: docs/guides/pdf-export.md
- Done when: The guide explains options, profiles (with the forced-settings table), fonts and licensing behaviour, images, encryption, signing and troubleshooting by diagnostic code.
- Tests: Docs link checker; code snippets compiled by the docs test project.

#### T27.26.02 — Samples

- Status: review (samples and expected output are there; veraPDF has to validate their files)
- Estimate: S
- Depends on: none
- Spec: IR-PDF-001
- Files: samples/PdfExport/Basic/Program.cs, samples/PdfExport/Archival/Program.cs, samples/PdfExport/Accessible/Program.cs, samples/PdfExport/Protected/Program.cs, samples/PdfExport/Signed/Program.cs
- Done when: Samples show default export, PDF/A-2b and PDF/A-4, PDF/UA-1 and PDF/UA-2, AES-256 with permissions, and a PAdES signature with a test certificate.
- Tests: CI builds and runs each sample and validates outputs with veraPDF where applicable.

#### T27.26.03 — Agent documentation for exports

- Status: done
- Estimate: XS
- Depends on: T27.22.01, T27.23.04
- Spec: FR-AIX-092, FR-PDF-487
- Files: docs/llms-full.txt, docs/ai/export-requests.md
- Done when: The export request envelope, PDF parameters, error codes and preflight rules are summarized for models, generated from the schemas.
- Tests: The llms.txt generator test includes the export schemas.
