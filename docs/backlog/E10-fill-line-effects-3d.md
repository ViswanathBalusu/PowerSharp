# E10 — Fill, line, effects and 3D

- Status: todo
- Milestones: M1, M2, M4
- Priority: P0
- Spec: [10-fill-line-effects-3d.md](../spec/10-fill-line-effects-3d.md)
- Depends on: E04, E07, E08, E09, E21, E38
- Goal: Every fill, line, effect, image effect and 3D property of DrawingML is modeled, round-trips, resolves through the PowerPoint inheritance chain, and renders through the display list as PowerPoint draws it, with operations, `DeckView` fields and lint for agents.

## Scope

Fill, line, effect, image-effect and 3D records shared by every formatting owner; their PPTX mapping; backgrounds; hidden formatting and Office image-layer preservation; effective formatting resolution with style references; the paint, stroke, arrowhead and effect-stack contribution to scene construction; image-effect processing; 3D approximations; the formatting operations, `DeckView` fields and lint rules; and the Enhancements of chapter 10 (format painter, materialize, recolor presets, quick presets, picture corrections editing, contrast fix suggestions). Color math is E04; theme format schemes and style-matrix lookups are E08; image codecs and picture frames are E14; rasterization is E25; text and table formatting chains are E11 and E13.

E14 and E24 consume this epic, so they are not listed in the epic's `Depends on`; the stories that need them depend on their stories directly (S14.01, S14.02, S24.01–S24.04, S25.05, S25.06).

## Exit criteria

1. Every P0 requirement of chapter 10 sections 4, 5, 7, 8 and 12 is implemented with tests passing on Tier 1 RIDs.
2. Visual thresholds TR-FMT-003 to TR-FMT-008 are met and the measured effect composition order is reflected in chapter 03 §4.5.
3. Image-effect results are bit-identical across Tier 1 RIDs and between SIMD and scalar paths.
4. The formatting round-trip corpus has no semantic diffs and validates against the schemas.
5. Every formatting operation has a published schema and tests; every lint rule has fixtures.

## Stories

### S10.01 — Fill model and PPTX mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.01, S04.03, S21.01, S21.02, S21.03
- Spec: IR-FMT-001..008, FR-FMT-001..004, FR-FMT-020..024, FR-FMT-040, FR-FMT-050..055, FR-FMT-072, FR-FMT-074, SR-FMT-001..003, SR-FMT-010..015, SR-FMT-020..021, SR-FMT-030..038, SR-FMT-040..042, SR-FMT-110, SR-FMT-111, SR-FMT-114
- Story: As a document-generation developer, I want every DrawingML fill and slide background modeled and round-tripped, so that generated and edited decks keep their colors, gradients, patterns and pictures.
- Acceptance criteria:
  1. Every fill form and background form in the corpus round-trips with no semantic XML diff.
  2. Fill records are immutable, shareable and used unchanged by text, table and chart owners.
  3. Picture fills reference images through blob-backed handles without loading pixels.

#### T10.01.01 — Fill records and shared value types

- Status: done
- Estimate: S
- Depends on: S04.03
- Spec: IR-FMT-001, IR-FMT-005, IR-FMT-006, FR-FMT-001, FR-FMT-002, FR-FMT-003
- Files: src/PowerSharp/Formatting/Fills/Fill.cs, src/PowerSharp/Formatting/Fills/SolidFill.cs, src/PowerSharp/Formatting/TileFlip.cs, src/PowerSharp/Formatting/RectAlignment.cs, src/PowerSharp/PublicAPI.Unshipped.txt
- Done when: `Fill` and its `NoFill`, `GroupFill` and `SolidFill` records exist with value equality and static helpers; `RelativeRect`, `TileFlip` and `RectAlignment` exist; colors are `ColorSpec` values; one set of fill records serves every owner kind of FR-FMT-003; public API is baselined.
- Tests: tests/PowerSharp.Tests/Formatting/FillRecordTests.cs covers equality, sharing and helpers.

#### T10.01.02 — Gradient model and direction presets

- Status: done
- Estimate: S
- Depends on: T10.01.01
- Spec: FR-FMT-020, FR-FMT-021, FR-FMT-022, FR-FMT-023, FR-FMT-024
- Files: src/PowerSharp/Formatting/Fills/GradientFill.cs, src/PowerSharp/Formatting/Fills/GradientShading.cs, src/PowerSharp/Formatting/Fills/GradientFocus.cs
- Done when: `GradientFill`, `GradientStop`, `LinearShading` and `PathShading` exist with nullable `rotWithShape` and `scaled`; `GradientFocus` returns the focus and tile rectangles PowerPoint writes for the centre and four corner presets.
- Tests: tests/PowerSharp.Tests/Formatting/GradientModelTests.cs checks preset rectangles against PowerPoint-authored fixtures.

#### T10.01.03 — Pattern model and token table

- Status: done
- Estimate: XS
- Depends on: T10.01.01
- Spec: FR-FMT-040, IR-FMT-004
- Files: src/PowerSharp/Formatting/Fills/PatternFill.cs, src/PowerSharp/Formatting/Fills/PresetPattern.cs
- Done when: `PatternFill` holds a nullable preset, optional colors and the raw token; the 54-token table maps both ways with `Unknown`.
- Tests: tests/PowerSharp.Tests/Formatting/PatternTokenTests.cs round-trips every token.

#### T10.01.04 — Picture fill, Blip and image handles

- Status: done
- Estimate: M
- Depends on: T10.01.01, T01.07.01
- Spec: FR-FMT-050, FR-FMT-051, FR-FMT-052, FR-FMT-053, FR-FMT-054, FR-FMT-055, IR-FMT-008
- Files: src/PowerSharp/Formatting/Fills/PictureFill.cs, src/PowerSharp/Formatting/Fills/Blip.cs, src/PowerSharp/Formatting/Fills/PictureFillMode.cs, src/PowerSharp/Pictures/ImageReference.cs
- Done when: `PictureFill`, `Blip`, `StretchMode` and `TileMode` exist; `ImageReference` is a blob-backed handle (BlobId, content type, part name) that chapter 14's image collection builds on; `Blip` carries effects, SVG image, image layer and `useLocalDpi`; `WithCrop` sets the source rectangle.
- Tests: tests/PowerSharp.Tests/Formatting/PictureFillModelTests.cs covers construction, cropping helpers and that no pixel data is read.

#### T10.01.05 — Fill reader

- Status: done
- Estimate: M
- Depends on: T10.01.02, T10.01.03, T10.01.04, S21.01
- Spec: SR-FMT-001, SR-FMT-002, SR-FMT-003, SR-FMT-010, SR-FMT-011, SR-FMT-012, SR-FMT-013, SR-FMT-014, SR-FMT-020, SR-FMT-021, SR-FMT-030, SR-FMT-031, SR-FMT-033, SR-FMT-034, SR-FMT-035, SR-FMT-036, SR-FMT-037
- Files: src/PowerSharp/Formats/Pptx/DrawingML/FillReader.cs, src/PowerSharp/Formats/Pptx/DrawingML/BlipReader.cs
- Done when: Every `EG_FillProperties` choice and attribute maps to the model in any container; blip relationships resolve to image handles; SVG, image-layer and local-DPI extensions map, and other extensions are preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/FillReaderTests.cs covers every element, attribute and default of sections 5.1–5.4 with fixtures.

#### T10.01.06 — Fill writer

- Status: done
- Estimate: M
- Depends on: T10.01.05, S21.02
- Spec: SR-FMT-001, SR-FMT-003, SR-FMT-015, SR-FMT-038, SR-FMT-114
- Files: src/PowerSharp/Formats/Pptx/DrawingML/FillWriter.cs, src/PowerSharp/Formats/Pptx/DrawingML/BlipWriter.cs
- Done when: Fills are written in schema order with defaults omitted unless read; new images use `r:embed` and linked-only images keep `r:link`; relationships are created and remapped through the PPTX writer framework.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/FillWriterTests.cs compares output XML and runs read-write-read identity on the reader fixtures.

#### T10.01.07 — Formatting owners and hidden formatting

- Status: done
- Estimate: S
- Depends on: T10.01.05, T09.01.07
- Spec: IR-FMT-003, FR-FMT-004, SR-FMT-110, SR-FMT-111
- Files: src/PowerSharp/Formatting/ShapeFormat.cs, src/PowerSharp/Formatting/GroupFormat.cs, src/PowerSharp/Formatting/HiddenFormatting.cs, src/PowerSharp/Shapes/AutoShape.Format.cs, src/PowerSharp/Shapes/Connector.Format.cs, src/PowerSharp/Shapes/GroupShape.Format.cs
- Done when: `ShapeFormat` is attached to auto shapes and connectors (and exposed for picture frames to E14), `GroupFormat` to groups; `a14:hidden*` extensions are preserved read-only; unknown `spPr` extensions are preserved in order.
- Tests: tests/PowerSharp.Tests/Formatting/ShapeFormatOwnerTests.cs and HiddenFormattingTests.cs.

#### T10.01.08 — Background model and mapping

- Status: done
- Estimate: S
- Depends on: T10.01.06, S07.01
- Spec: FR-FMT-072, FR-FMT-074, SR-FMT-040, SR-FMT-041, SR-FMT-042
- Files: src/PowerSharp/Formatting/SlideBackground.cs, src/PowerSharp/Formats/Pptx/PresentationML/BackgroundReader.cs, src/PowerSharp/Formats/Pptx/PresentationML/BackgroundWriter.cs
- Done when: Every slide-like part owns a `SlideBackground`; `p:bgPr` and `p:bgRef` map with mutual exclusion; `bwMode` round-trips; the writer emits `<a:effectLst/>` in `p:bgPr` when no effects are declared.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PresentationML/BackgroundMappingTests.cs.

### S10.02 — Line model and PPTX mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.01
- Spec: FR-FMT-090..099, FR-FMT-102, SR-FMT-050..056, SR-FMT-112
- Story: As a developer, I want every line property modeled and round-tripped, including Microsoft 365 sketched lines, so that outlines and connectors look the same after editing.
- Acceptance criteria:
  1. Every line form in the corpus round-trips with no semantic diff.
  2. Effective defaults and visibility follow chapter 10 §6.2.

#### T10.02.01 — LineProperties and enumerations

- Status: done
- Estimate: S
- Depends on: T10.01.01
- Spec: FR-FMT-090, FR-FMT-091, FR-FMT-092, FR-FMT-095, FR-FMT-096
- Files: src/PowerSharp/Formatting/Lines/LineProperties.cs, src/PowerSharp/Formatting/Lines/LineEnums.cs, src/PowerSharp/Formatting/Lines/LineJoin.cs, src/PowerSharp/Formatting/Lines/LineEnd.cs
- Done when: The record and enumerations exist with nullable members, width range checks and rejection of picture and group line fills.
- Tests: tests/PowerSharp.Tests/Formatting/Lines/LinePropertiesTests.cs.

#### T10.02.02 — Dash model and preset table

- Status: done
- Estimate: S
- Depends on: T10.02.01
- Spec: FR-FMT-093, FR-FMT-094
- Files: src/PowerSharp/Formatting/Lines/LineDash.cs, src/PowerSharp/Formatting/Lines/PresetDashTable.cs
- Done when: `PresetDash` and `CustomDash` exist; the 11 presets expose the dash arrays of chapter 10 §6.10; custom dashes reject empty lists and non-positive values.
- Tests: tests/PowerSharp.Tests/Formatting/Lines/DashTableTests.cs checks every preset array against its ECMA bit-pattern description.

#### T10.02.03 — Line reader

- Status: done
- Estimate: S
- Depends on: T10.02.02, T10.01.05
- Spec: SR-FMT-050, SR-FMT-051, SR-FMT-052, SR-FMT-053, SR-FMT-054
- Files: src/PowerSharp/Formats/Pptx/DrawingML/LineReader.cs
- Done when: All `a:ln` attributes and children map in every container (shape, cell border, text outline, theme line style, chart).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/LineReaderTests.cs covers each attribute, dash, join and end form.

#### T10.02.04 — Line writer

- Status: done
- Estimate: S
- Depends on: T10.02.03
- Spec: SR-FMT-050, SR-FMT-056
- Files: src/PowerSharp/Formats/Pptx/DrawingML/LineWriter.cs
- Done when: Lines are written in schema order with defaults omitted unless read.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/LineWriterTests.cs with read-write-read identity.

#### T10.02.05 — Sketched line styles

- Status: done
- Estimate: S
- Depends on: T10.02.03
- Spec: FR-FMT-097, SR-FMT-055
- Files: src/PowerSharp/Formatting/Lines/LineSketch.cs, src/PowerSharp/Formats/Pptx/DrawingML/LineSketchMapping.cs
- Done when: `ask:lineSketchStyleProps` maps type and seed, preserves its geometry child verbatim, and new sketch styles are written in the Office form.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/LineSketchTests.cs round-trips each sketch type from Microsoft 365 fixtures.

#### T10.02.06 — Line defaults and visibility

- Status: done
- Estimate: XS
- Depends on: T10.02.01
- Spec: FR-FMT-098, FR-FMT-099, SR-FMT-112
- Files: src/PowerSharp/Formatting/Lines/LineDefaults.cs
- Done when: Built-in defaults of FR-FMT-098 are defined in one place and a line is visible only when its resolved fill is not no-fill.
- Tests: tests/PowerSharp.Tests/Formatting/Lines/LineDefaultsTests.cs.

#### T10.02.07 — Semantic line comparison

- Status: done
- Estimate: XS
- Depends on: T10.02.06
- Spec: FR-FMT-102
- Files: src/PowerSharp/Formatting/Lines/LineEquivalence.cs
- Done when: `IsEquivalentTo` compares effective appearance after defaults (a declared default equals an omitted one).
- Tests: tests/PowerSharp.Tests/Formatting/Lines/LineEquivalenceTests.cs.

### S10.03 — Effects model and PPTX mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.01
- Spec: FR-FMT-120..129, FR-FMT-150, FR-FMT-054, SR-FMT-060..070, SR-FMT-080..089, SR-FMT-113, SR-FMT-032
- Story: As a developer, I want every shape effect, preset shadow, effect DAG and image effect modeled and round-tripped, so that styled content keeps its look and nothing unknown is lost.
- Acceptance criteria:
  1. Every effect form in the corpus round-trips with no semantic diff; effect lists are always written in schema order.
  2. Effect DAGs and Office image layers survive edits of unrelated properties byte-identically.

#### T10.03.01 — Shape effect records

- Status: done
- Estimate: S
- Depends on: T10.01.01
- Spec: FR-FMT-120, FR-FMT-121, FR-FMT-122, FR-FMT-123, FR-FMT-124, FR-FMT-125, FR-FMT-126, FR-FMT-127, FR-FMT-128
- Files: src/PowerSharp/Formatting/Effects/EffectList.cs, src/PowerSharp/Formatting/Effects/Shadows.cs, src/PowerSharp/Formatting/Effects/Glow.cs, src/PowerSharp/Formatting/Effects/Reflection.cs, src/PowerSharp/Formatting/Effects/SoftEdge.cs, src/PowerSharp/Formatting/Effects/Blur.cs, src/PowerSharp/Formatting/Effects/FillOverlay.cs
- Done when: The eight records exist with schema defaults, `EffectList.Empty` differs from `null`, and `PresetShadowKind` maps `shdw1`–`shdw20`.
- Tests: tests/PowerSharp.Tests/Formatting/Effects/EffectRecordTests.cs checks defaults against SR-FMT-062..069.

#### T10.03.02 — Effect list reader and writer

- Status: done
- Estimate: M
- Depends on: T10.03.01, T10.01.05
- Spec: SR-FMT-060, SR-FMT-061, SR-FMT-062, SR-FMT-063, SR-FMT-064, SR-FMT-065, SR-FMT-066, SR-FMT-067, SR-FMT-068, SR-FMT-069, SR-FMT-113
- Files: src/PowerSharp/Formats/Pptx/DrawingML/EffectListReader.cs, src/PowerSharp/Formats/Pptx/DrawingML/EffectListWriter.cs
- Done when: Effects are read in any order and written in schema order; empty lists write as `<a:effectLst/>`; every attribute and default maps.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/EffectListMappingTests.cs, including an out-of-order input.

#### T10.03.03 — Effect DAG model and mapping

- Status: done
- Estimate: M
- Depends on: T10.03.02
- Spec: FR-FMT-129, SR-FMT-070
- Files: src/PowerSharp/Formatting/Effects/EffectDag.cs, src/PowerSharp/Formats/Pptx/DrawingML/EffectDagMapping.cs
- Done when: `a:effectDag` and nested containers map to a read-only tree covering every `EG_Effect` element; unchanged DAGs are written verbatim; editing APIs only replace or remove the DAG.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/EffectDagTests.cs with sibling and tree containers and all DAG-only nodes.

#### T10.03.04 — Image effect records

- Status: done
- Estimate: S
- Depends on: T10.01.04
- Spec: FR-FMT-150
- Files: src/PowerSharp/Formatting/ImageEffects/ImageEffect.cs, src/PowerSharp/Formatting/ImageEffects/AlphaEffects.cs, src/PowerSharp/Formatting/ImageEffects/ColorEffects.cs
- Done when: The 17 image-effect records exist with schema defaults and `Blip.WithEffects`, `WithEffect` and `WithoutEffect` helpers.
- Tests: tests/PowerSharp.Tests/Formatting/ImageEffects/ImageEffectRecordTests.cs.

#### T10.03.05 — Blip effect reader and writer

- Status: done
- Estimate: S
- Depends on: T10.03.04, T10.01.05
- Spec: SR-FMT-080, SR-FMT-081, SR-FMT-082, SR-FMT-083, SR-FMT-084, SR-FMT-085, SR-FMT-086, SR-FMT-087, SR-FMT-088, SR-FMT-089, SR-FMT-032
- Files: src/PowerSharp/Formats/Pptx/DrawingML/BlipEffectMapping.cs
- Done when: All blip effect children map to `Blip.Effects` in document order and are written in model order.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/BlipEffectMappingTests.cs.

#### T10.03.06 — Office image layer preservation

- Status: done
- Estimate: S
- Depends on: T10.03.05
- Spec: FR-FMT-054
- Files: src/PowerSharp/Formatting/ImageEffects/ImageLayerInfo.cs, src/PowerSharp/Formats/Pptx/DrawingML/ImageLayerMapping.cs
- Done when: `a14:imgProps` is preserved verbatim with its original-image part, and its corrections and artistic effects are exposed read-only with parameters.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/ImageLayerTests.cs with Microsoft 365 fixtures for each artistic effect and correction.

#### T10.03.07 — Preset shadow expansion table

- Status: done
- Estimate: M
- Depends on: T10.03.01
- Spec: FR-FMT-123
- Files: src/PowerSharp/Formatting/Effects/PresetShadowTable.data.cs, tools/corpus-decks/GeneratePresetShadowDeck.cs, corpus/visual/formatting/manifest.json
- Done when: Each of the 20 presets has team-authored outer/inner shadow parameters recorded from PowerPoint renders of a team-made deck, with element overrides for distance, direction and color.
- Tests: tests/PowerSharp.Tests/Formatting/Effects/PresetShadowTableTests.cs checks completeness and override rules.

#### T10.03.08 — Effects round-trip tests

- Status: done
- Estimate: S
- Depends on: T10.03.03, T10.03.06, T21.22.03
- Spec: TR-FMT-001
- Files: tests/PowerSharp.Conformance/Formatting/EffectRoundTripTests.cs
- Done when: Every effect, DAG and image-layer fixture round-trips with no semantic diff in the S36.03 harness.
- Tests: The conformance test itself.

### S10.04 — 3D model and PPTX mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.01
- Spec: FR-FMT-180..186, FR-FMT-188, SR-FMT-100..105
- Story: As a developer, I want scene and shape 3D modeled and round-tripped with documented preset definitions, so that 3D-styled content survives editing and can be approximated in renders.
- Acceptance criteria:
  1. Every 3D element in the corpus round-trips with no semantic diff.
  2. All camera, light-rig and material presets have team-authored definitions.

#### T10.04.01 — Scene 3D records

- Status: done
- Estimate: S
- Depends on: T10.01.01
- Spec: FR-FMT-180, FR-FMT-181, FR-FMT-182, FR-FMT-183
- Files: src/PowerSharp/Formatting/ThreeD/Scene3D.cs, src/PowerSharp/Formatting/ThreeD/Camera3D.cs, src/PowerSharp/Formatting/ThreeD/LightRig3D.cs, src/PowerSharp/Formatting/ThreeD/Backdrop3D.cs, src/PowerSharp/Formatting/ThreeD/ThreeDEnums.cs
- Done when: Records and enumerations (62 cameras, 27 rigs, 8 directions) exist with `Unknown` tokens and typed rotations.
- Tests: tests/PowerSharp.Tests/Formatting/ThreeD/SceneRecordTests.cs.

#### T10.04.02 — Shape 3D records

- Status: done
- Estimate: XS
- Depends on: T10.04.01
- Spec: FR-FMT-184
- Files: src/PowerSharp/Formatting/ThreeD/Shape3D.cs, src/PowerSharp/Formatting/ThreeD/Bevel3D.cs
- Done when: `Shape3D` and `Bevel3D` exist with 15 materials and 12 bevel presets.
- Tests: tests/PowerSharp.Tests/Formatting/ThreeD/Shape3DTests.cs.

#### T10.04.03 — 3D reader and writer

- Status: done
- Estimate: M
- Depends on: T10.04.02, T10.01.05, T21.22.03
- Spec: SR-FMT-100, SR-FMT-101, SR-FMT-102, SR-FMT-103, SR-FMT-104, SR-FMT-105
- Files: src/PowerSharp/Formats/Pptx/DrawingML/ThreeDReader.cs, src/PowerSharp/Formats/Pptx/DrawingML/ThreeDWriter.cs
- Done when: `a:scene3d` and `a:sp3d` map in shape, group, body and theme-style containers with all attributes and defaults.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/ThreeDMappingTests.cs.

#### T10.04.04 — Camera preset definitions

- Status: done
- Estimate: M
- Depends on: T10.04.01
- Spec: FR-FMT-185
- Files: src/PowerSharp/Formatting/ThreeD/CameraPresets.data.cs, tools/corpus-decks/GenerateCameraPresetDeck.cs, corpus/visual/formatting/manifest.json
- Done when: All 62 presets have team-authored rotation, projection kind and default field of view derived from renders of a team-made deck.
- Tests: tests/PowerSharp.Tests/Formatting/ThreeD/CameraPresetTests.cs checks completeness and that rotations are normalized.

#### T10.04.05 — Light rig and material definitions

- Status: done
- Estimate: M
- Depends on: T10.04.02
- Spec: FR-FMT-186
- Files: src/PowerSharp/Formatting/ThreeD/LightRigPresets.data.cs, src/PowerSharp/Formatting/ThreeD/MaterialPresets.data.cs
- Done when: All 27 rigs have team-authored light directions and intensities and all 15 materials diffuse, specular and edge responses.
- Tests: tests/PowerSharp.Tests/Formatting/ThreeD/ShadingTableTests.cs.

#### T10.04.06 — 3D round-trip tests

- Status: done
- Estimate: S
- Depends on: T10.04.03
- Spec: TR-FMT-001, TR-FMT-010, FR-FMT-188
- Files: tests/PowerSharp.Conformance/Formatting/ThreeDRoundTripTests.cs
- Done when: Shapes, groups, text bodies and theme styles with 3D round-trip with no semantic diff.
- Tests: The conformance test itself.

### S10.05 — Effective formatting resolution

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.02, S08.03, S08.04, S07.02, S01.06
- Spec: FR-FMT-070, FR-FMT-071, FR-FMT-073, FR-FMT-200..211, NFR-FMT-007, IR-FMT-009
- Story: As an editing developer and AI agent, I want the effective fill, line, effects and 3D of any shape with an explanation of where each value comes from, so that what I read matches PowerPoint.
- Acceptance criteria:
  1. Effective values match PowerPoint for every level of chapter 10 §6.1 on the chain fixtures.
  2. Each value reports its source level, and explanations list the whole chain.

#### T10.05.01 — Resolution levels and source reporting

- Status: done
- Estimate: S
- Depends on: T01.06.01
- Spec: FR-FMT-200, FR-FMT-207, IR-FMT-009
- Files: src/PowerSharp/Formatting/Effective/FormatResolver.cs, src/PowerSharp/Formatting/Effective/FormatSourceLevel.cs
- Done when: One resolver walks the five levels of chapter 10 §6.1 for any owner and returns `EffectiveValue<T>` with the source level; it lives in the `PowerSharp` package with no rendering dependency.
- Tests: tests/PowerSharp.Tests/Formatting/Effective/FormatResolverTests.cs with synthetic owners at each level; the layering test asserts the resolver namespace has no reference to `PowerSharp.Rendering`.

#### T10.05.02 — Fill chain

- Status: done
- Estimate: S
- Depends on: T10.05.01
- Spec: FR-FMT-201
- Files: src/PowerSharp/Formatting/Effective/FillResolution.cs
- Done when: Fill resolves as one unit through declared, layout placeholder, master placeholder, style reference and default.
- Tests: tests/PowerSharp.Tests/Formatting/Effective/FillChainTests.cs.

#### T10.05.03 — Line chain

- Status: done
- Estimate: M
- Depends on: T10.05.01, T10.02.06, T10.26.01
- Spec: FR-FMT-202
- Files: src/PowerSharp/Formatting/Effective/LineResolution.cs, src/PowerSharp/Formatting/Effective/EffectiveLine.cs
- Done when: Each of the ten line sub-properties resolves independently, and visibility follows the resolved fill.
- Tests: tests/PowerSharp.Tests/Formatting/Effective/LineChainTests.cs including the width-only example of chapter 10 §6.2.

#### T10.05.04 — Effects and 3D chains

- Status: done
- Estimate: S
- Depends on: T10.05.01, S10.03, T10.04.03
- Spec: FR-FMT-203, FR-FMT-204
- Files: src/PowerSharp/Formatting/Effective/EffectResolution.cs, src/PowerSharp/Formatting/Effective/ThreeDResolution.cs
- Done when: Effects resolve as one unit with empty lists stopping the chain; scene and shape 3D resolve separately using the effect style's 3D at the style level.
- Tests: tests/PowerSharp.Tests/Formatting/Effective/EffectChainTests.cs.

#### T10.05.05 — Style references and phClr

- Status: done
- Estimate: M
- Depends on: T10.05.02, S08.03, S08.04
- Spec: FR-FMT-205, FR-FMT-206, FR-FMT-210
- Files: src/PowerSharp/Formatting/Effective/StyleReferenceResolution.cs
- Done when: Indexes 0, 1–999 and ≥ 1001 resolve through chapter 08's style matrix with `phClr` replaced by the reference color; out-of-range indexes give no style and `PS1006`; placeholders without `p:style` use the nearest one in their chain.
- Tests: tests/PowerSharp.Tests/Formatting/Effective/StyleReferenceTests.cs.

#### T10.05.06 — Group fill and background resolution

- Status: done
- Estimate: S
- Depends on: T10.05.02, T10.01.08
- Spec: FR-FMT-070, FR-FMT-071, FR-FMT-073, FR-FMT-209
- Files: src/PowerSharp/Formatting/Effective/GroupFillResolution.cs, src/PowerSharp/Formatting/Effective/BackgroundResolution.cs
- Done when: Group fills resolve recursively to the nearest non-group ancestor fill (or none); backgrounds resolve slide, layout, master (notes and handouts through their masters), defaulting to solid `bg1`.
- Tests: tests/PowerSharp.Tests/Formatting/Effective/GroupFillAndBackgroundTests.cs.

#### T10.05.07 — Caching and explanations

- Status: done
- Estimate: S
- Depends on: T10.05.05, T01.06.02, T01.06.03
- Spec: FR-FMT-208, FR-FMT-211, NFR-FMT-007
- Files: src/PowerSharp/Formatting/Effective/FormatCache.cs, src/PowerSharp/Formatting/Effective/FormatExplanation.cs
- Done when: Results are cached with the version stamp, invalidated by mutations, safe under concurrent reads, and `GetEffectiveExplained` lists each level's value.
- Tests: tests/PowerSharp.Tests/Formatting/Effective/FormatCacheTests.cs with an 8-thread reader stress test.

### S10.06 — Formatting editing API

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.05, S14.01
- Spec: IR-FMT-002, IR-FMT-005, FR-FMT-028, FR-FMT-055..057, FR-FMT-076, FR-FMT-077, FR-FMT-220..226, FR-FMT-060
- Story: As a document-generation developer, I want concise helpers to set fills, lines, effects and backgrounds, copy formatting and keep source formatting, so that styling generated decks takes little code.
- Acceptance criteria:
  1. Every setter changes only the declared value and increments the version once.
  2. Format painter and materialize produce identical renders on the target.

#### T10.06.01 — Setters and inheritance reset

- Status: done
- Estimate: S
- Depends on: T10.05.07, T10.26.01
- Spec: IR-FMT-002, FR-FMT-220, FR-FMT-221
- Files: src/PowerSharp/Formatting/ShapeFormat.cs, src/PowerSharp/Formatting/GroupFormat.cs
- Done when: Every declared member setter validates, stores the record, increments the version once, and `null` removes the declared element.
- Tests: tests/PowerSharp.Tests/Formatting/ShapeFormatSetterTests.cs.

#### T10.06.02 — Line update helper

- Status: done
- Estimate: XS
- Depends on: T10.06.01
- Spec: FR-FMT-222
- Files: src/PowerSharp/Formatting/ShapeFormat.Line.cs
- Done when: `UpdateLine` applies a function to the declared line (or an empty one) and stores the result.
- Tests: tests/PowerSharp.Tests/Formatting/UpdateLineTests.cs.

#### T10.06.03 — Construction helpers and theme-aware gradients

- Status: done
- Estimate: S
- Depends on: T10.06.01
- Spec: IR-FMT-005, FR-FMT-028
- Files: src/PowerSharp/Formatting/Fills/FillHelpers.cs, src/PowerSharp/Formatting/Fills/GradientRecipes.data.cs
- Done when: `Fill.Solid`, `Fill.LinearGradient`, `Fill.PathGradient`, `Fill.Pattern`, `Fill.Picture` and `LineProperties.Solid` exist, plus team-authored "light to dark" recipes per theme color.
- Tests: tests/PowerSharp.Tests/Formatting/FillHelperTests.cs.

#### T10.06.04 — Picture fills from images and fitting

- Status: done
- Estimate: M
- Depends on: T10.06.01, S14.01
- Spec: FR-FMT-055, FR-FMT-056, FR-FMT-057, FR-FMT-223, FR-FMT-060
- Files: src/PowerSharp/Formatting/Fills/PictureFill.Fitting.cs, src/PowerSharp/Formatting/Fills/PictureFill.Crop.cs
- Done when: Assigning an image registers it in the image collection with deduplication; `WithCrop`, `ApplyCrop`, `Cover` and `Contain` work with focal points; compression and resampling requests are delegated to chapters 14 and 34.
- Tests: tests/PowerSharp.Tests/Formatting/PictureFillFittingTests.cs covers landscape and portrait images in landscape and portrait boxes with focal points.

#### T10.06.05 — Background setters and helpers

- Status: done
- Estimate: S
- Depends on: T10.06.01, T10.05.06
- Spec: FR-FMT-076, FR-FMT-077
- Files: src/PowerSharp/Formatting/SlideBackground.Editing.cs
- Done when: Slide backgrounds can be set, cleared (restoring inheritance) and set from pictures with cover fitting or from theme background styles by index, without touching layouts or masters.
- Tests: tests/PowerSharp.Tests/Formatting/BackgroundEditingTests.cs.

#### T10.06.06 — Format painter and materialize

- Status: done
- Estimate: M
- Depends on: T10.06.01
- Spec: FR-FMT-224, FR-FMT-225, FR-FMT-226
- Files: src/PowerSharp/Formatting/FormatPainter.cs, src/PowerSharp/Formatting/FormatMaterializer.cs
- Done when: `CopyTo` copies selected declared parts including the style reference; `Materialize` writes effective values as declared values; declared theme colors remain references after theme changes.
- Tests: tests/PowerSharp.Tests/Formatting/FormatPainterTests.cs compares the effective formatting of source and target (display lists are compared by the rendering tests).

### S10.07 — Fill rendering contribution

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S10.05, S09.03, S24.01, S24.02, S03.04
- Spec: FR-FMT-025..027, FR-FMT-041..044, FR-FMT-058, FR-FMT-059, FR-FMT-075, RR-FMT-001..018
- Story: As a rendering developer, I want every fill turned into the display-list paint PowerPoint would draw, so that colors, gradients, patterns and pictures match on every backend.
- Acceptance criteria:
  1. Display-list snapshots exist for every fill kind and option.
  2. Gradient and pattern visual tests meet TR-FMT-003 and TR-FMT-004.

#### T10.07.01 — Solid paints

- Status: done
- Estimate: XS
- Depends on: S08.02
- Spec: RR-FMT-001
- Files: src/PowerSharp.Rendering/Scene/Paints/SolidPaintMapper.cs
- Done when: Solid fills become `SolidPaint` with colors resolved through the theme and color map, alpha included.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/LinearGradientMapperTests.cs (solid fills) and GradientFillEmitterTests.cs (color map).

#### T10.07.02 — Fill box and rotate-with-shape

- Status: done
- Estimate: S
- Depends on: T10.07.01, T09.02.02
- Spec: RR-FMT-002, RR-FMT-009
- Files: src/PowerSharp.Rendering/Scene/Paints/FillRotation.cs
- Done when: Fill boxes follow chapter 10 §6.3 for shapes, group-fill children and backgrounds; `rotWithShape` false counter-rotates direction-dependent parameters while flips mirror.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/LinearGradientMapperTests.cs, PathGradientMapperTests.cs and FillEmitterTests.cs.

#### T10.07.03 — Linear gradients

- Status: done
- Estimate: S
- Depends on: T10.07.02
- Spec: RR-FMT-003, FR-FMT-025, FR-FMT-026, FR-FMT-027
- Files: src/PowerSharp.Rendering/Scene/Paints/LinearGradientMapper.cs
- Done when: Start and end points follow chapter 10 §6.4 for scaled and unscaled gradients, with the defaults for absent `rotWithShape`, `scaled` and shading.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/LinearGradientMapperTests.cs checks 24 angles × 3 aspect ratios × scaled flag against closed-form values.

#### T10.07.04 — Path gradients

- Status: done
- Estimate: M
- Depends on: T10.07.02
- Spec: RR-FMT-004, RR-FMT-005, RR-FMT-006
- Files: src/PowerSharp.Rendering/Scene/Paints/PathGradientMapper.cs, src/PowerSharp.Rendering/Scene/Paints/ShapeGradientForm.cs
- Done when: Circle, rectangle and shape gradients map to radial, rect and shape gradient paints per chapter 10 §6.5, including the area-focus approximation for circles.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/PathGradientMapperTests.cs covers the five direction presets and arbitrary foci.

#### T10.07.05 — Tile rectangles and stops

- Status: done
- Estimate: S
- Depends on: T10.07.03, T10.07.04
- Spec: RR-FMT-007, RR-FMT-008
- Files: src/PowerSharp.Rendering/Scene/Paints/PathGradientTiles.cs, src/PowerSharp.Rendering/Scene/Paints/GradientStopMapper.cs
- Done when: Tile rectangles covering the box clip without tiling; others repeat as their mirror image; stops are clamped, stable-sorted and reduced per chapter 10 §6.7.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/PathGradientTilesTests.cs and LinearGradientMapperTests.cs (stops and tiles of linear gradients).

#### T10.07.06 — Pattern masks and paints

- Status: done
- Estimate: M
- Depends on: T10.01.03, S03.04
- Spec: FR-FMT-041, FR-FMT-042, FR-FMT-043, FR-FMT-044, RR-FMT-010
- Files: src/PowerSharp/Formatting/Fills/PatternMasks.data.cs, src/PowerSharp.Rendering/Scene/Paints/PatternPaintMapper.cs, src/PowerSharp.Rendering/Formatting/PatternTiles.cs, corpus/visual/formatting/patterns.pptx
- Done when: All 54 masks are team-authored from renders of a team-made deck; pattern fills become 8×8-cell `PatternPaint` tiles anchored at the slide origin; missing colors default to black on white; `PatternTiles.Render` returns tile images.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Paints/FillEmitterTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Paints/PatternTilesTests.cs, tests/PowerSharp.Tests/Formatting/PatternMaskTests.cs and the visual test of T10.23.02.

#### T10.07.07 — Picture fill paints

- Status: done
- Estimate: M
- Depends on: T10.07.02, S14.02
- Spec: RR-FMT-011, RR-FMT-012, RR-FMT-013, RR-FMT-014, RR-FMT-015, FR-FMT-058, FR-FMT-059
- Files: src/PowerSharp.Rendering/Scene/Pictures/PictureFillEmitter.cs
- Done when: Stretch, tile, source-rectangle (including negative insets) and SVG preference follow chapter 10 §6.9; the image-effect chain is attached to the `ImageResource`; unresolved links render nothing with `PS1008`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Pictures/PictureFillTests.cs, MissingImageTests.cs and VectorImageSelectorTests.cs.

#### T10.07.08 — Group fill, background and background-fill paints

- Status: done
- Estimate: S
- Depends on: T10.07.07, T10.05.06
- Spec: RR-FMT-016, RR-FMT-017, RR-FMT-018, FR-FMT-075
- Files: src/PowerSharp.Rendering/Scene/Paints/FillEmitter.cs, src/PowerSharp.Rendering/Scene/Background/BackgroundEmitter.cs
- Done when: Group fills paint across the group; backgrounds are the first drawing in a background artifact scope; `useBgFill` shapes paint the background in slide coordinates clipped to their path.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Background/BackgroundResolutionTests.cs and tests/PowerSharp.Rendering.Tests/Scene/Paints/FillEmitterTests.cs.

### S10.08 — Line rendering contribution

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S10.05, S24.02, S03.03
- Spec: FR-FMT-093, FR-FMT-100, FR-FMT-101, RR-FMT-019..023, TR-FMT-006
- Story: As a rendering developer, I want lines stroked with PowerPoint's dashes, caps, compound bands and alignment, so that outlines match exactly.
- Acceptance criteria:
  1. Display-list snapshots exist for every dash, cap, compound type and alignment.
  2. Line visual tests meet TR-FMT-006.

#### T10.08.01 — Stroke style mapping and hairlines

- Status: done
- Estimate: S
- Depends on: T10.05.03, S03.03
- Spec: RR-FMT-019, FR-FMT-100
- Files: src/PowerSharp.Rendering/Scene/Strokes/StrokeStyleMapper.cs, src/PowerSharp.Rendering/Scene/Strokes/PresetJoins.cs
- Done when: Width, cap, join and miter limit map to `StrokeStyle`; width 0 becomes a hairline.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/StrokeStyleMapperTests.cs and ClosedOutlineLineTests.cs (joins of presets).

#### T10.08.02 — Dash arrays with cap compensation

- Status: done
- Estimate: S
- Depends on: T10.08.01, T10.02.02
- Spec: RR-FMT-020, FR-FMT-093
- Files: src/PowerSharp.Rendering/Scene/Strokes/DashPatterns.cs, src/PowerSharp.Rendering/Scene/Strokes/DashStart.cs
- Done when: Preset and custom dashes become absolute arrays with the cap compensation of chapter 10 §6.10; a hairline is solid.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/StrokeStyleMapperTests.cs covers 11 presets × 3 caps, ClosedOutlineLineTests.cs where dashes start.

#### T10.08.03 — Compound line bands

- Status: done
- Estimate: M
- Depends on: T10.08.01
- Spec: RR-FMT-021
- Files: src/PowerSharp.Rendering/Scene/Strokes/CompoundLineExpander.cs
- Done when: Compound types become filled offset-outline bands with the ratios of chapter 10 §6.10, outer side on the left of the path direction, dashes applied to every band.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/CompoundLineTests.cs.

#### T10.08.04 — Inset alignment

- Status: done
- Estimate: S
- Depends on: T10.08.01
- Spec: RR-FMT-022, FR-FMT-101
- Files: src/PowerSharp.Rendering/Scene/Strokes/InsetStrokeEmitter.cs
- Done when: Inset lines on closed subpaths render as double-width strokes clipped to the fill area; open subpaths stroke centred.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/CompoundLineTests.cs (inset lines).

#### T10.08.05 — Gradient and pattern line fills

- Status: done
- Estimate: S
- Depends on: T10.08.01, T10.07.05
- Spec: RR-FMT-023
- Files: src/PowerSharp.Rendering/Scene/Strokes/LinePaintMapper.cs
- Done when: Gradient and pattern line fills paint strokes using the shape's fill box.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/StrokeStyleMapperTests.cs and LineSnapshotTests.cs.

#### T10.08.06 — Line snapshot suite

- Status: done
- Estimate: S
- Depends on: T10.08.05, T10.08.03, T10.08.04
- Spec: TR-FMT-006
- Files: tests/PowerSharp.Rendering.Tests/Scene/Strokes/LineSnapshotTests.cs
- Done when: Display-list snapshots cover every combination of TR-FMT-006.
- Tests: The snapshot test itself.

### S10.09 — Arrowheads

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S10.08
- Spec: RR-FMT-024, FR-FMT-134, TR-FMT-007
- Story: As a diagram author, I want arrowheads that match PowerPoint's shapes and sizes on straight and curved lines, so that connectors read correctly.
- Acceptance criteria:
  1. All six types at nine sizes match PowerPoint references (TR-FMT-007).
  2. Lines never poke through arrowheads.

#### T10.09.01 — Arrowhead geometry and sizes

- Status: done
- Estimate: S
- Depends on: T10.08.01
- Spec: RR-FMT-024
- Files: src/PowerSharp.Rendering/Scene/Strokes/ArrowheadEmitter.cs
- Done when: The five outlines of chapter 10 §6.11 are built for widths and lengths of 2, 3 and 5 times the base width.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/ArrowheadEmitterTests.cs.

#### T10.09.02 — End tangents and trimming

- Status: done
- Estimate: S
- Depends on: T10.09.01
- Spec: RR-FMT-024
- Files: src/PowerSharp.Rendering/Scene/Strokes/LineEndShortening.cs
- Done when: Tangents come from the end segments with zero-length fallback, and the centreline is trimmed per type.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/ArrowheadEmitterTests.cs on straight, curved and short lines.

#### T10.09.03 — Placement and paint

- Status: done
- Estimate: S
- Depends on: T10.09.02
- Spec: RR-FMT-024
- Files: src/PowerSharp.Rendering/Scene/Strokes/LineEmitter.cs
- Done when: Heads go on the first open subpath's start and tails on the last one's end, never on closed or zero-length paths, painted with the line paint after the stroke, never dashed.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Strokes/ArrowheadEmitterTests.cs.

#### T10.09.04 — Visual extents of lines and arrowheads

- Status: done
- Estimate: XS
- Depends on: T10.09.03, T09.06.04
- Spec: FR-FMT-134
- Files: src/PowerSharp.Rendering/Scene/Metrics/FormattingExtentProvider.cs
- Done when: The visual-bounds provider of chapter 09 receives stroke half-widths (with miter factor) and arrowhead extents.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Metrics/FormattingExtentProviderTests.cs.

#### T10.09.05 — Arrowhead visual tests

- Status: review (the decks and tests are there; the reference pictures of PowerPoint are missing)
- Estimate: S
- Depends on: T10.09.03, S36.04
- Spec: TR-FMT-007
- Files: tests/PowerSharp.Rendering.Tests/Visual/Formatting/ArrowheadVisualTests.cs, corpus/visual/formatting/arrowheads.pptx
- Done when: Six types × nine sizes × three widths on straight and curved lines meet SSIM ≥ 0.98 against PowerPoint references; size factors are recalibrated if needed and chapter 10 §6.11 updated.
- Tests: The visual test itself.

### S10.10 — Effect rendering contribution

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S10.05, S10.03, S24.04, S03.05
- Spec: FR-FMT-123, FR-FMT-130..134, RR-FMT-026..034, RR-FMT-040, TR-FMT-008, RR-FMT-035
- Story: As a rendering developer, I want shape effects mapped to display-list effect stacks in PowerPoint's composition order, so that shadows, glows, reflections and soft edges look right everywhere.
- Acceptance criteria:
  1. Effect visual tests meet TR-FMT-008.
  2. The measured composition order is documented and chapter 03 §4.5 is updated through a pull request approved by the lead.

#### T10.10.01 — Shadow mapping

- Status: done
- Estimate: S
- Depends on: T10.05.04, S03.05
- Spec: RR-FMT-027, RR-FMT-028, FR-FMT-131, RR-FMT-035
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectStackMapper.cs, src/PowerSharp.Rendering/Scene/Effects/EffectPlacement.cs
- Done when: Outer shadows map with scale and skew about the alignment point and rotate their offset with the shape when `rotWithShape`; inner shadows map with page-relative directions; units convert to points and radians; no code path depends on the target backend.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectStackMapperTests.cs.

#### T10.10.02 — Glow, soft edge and blur mapping

- Status: done
- Estimate: S
- Depends on: T10.10.01
- Spec: RR-FMT-026, RR-FMT-034, RR-FMT-035
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectStackMapper.cs
- Done when: Glow, soft edge and blur become effect-stack entries and zero-valued effects are omitted; backends without effect support receive them as raster islands per chapter 03 §5.2, with no backend-specific code here.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectStackMapperTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectBoundsTests.cs.

#### T10.10.03 — Reflection mapping

- Status: done
- Estimate: S
- Depends on: T10.10.02
- Spec: RR-FMT-029
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectStackMapper.cs, src/PowerSharp.Rendering/Scene/Effects/EffectPlacement.cs
- Done when: Reflections mirror through their scale factors about the alignment edge, with distance, direction, blur and the opacity ramp along the fade direction.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectStackMapperTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectLayerPlannerTests.cs.

#### T10.10.04 — Fill overlay and preset shadows

- Status: done
- Estimate: S
- Depends on: T10.10.02, T10.03.07, T10.07.05
- Spec: RR-FMT-030, FR-FMT-123
- Files: src/PowerSharp.Rendering/Scene/Effects/FillOverlayEmitter.cs, src/PowerSharp.Rendering/Scene/Effects/EffectStackMapper.cs
- Done when: Fill overlays carry the overlay paint and blend mode; preset shadows expand through the team-authored table with element overrides.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/PresetShadowTableTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectStackMapperTests.cs.

#### T10.10.05 — Effect source and group effects

- Status: done
- Estimate: S
- Depends on: T10.10.02, S24.03
- Spec: RR-FMT-031, RR-FMT-033, FR-FMT-132
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectLayerPlanner.cs, src/PowerSharp.Rendering/Scene/Effects/EffectLayerEmitter.cs
- Done when: Effects apply to the fill-and-line layer, or to the text glyphs when the shape has neither fill nor visible line; group effects apply to the group composite.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectLayerPlannerTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectScopeTests.cs.

#### T10.10.06 — Composition-order calibration

- Status: todo
- Estimate: L
- Depends on: T10.10.05, S36.04
- Spec: RR-FMT-032, FR-FMT-133, TR-FMT-008
- Files: corpus/visual/formatting/effect-combinations.pptx, tests/PowerSharp.Rendering.Tests/Visual/Formatting/EffectCompositionStudy.cs, docs/research/effect-composition-order.md
- Done when: A team-made deck with every pair and selected triples of effects is rendered by PowerPoint and PowerSharp; the order that maximizes SSIM is recorded with evidence; chapter 10 §6.12 and chapter 03 §4.5 are updated if the order differs.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Formatting/EffectCompositionStudy.cs reports SSIM per combination and fails below 0.95.

#### T10.10.07 — Effect DAG approximation

- Status: done
- Estimate: S
- Depends on: T10.10.04, T10.03.03
- Spec: FR-FMT-130, RR-FMT-040
- Files: src/PowerSharp.Rendering/Scene/Effects/EffectDagMapper.cs
- Done when: List-equivalent DAGs render exactly; other DAGs render the list effects of the root container and report `PS1004`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectDagMapperTests.cs.

#### T10.10.08 — Effect extents

- Status: done
- Estimate: XS
- Depends on: T10.10.03, T10.09.04
- Spec: FR-FMT-134
- Files: src/PowerSharp.Rendering/Scene/Metrics/FormattingExtentProvider.cs
- Done when: Visual bounds include shadow offsets plus blur, glow radii and reflection extents.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Metrics/FormattingExtentProviderTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Effects/EffectLayerPlannerTests.cs.

### S10.11 — Image-effect processing

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S10.03, S03.06, S14.02
- Spec: FR-FMT-151..169, FR-FMT-172, FR-FMT-300, FR-FMT-304, TR-FMT-009
- Story: As a rendering developer, I want every image effect computed exactly and identically on all platforms, so that recolored and transparent pictures look the same in every output.
- Acceptance criteria:
  1. Every formula of chapter 10 §6.14 passes exact-value tests on synthetic images.
  2. Results are bit-identical across Tier 1 RIDs and between SIMD and scalar paths.

#### T10.11.01 — Effect descriptors and pixel pipeline

- Status: done
- Estimate: M
- Depends on: S03.06, T10.03.04
- Spec: FR-FMT-168, FR-FMT-172
- Files: src/PowerSharp.Graphics/Images/Effects/, src/PowerSharp.Imaging/Materialization/ImageEffectKernels.cs, src/PowerSharp.Rendering/Scene/Pictures/ImageResourceFactory.cs
- Done when: Core image-effect records map (with resolved colors) to Graphics descriptors; the kernels apply them in order at native resolution inside the image materializer, in double precision from the bytes of the effect before, rounded half to even.
- Tests: tests/PowerSharp.Imaging.Tests/Effects/ImageEffectPipelineTests.cs checks the order and the rounding between effects on random images; there is one scalar path, so no SIMD path can differ.

#### T10.11.02 — Alpha effects

- Status: done
- Estimate: S
- Depends on: T10.11.01
- Spec: FR-FMT-151, FR-FMT-152, FR-FMT-153, FR-FMT-154, FR-FMT-155, FR-FMT-156, FR-FMT-157
- Files: src/PowerSharp.Imaging/Materialization/Effects/AlphaKernels.cs
- Done when: Bi-level, ceiling, floor, inverse, container modulation, fixed modulation and replacement follow chapter 10 §6.14.
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/Effects/AlphaKernelTests.cs with exact expected pixels.

#### T10.11.03 — Bi-level, grayscale, duotone and color replacement

- Status: done
- Estimate: S
- Depends on: T10.11.01
- Spec: FR-FMT-158, FR-FMT-160, FR-FMT-161, FR-FMT-162, FR-FMT-164
- Files: src/PowerSharp.Imaging/Materialization/Effects/ColorKernels.cs
- Done when: The five effects follow chapter 10 §6.14 with BT.601 luma and the configurable color-change tolerance.
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/Effects/ColorKernelTests.cs.

#### T10.11.04 — HSL, luminance and tint

- Status: done
- Estimate: S
- Depends on: T10.11.01
- Spec: FR-FMT-165, FR-FMT-166, FR-FMT-167
- Files: src/PowerSharp.Imaging/Materialization/Effects/ColorKernels.cs, src/PowerSharp.Imaging/Materialization/Effects/PowerPointEffects.cs
- Done when: The three effects follow chapter 10 §6.14 with clamping, and calibration constants are isolated for later tuning.
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/Effects/ColorKernelTests.cs, tests/PowerSharp.Imaging.Tests/Materialization/Effects/PowerPointSwatchTests.cs.

#### T10.11.05 — Image blur and fill overlay

- Status: done
- Estimate: S
- Depends on: T10.11.01, S25.05
- Spec: FR-FMT-159, FR-FMT-163
- Files: src/PowerSharp.Imaging/Materialization/Effects/BlurKernel.cs, src/PowerSharp.Imaging/Materialization/Effects/FillOverlayKernel.cs
- Done when: Gaussian blur uses σ = radius ÷ 2 at displayed size with grow and edge-clamp modes; fill overlays blend the laid-out fill within the image's alpha using the five blend modes.
- Tests: tests/PowerSharp.Imaging.Tests/Materialization/Effects/BlurOverlayTests.cs.

#### T10.11.06 — Baked image layers and limits

- Status: done
- Estimate: S
- Depends on: T10.11.01, T10.03.06
- Spec: FR-FMT-169, FR-FMT-300, FR-FMT-304
- Files: src/PowerSharp.Rendering/Scene/Pictures/ImageResourceFactory.cs
- Done when: Blips with `a14:imgProps` render their baked main image with `PS1009`; effect-count and pixel-budget limits skip effects with `PS1011`; processing honours cancellation.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Pictures/ImageLayerRenderingTests.cs.

#### T10.11.07 — Golden and cross-platform tests

- Status: done
- Estimate: S
- Depends on: T10.11.02, T10.11.03, T10.11.04, T10.11.05
- Spec: TR-FMT-009
- Files: tests/PowerSharp.Imaging.Tests/Effects/ImageEffectGoldenTests.cs
- Done when: Golden results, kept as hashes of the pixels, exist for each effect with representative parameters, and CI compares hashes on every Tier 1 RID.
- Tests: The golden test itself.

### S10.12 — Recolor presets and transparent color

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S10.11
- Spec: FR-FMT-171
- Story: As a slide author, I want PowerPoint's recolor gallery and "set transparent color" in one call, so that pictures match a deck's palette quickly.
- Acceptance criteria:
  1. Every recolor preset renders within SSIM 0.97 of PowerPoint's result on the reference pictures.

#### T10.12.01 — Recolor recipes

- Status: done
- Estimate: M
- Depends on: T10.11.03
- Spec: FR-FMT-171
- Files: src/PowerSharp/Formatting/ImageEffects/RecolorPresets.data.cs
- Done when: Team-authored effect recipes exist for grayscale, sepia, washout, black-and-white at 25, 50 and 75%, and dark and light variants of each accent color; those of grayscale, washout and black-and-white at 50% are what PowerPoint saves for these settings.
- Tests: tests/PowerSharp.Tests/Formatting/ImageEffects/RecolorPresetTests.cs checks completeness and recipe validity.

#### T10.12.02 — Set-transparent-color helper

- Status: done
- Estimate: XS
- Depends on: T10.11.03
- Spec: FR-FMT-171, FR-FMT-160
- Files: src/PowerSharp/Formatting/ImageEffects/TransparentColorHelper.cs
- Done when: The helper adds `clrChange` effects to fully transparent for a tolerance (default 2 per channel, which takes 8 effects because one matches within 1).
- Tests: tests/PowerSharp.Tests/Formatting/ImageEffects/TransparentColorHelperTests.cs.

#### T10.12.03 — Recolor visual comparison

- Status: todo
- Estimate: S
- Depends on: T10.12.01, S36.04
- Spec: FR-FMT-171
- Files: tests/PowerSharp.Rendering.Tests/Visual/Formatting/RecolorVisualTests.cs
- Done when: Each preset applied to three reference pictures meets SSIM ≥ 0.97 against PowerPoint.
- Tests: The visual test itself.

### S10.13 — Picture corrections, sketched lines and hidden formatting

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S10.11, S10.08
- Spec: FR-FMT-005, FR-FMT-170, RR-FMT-025
- Story: As a slide author, I want to adjust picture brightness, contrast, saturation, temperature and sharpness, see sketched lines and restore switched-off fills, so that Microsoft 365 formatting is fully editable.
- Acceptance criteria:
  1. Edited corrections re-bake the picture so PowerPoint and PowerSharp show the same result.
  2. Sketched lines render deterministically for a given seed.

#### T10.13.01 — Picture correction algorithms

- Status: todo
- Estimate: L
- Depends on: T10.11.04
- Spec: FR-FMT-170
- Files: src/PowerSharp.Imaging/Effects/PictureCorrections.cs, docs/research/picture-corrections.md
- Done when: Team-authored algorithms for brightness and contrast, saturation, color temperature and sharpen/soften reproduce PowerPoint's results on a reference set within SSIM 0.97.
- Tests: tests/PowerSharp.Imaging.Tests/Effects/PictureCorrectionTests.cs.

#### T10.13.02 — Re-baking and image-layer consistency

- Status: todo
- Estimate: M
- Depends on: T10.13.01, T10.03.06
- Spec: FR-FMT-170
- Files: src/PowerSharp/Formatting/ImageEffects/PictureCorrectionEditor.cs
- Done when: Editing corrections applies them to the original image, replaces the main blip, keeps the original in the image layer and updates `a14:imgProps`; artistic effects stay preserve-only.
- Tests: tests/PowerSharp.Tests/Formatting/ImageEffects/PictureCorrectionEditorTests.cs round-trips edited files.

#### T10.13.03 — Sketched line rendering

- Status: todo
- Estimate: M
- Depends on: T10.08.01, T10.02.05
- Spec: RR-FMT-025
- Files: src/PowerSharp.Rendering/Scene/Strokes/SketchStrokeBuilder.cs, src/PowerSharp.Rendering/Scene/Strokes/SketchProfiles.data.cs
- Done when: Curved, freehand and scribble styles perturb the flattened outline with seeded deterministic noise using team-authored amplitude and frequency tables.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Formatting/SketchStrokeBuilderTests.cs checks determinism and visual similarity with PowerPoint (SSIM ≥ 0.85).

#### T10.13.04 — Hidden formatting restore

- Status: done
- Estimate: S
- Depends on: T10.01.07
- Spec: FR-FMT-005
- Files: src/PowerSharp/Formatting/HiddenFormatting.Restore.cs
- Done when: `Restore()` turns preserved hidden fill, line, effects and 3D into declared formatting and removes the hidden extension.
- Tests: tests/PowerSharp.Tests/Formatting/HiddenFormattingRestoreTests.cs.

### S10.14 — 3D rendering approximations, level A

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S10.04, T10.10.05, T10.10.07, T10.10.08
- Spec: FR-FMT-187, RR-FMT-036, RR-FMT-038, TR-FMT-010
- Story: As a deck author, I want bevels, contours and materials approximated in renders, so that 3D-styled shapes look close to PowerPoint in images and PDFs.
- Acceptance criteria:
  1. Bevel-only shapes reach SSIM ≥ 0.90 against PowerPoint.
  2. `PS1005` is reported once per document.

#### T10.14.01 — Bevel shading bands

- Status: done
- Estimate: M
- Depends on: T10.04.05, T10.10.02
- Spec: RR-FMT-036
- Files: src/PowerSharp.Rendering/Scene/ThreeD/BevelShader.cs, src/PowerSharp.Rendering/Scene/ThreeD/BevelProfiles.data.cs, src/PowerSharp.Rendering/Scene/ThreeD/Silhouette.cs, src/PowerSharp.Rendering/Scene/ThreeD/ThreeDEmitter.cs
- Done when: Top bevels render as shading bands with team-authored profiles for the 12 presets lit by all lights of the rig.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/ThreeD/BevelShaderTests.cs.

#### T10.14.02 — Contours

- Status: done
- Estimate: S
- Depends on: T10.14.01
- Spec: RR-FMT-036
- Files: src/PowerSharp.Rendering/Scene/ThreeD/ContourBuilder.cs
- Done when: Contours render with the contour width and color, centered on the outer edge of the shape and its line, behind a bevel.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/ThreeD/ContourBuilderTests.cs.

#### T10.14.03 — Material and light-rig shading

- Status: done
- Estimate: S
- Depends on: T10.14.01
- Spec: RR-FMT-038, FR-FMT-187
- Files: src/PowerSharp.Rendering/Scene/ThreeD/MaterialShading.cs, src/PowerSharp.Rendering/Scene/ThreeD/SurfaceLight.cs
- Done when: Material responses and light-rig intensities modulate the bands; unsupported 3D parts are ignored with `PS1005` once per document.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/ThreeD/MaterialShadingTests.cs.

#### T10.14.04 — Level A visual tests

- Status: review (the decks and tests are there; the reference pictures of PowerPoint are missing)
- Estimate: S
- Depends on: T10.14.03, S36.04
- Spec: TR-FMT-010
- Files: tests/PowerSharp.Rendering.Tests/Visual/Formatting/ThreeDLevelATests.cs, corpus/visual/formatting/bevels.pptx
- Done when: Bevel and contour shapes meet SSIM ≥ 0.90 against PowerPoint.
- Tests: The visual test itself.

### S10.15 — 3D rendering approximations, level B

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: T10.14.02, T10.14.03, S25.06
- Spec: FR-FMT-189, RR-FMT-037, TR-FMT-010
- Story: As a deck author, I want rotated, perspective and extruded 3D shapes approximated, so that 3D content is recognizable in exported files.
- Acceptance criteria:
  1. Camera, extrusion and perspective test slides reach SSIM ≥ 0.85 against PowerPoint.

#### T10.15.01 — Camera rotation and projection

- Status: todo
- Estimate: M
- Depends on: T10.04.04
- Spec: RR-FMT-037
- Files: src/PowerSharp.Rendering/Scene/ThreeD/CameraProjection.cs
- Done when: Preset or explicit rotations and orthographic, oblique and perspective projections transform the front face (affine where possible).
- Tests: tests/PowerSharp.Rendering.Tests/Scene/ThreeD/CameraProjectionTests.cs.

#### T10.15.02 — Perspective mesh warp

- Status: todo
- Estimate: M
- Depends on: T10.15.01, S25.06
- Spec: RR-FMT-037
- Files: src/PowerSharp.Rendering/Scene/ThreeD/PerspectiveWarp.cs
- Done when: Perspective faces render as raster islands warped through an 8×8 mesh of affine patches.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/ThreeD/PerspectiveWarpTests.cs.

#### T10.15.03 — Extrusion and back bevels

- Status: todo
- Estimate: M
- Depends on: T10.15.01
- Spec: RR-FMT-037
- Files: src/PowerSharp.Rendering/Scene/ThreeD/ExtrusionBuilder.cs
- Done when: Extrusion sides are swept along the projected depth vector, shaded and drawn back to front behind the front face; bottom bevels render on the back face.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/ThreeD/ExtrusionBuilderTests.cs.

#### T10.15.04 — Level B visual tests

- Status: todo
- Estimate: S
- Depends on: T10.15.03, S36.04
- Spec: TR-FMT-010
- Files: tests/PowerSharp.Rendering.Tests/Visual/Formatting/ThreeDLevelBTests.cs, corpus/visual/formatting/extrusion.pptx
- Done when: Camera, extrusion and perspective slides meet SSIM ≥ 0.85.
- Tests: The visual test itself.

#### T10.15.05 — Quick 3D presets

- Status: todo
- Estimate: S
- Depends on: T10.04.04, T10.17.01, T10.18.03
- Spec: FR-FMT-189, FR-FMT-417
- Files: src/PowerSharp/Formatting/ThreeD/QuickThreeDPresets.data.cs, src/PowerSharp/Agent/Schemas/formatting-presets.json
- Done when: Team-authored named 3D presets (soft bevel, isometric left, perspective tilt and others) map to scene and shape 3D records, are accepted by name in `set3D`, and are added to the published preset catalog.
- Tests: tests/PowerSharp.Tests/Formatting/ThreeD/QuickThreeDPresetTests.cs; tests/PowerSharp.Tests/Agent/Schemas/FormattingPresetCatalogTests.cs covers the 3D entries.

### S10.16 — AI operations: setFill, setLine, setEffects

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.06, S38.01, S38.03
- Spec: FR-FMT-400..405, FR-FMT-410..412, TR-FMT-012
- Story: As an AI agent, I want to change fills, lines and effects with forgiving, validated JSON values, so that styling requests succeed on the first try.
- Acceptance criteria:
  1. Every value form of chapter 10 §12.3 parses or fails with an actionable error.
  2. Each operation passes valid-apply, error, dry-run and rollback tests.

#### T10.16.01 — ColorValue

- Status: done
- Estimate: S
- Depends on: S38.03, S04.03, T38.16.01
- Spec: FR-FMT-401
- Files: src/PowerSharp/Agent/Operations/Values/ColorValueJson.cs
- Done when: Hex, theme slot, preset name and object forms parse to `ColorSpec` through source-generated converters; errors return `PSA1001` with nearest slot and preset names.
- Tests: tests/PowerSharp.Tests/Agent/Operations/ColorValueJsonTests.cs.

#### T10.16.02 — FillSpec

- Status: done
- Estimate: M
- Depends on: T10.16.01, T38.16.01
- Spec: FR-FMT-402
- Files: src/PowerSharp/Agent/Operations/Values/FillSpecJson.cs
- Done when: Every `FillSpec` form maps to fill records, including direction presets, picture fitting modes and transparency.
- Tests: tests/PowerSharp.Tests/Agent/Operations/FillSpecJsonTests.cs.

#### T10.16.03 — LineSpec

- Status: done
- Estimate: S
- Depends on: T10.16.01, T38.16.01
- Spec: FR-FMT-403
- Files: src/PowerSharp/Agent/Operations/Values/LineSpecJson.cs
- Done when: Partial line objects change only the members they name; `"none"` and `"inherit"` work.
- Tests: tests/PowerSharp.Tests/Agent/Operations/LineSpecJsonTests.cs.

#### T10.16.04 — EffectsSpec

- Status: done
- Estimate: S
- Depends on: T10.16.01, T38.16.01
- Spec: FR-FMT-404
- Files: src/PowerSharp/Agent/Operations/Values/EffectsSpecJson.cs
- Done when: Effect objects, quick-preset names and `null` removal map to effect records with merge and replace semantics.
- Tests: tests/PowerSharp.Tests/Agent/Operations/EffectsSpecJsonTests.cs.

#### T10.16.05 — Formatting error catalog

- Status: done
- Estimate: XS
- Depends on: S38.03, T38.16.01
- Spec: FR-FMT-405
- Files: src/PowerSharp/Agent/Operations/Formatting/FormattingOperationErrors.cs, docs/agents/codes/PSA10xx.md
- Done when: `PSA1001`–`PSA1015` exist with hints and catalog entries (FR-AIX-091).
- Tests: tests/PowerSharp.Tests/Agent/Operations/FormattingErrorCatalogTests.cs.

#### T10.16.06 — setFill

- Status: done
- Estimate: S
- Depends on: T10.16.02, T10.06.04, T38.16.01
- Spec: FR-FMT-410, TR-FMT-012
- Files: src/PowerSharp/Agent/Operations/Formatting/SetFillOperation.cs
- Done when: `setFill` applies to auto shapes, connectors, pictures and groups, with `PSA1008` and `PSA1013` where required.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Formatting/SetFillOperationTests.cs covers each fill form, errors, dry run and rollback.

#### T10.16.07 — setLine

- Status: done
- Estimate: S
- Depends on: T10.16.03, T10.06.02, T38.16.01
- Spec: FR-FMT-411, TR-FMT-012
- Files: src/PowerSharp/Agent/Operations/Formatting/SetLineOperation.cs
- Done when: `setLine` merges partial line changes and rejects groups and graphic frames.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Formatting/SetLineOperationTests.cs.

#### T10.16.08 — setEffects

- Status: done
- Estimate: S
- Depends on: T10.16.04, T38.16.01
- Spec: FR-FMT-412, TR-FMT-012
- Files: src/PowerSharp/Agent/Operations/Formatting/SetEffectsOperation.cs
- Done when: `setEffects` merges or replaces effects and returns `PSA1009` for DAG targets in merge mode.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Formatting/SetEffectsOperationTests.cs.

### S10.17 — AI operations: set3D, setBackground and copyFormat

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S10.16
- Spec: FR-FMT-135, FR-FMT-413, FR-FMT-414, FR-FMT-416, TR-FMT-012
- Story: As an AI agent, I want to set 3D, slide backgrounds and copy formatting between shapes, so that I can restyle decks consistently.
- Acceptance criteria:
  1. Each operation passes valid-apply, error, dry-run and rollback tests.

#### T10.17.01 — set3D

- Status: done
- Estimate: S
- Depends on: T10.16.05, T10.04.02, T38.16.01
- Spec: FR-FMT-413, TR-FMT-012
- Files: src/PowerSharp/Agent/Operations/Formatting/Set3DOperation.cs
- Done when: Scene and shape 3D are set or cleared with preset validation (`PSA1010`) and ranges (`PSA1007`).
- Tests: tests/PowerSharp.Tests/Agent/Operations/Formatting/Set3DOperationTests.cs.

#### T10.17.02 — setBackground

- Status: done
- Estimate: S
- Depends on: T10.16.02, T10.06.05, T38.16.01
- Spec: FR-FMT-414, TR-FMT-012
- Files: src/PowerSharp/Agent/Operations/Formatting/SetBackgroundOperation.cs
- Done when: Backgrounds of every slide-like scope are set from fills or theme styles or cleared, with `PSA1011` and `PSA1012`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Formatting/SetBackgroundOperationTests.cs.

#### T10.17.03 — copyFormat

- Status: done
- Estimate: S
- Depends on: T10.06.06, T38.16.01
- Spec: FR-FMT-416, TR-FMT-012
- Files: src/PowerSharp/Agent/Operations/Formatting/CopyFormatOperation.cs
- Done when: Selected parts copy from source to targets, with `PSA1015` for incompatible kinds.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Formatting/CopyFormatOperationTests.cs.

#### T10.17.04 — Quick effect presets

- Status: done
- Estimate: S
- Depends on: T10.03.01
- Spec: FR-FMT-135
- Files: src/PowerSharp/Formatting/Effects/QuickEffectPresets.data.cs
- Done when: Team-authored named shadow, reflection and glow presets resolve to effect records for the API and `EffectsSpec`.
- Tests: tests/PowerSharp.Tests/Formatting/Effects/QuickEffectPresetTests.cs.

### S10.18 — AI operations: image effects and preset catalogs

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S10.17, S10.12
- Spec: FR-FMT-415, FR-FMT-417, TR-FMT-012
- Story: As an AI agent, I want to recolor and adjust pictures by name or by effect list, and discover available presets from the schemas, so that picture styling needs no guesswork.
- Acceptance criteria:
  1. `setImageEffects` passes valid-apply, error, dry-run and rollback tests.
  2. Preset names are listed in the published schemas.

#### T10.18.01 — ImageEffectSpec

- Status: done
- Estimate: S
- Depends on: T10.16.01, T38.16.01
- Spec: FR-FMT-415
- Files: src/PowerSharp/Agent/Operations/Values/ImageEffectSpecJson.cs
- Done when: All 16 editable image-effect types parse with their parameters; container modulation is rejected with `PSA1009`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/ImageEffectSpecJsonTests.cs.

#### T10.18.02 — setImageEffects

- Status: done
- Estimate: S
- Depends on: T10.18.01, T10.12.01, T38.16.01
- Spec: FR-FMT-415, TR-FMT-012
- Files: src/PowerSharp/Agent/Operations/Formatting/SetImageEffectsOperation.cs
- Done when: Effect chains are replaced or appended, recolor presets applied, and pictures with artistic effects return `PSA1009` when an edit would require re-baking them.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Formatting/SetImageEffectsOperationTests.cs.

#### T10.18.03 — Preset catalogs in schemas

- Status: done
- Estimate: XS
- Depends on: T10.17.04, T10.12.01
- Spec: FR-FMT-417
- Files: src/PowerSharp/Agent/Schemas/formatting-presets.json
- Done when: Quick effect and recolor preset names are published with the operation schemas in a catalog that the quick 3D presets (T10.15.05) extend at M4.
- Tests: tests/PowerSharp.Tests/Agent/Schemas/FormattingPresetCatalogTests.cs validates the resource against the preset tables.

### S10.19 — DeckView formatting fields

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.05, S38.02
- Spec: IR-FMT-007, FR-FMT-420..422, TR-FMT-013
- Story: As an AI agent, I want each shape's effective fill, line, effects and 3D described compactly with theme slot names and hex values, so that I can reason about styling.
- Acceptance criteria:
  1. Snapshot tests cover the formatting fields at `Style` and `Full` levels (TR-FMT-013).

#### T10.19.01 — Style-level fields

- Status: done
- Estimate: S
- Depends on: S38.02, T10.05.07
- Spec: FR-FMT-420, TR-FMT-013
- Files: src/PowerSharp/Agent/DeckView/Formatting/FormattingDescriber.cs
- Done when: Fill, line, effects, 3D and background summaries of chapter 10 §12.1 are emitted at `Style`.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/FormattingDescriberTests.cs.

#### T10.19.02 — Color summaries

- Status: done
- Estimate: XS
- Depends on: T10.19.01
- Spec: IR-FMT-007, FR-FMT-422
- Files: src/PowerSharp/Agent/DeckView/Formatting/ColorSummary.cs
- Done when: Every color appears as slot name (when any), hex and alpha.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/ColorSummaryTests.cs.

#### T10.19.03 — Full-level fields

- Status: done
- Estimate: XS
- Depends on: T10.19.01
- Spec: FR-FMT-421, TR-FMT-013
- Files: src/PowerSharp/Agent/DeckView/Formatting/FormattingDescriber.cs
- Done when: Source levels, effect-DAG flags, hidden formatting, image-layer and SVG flags and image-effect lists are emitted at `Full`.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/FormattingFullTests.cs.

### S10.20 — Formatting lint rules

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S10.19, S38.04
- Spec: FR-FMT-430, FR-FMT-431, TR-FMT-014
- Story: As an AI agent, I want lint findings about invisible shapes, distorted pictures, hairlines and heavy effects with ready fixes, so that I can tidy decks automatically.
- Acceptance criteria:
  1. PSL1001–PSL1010 run in the core package with configurable thresholds.
  2. Applying each suggested fix clears its finding.

#### T10.20.01 — Fill and clutter rules

- Status: done
- Estimate: S
- Depends on: S38.04
- Spec: FR-FMT-430
- Files: src/PowerSharp/Lint/Formatting/DegenerateGradientRule.cs, src/PowerSharp/Lint/Formatting/NearInvisibleFillRule.cs, src/PowerSharp/Lint/Formatting/EffectClutterRule.cs
- Done when: PSL1001, PSL1003 and PSL1010 report with their suggested operations.
- Tests: tests/PowerSharp.Tests/Lint/Formatting/FillRulesTests.cs.

#### T10.20.02 — Invisible shape rule

- Status: done
- Estimate: S
- Depends on: S38.04
- Spec: FR-FMT-430
- Files: src/PowerSharp/Lint/Formatting/InvisibleShapeRule.cs
- Done when: PSL1002 reports shapes with no fill, visible line, text or effects (excluding placeholders, pictures and graphic frames) with `deleteElement` and `setLine` suggestions.
- Tests: tests/PowerSharp.Tests/Lint/Formatting/InvisibleShapeRuleTests.cs.

#### T10.20.03 — Line, picture and effect-size rules

- Status: done
- Estimate: S
- Depends on: S38.04
- Spec: FR-FMT-430
- Files: src/PowerSharp/Lint/Formatting/ThinLineRule.cs, src/PowerSharp/Lint/Formatting/DistortedPictureFillRule.cs, src/PowerSharp/Lint/Formatting/EffectRadiusRule.cs
- Done when: PSL1004, PSL1005 and PSL1006 report with their suggested operations.
- Tests: tests/PowerSharp.Tests/Lint/Formatting/LineAndPictureRulesTests.cs.

#### T10.20.04 — Approximation, link and resolution rules

- Status: done
- Estimate: S
- Depends on: S38.04
- Spec: FR-FMT-430
- Files: src/PowerSharp/Lint/Formatting/ApproximateRenderingRule.cs, src/PowerSharp/Lint/Formatting/UnresolvedLinkedImageRule.cs, src/PowerSharp/Lint/Formatting/LowResolutionFillRule.cs
- Done when: PSL1007, PSL1008 and PSL1009 report with their suggestions.
- Tests: tests/PowerSharp.Tests/Lint/Formatting/ApproximationRulesTests.cs.

#### T10.20.05 — Contrast fix suggestions

- Status: done
- Estimate: M
- Depends on: S38.04, T10.19.02
- Spec: FR-FMT-431
- Files: src/PowerSharp.Rendering/Lint/ContrastFixSuggester.cs
- Done when: When PSL3823 fires on text over a filled shape, a `setFill` suggestion with the nearest theme color variant reaching WCAG 2.2 AA is attached.
- Tests: tests/PowerSharp.Rendering.Tests/Lint/ContrastFixSuggesterTests.cs applies the suggestion and re-runs the rule.

#### T10.20.06 — Fixture verification

- Status: done
- Estimate: S
- Depends on: T10.20.01, T10.20.02, T10.20.03, T10.20.04
- Spec: TR-FMT-014
- Files: tests/PowerSharp.Tests/Lint/Formatting/FormattingLintFixVerificationTests.cs
- Done when: Every rule's suggested operations clear its positive fixture.
- Tests: The verification test itself.

### S10.21 — Limits, diagnostics and fuzzing

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.03, S10.04, S05.01, S05.02, S05.04, S36.06
- Spec: FR-FMT-058, FR-FMT-300..303, FR-FMT-305, TR-FMT-015
- Story: As a server operator, I want formatting parsing and processing bounded, linked images never fetched behind my back and the readers fuzzed, so that hostile files are safe.
- Acceptance criteria:
  1. Every limit of chapter 10 §8 is enforced with the stated outcome.
  2. Fuzz targets run nightly without crash, hang or unbounded allocation.

#### T10.21.01 — Limits and clamping

- Status: done
- Estimate: S
- Depends on: S05.02
- Spec: FR-FMT-300, FR-FMT-303, FR-FMT-305
- Files: src/PowerSharp/Formatting/FormattingLimits.cs
- Done when: The six limits exist with defaults and outcomes; out-of-range rendering parameters and non-finite colors clamp with `PS1007` while the model keeps declared values.
- Tests: tests/PowerSharp.Tests/Formatting/FormattingLimitTests.cs.

#### T10.21.02 — Diagnostic registration

- Status: done
- Estimate: XS
- Depends on: T05.01.01
- Spec: FR-FMT-301
- Files: eng/diagnostics/registry.json, docs/reference/codes.md
- Done when: `PS1001`–`PS1011` are registered with severities and remediation text.
- Tests: tests/PowerSharp.Tests/Formatting/FormattingDiagnosticsTests.cs.

#### T10.21.03 — Linked image resolution policy

- Status: done
- Estimate: S
- Depends on: S05.04, T10.01.05
- Spec: FR-FMT-058, FR-FMT-302
- Files: src/PowerSharp/Pictures/LinkedImageEmbedder.cs, src/PowerSharp.Rendering/Scene/Pictures/LinkedImages.cs
- Done when: Linked blips resolve only through the caller's `IResourceResolver`; the default performs no I/O and reports `PS1405`.
- Tests: tests/PowerSharp.Tests/Formatting/LinkedImageResolverTests.cs with a recording resolver.

#### T10.21.04 — Fuzz targets

- Status: done
- Estimate: S
- Depends on: S36.06, T10.03.05, T10.04.03
- Spec: TR-FMT-015
- Files: fuzz/PowerSharp.Fuzz/Targets/FormattingTarget.cs, fuzz/seeds/formatting/
- Done when: Structure-aware fuzzing of fill, line, effect, image-effect and 3D XML runs in the harness within time and allocation budgets.
- Tests: The fuzz harness smoke run in CI.

### S10.22 — Round-trip tests

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S10.05, T36.02.04, T36.02.06, T36.02.07, T36.02.09, S36.03, S36.05
- Spec: TR-FMT-001, TR-FMT-002, TR-FMT-011, TR-FMT-016
- Story: As the project owner, I want formatting proven lossless and correctly inherited on a real corpus, so that G1 holds for styling.
- Acceptance criteria:
  1. The formatting corpus round-trips with no semantic diff and validates against the schemas.
  2. Effective-chain conformance tests pass.

#### T10.22.01 — Formatting corpus

- Status: done
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-FMT-001
- Files: corpus/formatting/manifest.json, corpus/formatting/README.md
- Done when: Licensed files cover every element and attribute of chapter 10 section 5, including Microsoft 365 extensions, each tagged in the manifest.
- Tests: tests/PowerSharp.Conformance/Formatting/FormattingCorpusManifestTests.cs checks tag coverage.

#### T10.22.02 — Round-trip assertions

- Status: done
- Estimate: S
- Depends on: T10.22.01, S36.03
- Spec: TR-FMT-001
- Files: tests/PowerSharp.Conformance/Formatting/FormattingRoundTripTests.cs
- Done when: Every corpus file round-trips with no semantic diff in formatting elements.
- Tests: The conformance test itself.

#### T10.22.03 — Schema validation

- Status: done
- Estimate: S
- Depends on: T10.22.02, S36.05
- Spec: TR-FMT-016
- Files: tests/PowerSharp.Conformance/Formatting/FormattingSchemaTests.cs
- Done when: Written formatting XML validates against ECMA-376 and Office extension schemas.
- Tests: The conformance test itself.

#### T10.22.04 — Effective-chain conformance

- Status: todo
- Estimate: M
- Depends on: T10.05.07
- Spec: TR-FMT-002, TR-FMT-011
- Files: tests/PowerSharp.Conformance/Formatting/EffectiveFormattingTests.cs, corpus/formatting/inheritance/
- Done when: Team-made decks covering every chain level, style index range, empty effect list, group fill and background inheritance case produce the effective values recorded from PowerPoint.
- Tests: The conformance test itself.

### S10.23 — Visual tests

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S10.07, S10.08, T10.10.05, T10.10.07, T10.10.08, S36.04
- Spec: RR-FMT-039, TR-FMT-003, TR-FMT-004, TR-FMT-005, TR-FMT-006, TR-FMT-008
- Story: As the project owner, I want fills, lines and effects compared with PowerPoint renders, so that G3 holds for formatting.
- Acceptance criteria:
  1. Fills and lines reach SSIM ≥ 0.98 and effects ≥ 0.95 on the formatting reference decks.

#### T10.23.01 — Formatting reference decks

- Status: todo
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-FMT-003, TR-FMT-005, TR-FMT-006, TR-FMT-008
- Files: corpus/visual/formatting/gradients.pptx, corpus/visual/formatting/picture-fills.pptx, corpus/visual/formatting/lines.pptx, corpus/visual/formatting/effects.pptx, corpus/visual/formatting/README.md
- Done when: Team-made decks cover the combinations of TR-FMT-003, TR-FMT-005, TR-FMT-006 and TR-FMT-008, with PowerPoint reference renders captured on the reference runner.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Formatting/FormattingReferenceManifestTests.cs.

#### T10.23.02 — Gradient and pattern suite

- Status: todo
- Estimate: S
- Depends on: T10.23.01, T10.07.06
- Spec: TR-FMT-003, TR-FMT-004, RR-FMT-039
- Files: tests/PowerSharp.Rendering.Tests/Visual/Formatting/GradientPatternVisualTests.cs
- Done when: Gradients meet SSIM ≥ 0.98 and patterns ≥ 99% identical pixels at 96 DPI and SSIM ≥ 0.98 at 300 DPI.
- Tests: The visual test itself.

#### T10.23.03 — Picture fill and line suite

- Status: todo
- Estimate: S
- Depends on: T10.23.01
- Spec: TR-FMT-005, TR-FMT-006
- Files: tests/PowerSharp.Rendering.Tests/Visual/Formatting/PictureFillLineVisualTests.cs
- Done when: Picture fills and lines meet SSIM ≥ 0.98.
- Tests: The visual test itself.

#### T10.23.04 — Effects suite

- Status: todo
- Estimate: S
- Depends on: T10.23.01, T10.10.06
- Spec: TR-FMT-008
- Files: tests/PowerSharp.Rendering.Tests/Visual/Formatting/EffectVisualTests.cs
- Done when: Every effect parameter sweep meets SSIM ≥ 0.95.
- Tests: The visual test itself.

### S10.24 — Performance

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S10.07, S10.11
- Spec: NFR-FMT-001..006, NFR-FMT-008, TR-FMT-017
- Story: As a server developer, I want formatting resolution, paint construction and image effects within budget, so that rendering large decks stays fast.
- Acceptance criteria:
  1. NFR-FMT-001..006 and NFR-FMT-008 pass in the benchmark suite with trend storage.

#### T10.24.01 — Resolution benchmarks

- Status: done
- Estimate: S
- Depends on: T10.05.07
- Spec: NFR-FMT-001, NFR-FMT-006, TR-FMT-017
- Files: benchmarks/PowerSharp.Benchmarks/Formatting/FormatResolutionBenchmarks.cs
- Done when: Cached and uncached resolution times and per-shape reference overhead are measured with budget assertions.
- Tests: The benchmark job output.

#### T10.24.02 — Paint and stroke construction benchmarks

- Status: done
- Estimate: S
- Depends on: T10.09.03
- Spec: NFR-FMT-002, NFR-FMT-004, NFR-FMT-005, TR-FMT-017
- Files: benchmarks/PowerSharp.Benchmarks/Formatting/PaintConstructionBenchmarks.cs
- Done when: Building paints for 1,000 shapes, cache hit rates for tiles and dash arrays, and 10,000-segment dash and arrowhead generation are measured.
- Tests: The benchmark job output.

#### T10.24.03 — Image-effect benchmarks

- Status: done
- Estimate: S
- Depends on: T10.11.07
- Spec: NFR-FMT-003, TR-FMT-017
- Files: benchmarks/PowerSharp.Benchmarks/Formatting/ImageEffectBenchmarks.cs
- Done when: Each effect on a 4-megapixel image is measured single-threaded with SIMD.
- Tests: The benchmark job output.

#### T10.24.04 — 3D approximation benchmark

- Status: done
- Estimate: XS
- Depends on: T10.14.03
- Spec: NFR-FMT-008, TR-FMT-017
- Files: benchmarks/PowerSharp.Benchmarks/Formatting/ThreeDBenchmarks.cs
- Done when: Level A approximation of one shape at 300 DPI is measured.
- Tests: The benchmark job output.

#### T10.24.05 — Formatting budgets that are missed

- Status: done
- Priority: P1
- Estimate: L
- Depends on: T10.24.01, T10.24.02, T10.24.03, T10.24.04
- Spec: NFR-FMT-002, NFR-FMT-003, NFR-FMT-005, NFR-FMT-006, NFR-FMT-008
- Files: src/PowerSharp.Rendering, src/PowerSharp/Formatting
- Done when: The benchmarks of S10.24 are within budget. Measured on 2026-12-24 on an idle Apple M2 Max: no bytes per shape for shared references (budget 64), paints of 1,000 shapes 2.75 ms (5), the slowest of 16 image effects 29.5 ms (30), blur with sigma 20 107 ms (120), 3D approximation 2.55 to 2.93 ms (3).
- Tests: tests/PowerSharp.Tests/Benchmarks/ShapeBenchmarkTests.cs and tests/PowerSharp.Rendering.Tests/Benchmarks/FormattingBenchmarkTests.cs with the budgets on; the reference pictures stay the same.

### S10.25 — Documentation and samples

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S10.16, S10.07
- Spec: IR-FMT-010, FR-FMT-200, FR-FMT-400, FR-AIX-092
- Story: As a new user, I want guides and samples for fills, lines, effects, 3D and inheritance, so that I can style decks correctly.
- Acceptance criteria:
  1. Every public formatting type has XML documentation citing its ECMA-376 element.
  2. Samples build and run in CI.

#### T10.25.01 — API documentation remarks

- Status: done
- Estimate: S
- Depends on: T10.06.06
- Spec: IR-FMT-010
- Files: src/PowerSharp/Formatting/**/*.cs
- Done when: Every public member of the formatting namespaces has a summary and standards remarks.
- Tests: A documentation analyzer check in CI fails on missing summaries in the formatting namespaces.

#### T10.25.02 — Formatting and inheritance guide

- Status: done
- Estimate: S
- Depends on: T10.25.01
- Spec: FR-FMT-200
- Files: docs/guide/formatting.md
- Done when: The guide explains fill kinds, gradients, lines, effects, 3D, backgrounds and the inheritance chain with compiling examples.
- Tests: Code snippets are extracted and compiled by the docs build.

#### T10.25.03 — Samples

- Status: done
- Estimate: S
- Depends on: T10.25.02
- Spec: FR-FMT-410
- Files: samples/Formatting/StylingSample/Program.cs
- Done when: A sample styles shapes with gradients, patterns, picture fills, arrows, shadows and a background, and runs in CI producing a PPTX and a PNG.
- Tests: tests/PowerSharp.Conformance/Formatting/StylingSampleTests.cs runs the sample and validates the output with the round-trip harness; `powersharp-eng run-samples` compares what it prints.

#### T10.25.04 — Agent documentation

- Status: done
- Estimate: XS
- Depends on: T10.18.02
- Spec: FR-FMT-400, FR-AIX-092
- Files: docs/agents/operations/formatting.md
- Done when: Every formatting operation, value type, error code and lint rule is documented for agents with examples and included in `llms-full.txt`.
- Tests: The docs build checks that every operation schema has a documentation section.

### S10.26 — Formatting members and their file mapping

- Status: in-progress
- Milestone: M1
- Priority: P0
- Depends on: S10.01
- Spec: IR-FMT-002, IR-FMT-003, FR-FMT-003, SR-IMG-017, SR-FMT-038, FR-PPTX-106, SR-PPTX-041
- Story: As a developer or agent, I want lines, effects and 3D as members of the format of a shape, so that all formatting of a file can be read and changed.
- Acceptance criteria:
  1. `ShapeFormat` and `GroupFormat` have the members of chapter 10 §3.3.
  2. Formatting of shapes, connectors, pictures and groups is written in schema order.

#### T10.26.01 — Line, effect and 3D members of the formatting owners

- Status: done
- Estimate: S
- Depends on: T10.01.07, T10.02.01, T10.03.01, T10.04.02
- Spec: IR-FMT-002, IR-FMT-003
- Files: src/PowerSharp/Formatting/ShapeFormat.cs, src/PowerSharp/Formatting/GroupFormat.cs
- Done when: The declared members of chapter 10 §3.3 exist as journaled and cloned slots. Effective values and copying stay with T10.05.07 and T10.06.06.
- Tests: tests/PowerSharp.Tests/Formatting/ShapeFormatMembersTests.cs.

#### T10.26.02 — Formatting content of p:spPr and p:grpSpPr

- Status: done
- Estimate: M
- Depends on: T10.26.01, T09.05.04, T10.02.03, T10.03.02
- Spec: FR-FMT-003, SR-FMT-110, SR-FMT-111
- Files: src/PowerSharp/Formats/Pptx/DrawingML/ShapeFormatReader.cs, src/PowerSharp/Formats/Pptx/DrawingML/ShapeFormatWriter.cs, src/PowerSharp/Formats/Pptx/Pictures/PicWriter.cs
- Done when: Fill, line, effects, scene and shape 3D of shapes, connectors, pictures and groups map both ways in schema order through the seams of chapter 09.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/ShapeFormatMappingTests.cs.

#### T10.26.03 — Relationships in kept formatting content

- Status: done
- Estimate: S
- Depends on: T10.26.02
- Spec: SR-IMG-017, SR-FMT-038
- Files: src/PowerSharp/Formats/Pptx/Pictures/BlipWriter.cs, src/PowerSharp/Formats/Pptx/DrawingML/ShapeFormatWriter.cs
- Done when: Each kept raw element of fills, lines, effects, 3D and backgrounds is remapped on save, clone and import, and so is every image layer.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/KeptRelationshipTests.cs has one case for each writer and one with two layers.

#### T10.26.04 — Alternate content inside fills, lines and effects

- Status: done
- Estimate: M
- Depends on: T10.26.02, T21.23.04
- Spec: FR-PPTX-106, SR-PPTX-041, SR-FMT-038
- Files: src/PowerSharp.Packaging/Mce/MceXmlReader.cs, src/PowerSharp/Formats/Pptx/DrawingML/ShapeFormatReader.cs, src/PowerSharp/Formats/Pptx/DrawingML/ShapeFormatWriter.cs
- Done when: A fill, line, effect or 3D element that has alternate content among its modelled children is written back as it was while its value is unchanged; after an edit the model is written and PS2112 is reported.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DrawingML/InnerAlternateContentTests.cs has an unchanged and an edited case for each kind of element.
