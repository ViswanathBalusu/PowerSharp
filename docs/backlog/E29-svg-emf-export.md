# E29 — SVG and EMF export

- Status: todo
- Milestones: M3
- Priority: P1
- Spec: [29-svg-emf-export.md](../spec/29-svg-emf-export.md)
- Depends on: E03, E12, E14, E24, E25, E27
- Goal: Slides, layout pages and single shapes export to deterministic, safe and accessible SVG (SVG 1.1 or SVG 2 profile, text or outlines, embedded or linked fonts, filters or raster islands) and to EMF+ dual metafiles, with formatting callbacks for developers and the `svg` and `emf` parameters of the shared export request for agents.

## Scope

The SVG and EMF writers of `PowerSharp.Export.Svg`, `SlideImageFormat` for HTML export, the shape-export path, callbacks and opt-in event attributes, and the `svg`/`emf` request parameters and preflight rules. Display-list element markers come from E03 and E24; font subsetting and WOFF2/WOFF encoding from E12; EMF interpretation for tests from E14; raster islands from E25; shared export types and the request envelope from E27. HTML pages are E30.

## Exit criteria

1. Every corpus slide exports to SVG in each preset and profile, is well-formed, validates (Svg11 DTD) and renders in Chromium, Firefox and WebKit within RR-SVG-001.
2. No forbidden construct appears in any output; event attributes appear only when opted in.
3. EMF dual output renders through both record paths of the E14 interpreter within RR-SVG-010.
4. SVG and EMF bytes are deterministic across runs, Tier 1 RIDs and parallelism.
5. TR-SVG-012 exit conditions hold.

## Stories

### S29.01 — SVG document writer core

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S03.01, S27.02
- Spec: FR-SVG-001, FR-SVG-004, FR-SVG-005, FR-SVG-010..019, TR-SVG-001
- Story: As an exporter implementer, I want one SVG writer that handles the root element, sizing, definitions, IDs, numbers and escaping deterministically, so that every SVG feature builds on correct, reproducible markup.
- Acceptance criteria:
  1. An empty slide exports to a well-formed SVG with the right size in every unit.
  2. Two exports are byte-identical; IDs follow FR-SVG-014.

#### T29.01.01 — Project skeleton and XML writer setup

- Status: done
- Estimate: S
- Depends on: T01.01.01
- Spec: FR-SVG-005, FR-SVG-018, FR-SVG-019
- Files: src/PowerSharp.Export.Svg/PowerSharp.Export.Svg.csproj, src/PowerSharp.Export.Svg/Writer/SvgXmlWriter.cs, src/PowerSharp.Export.Svg/Writer/SvgNumberFormat.cs
- Done when: The project exists with internal writer types; an `XmlWriter` wrapper writes UTF-8 without BOM, the declaration (omittable), LF newlines, invariant numbers with configurable decimals (matrices 6), escaped text and attributes, and removes XML-invalid characters with `PS2903`.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgXmlWriterTests.cs (escaping of `<&"'`, invalid characters, number formatting edges, declaration toggle).

#### T29.01.02 — Root element and sizing

- Status: done
- Estimate: S
- Depends on: T29.01.01
- Spec: FR-SVG-010..012
- Files: src/PowerSharp.Export.Svg/Writer/SvgRootWriter.cs, src/PowerSharp.Export.Svg/SvgSizing.cs
- Done when: The root carries namespaces per profile, `version` for Svg11, size in each `SvgUnit` per FR-SVG-011, the point-based `viewBox`, language, and the responsive form.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgRootWriterTests.cs (table over all nine units and both profiles, responsive output).

#### T29.01.03 — Definitions registry and page buffering

- Status: done
- Estimate: M
- Depends on: T29.01.01
- Spec: FR-SVG-013, FR-SVG-014, FR-SVG-032
- Files: src/PowerSharp.Export.Svg/Writer/SvgDefinitions.cs, src/PowerSharp.Export.Svg/Writer/SvgPageBuffer.cs
- Done when: Definitions are interned structurally and numbered per kind in first-use order with the ID prefix; the body is buffered per page so `<defs>` is written first after title and description.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgDefinitionsTests.cs (interning, numbering, ordering, prefix).

#### T29.01.04 — Page emitter skeleton, shape groups and artifacts

- Status: done
- Estimate: M
- Depends on: T29.01.03
- Spec: FR-SVG-015..017, SR-SVG-006
- Files: src/PowerSharp.Export.Svg/SvgPageEmitter.cs
- Done when: The emitter walks display lists, opens shape groups from element markers with deterministic IDs and `data-ref`, resolves callback ID collisions with suffixes and `PS2902`, writes the background rectangle, and wraps artifacts with `aria-hidden` when accessibility is on.
- Tests: tests/PowerSharp.Export.Svg.Tests/SvgPageEmitterTests.cs (group nesting from markers, IDs, collisions, artifacts).

### S29.02 — Options, presets, entry points and deck export

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.01, S24.01, S05.03
- Spec: IR-SVG-001..006, FR-SVG-002, FR-SVG-003, FR-SVG-006
- Story: As a developer, I want SVG export from slides, shapes and whole decks with presets, so that I get the right trade-off with one option.
- Acceptance criteria:
  1. Presets have exactly the settings of spec §6.1; invalid options fail with the property named.
  2. Deck export writes one file per page with shared resources and returns the file list.
  3. A callback that mutates the deck fails the export with `PS2901`.

#### T29.02.01 — Options, presets and results

- Status: done
- Estimate: M
- Depends on: T29.01.01
- Spec: IR-SVG-002..004
- Files: src/PowerSharp.Export.Svg/SvgExportOptions.cs, src/PowerSharp.Export.Svg/SvgDeckOptions.cs, src/PowerSharp.Export.Svg/SvgExportResult.cs
- Done when: Records, enums and presets of spec §3.3 exist with validation ranges and the resource requirement for External and Link modes.
- Tests: tests/PowerSharp.Export.Svg.Tests/SvgExportOptionsTests.cs (each range, preset settings table, missing resources).

#### T29.02.02 — SlideImageFormat

- Status: done
- Estimate: XS
- Depends on: T29.02.01
- Spec: IR-SVG-005
- Files: src/PowerSharp.Export.Svg/SlideImageFormat.cs
- Done when: `Svg(options)` and `Bitmap(scale, format)` exist with scale 0.1–10 and the raster formats of chapter 25.
- Tests: tests/PowerSharp.Export.Svg.Tests/SlideImageFormatTests.cs.

#### T29.02.03 — Entry points and exporter registration

- Status: done
- Estimate: S
- Depends on: T29.02.01, T01.09.01
- Spec: IR-SVG-001, IR-SVG-006, FR-SVG-002
- Files: src/PowerSharp.Export.Svg/SvgExport.cs, src/PowerSharp.Export.Svg/SvgPageExporter.cs
- Done when: Slide, shape, deck and `ToSvgString` methods exist; the exporter implements `IPageExporter`; a version change during export fails with `PS2901`.
- Tests: tests/PowerSharp.Export.Svg.Tests/SvgExportTests.cs (mutating callback, declaration omitted in `ToSvgString`).

#### T29.02.04 — Deck export pipeline

- Status: done
- Estimate: M
- Depends on: T29.02.03, T27.02.01, T27.02.03
- Spec: FR-SVG-003, FR-SVG-006, FR-SVG-004
- Files: src/PowerSharp.Export.Svg/SvgDeckExporter.cs
- Done when: Pages follow selection, hidden-slide and layout rules; files are named by pattern with collision suffixes; shared resources are written once; scene construction runs ahead in parallel with ordered output; progress and cancellation work.
- Tests: tests/PowerSharp.Export.Svg.Tests/SvgDeckExporterTests.cs (file list, shared images, parallel identity, cancellation).

### S29.03 — Geometry, solid paints, strokes, transforms and clips

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.01, S03.03
- Spec: FR-SVG-020..026, SR-SVG-001, SR-SVG-002, SR-SVG-004, SR-SVG-010, RR-SVG-006
- Story: As a user, I want shapes, outlines and clips exported as exact SVG geometry, so that SVG slides look like PowerPoint.
- Acceptance criteria:
  1. Geometry, stroke and clip conformance scenes meet RR-SVG-001.
  2. Hairlines stay one pixel wide at any zoom.

#### T29.03.01 — Path data and rectangles

- Status: done
- Estimate: S
- Depends on: T29.01.04
- Spec: FR-SVG-020, FR-SVG-021, SR-SVG-004
- Files: src/PowerSharp.Export.Svg/Writer/SvgPathData.cs
- Done when: Paths use absolute `M L Q C Z`, axis-aligned closed rectangles use `<rect>`, and EvenOdd sets `fill-rule`.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgPathDataTests.cs.

#### T29.03.02 — Transforms and clips

- Status: done
- Estimate: S
- Depends on: T29.03.01
- Spec: FR-SVG-022, FR-SVG-023, SR-SVG-001, SR-SVG-002
- Files: src/PowerSharp.Export.Svg/Writer/SvgGroupWriter.cs
- Done when: Transforms fold into `matrix()` groups; clips reference interned `clipPath` definitions with `clip-rule`; glyph clips use glyph outlines.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgGroupWriterTests.cs and clip visual scenes.

#### T29.03.03 — Solid paints and strokes

- Status: done
- Estimate: M
- Depends on: T29.03.01
- Spec: FR-SVG-024..026, SR-SVG-010
- Files: src/PowerSharp.Export.Svg/Writer/SvgPaintWriter.cs, src/PowerSharp.Export.Svg/Writer/SvgStrokeWriter.cs
- Done when: Solid fills and strokes with opacities, caps, joins, explicit miter limits, dashes, outline conversion for `CapsOnDashes = false`, and `vector-effect` hairlines (fixed 0.75 pt in the `Simple` preset) are written.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgStrokeWriterTests.cs and stroke visual scenes.

### S29.04 — Gradients, patterns and shared content

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.03, S03.04, S27.02
- Spec: FR-SVG-027..033, SR-SVG-011, SR-SVG-012, RR-SVG-002
- Story: As a user, I want gradients, pattern fills and reused content kept vector and compact in SVG, so that files are sharp and small.
- Acceptance criteria:
  1. Gradient and pattern scenes match within RR-SVG-002.
  2. Master content used on a page twice is written once and reused with `<use>`.

#### T29.04.01 — Linear and radial gradients

- Status: done
- Estimate: M
- Depends on: T29.03.03
- Spec: FR-SVG-027, FR-SVG-028, SR-SVG-011
- Files: src/PowerSharp.Export.Svg/Writer/SvgGradientWriter.cs
- Done when: Gradients use user-space units, transforms, spread methods and stops; `fr` is written under Svg2; unsupported radial cases and inserted stops for linear-light interpolation follow the spec.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgGradientWriterTests.cs and gradient visual scenes in both profiles.

#### T29.04.02 — Rectangle and shape gradients

- Status: done
- Estimate: S
- Depends on: T29.04.01, T27.02.05
- Spec: FR-SVG-029, FR-SVG-030
- Files: src/PowerSharp.Export.Svg/Writer/SvgRectGradientWriter.cs
- Done when: Rectangle gradients use the shared decomposition (or an island when `SplitRectGradients` is false); shape gradients are fill-only islands.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgRectGradientWriterTests.cs and visual scenes.

#### T29.04.03 — Patterns and tiled images

- Status: done
- Estimate: S
- Depends on: T29.04.01
- Spec: FR-SVG-031, SR-SVG-012
- Files: src/PowerSharp.Export.Svg/Writer/SvgPatternWriter.cs
- Done when: Pattern and tiled image paints become user-space patterns with transforms, flip modes use mirrored tiles, and mode None is a clipped image.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgPatternWriterTests.cs and pattern visual scenes.

#### T29.04.04 — Shared sub-lists

- Status: done
- Estimate: S
- Depends on: T29.01.03
- Spec: FR-SVG-033
- Files: src/PowerSharp.Export.Svg/Writer/SvgSharedContent.cs
- Done when: Sub-lists drawn more than once per document are defined once and drawn with `<use>`; single-use sub-lists are inlined.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgSharedContentTests.cs.

### S29.05 — Layers, masks and raster islands

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.04, S03.05, S25.06
- Spec: FR-SVG-040..043, FR-SVG-047..049, SR-SVG-003, SR-SVG-013, RR-SVG-004, RR-SVG-007
- Story: As a user, I want opacity, masks and blend modes reproduced in SVG and rasterized only where the profile cannot express them, so that slides stay faithful in browsers.
- Acceptance criteria:
  1. Mask values match within RR-SVG-004 in all three browsers.
  2. Islands are confined to their layers and keep text searchable.

#### T29.05.01 — Layer opacity and blend modes

- Status: done
- Estimate: S
- Depends on: T29.03.02
- Spec: FR-SVG-040, FR-SVG-041, SR-SVG-003, SR-SVG-013
- Files: src/PowerSharp.Export.Svg/Writer/SvgLayerWriter.cs
- Done when: Layers write `opacity`; Svg2 writes `mix-blend-mode` and `isolation`; Svg11 routes blends to backdrop islands.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgLayerWriterTests.cs and a 16-mode visual grid per profile.

#### T29.05.02 — Alpha and luminosity masks

- Status: done
- Estimate: M
- Depends on: T29.05.01
- Spec: FR-SVG-042, FR-SVG-043
- Files: src/PowerSharp.Export.Svg/Writer/SvgMaskWriter.cs
- Done when: Masks use the filter matrices of spec §6.3 with `color-interpolation="sRGB"`, and `mask-type="alpha"` under Svg2.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgMaskWriterTests.cs and mask visual scenes in three browsers.

#### T29.05.03 — Raster islands and capabilities

- Status: done
- Estimate: M
- Depends on: T29.05.01, T29.07.01
- Spec: FR-SVG-047..049
- Files: src/PowerSharp.Export.Svg/Writer/SvgRasterIslandWriter.cs, src/PowerSharp.Export.Svg/SvgBackendCapabilities.cs
- Done when: Capabilities follow profile and modes; islands are PNG images within limits (`PS2905`), deduplicated, with invisible overlay text for runs inside them.
- Tests: tests/PowerSharp.Export.Svg.Tests/Writer/SvgRasterIslandWriterTests.cs (capability table, overlay text extraction).

### S29.06 — Filter-based effects

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.05
- Spec: FR-SVG-044..046, RR-SVG-003
- Story: As a user, I want shadows, glow, soft edges and blur as SVG filters where they match PowerPoint, so that effects stay vector and editable in browsers.
- Acceptance criteria:
  1. Each filter-based effect kind meets RR-SVG-003 in all three browsers or is routed to islands.
  2. Drop mode removes effects with one diagnostic per kind.

#### T29.06.01 — Filter graph builder

- Status: done
- Estimate: M
- Depends on: T29.05.01
- Spec: FR-SVG-044, FR-SVG-046
- Files: src/PowerSharp.Export.Svg/Effects/SvgFilterBuilder.cs
- Done when: Effect stacks become filters with user-space regions grown by effect extents, sRGB interpolation and the primitive graphs of spec §6.5 merged in the composition order of chapter 03.
- Tests: tests/PowerSharp.Export.Svg.Tests/Effects/SvgFilterBuilderTests.cs (golden filter markup per effect, region math).

#### T29.06.02 — Effect routing by mode and profile

- Status: done
- Estimate: S
- Depends on: T29.06.01, T29.05.03
- Spec: FR-SVG-044, FR-SVG-045
- Files: src/PowerSharp.Export.Svg/Effects/SvgEffectRouter.cs
- Done when: Reflections, scaled or skewed shadows and unsupported overlay blends go to islands; `RasterIslands` mode islands everything; `Drop` omits effects with `PS2904` once per kind.
- Tests: tests/PowerSharp.Export.Svg.Tests/Effects/SvgEffectRouterTests.cs.

#### T29.06.03 — Effect parameter tuning against the raster backend

- Status: done
- Estimate: M
- Depends on: T29.06.01
- Spec: RR-SVG-003
- Files: src/PowerSharp.Export.Svg/Effects/SvgEffectParameters.cs, tests/PowerSharp.Export.Svg.Tests/Visual/SvgEffectTuningTests.cs
- Done when: Glow and soft-edge morphology radii and blur deviations are calibrated so every effect kind reaches SSIM ≥ 0.97 against the raster backend in all three browsers; kinds that cannot are listed and routed to islands.
- Tests: The tuning tests over the effect fixture decks in the browser harness.

### S29.07 — Images and resources

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.01, S03.06, S14.02, S14.03, S25.04
- Spec: FR-SVG-050..057
- Story: As a web developer, I want pictures embedded as data URIs or saved as shared external files, cropped and downsampled sensibly, so that SVG slides are portable and small.
- Acceptance criteria:
  1. Data-URI and external modes produce identical renderings.
  2. Cropped-away areas are absent by default.
  3. Deck exports write each shared image once.

#### T29.07.01 — Image encoding and data URIs

- Status: done
- Estimate: M
- Depends on: T29.01.03
- Spec: FR-SVG-050, FR-SVG-051, FR-SVG-053, FR-SVG-055, FR-SVG-057
- Files: src/PowerSharp.Export.Svg/Images/SvgImageWriter.cs
- Done when: Images use the unit-square `<image>` form with `xlink:href` or `href`, opacity and interpolation hints; JPEG pass-through, PNG encoding, downsampling and sRGB conversion apply; repeated images use `<defs>` and `<use>`.
- Tests: tests/PowerSharp.Export.Svg.Tests/Images/SvgImageWriterTests.cs (base64 without line breaks, pass-through identity, reuse).

#### T29.07.02 — External resources

- Status: done
- Estimate: S
- Depends on: T29.07.01, T27.02.03
- Spec: FR-SVG-052
- Files: src/PowerSharp.Export.Svg/Images/SvgResourceWriter.cs
- Done when: External images are written as `images/<hash>.<ext>` through the output, referenced through `ResourceUrl` (default: percent-encoded relative path), and shared across a deck export.
- Tests: tests/PowerSharp.Export.Svg.Tests/Images/SvgResourceWriterTests.cs (custom URL mapping, sharing, path validation).

#### T29.07.03 — Crops and vector images

- Status: done
- Estimate: S
- Depends on: T29.07.01
- Spec: FR-SVG-054, FR-SVG-056
- Files: src/PowerSharp.Export.Svg/Images/SvgCropPolicy.cs, src/PowerSharp.Export.Svg/Images/SvgVectorImageWriter.cs
- Done when: Crops are materialized by default (clipped full images only when disabled); vector images are inlined from their sub-lists, or PNG with `MetafilesAsImages`.
- Tests: tests/PowerSharp.Export.Svg.Tests/Images/SvgCropPolicyTests.cs (no hidden pixels in the output by default), vector image visual scenes.

### S29.08 — Text mode and web fonts

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.03, S03.07, S12.06, S24.03
- Spec: FR-SVG-060..066, FR-SVG-072, RR-SVG-005
- Story: As a web developer, I want slide text as real, selectable SVG text in embedded or linked fonts, positioned exactly, so that SVG slides are accessible and searchable.
- Acceptance criteria:
  1. Glyph origins lie within 0.5 px in all three browsers for Latin, Greek, Cyrillic and CJK runs.
  2. Embedded WOFF2, WOFF, linked and system font modes work.

#### T29.08.01 — Text segmenting and positions

- Status: done
- Estimate: M
- Depends on: T29.01.04
- Spec: FR-SVG-060, FR-SVG-061, FR-SVG-072
- Files: src/PowerSharp.Export.Svg/Text/SvgTextWriter.cs, src/PowerSharp.Export.Svg/Text/SvgTextSegmenter.cs
- Done when: Runs become `<text>` with a run `<tspan>` and segment tspans per spec §6.4 (single-character clusters share `x` lists; multi-character and supplementary clusters get their own), whitespace preservation per profile, and language attributes.
- Tests: tests/PowerSharp.Export.Svg.Tests/Text/SvgTextSegmenterTests.cs (ligature cluster, combining marks, emoji outside BMP, mixed runs).

#### T29.08.02 — Font faces and synthetic styles

- Status: done
- Estimate: S
- Depends on: T29.08.01
- Spec: FR-SVG-062, FR-SVG-063
- Files: src/PowerSharp.Export.Svg/Text/SvgFontFaces.cs
- Done when: Embedded faces get unique family names with normal weight and style, text sets `font-synthesis: none`, synthetic bold is a same-color stroke with round joins and oblique a baseline skew; `SystemOnly` writes family fallback lists with weight and style.
- Tests: tests/PowerSharp.Export.Svg.Tests/Text/SvgFontFacesTests.cs and synthetic-style visual scenes.

#### T29.08.03 — WOFF2, WOFF and linked fonts

- Status: done
- Estimate: M
- Depends on: T29.08.02
- Spec: FR-SVG-064, FR-SVG-065, FR-SVG-066
- Files: src/PowerSharp.Export.Svg/Text/SvgFontEmbedder.cs
- Done when: Per-document or per-deck subsets with full `cmap` coverage and needed substitution lookups are encoded through chapter 12 as WOFF2 or WOFF in `@font-face` data URIs, or saved as linked files; fonts that may not be embedded are never embedded or linked; the no-subsetting bit embeds full fonts.
- Tests: tests/PowerSharp.Export.Svg.Tests/Text/SvgFontEmbedderTests.cs (decoded WOFF2 parses, cmap coverage, fsType policy, linked file sharing).

### S29.09 — Outlines, hybrid text and accessible overlay

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.08, S12.03
- Spec: FR-SVG-067..071, TR-SVG-010
- Story: As a user exporting decks in any script, I want text that browsers cannot shape identically drawn as exact outlines while staying selectable, so that SVG slides look right and remain accessible.
- Acceptance criteria:
  1. Arabic, Hebrew, Devanagari, Thai and vertical CJK runs render as in the raster backend.
  2. Browser text extraction of outlined runs returns the source text.

#### T29.09.01 — Glyph outline definitions

- Status: done
- Estimate: M
- Depends on: T29.01.03
- Spec: FR-SVG-067, FR-SVG-071
- Files: src/PowerSharp.Export.Svg/Text/SvgGlyphOutlines.cs
- Done when: Glyph outlines are defined once per document as em-normalized y-down paths and drawn with `<use>` and per-glyph transforms; glyph 0 is always outlined.
- Tests: tests/PowerSharp.Export.Svg.Tests/Text/SvgGlyphOutlinesTests.cs (reuse counts, transform math) and Outlines-mode visual scenes.

#### T29.09.02 — Hybrid rule

- Status: done
- Estimate: S
- Depends on: T29.09.01, T29.08.01
- Spec: FR-SVG-069
- Files: src/PowerSharp.Export.Svg/Text/SvgHybridTextPolicy.cs
- Done when: Runs with complex scripts, vertical orientation or contextual substitutions are outlined in Text mode with `PS2906` once per export.
- Tests: tests/PowerSharp.Export.Svg.Tests/Text/SvgHybridTextPolicyTests.cs (script table, Latin ligatures stay text).

#### T29.09.03 — Accessible overlay text and color glyphs

- Status: done
- Estimate: S
- Depends on: T29.09.02
- Spec: FR-SVG-068, FR-SVG-070
- Files: src/PowerSharp.Export.Svg/Text/SvgOverlayText.cs
- Done when: Outlined runs get invisible overlay text with `textLength` and `lengthAdjust`; color glyphs are layered paths or images with overlay text.
- Tests: tests/PowerSharp.Export.Svg.Tests/Text/SvgOverlayTextTests.cs; browser text extraction is T29.16.04.

### S29.10 — Links and accessibility markup

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.01
- Spec: FR-SVG-080..085, TR-SVG-006
- Story: As a reader using assistive technology, I want SVG slides with titles, roles, labels and working links, so that exported slides are accessible by default.
- Acceptance criteria:
  1. Automated accessibility checks report zero violations on the accessibility fixtures.
  2. Links and slide jumps work in deck exports; forbidden schemes are dropped.

#### T29.10.01 — Link elements

- Status: done
- Estimate: S
- Depends on: T29.03.01
- Spec: FR-SVG-080, FR-SVG-081
- Files: src/PowerSharp.Export.Svg/Navigation/SvgLinkWriter.cs
- Done when: Link regions become `<a>` with invisible, pointer-active paths; forbidden schemes are dropped with `PS2907`; e-mail and URIs are encoded.
- Tests: tests/PowerSharp.Export.Svg.Tests/Navigation/SvgLinkWriterTests.cs (scheme variants with case and whitespace tricks).

#### T29.10.02 — Slide jumps in deck exports

- Status: done
- Estimate: S
- Depends on: T29.10.01, T29.02.04
- Spec: FR-SVG-082
- Files: src/PowerSharp.Export.Svg/Navigation/SvgDeckLinkResolver.cs
- Done when: Slide targets and the four navigation actions resolve to page file names in deck exports and are dropped with `PS2908` in single-slide exports.
- Tests: tests/PowerSharp.Export.Svg.Tests/Navigation/SvgDeckLinkResolverTests.cs.

#### T29.10.03 — Accessibility markup

- Status: done
- Estimate: M
- Depends on: T29.01.04
- Spec: FR-SVG-083..085
- Files: src/PowerSharp.Export.Svg/Accessibility/SvgAccessibilityWriter.cs
- Done when: Root roles, title and labels, picture and graphic roles with alternate text, group labels and `aria-hidden` for decorative content follow spec §6.7, in reading order.
- Tests: tests/PowerSharp.Export.Svg.Tests/Accessibility/SvgAccessibilityWriterTests.cs and the axe-core check in the browser harness.

#### T29.10.04 — Wire accessibility into the page exporter

- Status: done
- Estimate: S
- Depends on: T29.10.03, T29.03.03
- Spec: FR-SVG-083..085, TR-SVG-006
- Files: src/PowerSharp.Export.Svg/SvgPageEmitter.cs
- Done when: With `Accessibility` on, the page exporter writes the root attributes and title through `SvgAccessibilityWriter`, passes `CreateShapeAction` as the shape callback, and opens a labelled group for structure tags from `ForTag` (found by T29.10.03, which built the writer without touching the emitter).
- Tests: tests/PowerSharp.Export.Svg.Tests/Accessibility/SvgAccessibilityExportTests.cs, and the axe-core check in the browser harness once it exists.

### S29.11 — Formatting callbacks and event attributes

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.01
- Spec: FR-SVG-086..089, TR-SVG-005
- Story: As a web developer, I want to set IDs, classes, data attributes and, when I opt in, event handlers on exported shapes and text spans, so that I can script and style SVG slides safely.
- Acceptance criteria:
  1. Callbacks run once per shape group and run span in document order with validated inputs.
  2. Event handlers appear only with `AllowEventAttributes`; the security suite finds no other active content.

#### T29.11.01 — Callback contexts

- Status: done
- Estimate: M
- Depends on: T29.01.04
- Spec: FR-SVG-086, FR-SVG-087
- Files: src/PowerSharp.Export.Svg/Callbacks/SvgShapeContext.cs, src/PowerSharp.Export.Svg/Callbacks/SvgTextSpanContext.cs, src/PowerSharp.Export.Svg/Callbacks/SvgCallbacks.cs
- Done when: Contexts expose refs, model nodes, IDs, classes, data attributes and ARIA labels with validation; callbacks are invoked in document order; exceptions abort with `PS2909` and the ref.
- Tests: tests/PowerSharp.Export.Svg.Tests/Callbacks/SvgCallbackTests.cs (order, validation errors, exception wrapping).

#### T29.11.02 — Opt-in event attributes

- Status: done
- Estimate: S
- Depends on: T29.11.01
- Spec: FR-SVG-088, FR-SVG-089
- Files: src/PowerSharp.Export.Svg/Callbacks/SvgEventAttributes.cs, src/PowerSharp.Export.Svg/SvgEvent.cs
- Done when: Handlers map to the 19 attribute names, are escaped and length-limited, are written only with `AllowEventAttributes`, and are otherwise dropped with one `PS2910` and counted.
- Tests: tests/PowerSharp.Export.Svg.Tests/Callbacks/SvgEventAttributesTests.cs (each event name, escaping of quotes and `]]>`, drop path).

#### T29.11.03 — Security suite

- Status: done
- Estimate: S
- Depends on: T29.11.02, T29.10.01
- Spec: TR-SVG-005
- Files: tests/PowerSharp.Export.Svg.Tests/Security/SvgSecurityTests.cs
- Done when: Pages assembled from the emitter and seeded random pages are scanned for `<script>`, `<foreignObject>`, `javascript:`, entity declarations and `on*` attributes, which may appear only in opt-in fixtures; hostile alternate text, handler text and file names stay escaped.
- Tests: The security tests themselves, including SVG pictures with embedded scripts as input.

#### T29.11.04 — Security scan of whole exports and scripted pictures

- Status: done
- Estimate: S
- Depends on: T29.11.03, T29.07.01, T29.02.03
- Spec: TR-SVG-005
- Files: tests/PowerSharp.Conformance/Svg/SvgExportSecurityTests.cs
- Done when: Every corpus export and every export of the SVG fuzz target is passed through the `SvgActiveContentScanner` of T29.11.03, and SVG pictures containing scripts, event attributes and `javascript:` links are exported without any of them.
- Tests: The tests themselves, with a scripted SVG picture fixture.

### S29.12 — Shape export

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.02, S24.01
- Spec: FR-SVG-100..103
- Story: As a developer, I want any single shape exported as SVG or EMF with frame and rotation control, so that I can reuse slide graphics elsewhere.
- Acceptance criteria:
  1. Every shape kind in the corpus exports alone and matches its appearance on the slide.
  2. Frame size and rotation options behave as specified.

#### T29.12.01 — Shape page bounds and options

- Status: done
- Estimate: M
- Depends on: T29.02.03
- Spec: FR-SVG-100, FR-SVG-101
- Files: src/PowerSharp.Export.Svg/ShapeExport/ShapeExportBounds.cs
- Done when: The shape page from scene construction sets the `viewBox` or EMF frame to visual bounds or, with `UseFrameSize`, to the frame with clipping; `UseFrameRotation = false` renders without rotation and keeps flips.
- Tests: tests/PowerSharp.Export.Svg.Tests/ShapeExport/ShapeExportBoundsTests.cs (shadows beyond the frame, rotated and flipped shapes).

#### T29.12.02 — Shape kinds and identity

- Status: done
- Estimate: S
- Depends on: T29.12.01
- Spec: FR-SVG-102, FR-SVG-103
- Files: tests/PowerSharp.Export.Svg.Tests/ShapeExport/ShapeKindExportTests.cs
- Done when: Auto shapes, groups, pictures, tables, charts, SmartArt, OLE previews and media posters export alone with their ID, `data-ref` and callbacks.
- Tests: The shape-kind tests with visual comparison to the shape's region on the rendered slide.

### S29.13 — EMF writer core and dual mode

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S03.01, S27.02, S14.05
- Spec: FR-SVG-110..116, FR-SVG-130..133, SR-SVG-040, RR-SVG-011
- Story: As an Office integrator, I want slides exported as EMF+ dual metafiles with correct headers, units and object tables, so that PowerPoint, Word and GDI-only consumers display them.
- Acceptance criteria:
  1. An empty slide exports to a valid dual EMF that the chapter 14 interpreter reads in both record paths.
  2. Record order, header fields and object allocation are deterministic.

#### T29.13.01 — Record writer and header

- Status: done
- Estimate: M
- Depends on: T29.01.01
- Spec: FR-SVG-110..112, FR-SVG-115
- Files: src/PowerSharp.Export.Svg/Emf/EmfRecordWriter.cs, src/PowerSharp.Export.Svg/Emf/EmfHeaderWriter.cs
- Done when: Records are written little-endian with 4-byte alignment; the header with extensions, frame, bounds, reference device sizes and UTF-16LE description is patched at the end with exact byte, record and handle counts; mapping-mode records set the 1/20 pt logical space.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfHeaderWriterTests.cs (golden header bytes, frame rounding, counts).

#### T29.13.02 — EMF+ comments and modes

- Status: done
- Estimate: S
- Depends on: T29.13.01
- Spec: FR-SVG-113, FR-SVG-114
- Files: src/PowerSharp.Export.Svg/Emf/EmfPlusCommentWriter.cs
- Done when: The EMF+ header (version, dual flag, reference type, logical DPI), EMF+ records packed into `EMR_COMMENT` records with the `EMF+` identifier, `EmfPlusEndOfFile`, and the three modes are written.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfPlusCommentWriterTests.cs (dual flag per mode, packing limits).

#### T29.13.03 — Transforms, state and object tables

- Status: done
- Estimate: M
- Depends on: T29.13.02
- Spec: FR-SVG-116, FR-SVG-130, FR-SVG-131, SR-SVG-040
- Files: src/PowerSharp.Export.Svg/Emf/EmfStateWriter.cs, src/PowerSharp.Export.Svg/Emf/EmfPlusObjectTable.cs
- Done when: Transform pushes and pops map to EMF+ save, multiply (prepend) and restore and to GDI save, modify (left multiply) and restore; the 64-slot EMF+ object table uses deterministic least-recently-used allocation; GDI objects are deleted when unused; large objects use continuation records.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfPlusObjectTableTests.cs (slot reuse, continuation of a 200 KB image object).

#### T29.13.04 — Rendering hints, background and ignored commands

- Status: done
- Estimate: XS
- Depends on: T29.13.03
- Spec: FR-SVG-132, FR-SVG-133
- Files: src/PowerSharp.Export.Svg/Emf/EmfPageEmitter.cs
- Done when: Rendering hints are set once, the background is a filled rectangle, and links, tags and artifacts are skipped.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfPageEmitterTests.cs.

### S29.14 — EMF+ and GDI drawing

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.13, S03.04, S25.06
- Spec: FR-SVG-117..129, FR-SVG-134, SR-SVG-041..046, RR-SVG-010
- Story: As an Office integrator, I want shapes, gradients, images and text drawn with matching EMF+ and GDI records, so that the metafile looks right in every consumer.
- Acceptance criteria:
  1. The conformance scenes reach RR-SVG-010 through both record paths.
  2. Transparency, blends and effects become islands only where EMF cannot express them.

#### T29.14.01 — Paths, fills and strokes

- Status: done
- Estimate: M
- Depends on: T29.13.03
- Spec: FR-SVG-117..120, SR-SVG-041, SR-SVG-042, SR-SVG-046
- Files: src/PowerSharp.Export.Svg/Emf/EmfPathWriter.cs, src/PowerSharp.Export.Svg/Emf/EmfPenWriter.cs
- Done when: Paths become EMF+ path objects and GDI path brackets with fill modes; solid brushes and pens with caps, joins, miter limits, dash patterns, hairlines and the square-cap dash outline conversion are written; GDI alpha content becomes alpha-blended islands.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfPathWriterTests.cs and stroke visual scenes through both paths.

#### T29.14.02 — Gradients and texture brushes

- Status: done
- Estimate: M
- Depends on: T29.14.01, T27.02.05
- Spec: FR-SVG-121..125
- Files: src/PowerSharp.Export.Svg/Emf/EmfGradientWriter.cs, src/PowerSharp.Export.Svg/Emf/EmfTextureBrushWriter.cs
- Done when: Linear gradients use widened rectangles with remapped preset colors and wrap modes; radial gradients use path-gradient brushes with an outer fill; rectangle gradients use the decomposition; textures use wrap modes; GDI records draw non-solid fills as clipped islands.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfGradientWriterTests.cs (rectangle and stop remapping math) and gradient visual scenes.

#### T29.14.03 — Images

- Status: done
- Estimate: S
- Depends on: T29.14.01
- Spec: FR-SVG-126, SR-SVG-043
- Files: src/PowerSharp.Export.Svg/Emf/EmfImageWriter.cs
- Done when: Images become EMF+ bitmap objects (PNG or JPEG, pass-through when eligible) drawn with `EmfPlusDrawImagePoints` with opacity premultiplied, and GDI `EMR_STRETCHDIBITS` or `EMR_ALPHABLEND` under the image transform.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfImageWriterTests.cs and rotated, cropped and transparent image scenes.

#### T29.14.04 — Text

- Status: done
- Estimate: M
- Depends on: T29.14.01
- Spec: FR-SVG-127, SR-SVG-044
- Files: src/PowerSharp.Export.Svg/Emf/EmfTextWriter.cs
- Done when: Outlines mode writes glyph paths; Glyphs mode writes `EmfPlusDrawDriverString` with font objects, glyph indices and positions, and GDI `EMR_EXTTEXTOUTW` with glyph indices and dx arrays for system fonts, falling back to outlines with `PS2912` otherwise.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfTextWriterTests.cs (dx rounding, fallback) and text scenes through both paths.

#### T29.14.05 — Layers, clips and islands

- Status: done
- Estimate: S
- Depends on: T29.14.01
- Spec: FR-SVG-128, FR-SVG-129, SR-SVG-045
- Files: src/PowerSharp.Export.Svg/Emf/EmfLayerWriter.cs
- Done when: Single-command layers fold opacity into brush or pen alpha; other transparency, masks, blends and effects become islands drawn in both record sets; clips use EMF+ clip paths and GDI clip paths inside save and restore.
- Tests: tests/PowerSharp.Export.Svg.Tests/Emf/EmfLayerWriterTests.cs and transparency scenes.

#### T29.14.06 — EMF round-trip rendering suite

- Status: done
- Estimate: S
- Depends on: T29.14.02, T29.14.03, T29.14.04, T29.14.05
- Spec: FR-SVG-134, RR-SVG-010, TR-SVG-008
- Files: tests/PowerSharp.Export.Svg.Tests/Emf/EmfRoundTripTests.cs
- Done when: Every corpus slide exported to EMF is rendered by the chapter 14 interpreter through the EMF+ path and the GDI-only path and compared with the managed rasterizer within RR-SVG-010.
- Tests: The round-trip tests themselves with per-slide reports.

### S29.15 — AI surface: SVG and EMF parameters and preflight

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T27.22.02, T27.22.03, S29.02
- Spec: FR-SVG-150..156, TR-SVG-011
- Story: As an AI agent, I want to export slides and shapes as SVG or EMF with every option through the shared export request, while scripts stay out of reach, so that I can produce web and Office graphics safely.
- Acceptance criteria:
  1. Every option except callbacks and event handlers is reachable.
  2. `PSA2901`–`PSA2904` and PSL2901–PSL2903 behave as specified.

#### T29.15.01 — SVG and EMF request contracts and mapping

- Status: done
- Estimate: M
- Depends on: T29.02.01
- Spec: FR-SVG-150, FR-SVG-154
- Files: src/PowerSharp.Export.Svg/Requests/SvgExportRequest.cs, src/PowerSharp.Export.Svg/Requests/EmfExportRequest.cs, src/PowerSharp.Export.Svg/Requests/SvgRequestMapper.cs
- Done when: The `svg` and `emf` objects of spec §12.1 map to the options (presets applied first) with ranges and JSON Pointers; a coverage test fails when an option has no request field.
- Tests: tests/PowerSharp.Export.Svg.Tests/Requests/SvgRequestMapperTests.cs.

#### T29.15.02 — Shapes, attributes and validation errors

- Status: done
- Estimate: S
- Depends on: T29.15.01, T27.22.03, T27.22.06
- Spec: FR-SVG-151..154, FR-SVG-156
- Files: src/PowerSharp.Export.Svg/Requests/SvgRequestValidator.cs, src/PowerSharp.Conversion/Export/ExportFormatCatalog.cs
- Done when: `shapes` and `shapeAttributes` are validated (`PSA2901`, `PSA2902`); single-file targets for multi-file exports fail with `PSA2903`; event-handler fields fail with `PSA2904`; the catalog lists `svg` and `emf`.
- Tests: tests/PowerSharp.Export.Svg.Tests/Requests/SvgRequestValidatorTests.cs.

#### T29.15.03 — Preflight rules and code catalog

- Status: done
- Estimate: S
- Depends on: T27.23.01
- Spec: FR-SVG-155
- Files: src/PowerSharp.Export.Svg/Lint/SvgEffectsRule.cs, src/PowerSharp.Export.Svg/Lint/SvgOutlinedTextRule.cs, src/PowerSharp.Export.Svg/Lint/EmfGdiFallbackRule.cs, docs/agents/codes/PS29xx.md, docs/agents/codes/PSA29xx.md, docs/agents/codes/PSL29xx.md
- Done when: PSL2901–PSL2903 run under `export:svg` and `export:emf` with the shared rules, and catalog entries exist for every chapter 29 code.
- Tests: tests/PowerSharp.Export.Svg.Tests/Lint/SvgPreflightRuleTests.cs (positive and negative fixtures).

### S29.16 — Visual, accessibility and conformance testing

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.08, S29.10, S36.04, S36.06
- Spec: TR-SVG-001..004, TR-SVG-006, TR-SVG-007, TR-SVG-009, TR-SVG-010, RR-SVG-001..007
- Story: As a maintainer, I want SVG output checked in real browsers, against the DTD and for determinism, so that regressions are caught early.
- Acceptance criteria:
  1. RR-SVG-001 holds in Chromium, Firefox and WebKit.
  2. Snapshots, DTD validation and determinism run on every PR; fuzzing nightly.

#### T29.16.01 — Browser rendering harness

- Status: done
- Estimate: M
- Depends on: none
- Spec: TR-SVG-004, RR-SVG-001
- Files: tests/PowerSharp.Export.Svg.Tests/Visual/BrowserRenderer.cs, tests/PowerSharp.Export.Svg.Tests/Visual/SvgVisualTests.cs
- Done when: Playwright renders exported SVG in the three engines at 150 DPI and compares with the managed rasterizer through the S36.04 comparison, per profile, preset and text mode.
- Tests: The visual tests with per-slide reports.

#### T29.16.02 — Markup snapshots and DTD validation

- Status: done
- Estimate: S
- Depends on: T29.01.04
- Spec: TR-SVG-001..003
- Files: tests/PowerSharp.Export.Svg.Tests/Snapshots/SvgSnapshotTests.cs, tests/PowerSharp.Conformance/Svg/SvgDtdValidationTests.cs
- Done when: Conformance scenes match golden markup per profile and text mode; corpus exports are well-formed and validate against a cached SVG 1.1 DTD with DTD processing enabled only in this test.
- Tests: The snapshot and validation tests themselves.

#### T29.16.03 — Accessibility checks in the browser

- Status: done
- Estimate: S
- Depends on: T29.16.01, T29.10.03
- Spec: TR-SVG-006
- Files: tests/PowerSharp.Export.Svg.Tests/Visual/SvgAccessibilityTests.cs
- Done when: Accessibility fixtures embedded in a test page pass an automated checker (axe-core) with zero violations and expose the expected accessible names.
- Tests: The accessibility tests themselves.

#### T29.16.04 — Determinism, extraction and fuzzing

- Status: review (equal hashes of the platforms in the job determinism)
- Estimate: S
- Depends on: T29.09.03
- Spec: TR-SVG-007, TR-SVG-009, TR-SVG-010
- Files: tests/PowerSharp.Conformance/Svg/SvgDeterminismTests.cs, tests/PowerSharp.Export.Svg.Tests/Visual/SvgTextExtractionTests.cs, fuzz/PowerSharp.Fuzz.Svg/SvgExportFuzzTarget.cs
- Done when: SVG and EMF hashes match across runs, legs and parallelism; browser `textContent` equals source text for the multilingual corpus; random display lists produce well-formed output or documented errors.
- Tests: The determinism, extraction and fuzz tests themselves.

### S29.17 — Performance

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S29.02, S29.08, S29.14
- Spec: NFR-SVG-001..007, TR-SVG-013
- Story: As a web developer, I want SVG and EMF export fast enough for on-demand previews, so that slides can be served as vector graphics.
- Acceptance criteria:
  1. NFR-SVG-001 to NFR-SVG-005 are met on the benchmark corpus.
  2. The AOT smoke export to SVG and EMF has zero warnings.

#### T29.17.01 — Benchmarks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-SVG-001..004, TR-SVG-013
- Files: benchmarks/PowerSharp.Benchmarks/Svg/SvgExportBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Svg/EmfExportBenchmarks.cs, tools/reports/BenchmarkGate.cs, .github/workflows/nightly.yml
- Done when: Per-slide and deck export times, output sizes and allocated bytes are measured nightly. A size or an allocation that grows by more than 10% from the previous night fails the run; a time that does is a warning in the summary, because the runners differ in speed.
- Tests: The nightly benchmark run; tests/PowerSharp.Tools.Tests/Reports/BenchmarkGateTests.cs.

#### T29.17.02 — Memory, concurrency and AOT checks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-SVG-005..007
- Files: tests/PowerSharp.Export.Svg.Tests/Budgets/SvgBudgetTests.cs, tests/PowerSharp.Aot.Smoke/SvgSmoke.cs
- Done when: Page export memory stays within four times the output plus images; concurrent exports give identical bytes; the AOT smoke app exports SVG and EMF with zero warnings.
- Tests: The budget tests and the AOT smoke job.

### S29.18 — Documentation and samples

- Status: todo
- Milestone: M3
- Priority: P2
- Depends on: S29.11
- Spec: IR-SVG-001, IR-SVG-003, FR-SVG-088
- Story: As a developer, I want guides for SVG presets, fonts, callbacks and EMF modes, so that I can choose options quickly and use callbacks safely.
- Acceptance criteria:
  1. The guide explains presets, profiles, text modes, resources, callbacks and the event-attribute opt-in with its risks.
  2. Samples build and run in CI.

#### T29.18.01 — SVG and EMF guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: IR-SVG-001, IR-SVG-003, FR-SVG-088
- Files: docs/guides/svg-emf-export.md
- Done when: The guide covers presets and profiles, text and font modes with the hybrid rule, effects, external resources, accessibility, callbacks and event attributes (with security guidance), shape export and EMF modes.
- Tests: Docs link checker and snippet compilation.

#### T29.18.02 — Samples

- Status: done
- Estimate: S
- Depends on: none
- Spec: IR-SVG-001
- Files: samples/SvgExport/Program.cs, samples/EmfExport/Program.cs
- Done when: Samples export a deck to SVG files with shared resources, a shape to SVG with a class callback, and a slide to dual EMF.
- Tests: CI builds and runs the samples and checks the outputs are well-formed.
