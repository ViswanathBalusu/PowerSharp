# E24 — Scene construction and page layouts

- Status: todo
- Milestones: M2, M3, M4, M7
- Priority: P0
- Spec: [24-scene-construction.md](../spec/24-scene-construction.md)
- Depends on: E03, E07, E08, E09, E11, E12, E14, E25
- Goal: `PowerSharp.Rendering` turns every page of a presentation (slides, layouts, masters, notes pages, handout pages and shape images) into one deterministic display list per page with scene metrics, links and structure tags, so that every backend, exporter, vision render and layout lint rule draws and measures the same scene.

## Scope

Render sessions, page enumeration and page geometry; slide, layout and master composition with backgrounds, `showMasterSp`, placeholder visibility, hidden shapes, groups, z-order, scene limits and per-page colour maps; emission of shape transforms, geometry, fills, lines, arrowheads, compound and sketched lines; text emission (glyph runs, run fills and outlines, highlights, decorations, bullets, fields, vertical text, columns, overflow clipping, run effects, WordArt warps); effect stacks, the effect DAG approximation and 3D approximations; pictures and picture fills; graphic-frame contributors and fallbacks for tables, charts, SmartArt, math, OLE objects, media, ink, zoom objects and 3D models; shared master and layout sub-lists and session caches; notes pages, comments areas and handout pages; rendering options; black-and-white and grayscale output; thumbnails and shape images; links, structure tags, reading order and element markers at shape, paragraph, run, word and letter granularity; vector shape pages; scene metrics, the overlay hook and scene overrides; parallel, cancellable and deterministic page building; the public rendering entry points; the chapter 24 AI surface (measured `DeckView` fields, `setBlackWhiteMode`, `setBackgroundGraphicsVisible`, PSL2401–PSL2407); snapshot, visual, performance and fuzz testing; docs and samples.

Out of scope: display-list types, the builder and the backend contract (E03); rasterization and raster files (E25); the native core (E26); font resolution and text layout (E12); preset and custom geometry evaluation (E09); the model and meaning of fill, line, effect and 3D properties (E10); table, chart, SmartArt and math layout (E13, E17, E18, E19); media, OLE, ink and zoom models (E15); exporters (E27–E30); timeline evaluation (E20); deck-wide transformations such as slide-size reflow (E40). Element-specific rules that area epics contribute through their own rendering-contribution stories (E07, E09, E10, E13, E20) plug into the pipeline and contracts built here.

## Exit criteria

1. The display-list snapshot suites for every functional group of chapter 24 §4 pass on all Tier 1 RIDs: composition, transforms, fills, lines, text, pictures, frame hooks, links, metrics and the determinism suite (TR-SCN-001, TR-SCN-003..007, TR-SCN-010, TR-SCN-011, TR-SCN-015..017).
2. The scene visual corpus reaches a median SSIM ≥ 0.95 and a 5th percentile ≥ 0.90 against PowerPoint references (TR-SCN-002, M2 target), with the per-slide report published by the nightly visual job.
3. Golden images for notes pages from the notes master, slide-with-notes in both placements, all nine handout kinds in both orders and comments areas in both placements pass (TR-SCN-012).
4. Structure-tree dumps of tagged display lists match their golden files, and the same decks pass the E27 PDF/UA-2 validation (TR-SCN-014).
5. Building every page of every deck in the PPTX fuzz corpus raises no exception and stays within the scene limits (TR-SCN-018).
6. `setBlackWhiteMode`, `setBackgroundGraphicsVisible` and PSL2401–PSL2407 have the operation and lint tests chapter 38 requires (TR-SCN-020).
7. Every P0 requirement of chapter 24 is implemented, the public scene API is in `PublicAPI.Unshipped.txt` with XML documentation, and NativeAOT and trimming analysis report zero warnings for scene code (NFR-SCN-008).

## Stories

### S24.01 — Scene builder skeleton and slide composition

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.02, S07.01, S07.02, S01.06, S08.02
- Spec: FR-SCN-001..007, FR-SCN-020..023, FR-SCN-040..051, FR-SCN-070..075, SR-SCN-003..008, RR-SCN-001..002, RR-SCN-007, SR-SCN-009, SR-SCN-016, FR-SCN-500
- Story: As a rendering developer, I want a render session that snapshots a presentation and composes each slide from its background, master, layout and slide content in PowerPoint's order, so that every later scene feature plugs into one correct and balanced page pipeline.
- Acceptance criteria:
  1. Building a page after the presentation changed throws `InvalidOperationException` naming both versions, and concurrent builds of different pages give the same results as sequential builds.
  2. Display-list snapshots show the correct layering for every slide × layout `showMasterSp` combination, with master and layout content inside layout artifacts.
  3. Empty placeholders, hidden shapes, over-deep groups, invalid page sizes and missing layouts or masters behave as FR-SCN-044, FR-SCN-046, FR-SCN-048, FR-SCN-022 and FR-SCN-049 state, reporting `PS2409`, `PS2410` and `PS2401`.
  4. Every element is enclosed in an element marker with its canonical ref, every scoped command opened for an element is closed before the next element starts, and elements keep `p:spTree` order.

#### T24.01.01 — Render session, scene page and initial options

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-SCN-001, FR-SCN-002, FR-SCN-005, FR-SCN-007
- Files: src/PowerSharp.Rendering/Scene/RenderSession.cs, src/PowerSharp.Rendering/Scene/ScenePage.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs, src/PowerSharp.Rendering/Scene/OutputColorMode.cs, src/PowerSharp.Rendering/Scene/BlackWhiteConversion.cs, src/PowerSharp.Rendering/Scene/Session/SessionSnapshot.cs, src/PowerSharp.Rendering/PublicAPI.Unshipped.txt
- Done when: `RenderSession.Create(presentation, options)` captures `Presentation.Version`, the options and the font provider in an immutable `SessionSnapshot`; `BuildPage` throws `InvalidOperationException` naming the captured and the current version once the presentation has changed; concurrent `BuildPage` calls for different pages share only immutable or thread-safe state; `Dispose` releases session caches while returned `ScenePage` display lists stay usable; `RenderOptions` exists as a sealed record with the members this story needs (`IncludeHiddenSlides`, `RenderHiddenShapes`, `RenderEmptyPlaceholders`, `ColorMode`, `Diagnostics`), and the `OutputColorMode` and `BlackWhiteConversion` enums of chapter 24 §3.3 exist; scene code reads the model only through effective-value accessors and never calls a mutating member.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Session/RenderSessionTests.cs (captured version; a mutation followed by `BuildPage` throws with both versions in the message; eight threads building eight pages produce the same debug text as sequential builds; a display list stays readable after `Dispose`; `Presentation.Version` is unchanged after building every page of a fixture deck).

#### T24.01.02 — Page references, selection and page geometry

- Status: done
- Estimate: M
- Depends on: T24.01.01
- Spec: FR-SCN-003, FR-SCN-004, FR-SCN-006, FR-SCN-020, FR-SCN-021, FR-SCN-022, FR-SCN-023, SR-SCN-004, SR-SCN-006
- Files: src/PowerSharp.Rendering/Scene/PageRef.cs, src/PowerSharp.Rendering/Scene/PageSelection.cs, src/PowerSharp.Rendering/Scene/PageLayoutOptions.cs, src/PowerSharp.Rendering/Scene/Session/PageEnumerator.cs, src/PowerSharp.Rendering/Scene/Session/PageGeometry.cs
- Done when: `PageRef`, `ScenePageKind`, `PageSelection` (`AllSlides`, `Slides`, `SlideRange`, `IncludeHidden`) and the page-layout records of chapter 24 §3.3 (`SlidePageLayout`, `NotesPageLayout`, `HandoutPageLayout`, `CommentsAreaOptions` and their enums) exist, with `RenderOptions.PageLayout` defaulting to `SlidePageLayout.Default`; `GetPages` returns one slide page per selected slide, excluding slides with `p:sld@show="0"` unless `IncludeHiddenSlides` or `IncludeHidden` is set, and addresses layout, master, notes-master and handout-master pages by `PageKind`; page sizes come from `p:sldSz` (slides, layouts, masters) or `p:notesSz` (notes and handout kinds) converted with `emu / 12700.0`; a zero, negative or over-limit size (a side outside the `ST_SlideSizeCoordinate` range 914,400–51,206,400 EMU) is clamped into that range with `PS2410`, while zero or negative sizes become 720 × 540 pt; `PageInfo` carries the chapter 03 kind (`ShapeImage` → `ShapeThumbnail`, layout and master kinds → `Other`), the zero-based index, the label (slide number counted from `p:presentation@firstSlideNum`, hidden slides included) and the presentation default language. Notes and handout page counts are added by T24.09.01 and T24.11.01.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Session/PageEnumerationTests.cs (hidden slide excluded, then included by either flag; `SlideRange(1, 2)` bounds and out-of-range indices; `firstSlideNum="5"` with a hidden second slide gives labels 5, 6 and 7; size 0 × 0 gives 720 × 540 pt and 60,000,000 × 1 EMU gives 51,206,400 × 914,400 EMU, with one `PS2410` each; a notes-master page uses `p:notesSz`).

#### T24.01.03 — Scene builder pipeline, element emission skeleton and test environment

- Status: done
- Estimate: M
- Depends on: T24.01.02, S03.09, T36.01.01
- Spec: FR-SCN-007, FR-SCN-040, FR-SCN-500, RR-SCN-001, RR-SCN-002, FR-DLS-019
- Files: src/PowerSharp.Rendering/Scene/Building/SceneBuilder.cs, src/PowerSharp.Rendering/Scene/Building/ElementEmitter.cs, src/PowerSharp.Rendering/Scene/Building/EmissionScope.cs, src/PowerSharp.Rendering/Scene/Building/PageBuildState.cs, tests/PowerSharp.Rendering.Tests/Scene/Testing/TestSceneEnvironment.cs
- Done when: `SceneBuilder` runs the stages of chapter 24 §3.2 in order for one page (page source and colour map, background, master content, layout content, page content, overlay, metrics); `ElementEmitter` dispatches auto shapes, connectors, groups, pictures, graphic frames, content parts and unknown shapes to per-kind emitters with the per-element order geometry → fill → text → line → effects wrap → links → structure, inside `BeginElement(ref)`/`EndElement` markers carrying the canonical `ElementRef` (group markers enclose their children's, and master and layout shapes carry master or layout refs); `EmissionScope` closes every transform, clip, layer, tag and artifact an element opened before its next sibling, and a debug assertion compares the scope depth before and after each element; elements are never reordered; `TestSceneEnvironment` gives scene tests a fixed `FakeTimeProvider` (2024-01-15T10:30:00Z), the bundled test fonts with system fonts disabled, a recording diagnostics sink and the chapter 03 snapshot helper.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Building/SceneBuilderTests.cs (stage order through a recording emitter; an emitter throwing mid-element leaves the builder balanced; five shapes keep z-order; element annotations nest for a group and its children).

#### T24.01.04 — Master, layout and slide layering

- Status: done
- Estimate: M
- Depends on: T24.01.03
- Spec: FR-SCN-040, FR-SCN-041, FR-SCN-042, FR-SCN-043, FR-SCN-045, SR-SCN-003, RR-SCN-007
- Files: src/PowerSharp.Rendering/Scene/Composition/SlidePageComposer.cs, src/PowerSharp.Rendering/Scene/Composition/MasterContentVisibility.cs
- Done when: Slide pages emit the background, the master's non-placeholder shapes, the layout's non-placeholder shapes and every slide shape in `p:spTree` order; master content is shown only when neither the slide nor its layout has `showMasterSp="0"`, and layout content only when the slide does not (an absent attribute means true); master and layout content is enclosed in `BeginArtifact(Layout)`/`EndArtifact` in every display list, tagged or not; master and layout placeholders never draw on slide pages; layout pages draw their own placeholders with their text and the master content unless the layout hides it; master pages draw their own placeholders.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Composition/MasterLayoutLayeringTests.cs (snapshots for the four slide × layout `showMasterSp` combinations; a layout page with and without hidden master content; master title placeholder text absent from slide pages; artifact kinds visible in the debug text).

#### T24.01.05 — Placeholder visibility, empty placeholders and hidden shapes

- Status: done
- Estimate: M
- Depends on: T24.01.04
- Spec: FR-SCN-043, FR-SCN-044, FR-SCN-046, SR-SCN-009
- Files: src/PowerSharp.Rendering/Scene/Composition/PlaceholderFilter.cs, src/PowerSharp.Rendering/Scene/Composition/HiddenShapeFilter.cs
- Done when: A placeholder is empty when no paragraph contains characters, fields or inline objects and it holds no picture and no graphic; empty placeholders emit no commands unless `RenderEmptyPlaceholders` is true, in which case their fill, outline and prompt text (the custom prompt, else the layout placeholder's text) are drawn; header, footer, date and slide-number content appears only where the slide itself has those placeholder shapes; shapes with `cNvPr@hidden="1"` are skipped unless `RenderHiddenShapes` is true, and a hidden group hides all of its descendants.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Composition/PlaceholderVisibilityTests.cs (empty title placeholder with and without `RenderEmptyPlaceholders`; custom prompt versus layout prompt text; a layout footer placeholder not drawn on a slide without one; a hidden group with a visible child; `RenderHiddenShapes` draws both).

#### T24.01.06 — Background resolution and emission

- Status: done
- Estimate: M
- Depends on: T24.01.04
- Spec: FR-SCN-070, FR-SCN-071, FR-SCN-072, FR-SCN-073, FR-SCN-075, SR-SCN-007
- Files: src/PowerSharp.Rendering/Scene/Background/BackgroundResolver.cs, src/PowerSharp.Rendering/Scene/Background/BackgroundEmitter.cs, src/PowerSharp.Rendering/Scene/Building/IFillEmitter.cs
- Done when: The effective background is the first `p:bg` found on the slide, then the layout, then the master (notes slide then notes master for notes pages, the handout master for handout pages), else white; `p:bgPr` contributes its fill over the page with `shadeToTitle` ignored and hands its effects to the effect wrapper; `p:bgRef@idx` 1–999 selects theme fill style entry idx and 1001 and above background fill style entry idx − 1000 through `EffectiveTheme.GetFillStyle`/`GetBackgroundStyle`, with the `p:bgRef` colour replacing `phClr`, while 0 and 1000 mean no background; an opaque solid background sets `DisplayList.Background`, and any other background is a page-sized fill inside `BeginArtifact(Background)`; non-solid fills go through the `IFillEmitter` contract that T24.02.05 and T24.05.03 implement, and background effects are applied by T24.04.04.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Background/BackgroundResolutionTests.cs (slide, layout and master precedence; no background gives white; `idx` 0, 1, 3, 1000, 1001 and 1003 against a theme with three fill and three background styles; `phClr` replaced by the reference colour; a 50% alpha solid background emitted as an artifact fill rather than `DisplayList.Background`; a notes slide without `p:bg` uses the notes master background).

#### T24.01.07 — Group traversal, z-order and scene limits

- Status: done
- Estimate: M
- Depends on: T24.01.03
- Spec: FR-SCN-047, FR-SCN-048, FR-SCN-051, SR-SCN-016, RR-SCN-002
- Files: src/PowerSharp.Rendering/Scene/Composition/ShapeTreeWalker.cs, src/PowerSharp.Rendering/Scene/SceneLimits.cs, src/PowerSharp.Rendering/Scene/Building/SceneBudget.cs, src/PowerSharp.Rendering/Scene/Building/IGroupTransformSource.cs
- Done when: The walker visits shapes in `p:spTree` document order, including the `mc:AlternateContent` choice selected by chapter 06 processing and never its fallback, and emits each group's children in order inside a `PushTransform` whose matrix comes from `IGroupTransformSource` (the §6.2 formulas arrive with T24.02.01); a group becomes a layer only when it has effects, an opacity override or a `bwMode` that changes its children; `SceneLimits` (views of `MaxGroupDepth` 64 and `MaxShapesPerSlide` 100,000 from the chapter 05 catalog and of `MaxSceneCommandsPerPage` 1,000,000 and `MaxZoomDepth` 1) is exposed as `RenderOptions.Limits`; deeper groups are cut off and shapes or commands beyond the limits are dropped with one `PS2409` per page and limit, with every open scope closed; the command budget also stops emission below the display-list builder's own command limit, so the builder never throws.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Composition/ShapeTreeWalkerTests.cs (document order across three nested groups; AlternateContent choice drawn and fallback not; 70-level nesting cut at 64 with one `PS2409`; `MaxShapesPerSlide = 10` on a 12-shape slide draws 10 shapes; `MaxSceneCommandsPerPage = 50` stops with balanced scopes; a group with an outer shadow becomes a layer and a plain group does not).

#### T24.01.08 — Per-page colour map and missing layout or master

- Status: done
- Estimate: S
- Depends on: T24.01.04
- Spec: FR-SCN-049, FR-SCN-050
- Files: src/PowerSharp.Rendering/Scene/Composition/PageColorContext.cs, src/PowerSharp.Rendering/Scene/Composition/SlidePageComposer.cs
- Done when: Each page resolves its `EffectiveTheme` once through `SlideBase.GetEffectiveTheme()` (master `p:clrMap` with the layout and slide `p:clrMapOvr`), and every colour of master, layout and slide content on that page resolves through it, so one master shape renders with different colours on slides with different overrides; a slide whose layout or master is missing renders the parts that exist and reports `PS2401` once per slide.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Composition/PageColorMapTests.cs (a master shape filled with `bg2` and outlined with `tx1` on two slides, one with an inverted override; a slide with a dangling layout relationship renders its own shapes and reports `PS2401` once).

#### T24.01.09 — Rendering uses the fonts of the load

- Status: done
- Estimate: S
- Depends on: T24.01.01
- Spec: FR-LYT-401, FR-DOM-300
- Files: src/PowerSharp.Rendering/Scene/SessionFonts.cs, src/PowerSharp/LoadOptions.cs
- Done when: Layout, rendering and export of a loaded presentation use `LoadOptions.Fonts` when the options of the render name no fonts of their own, as the documentation of the option says. Today they read `RenderOptions.Fonts` only.
- Tests: A deck loaded with a memory font and no system fonts renders and exports with that font; fonts of the render options win.

### S24.02 — Shape geometry, fill and line rendering

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T24.01.07, S09.03, S09.04, S10.01, S10.02, S03.03, S03.04
- Spec: FR-SCN-090..106, FR-SCN-108, SR-SCN-012..014, RR-SCN-011, RR-SCN-013, RR-SCN-003, TR-SCN-004
- Story: As a rendering developer, I want every shape's transform, geometry, fill and outline emitted as PowerPoint draws them, so that all backends show the same outlines, paints, dashes and arrowheads.
- Acceptance criteria:
  1. Page transforms of rotated, flipped and nested-group shapes match analytic expectations within 1e-4 pt.
  2. Every fill kind becomes the display-list paint of chapter 24 §6.4, including path fill modes, `rotWithShape` and group fills.
  3. Every preset dash, custom dash, compound line type, inset alignment and arrowhead type and size has a display-list snapshot.
  4. Shapes without effects are not wrapped in layers, and hairlines stay width 0.

#### T24.02.01 — Shape and group transforms

- Status: done
- Estimate: M
- Depends on: T24.01.07
- Spec: FR-SCN-090, TR-SCN-004
- Files: src/PowerSharp.Rendering/Scene/Geometry/SceneTransforms.cs, src/PowerSharp.Rendering/Scene/Geometry/GroupTransformSource.cs
- Done when: `SceneTransforms.Shape` returns M = T(−e ÷ 2) × S(f_x, f_y) × R(θ) × T(o + e ÷ 2) and `SceneTransforms.Group` returns G = T(−c_o) × S(e_g ÷ c_e) × T(−e_g ÷ 2) × S(f_g) × R(θ_g) × T(o_g + e_g ÷ 2), using scale 1 on an axis whose child extent is 0, with all EMU values converted to points first and rotations read as clockwise 60,000ths of a degree; a shape's page transform is its M followed by the G of each ancestor from the innermost out; `GroupTransformSource` implements the contract of T24.01.07 with these formulas.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Geometry/SceneTransformsTests.cs (analytic corner positions for 30° rotation, `flipH`, `flipV`, both flips, a group scaling 2× with a child offset, three nested groups and a zero child extent, compared within 1e-4 pt).

#### T24.02.02 — Geometry path emission and path fill modes

- Status: done
- Estimate: M
- Depends on: T24.02.01
- Spec: FR-SCN-091, FR-SCN-092, FR-SCN-108, SR-SCN-013, RR-SCN-013
- Files: src/PowerSharp.Rendering/Scene/Geometry/ShapePathEmitter.cs, src/PowerSharp.Rendering/Scene/Geometry/PathFillModeColors.cs
- Done when: The chapter 09 `EvaluatedGeometry` for the shape's extents and adjust values becomes one display-list path per geometry path, each keeping its own fill mode, stroke flag and fill rule; `fill="none"` suppresses the fill of that path and `stroke="0"` its outline; `darken`, `darkenLess`, `lighten` and `lightenLess` shade or tint every resolved fill colour by 60%, 80%, 60% and 80% (chapter 08 shade and tint transforms) before emission; per element the order is fill, then text, then outline; a shape with fill, text and outline and no effects is never wrapped in a layer.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Geometry/ShapePathEmitterTests.cs (snapshots for `can`, `cube`, `donut` and `smileyFace` checking path count, fill-mode colours and the absence of layers; a custom geometry with `stroke="0"` on one of two paths).

#### T24.02.03 — Solid fills and linear gradients

- Status: done
- Estimate: M
- Depends on: T24.02.02
- Spec: FR-SCN-093, FR-SCN-094, SR-SCN-012
- Files: src/PowerSharp.Rendering/Scene/Paints/SolidPaintMapper.cs, src/PowerSharp.Rendering/Scene/Paints/LinearGradientMapper.cs, src/PowerSharp.Rendering/Scene/Paints/GradientStops.cs
- Done when: Solid fills become `SolidPaint` with the colour resolved through the page's effective theme, alpha included; linear gradients compute start and end per §6.4 for `scaled="1"` (unit square, d = (cos θ, sin θ), L = |cos θ| + |sin θ|, paint transform S(B.w, B.h) × T(B.origin)) and `scaled="0"` (L = |B.w cos θ| + |B.h sin θ| around the centre of B), with the gradient box B adjusted by `a:tileRect` insets; stops come from `a:gs@pos` (1/100,000 → [0, 1]) in document order with resolved colours; a gradient without `a:lin` or `a:path` is linear at 90°.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/LinearGradientMapperTests.cs (angles 0°, 45°, 90°, 135°, 210° and 330° on a 2:1 box with `scaled` on and off against closed-form start and end points; a gradient without `a:lin`; stop positions 0, 33,333 and 100,000; a 40% alpha solid fill).

#### T24.02.04 — Path gradients and rotWithShape

- Status: done
- Estimate: M
- Depends on: T24.02.03
- Spec: FR-SCN-094, FR-SCN-095, SR-SCN-012
- Files: src/PowerSharp.Rendering/Scene/Paints/PathGradientMapper.cs, src/PowerSharp.Rendering/Scene/Paints/FillRotation.cs
- Done when: `path="circle"` becomes `RadialGradientPaint` with focal and end centres at the centre of the `a:fillToRect` focus and a radius equal to the distance from it to the farthest corner of B; `rect` becomes `RectGradientPaint` with the focus rectangle and B; `shape` becomes `ShapeGradientPaint` with the transformed geometry outline and the focus rectangle; stop 0 lies at the focus and stop 1 at the boundary; with `rotWithShape` true or absent the paint transform includes the shape rotation and flips, and with false it includes only the translation and extents of the unrotated box placed at the rotated box's centre.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/PathGradientMapperTests.cs (the centre and four corner `fillToRect` presets for each path type; a 45°-rotated shape with `rotWithShape` 0, 1 and absent against expected paint matrices).

#### T24.02.05 — Pattern and group fills and the fill emitter

- Status: done
- Estimate: M
- Depends on: T24.02.03, T24.01.06
- Spec: FR-SCN-096, FR-SCN-097, FR-SCN-098, FR-SCN-071
- Files: src/PowerSharp.Rendering/Scene/Paints/PatternPaintMapper.cs, src/PowerSharp.Rendering/Scene/Paints/GroupFillResolver.cs, src/PowerSharp.Rendering/Scene/Paints/FillEmitter.cs, src/PowerSharp.Rendering/Scene/Building/IPictureFillEmitter.cs
- Done when: Pattern fills become `PatternPaint` built from the chapter 10 preset definitions for every `ST_PresetPatternVal` value with resolved foreground and background colours; `a:grpFill` uses the nearest ancestor group's effective fill evaluated in the group's coordinate space, so one gradient spans all children; picture fills are delegated to `IPictureFillEmitter`, implemented by T24.05.03; `FillEmitter` implements the `IFillEmitter` contract of T24.01.06, so gradient and pattern slide backgrounds use the page as the fill box.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/FillEmitterTests.cs (snapshots for `pct50`, `dkDnDiag` and `zigZag` with theme colours; a group with `grpFill` children producing one gradient in group space across two children; a gradient slide background covering the page inside a background artifact).

#### T24.02.06 — Stroke style, hairlines and dashes

- Status: done
- Estimate: M
- Depends on: T24.02.02
- Spec: FR-SCN-099, FR-SCN-100, FR-SCN-101, FR-SCN-105, SR-SCN-014, RR-SCN-011
- Files: src/PowerSharp.Rendering/Scene/Strokes/StrokeStyleMapper.cs, src/PowerSharp.Rendering/Scene/Strokes/DashPatterns.cs
- Done when: Line widths convert from EMU to points; width 0 emits a width-0 stroke that is never widened; `a:noFill` lines emit no stroke; the 11 `ST_PresetLineDashVal` patterns of §6.5.1 scale by the line width and `a:custDash` `d`/`sp` pairs are read in 1/1000 percent of the width; with round or square caps the dash lengths are reduced by the cap extension so `sysDot` round-cap lines show round dots, and `CapsOnDashes` is true; joins `round`, `bevel` and `miter` (with `lim` in 1/1000 percent converted to a ratio) and caps `rnd`, `sq` and `flat` map to `StrokeStyle`; gradient and pattern line fills become the stroke paint.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/StrokeStyleMapperTests.cs (dash arrays for all 11 presets × 3 caps at widths 0.75 pt and 6 pt; custom dash of 300% on and 100% off; `lim="800000"` gives a miter limit of 8; width 0 stays 0; a gradient line paint).

#### T24.02.07 — Compound lines and inset alignment

- Status: done
- Estimate: M
- Depends on: T24.02.06
- Spec: FR-SCN-102, FR-SCN-103, RR-SCN-003
- Files: src/PowerSharp.Rendering/Scene/Strokes/CompoundLineExpander.cs, src/PowerSharp.Rendering/Scene/Strokes/InsetStrokeEmitter.cs
- Done when: `dbl` (1 : 1 : 1), `thickThin` (2 : 1 : 1), `thinThick` (1 : 1 : 2) and `tri` (1 : 1 : 2 : 1 : 1) split the width W into bands across the normal, and each line band is emitted with the line paint as one non-zero fill of the outline at its outer distance combined with the reversed outline at its inner distance, both built with the chapter 03 stroke-to-outline (no boolean union is needed); `algn="in"` on a closed path emits a stroke of width 2W inside an antialiased `PushClip` of the path interior with the path's fill rule; open paths use centre alignment.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/CompoundLineTests.cs (band offsets for each type at W = 9 pt on a rectangle; inset alignment on a closed ellipse and on an open arc; the clip's antialias flag set).

#### T24.02.08 — Arrowheads and connectors

- Status: done
- Estimate: M
- Depends on: T24.02.06
- Spec: FR-SCN-104, FR-SCN-106
- Files: src/PowerSharp.Rendering/Scene/Strokes/ArrowheadEmitter.cs, src/PowerSharp.Rendering/Scene/Strokes/LineEndShortening.cs
- Done when: `a:headEnd` and `a:tailEnd` of types `triangle`, `stealth`, `diamond`, `oval` and `arrow` with `w` and `len` of `sm`, `med` and `lg` (2b, 3b and 5b with b = max(W, 1 pt)) are emitted as separate paths after the stroke, on open paths only, with the tip at the path end and the axis along the end tangent; the line is shortened by the length for `triangle`, by 60% of the length for `stealth`, by W ÷ 2 for `arrow` and not at all for `diamond` and `oval`; `arrow` is an open V of two strokes with the line's width and join; connectors are emitted from the chapter 09 connector geometry through the same path and line pipeline.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/ArrowheadEmitterTests.cs (5 types × 3 widths × 3 lengths on a straight line checking tip position, shortening and path bounds; a closed rectangle with `headEnd` draws no head; a `curvedConnector3` with both ends).

### S24.03 — Text rendering integration

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T24.02.01, S11.03, S03.07
- Spec: FR-SCN-130..145, FR-SCN-147, SR-SCN-011, SR-SCN-015, RR-SCN-005..006, RR-SCN-018, FR-SCN-023, RR-SCN-003
- Story: As a rendering developer, I want text bodies laid out by chapter 12 and emitted as glyph runs with their fills, outlines, decorations, bullets and fields, so that slide text looks like PowerPoint's and stays searchable in every export.
- Acceptance criteria:
  1. Every visible run becomes a `DrawGlyphRun` with its source text, cluster map and language, and decorations, highlights and bullets are separate commands.
  2. Text under flips, `bodyPr@rot`, `upright` and vertical modes is placed as chapter 24 §6.2 defines.
  3. Every underline value, both strikethroughs, highlights, bullets and fields with a fixed `TimeProvider` have display-list snapshots.
  4. Every warp preset renders warped outlines plus invisible glyph runs with the original text.

#### T24.03.01 — Text box placement

- Status: done
- Estimate: M
- Depends on: T24.02.01
- Spec: FR-SCN-130, FR-SCN-131, FR-SCN-132, SR-SCN-011
- Files: src/PowerSharp.Rendering/Scene/Text/TextBoxPlacement.cs
- Done when: The text rectangle (geometry `a:rect` minus `lIns`, `tIns`, `rIns` and `bIns`, defaults 91,440, 45,720, 91,440 and 45,720 EMU) is placed by the shape transform M without mirroring glyphs; the text frame is rotated by θ + `bodyPr@rot`, plus 180° when `flipV` is set, about the placed rectangle's centre; with `upright="1"` the shape rotation is not applied and the text is laid out in the unrotated rectangle centred on the placed centre; `vert` and `vert270` add 90° and 270° and swap width and height for layout; the resulting `TextLayoutInput.TextRectangle`, frame matrix, `anchor`, `anchorCtr`, `wrap` and insets come from chapter 11 effective values.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/TextBoxPlacementTests.cs (`flipH`, `flipV`, both flips, `rot="5400000"`, `upright` on a 30°-rotated shape, and `vert` and `vert270` on a 2:1 box, comparing frame matrices and rectangle sizes with analytic values).

#### T24.03.02 — Glyph runs with clusters and language

- Status: done
- Estimate: M
- Depends on: T24.03.01, S12.05
- Spec: FR-SCN-130, FR-SCN-147, RR-SCN-005
- Files: src/PowerSharp.Rendering/Scene/Text/TextBodyEmitter.cs, src/PowerSharp.Rendering/Scene/Text/GlyphRunEmitter.cs
- Done when: Each text body is laid out once per page build through the chapter 12 `TextLayoutExtensions.Layout`, and each positioned glyph run becomes a `DrawGlyphRun` with its font face reference, em size, glyph IDs, advances and offsets, baseline origin, bidi level, language tag, source text and cluster map inside the text frame transform; lines keep the chapter 12 visual order; each text body follows the order of §6.6.1 (highlights, glyph runs with fills, decorations, run outlines, links); hyperlink runs record their line-box rectangles (`TextLayout.GetRangeRectangles`) for the link emitter of T24.15.02; the `TextLayout` is kept on the page build state for scene metrics.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/GlyphRunEmitterTests.cs (Latin, Arabic and mixed-direction paragraphs with the test fonts: cluster maps map back to the source text, language tags `en-US` and `ar-SA` are carried, run order matches visual order; a two-paragraph body snapshot; line-box rectangles recorded for a hyperlink run).

#### T24.03.03 — Run fills and run outlines

- Status: done
- Estimate: M
- Depends on: T24.03.02, T24.02.04, T24.02.06, T24.05.03
- Spec: FR-SCN-135, FR-SCN-136
- Files: src/PowerSharp.Rendering/Scene/Text/RunPaintMapper.cs, src/PowerSharp.Rendering/Scene/Text/TextClipFillEmitter.cs
- Done when: Solid run fills are the glyph-run fill paint; gradient and pattern run fills are paints mapped to the text-box bounds; picture run fills use `PushClipGlyphs` with the glyph run, the picture drawn over the text-box bounds and `PopClip` (§6.6.2); `a:noFill` runs draw no fill; run outlines (`a:ln` in run properties) become the glyph-run stroke with the line's width, dash, join and paint from the stroke mapper.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/RunPaintTests.cs (snapshots for a solid run, a two-stop gradient spanning a three-line box, a pattern run, a picture-filled run through clip glyphs and a `noFill` run with an outline only).

#### T24.03.04 — Highlight and decorations

- Status: done
- Estimate: M
- Depends on: T24.03.02, T24.02.06
- Spec: FR-SCN-137, FR-SCN-138, FR-SCN-139, FR-SCN-140, RR-SCN-006
- Files: src/PowerSharp.Rendering/Scene/Text/HighlightEmitter.cs, src/PowerSharp.Rendering/Scene/Text/DecorationEmitter.cs, src/PowerSharp.Rendering/Scene/Text/DecorationPatterns.cs
- Done when: `a:highlight` emits a rectangle from the run's ascent to its descent across its advance, drawn before all glyph runs of the line; each of the 17 `u` values emits paths whose thickness t and offset come from the face's `post` metrics at the run size, with the §6.6.3 patterns (`dotted` 1, 1; `dash` 4, 2; `dashLong` 8, 3; `dotDash` 4, 2, 1, 2; `dotDotDash` 4, 2, 1, 2, 1, 2; heavy variants at 2t; `dbl` two lines of t separated by t; `wavy` amplitude 1.5t and wavelength 6t; `wavyHeavy` at 2t; `wavyDbl` two waves 2.5t apart; `words` skipping spaces); underline colour follows `a:uLnTx`/`a:uFillTx` or the explicit `a:uLn`/`a:uFill`; `sngStrike` and `dblStrike` use the `OS/2` strikeout position and size; decorations and highlights are separate commands, never implicit in glyph runs.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/DecorationEmitterTests.cs (one snapshot per underline value; strikeout positions from a test face with known metrics; `words` over "a b c" emits three segments; explicit underline colour versus text colour; the highlight precedes the line's glyph runs).

#### T24.03.05 — Bullets and fields

- Status: done
- Estimate: M
- Depends on: T24.03.02, T24.01.02, T24.05.02
- Spec: FR-SCN-141, FR-SCN-142, FR-SCN-023
- Files: src/PowerSharp.Rendering/Scene/Text/BulletEmitter.cs, src/PowerSharp.Rendering/Scene/Text/FieldValueResolver.cs
- Done when: Character bullets are glyph runs in the bullet font, size and colour; picture bullets are image draws at the bullet box chapter 12 lays out; auto-numbers are glyph runs of the number text; field values are resolved before line breaking: `slidenum` gives the slide number of FR-SCN-023, `datetime` and `datetime1`–`datetime13` format `RenderOptions.Time` in the run's language with the chapter 11 format table, and other field types use their cached run text.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/BulletAndFieldTests.cs (a Wingdings character bullet coloured by `buClr`; picture bullet draw size; `arabicPeriod` numbering 1–3; `datetime1` in en-US and de-DE with the fixed time provider; `slidenum` with `firstSlideNum="10"`; an unknown field type renders its cached text).

#### T24.03.06 — Vertical text, columns and overflow clipping

- Status: done
- Estimate: M
- Depends on: T24.03.02
- Spec: FR-SCN-132, FR-SCN-133, FR-SCN-134, RR-SCN-018, RR-SCN-003
- Files: src/PowerSharp.Rendering/Scene/Text/VerticalTextEmitter.cs, src/PowerSharp.Rendering/Scene/Text/TextClipEmitter.cs
- Done when: `eaVert`, `mongolianVert`, `wordArtVert` and `wordArtVertRtl` pass the vertical mode to chapter 12 and emit its vertically oriented glyph runs; multi-column text (`numCol`, `spcCol`, `rtlCol`) is emitted from the chapter 12 column layout; `vertOverflow="clip"` and `horzOverflow="clip"` push an antialiased clip of the text box after insets; `ellipsis` emits the chapter 12 truncated layout; `overflow` emits no clip.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/VerticalAndOverflowTests.cs (each vertical value with a CJK sample; three columns with and without `rtlCol`; overflowing text with `clip` (clip present), `ellipsis` (last visible line ends with U+2026) and `overflow` (no clip)).

#### T24.03.07 — Run and paragraph effect layers

- Status: done
- Estimate: S
- Depends on: T24.03.02, T24.04.01
- Spec: FR-SCN-143
- Files: src/PowerSharp.Rendering/Scene/Text/RunEffectGrouper.cs
- Done when: Runs whose run properties carry `a:effectLst` are wrapped in a layer with the effect stack mapped by T24.04.01; adjacent runs with equal effect lists on the same line share one layer; runs without effects are not layered.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/RunEffectLayerTests.cs (runs with glow, glow and none give one layer around the first two; two different glow colours give two layers; the layer bounds include the glow radius).

#### T24.03.08 — WordArt warps and invisible text

- Status: done
- Estimate: L
- Depends on: T24.03.03, S09.03
- Spec: FR-SCN-144, FR-SCN-145, SR-SCN-015, RR-SCN-005
- Files: src/PowerSharp.Rendering/Scene/Text/Warp/TextWarpEngine.cs, src/PowerSharp.Rendering/Scene/Text/Warp/WarpMapping.cs, src/PowerSharp.Rendering/Scene/Text/Warp/InvisibleTextEmitter.cs
- Done when: The warp algorithm of §6.6.5 is implemented: the text is laid out unwarped; glyph outlines in text-box coordinates are normalized to u ∈ [0, 1] across the line extent and v ∈ [0, 1] from the top of the first line to the bottom of the last; the guide paths of the `a:prstTxWarp` preset come from the chapter 09 text-warp evaluator with the `a:avLst` adjust values; one-path warps put the baseline along the curve by arc length with glyphs rotated to the tangent, two-path warps map each point to lerp(top(u), bottom(u), v) with arc-length sampling, and four-path warps use paths 1–2 for lines in the upper half and paths 3–4 for the lower half, each renormalized; outlines are flattened to 0.1 pt before mapping and re-fitted to cubic segments after; warped outlines are emitted as fills and strokes with the run paints plus invisible glyph runs (no fill, no stroke) carrying the original text; `textNoShape` and `textPlain` with default adjustments render unwarped; an unknown preset renders unwarped with `PS2412`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/Warp/TextWarpEngineTests.cs (snapshots for one preset of each guide-path count 1, 2 and 4; the invisible run's text equals the source; `textPlain` with defaults equals the unwarped snapshot; an unknown preset reports `PS2412`; re-fitted curves stay within 0.1 pt of the mapped flattened outline).

### S24.04 — Effects rendering

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.02, S10.03, S03.05
- Spec: FR-SCN-180..182, FR-SCN-184, RR-SCN-004, FR-SCN-071
- Story: As a rendering developer, I want shape effects emitted as display-list effect stacks with correct bounds and scoping, so that shadows, glows, reflections and soft edges look the same in every output.
- Acceptance criteria:
  1. Each effect of `a:effectLst` maps to its display-list primitive with lengths in points and angles in radians.
  2. The 20 preset shadows map through a team-authored table documented in `docs/rendering/preset-shadows.md`.
  3. Effect layers carry bounds that contain every effect and are isolated.
  4. Group, picture, table and background effects apply to the composited content they belong to.

#### T24.04.01 — Effect stack mapping

- Status: done
- Estimate: M
- Depends on: T24.02.02
- Spec: FR-SCN-180, FR-SCN-181
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectStackMapper.cs, src/PowerSharp.Rendering/Scene/Effects/EffectLayerEmitter.cs
- Done when: `outerShdw` (`blurRad`, `dist`, `dir`, `sx`, `sy`, `kx`, `ky`, `algn` default `b`, `rotWithShape` default true, colour), `innerShdw` (`blurRad`, `dist`, `dir`, colour), `glow` (`rad`, colour), `softEdge` (`rad`), `reflection` (`blurRad`, `stA`, `stPos`, `endA`, `endPos`, `dist`, `dir`, `fadeDir`, `sx`, `sy`, `kx`, `ky`, `algn`, `rotWithShape`), `blur` (`rad`, `grow`) and `fillOverlay` (fill paint and `blend`) map to the chapter 03 §4.5 primitives with EMU converted to points, 60,000ths of a degree to radians and 1/100,000 to fractions; effects with `rotWithShape` false are computed in page orientation; a shape with effects is emitted as one `PushLayer` containing its fill, text and outline; effects whose parameters make them invisible are omitted.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectStackMapperTests.cs (each effect with non-default attributes checked field by field; an outer shadow on a 30°-rotated shape with `rotWithShape` 0 and 1; the layer contains fill, text and outline in that order).

#### T24.04.02 — Preset shadow table

- Status: done
- Estimate: M
- Depends on: T24.04.01
- Spec: FR-SCN-182
- Files: docs/rendering/preset-shadows.md, src/PowerSharp.Rendering/Scene/Effects/PresetShadowMapping.cs
- Done when: `docs/rendering/preset-shadows.md` records the method, the deck and the values of the table that T10.03.07 measured (ADR-0006 §4); `a:prstShdw` maps to one or two outer shadows through `PresetShadowTable` of the core library, with the element's `dist`, `dir` and colour overriding the table values.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/PresetShadowTableTests.cs (all 20 presets produce valid outer shadows; element overrides applied; the table in the document equals `PresetShadowTable`).

#### T24.04.03 — Effect bounds and layer isolation

- Status: done
- Estimate: S
- Depends on: T24.04.01
- Spec: FR-SCN-180, RR-SCN-004
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectBounds.cs
- Done when: Each effect layer carries a bounds hint equal to the union of the content bounds and every effect's extent per §6.18 (outer shadow scaled by `sx`, `sy` about the alignment point, skewed, offset by `dist` along `dir` and expanded by the blur radius; glow plus its radius; reflection mirrored about the alignment edge, scaled, offset and expanded by its blur; blur with `grow` plus its radius; soft edge adds nothing), and layers with effects or soft masks are isolated.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectBoundsTests.cs (analytic bounds per effect kind on a 100 × 50 pt rectangle; the union of a shadow and a glow; the isolation flag).

#### T24.04.04 — Group, picture, table and background effect scoping

- Status: done
- Estimate: M
- Depends on: T24.04.01, T24.01.07, T24.01.06
- Spec: FR-SCN-184, FR-SCN-071
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectScope.cs
- Done when: `EffectScope` wraps content in one effect layer per owner: group effects apply to the composited group (children drawn inside one layer); picture effects apply to the image plus its outline (used by T24.05.01); table effects apply to the whole frame produced by the table contributor (used by T24.07.03); `p:bgPr` effects apply to the background fill inside the background artifact, completing T24.01.06.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectScopeTests.cs (a group with an outer shadow gives one layer around both children; nested group effects nest layers; a background with a glow keeps the layer inside the background artifact).

### S24.05 — Picture rendering

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.02, S14.01, S14.15, S14.05, S14.06, S03.06
- Spec: FR-SCN-210..217, RR-SCN-012, RR-SCN-019..020, FR-SCN-074, FR-SCN-097
- Story: As a rendering developer, I want pictures and picture fills placed, cropped, tiled and outlined exactly as PowerPoint does, with vector sources kept vector, so that images match in raster and fixed-layout outputs.
- Acceptance criteria:
  1. Crops, negative crops and fill rectangles produce the destination and source rectangles of chapter 24 §6.9.
  2. One image resource is used per (BlobId, crop, effect chain) within a page.
  3. SVG and metafile pictures draw vector sub-lists, with raster fallbacks and placeholders when they fail.
  4. Flips mirror image content, and the outline is drawn after the image inside the same effects layer.

#### T24.05.01 — Picture placement and clipped image draws

- Status: done
- Estimate: M
- Depends on: T24.02.02, T24.04.04
- Spec: FR-SCN-210, FR-SCN-213, RR-SCN-012, RR-SCN-019, RR-SCN-003
- Files: src/PowerSharp.Rendering/Scene/Pictures/PicturePlacement.cs, src/PowerSharp.Rendering/Scene/Pictures/PictureEmitter.cs
- Done when: For shape box B and fill-rectangle insets the destination D, the full-image rectangle I from the crop (l, t, r, b) and the visible normalized source rectangle [max(0, l), min(1, 1 − r)] × [max(0, t), min(1, 1 − b)] follow §6.9; `DrawImage` maps the unit square to the part of I that the source rectangle covers, inside an antialiased `PushClip` of the geometry (and of D when the insets are not zero), and passes the source rectangle so materializers can decode only visible parts; negative crops leave transparent padding; an empty source rectangle draws nothing; the outline is drawn after the image inside the same effects layer through `EffectScope`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Pictures/PicturePlacementTests.cs (10% crop on each side, −20% left crop, 25% fill-rectangle insets and a crop covering nothing, each checked against expected matrices and source rectangles; the outline follows the image inside the effect layer).

#### T24.05.02 — Image resources with crop and effect chains

- Status: done
- Estimate: S
- Depends on: T24.05.01
- Spec: FR-SCN-211, RR-SCN-020
- Files: src/PowerSharp.Rendering/Scene/Pictures/ImageResourceFactory.cs
- Done when: Each image draw references an `ImageResource` with the `BlobId`, intrinsic pixel size, DPI, crop and the chapter 10 image-effect chain mapped to chapter 03 §4.6 descriptors in document order, so the chapter 14 materializer applies them; within a page one resource is reused per (BlobId, crop, effect chain).
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Pictures/ImageResourceFactoryTests.cs (the same picture three times on a page gives one resource ID; a different crop gives a second; the effect chain order is preserved).

#### T24.05.03 — Picture fills, tiling and picture backgrounds

- Status: done
- Estimate: M
- Depends on: T24.05.02, T24.02.05
- Spec: FR-SCN-097, FR-SCN-214, FR-SCN-074
- Files: src/PowerSharp.Rendering/Scene/Pictures/PictureFillEmitter.cs, src/PowerSharp.Rendering/Scene/Pictures/TiledPictureFill.cs
- Done when: `PictureFillEmitter` implements `IPictureFillEmitter`: stretched picture fills are clipped image draws placed by §6.9; `a:tile` fills become `ImagePaint` with tile size equal to the natural size at the image DPI (or `blipFill@dpi` when set) times `sx` and `sy`, origin at the `algn` corner of B offset by `tx` and `ty`, and flips per `flip`; picture slide backgrounds use the page as B and honour stretch, tile and image effects.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Pictures/PictureFillTests.cs (a 100 px, 96 DPI image tiled at 50% with `algn="br"` and `flip="xy"` checked against the expected paint transform; a stretched fill clipped to an ellipse; a picture background stretched over a 960 × 540 pt page).

#### T24.05.04 — SVG preference and metafile sub-lists

- Status: done
- Estimate: M
- Depends on: T24.05.02
- Spec: FR-SCN-212
- Files: src/PowerSharp.Rendering/Scene/Pictures/VectorImageSelector.cs
- Done when: Pictures with an SVG extension blip draw the chapter 14 SVG `VectorImage` sub-list when `PreferSvg` is true and the SVG interprets, else the raster fallback blip; EMF and WMF pictures draw their interpreted `VectorImage` sub-lists with `DrawList`, scaled from the image bounds to the destination; an interpretation failure falls back to the raster blip, else to the missing-image placeholder.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Pictures/VectorImageSelectorTests.cs (SVG with a PNG fallback under `PreferSvg` true and false; a malformed SVG falls back to the PNG; an EMF picture emitted as `DrawList` with the expected scale matrix).

#### T24.05.05 — Missing images and linked images

- Status: done
- Estimate: S
- Depends on: T24.05.02
- Spec: FR-SCN-215, FR-SCN-217, FR-SCN-365
- Files: src/PowerSharp.Rendering/Scene/Pictures/MissingImageEmitter.cs
- Done when: Missing or undecodable images draw the chapter 14 missing-image placeholder inside the picture's clip; linked images are resolved only through `RenderOptions.Resources`, and without a resolver, or when resolution fails or is denied, the placeholder is drawn and `PS1405` is reported once per link.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Pictures/MissingImageTests.cs (a blob with corrupt PNG bytes; two pictures sharing one link with no resolver report one `PS1405`; a fake resolver returning bytes gives a normal image draw).

#### T24.05.06 — Picture flips and rotation

- Status: done
- Estimate: S
- Depends on: T24.05.01, T24.02.01
- Spec: FR-SCN-216
- Files: src/PowerSharp.Rendering/Scene/Pictures/PictureEmitter.cs
- Done when: `flipH` and `flipV` on a picture frame mirror the image content (unlike text, the image matrix includes the flip), rotation rotates image and frame together, and crops stay attached to the unflipped image edges.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Pictures/PictureFlipTests.cs (`flipH`, `flipV` and both with an asymmetric 10% left crop at 0° and 30°, checked against expected image matrices).

### S24.06 — 3D approximation

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S24.04, S10.04
- Spec: FR-SCN-185..187, FR-SCN-146, TR-SCN-009
- Story: As a rendering developer, I want 3D cameras, extrusions, contours and bevels approximated in 2D from team-authored preset tables, so that 3D-formatted shapes and text keep their appearance in every output without a 3D engine.
- Acceptance criteria:
  1. Every camera, light-rig, material and bevel preset has an entry documented in `docs/rendering/3d-presets.md` with the observation method.
  2. Affine projections match analytic projected corners within 0.01 pt, and perspective presets use the least-squares affine fit or the projective raster warp.
  3. Extruded, contoured and bevelled shapes and 3D text report `PS2403` once per page.
  4. The 3D visual corpus reaches SSIM ≥ 0.85 against PowerPoint references.

#### T24.06.01 — Camera preset table

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-SCN-185
- Files: docs/rendering/3d-presets.md, src/PowerSharp.Rendering/Scene/Effects3D/CameraTransform.cs
- Done when: `docs/rendering/3d-presets.md` records the method, the deck and the values of the 62 camera presets that T10.04.04 measured (ADR-0006 §4); the rendering reads them from `CameraPresets` of the core library and turns them into projections; the observation effort is recorded for chapter 24 open question 11.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects3D/CameraPresetTests.cs (every `ST_PresetCameraType` value gives a projection; `CameraPresets` equals the table parsed from the document).

#### T24.06.02 — Light-rig, material and bevel tables

- Status: done
- Estimate: M
- Depends on: T24.06.01
- Spec: FR-SCN-186
- Files: docs/rendering/3d-presets.md, src/PowerSharp.Rendering/Scene/ThreeD/BevelProfiles.data.cs
- Done when: Per-preset bevel profiles, measured in PowerPoint, are held by `BevelProfiles`; they are documented next to the camera table together with the light rigs and materials that T10.04.05 measured, which the rendering reads from `LightRigPresets` and `MaterialPresets` of the core library.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects3D/LightAndMaterialTests.cs (completeness over rigs, directions, materials and bevels; `LightRigPresets`, `MaterialPresets` and `BevelProfiles` equal the tables parsed from the document).

#### T24.06.03 — Affine camera projection

- Status: done
- Estimate: M
- Depends on: T24.06.01
- Spec: FR-SCN-185, FR-SCN-187
- Files: src/PowerSharp.Rendering/Scene/Effects3D/AffineCameraProjector.cs
- Done when: Orthographic, oblique and isometric presets, and `a:rot` overrides, project the shape plane affinely, the 2×2 part of the rotation matrix becoming a linear transform about the shape centre; perspective presets with field of view φ place the camera at (h ÷ 2) ÷ tan(φ ÷ 2) and use the least-squares affine fit of the projected box corners; shapes with `a:scene3d` but no depth, bevel or contour are drawn flat with only this projection.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects3D/AffineCameraProjectorTests.cs (`isometricTopUp`, `obliqueTopLeft` and `perspectiveFront` corners within 0.01 pt of analytic values; an `a:rot` override; a flat shape with a camera only).

#### T24.06.04 — Extrusion and contour

- Status: done
- Estimate: M
- Depends on: T24.06.03, T24.06.02
- Spec: FR-SCN-186
- Files: src/PowerSharp.Rendering/Scene/Effects3D/ExtrusionApproximator.cs, src/PowerSharp.Rendering/Scene/Effects3D/ContourEmitter.cs
- Done when: An extrusion of depth D (`a:sp3d@extrusionH`) offsets a back copy of the flattened outline by the projection of (0, 0, −D); side quads between corresponding front and back edges are drawn back to front when they face the camera, filled with the extrusion colour (default the fill colour) shaded by k = ambient + diffuse × max(0, n · l) from the light-rig and material tables; a contour draws a stroke of width `contourW` in the contour colour under the front face; the front face is drawn normally afterwards; `PS2403` is reported once per page.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects3D/ExtrusionTests.cs (a rectangle extruded under `isometricTopUp`: quad count, back-to-front order and shading factors; contour stroke width; two 3D shapes on one page report one `PS2403`).

#### T24.06.05 — Bevel approximation

- Status: done
- Estimate: M
- Depends on: T24.06.03, T24.06.02
- Spec: FR-SCN-186
- Files: src/PowerSharp.Rendering/Scene/ThreeD/BevelShader.cs
- Done when: `a:bevelT` of every `ST_BevelPresetType` with its `w` and `h` is drawn as the measured bands of spec 10 §6.15 level A; `a:bevelB` is not visible from the front; zero-size bevels emit nothing.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/ThreeD/BevelShaderTests.cs.

#### T24.06.06 — Perspective raster warp

- Status: done
- Priority: P2
- Estimate: M
- Depends on: T24.06.03, S25.06
- Spec: FR-SCN-185
- Files: src/PowerSharp.Rendering/Scene/Effects3D/ProjectiveIslandWarp.cs
- Done when: For perspective presets (the P2 part of FR-SCN-185) the shape's content is built as a sub-list, rasterized through the raster-island renderer at 300 DPI within the scene and raster limits, warped by the exact projective mapping of the box corners into an image resource and drawn with `DrawImage`; without an island renderer the affine fit of T24.06.03 is used.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects3D/ProjectiveIslandWarpTests.cs (a `perspectiveRelaxed` rectangle: warped corner positions within 0.5 px of the exact projection; affine fallback without an island renderer).

#### T24.06.07 — 3D text

- Status: done
- Estimate: S
- Depends on: T24.06.04, T24.06.05, T24.03.08
- Spec: FR-SCN-146, FR-SCN-145
- Files: src/PowerSharp.Rendering/Scene/Effects3D/Text3DApproximator.cs
- Done when: `a:sp3d` and `a:scene3d` on `a:bodyPr` apply the camera projection, extrusion, contour and bevel approximations to the glyph outlines of the text body, invisible glyph runs carry the original text, and `PS2403` is reported.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects3D/Text3DTests.cs (extruded "ABC" under `isometricTopUp`: outline path count, invisible run text equal to the source, one `PS2403`).

#### T24.06.09 — Raster islands for perspective in every export

- Status: done
- Priority: P2
- Estimate: S
- Depends on: T24.06.06
- Spec: FR-SCN-185
- Files: src/PowerSharp.Conversion, src/PowerSharp.Export.Pdf, src/PowerSharp.Export.Svg, src/PowerSharp.Export.Xps, src/PowerSharp.Export.Web
- Done when: Every export that draws scenes sets `SceneContributors.Islands`, so that a shape under a perspective camera is drawn with the exact projection of T24.06.06 instead of the affine fit, with the same bytes on every run.
- Tests: tests/PowerSharp.Conversion.Tests (a `perspectiveRelaxed` rectangle in PDF, SVG, XPS and PNG holds the warped picture).

#### T24.06.08 — 3D visual corpus

- Status: review (the decks and tests are there; the reference pictures of PowerPoint are missing)
- Estimate: S
- Depends on: T24.06.07, S36.04
- Spec: TR-SCN-009
- Files: corpus/visual/scene/3d-shapes.pptx, tests/PowerSharp.Rendering.Tests/Visual/Scene/ThreeDVisualTests.cs
- Done when: A team-made deck with every camera family, extrusion, contour, every bevel preset and 3D text reaches SSIM ≥ 0.85 against PowerPoint references, and the report lists the ten worst shapes.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/ThreeDVisualTests.cs in the nightly visual job.

### S24.07 — Graphic frame hooks and fallbacks

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T24.01.03, S09.01
- Spec: FR-SCN-230..238, FR-SCN-148, SR-SCN-016, FR-SCN-512, FR-SCN-362
- Story: As a rendering developer, I want graphic frames and other embedded objects dispatched to explicit contributors with a fixed fallback chain, so that tables, charts, SmartArt, math, OLE objects, media, ink, zoom objects and 3D models always draw something sensible and failures stay isolated.
- Acceptance criteria:
  1. Fake contributors for each frame kind receive only their frames with a complete `SceneContext`.
  2. A missing or throwing contributor falls back to the `mc:Fallback` picture, then the SmartArt drawing part, then nothing, reports `PS2405` and leaves the builder balanced.
  3. OLE previews, media posters, the audio icon, ink, zoom images and 3D posters render as chapter 24 §4.9 states.
  4. Unknown graphic data without a fallback draws nothing and reports `PS2402` once per URI.

#### T24.07.01 — Scene contributors and SceneContext

- Status: done
- Estimate: M
- Depends on: T24.01.03
- Spec: FR-SCN-230, FR-SCN-238
- Files: src/PowerSharp.Rendering/Scene/SceneContributors.cs, src/PowerSharp.Rendering/Scene/IGraphicFrameRenderer.cs, src/PowerSharp.Rendering/Scene/IInlineMathRenderer.cs, src/PowerSharp.Rendering/Scene/IInkRenderer.cs, src/PowerSharp.Rendering/Scene/IModel3DRenderer.cs, src/PowerSharp.Rendering/Scene/SceneContext.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs
- Done when: `SceneContributors` (`Tables`, `Charts`, `SmartArt`, `Math`, `Ink`, `Models3D`) is an explicit record exposed as `RenderOptions.Contributors`, whose `Default` references the renderers compiled into `PowerSharp.Rendering` (null entries until the owning epics add theirs in source; no discovery); `SceneContext` exposes the frame transform, the effective colour map and theme, fonts, colour mode, overrides, structure mode, the cancellation token and a sink for sub-element metrics (table cells, chart series, SmartArt nodes) collected on the page build state; contributors receive a builder scoped to the frame transform.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Frames/SceneContextTests.cs (a fake contributor receives the frame transform, colour map and cancellation token; reported sub-element metrics are collected; `Default` holds no reflection-created instances).

#### T24.07.02 — Dispatch by graphic data URI

- Status: done
- Estimate: S
- Depends on: T24.07.01
- Spec: FR-SCN-230, FR-SCN-237
- Files: src/PowerSharp.Rendering/Scene/Frames/GraphicFrameDispatcher.cs
- Done when: Graphic frames dispatch on `a:graphicData@uri`: the DrawingML table URI to `Tables`, the chart and chartex URIs to `Charts`, the diagram URI to `SmartArt`, and the OLE, zoom and 3D-model URIs to the built-in emitters of this story; a contributor is used only when `CanRender` returns true; unknown URIs without a fallback draw nothing and report `PS2402` once per URI per session.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Frames/GraphicFrameDispatchTests.cs (fake contributors per kind receive only their frames; an unknown URI used twice reports one `PS2402`; `CanRender` returning false sends the frame to the fallback chain).

#### T24.07.03 — Fallback chain and contributor isolation

- Status: done
- Estimate: M
- Depends on: T24.07.02, T24.04.04
- Spec: FR-SCN-231, FR-SCN-512, SR-SCN-016, FR-SCN-184
- Files: src/PowerSharp.Rendering/Scene/Frames/FrameFallbackChain.cs, src/PowerSharp.Rendering/Scene/Frames/ContributorIsolation.cs
- Done when: When no contributor renders a frame (absent, `CanRender` false or an exception), the frame uses, in order, the `mc:Fallback` picture kept for rendering, the shapes of the SmartArt cached drawing part (`dsp:drawing`) emitted through the normal shape pipeline, or nothing, reporting `PS2405` with the contributor kind and the exception type; contributor output is recorded into a frame sub-list (`BeginSubList`) that is drawn with `DrawList` only when the contributor returns normally with balanced scopes, so a failure leaves no partial commands; `OperationCanceledException` is rethrown; frame effects such as table effects wrap the drawn result through `EffectScope`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Frames/FrameFallbackTests.cs (a throwing chart contributor gives the fallback picture and `PS2405` naming `InvalidOperationException`; SmartArt without a contributor draws the `dsp` shapes; with nothing available no commands are emitted; the builder is balanced after each case; cancellation propagates).

#### T24.07.04 — OLE previews, media posters and the audio icon

- Status: done
- Estimate: M
- Depends on: T24.07.02, T24.05.01, T24.05.05
- Spec: FR-SCN-232, FR-SCN-233
- Files: src/PowerSharp.Rendering/Scene/Frames/OlePreviewEmitter.cs, src/PowerSharp.Rendering/Scene/Frames/MediaPosterEmitter.cs, src/PowerSharp.Rendering/Scene/Frames/AudioIcon.data.cs
- Done when: OLE objects draw their preview picture (`p:oleObj/p:pic`, else the fallback image) scaled to the frame through the picture pipeline; video and audio frames draw their poster picture; audio frames without a poster draw the team-authored audio icon (vector paths drawn from scratch, centred with the aspect ratio preserved); linked posters resolve through `RenderOptions.Resources`, with the placeholder and `PS1405` on failure.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Frames/OleAndMediaTests.cs (an OLE preview scaled into a 2:1 frame; a cropped video poster; audio without a poster gives the icon sub-list snapshot; a linked poster without a resolver gives the placeholder and `PS1405`).

#### T24.07.05 — Ink content parts and ink options

- Status: done
- Milestone: M4
- Priority: P1
- Estimate: S
- Depends on: T24.07.03
- Spec: FR-SCN-234, FR-SCN-362
- Files: src/PowerSharp.Rendering/Scene/Frames/InkEmitter.cs, src/PowerSharp.Rendering/Scene/InkRenderOptions.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs
- Done when: `InkRenderOptions(HideInk, InterpretMaskAsOpacity)` with `Default` is exposed as `RenderOptions.Ink`; ink content parts (`p:contentPart`) are drawn through `SceneContributors.Ink` unless `HideInk` is true; highlighter (mask) strokes are wrapped in a `Multiply` layer, or drawn source-over with the stroke transparency when `InterpretMaskAsOpacity` is true; without an ink renderer the part's fallback picture is drawn when present, else nothing is drawn and `PS2413` is reported.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Frames/InkEmitterTests.cs (a fake ink renderer is called; `HideInk` suppresses it; a highlighter stroke inside a `Multiply` layer versus opacity mode; no renderer reports `PS2413`).

#### T24.07.06 — Zoom frames

- Status: done
- Milestone: M4
- Priority: P1
- Estimate: M
- Depends on: T24.07.02, T24.05.01
- Spec: FR-SCN-235
- Files: src/PowerSharp.Rendering/Scene/Frames/ZoomFrameEmitter.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs
- Done when: Slide, section and summary zoom objects draw their stored image through the picture pipeline; with `RenderOptions.RenderZoomTargetsLive` (Enhancement) they draw the target slide's scene as a sub-list scaled into the frame, nested at most `MaxZoomDepth` levels; a cycle (a zoom reaching a page already on the nesting stack) or a depth overrun draws the stored image instead and reports `PS2408`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Frames/ZoomFrameTests.cs (stored image by default; a live target sub-list scaled into the frame; an A → B → A cycle cut with `PS2408`; depth 2 with `MaxZoomDepth = 1`).

#### T24.07.07 — 3D model posters

- Status: done
- Milestone: M4
- Priority: P1
- Estimate: S
- Depends on: T24.07.03, T24.05.01
- Spec: FR-SCN-236
- Files: src/PowerSharp.Rendering/Scene/Frames/Model3DEmitter.cs
- Done when: 3D model objects draw their fallback poster picture; when `SceneContributors.Models3D` is set (Enhancement), its rasterized glTF 2.0 view from the stored camera is drawn instead, falling back to the poster with `PS2405` when it fails.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Frames/Model3DTests.cs (the poster by default; a fake model renderer's image used; a throwing renderer gives the poster and `PS2405`).

#### T24.07.08 — Inline math hook

- Status: done
- Milestone: M4
- Priority: P1
- Estimate: S
- Depends on: T24.07.03, T24.03.02
- Spec: FR-SCN-148
- Files: src/PowerSharp.Rendering/Scene/Frames/InlineMathEmitter.cs
- Done when: Inline math (`a14:m` content held as math inline items) is drawn through `SceneContributors.Math` inside the inline-object box that chapter 12 reserved, else through the `mc:Fallback` picture, else skipped with `PS2405`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Frames/InlineMathTests.cs (a fake math renderer receives the object box; without a renderer the fallback picture is drawn; with neither, `PS2405` is reported and no commands are emitted).

### S24.08 — Shared sub-lists and scene caches

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: T24.01.08, S03.02
- Spec: FR-SCN-260..262, FR-SCN-264, RR-SCN-008, NFR-SCN-004
- Story: As a server developer, I want master and layout content built once and text, geometry and image work cached per session, so that large decks render quickly without changing a single command.
- Acceptance criteria:
  1. A 50-slide deck with one master and one layout builds each shared sub-list once, as the session cache counters show.
  2. Content with per-page dependencies is emitted per page at its z-position.
  3. Cached and uncached builds produce identical debug serializations for every fixture deck.

#### T24.08.01 — Content hashing of effective subtrees

- Status: done
- Estimate: M
- Depends on: T24.01.04, T24.01.08
- Spec: FR-SCN-261
- Files: src/PowerSharp.Rendering/Scene/Caching/ContentHasher.cs, src/PowerSharp.Rendering/Scene/Caching/SceneCacheKey.cs
- Done when: `ContentHasher` computes an `XxHash128` over the effective properties of every shape in a master or layout content subtree in document order (geometry, transforms, fills, lines, effects, text with effective run formatting, referenced image `BlobId`s and font identities); `SceneCacheKey` combines the source element identity, that content hash, the effective colour map hash, the page size, the colour mode, the structure mode and the output-changing options; changing any one input changes the key, and identical inputs on two slides give identical keys.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Caching/ContentHasherTests.cs (each key component changed in isolation changes the key; equal keys for two loads of the same file; no dependence on dictionary iteration order).

#### T24.08.02 — Shared master and layout sub-lists

- Status: done
- Estimate: M
- Depends on: T24.08.01
- Spec: FR-SCN-260, RR-SCN-008, NFR-SCN-004
- Files: src/PowerSharp.Rendering/Scene/Caching/SharedSubListCache.cs, src/PowerSharp.Rendering/Scene/Caching/SubListReplayer.cs, src/PowerSharp.Rendering/Scene/Composition/SlidePageComposer.cs
- Done when: Master and layout content without per-page dependencies is built once per `SceneCacheKey` into a frozen sub-list and replayed into each page's builder as a sub-list drawn with `DrawList` and the identity transform inside the layout artifact, so backends can reuse it (pages stay self-contained and identical sub-lists share one content hash); shapes with slide-number or date fields, scene overrides or comment markers are excluded and emitted per page at their z-position; session counters report builds and hits.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Caching/SharedSubListTests.cs (a 50-slide deck builds each shared list once; a master shape with a `slidenum` field is emitted per page between shared shapes in z-order; two slides with different colour map overrides get two master sub-lists; replayed sub-lists have equal content hashes).

#### T24.08.03 — Per-session text, geometry and image caches

- Status: done
- Estimate: M
- Depends on: T24.08.01, T24.02.02, T24.03.02, T24.05.02
- Spec: FR-SCN-262
- Files: src/PowerSharp.Rendering/Scene/Caching/SessionCaches.cs
- Done when: Text layouts (keyed by the text body content hash, text box size, font provider identity and layout options), evaluated geometry paths (preset or custom geometry, extents and adjust values) and image resources (BlobId, crop, effect chain) are cached per session by content-derived keys, thread-safe for parallel page builds, bounded by an entry budget and released on session `Dispose`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Caching/SessionCachesTests.cs (one text body on ten slides is laid out once; geometry for 100 equal rectangles is evaluated once; eight threads share the caches; `Dispose` clears them; eviction under a small budget keeps results correct).

#### T24.08.04 — Cached versus uncached equality

- Status: done
- Estimate: S
- Depends on: T24.08.02, T24.08.03
- Spec: FR-SCN-264
- Files: src/PowerSharp.Rendering/Scene/Caching/CacheSwitch.cs, tests/PowerSharp.Rendering.Tests/Scene/Caching/CacheEquivalenceTests.cs
- Done when: An internal switch disables every scene cache; for every scene fixture deck, each page's debug serialization is identical with caches enabled, disabled and warm (a second build in the same session).
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Caching/CacheEquivalenceTests.cs (the comparison over the fixture decks, failing with the first differing command reported by `DisplayListComparer`).

### S24.09 — Notes pages

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S24.01, S24.08
- Spec: FR-SCN-280..285, SR-SCN-005, SR-SCN-008, RR-SCN-009, FR-SCN-075, FR-SCN-326
- Story: As an export developer, I want notes pages composed like PowerPoint's printed notes, plus a slide-with-notes layout, so that speaker notes can be exported to PDF and images.
- Acceptance criteria:
  1. Notes pages show the notes-master background and shapes, the slide image fitted into its placeholder as a vector sub-list, the notes body and the enabled header and footer items.
  2. A slide without notes gets a generated notes page with an empty body.
  3. Overflowing notes are clipped with `PS2411` on notes-master pages, and slide-with-notes pages grow, continue or truncate as §6.12 defines.

#### T24.09.01 — Notes page enumeration and continuation pages

- Status: done
- Estimate: S
- Depends on: T24.01.02, T24.03.02
- Spec: FR-SCN-003, FR-SCN-284, FR-SCN-285
- Files: src/PowerSharp.Rendering/Scene/Session/PageEnumerator.cs, src/PowerSharp.Rendering/Scene/Notes/NotesPagination.cs
- Done when: With a `NotesPageLayout`, `GetPages` yields one `NotesPage` per selected slide for `Source = NotesMaster`; for `SlideWithNotes` with `BelowFull` it yields the first page plus continuation pages (`SubPage` 1, 2, …) when the notes laid out in the notes area exceed 3× the slide height; hidden-slide handling is unchanged.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Notes/NotesPageEnumerationTests.cs (three slides give three pages; long notes give `SubPage` 0 and 1; a hidden slide is excluded unless requested).

#### T24.09.02 — Notes page from the notes master

- Status: done
- Estimate: M
- Depends on: T24.09.01, T24.08.02, T24.20.03
- Spec: FR-SCN-280, FR-SCN-075, FR-SCN-326, SR-SCN-008, RR-SCN-009
- Files: src/PowerSharp.Rendering/Scene/Notes/NotesMasterPageComposer.cs, src/PowerSharp.Rendering/Scene/Notes/SlideImageEmitter.cs
- Done when: Notes pages of size `p:notesSz` draw the notes slide background (else the notes master's), the notes master's non-placeholder shapes, then the notes slide's shapes; the `sldImg` placeholder draws the slide's scene sub-list (the same content as the slide page, replayed with `DrawList`, never a raster) fitted inside the placeholder bounds with its aspect ratio preserved and centred, outlined by the placeholder's line; `RenderPages` with a `NotesPageLayout` returns one image per selected slide.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Notes/NotesPageTests.cs (a notes page snapshot; the slide-image matrix for a 4:3 slide in a 16:9 placeholder; the slide sub-list content hash equals the slide page's; no `DrawImage` for the slide; the `RenderPages` image count).

#### T24.09.03 — Generated notes pages and notes header and footer

- Status: done
- Estimate: M
- Depends on: T24.09.02
- Spec: FR-SCN-281, FR-SCN-282, SR-SCN-005, SR-SCN-008
- Files: src/PowerSharp.Rendering/Scene/Notes/GeneratedNotesPage.cs, src/PowerSharp.Rendering/Scene/Notes/NotesHeaderFooter.cs
- Done when: A slide without a notes slide renders a page generated from the notes master's placeholders (slide image, empty body, header and footer items); the notes master's `hdr`, `dt`, `ftr` and `sldNum` placeholders are drawn when `p:hf@hdr`, `@dt`, `@ftr` and `@sldNum` enable them (an absent `p:hf` enables only the page number, as measured), with the page number equal to the slide number; a notes slide shows its own items.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Notes/NotesHeaderFooterTests.cs (a slide without notes; `p:hf ftr="0"` hides the footer; an absent `p:hf` shows only the page number; the seventh slide with `firstSlideNum="5"` prints page number 11).

#### T24.09.04 — Notes body layout and overflow clipping

- Status: done
- Estimate: S
- Depends on: T24.09.02, T24.03.06
- Spec: FR-SCN-283
- Files: src/PowerSharp.Rendering/Scene/Notes/NotesBodyEmitter.cs
- Done when: The notes body is laid out with the notes master body style inside the body placeholder; on `NotesMaster` pages text overflowing the placeholder is clipped and reported with `PS2411` once per page, and the overflow is recorded on the page build state for the scene metrics.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Notes/NotesOverflowTests.cs (overflowing notes: clip present, one `PS2411` and overflow lines above zero; fitting notes: no clip and no diagnostic).

#### T24.09.05 — Slide-with-notes placements and continuation pages

- Status: done
- Estimate: M
- Depends on: T24.09.01, T24.09.04
- Spec: FR-SCN-284, FR-SCN-285
- Files: src/PowerSharp.Rendering/Scene/Notes/SlideWithNotesComposer.cs
- Done when: Per §6.12 the page width is the slide width W; the slide scene is drawn at the top at full size; the notes area starts 0.03 H below the slide, is inset 0.05 W on both sides and lays out the notes body text with the notes master body styles; `BelowFull` makes the page height the slide height plus the notes height plus 0.05 H, at least 1.5 H, and continues notes beyond 3 H on `SubPage` pages; `BelowTruncated` uses a notes area 0.5 H high and ends the last visible line with an ellipsis; `NotesPlacement.None` shows the slide only.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Notes/SlideWithNotesTests.cs (page sizes for short notes, long notes with two continuation pages, truncated notes ending with U+2026 and `None`; a snapshot of each).

### S24.10 — Comments areas

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T24.01.02, S07.04
- Spec: FR-SCN-300..305
- Story: As a reviewer exporting a deck, I want slide comments printed beside or below each slide with numbered markers, so that review feedback travels with the exported pages.
- Acceptance criteria:
  1. Legacy and modern comments, with replies when requested, are listed by anchor position and then creation time, filtered by author presence as configured.
  2. Right and bottom placements extend the page by the area size of §6.13 and draw the area in the documented style.
  3. Markers appear at the comment anchors when `MarkersOnSlide` is true, and comments content is never part of the structure tree.

#### T24.10.01 — Comment collection and ordering

- Status: done
- Estimate: S
- Depends on: T24.01.02
- Spec: FR-SCN-301, FR-SCN-302
- Files: src/PowerSharp.Rendering/Scene/Comments/CommentCollector.cs
- Done when: The legacy comments and modern threaded comments of a slide (with replies when `IncludeReplies` is true) are listed in one sequence ordered by anchor position (top to bottom, then left to right) and then creation time; comments without an author are listed only when `ShowCommentsWithoutAuthor` is true; each top-level entry gets its marker number in list order.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Comments/CommentCollectorTests.cs (mixed legacy and modern comments at equal positions ordered by time; replies excluded and included; an author-less comment filtered; marker numbering).

#### T24.10.02 — Comments area layout and page extension

- Status: done
- Estimate: M
- Depends on: T24.10.01, T24.03.02
- Spec: FR-SCN-300, FR-SCN-303
- Files: src/PowerSharp.Rendering/Scene/Comments/CommentsAreaLayout.cs, src/PowerSharp.Rendering/Scene/Comments/CommentsAreaEmitter.cs
- Done when: `CommentsPlacement.Right` widens the page by the area width (default 180 pt) and `Bottom` extends it by 0.3 H, on slide pages and notes pages; the area background (default #F2F2F2) is drawn; entries follow §6.13: 8 pt padding, a 12 pt circular #404040 badge with a white number, the author in bold 9 pt, the date in 8 pt #595959 formatted in the deck language with the time zone of `RenderOptions.Time`, the text in 9 pt, replies indented 12 pt and 6 pt between entries, all in the theme minor Latin font; text that does not fit ends with a "+ N more" line.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Comments/CommentsAreaTests.cs (page sizes for both placements; a snapshot of three comments with one reply; 40 comments end with "+ N more" and the correct N; a de-DE date with the fixed time provider).

#### T24.10.03 — Comment markers on slides

- Status: done
- Estimate: S
- Depends on: T24.10.01
- Spec: FR-SCN-304
- Files: src/PowerSharp.Rendering/Scene/Comments/CommentMarkerEmitter.cs
- Done when: With `MarkersOnSlide`, numbered markers in the team-authored marker style (the badge of §6.13) are drawn at each comment's anchor on the slide after all slide content and before the overlay, and markers never enter shared sub-lists.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Comments/CommentMarkerTests.cs (marker centres equal the anchors converted to points; no markers when `MarkersOnSlide` is false; markers follow the last slide element).

#### T24.10.04 — Comments area artifacts

- Status: done
- Estimate: S
- Depends on: T24.10.02, T24.10.03
- Spec: FR-SCN-305
- Files: src/PowerSharp.Rendering/Scene/Comments/CommentsAreaEmitter.cs, docs/spec/24-scene-construction.md
- Done when: The comments area and the slide markers are enclosed in `BeginArtifact(Layout)` in every display list, so tagged output never puts comment text in the structure tree; the alternative that FR-SCN-305 leaves open when an exporter asks for annotations (no area drawn, entries handed to the exporter) is recorded as a chapter 24 open question with a proposed default agreed with the E27 owner.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Comments/CommentsArtifactTests.cs (on a tagged page with a comments area the structure dump contains no comment text and the area commands sit inside one layout artifact).

### S24.11 — Handout pages

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T24.01.06
- Spec: FR-SCN-320..326, SR-SCN-005, SR-SCN-008, RR-SCN-009, FR-SCN-075
- Story: As an export developer, I want handout pages with one to nine slides per page in PowerPoint's grids, so that decks can be printed or exported as handouts.
- Acceptance criteria:
  1. Every `HandoutKind` places slide scenes in the §6.14 grid in both orders, aspect preserved and centred.
  2. The handout master background, shapes and enabled header and footer items appear with the handout page number.
  3. Slide scenes in slots are the slides' own sub-lists, never rasters.
  4. Slot frames, slide numbers, note lines and comment pages appear when their options are set.

#### T24.11.01 — Handout page enumeration and master composition

- Status: done
- Estimate: M
- Depends on: T24.01.02, T24.01.06
- Spec: FR-SCN-003, FR-SCN-320, FR-SCN-075, SR-SCN-005, SR-SCN-008
- Files: src/PowerSharp.Rendering/Scene/Handouts/HandoutPageBuilder.cs, src/PowerSharp.Rendering/Scene/Session/PageEnumerator.cs
- Done when: With a `HandoutPageLayout`, `GetPages` yields ⌈n ÷ slots⌉ handout pages of `PageSize` (default `p:notesSz`); each page draws the handout master background, its non-placeholder shapes and, when `p:hf` enables them (an absent `p:hf` enables all), its header, footer, date and page-number placeholders, the page number being the handout page number.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Handouts/HandoutCompositionTests.cs (seven slides with `SixHorizontal` give two pages numbered 1 and 2; `p:hf sldNum="0"` hides the numbers; an explicit `PageSize` is honoured).

#### T24.11.02 — Handout grids for all kinds and orders

- Status: done
- Estimate: M
- Depends on: T24.11.01, T24.20.03
- Spec: FR-SCN-321, FR-SCN-322
- Files: src/PowerSharp.Rendering/Scene/Handouts/HandoutGrid.cs
- Done when: The cells and grids are those of §6.14, for portrait and landscape pages; horizontal kinds fill rows first and vertical kinds columns first; each slot fits the slide scene with its aspect ratio preserved and centred; `RenderPages` with a `HandoutPageLayout` returns one image per handout page.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Handouts/HandoutGridTests.cs (cell rectangles for all nine kinds on a Letter-size notes page with and without header and footer bands; slide order in `FourVertical` versus `FourHorizontal`; a 4:3 slide centred in a wide cell; the `RenderPages` image count).

#### T24.11.03 — Slot frames, slide numbers and note lines

- Status: done
- Estimate: S
- Depends on: T24.11.02
- Spec: FR-SCN-322, FR-SCN-323, FR-SCN-324
- Files: src/PowerSharp.Rendering/Scene/Handouts/HandoutSlotDecorations.cs
- Done when: `FrameSlides` outlines each slot's slide rectangle with a black line of 0.96 pt; `HandoutKind.Three` draws the 7 lines of §6.14; `PrintSlideNumbers` keeps 12 pt free below each slide and prints the slide number centred in 8 pt.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Handouts/HandoutDecorationTests.cs (frame strokes; note-line count and positions for a known cell height; slide-number text and position).

#### T24.11.04 — Shared slide sub-lists on handout pages

- Status: done
- Estimate: S
- Depends on: T24.11.02, T24.08.02
- Spec: FR-SCN-326, RR-SCN-009
- Files: src/PowerSharp.Rendering/Scene/Handouts/HandoutPageBuilder.cs, src/PowerSharp.Rendering/Scene/Caching/SharedSubListCache.cs
- Done when: Slide scenes in handout slots are the cached slide sub-lists, with the same content hash as the slide's own page, drawn with `DrawList` scaled into the slot and never rasterized; a session building slides, notes pages and handouts builds each slide's content once.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Handouts/HandoutSubListTests.cs (content-hash equality with the slide pages; cache counters; no `DrawImage` used for slides).

#### T24.11.05 — Handout comment pages

- Status: done
- Priority: P2
- Estimate: S
- Depends on: T24.11.01, T24.10.02
- Spec: FR-SCN-325
- Files: src/PowerSharp.Rendering/Scene/Handouts/HandoutCommentPages.cs
- Done when: With `IncludeCommentPages`, pages listing each slide's comments in the comments-area style (a slide-number heading followed by the entries of §6.13) are appended after the handout pages, flowing onto further pages as needed.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Handouts/HandoutCommentPagesTests.cs (page counts with 0, 3 and 60 comments; entries in collector order).

### S24.12 — Rendering options

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.01, S12.02
- Spec: FR-SCN-360..365, FR-SCN-149, FR-SCN-513, FR-SCN-366..367
- Story: As an application developer, I want one validated, backend-neutral options record that controls fonts, ligatures, 3D text, line-end cropping, images, resources and ink, so that every output built from the same session looks the same.
- Acceptance criteria:
  1. Invalid options fail at construction with `ArgumentException` naming the property.
  2. Missing fonts fall back to the configured default regular and East Asian fonts, and substitution rules apply.
  3. `DisableLigatures`, `DisableText3D`, `DisableLineEndCropping`, `PreferSvg`, `ApplyImageOrientation`, `Resources` and `Ink.HideInk` have the effects chapter 24 §4.15 states.

#### T24.12.01 — RenderOptions record and validation

- Status: done
- Estimate: M
- Depends on: T24.01.01, T24.01.02, T24.01.07
- Spec: FR-SCN-360, FR-SCN-363
- Files: src/PowerSharp.Rendering/Scene/RenderOptions.cs, src/PowerSharp.Rendering/Scene/StructureOptions.cs, src/PowerSharp.Rendering/PublicAPI.Unshipped.txt
- Done when: `RenderOptions` gains the remaining members of chapter 24 §3.3 whose types exist by now (`Fonts`, `DisableLigatures`, `PreferSvg`, `ApplyImageOrientation`, `Resources`, `Time`, `Structure`, `ReadingOrder`, `TitleHeadingLevel`, `EmitLinks`, `AllowScriptLinks`, `MaxDegreeOfParallelism`, `Progress`) with the documented defaults, while `Contributors`, `Ink`, `RenderZoomTargetsLive`, `Overlay`, `Overrides`, `Cache`, `ElementMarkers`, `DisableLineEndCropping` and `DisableText3D` are added by T24.07.01, T24.07.05, T24.07.06, T24.17.01, T24.18.01, T24.22.01, T24.16.05, T24.12.06 and T24.12.07; `StructureMode` and `ReadingOrderMode` exist; init accessors reject `TitleHeadingLevel` outside 1–6, non-positive `SceneLimits` values and `MaxDegreeOfParallelism` below 1 with `ArgumentException` naming the property; the API review entry confirms that no option is backend-specific.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Options/RenderOptionsTests.cs (defaults; each invalid value; `with` copies are validated; the public-surface snapshot lists no backend-specific member).

#### T24.12.02 — Font options wiring

- Status: done
- Estimate: M
- Depends on: T24.12.01, T24.03.02
- Spec: FR-SCN-361, FR-SCN-001
- Files: src/PowerSharp.Rendering/Scene/Options/SessionFonts.cs
- Done when: The session creates or reuses the chapter 12 font provider from `RenderOptions.Fonts` (provider, `DefaultRegularFont`, `DefaultEastAsianFont`, substitution rules) at creation time and overlays the presentation's embedded fonts; a run whose font and fallbacks are unavailable uses the default regular font for the Latin and complex-script slots and the default East Asian font for the East Asian slot.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Options/FontWiringTests.cs (a missing Latin font gives glyph runs in `DefaultRegularFont`; a missing East Asian font gives `DefaultEastAsianFont`; an `Always` substitution rule applies; an embedded font wins over a same-named system font).

#### T24.12.03 — Ligature switch

- Status: done
- Estimate: XS
- Depends on: T24.12.02
- Spec: FR-SCN-149
- Files: src/PowerSharp.Rendering/Scene/Options/SessionFonts.cs
- Done when: `DisableLigatures` sets `TextLayoutOptions.DisableLigatures` for every layout of the session, turning off `liga`, `clig` and `dlig` in chapter 12 shaping, and cached layouts are keyed by the flag.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Options/LigatureTests.cs ("office" with a test font that has an "ffi" ligature gives one glyph with ligatures on and three with them off; the two cache keys differ).

#### T24.12.04 — Image options and resolver pass-through

- Status: done
- Estimate: S
- Depends on: T24.12.01, T24.05.04, T24.05.05
- Spec: FR-SCN-364, FR-SCN-365, FR-SCN-513
- Files: src/PowerSharp.Rendering/Scene/Options/ImageOptionsBridge.cs
- Done when: `PreferSvg` reaches the SVG selection of T24.05.04 and `ApplyImageOrientation` reaches the chapter 14 materializer options; `Resources` is the only path for linked images and media posters (the scene opens no files or network connections itself), and without a resolver those images render as placeholders with `PS1405`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Options/ImageOptionsTests.cs (a recording materializer sees `ApplyImageOrientation`; `PreferSvg` false selects the raster blip; a recording resolver sees every linked URI; no resolver reports `PS1405`).

#### T24.12.05 — Ink options on every page kind

- Status: done
- Milestone: M4
- Priority: P1
- Estimate: XS
- Depends on: T24.12.01, T24.07.05
- Spec: FR-SCN-362
- Files: tests/PowerSharp.Rendering.Tests/Scene/Options/InkOptionsTests.cs
- Done when: `Ink.HideInk` suppresses ink content parts and ink annotations on slide, layout and master pages, including ink inside groups, and slide sub-lists replayed on other pages carry the same suppression.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Options/InkOptionsTests.cs (ink on a slide, inside a group and on the layout is hidden on each page kind; with `HideInk` false all three draw).

#### T24.12.06 — Line-end cropping switch

- Status: done
- Estimate: XS
- Depends on: T24.12.01, T24.02.08
- Spec: FR-SCN-367
- Files: src/PowerSharp.Rendering/Scene/RenderOptions.cs, src/PowerSharp.Rendering/Scene/Strokes/LineEndShortening.cs
- Done when: `RenderOptions.DisableLineEndCropping` (default false) skips the line shortening of §6.5.3, so lines keep their full length under arrowheads while the arrowhead paths stay unchanged.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Options/LineEndCroppingTests.cs (`triangle` and `stealth` heads: the stroke ends at the tip with the switch and is shortened without it; the arrowhead paths are identical in both cases).

#### T24.12.07 — 3D text switch

- Status: done
- Milestone: M4
- Priority: P1
- Estimate: S
- Depends on: T24.12.01, T24.06.07
- Spec: FR-SCN-366
- Files: src/PowerSharp.Rendering/Scene/RenderOptions.cs, src/PowerSharp.Rendering/Scene/Effects3D/Text3DApproximator.cs
- Done when: `RenderOptions.DisableText3D` (default false) draws text bodies carrying `a:sp3d` or `a:scene3d` as flat glyph runs with their fills, outlines and two-dimensional effects, without camera projection, extrusion, contour or bevel and without `PS2403` for the text, while the shape's own 3D formatting still renders.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Options/Text3DSwitchTests.cs (extruded text with the switch equals the snapshot of the same body without 3D properties; a 3D shape whose text is switched off keeps its extrusion; the text stays as glyph runs rather than outlines).

### S24.13 — Black-and-white and grayscale modes

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S24.02, S24.03, S09.02
- Spec: FR-SCN-340..347, SR-SCN-001..002, RR-SCN-010, SR-SCN-007
- Story: As a user printing to a monochrome printer, I want grayscale and black-and-white output that honours each shape's `bwMode`, so that slides print legibly the way PowerPoint's grayscale and black-and-white views show them.
- Acceptance criteria:
  1. `bwMode` round-trips on shapes, pictures and groups; an absent attribute stays absent and unknown tokens are preserved.
  2. Every colour of every element maps through the §6.15 table during emission, and `Color` output ignores `bwMode` entirely.
  3. Pictures and backgrounds follow the table and the master background semantics.
  4. `BlackWhiteConversion` never changes a display list, and the `PowerPointGrayscale` simulation re-renders in grayscale colour mode.

#### T24.13.01 — bwMode mapping conformance

- Status: done
- Estimate: S
- Depends on: none
- Spec: SR-SCN-001, SR-SCN-002
- Files: tests/PowerSharp.Tests/Shapes/BlackWhiteModeMappingTests.cs, src/PowerSharp/Shapes/BlackWhiteMode.cs
- Done when: The E09 model member `Shape.BlackWhiteMode` and its PPTX mapping satisfy SR-SCN-001..002 for `p:spPr`, `a:spPr` and `p:grpSpPr`: the 11 `ST_BlackWhiteMode` tokens map both ways (`clr` ↔ `Color` … `hidden` ↔ `Hidden`), absence maps to null, unknown tokens map to `Unknown` and re-emit their raw token, and the writer emits `bwMode` only when declared; any deviation found is fixed in the E09 mapping in the same change.
- Tests: tests/PowerSharp.Tests/Shapes/BlackWhiteModeMappingTests.cs (round trip of each token on an auto shape, a picture and a group; an absent attribute stays absent; a `foo` token is preserved).

#### T24.13.02 — Effective bwMode and the colour-mode switch

- Status: done
- Estimate: S
- Depends on: T24.13.01, T24.01.07
- Spec: FR-SCN-341, FR-SCN-342, FR-SCN-345
- Files: src/PowerSharp.Rendering/Scene/Color/BlackWhiteModeResolver.cs
- Done when: The effective mode of an element is its declared mode, else `Automatic`, whatever the mode of its group; `Hidden` suppresses the element in `Grayscale` and `BlackAndWhite`; `Color` keeps the element's colours in both modes; `OutputColorMode.Color` ignores `bwMode` entirely.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Color/BlackWhiteModeResolverTests.cs (no inheritance from groups; `Hidden` in both modes; in `Color` output a deck's debug text is identical with and without its `bwMode` attributes).

#### T24.13.03 — Colour mapping of paints, text and effects

- Status: done
- Estimate: M
- Depends on: T24.13.02, T24.02.05, T24.03.03, T24.04.01
- Spec: FR-SCN-340, FR-SCN-343, RR-SCN-010
- Files: src/PowerSharp.Rendering/Scene/Color/BlackWhiteColorMapper.cs, src/PowerSharp.Rendering/Scene/Color/ColorModeFilter.cs
- Done when: In `Grayscale` and `BlackAndWhite`, every emitted colour is mapped during emission by the element's effective mode with the §6.15 table (L = 0.2126 R + 0.7152 G + 0.0722 B; gray, light, inverse, white and black) separately for the fill, line and text roles: solid colours, every gradient stop, pattern foreground and background, effect colours (shadow, glow, reflection, fill overlay) and run fills and outlines; alpha is preserved; every backend therefore receives already-mapped colours.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Color/BlackWhiteColorMapperTests.cs (data rows for 11 modes × 2 output modes × 3 roles on a known colour; gradient stops mapped individually; a shadow colour mapped).

#### T24.13.04 — Pictures and backgrounds in black-and-white modes

- Status: done
- Estimate: S
- Depends on: T24.13.03, T24.05.02, T24.01.06
- Spec: FR-SCN-343, FR-SCN-344, SR-SCN-007
- Files: src/PowerSharp.Rendering/Scene/Color/BlackWhiteImageEffects.cs
- Done when: Pictures receive a grayscale image effect appended to their effect chain, or the light, inverted, black-silhouette or white-silhouette variant the table gives for their mode; backgrounds are mapped by their `p:bg@bwMode` and are white without one (FR-SCN-344).
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Color/BlackWhitePictureTests.cs (the effect chain ends with the expected descriptor per mode; a gradient background in `BlackAndWhite` gives a white `DisplayList.Background`; `Grayscale` background stops are mapped).

#### T24.13.05 — BlackWhiteConversion pass-through and grayscale simulation

- Status: done
- Estimate: S
- Depends on: T24.13.02, T24.20.02, S25.09
- Spec: FR-SCN-346, FR-SCN-347
- Files: src/PowerSharp.Rendering/RenderingExtensions.cs, src/PowerSharp.Rendering/Scene/EntryPoints/RasterDispatch.cs
- Done when: `BlackWhiteConversion` values reach the chapter 25 1-bit outputs through `RasterOptions.BlackWhite` and never change a display list; a raster request with `VisionSimulation.PowerPointGrayscale` rebuilds the page with `OutputColorMode.Grayscale` before rasterizing, while `Luminance` and the colour-vision-deficiency kinds (protanopia, deuteranopia, tritanopia, achromatopsia) are left to the chapter 25 post-processing of a colour scene.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Color/ConversionPassThroughTests.cs (display lists identical for every `BlackWhiteConversion` value; a `PowerPointGrayscale` render builds a grayscale scene, observed through a recording backend; a `Protanopia` render builds a colour scene).

### S24.14 — Thumbnails and shape images

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.01, S25.05, T25.07.03
- Spec: FR-SCN-380..386, SR-SCN-017, FR-SCN-387..388
- Story: As an application developer, I want images and vector pages of single shapes, slide thumbnails and the PPTX thumbnail part built from the same scenes as full slides, so that previews, galleries and shape exports match the slides exactly.
- Acceptance criteria:
  1. `Slide`, `Shape` and `Appearance` bounds give pages of the slide size, the transformed geometry bounds and the visual bounds respectively.
  2. Shape images are transparent unless the background is requested, in which case the clipped slide background is drawn first.
  3. `RenderThumbnail(maxLongEdge)` produces an image whose long edge equals `maxLongEdge` pixels.
  4. PPTX saves with `RenderingLayoutServices.Default` receive a 256-pixel JPEG thumbnail of the first slide.
  5. `RenderSession.BuildShapePage` builds vector pages of single shapes, including `Frame` bounds and pages without the shape's rotation, for shape exporters.

#### T24.14.01 — Shape image pages for the three bounds kinds

- Status: done
- Estimate: M
- Depends on: T24.01.05, T24.16.01
- Spec: FR-SCN-380, FR-SCN-381, FR-SCN-383
- Files: src/PowerSharp.Rendering/Scene/ShapeImageOptions.cs, src/PowerSharp.Rendering/Scene/Thumbnails/ShapeImagePageBuilder.cs
- Done when: `ShapeImageOptions` and `ShapeImageBounds` exist; a `ScenePageKind.ShapeImage` page draws only the shape and its descendants: `Slide` gives a page of the slide size with the shape at its position, `Shape` a page of the transformed geometry bounds and `Appearance` a page of the visual bounds including outline width, arrowheads and effects (from the metrics of T24.16.01), each translated so that the bounds start at the page origin; placeholder shapes render with their inherited formatting and text exactly as on the slide.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Thumbnails/ShapeImagePageTests.cs (page sizes for the three kinds on a 30°-rotated shape with a 10 pt outer shadow and an arrowhead; a body placeholder keeps its layout font size; a group image includes all descendants).

#### T24.14.02 — Background inclusion and transparency

- Status: done
- Estimate: S
- Depends on: T24.14.01, T24.01.06
- Spec: FR-SCN-382
- Files: src/PowerSharp.Rendering/Scene/Thumbnails/ShapeImagePageBuilder.cs
- Done when: Shape image pages have no background (`DisplayList.Background` null and no background artifact) unless `IncludeBackground` is true, in which case the slide background, clipped to the page bounds in slide coordinates, is drawn first.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Thumbnails/ShapeImageBackgroundTests.cs (transparent by default; a gradient slide background clipped and offset to the shape bounds when requested).

#### T24.14.03 — Slide thumbnails

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SCN-384
- Files: src/PowerSharp.Rendering/RenderingExtensions.cs, src/PowerSharp.Rendering/Scene/Thumbnails/ThumbnailRenderer.cs
- Done when: `RenderThumbnail(slide, maxLongEdge = 256)` builds the slide scene and rasterizes it with the chapter 25 managed raster backend so that the long edge equals `maxLongEdge` pixels and the short edge is the proportional value rounded half to even (at least 1); `maxLongEdge` below 1 throws `ArgumentOutOfRangeException`; backend selection through `RasterOptions.Backend` is added by T24.20.02.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Thumbnails/ThumbnailTests.cs (a 16:9 slide at 256 gives 256 × 144; a 3:4 portrait slide at 100 gives 75 × 100; `maxLongEdge = 0` throws).

#### T24.14.04 — PPTX thumbnail service

- Status: done
- Estimate: S
- Depends on: T24.14.03
- Spec: FR-SCN-385, SR-SCN-017
- Files: src/PowerSharp.Rendering/RenderingLayoutServices.cs, src/PowerSharp.Rendering/Scene/Thumbnails/ThumbnailService.cs, src/PowerSharp/Formats/LayoutServices.cs
- Done when: An `IThumbnailService` joins the core save-time layout services next to those of 01 §3.2 (the core interface is created in the same change, since 01 §3.2 does not list it yet), and `RenderingLayoutServices.Default` implements it by returning JPEG bytes at quality 85 of the first slide with a 256-pixel long edge, which the chapter 21 writer stores as `docProps/thumbnail.jpeg`; without the service the writer keeps its existing behaviour.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Thumbnails/ThumbnailServiceTests.cs (the bytes decode as a 256 × 144 baseline JPEG for a 16:9 deck; a stub writer receives the bytes through `SaveOptions.Layout`).

#### T24.14.05 — Paragraph images

- Status: done
- Priority: P2
- Estimate: S
- Depends on: T24.14.01, T24.03.02
- Spec: FR-SCN-386
- Files: src/PowerSharp.Rendering/Scene/Thumbnails/ParagraphImageBuilder.cs, src/PowerSharp.Rendering/RenderingExtensions.cs
- Done when: `Paragraph.RenderToImage` lays out the whole text body of the paragraph's shape and emits only that paragraph's lines (glyph runs, decorations, highlights and bullets) on a page sized to the union of their line boxes, in the shape's text-frame orientation.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Thumbnails/ParagraphImageTests.cs (the second of three paragraphs: the page height equals its line boxes, glyph runs of the other paragraphs are absent and its bullet is present).

#### T24.14.06 — Vector shape pages

- Status: done
- Estimate: M
- Depends on: T24.14.01, T24.14.02
- Spec: FR-SCN-387, FR-SCN-388
- Files: src/PowerSharp.Rendering/Scene/ShapePageOptions.cs, src/PowerSharp.Rendering/Scene/ShapeImageOptions.cs, src/PowerSharp.Rendering/Scene/RenderSession.cs, src/PowerSharp.Rendering/Scene/Thumbnails/ShapeImagePageBuilder.cs
- Done when: `RenderSession.BuildShapePage(shape, ShapePageOptions?, ct)` returns a `ScenePage` holding a vector display list of one shape and its descendants (`ScenePageKind.ShapeImage`, chapter 03 page kind `ShapeThumbnail`) with the same element markers, links and structure tags as on the slide; `ShapePageOptions` (`Bounds` default `Appearance`, `IncludeBackground`, `ApplyRotation` default true) and `ShapeImageBounds.Frame` exist; `Frame` gives a page of the axis-aligned bounds of the shape's `a:xfrm` rectangle after the applied transform and clips content outside it; `ApplyRotation = false` drops the shape's own rotation while keeping its flips and its descendants' rotations; auto shapes, groups, pictures, table, chart and SmartArt frames, OLE previews and media posters can all be paged.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Thumbnails/ShapePageTests.cs (a 30°-rotated callout: page sizes for `Frame`, `Shape` and `Appearance` with rotation on and off; content outside the frame clipped for `Frame`; element markers and tags present; a group, a table frame through a fake contributor and a picture paged alone).

### S24.15 — Links, structure tags and reading order

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S03.01
- Spec: FR-SCN-400..410, SR-SCN-009..010, RR-SCN-015..016, FR-SCN-147, FR-SCN-411, FR-SCN-503
- Story: As an accessibility engineer, I want links, structure tags and reading order emitted with the scene, so that tagged PDF and HTML exports are navigable and meet PDF/UA-2 and WCAG.
- Acceptance criteria:
  1. Every row of the §6.16 link-target table maps as specified, including dropped targets with `PS2406` and `PS2407`.
  2. Tagged pages have one `Sect` per page, headings, paragraphs, lists, tables, figures and formulas tagged per §6.17, and artifacts for decorative, background, layout and pagination content.
  3. Tags enclose exactly their element's commands, sit inside the element's marker, never split glyph runs and carry language and actual text.
  4. `Document`, `TitleFirst` and `Visual` reading orders give the documented element order.
  5. `Formula` tags carry the equation's MathML as associated content.

#### T24.15.01 — Link target mapping

- Status: done
- Estimate: M
- Depends on: T24.01.02
- Spec: FR-SCN-400, FR-SCN-401, FR-SCN-402, SR-SCN-010
- Files: src/PowerSharp.Rendering/Scene/Links/LinkTargetMapper.cs
- Done when: Every row of §6.16 maps: external `http`, `https`, `ftp` and `file` targets → `Uri`; `mailto:` → `Email(address, subject)`; `ppaction://hlinksldjump` → `Page(index)` of the target slide's page in the session's page list, or dropped with `PS2406` when the target is excluded or missing; `ppaction://hlinkshowjump?jump=` with `nextslide`, `previousslide`, `firstslide`, `lastslide` and `endshow` → the matching `NamedAction`, and `lastslideviewed` → `PreviousPage`; `ppaction://hlinkfile` → `Uri` of the file target; `javascript:` → dropped unless `AllowScriptLinks`, reporting `PS2407`; `program`, `macro` and `ole` actions → no link with `PS2407`; `media`, `customshow` and `noaction` → no link; `a:hlinkHover` is ignored, and `@tooltip` and `@endSnd` do not change targets.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Links/LinkTargetMapperTests.cs (one data row per table row; a jump to an excluded hidden slide reports `PS2406`; `javascript:` with and without `AllowScriptLinks`).

#### T24.15.02 — Link regions

- Status: done
- Estimate: S
- Depends on: T24.15.01, T24.03.02, S24.03
- Spec: FR-SCN-147, FR-SCN-400, RR-SCN-015
- Files: src/PowerSharp.Rendering/Scene/Links/LinkRegionEmitter.cs
- Done when: With `EmitLinks` true, shape click hyperlinks emit one `Link` over the shape's transformed outline, and text hyperlinks emit one `Link` per line over the union of the run's line-box rectangles recorded by T24.03.02; link commands follow the content they cover and precede the next element; with `EmitLinks` false no `Link` is emitted.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Links/LinkRegionTests.cs (a rotated shape's link region equals its outline; a hyperlink run wrapping onto two lines gives two `Link` commands; links follow their content; `EmitLinks` false emits none).

#### T24.15.03 — Structure tagging core

- Status: done
- Estimate: M
- Depends on: T24.01.03
- Spec: FR-SCN-403, FR-SCN-410, RR-SCN-016, FR-SCN-503
- Files: src/PowerSharp.Rendering/Scene/Structure/StructureTagger.cs, src/PowerSharp.Rendering/Scene/Structure/StructureContext.cs, tests/PowerSharp.Rendering.Tests/Scene/Testing/StructureDump.cs
- Done when: With `Structure = Tagged`, each page is wrapped in a `Sect` tag titled with the slide title, else "Slide N"; each element's tag sits inside the element's marker, encloses exactly its commands including its effects layer, is balanced and never splits a glyph run; with `StructureMode.None` no `BeginTag` is emitted; `StructureDump` renders the tag tree with roles and attributes as indented text for golden files.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Structure/StructureTaggerTests.cs (the `Sect` title from the title placeholder and the "Slide 3" fallback; the tag of a shape with a shadow encloses its layer; untagged mode emits no tags; a golden structure dump for a three-shape slide).

#### T24.15.04 — Heading, paragraph, list, table and formula roles

- Status: done
- Estimate: M
- Depends on: T24.15.03, T24.03.05
- Spec: FR-SCN-404, FR-SCN-406
- Files: src/PowerSharp.Rendering/Scene/Structure/TextStructureTagger.cs
- Done when: Title placeholders (`title`, `ctrTitle`) are tagged `H{TitleHeadingLevel}`; `subTitle` and other text are tagged `P` per paragraph; bulleted or numbered paragraphs become `L` containing `LI`, with `Lbl` for the bullet and `LBody` for the text and a nested `L` per level; tags carry the language of their text (run or paragraph language, else the presentation default); table contributors tag `Table`, `TR`, `TH` (header-row and first-column cells) and `TD` through `SceneContext`, and math is tagged `Formula`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Structure/TextStructureTests.cs (`TitleHeadingLevel = 2`; nesting of a three-level bullet list; mixed en-US and fr-FR runs; table tagging through a fake table contributor; a formula through a fake math contributor).

#### T24.15.05 — Figures, alt text, artifacts and decorative content

- Status: done
- Estimate: M
- Depends on: T24.15.03
- Spec: FR-SCN-404, FR-SCN-405, FR-SCN-407, SR-SCN-009
- Files: src/PowerSharp.Rendering/Scene/Structure/FigureTagger.cs
- Done when: Pictures, charts, SmartArt, media, OLE objects, ink, zoom objects and 3D models are tagged `Figure` with alternate text from `cNvPr@descr` and `cNvPr@title` as the title attribute; elements marked `adec:decorative`, backgrounds and master and layout content become background or layout artifacts; header, footer, date and slide-number placeholders become pagination artifacts; a group with alt text is one `Figure` whose children are artifacts, and a group without alt text tags its children individually.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Structure/FigureTaggingTests.cs (a picture's alt text and title; a decorative picture as an artifact; the footer as a pagination artifact; groups with and without alt text).

#### T24.15.06 — Actual text and reading order modes

- Status: done
- Estimate: M
- Depends on: T24.15.04, T24.03.08
- Spec: FR-SCN-406, FR-SCN-408
- Files: src/PowerSharp.Rendering/Scene/Structure/ReadingOrder.cs, src/PowerSharp.Rendering/Scene/Structure/TextStructureTagger.cs, docs/spec/24-scene-construction.md
- Done when: Warped or outlined text carries actual text equal to its source text; element content stays in z-order (RR-SCN-002) while each element tag receives a reading index: `Document` follows `p:spTree` order, `TitleFirst` moves the title placeholder first, and `Visual` (Enhancement) orders elements by rows (top to bottom) and columns (left to right, right to left for RTL decks) of their geometry bounds; the row-grouping rule for chapter 24 open question 12 is proposed with fixtures and written into chapter 24, and the structure attribute carrying the reading index is agreed with the E03 owner.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Structure/ReadingOrderTests.cs (a title that is last in `p:spTree` moves first; a two-column layout in `Visual` order for an LTR and an RTL deck; actual text on warped text).

#### T24.15.07 — Notes and handout page tagging

- Status: done
- Estimate: S
- Depends on: T24.15.05, T24.09.02, T24.11.02
- Spec: FR-SCN-409
- Files: src/PowerSharp.Rendering/Scene/Structure/PageStructureTagger.cs
- Done when: Notes pages tag the slide image as a `Figure` with alternate text "Slide N: title" and the notes body paragraphs as `P`; handout pages tag each slot as a `Figure` with the same alternate text; header and footer items stay pagination artifacts.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Structure/NotesHandoutTaggingTests.cs (golden structure dumps for a notes page and a six-slot handout page).

#### T24.15.08 — MathML associated content on Formula tags

- Status: done
- Milestone: M4
- Priority: P1
- Estimate: S
- Depends on: T24.15.04, T24.07.08
- Spec: FR-SCN-411
- Files: src/PowerSharp.Rendering/Scene/IInlineMathRenderer.cs, src/PowerSharp.Rendering/Scene/Structure/FormulaTagger.cs, tests/PowerSharp.Rendering.Tests/Scene/Testing/StructureDump.cs
- Done when: The `IInlineMathRenderer` contract returns, with each rendered equation, its MathML (chapter 19 implements it with `ToMathML` and the MathML Core profile); `Formula` tags carry that MathML as associated content with media type `application/mathml+xml` besides their alternate text, through the `StructureTag` associated-content attribute agreed with the E03 owner (chapter 24 open question 13); math drawn only from its fallback picture, without a math model, carries alternate text only; the structure dump prints the media type and a SHA-256 of the associated content.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Structure/FormulaTaggingTests.cs (a fake math contributor's MathML for a fraction and a matrix appears on their `Formula` tags; fallback-only math has no associated content; two builds give identical content).

### S24.16 — Scene metrics

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.02, S24.03, S24.04
- Spec: FR-SCN-450..454, FR-SCN-501..503
- Story: As a lint, vision or export developer, I want per-element measured bounds, outlines, text results and element markers from the scene that rendering uses, so that layout checks, marks and exported structures agree with what is drawn.
- Acceptance criteria:
  1. Every drawn element appears once in z-order with geometry bounds, visual bounds, outline, opacity flag and off-page fraction in page points.
  2. Text metrics report overflow, line count, minimum font size and autofit scale from the layout used for drawing.
  3. Metrics serialize identically with caches on or off and across repeated builds.
  4. Paragraph, run, word and letter element markers are emitted when `ElementMarkers` requests them, without changing metrics or glyph positions.

#### T24.16.01 — Element metrics with geometry and visual bounds

- Status: done
- Estimate: M
- Depends on: T24.04.03, T24.02.08
- Spec: FR-SCN-450
- Files: src/PowerSharp.Rendering/Scene/SceneMetrics.cs, src/PowerSharp.Rendering/Scene/Metrics/MetricsCollector.cs, src/PowerSharp.Rendering/Scene/Metrics/VisualBounds.cs
- Done when: `SceneMetrics`, `ElementMetrics` and `ElementKind` exist (`TextMetrics` comes with T24.16.02, which fills it); every drawn element is listed in z-order with its ref, kind, z-index, geometry bounds (bounds of the transformed outline), visual bounds (geometry bounds expanded by half the line width, times the miter limit capped at 10 for miter joins, united with arrowhead bounds and effect extents per §6.18) and its transformed outline, in page points; `Find(ref)` is a dictionary lookup; skipped elements are absent; contributor sub-element metrics are included.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Metrics/ElementMetricsTests.cs (analytic geometry bounds of a rotated rectangle; visual bounds of an 8 pt miter-joined line; arrowhead and shadow extents; group children listed after their group; `Find` on a missing ref returns null).

#### T24.16.02 — Text metrics

- Status: done
- Estimate: S
- Depends on: T24.16.01, T24.03.06
- Spec: FR-SCN-451
- Files: src/PowerSharp.Rendering/Scene/Metrics/TextMetricsBuilder.cs
- Done when: `TextMetrics` reports the content bounds (union of line boxes), the available bounds, overflow points = max(0, content height − available height), overflow lines (lines whose bottom is below the available bottom), the line count, the smallest effective font size and the autofit scale applied, all taken from the same chapter 12 layout used for drawing.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Metrics/TextMetricsTests.cs (fitting text has zero overflow; three overflowing lines with exact overflow points; `normAutofit fontScale="62500"` reported as 0.625; the smallest size in a mixed-size body).

#### T24.16.03 — Off-page fraction and opacity flag

- Status: done
- Estimate: S
- Depends on: T24.16.01, S14.07
- Spec: FR-SCN-452, FR-SCN-453
- Files: src/PowerSharp.Rendering/Scene/Metrics/MetricsCollector.cs
- Done when: `OffPageFraction` is the fraction of the visual-bounds area outside the page; `IsOpaque` is true only for elements with an opaque solid fill or a picture fill whose image header reports no alpha channel, with no fill alpha, effects or soft edges, so occlusion checks stay conservative.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Metrics/OpacityAndOffPageTests.cs (a shape half off the page gives 0.5 and one fully off gives 1; a 50% alpha solid is not opaque; a JPEG picture is opaque; an RGBA PNG is not; a shape with a glow is not).

#### T24.16.04 — Metrics serialization and cache independence

- Status: done
- Estimate: S
- Depends on: T24.16.02, T24.16.03, T24.08.04
- Spec: FR-SCN-454
- Files: src/PowerSharp.Rendering/Scene/Metrics/MetricsSerializer.cs, tests/PowerSharp.Rendering.Tests/Scene/Metrics/MetricsDeterminismTests.cs
- Done when: A canonical text serialization of `SceneMetrics` (invariant culture, floats rounded to 1/4096 pt) exists for golden files, and metrics serialize identically with caches enabled and disabled and across repeated builds of every fixture deck; independence from overlays is verified by T24.17.02.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Metrics/MetricsDeterminismTests.cs (comparisons across cache modes and repeated builds over the fixture decks).

#### T24.16.05 — Paragraph, run, word and letter element markers

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T24.03.04, T24.03.05, T24.03.08, T24.07.01
- Spec: FR-SCN-501, FR-SCN-502, FR-SCN-503
- Files: src/PowerSharp.Rendering/Scene/ElementMarkerLevel.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs, src/PowerSharp.Rendering/Scene/Text/TextElementMarkers.cs, src/PowerSharp.Rendering/Scene/Text/GlyphRunSplitter.cs
- Done when: `ElementMarkerLevel` and `RenderOptions.ElementMarkers` (default `Shape`) exist; at `Paragraph`, `Run`, `Word` and `Letter` levels every text body, table cells included through `SceneContext`, emits nested markers with the refs of FR-SCN-501 (`…/text/para:n`, `…/text/para:n/run:m`, and the paragraph ref with the UTF-16 range of each word or grapheme cluster from the chapter 12 UAX #29 segmentation); at `Word` and `Letter` levels glyph runs are split at unit boundaries without changing positions, cluster maps or paints, a ligature cluster stays whole in the unit where it starts, and each unit's highlight, decorations, outline and links (and, for warped text, its outlines and invisible runs) lie inside its marker; at `Run` and finer levels lines are emitted unit by unit in visual order (§6.20), and a word crossing a run boundary becomes two word markers.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/TextElementMarkerTests.cs (refs for a two-paragraph body at each level; a mixed Arabic and Latin line in visual order; "office" with an "ffi" ligature at `Letter` level keeps the ligature in one marker; a word crossing a run boundary; with markers stripped, `Paragraph` output equals `Shape` output and the finer levels draw the same glyphs at the same positions with the same paints; the element-index bounds of a word equal the union of its glyph bounds).

### S24.17 — Overlay hook

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.16
- Spec: FR-SCN-432..433, RR-SCN-017, FR-SCN-512
- Story: As a vision-render developer, I want an overlay hook that draws after all page content with the final metrics, so that marks can be added without changing the page's content, metrics or structure.
- Acceptance criteria:
  1. The overlay runs once per page after all content with the page's final metrics.
  2. Overlay commands sit in a final isolated layer inside a layout artifact.
  3. Metrics and the structure tree are identical with and without an overlay, and a throwing overlay leaves the page intact and reports `PS2405`.

#### T24.17.01 — Overlay invocation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SCN-432, FR-SCN-512
- Files: src/PowerSharp.Rendering/Scene/ISceneOverlay.cs, src/PowerSharp.Rendering/Scene/Overlay/OverlayStage.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs
- Done when: `ISceneOverlay.Render(builder, metrics, page)` is exposed as `RenderOptions.Overlay` and invoked once per page after all content and comment markers with the page's final metrics; an exception from the overlay is caught, reported with `PS2405` and leaves the page content unchanged.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Overlay/OverlayInvocationTests.cs (called once per page with the final metrics; a throwing overlay gives the no-overlay page plus `PS2405`).

#### T24.17.02 — Overlay isolation and artifacts

- Status: done
- Estimate: S
- Depends on: T24.17.01
- Spec: FR-SCN-432, FR-SCN-433, RR-SCN-017
- Files: src/PowerSharp.Rendering/Scene/Overlay/OverlayStage.cs, src/PowerSharp.Rendering/Scene/Overlay/OverlayBuilderGuard.cs
- Done when: Overlay commands are emitted in a final isolated `PushLayer` inside `BeginArtifact(Layout)`; the builder handed to the overlay rejects `BeginTag` and element annotations, so overlay content never adds metrics or structure; metrics and structure dumps from `BuildPage` are identical with and without an overlay.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Overlay/OverlayIsolationTests.cs (the debug text shows the final layer inside a layout artifact; metrics text and structure dump are identical; an overlay calling `BeginTag` is reported and its content discarded).

#### T24.17.03 — Fake-mark overlay fixture

- Status: done
- Estimate: S
- Depends on: T24.17.02
- Spec: FR-SCN-432, FR-SCN-525
- Files: tests/PowerSharp.Rendering.Tests/Scene/Overlay/FakeMarkOverlay.cs, tests/PowerSharp.Rendering.Tests/Scene/Overlay/OverlaySnapshotTests.cs
- Done when: A test overlay draws numbered badges at each element's visual-bounds corner taken from the metrics, as the reference behaviour for the chapter 38 set-of-marks overlay; snapshots cover a slide with a group, a rotated shape and a partly off-page shape.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Overlay/OverlaySnapshotTests.cs (snapshots; badge positions equal the visual-bounds corners in the metrics).

### S24.18 — Scene overrides for animation frames

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S24.17, S20.03
- Spec: FR-SCN-430..431, RR-SCN-014
- Story: As an animation-export developer, I want per-element overrides for visibility, transform, opacity, colours and text reveal applied while the scene is built, so that animation frames come from the same pipeline as static slides.
- Acceptance criteria:
  1. Named elements can be shown, hidden, transformed about their centre, faded, recoloured and revealed progressively.
  2. Opacity on a single-paint element folds into the paint alpha instead of a layer.
  3. Without overrides the display list is identical to a static build.

#### T24.18.01 — SceneOverrides types and visibility and transform overrides

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-SCN-430
- Files: src/PowerSharp.Rendering/Scene/SceneOverrides.cs, src/PowerSharp.Rendering/Scene/Overrides/OverrideApplier.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs
- Done when: `SceneOverrides`, `ElementOverride` and `TextReveal` exist and `SceneOverrides` is exposed as `RenderOptions.Overrides`; for each named element `Visible` shows or hides it (overriding `cNvPr@hidden`) and `Transform` is applied around the element centre c as T(−c) × M × T(c) before the element's page transform; overrides whose refs do not resolve are ignored; master and layout shapes with overrides are excluded from shared sub-lists; an empty override set gives display lists identical to a static build.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Overrides/VisibilityTransformOverrideTests.cs (hide a visible shape; show a hidden one; a 2× scale about the centre checked through the metrics bounds; an override on a layout shape forces per-page emission; empty overrides equal the static snapshot).

#### T24.18.02 — Opacity and colour overrides

- Status: done
- Estimate: S
- Depends on: T24.18.01
- Spec: FR-SCN-430, RR-SCN-014
- Files: src/PowerSharp.Rendering/Scene/Overrides/OverrideApplier.cs
- Done when: `Opacity` on an element drawn with a single paint folds into the paint alpha, and on any other element wraps it in a layer with that opacity; `FillColor` replaces the element's fill with a solid paint of that colour and `LineColor` replaces its line paint, after theme resolution.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Overrides/OpacityColorOverrideTests.cs (a solid-only shape at 50% changes the paint alpha without a layer; a shape with fill and outline at 50% gets a layer; fill-colour replacement on a gradient shape; line-colour replacement).

#### T24.18.03 — Progressive text reveal

- Status: done
- Estimate: M
- Depends on: T24.18.01, T24.03.02
- Spec: FR-SCN-430
- Files: src/PowerSharp.Rendering/Scene/Overrides/TextRevealEmitter.cs, docs/spec/24-scene-construction.md
- Done when: `TextReveal` is defined (reveal unit paragraph, word or letter; number of units revealed; an optional opacity for the unit in progress) and its members are recorded in chapter 24 §3.3, which declares the type without members; only the revealed units' glyph runs, decorations, highlights and bullets are emitted while the layout stays that of the full text, so unrevealed text keeps its space.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Overrides/TextRevealTests.cs (revealing 2 of 3 paragraphs, 3 words and 5 letters gives the expected glyph counts; glyph positions equal those of the full layout; the unit in progress carries the given opacity).

#### T24.18.04 — Media time and video frames

- Status: done
- Milestone: M7
- Priority: P3
- Estimate: S
- Depends on: T24.18.01, T24.07.04, S15.03, S15.06
- Spec: FR-SCN-431
- Files: src/PowerSharp.Rendering/Scene/Overrides/MediaFrameSelector.cs
- Done when: When `SceneOverrides.MediaTime` is set and the chapter 15 hook provides a frame source for a video, the poster is replaced by the frame at that time, as an image resource keyed by media blob and time; otherwise the poster is drawn.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Overrides/MediaTimeTests.cs (a fake frame source is called with the time and its frame is drawn; without a source the poster is drawn).

### S24.19 — Parallel page building and determinism

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.01, S24.08
- Spec: FR-SCN-470..474, FR-SCN-510..514, NFR-SCN-009
- Story: As a server developer, I want pages built in parallel, cancellably and deterministically, with limits and diagnostics instead of exceptions, so that batch exports are fast, bounded and reproducible.
- Acceptance criteria:
  1. `BuildPages` yields pages in page order while building up to `MaxDegreeOfParallelism` pages at once, and builds sequentially on browser-wasm or with parallelism 1.
  2. Cancellation stops a build within 50 ms on typical pages, and progress is reported per page.
  3. Scene limits are registered with the chapter 05 limit catalog, and no model content a reader accepted makes scene construction throw.
  4. Repeated builds in one process and in a child process serialize identically, and scene code follows the §6.19 rules.

#### T24.19.01 — Ordered parallel BuildPages

- Status: done
- Estimate: M
- Depends on: T24.08.03
- Spec: FR-SCN-470, FR-SCN-472
- Files: src/PowerSharp.Rendering/Scene/Session/ParallelPageBuilder.cs, src/PowerSharp.Rendering/Scene/RenderSession.cs
- Done when: `BuildPages` builds pages concurrently up to `MaxDegreeOfParallelism` (default `Environment.ProcessorCount`) with a bounded look-ahead window and yields them strictly in page order; shared caches return identical results whichever thread built an entry first.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Session/ParallelBuildTests.cs (yield order with randomized per-page delays; the observed maximum of concurrent builds stays at or below `MaxDegreeOfParallelism`; output identical to a sequential build).

#### T24.19.02 — Sequential path for browser-wasm and single-thread builds

- Status: done
- Estimate: S
- Depends on: T24.19.01
- Spec: FR-SCN-471
- Files: src/PowerSharp.Rendering/Scene/Session/ParallelPageBuilder.cs
- Done when: On browser-wasm (`OperatingSystem.IsBrowser()`) or with `MaxDegreeOfParallelism = 1`, pages are built sequentially on the calling thread without thread-pool work items, lazily as the enumerator advances.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Session/SequentialBuildTests.cs (every page is built on the caller's managed thread; page n is built only when `MoveNext` reaches it).

#### T24.19.03 — Cancellation and progress

- Status: done
- Estimate: S
- Depends on: T24.19.01
- Spec: FR-SCN-473, FR-SCN-474
- Files: src/PowerSharp.Rendering/Scene/Building/SceneBuilder.cs, src/PowerSharp.Rendering/Scene/Session/ParallelPageBuilder.cs
- Done when: Cancellation is checked before each element and each page, and the token is passed into text layout and contributors, so a build stops within 50 ms on typical pages; `Progress` receives one `ProgressInfo` per completed page with the page index and the total, and nothing after cancellation.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Session/CancellationProgressTests.cs (cancelling 10 ms into a 2,000-shape page throws `OperationCanceledException` within 50 ms; the progress count equals the page count; no progress after cancellation).

#### T24.19.04 — Limit registration and no-throw policy

- Status: done
- Estimate: M
- Depends on: T24.01.07, T24.07.03
- Spec: FR-SCN-510, FR-SCN-511, FR-SCN-512, FR-SCN-513
- Files: src/PowerSharp.Rendering/Scene/Building/SceneBudget.cs, src/PowerSharp.Rendering/Scene/SceneLimits.cs, eng/diagnostics/registry.json, docs/spec/24-scene-construction.md
- Done when: `MaxSceneCommandsPerPage` and `MaxZoomDepth` are registered, and `MaxGroupDepth` and `MaxShapesPerSlide` reused, in the chapter 05 limit catalog with per-preset defaults and `SceneLimits.Default` reads them; `PS2401`–`PS2413` are registered in `eng/diagnostics/registry.json` with the chapter 24 §8 severities; an unexpected exception from a built-in emitter is caught per element, the element is skipped and a new code `PS2414` (element not rendered) is reported, the code being added to chapter 24 §8 in the same change; cancellation is never caught; the scene performs I/O only through `RenderOptions.Resources` and the font provider.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Building/NoThrowPolicyTests.cs (an element whose geometry evaluation throws is skipped with `PS2414` and the page completes; the registry contains every scene code; the limits are readable through `ResourceLimits.Get`; a recording resolver and font provider are the only I/O channels observed).

#### T24.19.05 — Linear work per page

- Status: done
- Estimate: S
- Depends on: T24.19.01
- Spec: FR-SCN-514
- Files: src/PowerSharp.Rendering/Scene/Building/SceneWorkCounters.cs, tests/PowerSharp.Rendering.Tests/Scene/Building/LinearScalingTests.cs
- Done when: Internal work counters (emitter calls, cache lookups, metric insertions, glyph-run emissions) are exposed to tests, and pages with 1,000, 2,000 and 4,000 shapes carrying 10,000, 20,000 and 40,000 glyphs show every counter growing by a factor of at most 2.2 per doubling.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Building/LinearScalingTests.cs (the counter ratios for each doubling).

#### T24.19.06 — Determinism rules and repeat builds

- Status: done
- Estimate: S
- Depends on: T24.19.01
- Spec: NFR-SCN-009
- Files: tests/PowerSharp.Architecture.Tests/SceneDeterminismRulesTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Determinism/RepeatBuildTests.cs
- Done when: An architecture test enforces the §6.19 rules for scene code (no enumeration of hash-ordered collections in emission paths, no hardware intrinsics or fused multiply-add in result-defining code under `Scene/`), and a synthetic 30-slide deck built twice in one process and once in a child process gives identical debug serializations.
- Tests: tests/PowerSharp.Architecture.Tests/SceneDeterminismRulesTests.cs (fails on a fixture emitter that enumerates a `Dictionary`); tests/PowerSharp.Rendering.Tests/Scene/Determinism/RepeatBuildTests.cs (the three serializations are equal).

### S24.20 — Public rendering entry points

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.01, S24.14, T25.07.01, S25.12
- Spec: FR-SCN-490..494, IR-ARC-004, FR-SCN-495
- Story: As an application developer, I want simple extension methods that build scenes and images for slides, shapes and whole presentations, so that common rendering needs one call and exporters share one page source.
- Acceptance criteria:
  1. `BuildDisplayList` and `BuildScene` return exactly what a single-page session builds.
  2. `RenderToImage`, `RenderThumbnail` and `RenderPages` rasterize through the backend selected by `RasterOptions.Backend`.
  3. `RenderPages` honours the page layout in `RenderOptions.PageLayout`.
  4. The core assembly has no rendering dependency, and every public scene type is baselined with XML documentation.

#### T24.20.01 — BuildDisplayList and BuildScene for slides and shapes

- Status: done
- Estimate: S
- Depends on: T24.14.06
- Spec: FR-SCN-490, FR-SCN-494, FR-SCN-495
- Files: src/PowerSharp.Rendering/RenderingExtensions.cs
- Done when: `Slide.BuildDisplayList(options)` and `Slide.BuildScene(options)` are extension methods in `PowerSharp.Rendering` that create a single-page session for the slide (hidden slides included), build its page and dispose the session; `Shape.BuildDisplayList(ShapePageOptions?, RenderOptions?)` and `Shape.BuildScene(...)` return the shape page of T24.14.06 the same way; the layering test confirms that `PowerSharp` does not reference `PowerSharp.Rendering`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/EntryPoints/BuildSceneTests.cs (results equal the `RenderSession.BuildPage` and `BuildShapePage` outputs; a hidden slide builds; the session is disposed).

#### T24.20.02 — RenderToImage through backend selection

- Status: done
- Estimate: M
- Depends on: T24.20.01
- Spec: FR-SCN-491
- Files: src/PowerSharp.Rendering/RenderingExtensions.cs, src/PowerSharp.Rendering/Scene/EntryPoints/RasterDispatch.cs
- Done when: `Slide.RenderToImage`, `Shape.RenderToImage` (with `ShapeImageOptions`), `RenderThumbnail` and `Presentation.RenderPages` build scenes and rasterize them with the chapter 25 backend selected by `RasterOptions.Backend` (managed by default, native when enabled and available), returning `RenderedImage` with the presentation version.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/EntryPoints/RenderToImageTests.cs (a filled shape gives non-transparent pixels on the managed backend; `Native` without the core falls back with `PS2601`; `RenderedImage.PresentationVersion` is set; a shape image of each bounds kind).

#### T24.20.03 — Page layouts in RenderPages

- Status: done
- Estimate: S
- Depends on: T24.20.02
- Spec: FR-SCN-492
- Files: src/PowerSharp.Rendering/RenderingExtensions.cs
- Done when: `RenderPages(selection, raster, render)` enumerates pages through `RenderSession.GetPages` for `RenderOptions.PageLayout` and lazily yields one `RenderedImage` per page in order from the session's ordered parallel builder, so slide, notes and handout pages share one path (notes and handout pages are exercised by T24.09.02 and T24.11.02).
- Tests: tests/PowerSharp.Rendering.Tests/Scene/EntryPoints/RenderPagesTests.cs (page count and order with a hidden slide excluded; lazy enumeration builds no page before `MoveNext`; the images belong to the caller).

#### T24.20.04 — Exporter page source

- Status: done
- Estimate: S
- Depends on: T24.20.01
- Spec: FR-SCN-493, FR-SCN-494
- Files: src/PowerSharp.Rendering/Scene/EntryPoints/ExportPageSource.cs, tests/PowerSharp.Architecture.Tests/ScenePathTests.cs
- Done when: `ExportPageSource` wraps session creation, page selection, page layout and ordered building for the E27–E30 exporters; an architecture test asserts that the `PowerSharp.Export.*` assemblies reference neither `PowerSharp.Text.Layout` nor the internal scene emitters, so exporters obtain pages only through `RenderSession`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/EntryPoints/ExportPageSourceTests.cs (pages in order with the requested layout; one session per export); tests/PowerSharp.Architecture.Tests/ScenePathTests.cs (the reference check over the export assemblies).

#### T24.20.05 — Public API baseline and API review

- Status: review (the record is written; a person has to sign it off, D-164)
- Estimate: S
- Depends on: T24.20.02, T24.20.03, T24.20.04
- Spec: FR-SCN-494, IR-ARC-004, IR-ARC-003
- Files: src/PowerSharp.Rendering/PublicAPI.Unshipped.txt, docs/api/reviews/E24-scene-api.md
- Done when: Every public scene type of chapter 24 §3.3 is recorded in `PublicAPI.Unshipped.txt` with XML documentation; the API review record checks rules API1–API12 (sealed types, records for options, `IReadOnlyList` collections, no `System.Drawing`) and the namespace placement, including the `ScenePageKind` naming chosen to avoid a clash with the chapter 03 page kind.
- Tests: the build fails on undeclared public members (RS0016, RS0017); the review record is signed off in the pull request.

### S24.21 — AI surface: measured fields, operations and rendering lint

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.16, S24.17, T38.02.05, T38.02.08, S38.03, S38.04, S38.05
- Spec: FR-SCN-520..525
- Story: As an agent developer, I want measured layout facts in `DeckView`, the two chapter 24 operations and rendering lint rules computed from the same scenes as rendering, so that agents can see and fix overflow, occlusion and print problems.
- Acceptance criteria:
  1. The measuring `Describe` adds the fields of chapter 24 §12.1 at each detail level, deterministically, and omits values whose measurement failed.
  2. `setBlackWhiteMode` and `setBackgroundGraphicsVisible` validate, apply, dry-run and roll back through the shared operations engine.
  3. PSL2401–PSL2407 have positive and negative fixtures, and their suggested operations clear or reduce the finding.
  4. Chapter 38 layout lint and vision marks take their measurements from `SceneMetrics`.

#### T24.21.01 — Measuring Describe fields

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-SCN-520, FR-SCN-521, FR-AIX-010, FR-AIX-051
- Files: src/PowerSharp.Rendering/Agent/View/MeasuredDeckViewContributor.cs, src/PowerSharp.Rendering/Agent/View/MeasuredFields.cs
- Done when: `presentation.Describe(options, measure: true)` adds the fields of §12.1: at `Outline`, `backgroundGraphicsHidden` for slides with `showMasterSp="0"`; at `Layout`, `visualBounds` (points and percent of slide), `offSlideFraction`, `occludedBy` (refs of opaque elements above that cover more than 50%), `textOverflow` (points and lines) and `minFontSize`; at `Style`, `bwMode` when declared; at `Full`, `renderComplexity` per slide (command count and raster-island estimate); values come from the scenes rendering uses, are deterministic and are omitted, never guessed, when an element's measurement fails; a measuring request through the core without the rendering contributor fails with `PSA2401`.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/View/MeasuredDeckViewTests.cs (snapshots at each detail level for a fixture deck; an occluded element listed with its occluder; a failed measurement omitted; the JSON validates against the DeckView schema; `PSA2401` without the contributor).

#### T24.21.02 — setBlackWhiteMode and setBackgroundGraphicsVisible

- Status: done
- Priority: P1
- Estimate: M
- Depends on: S09.01
- Spec: FR-SCN-522, FR-AIX-030, FR-AIX-034
- Files: src/PowerSharp/Agent/Operations/Rendering/SetBlackWhiteModeOperation.cs, src/PowerSharp/Agent/Operations/Rendering/SetBackgroundGraphicsVisibleOperation.cs
- Done when: Both operations have JSON schemas, validators and appliers in the shared operations engine; `setBlackWhiteMode` takes shape refs and one of the 11 mode names (`color`, `automatic`, `gray`, `lightGray`, `inverseGray`, `grayWhite`, `blackGray`, `blackWhite`, `black`, `white`, `hidden`) or null to clear, rejecting unknown modes with `PSA3805` and non-shape targets with `PSA3804`; `setBackgroundGraphicsVisible` sets `showMasterSp` on a slide or layout ref and rejects other kinds with `PSA3804`; both support dry run and atomic rollback and report changed refs.
- Tests: tests/PowerSharp.Tests/Agents/Operations/RenderingOperationsTests.cs (valid apply, each error, dry run and rollback for both operations, per TR-AIX-002).

#### T24.21.03 — Scene lint context and the chapter 38 metrics feed

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SCN-524, FR-AIX-051
- Files: src/PowerSharp.Rendering/Agent/Lint/Scene/SceneLintContext.cs, src/PowerSharp.Rendering/Agent/Lint/LayoutMeasurement.cs
- Done when: `SceneLintContext` builds one render session per lint run and exposes per-slide `SceneMetrics` (text overflow, visual bounds, off-page fraction, opacity, minimum font size) plus each picture's destination size and source pixel size, cached per slide version; the chapter 38 layout measurement service used by PSL3820–PSL3827 reads its values from this context, so those rules never lay out text or compute bounds themselves.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/SceneLintContextTests.cs (PSL3820 and PSL3821 fixtures report values equal to `SceneMetrics`; scenes are built once per slide per run; an edit invalidates only the edited slide).

#### T24.21.04 — Lint rules PSL2401–PSL2404

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T24.21.03
- Spec: FR-SCN-523, FR-AIX-052
- Files: src/PowerSharp.Rendering/Agent/Lint/Scene/OccludedElementRule.cs, src/PowerSharp.Rendering/Agent/Lint/Scene/EmptySlideRule.cs, src/PowerSharp.Rendering/Agent/Lint/Scene/BrokenSlideLinkRule.cs, src/PowerSharp.Rendering/Agent/Lint/Scene/NotesOverflowRule.cs
- Done when: PSL2401 (an element at least 90% covered by opaque elements above it; suggests `setZOrder` to the front), PSL2402 (a visible slide that draws nothing but its background and master graphics), PSL2403 (a hyperlink to a missing or hidden slide; suggests `setSlideHidden` false on the target or `setHyperlink` null) and PSL2404 (notes text overflowing the notes-master body placeholder, measured with the chapter 12 layout of the notes body; suggests `setAutofit` normal on the notes body) run from the scene lint context with thresholds in `LintOptions`, and applying each suggested operation clears or reduces its finding.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/SceneLintRulesTests.cs (a positive and a negative fixture per rule; applying the suggested operations clears the findings; changed thresholds change the outcome).

#### T24.21.05 — Lint rules PSL2405 and PSL2407

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T24.21.03, S03.08
- Spec: FR-SCN-523
- Files: src/PowerSharp.Rendering/Agent/Lint/Scene/HueOnlyDistinctionRule.cs, src/PowerSharp.Rendering/Agent/Lint/Scene/RenderComplexityRule.cs
- Done when: PSL2405 reports overlapping or adjacent fills whose grayscale difference (L = 0.299 R + 0.587 G + 0.114 B) is below 3% while their hue difference is above 30° (WCAG 1.4.1); PSL2407 reports slides with more than 50,000 display-list commands or a raster-island area above 25% of the slide for the PDF capability set, estimated with the chapter 03 fallback planner; thresholds are configurable through `LintOptions`.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/ColorAndComplexityLintTests.cs (adjacent red and green fills of equal luminance flagged, red and dark blue not; a 60,000-command slide and a slide with a large soft-edged picture flagged; changed thresholds respected).

#### T24.21.06 — Lint rule PSL2406 for black-and-white output

- Status: done
- Milestone: M3
- Priority: P1
- Estimate: S
- Depends on: T24.21.03, T24.21.02, T24.13.03
- Spec: FR-SCN-526
- Files: src/PowerSharp.Rendering/Agent/Lint/Scene/InvisibleInBlackWhiteRule.cs
- Done when: PSL2406 reports elements visible in colour output but invisible in black-and-white output (`bwMode` hidden, or mapped to white over a background that maps to white) using the §6.15 mapping of T24.13.03, and suggests `setBlackWhiteMode` `automatic`, which clears the finding.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/BlackWhiteLintTests.cs (a `hidden` shape and a white-mapped shape on a white background flagged; an `automatic` black-outlined shape not flagged; applying the suggested operation clears the finding).

#### T24.21.07 — Vision overlay integration

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SCN-525, FR-AIX-060
- Files: src/PowerSharp.Rendering/Agent/Vision/MarkOverlay.cs, tests/PowerSharp.Rendering.Tests/Agent/Vision/VisionOverlayContractTests.cs
- Done when: The chapter 38 vision render draws its set-of-marks badges and outlines only through `ISceneOverlay`, never by changing page content, and every `MarkMap` entry's bounds derive from the `SceneMetrics` visual bounds converted to pixels with the render scale; deviations found in the existing mark overlay are fixed in `MarkOverlay`.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/VisionOverlayContractTests.cs (mark bounds equal the metrics bounds times the scale; page content commands are identical with and without marks; the marks sit inside the final overlay layer).

### S24.22 — Cross-session render cache (Enhancement)

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S24.08
- Spec: FR-SCN-263, FR-SCN-261
- Story: As a batch-server operator, I want display lists cached across sessions and presentations by content hash in storage I provide, so that unchanged pages and masters are not rebuilt.
- Acceptance criteria:
  1. Equal content in different presentations produces equal cache keys, and any change to content, fonts, options or the scene format version changes them.
  2. The library performs no cache I/O of its own; persistent storage is supplied by the caller.
  3. Pages served from the cache serialize identically to freshly built pages.

#### T24.22.01 — IRenderCache contract and keys

- Status: done
- Estimate: M
- Depends on: S03.10
- Spec: FR-SCN-263, FR-SCN-261
- Files: src/PowerSharp.Rendering/Caching/IRenderCacheStore.cs, src/PowerSharp.Rendering/Scene/Caching/PersistentCacheKey.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs
- Done when: `IRenderCache` (`TryGet(key, out bytes)` and `Put(key, bytes)`) is exposed as `RenderOptions.Cache`; keys combine the content hash of the effective page source (or of a master or layout subtree), the effective colour map, page size, colour mode, structure mode, output-changing options, font face identities and a scene format version, so equal content in different presentations hits; entries are `PSDL` binary display lists (chapter 03 §8) followed by the serialized metrics, decoded on a hit.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Caching/RenderCacheKeyTests.cs (the same slide in two files gives the same key; a substituted font changes it; a format-version bump invalidates it; a round trip through `PSDL` equals the original page).

#### T24.22.02 — In-memory cache and caller-provided storage

- Status: done
- Estimate: S
- Depends on: T24.22.01
- Spec: FR-SCN-263, FR-SCN-513
- Files: src/PowerSharp.Rendering/Scene/Caching/MemoryRenderCache.cs, src/PowerSharp.Rendering/Scene/Caching/RenderCacheStage.cs, samples/Rendering/FileRenderCache/Program.cs
- Done when: The session consults the cache before building a page or a shared sub-list and stores results after building; the library ships only an in-memory, thread-safe LRU cache bounded by a byte budget and performs no file or network I/O for caching; a sample shows a caller-implemented file-system cache.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Caching/MemoryRenderCacheTests.cs (a hit after the first build; eviction under the budget; concurrent access); tests/PowerSharp.Samples.Tests/FileRenderCacheSampleTests.cs (runs the sample in a temporary directory).

#### T24.22.03 — Cache invalidation and equivalence

- Status: done
- Estimate: S
- Depends on: T24.22.02
- Spec: FR-SCN-263, FR-SCN-264
- Files: tests/PowerSharp.Rendering.Tests/Scene/Caching/RenderCacheInvalidationTests.cs, benchmarks/PowerSharp.Benchmarks/Scene/RenderCacheBenchmarks.cs
- Done when: Editing one slide of a 20-slide deck rebuilds only that page; editing the master rebuilds every page that uses it; changing fonts or output options invalidates all entries; pages served from the cache serialize identically to freshly built ones; a benchmark records the speed-up for an unchanged 100-slide deck.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Caching/RenderCacheInvalidationTests.cs (cache counters and debug-text equality); the benchmark in the nightly performance suite.

### S24.23 — Sketch line styles

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S24.02
- Spec: FR-SCN-107
- Story: As a designer, I want PowerPoint's curved, freehand and scribble sketch styles rendered deterministically, so that hand-drawn looks survive export and re-render identically.
- Acceptance criteria:
  1. The same shape ID always produces the same perturbed outline on every RID.
  2. The three styles displace outlines with the amplitudes of §6.5.6, and scribble draws the outline twice.
  3. Visual tests against PowerPoint pass the recorded tolerance.

#### T24.23.01 — Deterministic noise and outline resampling

- Status: done
- Estimate: S
- Depends on: T24.02.06
- Spec: FR-SCN-107
- Files: src/PowerSharp.Rendering/Scene/Strokes/Sketch/SketchNoise.cs, src/PowerSharp.Rendering/Scene/Strokes/Sketch/OutlineResampler.cs
- Done when: A xorshift32 generator seeded with the shape ID drives a smooth noise function; outlines are flattened at 0.25 pt and resampled every 4 pt with per-sample normals; the sequence for a given seed is identical on every RID.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/SketchNoiseTests.cs (the first 16 values for seed 42 equal a committed golden list; a 100 pt line resamples to 26 points; the normals of a circle point outward).

#### T24.23.02 — Curved, freehand and scribble styles

- Status: done
- Estimate: M
- Depends on: T24.23.01, T24.02.08
- Spec: FR-SCN-107
- Files: src/PowerSharp.Rendering/Scene/Strokes/Sketch/SketchStrokeEmitter.cs
- Done when: Sketched lines displace each sample along its normal by noise of amplitude 0.5 W + 0.5 pt (`curved`) or 1.5 W + 1 pt (`freehand`), and `scribble` draws the outline twice with independent noise; the perturbed path is stroked with the line's style and paint, and arrowheads attach to the perturbed ends; the style comes from the chapter 10 line sketch property.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/SketchStrokeTests.cs (the maximum displacement stays within the amplitude; scribble strokes one path with two figures, so that a translucent line does not darken where the passes cross; a display-list snapshot per style on a rectangle).

#### T24.23.03 — Sketch visual tests

- Status: review (the deck and test are there; the reference pictures of PowerPoint are missing, and D-178 is open)
- Estimate: S
- Depends on: T24.23.02, S36.04
- Spec: FR-SCN-107
- Files: corpus/visual/scene/sketch-lines.pptx, tests/PowerSharp.Rendering.Tests/Visual/Scene/SketchLineVisualTests.cs
- Done when: A team-made deck with the three styles on rectangles, ellipses and freeform lines at three widths is compared with PowerPoint renders; because the noise differs from PowerPoint's, the test requires SSIM ≥ 0.85 after a 4 px Gaussian blur and stroke coverage per shape within 15% of the reference, with both thresholds recorded in the test.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/SketchLineVisualTests.cs in the nightly visual job.

### S24.24 — Effect DAG approximation

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S24.04
- Spec: FR-SCN-183
- Story: As a rendering developer, I want `a:effectDag` content turned into effect stacks where possible and approximated otherwise, so that decks using effect graphs still render close to PowerPoint.
- Acceptance criteria:
  1. A DAG equivalent to an effect list produces the same stack as that `a:effectLst`.
  2. Chains and supported trees are linearized, and other graphs use their first supported effects and report `PS2404`.
  3. Visual fixtures reach SSIM ≥ 0.95 per shape for linearizable DAGs.

#### T24.24.01 — Effect DAG graph

- Status: done
- Estimate: S
- Depends on: T24.04.01
- Spec: FR-SCN-183
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectDag/EffectDagGraph.cs
- Done when: The chapter 10 `a:effectDag` model (`a:cont` containers of type `sib` or `tree`, effect nodes, `a:effect` references, `a:blend` and alpha nodes) becomes a graph of nodes, inputs and a root, with reference cycles and unsupported node kinds detected.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectDagGraphTests.cs (a chain, a sibling container, a tree with two branches, and a detected reference cycle).

#### T24.24.02 — Linearization of chains and trees

- Status: done
- Estimate: M
- Depends on: T24.24.01
- Spec: FR-SCN-183
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectDag/EffectDagLinearizer.cs
- Done when: Graphs that are chains, or `sib` containers whose children are independent effects of the chapter 03 §4.5 set applied to the same source, become one effect stack in the chapter 03 composition order; other graphs are approximated by their first supported effects in document order, reporting `PS2404` once per element; a DAG equivalent to an effect list gives exactly the stack of that `a:effectLst`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectDagLinearizerTests.cs (a list-equivalent DAG equals the `a:effectLst` stack; a blend node gives a partial stack and `PS2404`; nested containers).

#### T24.24.03 — Effect DAG visual tests

- Status: review (the decks and tests are there; the reference pictures of PowerPoint are missing)
- Estimate: S
- Depends on: T24.24.02, S36.04
- Spec: FR-SCN-183, TR-SCN-009
- Files: corpus/visual/scene/effect-dag.pptx, tests/PowerSharp.Rendering.Tests/Visual/Scene/EffectDagVisualTests.cs
- Done when: A team-made deck with chain, tree and unsupported DAGs reaches SSIM ≥ 0.95 per shape for the linearizable cases and reports `PS2404` for the others.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/EffectDagVisualTests.cs in the nightly visual job.

### S24.25 — Display-list snapshot tests

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T24.01.03, S36.01
- Spec: TR-SCN-001, TR-SCN-003..007, TR-SCN-010..011, TR-SCN-015..017
- Story: As a maintainer, I want systematic display-list snapshot suites for every functional group of chapter 24, so that any change to scene output shows up as a reviewable diff.
- Acceptance criteria:
  1. Every functional group of chapter 24 §4 has a snapshot suite on small synthetic decks.
  2. Snapshots change only in update mode, and a mismatch prints a diff.
  3. The determinism suite compares sequential, parallel, cached and uncached builds and the committed snapshots on every Tier 1 RID.

#### T24.25.01 — Scene snapshot conventions and suite runner

- Status: done
- Estimate: S
- Depends on: T24.01.03, S03.09
- Spec: TR-SCN-001
- Files: tests/PowerSharp.Rendering.Tests/Scene/Testing/SceneSnapshot.cs, tests/PowerSharp.Rendering.Tests/Scene/Testing/SuiteRunner.cs
- Done when: `SceneSnapshot.Assert(page, "group/case")` stores the chapter 03 text form under `tests/PowerSharp.Rendering.Tests/Scene/Snapshots/<group>/<case>.dl.txt` with the recorded diagnostic codes appended, using the update and diff behaviour of `DisplayListSnapshot`; `SuiteRunner` runs every fixture of a functional group in the `TestSceneEnvironment`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Testing/SceneSnapshotTests.cs (a match; a mismatch with a diff; a missing snapshot writes a `.received` file; diagnostics listed in order).

#### T24.25.02 — Synthetic fixture deck factory

- Status: done
- Estimate: M
- Depends on: T24.25.01
- Spec: TR-SCN-001, TR-SCN-003
- Files: tests/PowerSharp.Rendering.Tests/Scene/Testing/SceneDeckFactory.cs, tests/PowerSharp.Rendering.Tests/Scene/Testing/FixtureCatalog.cs
- Done when: `SceneDeckFactory` builds small decks through the typed model API without files: masters and layouts with every `showMasterSp` combination, empty and filled placeholders, hidden shapes and groups, nested groups with child extents, missing layout and master references, and rotated and flipped shapes; `FixtureCatalog` enumerates fixtures by functional group and is extended by the suite tasks of this story.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Testing/SceneDeckFactoryTests.cs (each fixture builds its pages with only the expected diagnostics; two builds of a fixture serialize identically).

#### T24.25.03 — Composition and transform suites

- Status: done
- Estimate: M
- Depends on: T24.25.02, T24.01.05, T24.01.07, T24.01.08, T24.02.01
- Spec: TR-SCN-003, TR-SCN-004
- Files: tests/PowerSharp.Rendering.Tests/Scene/Suites/CompositionSuite.cs, tests/PowerSharp.Rendering.Tests/Scene/Suites/TransformSuite.cs
- Done when: Snapshots cover every `showMasterSp` combination, empty placeholders with and without `RenderEmptyPlaceholders`, hidden shapes and groups, missing layouts and masters, rotation, both flips and nested groups with child extents, with analytic corner assertions next to the transform snapshots.
- Tests: the two suites, run on every pull request.

#### T24.25.04 — Fill and line suites

- Status: done
- Estimate: M
- Depends on: T24.25.02, T24.02.05, T24.02.07, T24.02.08, T24.05.03
- Spec: TR-SCN-005, TR-SCN-006
- Files: tests/PowerSharp.Rendering.Tests/Scene/Suites/FillSuite.cs, tests/PowerSharp.Rendering.Tests/Scene/Suites/LineSuite.cs, tests/PowerSharp.Rendering.Tests/Scene/Testing/FillLineFixtures.cs
- Done when: Snapshots cover gradient angles with and without `scaled`, `rotWithShape`, all path gradients, patterns, picture fills and group fills, every preset dash, custom dashes, every compound line type, inset alignment and every arrowhead type and size.
- Tests: the two suites, run on every pull request.

#### T24.25.05 — Text suite

- Status: done
- Estimate: M
- Depends on: T24.25.02, T24.03.04, T24.03.05, T24.03.06, T24.16.05
- Spec: TR-SCN-007, TR-SCN-001
- Files: tests/PowerSharp.Rendering.Tests/Scene/Suites/TextSuite.cs, tests/PowerSharp.Rendering.Tests/Scene/Testing/TextFixtures.cs
- Done when: Snapshots cover every decoration, highlights, character, picture and numbered bullets, every vertical mode, columns, the three overflow behaviours (`clip`, `ellipsis`, `overflow`), fields with the fixed `TimeProvider` and every element-marker level on Latin, bidi and CJK text.
- Tests: the suite, run on every pull request.

#### T24.25.06 — Picture and frame-hook suites

- Status: done
- Estimate: M
- Depends on: T24.25.02, T24.05.04, T24.05.05, T24.05.06, T24.07.03, T24.07.04
- Spec: TR-SCN-010, TR-SCN-011
- Files: tests/PowerSharp.Rendering.Tests/Scene/Suites/PictureSuite.cs, tests/PowerSharp.Rendering.Tests/Scene/Suites/FrameHookSuite.cs
- Done when: Snapshots cover crops, negative crops, fill rectangles, tiling, flips, SVG preference and missing images; the hook suite uses fake contributors for tables, charts and SmartArt plus OLE and media frames, every step of the fallback chain and contributor exceptions, while the ink, 3D-model and math hooks are covered by the tests of T24.07.05, T24.07.07 and T24.07.08.
- Tests: the two suites, run on every pull request.

#### T24.25.07 — Link suite

- Status: done
- Milestone: M3
- Estimate: S
- Depends on: T24.25.02, T24.15.02
- Spec: TR-SCN-015
- Files: tests/PowerSharp.Rendering.Tests/Scene/Suites/LinkSuite.cs
- Done when: Every row of §6.16, including excluded and missing targets and every dropped action, has a snapshot together with its diagnostics.
- Tests: the suite, run on every pull request.

#### T24.25.08 — Metrics and determinism suites

- Status: done
- Estimate: M
- Depends on: T24.25.03, T24.16.04, T24.19.01, T24.08.04
- Spec: TR-SCN-016, TR-SCN-017
- Files: tests/PowerSharp.Rendering.Tests/Scene/Suites/MetricsSuite.cs, tests/PowerSharp.Rendering.Tests/Scene/Suites/DeterminismSuite.cs
- Done when: Metrics goldens check the geometry bounds, visual bounds and overflow values that the chapter 38 lint fixtures use; for every fixture deck the serialized display lists are identical when built sequentially, with 2, 4 and 8 threads, cached and uncached, and in forward and reverse page order, and the committed snapshots match on every Tier 1 RID.
- Tests: the two suites on every Tier 1 CI leg.

### S24.26 — Visual regression

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S36.04, T24.20.03, T24.20.04
- Spec: TR-SCN-002, TR-SCN-008..009, TR-SCN-012..014
- Story: As the project owner, I want scene output compared with PowerPoint renders on a licensed corpus and on feature fixtures, so that visual fidelity is measured and protected release by release.
- Acceptance criteria:
  1. The corpus reaches a median SSIM ≥ 0.95 and a 5th percentile ≥ 0.90 at M2, with the M7 targets recorded.
  2. Warp, effect and preset-shadow fixtures meet their per-shape thresholds.
  3. Notes, handout, comments, black-and-white and tagged-output fixtures pass their golden checks.
  4. The calibration report settles chapter 24 open questions 1–4 with evidence.

#### T24.26.01 — Scene visual corpus and PowerPoint references

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-SCN-002
- Files: corpus/visual/scene/manifest.json, corpus/visual/scene/README.md, tests/PowerSharp.Rendering.Tests/Visual/Scene/SceneCorpusTests.cs
- Done when: The scene corpus selects licensed decks from the chapter 36 corpus covering every functional group of chapter 24 §4 (at least 200 slides), with PowerPoint reference renders captured at 150 DPI on the Windows reference runner through the S36.04 capture workflow and recorded with the PowerPoint build and capture date.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/SceneCorpusTests.cs (manifest validation: every entry has a reference image, a licence and feature tags; every functional group is tagged on at least five slides).

#### T24.26.02 — SSIM thresholds and reporting

- Status: todo
- Estimate: S
- Depends on: T24.26.01
- Spec: TR-SCN-002
- Files: tests/PowerSharp.Rendering.Tests/Visual/Scene/SceneVisualTests.cs, tests/PowerSharp.Rendering.Tests/Visual/Scene/scene-thresholds.json
- Done when: Each corpus slide is rendered through `Slide.RenderToImage` on the managed backend and compared by SSIM; the run fails when the median is below 0.95 or the 5th percentile below 0.90, the M7 targets 0.97 and 0.92 are stored for later, a per-slide report (SSIM, diff image, feature tags) is written as a CI artifact, and per-slide exceptions are accepted only with a linked issue in the thresholds file.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/SceneVisualTests.cs in the nightly visual job.

#### T24.26.03 — Warp, effect and preset-shadow fixtures

- Status: todo
- Priority: P1
- Estimate: M
- Depends on: T24.26.02, T24.03.08, T24.04.02
- Spec: TR-SCN-008, TR-SCN-009
- Files: corpus/visual/scene/warps.pptx, corpus/visual/scene/effects.pptx, tests/PowerSharp.Rendering.Tests/Visual/Scene/FeatureFixtureVisualTests.cs
- Done when: Team-made fixture decks with every warp preset, each effect kind and each preset shadow reach SSIM ≥ 0.90 per warped shape and ≥ 0.95 per effect and preset-shadow shape against PowerPoint references; the 3D-corpus part of TR-SCN-009 is covered by T24.06.08.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/FeatureFixtureVisualTests.cs in the nightly visual job.

#### T24.26.04 — Notes, handout and comments golden images

- Status: todo
- Milestone: M3
- Estimate: M
- Depends on: T24.26.02, T24.09.05, T24.11.03, T24.10.02
- Spec: TR-SCN-012
- Files: corpus/visual/scene/page-layouts.pptx, tests/PowerSharp.Rendering.Tests/Visual/Scene/PageLayoutVisualTests.cs
- Done when: Golden images cover notes pages from the notes master, slide-with-notes in both placements, every handout kind in both orders and comments areas in both placements, compared with PowerPoint print output where PowerPoint has an equivalent (notes pages and handouts) and with reviewed PowerSharp goldens otherwise.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/PageLayoutVisualTests.cs in the nightly visual job.

#### T24.26.05 — Black-and-white and tagged-output fixtures

- Status: todo
- Milestone: M3
- Estimate: M
- Depends on: T24.26.02, T24.13.04, T24.15.06, T24.15.07
- Spec: TR-SCN-013, TR-SCN-014
- Files: corpus/visual/scene/bw-modes.pptx, tests/PowerSharp.Rendering.Tests/Visual/Scene/BlackWhiteVisualTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Structure/StructureGoldenTests.cs, docs/spec/24-scene-construction.md
- Done when: A fixture with every `bwMode` value matches PowerPoint's grayscale and black-and-white print previews with SSIM ≥ 0.95, the §6.15 table being adjusted and chapter 24 open question 5 closed when the evidence requires it; structure-tree dumps of the tagged accessibility fixture decks match golden files, and the same decks are published as inputs to the E27 PDF/UA-2 validation.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/BlackWhiteVisualTests.cs (nightly); tests/PowerSharp.Rendering.Tests/Scene/Structure/StructureGoldenTests.cs (every pull request).

#### T24.26.06 — Calibration study for open questions 1–4

- Status: todo
- Estimate: L
- Depends on: T24.26.02, T24.01.05, T24.02.02, T24.02.07, T24.02.08, T24.03.04
- Spec: TR-SCN-002, TR-SCN-006, TR-SCN-007
- Files: corpus/visual/scene/calibration.pptx, tests/PowerSharp.Rendering.Tests/Visual/Scene/CalibrationStudy.cs, docs/rendering/calibration-report.md, docs/spec/24-scene-construction.md
- Done when: A team-made calibration deck is rendered by PowerPoint and PowerSharp; the study observes empty-placeholder visibility in slide show and export (open question 1) and fits the path fill-mode shade and tint amounts (2), the compound-line ratios and arrowhead factors (3) and the underline, strikethrough and wave parameters (4) to maximize SSIM; the report records the method, evidence and chosen values, and chapter 24 §6.4, §6.5, §6.6.3 and its open questions are updated.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Scene/CalibrationStudy.cs (reports SSIM per parameter set and fails below 0.95 for the chosen values).

### S24.27 — Scene performance

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S24.19
- Spec: NFR-SCN-001..008, TR-SCN-019
- Story: As a server developer, I want scene-construction budgets measured nightly and allocations checked on every pull request, so that rendering stays fast as features are added.
- Acceptance criteria:
  1. Benchmarks cover NFR-SCN-001..007 and feed the nightly performance trend.
  2. The typical slide allocates under 512 KB, and the display lists of the 100-slide deck use under 64 MB.
  3. Four threads build the 100-slide deck at least 3× faster than one thread.
  4. NativeAOT and trimming analysis report zero warnings for scene code.

#### T24.27.01 — Scene benchmark decks

- Status: done
- Estimate: S
- Depends on: T24.25.02, T35.03.02
- Spec: TR-SCN-019, NFR-SCN-001, NFR-SCN-002
- Files: benchmarks/PowerSharp.Benchmarks/Scene/SceneBenchmarkDecks.cs
- Done when: Deterministic generators produce the typical slide (40 shapes, 2 images, 500 glyphs) through the chapter 35 corpus generator, plus the 100-slide benchmark deck (one master, three layouts, mixed content), a 50-slide single-layout deck, a notes-heavy deck and a slide with 100 warped glyphs, each with a committed content hash.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Performance/BenchmarkDeckTests.cs (element counts and content hashes of each deck).

#### T24.27.02 — Slide scene benchmarks

- Status: todo
- Estimate: M
- Depends on: T24.27.01, T24.14.03, T24.03.08, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-SCN-001, NFR-SCN-006, NFR-SCN-007, TR-SCN-019
- Files: benchmarks/PowerSharp.Benchmarks/Scene/SceneBuildBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Scene/ThumbnailBenchmarks.cs
- Done when: `IBenchmark` classes declaring their budget IDs measure the typical slide's scene build (budget 3 ms), `RenderThumbnail(256)` of a typical slide on the managed backend (15 ms) and warping 100 glyphs (5 ms) on the reference runner after warm-up; results feed the nightly trend and an exceeded budget fails the nightly job.
- Tests: the benchmarks in the nightly performance suite; the chapter 35 budget-coverage check lists the three budgets as covered.

#### T24.27.03 — Notes and handout page benchmarks

- Status: todo
- Milestone: M3
- Estimate: S
- Depends on: T24.27.01, T24.09.05, T24.11.04, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-SCN-003
- Files: benchmarks/PowerSharp.Benchmarks/Scene/PageLayoutBenchmarks.cs
- Done when: Nightly benchmarks show a notes page building in under 4 ms and a six-slot handout page with cached slide sub-lists in under 2 ms on the reference runner.
- Tests: the benchmark in the nightly performance suite.

#### T24.27.04 — Allocation and memory checks

- Status: todo
- Estimate: M
- Depends on: T24.27.01, T24.08.02
- Spec: NFR-SCN-001, NFR-SCN-004, NFR-SCN-005
- Files: tests/PowerSharp.Rendering.Tests/Scene/Performance/SceneAllocationTests.cs, benchmarks/PowerSharp.Benchmarks/Scene/SceneMemoryBenchmarks.cs
- Done when: A pull-request test asserts that the third build of the typical slide allocates under 512 KB (`GC.GetAllocatedBytesForCurrentThread`); a nightly benchmark asserts that the retained display lists of the 100-slide deck use under 64 MB after a full collection; the 50-slide single-layout deck builds its shared master and layout content once (cache counters); profiles of the hot paths are summarized in the pull request.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Performance/SceneAllocationTests.cs on every pull request; the memory benchmark nightly.

#### T24.27.05 — Parallel scaling

- Status: todo
- Estimate: M
- Depends on: T24.27.01, T24.19.01, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-SCN-002
- Files: benchmarks/PowerSharp.Benchmarks/Scene/ParallelBuildBenchmarks.cs
- Done when: Building all pages of the 100-slide deck takes under 300 ms with four threads and is at least 3× faster than with one thread on the reference runner; contention hot spots in shared caches found with the chapter 35 trace capture are fixed.
- Tests: the benchmark in the nightly performance suite.

#### T24.27.06 — NativeAOT and trimming gate for scene code

- Status: todo
- Estimate: S
- Depends on: T24.20.02, T02.04.05
- Spec: NFR-SCN-008
- Files: tests/PowerSharp.Smoke.Scenarios/Steps/SceneSteps.cs, src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
- Done when: The AOT smoke app also builds a tagged scene with an overlay, renders a shape image and a thumbnail, and the `PowerSharp.Rendering` build reports zero IL2xxx and IL3xxx warnings for scene code, with contributors composed explicitly (no reflection or dynamic code).
- Tests: the CI `aot-smoke` job on each Tier 1 RID.

### S24.28 — Scene fuzzing

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S36.06, S24.19
- Spec: TR-SCN-018, FR-SCN-511, FR-SCN-048, FR-SCN-510
- Story: As a security engineer, I want scene construction fuzzed with malformed decks, so that hostile input can never crash rendering or exceed its limits.
- Acceptance criteria:
  1. Every deck the PPTX fuzzer produces builds all page kinds without an exception.
  2. Balance, limit and finiteness invariants hold for every built page.
  3. Every crash found becomes a regression seed with a unit test.

#### T24.28.01 — Scene fuzz target

- Status: done
- Estimate: M
- Depends on: T24.19.04
- Spec: TR-SCN-018, FR-SCN-511
- Files: fuzz/PowerSharp.Fuzz/PowerSharp.Fuzz.csproj (compiles the folder in), fuzz/PowerSharp.Fuzz.Scene/SceneBuildFuzzTarget.cs, fuzz/PowerSharp.Fuzz.Scene/seeds/README.md
- Done when: The target loads each input with the PPTX reader under `ResourceLimits.Untrusted` and, when loading succeeds, builds every slide, layout and master page and a shape image per slide with tagging and a test overlay; any exception other than the documented load exceptions fails the run; seeds come from the PPTX fuzz corpus of S36.06 and the scene fixture decks.
- Tests: a 10-minute smoke run per pull request and a 4-hour nightly run in the S36.06 harness.

#### T24.28.02 — Limit and balance invariants

- Status: done
- Estimate: S
- Depends on: T24.28.01
- Spec: TR-SCN-018, FR-SCN-048, FR-SCN-510
- Files: fuzz/PowerSharp.Fuzz.Scene/SceneInvariants.cs, tests/PowerSharp.Rendering.Tests/Scene/Fuzzing/SceneInvariantsTests.cs
- Done when: After each build the target asserts balanced scopes, a command count of at most `MaxSceneCommandsPerPage`, at most `MaxShapesPerSlide` shapes, a group depth of at most `MaxGroupDepth`, zoom nesting of at most `MaxZoomDepth`, finite coordinates and colours, a per-page build time within the configured time budget and a registered code for every diagnostic.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Fuzzing/SceneInvariantsTests.cs (each invariant detects a crafted violating display list).

#### T24.28.03 — Notes and handout pages in the fuzz target

- Status: done
- Milestone: M3
- Estimate: S
- Depends on: T24.28.02, T24.09.05, T24.11.04
- Spec: TR-SCN-018
- Files: fuzz/PowerSharp.Fuzz.Scene/SceneBuildFuzzTarget.cs
- Done when: The target also builds notes pages for both sources and all placements and every handout kind for each input, under the same invariants.
- Tests: the nightly fuzz run covers the new page kinds, and a 10-minute smoke run passes.

#### T24.28.04 — Fuzz triage and regression seeds

- Status: review (seeds, replay and triage are there; the clean run of 24 hours is missing)
- Estimate: S
- Depends on: T24.28.02
- Spec: TR-SCN-018, FR-SCN-511
- Files: fuzz/PowerSharp.Fuzz.Scene/seeds/regressions/README.md, tests/PowerSharp.Rendering.Tests/Scene/Fuzzing/FuzzRegressionTests.cs, docs/testing/fuzz-triage-scene.md
- Done when: Each crash found is minimized, added as a regression seed with a unit test that replays it, and fixed; the triage document records the workflow (minimize, classify, assign model-side bugs to the owning epic), and a 24-hour nightly run is clean.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Fuzzing/FuzzRegressionTests.cs replays every regression seed.

### S24.29 — Docs and samples

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T24.20.03, T24.20.04
- Spec: FR-SCN-490..494, TR-SCN-020
- Story: As an application developer, I want a rendering guide, runnable samples and complete agent catalog entries, so that I can use sessions, page layouts and tagged output without reading the specification.
- Acceptance criteria:
  1. The snippets of the rendering guide compile and run in CI.
  2. Samples for notes pages, handouts, tagged scenes and shape images run headless and produce the expected pages.
  3. PSA2401 and PSL2401–PSL2407 have catalog entries, and the chapter 38 operation and lint test checklist is complete for them.

#### T24.29.01 — Rendering guide

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-SCN-490, FR-SCN-491, FR-SCN-492
- Files: docs/guides/rendering.md
- Done when: The guide explains render sessions, page selection and page layouts (slides, notes pages, handouts, comments areas), render options (fonts, hidden content, colour modes, ink, links, tagging, element markers, 3D-text and line-end switches), shape images, vector shape pages and thumbnails, contributors and the diagnostics PS2401–PS2414, each with a runnable snippet.
- Tests: tests/PowerSharp.Rendering.Tests/Docs/RenderingGuideSnippets.cs compiles and runs the guide's snippets.

#### T24.29.02 — Rendering samples

- Status: done
- Estimate: M
- Depends on: T24.29.01, T24.09.05, T24.11.04, T24.15.06, T24.14.02
- Spec: FR-SCN-492, FR-SCN-403
- Files: samples/Rendering/NotesPages/Program.cs, samples/Rendering/Handouts/Program.cs, samples/Rendering/TaggedScene/Program.cs, samples/Rendering/ShapeImages/Program.cs
- Done when: Four samples render notes pages, a six-slot handout, a tagged scene with its structure dump and shape images of each bounds kind; each runs headless and writes its outputs to a temporary directory.
- Tests: tests/PowerSharp.Samples.Tests/RenderingSamplesTests.cs runs each sample and checks the output files and page counts.

#### T24.29.03 — Agent catalog entries and operation docs

- Status: todo
- Estimate: S
- Depends on: T24.21.02, T24.21.04, T24.21.05, T24.21.06
- Spec: TR-SCN-020, FR-AIX-091
- Files: docs/agents/codes/PSA24xx.md, docs/agents/codes/PSL24xx.md, docs/agents/operations/rendering.md
- Done when: PSA2401 and PSL2401–PSL2407 have catalog entries with remediation paragraphs; `setBlackWhiteMode`, `setBackgroundGraphicsVisible` and the measured `DeckView` fields are documented for agents; the chapter 38 catalog completeness check passes, and the TR-AIX-002 and TR-AIX-004 checklist for these operations and rules links each item to its test file.
- Tests: the chapter 38 catalog completeness check.

#### T24.29.04 — XML documentation review

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SCN-494, IR-ARC-003
- Files: docs/api/reviews/E24-scene-api.md, src/PowerSharp.Rendering/Scene/RenderSession.cs, src/PowerSharp.Rendering/Scene/RenderOptions.cs, src/PowerSharp.Rendering/Scene/SceneMetrics.cs
- Done when: Every public scene type and member documents its units (points), defaults, thread safety and the diagnostics it can report; the review record lists each documentation fix; the Release build of `PowerSharp.Rendering` reports no missing XML comment (CS1591 as an error).
- Tests: the Release build with CS1591 as an error.
