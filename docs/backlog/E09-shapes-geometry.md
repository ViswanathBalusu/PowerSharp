# E09 — Shapes and geometry

- Status: todo
- Milestones: M1, M2, M6
- Priority: P0
- Spec: [09-shapes-geometry.md](../spec/09-shapes-geometry.md)
- Depends on: E01, E04, E05, E06, E07, E08, E21, E38
- Goal: Every shape kind lives in one shape-tree model with PowerPoint-exact transforms; all 187 preset geometries and 41 text warps evaluate exactly; custom geometry is editable; connectors, groups, z-order and alignment behave like PowerPoint; and agents can do all of it through operations, `DeckView` fields and lint.

## Scope

The shape tree and every shape kind's shell (identity, names, alternative text, decorative flag, locks, transforms), PPTX mapping of the shape tree, `mc:AlternateContent` shapes, duplicate-ID repair (`PS0902`), the preset geometry engine and text-warp geometry, custom geometry, connectors and rerouting, groups, z-order, alignment and distribution, shape editing and cloning, the shape AI surface, the geometry part of scene construction, and the Enhancements of chapter 09 (smart guides, smart connector routing, SVG path import, handle dragging). Fill, line, effects and 3D formatting are E10; text bodies are E11; picture, table, chart, SmartArt and media members are E13–E18; PPT and ODP mappings are E22 and E23; rasterization is E25.

## Exit criteria

1. Every P0 requirement of chapter 09 sections 4, 5, 7, 8 and 12 is implemented, with tests passing on Tier 1 RIDs.
2. All 187 presets and 41 text warps pass TR-SHP-001, TR-SHP-008 and TR-SHP-009.
3. The shape round-trip corpus has no semantic XML diffs, and PowerPoint opens every written file without repair.
4. Every operation of chapter 09 §12.3 has a published schema and tests, and every lint rule of §12.5 has positive and negative fixtures.
5. Performance budgets NFR-SHP-001..009 are met in the benchmark suite.

## Stories

### S09.01 — Shape tree model

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S01.04, S01.05, S04.01, S04.02, S07.01
- Spec: IR-SHP-001..002, IR-SHP-005, FR-SHP-001..012, FR-SHP-020..030, FR-SHP-041, FR-SHP-045
- Story: As a document-generation developer, I want one typed model for every shape kind with identity, names, alternative text and locks, so that I can build and inspect slides without touching XML.
- Acceptance criteria:
  1. Every kind of chapter 09 §3.3 has a model class and a `ShapeKind` value.
  2. IDs are unique per tree and never reused; inserting an attached shape throws `InvalidOperationException` naming the owner.
  3. Public API is baselined in `PublicAPI.Unshipped.txt` and documented.

#### T09.01.01 — Shape base class and ShapeKind

- Status: done
- Estimate: M
- Depends on: T01.04.01
- Spec: IR-SHP-001, FR-SHP-010
- Files: src/PowerSharp/Shapes/Shape.cs, src/PowerSharp/Shapes/ShapeKind.cs, src/PowerSharp/PublicAPI.Unshipped.txt
- Done when: `Shape` is abstract, marked `[ModelHierarchy]`, and exposes `Id`, `Kind`, `ParentGroup`, `Tree` and `ZIndex`; `ShapeKind` has the 22 values of FR-SHP-010; analyzer rule PSR001 accepts the hierarchy.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeModelTests.cs asserts the `ShapeKind` values, parent and tree propagation, and `ZIndex` after inserts and removals.

#### T09.01.02 — ShapeTree and ShapeCollection

- Status: done
- Estimate: M
- Depends on: T09.01.01, T01.04.02
- Spec: IR-SHP-002, FR-SHP-001, FR-SHP-003, FR-SHP-004, FR-SHP-011, FR-SHP-012, FR-SHP-008
- Files: src/PowerSharp/Shapes/ShapeTree.cs, src/PowerSharp/Shapes/ShapeCollection.cs
- Done when: Every slide-like part type from S07.01 owns one `ShapeTree`; `ShapeCollection` implements `IReadOnlyList<Shape>` with `Add`, `Insert`, `Remove`, `RemoveAt`, `Clear`, `Move` and `IndexOf`; `Descendants()` yields paint order; `FindById`, `FindByName` and `FindByAltText` search nested groups; moving a shape to another tree allocates a new ID; a new tree gets root ID 1, an empty name and an all-zero group transform.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeTreeTests.cs covers z-order after each mutation, paint order with three nested groups, the find methods, ID allocation on cross-tree moves, and the double-attach exception.

#### T09.01.03 — Non-visual properties

- Status: done
- Estimate: S
- Depends on: T09.01.01
- Spec: FR-SHP-020, FR-SHP-021, FR-SHP-022, FR-SHP-026, FR-SHP-027, FR-SHP-029
- Files: src/PowerSharp/Shapes/Shape.NonVisual.cs, src/PowerSharp/Shapes/BlackWhiteMode.cs
- Done when: `Name`, `AltText`, `AltTextTitle`, `IsHidden`, `IsPhoto`, `IsUserDrawn` and `BlackWhiteMode` (11 tokens plus `Unknown` keeping the raw token) exist; `null` and `""` are distinct for alternative text; U+0000 and `null` names are rejected; each setter increments the presentation version once.
- Tests: tests/PowerSharp.Tests/Shapes/NonVisualPropertyTests.cs asserts null/empty distinction, rejection cases, version increments and black-and-white token parsing.

#### T09.01.04 — Hyperlink slots on shapes

- Status: done
- Estimate: S
- Depends on: T09.01.01, S07.01, T07.07.01
- Spec: FR-SHP-025
- Files: src/PowerSharp/Shapes/Shape.Hyperlinks.cs
- Done when: `ClickAction` and `HoverAction` hold chapter 07 `Hyperlink` values; clearing sets `null`; cloning a shape remaps the hyperlink relationship targets.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeHyperlinkTests.cs covers set, clear, and relationship remapping on clone.

#### T09.01.05 — Decorative flag, creation ID and accessible name

- Status: done
- Estimate: S
- Depends on: T09.01.03
- Spec: FR-SHP-023, FR-SHP-024, FR-SHP-030
- Files: src/PowerSharp/Shapes/Shape.Accessibility.cs, src/PowerSharp/Shapes/CreationIdGenerator.cs
- Done when: `IsDecorative` is independent of alternative text in the typed API; `CreationIdGenerator` derives GUIDs from the presentation ID seed and the shape ID (same inputs give the same GUID); `GetAccessibleName()` applies the precedence title, alternative text, text summary, name.
- Tests: tests/PowerSharp.Tests/Shapes/AccessibilityPropertyTests.cs asserts GUID determinism across two runs, distinct GUIDs for distinct IDs, and each precedence step.

#### T09.01.06 — Lock flags and per-kind support

- Status: done
- Estimate: S
- Depends on: T09.01.01
- Spec: IR-SHP-005, FR-SHP-041, FR-SHP-045
- Files: src/PowerSharp/Shapes/ShapeLockFlags.cs, src/PowerSharp/Shapes/Shape.Locks.cs
- Done when: `ShapeLockFlags` has the 14 flags of chapter 09 §3.4; each kind's `SupportedLocks` matches SR-SHP-030..035; setting an unsupported flag throws `ArgumentException` naming the flag; no typed API consults locks.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeLockTests.cs checks the support matrix per kind and that `Crop` is accepted only by picture frames.

#### T09.01.07 — AutoShape, GroupShape and Connector classes

- Status: done
- Estimate: M
- Depends on: T09.01.02, T09.01.06
- Spec: IR-SHP-001, FR-SHP-002, FR-SHP-207
- Files: src/PowerSharp/Shapes/AutoShape.cs, src/PowerSharp/Shapes/GroupShape.cs, src/PowerSharp/Shapes/Connector.cs, src/PowerSharp/Shapes/ConnectionEnd.cs
- Done when: The three sealed classes exist with the members of chapter 09 §3.4 except the formatting, style and text-body slots (added by E10, E08 and E11 tasks); `ConnectionEnd` is a record struct; removing a group's last child through the API removes the group.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeKindClassTests.cs covers construction, `IsTextBox`, `UseBackgroundFill`, connector ends and empty-group removal.

#### T09.01.08 — Graphic frame, content part and unknown kinds

- Status: done
- Estimate: S
- Depends on: T09.01.01, T01.05.01
- Spec: FR-SHP-005, FR-SHP-006, FR-SHP-007, FR-SHP-009
- Files: src/PowerSharp/Shapes/GraphicFrame.cs, src/PowerSharp/Shapes/ContentPart.cs, src/PowerSharp/Shapes/UnknownShape.cs, src/PowerSharp/Shapes/AlternateContentInfo.cs
- Done when: Abstract `GraphicFrame` (with `GraphicDataUri`) and `ContentPart` (with `Target`) exist; `UnknownGraphicFrame`, `UnknownContentPart` and `UnknownShape` carry a `PreservedPayload`; `AlternateContentInfo` exposes the selected branch's required namespaces and the fallback kind.
- Tests: tests/PowerSharp.Tests/Shapes/UnknownShapeTests.cs checks that unknown kinds keep editable frames and names and expose their payloads.

### S09.02 — Shape tree PPTX mapping and transforms

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.01, S21.01, S21.02, S21.03, S06.03
- Spec: IR-SHP-003, IR-SHP-006, FR-SHP-050, FR-SHP-052..055, SR-SHP-001..009, SR-SHP-020..028, SR-SHP-030..036, SR-SHP-040..046, SR-SHP-070..075, SR-SHP-080, SR-SHP-083, IR-SHP-011, FR-SHP-008, FR-SHP-028, FR-SHP-040, FR-SHP-044
- Story: As a server developer, I want every shape tree in a PPTX file read and written losslessly with exact transforms, so that decks round-trip and later stages see correct positions.
- Acceptance criteria:
  1. Every shape element, non-visual property, lock and transform form in the corpus round-trips with no semantic XML diff.
  2. `mc:AlternateContent` shapes keep all branches; edits to names and transforms reach every branch.
  3. Slide-space transforms of nested, rotated, flipped and scaled groups match chapter 09 §6.2.

#### T09.02.01 — Transform value types

- Status: done
- Estimate: S
- Depends on: T09.01.01, S04.01
- Spec: IR-SHP-003, IR-SHP-006, FR-SHP-050, FR-SHP-052, IR-SHP-011
- Files: src/PowerSharp/Shapes/DeclaredTransform.cs, src/PowerSharp/Shapes/DeclaredGroupTransform.cs, src/PowerSharp/Shapes/ShapeFrame.cs
- Done when: `DeclaredTransform` and `DeclaredGroupTransform` keep every component nullable; `ShapeFrame` is a `readonly record struct` with `Center`, `Bounds` and `RotatedBounds`; effective rotation normalizes to [0, 21,600,000) while declared values stay as read; public frame setters validate `ST_Coordinate` and `ST_PositiveCoordinate` ranges, non-negative extents and finite values, throwing `ArgumentOutOfRangeException` with the parameter name.
- Tests: tests/PowerSharp.Tests/Shapes/TransformValueTests.cs covers nullability, normalization of negative and large angles, and rotated bounds at 0°, 30°, 90° and 135°.

#### T09.02.02 — Transform composition and group child mapping

- Status: done
- Estimate: M
- Depends on: T09.02.01
- Spec: FR-SHP-053, FR-SHP-054, FR-SHP-055
- Files: src/PowerSharp/Shapes/ShapeTransform.cs, src/PowerSharp/Shapes/TransformComposer.cs
- Done when: `GetLocalToSlideTransform` composes rigid matrices per chapter 09 §6.2 with group scale propagated into child frames (never into points); the local box size after scaling is exposed for geometry evaluation; zero child extents use scale 1 and report `PS0904`.
- Tests: tests/PowerSharp.Tests/Shapes/TransformComposerTests.cs asserts corner positions for 12 configurations (flips, 30° and 90° rotations, 2× and 0.5× non-uniform scale, three nesting levels) against hand-computed values, and that every composed matrix is rigid.

#### T09.02.03 — Shape-tree reader dispatch

- Status: done
- Estimate: M
- Depends on: T09.01.08, S21.01
- Spec: SR-SHP-001, SR-SHP-002, FR-SHP-002
- Files: src/PowerSharp/Formats/Pptx/Shapes/ShapeTreeReader.cs, src/PowerSharp/Formats/Pptx/Shapes/GraphicDataUriTable.cs
- Done when: The reader walks `p:spTree` with `XmlReader`, creates the class for each element per chapter 09 §3.3, delegates `a:graphicData` by URI to registered handlers (tables, charts, SmartArt, OLE, zoom, 3D models) and falls back to unknown kinds; the root's `nvGrpSpPr` and `grpSpPr` go to `RootProperties`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/ShapeTreeReaderTests.cs uses fixture XML containing every element kind and an unknown element and asserts the model classes and order.

#### T09.02.04 — Non-visual property and lock reader

- Status: done
- Estimate: M
- Depends on: T09.02.03, T09.01.05, T09.01.06
- Spec: SR-SHP-020, SR-SHP-021, SR-SHP-022, SR-SHP-023, SR-SHP-024, SR-SHP-025, SR-SHP-026, SR-SHP-027, SR-SHP-030..035, FR-SHP-028, FR-SHP-040
- Files: src/PowerSharp/Formats/Pptx/Shapes/NonVisualPropertiesReader.cs, src/PowerSharp/Formats/Pptx/Shapes/LockReader.cs
- Done when: `cNvPr` attributes and hyperlinks, `a16:creationId`, `adec:decorative`, `cNvSpPr@txBox`, `nvPr@isPhoto`/`@userDrawn`, `bwMode`, and all six lock elements map as specified; unknown extensions are preserved in order; `p:ph`, media and `custDataLst` children are delegated to their owners.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/NonVisualReaderTests.cs covers every attribute, absent versus empty `descr`, decorative `val="0"`, each lock attribute and preserved unknown extensions.

#### T09.02.05 — Transform reader

- Status: done
- Estimate: S
- Depends on: T09.02.01, T09.02.03
- Spec: SR-SHP-040, SR-SHP-041, SR-SHP-042, SR-SHP-043, SR-SHP-044, SR-SHP-046
- Files: src/PowerSharp/Formats/Pptx/Shapes/TransformReader.cs
- Done when: `a:xfrm`, `p:xfrm` and group `a:xfrm` (with `chOff`/`chExt`) map to declared transforms; absent and partial transforms report `PS0903`; out-of-range coordinates clamp with `PS0909`; unusual `rot` values are kept as read.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/TransformReaderTests.cs covers full, partial and absent forms, negative and over-range angles, and clamping.

#### T09.02.06 — AlternateContent shape reader

- Status: done
- Estimate: M
- Depends on: T09.02.03, S06.03
- Spec: SR-SHP-070, SR-SHP-075, FR-SHP-009
- Files: src/PowerSharp/Formats/Pptx/Shapes/AlternateContentShapeReader.cs
- Done when: The first `mc:Choice` whose `Requires` prefixes are all supported is modeled, else `mc:Fallback`; the whole element is preserved with its namespace context; `AlternateContentInfo` is populated; `mc:Ignorable` on shape elements is honoured.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/AlternateContentReaderTests.cs covers supported choice, unsupported choice with fallback, two choices of which the second is supported, and ignorable attributes.

#### T09.02.07 — Shape-tree writer

- Status: done
- Estimate: L
- Depends on: T09.02.04, T09.02.05, S21.02
- Spec: SR-SHP-003..009, SR-SHP-028, SR-SHP-036, SR-SHP-045, SR-SHP-080, SR-SHP-083, FR-SHP-008, FR-SHP-028, FR-SHP-040, FR-SHP-044
- Files: src/PowerSharp/Formats/Pptx/Shapes/ShapeTreeWriter.cs, src/PowerSharp/Formats/Pptx/Shapes/NonVisualPropertiesWriter.cs, src/PowerSharp/Formats/Pptx/Shapes/TransformWriter.cs, src/PowerSharp/Formats/Pptx/Shapes/LockWriter.cs
- Done when: Shapes are written in z-order with children in schema order; `cNvPr@name` is always written; defaults are omitted unless present on read; lock elements appear only when needed or read; transforms write both `a:off` and `a:ext`; rotation is omitted for kinds without rotation support unless read; the tree root's `nvGrpSpPr` and `grpSpPr` are preserved; unknown payloads and extensions re-emit byte-identically in order.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/ShapeTreeWriterTests.cs compares written XML of fixture models with expected XML and runs a read-write-read identity check on every fixture of T09.02.03.

#### T09.02.08 — AlternateContent writer

- Status: done
- Estimate: M
- Depends on: T09.02.06, T09.02.07
- Spec: SR-SHP-071, SR-SHP-072, SR-SHP-073, SR-SHP-074
- Files: src/PowerSharp/Formats/Pptx/Shapes/AlternateContentShapeWriter.cs, src/PowerSharp/Formats/Pptx/Shapes/IFallbackGenerator.cs
- Done when: Unmodified AlternateContent shapes re-emit verbatim; modified ones regenerate the selected branch, keep other choices, and call a registered `IFallbackGenerator` for the kind or keep the old fallback with `PS0905` once per save; name, alternative text, hidden, decorative and transform edits are patched into every branch.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/AlternateContentWriterTests.cs asserts verbatim output, branch-consistent edits, generator invocation and the stale-fallback diagnostic.

### S09.03 — Preset geometry engine

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.01, S04.01, S36.01
- Spec: IR-SHP-004, IR-SHP-007, FR-SHP-080..085, FR-SHP-087, FR-SHP-088, FR-SHP-091, FR-SHP-100..122, FR-SHP-130..137, FR-SHP-139, FR-SHP-140, FR-SHP-150..153, NFR-SHP-005, FR-SHP-154, TR-SHP-001, TR-SHP-002, TR-SHP-003, TR-SHP-009
- Story: As a rendering and editing developer, I want every preset shape and text warp evaluated exactly as ECMA-376 defines it, so that outlines, connection sites, handles and text areas match PowerPoint.
- Acceptance criteria:
  1. All 187 presets and 41 warps are generated from the ECMA-376 attachments and evaluate without diagnostics at the TR-SHP-001 sizes.
  2. Every operator and built-in guide behaves as chapter 09 §6.5 and §6.6 specify.
  3. Golden snapshots for all presets are reviewed and committed.

#### T09.03.01 — Definition generator, enums and token tables

- Status: done
- Estimate: L
- Depends on: T36.01.01
- Spec: IR-SHP-004, FR-SHP-081, FR-SHP-082, FR-SHP-091, FR-SHP-153, NFR-SHP-005, FR-SHP-080
- Files: tools/GeometryGen/GeometryGen.cs, src/PowerSharp/Shapes/Geometry/Generated/PresetShapeTable.g.cs, src/PowerSharp/Shapes/Geometry/Generated/PresetTextWarpTable.g.cs, src/PowerSharp/Shapes/Geometry/PresetShape.cs, src/PowerSharp/Shapes/Geometry/PresetTextWarp.cs, THIRD-PARTY-NOTICES.md
- Done when: `dotnet run tools/GeometryGen/GeometryGen.cs -- <presetShapeDefinitions.xml> <presetTextWarpDefinitions.xml>` regenerates both tables deterministically (byte-identical output for the same inputs, input SHA-256 recorded in the header); the generator exits non-zero on unknown guides, operators or commands; `PresetShape` (187 + `Unknown`) and `PresetTextWarp` (41 + `Unknown`) enums and token tables round-trip; the Ecma notice is in third-party notices; generated data adds ≤ 160 KB.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/GeometryGeneratorTests.cs runs the generator on a three-preset sample (golden output) and on invalid samples (each failure case); TokenTableTests.cs round-trips every token.

#### T09.03.02 — Guide formula parser and canonical writer

- Status: done
- Estimate: S
- Depends on: T09.03.01
- Spec: FR-SHP-100, FR-SHP-101, FR-SHP-122, TR-SHP-003
- Files: src/PowerSharp/Shapes/Geometry/GuideFormula.cs, src/PowerSharp/Shapes/Geometry/GeometryValue.cs
- Done when: `GuideFormula.Parse` accepts one to three signed-integer or name operands separated by spaces, rejects unknown operators, wrong arity and empty names with `FormatException` naming the token position; `ToString()` writes canonical single-space form; original text is kept for verbatim output.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/GuideFormulaParserTests.cs covers all 17 operators, extra whitespace, negative literals, each rejection case and canonical output.

#### T09.03.03 — Formula operators

- Status: done
- Estimate: M
- Depends on: T09.03.02
- Spec: FR-SHP-102..117, TR-SHP-002
- Files: src/PowerSharp/Shapes/Geometry/FormulaOperators.cs
- Done when: All 17 operators compute the values of chapter 09 §6.5 in double precision, including every listed edge case (division by zero, `at2 0 0`, negative `sqrt`, non-finite `tan`, `pin` with x > z).
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/FormulaOperatorTests.cs has typical-value and edge-case tests per operator (TR-SHP-002).

#### T09.03.04 — Evaluation pipeline and built-in guides

- Status: done
- Estimate: M
- Depends on: T09.03.03
- Spec: FR-SHP-118, FR-SHP-119, FR-SHP-120, FR-SHP-121
- Files: src/PowerSharp/Shapes/Geometry/GeometryEvaluator.cs, src/PowerSharp/Shapes/Geometry/BuiltInGuides.cs, src/PowerSharp/Shapes/Geometry/GuideProgram.cs
- Done when: Evaluation seeds the built-ins of chapter 09 §6.6, evaluates adjust values then guides in order using pooled buffers, reports self and forward references in custom geometry as `PS0907` with value 0, and lets custom guides shadow built-ins.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/EvaluationOrderTests.cs covers every built-in at three sizes, forward-reference and cycle handling, and shadowing (TR-SHP-003).

#### T09.03.05 — Path evaluation and arc conversion

- Status: done
- Estimate: M
- Depends on: T09.03.04
- Spec: FR-SHP-130, FR-SHP-131, FR-SHP-132, FR-SHP-133, FR-SHP-134, FR-SHP-139, FR-SHP-140
- Files: src/PowerSharp/Shapes/Geometry/PathEvaluator.cs, src/PowerSharp/Shapes/Geometry/ArcConverter.cs, src/PowerSharp/Shapes/Geometry/EvaluatedGeometry.cs
- Done when: Paths scale by `w`/`h`, commands become segments, `arcTo` follows chapter 09 §6.7 with geometric angles and ≤ 90° cubic pieces, full-turn and zero-radius cases work, non-finite paths are dropped with `PS0910`, and path bounds include Bézier extrema.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/PathEvaluatorTests.cs checks arc end points against closed-form ellipse points for 24 start/swing combinations and three radius ratios, full-turn sweeps, zero radii, path scaling and tight bounds.

#### T09.03.06 — Adjust values and adjustment metadata

- Status: done
- Estimate: S
- Depends on: T09.03.04
- Spec: FR-SHP-083, FR-SHP-084, FR-SHP-085, FR-SHP-088
- Files: src/PowerSharp/Shapes/Geometry/PresetGeometry.cs, src/PowerSharp/Shapes/Geometry/AdjustmentInfo.cs
- Done when: Declared adjust values override defaults by name, unknown names are kept and ignored, out-of-range values are limited only by the preset's `pin` guides, `DescribeAdjustments` reports default, value, limits from the bound handle and unit, and changing the preset resets adjustments unless values are supplied.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/AdjustValueTests.cs covers override, unknown names, out-of-range values for `roundRect` and `rightArrow`, limits reporting and preset change.

#### T09.03.07 — Connection sites, handles and text rectangle

- Status: done
- Estimate: S
- Depends on: T09.03.05
- Spec: FR-SHP-135, FR-SHP-136, FR-SHP-137, IR-SHP-007, TR-SHP-001
- Files: src/PowerSharp/Shapes/Geometry/SiteEvaluator.cs, src/PowerSharp/Shapes/Geometry/HandleEvaluator.cs
- Done when: Sites evaluate to local points and outward directions in list order, handles to positions with bound guides and evaluated limits, the text rectangle defaults to the full shape and is normalized; `GeometryEvaluator.Evaluate` returns all of them in one immutable result.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/SiteHandleTextRectTests.cs checks sites of `rect`, `ellipse` and `rightArrow`, handle limits of `roundRect` and the text rectangles of `ellipse` and `flowChartDecision` against values computed from the definitions; tests/PowerSharp.Tests/Shapes/Geometry/PresetGoldenTests.cs evaluates every preset at the four sizes of TR-SHP-001 with default, minimum and maximum handle values against reviewed snapshots.

#### T09.03.08 — Preset text-warp evaluation

- Status: done
- Estimate: M
- Depends on: T09.03.05
- Spec: FR-SHP-150, FR-SHP-151, FR-SHP-152, FR-SHP-154, TR-SHP-009
- Files: src/PowerSharp/Shapes/Geometry/TextWarpEvaluator.cs, src/PowerSharp/Shapes/Geometry/EvaluatedTextWarp.cs
- Done when: `EvaluateWarp` returns the envelope paths of all 41 warps in text-box local space for given adjust values, with adjust handling identical to presets; `PresetTextWarp` and the evaluated envelopes are the types that chapter 11 attaches to `a:bodyPr/a:prstTxWarp`.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/TextWarpTests.cs evaluates every warp at three sizes and at adjust extremes against reviewed snapshots (TR-SHP-009).

### S09.04 — Custom geometry

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.02, S09.03
- Spec: IR-SHP-008, FR-SHP-160..164, FR-SHP-167, SR-SHP-052..060, TR-SHP-003
- Story: As a developer drawing freeform shapes, I want custom geometry I can read, build and edit with typed coordinates, so that any outline can be created and survives a round trip.
- Acceptance criteria:
  1. Every `a:custGeom` in the corpus round-trips with no semantic diff.
  2. Geometry built with `CustomGeometryBuilder` opens in PowerPoint and renders the same outline.
  3. Invalid geometry is rejected by the builder with the path and command index.

#### T09.04.01 — Custom geometry records and validation

- Status: done
- Estimate: S
- Depends on: T09.03.02
- Spec: FR-SHP-160, FR-SHP-162
- Files: src/PowerSharp/Shapes/Geometry/CustomGeometry.cs, src/PowerSharp/Shapes/Geometry/PathCommand.cs, src/PowerSharp/Shapes/Geometry/AdjustHandle.cs, src/PowerSharp/Shapes/Geometry/ConnectionSite.cs
- Done when: The records of chapter 09 §3.5 exist with value equality; validation rejects commands with missing points, negative path extents and non-finite literals, naming the path and command index.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/CustomGeometryModelTests.cs covers equality, sharing between shapes and each validation failure.

#### T09.04.02 — custGeom reader

- Status: done
- Estimate: M
- Depends on: T09.04.01, T09.02.03
- Spec: SR-SHP-052, SR-SHP-053, SR-SHP-054, SR-SHP-055, SR-SHP-056, SR-SHP-057, SR-SHP-058, SR-SHP-059, TR-SHP-003
- Files: src/PowerSharp/Formats/Pptx/Shapes/CustomGeometryReader.cs
- Done when: All `a:custGeom` children map to the model, original formula text is kept, literals and guide references are distinguished in every `ST_AdjCoordinate`/`ST_AdjAngle` attribute, and malformed content reports `PS0907` while the rest of the shape loads.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/CustomGeometryReaderTests.cs covers every element and attribute, guide references in points and arcs, and the malformed cases of TR-SHP-003 (unknown operators, wrong arity, unknown guides, forward references, cycles, out-of-range literals).

#### T09.04.03 — custGeom writer

- Status: done
- Estimate: S
- Depends on: T09.04.02
- Spec: SR-SHP-052, SR-SHP-053, SR-SHP-058, SR-SHP-059, SR-SHP-060
- Files: src/PowerSharp/Formats/Pptx/Shapes/CustomGeometryWriter.cs
- Done when: Custom geometry is written in schema order, unchanged formula text is verbatim, path attributes are omitted at defaults unless read, and API-built geometry uses the PowerPoint form with empty lists and `a:rect l="l" t="t" r="r" b="b"`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/CustomGeometryWriterTests.cs compares output with expected XML and checks read-write-read identity on the reader fixtures.

#### T09.04.04 — CustomGeometryBuilder

- Status: done
- Estimate: S
- Depends on: T09.04.01
- Spec: IR-SHP-008, FR-SHP-162, FR-SHP-163, FR-SHP-167
- Files: src/PowerSharp/Shapes/Geometry/CustomGeometryBuilder.cs
- Done when: The fluent builder of chapter 09 §3.5 builds paths from `Length` and `Angle` values, sets `w`/`h` when a path size is given, adds connection sites and a text rectangle, and `Build()` validates.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/CustomGeometryBuilderTests.cs builds a star, a rounded tab and an open polyline and asserts the evaluated segments and sites.

#### T09.04.05 — Geometry editing methods

- Status: done
- Estimate: S
- Depends on: T09.04.01
- Spec: FR-SHP-164
- Files: src/PowerSharp/Shapes/Geometry/CustomGeometry.Editing.cs
- Done when: `WithPath`, `WithoutPath`, `WithCommand`, `WithoutCommand`, `WithInsertedCommand` and `WithGuide` return new geometry with the change applied and validated, leaving the original untouched.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/CustomGeometryEditingTests.cs covers each method, index validation and immutability of the source.

#### T09.04.06 — Custom geometry evaluation conformance

- Status: done
- Estimate: S
- Depends on: T09.04.02, T09.03.07
- Spec: FR-SHP-161, FR-SHP-120
- Files: src/PowerSharp/Shapes/Geometry/GeometryEvaluator.cs
- Done when: Custom geometry from the corpus evaluates through the same pipeline as presets; guides with forward references or cycles evaluate to 0 with `PS0907` and the remaining paths render.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/CustomGeometryEvaluationTests.cs evaluates 20 corpus freeforms against reviewed snapshots and the diagnostic cases.

### S09.05 — Preset geometry PPTX mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.02, S09.03
- Spec: SR-SHP-050, SR-SHP-051, SR-SHP-061, FR-SHP-083, FR-SHP-087
- Story: As a server developer, I want preset geometry and adjust values read and written exactly, so that shapes keep their outlines through a round trip.
- Acceptance criteria:
  1. Every preset token in the corpus maps to its `PresetShape` member and back.
  2. Unknown tokens survive a round trip and render as rectangles.

#### T09.05.01 — prstGeom reader

- Status: done
- Estimate: S
- Depends on: T09.03.01, T09.02.03
- Spec: SR-SHP-050, SR-SHP-051
- Files: src/PowerSharp/Formats/Pptx/Shapes/PresetGeometryReader.cs
- Done when: `a:prstGeom@prst` maps through the token table and `a:avLst/a:gd` entries become declared adjustments; non-`val` formulas are evaluated with built-ins only and kept verbatim.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/PresetGeometryReaderTests.cs covers all 187 tokens, declared and absent `avLst`, and a non-`val` adjust formula.

#### T09.05.02 — prstGeom writer

- Status: done
- Estimate: XS
- Depends on: T09.05.01
- Spec: SR-SHP-050, SR-SHP-051
- Files: src/PowerSharp/Formats/Pptx/Shapes/PresetGeometryWriter.cs
- Done when: Presets are written with an `a:avLst` holding only declared adjustments, values set through the API are written as `val N`, and verbatim formulas are kept for unchanged ones.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/PresetGeometryWriterTests.cs compares output XML for default, adjusted and verbatim cases.

#### T09.05.03 — Unknown preset tokens

- Status: done
- Estimate: XS
- Depends on: T09.05.01
- Spec: FR-SHP-087
- Files: src/PowerSharp/Formats/Pptx/Shapes/PresetGeometryReader.cs, src/PowerSharp/Shapes/Geometry/PresetGeometry.cs
- Done when: An unknown token yields `PresetShape.Unknown` with `RawToken`, reports `PS0906`, evaluates as `rect`, and is written back unchanged.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/UnknownPresetTests.cs round-trips `prst="futureShape"` and checks the evaluated outline.

#### T09.05.04 — Geometry on connectors and pictures

- Status: done
- Estimate: XS
- Depends on: T09.05.02, T09.04.03
- Spec: SR-SHP-061
- Files: src/PowerSharp/Formats/Pptx/Shapes/GeometryMapping.cs
- Done when: `p:cxnSp` and `p:pic` `spPr` geometry uses the same reader and writer, and `p:graphicFrame` never receives geometry.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/GeometryMappingTests.cs round-trips a bent connector and a picture cropped to `ellipse`.

### S09.06 — Effective frames, geometry inheritance and bounds

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.02, S09.03, S07.02, S01.06
- Spec: IR-SHP-009, FR-SHP-051, FR-SHP-056, FR-SHP-058, FR-SHP-059, FR-SHP-060, FR-SHP-061
- Story: As an editing developer, I want effective positions, sizes and outlines that follow the placeholder chain, so that what I read matches what PowerPoint shows.
- Acceptance criteria:
  1. Placeholder shapes without `a:xfrm` report the layout or master frame with the correct source level.
  2. Bounds of rotated shapes inside rotated groups are correct to 1 EMU.

#### T09.06.01 — Effective frame resolution

- Status: done
- Estimate: M
- Depends on: T09.02.01, T01.06.01
- Spec: IR-SHP-009, FR-SHP-051
- Files: src/PowerSharp/Shapes/Effective/EffectiveFrameResolver.cs
- Done when: `GetEffectiveFrame` resolves offset, extent, rotation and each flip independently from the shape, layout placeholder and master placeholder (S07.02 matching), then defaults, returning `EffectiveValue<ShapeFrame>` with the source level; results are cached by the version-stamped cache. `Shape.GetLocalToSlideTransform()` wraps `TransformComposer` (T09.02.02) with a frame source over `GetEffectiveFrame`.
- Tests: tests/PowerSharp.Tests/Shapes/Effective/EffectiveFrameTests.cs covers each level as the source, partial transforms at two levels and cache invalidation after a mutation.

#### T09.06.02 — Effective geometry inheritance

- Status: done
- Estimate: S
- Depends on: T09.06.01, T09.05.01
- Spec: FR-SHP-061
- Files: src/PowerSharp/Shapes/Effective/EffectiveGeometryResolver.cs
- Done when: Placeholders inherit geometry as one unit through the chain and default to `rect`; non-placeholder auto shapes without geometry resolve to `rect`.
- Tests: tests/PowerSharp.Tests/Shapes/Effective/EffectiveGeometryTests.cs covers inherited `roundRect` from a layout, master-level geometry and the default.

#### T09.06.03 — Placeholder transform override

- Status: done
- Estimate: S
- Depends on: T09.06.01
- Spec: FR-SHP-058
- Files: src/PowerSharp/Shapes/Shape.Transform.cs
- Done when: Setting any part of a placeholder's transform writes a full declared transform whose other components come from the effective frame, so position and size stop inheriting together.
- Tests: tests/PowerSharp.Tests/Shapes/PlaceholderTransformTests.cs moves an inheriting title placeholder and asserts the written `a:xfrm`.

#### T09.06.04 — Slide bounds

- Status: done
- Estimate: S
- Depends on: T09.02.02, T09.03.05
- Spec: FR-SHP-056
- Files: src/PowerSharp/Shapes/ShapeBounds.cs, src/PowerSharp/Shapes/IVisualExtentProvider.cs
- Done when: `GetSlideBounds` returns `Frame`, `RotatedFrame` and `Visual` bounds per chapter 09 §6.3; visual extents come from an `IVisualExtentProvider` registered by E10 (lines, arrowheads, effects) and default to zero without it.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeBoundsTests.cs checks all three kinds for rotated shapes in rotated groups and a fake extent provider.

#### T09.06.05 — Group resize and rotation support by kind

- Status: done
- Estimate: S
- Depends on: T09.06.01
- Spec: FR-SHP-059, FR-SHP-060
- Files: src/PowerSharp/Shapes/GroupShape.Resize.cs, src/PowerSharp/Shapes/RotationSupport.cs
- Done when: Setting a group's frame changes only its offset and extent; `RotationSupport.Supports(ShapeKind)` implements the table of chapter 09 §6.17 and is used by the writer and renderer.
- Tests: tests/PowerSharp.Tests/Shapes/GroupResizeTests.cs asserts children's slide positions after a 2× group resize and the support table values.

### S09.07 — Shape identity and duplicate-ID repair

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.02, S05.01
- Spec: FR-SHP-270..275, SR-SHP-081, SR-SHP-082, FR-SHP-271, FR-SHP-273, FR-SHP-274
- Story: As an agent developer, I want every shape to have a unique, stable ID even in damaged files, so that refs like `slide:257/shape:12` always resolve to one shape.
- Acceptance criteria:
  1. Files with duplicate IDs load with `PS0902` per renumbered shape, and references keep pointing at the first occurrence.
  2. Written files never contain duplicate IDs and open in PowerPoint without repair.

#### T09.07.01 — Per-tree ID allocation

- Status: done
- Estimate: S
- Depends on: T01.04.02, T09.01.02
- Spec: FR-SHP-274, FR-SHP-275
- Files: src/PowerSharp/Shapes/ShapeIdAllocator.cs
- Done when: Each tree reserves read IDs, allocates increasing IDs above its maximum, never allocates 0 or values above 2,147,483,647, and never reuses released IDs within the presentation's lifetime.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeIdAllocatorTests.cs covers reservation, ordering, the upper bound and no reuse after deletion.

#### T09.07.02 — Duplicate detection and renumbering

- Status: done
- Estimate: M
- Depends on: T09.07.01, T09.02.06, T05.01.01
- Spec: FR-SHP-270, FR-SHP-271
- Files: src/PowerSharp/Formats/Pptx/Shapes/DuplicateIdRepair.cs
- Done when: The algorithm of chapter 09 §6.14 runs after a tree is read, treats AlternateContent branch IDs as aliases, renumbers later duplicates above the maximum, rewrites the ID in every branch, and reports `PS0902` with part, old ID, new ID and name. IDs are final before shapes attach to the tree: a scan of the whole tree finds the maximum first, because `ShapeTree.AssignId` renumbers a duplicate on arrival from the highest ID seen so far, which can collide with an ID declared later (found by T38.01.06).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/DuplicateIdRepairTests.cs uses fixtures with duplicates at root level, in nested groups and across AlternateContent branches (TR-SHP-007).

#### T09.07.03 — Reference stability after repair

- Status: done
- Estimate: S
- Depends on: T09.07.02
- Spec: FR-SHP-272
- Files: src/PowerSharp/Formats/Pptx/Shapes/DuplicateIdRepair.cs
- Done when: Connector ends, animation targets and comment anchors that use a duplicated ID still resolve to the first occurrence after repair.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/DuplicateIdReferenceTests.cs checks a connector and an animation target pointing at a duplicated ID.

#### T09.07.04 — Writer uniqueness guard

- Status: done
- Estimate: XS
- Depends on: T09.07.01, T09.02.07
- Spec: FR-SHP-273, SR-SHP-081
- Files: src/PowerSharp/Formats/Pptx/Shapes/ShapeTreeWriter.cs
- Done when: The writer asserts uniqueness per tree before writing and throws `InvalidOperationException` naming the part and ID if the model invariant was ever broken.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/WriterUniquenessTests.cs forces a duplicate through an internal test hook and expects the exception.

#### T09.07.05 — PowerPoint verification of repaired files

- Status: todo
- Estimate: S
- Depends on: T09.07.03, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: SR-SHP-082
- Files: corpus/shapes/duplicate-ids/README.md, tests/PowerSharp.Conformance/Shapes/DuplicateIdConformanceTests.cs
- Done when: Repaired corpus files open in PowerPoint (Windows runner) without the repair prompt, recorded in the corpus manifest.
- Tests: tests/PowerSharp.Conformance/Shapes/DuplicateIdConformanceTests.cs runs the repair over the corpus and checks uniqueness; the PowerPoint check is recorded as a manual step in the corpus README.

#### T09.07.06 — IDs inside unmodelled shapes

- Status: done
- Estimate: S
- Depends on: T09.07.04
- Spec: FR-SHP-271, FR-SHP-273, FR-SHP-274
- Files: src/PowerSharp/Formats/Pptx/Shapes/DuplicateIdRepair.cs, src/PowerSharp/Formats/Pptx/Shapes/ShapeTreeWriter.cs
- Done when: Raw identifiers in kept shapes count for the maximum, the repair and the check of the writer, and an unknown shape keeps the same model identifier on every read.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/UnmodelledShapeIdTests.cs.

### S09.08 — Shape editing API

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: T09.06.03, T09.07.03, T08.01.07
- Spec: FR-SHP-186, FR-SHP-250..259
- Story: As a document-generation developer, I want to add, remove, clone and move shapes with PowerPoint's defaults, so that generated slides look like hand-made ones.
- Acceptance criteria:
  1. Shapes added through the API match PowerPoint's default names and styles for the active theme.
  2. Cloning keeps rendering identical and never produces duplicate IDs.
  3. Removing a shape leaves no dangling connectors or animations.

#### T09.08.01 — AddAutoShape and InsertAutoShape

- Status: done
- Estimate: S
- Depends on: T09.07.01, T09.05.01
- Spec: FR-SHP-250, FR-SHP-256, FR-SHP-257
- Files: src/PowerSharp/Shapes/ShapeCollection.Add.cs
- Done when: Both methods create a `p:sp` with preset, bounds, new ID, default name and default style (T09.08.04), increment the version exactly once, and never create placeholders on layouts or masters.
- Tests: tests/PowerSharp.Tests/Shapes/AddShapeTests.cs checks IDs, z positions, version increments and layout/master behaviour.

#### T09.08.02 — AddTextBox with initial text

- Status: done
- Estimate: S
- Depends on: T09.08.01, S11.01
- Spec: FR-SHP-251, FR-SHP-258
- Files: src/PowerSharp/Shapes/ShapeCollection.Add.cs
- Done when: `AddTextBox` creates a `txBox="1"` shape with `rect`, no fill, no line and the text-box defaults, and optional initial text is applied through the chapter 11 text model.
- Tests: tests/PowerSharp.Tests/Shapes/AddTextBoxTests.cs asserts the defaults and the created paragraphs.

#### T09.08.03 — AddLine

- Status: done
- Estimate: S
- Depends on: T09.08.01, T09.02.02
- Spec: FR-SHP-252
- Files: src/PowerSharp/Shapes/ShapeCollection.Add.cs
- Done when: `AddLine` creates a `p:cxnSp` with the `line` preset whose frame and flips map start and end to the given points in all four quadrants.
- Tests: tests/PowerSharp.Tests/Shapes/AddLineTests.cs checks evaluated start and end points for lines drawn in each direction.

#### T09.08.04 — Default names and object defaults

- Status: done
- Estimate: M
- Depends on: T09.08.01, S08.01
- Spec: FR-SHP-250, FR-SHP-251, FR-SHP-252
- Files: src/PowerSharp/Shapes/ShapeDefaults.cs, src/PowerSharp/Shapes/ShapeNamingOptions.cs, src/PowerSharp/Shapes/Geometry/PresetDisplayNames.cs
- Done when: New shapes are named `"<display name> <id − 1>"`; the theme's `spDef`, `lnDef` and `txDef` object defaults apply without transform and geometry; otherwise the team-authored built-in defaults of chapter 09 §6.16 apply.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeDefaultsTests.cs covers a theme with object defaults, a theme without, and custom naming options.

#### T09.08.05 — Remove with dependent cleanup

- Status: done
- Estimate: S
- Depends on: T09.08.01, T09.01.07
- Spec: FR-SHP-255, FR-SHP-186
- Files: src/PowerSharp/Shapes/ShapeCollection.Remove.cs, src/PowerSharp/Shapes/IShapeRemovalListener.cs
- Done when: Removing a shape drops its payloads, detaches connector ends that reference it (keeping their geometry), and notifies registered `IShapeRemovalListener` instances (used by E20 to remove animations).
- Tests: tests/PowerSharp.Tests/Shapes/RemoveShapeTests.cs checks connector detachment and listener notification for nested shapes.

#### T09.08.06 — Clone within a presentation

- Status: done
- Estimate: M
- Depends on: T09.08.05, T01.05.02, T11.29.02, T09.28.01, T09.28.02
- Spec: FR-SHP-253
- Files: src/PowerSharp/Shapes/ShapeCloner.cs
- Done when: `InsertClone` deep-copies a shape with descendants per chapter 09 §6.15: new IDs depth-first, names kept, relationships remapped, images deduplicated, internal connector ends rewritten and external ones detached, new creation IDs.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeClonerTests.cs clones a group containing two connected shapes and a picture and asserts IDs, connector ends and blob deduplication.

#### T09.08.07 — Cross-presentation shape import

- Status: done
- Estimate: M
- Depends on: T09.08.06, S07.01
- Spec: FR-SHP-254
- Files: src/PowerSharp/Shapes/ShapeImporter.cs
- Done when: Shapes copied into another presentation go through the importer with theme, layout, image and media remapping and the clone rules.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeImporterTests.cs imports a themed shape and a picture into a deck with a different theme and checks remapped references.

#### T09.08.08 — Move between parents keeping position

- Status: done
- Estimate: S
- Depends on: T09.02.02, T09.08.05
- Spec: FR-SHP-012, FR-SHP-259
- Files: src/PowerSharp/Shapes/Shape.MoveTo.cs
- Done when: `Shape.MoveTo(target, index)` moves a shape into or out of groups while keeping its slide-space position, rotation and flips, and keeps the ID within the same tree.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeMoveToTests.cs moves a rotated shape into a flipped, scaled group and back and compares slide-space corners.

### S09.09 — Groups

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.06, S09.08
- Spec: FR-SHP-200..208, FR-SHP-302, IR-SHP-010
- Story: As a slide author, I want to group and ungroup shapes without anything moving, so that I can organise content freely.
- Acceptance criteria:
  1. Group followed by ungroup leaves every shape's rendering unchanged.
  2. Ungrouping rotated, flipped and scaled groups reproduces PowerPoint's child frames.

#### T09.09.01 — Group creation

- Status: done
- Estimate: S
- Depends on: T09.06.04
- Spec: FR-SHP-200, FR-SHP-201, FR-SHP-202, FR-SHP-208, IR-SHP-010
- Files: src/PowerSharp/Shapes/ShapeTree.Group.cs
- Done when: `Group` builds the frame from the union of rotated bounds, places the group at the frontmost member's z position, keeps child order and IDs, and rejects placeholders, mixed parents and mixed trees; arrangement members live on `ShapeTree`, `ShapeCollection` or `Connector` and run through the shared operations engine.
- Tests: tests/PowerSharp.Tests/Shapes/GroupTests.cs covers frame computation, z position and each rejection.

#### T09.09.02 — Ungroup transform composition

- Status: done
- Estimate: M
- Depends on: T09.09.01, T09.02.02
- Spec: FR-SHP-203
- Files: src/PowerSharp/Shapes/ShapeTree.Ungroup.cs
- Done when: Children get new frames, flips and rotations per chapter 09 §6.11 (rotation Θ ± θ depending on the group's flip count) and child groups keep their child space.
- Tests: tests/PowerSharp.Tests/Shapes/UngroupTests.cs ungroups 16 configurations (each flip combination × 0° and 30° group rotation × uniform and non-uniform scale) and compares slide-space corners before and after.

#### T09.09.03 — Ungroup property handling

- Status: done
- Estimate: S
- Depends on: T09.09.02, S10.05
- Spec: FR-SHP-204
- Files: src/PowerSharp/Shapes/ShapeTree.Ungroup.cs
- Done when: Children using `grpFill` receive the group's effective fill; group effects, 3D, hyperlinks and animations targeting the group are dropped and listed in the returned `UngroupResult`.
- Tests: tests/PowerSharp.Tests/Shapes/UngroupPropertyTests.cs ungroups a group with a gradient fill, a shadow and an animation and checks the result list.

#### T09.09.04 — RecalculateBounds

- Status: done
- Estimate: S
- Depends on: T09.09.01
- Spec: FR-SHP-205
- Files: src/PowerSharp/Shapes/GroupShape.Bounds.cs
- Done when: `RecalculateBounds` resets the frame and child space to the children's union in rotated and flipped groups without moving any child on the slide.
- Tests: tests/PowerSharp.Tests/Shapes/RecalculateBoundsTests.cs moves a child outside a rotated group, recalculates and compares slide-space corners.

#### T09.09.05 — Nesting depth handling

- Status: done
- Estimate: S
- Depends on: T09.09.01, T09.02.03
- Spec: FR-SHP-206, FR-SHP-302
- Files: src/PowerSharp/Formats/Pptx/Shapes/ShapeTreeReader.cs
- Done when: Content deeper than `MaxGroupDepth` is kept as an opaque payload of the deepest modeled group, reported `PS0911`, and re-emitted unchanged.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/GroupDepthTests.cs reads a 40-level fixture with the default limit and checks round-trip identity.

### S09.10 — Z-order

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.06
- Spec: FR-SHP-220..224, IR-SHP-010
- Story: As a slide author, I want bring-forward and send-backward to behave like PowerPoint, so that layering changes are visible immediately.
- Acceptance criteria:
  1. The four z-order commands match PowerPoint results on the z-order fixtures.

#### T09.10.01 — Front, back and move

- Status: done
- Estimate: XS
- Depends on: T09.01.02
- Spec: FR-SHP-220, FR-SHP-224, IR-SHP-010
- Files: src/PowerSharp/Shapes/ShapeCollection.ZOrder.cs
- Done when: `BringToFront`, `SendToBack` and `Move` on `ShapeCollection` reorder within the parent through the shared operations engine without changing IDs or animation targets.
- Tests: tests/PowerSharp.Tests/Shapes/ZOrderTests.cs checks resulting orders and unchanged IDs.

#### T09.10.02 — Overlap-aware stepping

- Status: done
- Estimate: S
- Depends on: T09.10.01, T09.06.04
- Spec: FR-SHP-221, FR-SHP-222
- Files: src/PowerSharp/Shapes/ShapeCollection.ZOrder.cs
- Done when: `BringForward` and `SendBackward` implement `NextOverlapping` (chapter 09 §6.12) and `OnePosition`.
- Tests: tests/PowerSharp.Tests/Shapes/ZOrderSteppingTests.cs covers overlapping, non-overlapping and rotated siblings for both modes.

#### T09.10.03 — Multi-shape z-order

- Status: done
- Estimate: XS
- Depends on: T09.10.02
- Spec: FR-SHP-223
- Files: src/PowerSharp/Shapes/ShapeCollection.ZOrder.cs
- Done when: Moving several shapes in any direction keeps their relative order.
- Tests: tests/PowerSharp.Tests/Shapes/MultiShapeZOrderTests.cs moves three interleaved shapes to the front and backward and checks order.

### S09.11 — Connectors

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.03, S09.06, S09.08
- Spec: FR-SHP-180..188, FR-SHP-191, FR-SHP-192, IR-SHP-010
- Story: As a diagram author, I want connectors that attach to connection sites and follow shapes like in PowerPoint, so that flowcharts stay connected when edited.
- Acceptance criteria:
  1. Connectors created by the API open in PowerPoint attached to the right sites.
  2. Moving a connected shape updates the connector the way PowerPoint does.
  3. Rerouting agrees with PowerPoint on at least 90% of the reroute corpus.

#### T09.11.01 — Connection end resolution

- Status: done
- Estimate: S
- Depends on: T09.03.07, T09.02.02
- Spec: FR-SHP-180, FR-SHP-181, FR-SHP-182, FR-SHP-188
- Files: src/PowerSharp/Shapes/Connectors/ConnectionResolver.cs
- Done when: Ends resolve to slide-space points and outward directions for any shape with sites, including shapes in groups; missing shapes or sites report `PS0908` and count as unattached.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/ConnectionResolverTests.cs covers rotated, flipped and grouped targets and the missing cases.

#### T09.11.02 — Straight connector geometry

- Status: done
- Estimate: XS
- Depends on: T09.11.01
- Spec: FR-SHP-183
- Files: src/PowerSharp/Shapes/Connectors/StraightRouter.cs
- Done when: Straight routes produce `straightConnector1` frames with flips mapping start and end exactly.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/StraightRouterTests.cs checks four quadrants and zero-length axes.

#### T09.11.03 — Elbow topology selection

- Status: done
- Estimate: M
- Depends on: T09.11.01
- Spec: FR-SHP-183
- Files: src/PowerSharp/Shapes/Connectors/ElbowTopology.cs
- Done when: The five cases of the chapter 09 §6.9 table produce orthogonal routes with the stub length, choosing `bentConnector2`–`5`.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/ElbowTopologyTests.cs covers each case in all four rotations of the configuration.

#### T09.11.04 — Bent connector frames and adjust values

- Status: done
- Estimate: M
- Depends on: T09.11.03
- Spec: FR-SHP-187
- Files: src/PowerSharp/Shapes/Connectors/BentConnectorGeometry.cs
- Done when: Routes map to frames with rotation 0 or 5,400,000, flips and adjust values per chapter 09 §6.9, with the 12,700 EMU minimum extent, and the evaluated preset path passes through every route vertex within 1 EMU (except the documented minimum-extent offset).
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/BentConnectorGeometryTests.cs evaluates the produced presets and compares vertices with the routes for 40 cases.

#### T09.11.05 — Curved connectors

- Status: done
- Estimate: S
- Depends on: T09.11.04
- Spec: FR-SHP-191
- Files: src/PowerSharp/Shapes/Connectors/CurvedConnectorGeometry.cs
- Done when: Curved routes use `curvedConnector2`–`5` with the bent frame and adjust computation.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/CurvedConnectorTests.cs checks end points and tangents for each preset.

#### T09.11.06 — PowerPoint-compatible rerouting

- Status: done
- Estimate: M
- Depends on: T09.11.04
- Spec: FR-SHP-185, IR-SHP-010
- Files: src/PowerSharp/Shapes/Connectors/Rerouter.cs, corpus/shapes/connectors/README.md
- Done when: `Connector.Reroute` evaluates every site pair with the cost of chapter 09 §6.9, applies the tie-breaks, keeps free ends, and agrees with PowerPoint on at least 90% of a 200-case corpus.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/RerouterTests.cs runs the corpus expectations (TR-SHP-006) and reports agreement.

#### T09.11.07 — Follow-endpoint updates and detach

- Status: done
- Estimate: S
- Depends on: T09.11.06, T09.08.05
- Spec: FR-SHP-184, FR-SHP-186
- Files: src/PowerSharp/Shapes/Connectors/ConnectorUpdater.cs
- Done when: Moving, resizing, rotating or flipping a connected shape through the API rebuilds attached connectors with the same sites and preset family (`ConnectorUpdate.FollowEndpoints`), and removal detaches ends.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/ConnectorUpdaterTests.cs moves and rotates both ends and checks the new geometry.

#### T09.11.08 — Text inside connectors

- Status: done
- Estimate: XS
- Depends on: T09.02.07
- Spec: FR-SHP-192
- Files: src/PowerSharp/Formats/Pptx/Shapes/ShapeTreeReader.cs
- Done when: A `p:txBody` inside `p:cxnSp` is preserved as unknown content and written back; connectors expose no text body.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Shapes/ConnectorTextTests.cs round-trips such a fixture.

### S09.12 — Alignment and distribution

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.06
- Spec: FR-SHP-230..236, IR-SHP-010
- Story: As a slide author, I want align and distribute commands like PowerPoint's, plus key-shape alignment and fixed spacing, so that layouts are tidy with one call.
- Acceptance criteria:
  1. Results match PowerPoint on the alignment fixtures.
  2. Rotated shapes align by their rotated bounds by default.

#### T09.12.01 — Bounds kinds for arrangement

- Status: done
- Estimate: XS
- Depends on: T09.06.04
- Spec: FR-SHP-232
- Files: src/PowerSharp/Shapes/Arrangement/ArrangementBounds.cs
- Done when: Arrangement code measures `RotatedFrame` by default and accepts `Frame` and `Visual`.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/ArrangementBoundsTests.cs checks each kind on a rotated shape.

#### T09.12.02 — Align to selection and slide

- Status: done
- Estimate: S
- Depends on: T09.12.01
- Spec: FR-SHP-230, FR-SHP-231, IR-SHP-010
- Files: src/PowerSharp/Shapes/Arrangement/Aligner.cs
- Done when: The six alignments, members of `ShapeTree` running through the shared operations engine, work against the selection union and the slide rectangle by translation only.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/AlignerTests.cs checks 12 combinations against expected offsets (TR-SHP-010).

#### T09.12.03 — Key-shape alignment

- Status: done
- Estimate: XS
- Depends on: T09.12.02
- Spec: FR-SHP-231
- Files: src/PowerSharp/Shapes/Arrangement/Aligner.cs
- Done when: `AlignReference.KeyShape` keeps the key shape fixed and aligns the others to it.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/KeyShapeAlignTests.cs.

#### T09.12.04 — Distribute

- Status: done
- Estimate: S
- Depends on: T09.12.01
- Spec: FR-SHP-233, FR-SHP-234
- Files: src/PowerSharp/Shapes/Arrangement/Distributor.cs
- Done when: Selection and slide distribution produce equal gaps (negative allowed), order by leading edge then z-order, and centre a single shape on the slide.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/DistributorTests.cs covers 3, 5 and overlapping shapes in both directions.

#### T09.12.05 — Fixed-spacing distribution

- Status: done
- Estimate: XS
- Depends on: T09.12.04
- Spec: FR-SHP-235
- Files: src/PowerSharp/Shapes/Arrangement/Distributor.cs
- Done when: `DistributeOptions.Spacing` lays shapes out with the given gap from the first shape or centred on the slide.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/FixedSpacingTests.cs.

#### T09.12.06 — Arrangement inside groups

- Status: done
- Estimate: S
- Depends on: T09.12.02, T09.12.04
- Spec: FR-SHP-236
- Files: src/PowerSharp/Shapes/Arrangement/ArrangementSpace.cs
- Done when: Targets in one group are arranged in its child space, the slide reference is mapped into that space, and targets with different parents are rejected.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/GroupArrangementTests.cs aligns children of a scaled group and checks rejection.

### S09.13 — AI operations: create, delete and geometry

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: T09.08.05, S09.05, S38.01, S38.03
- Spec: FR-SHP-090, FR-SHP-400..402, FR-SHP-410..413, FR-SHP-420, FR-SHP-421, FR-SHP-451, TR-SHP-012
- Story: As an AI agent, I want to create, duplicate, delete and reshape shapes through validated operations with helpful errors, so that I can build slides without guessing preset names.
- Acceptance criteria:
  1. Each operation has a published JSON schema, validator and applier, and passes TR-AIX-002 tests.
  2. An unknown preset name returns `PSA0901` with up to five useful suggestions.

#### T09.13.01 — Length, Bounds and Point JSON values

- Status: done
- Estimate: S
- Depends on: S38.03, T38.16.01
- Spec: FR-SHP-401
- Files: src/PowerSharp/Agent/Operations/Values/LengthJson.cs, src/PowerSharp/Agent/Operations/Values/BoundsJson.cs
- Done when: Operation JSON accepts EMU numbers and unit strings (`emu`, `pt`, `in`, `cm`, `mm`, `px`, `%` of the relevant slide dimension) through source-generated converters, and outputs EMU numbers.
- Tests: tests/PowerSharp.Tests/Agent/Operations/LengthJsonTests.cs covers each unit, percentages on both axes, invalid strings and AOT-safe serialization.

#### T09.13.02 — Shape operation error catalog

- Status: done
- Estimate: XS
- Depends on: S38.03, T38.16.01
- Spec: FR-SHP-402
- Files: src/PowerSharp/Agent/Operations/Shapes/ShapeOperationErrors.cs, docs/agents/codes/PSA09xx.md
- Done when: Codes `PSA0901`–`PSA0918` exist with messages, hint builders and catalog entries with remediation text (FR-AIX-091).
- Tests: tests/PowerSharp.Tests/Agent/Operations/ShapeErrorCatalogTests.cs checks that every code has a catalog entry and a hint.

#### T09.13.03 — addShape

- Status: done
- Estimate: M
- Depends on: T09.13.01, T09.08.03, T09.11.02, T09.29.02, T38.16.01
- Spec: FR-SHP-410, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/AddShapeOperation.cs
- Done when: `addShape` creates auto shapes, text boxes, lines and connectors with every parameter of chapter 09 §12.3, validates presets, adjustments, sites, ranges and parents, and returns the created ref.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/AddShapeOperationTests.cs covers each kind, every error code, dry run and rollback (TR-SHP-012).

#### T09.13.04 — Preset catalog and suggestions

- Status: done
- Estimate: M
- Depends on: T09.03.01
- Spec: FR-SHP-090, FR-SHP-411, FR-SHP-451, TR-SHP-012
- Files: src/PowerSharp/Shapes/Geometry/PresetCatalog.cs, src/PowerSharp/Shapes/Geometry/PresetCatalog.data.cs, src/PowerSharp/Agent/Schemas/preset-catalog.json
- Done when: Team-authored display names, categories and keywords exist for all 187 presets; `PSA0901` ranks up to five suggestions by edit distance and keyword match; the catalog ships as a JSON resource with the schemas.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/PresetCatalogTests.cs checks completeness, that "rounded rectangle" suggests `roundRect` first and that the JSON resource validates.

#### T09.13.05 — deleteElement for shapes

- Status: done
- Estimate: S
- Depends on: T09.08.05, T38.16.01
- Spec: FR-SHP-412, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/DeleteShapeApplier.cs
- Done when: Deleting shapes of every kind performs the cleanup of FR-SHP-255 and reports all deleted refs including group descendants.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/DeleteShapeTests.cs covers a group, a connected shape and rollback.

#### T09.13.06 — duplicateShape

- Status: done
- Estimate: S
- Depends on: T09.08.06, T38.16.01
- Spec: FR-SHP-413, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/DuplicateShapeOperation.cs
- Done when: `duplicateShape` clones within or across slides with the default offsets and returns the new ref.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/DuplicateShapeTests.cs covers same-slide offset, other-slide placement and errors.

#### T09.13.07 — setGeometry

- Status: done
- Estimate: S
- Depends on: T09.03.06, T38.16.01
- Spec: FR-SHP-420, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/SetGeometryOperation.cs
- Done when: `setGeometry` changes presets and adjustments per FR-SHP-088 and rejects kinds without geometry.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/SetGeometryTests.cs covers preset change, adjustment-only change, reset and each error.

#### T09.13.08 — setCustomGeometry with command arrays

- Status: done
- Estimate: S
- Depends on: T09.04.04, T38.16.01
- Spec: FR-SHP-421, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/SetCustomGeometryOperation.cs
- Done when: Command-array paths, text rectangles and connection sites build validated custom geometry; errors report `PSA0909` with path and command index.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/SetCustomGeometryTests.cs covers a valid star, malformed arrays and dry run.

### S09.14 — AI operations: arrangement

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: T09.13.01, T09.13.02
- Spec: FR-SHP-414..419, FR-SHP-422..425, TR-SHP-012
- Story: As an AI agent, I want to move, rotate, layer, group, connect and align shapes through operations, so that I can fix layouts found by lint or vision checks.
- Acceptance criteria:
  1. Each operation passes valid-apply, error, dry-run and rollback tests.
  2. Operations and the typed API give identical results for the same inputs.

#### T09.14.01 — setBounds

- Status: done
- Estimate: M
- Depends on: T09.13.01, T09.11.07, T38.16.01
- Spec: FR-SHP-414, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/SetBoundsOperation.cs
- Done when: Partial bounds, `topLeft` and `center` anchors, `keepAspect`, connector updates (`follow`, `reroute`, `none`) and range validation work; the `snap` parameter is accepted and ignored until S09.20 enables it.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/SetBoundsTests.cs covers each parameter and error code.

#### T09.14.02 — setRotation and setFlip

- Status: done
- Estimate: S
- Depends on: T09.06.05, T38.16.01
- Spec: FR-SHP-415, FR-SHP-416, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/SetRotationOperation.cs, src/PowerSharp/Agent/Operations/Shapes/SetFlipOperation.cs
- Done when: Absolute and relative rotation in degrees normalizes; flips set or toggle; kinds without rotation return `PSA0908`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/RotationFlipTests.cs covers normalization, toggling and tables.

#### T09.14.03 — setZOrder

- Status: done
- Estimate: S
- Depends on: T09.10.03, T38.16.01
- Spec: FR-SHP-417, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/SetZOrderOperation.cs
- Done when: The five actions and both step modes work for one or several targets with the same parent.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/SetZOrderTests.cs.

#### T09.14.04 — group and ungroup

- Status: done
- Estimate: S
- Depends on: T09.09.03, T38.16.01
- Spec: FR-SHP-418, FR-SHP-419, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/GroupOperation.cs, src/PowerSharp/Agent/Operations/Shapes/UngroupOperation.cs
- Done when: `group` returns the new group ref; `ungroup` returns child refs and the `PSA0907` warning listing dropped properties.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/GroupOperationTests.cs covers success, each rejection and warnings.

#### T09.14.05 — connectShapes and rerouteConnector

- Status: done
- Estimate: S
- Depends on: T09.11.06, T38.16.01
- Spec: FR-SHP-422, FR-SHP-423, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/ConnectShapesOperation.cs, src/PowerSharp/Agent/Operations/Shapes/RerouteConnectorOperation.cs
- Done when: `connectShapes` creates or updates connectors with explicit or `"auto"` sites; `rerouteConnector` works in `powerpoint` mode and reports `smart` as unsupported until S09.25.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/ConnectorOperationTests.cs.

#### T09.14.06 — alignShapes and distributeShapes

- Status: done
- Estimate: S
- Depends on: T09.12.06, T38.16.01
- Spec: FR-SHP-424, FR-SHP-425, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/AlignShapesOperation.cs, src/PowerSharp/Agent/Operations/Shapes/DistributeShapesOperation.cs
- Done when: Both operations support every reference, bounds kind and spacing option and emit `PSA0914`/`PSA0915` where required.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/ArrangementOperationTests.cs.

### S09.15 — AI operations: properties and locks

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.13
- Spec: FR-SHP-042, FR-SHP-043, FR-SHP-430..433, TR-SHP-012
- Story: As an AI agent, I want to set alternative text, decorative flags, names, visibility, hyperlinks and locks, and to be stopped by locks unless I override them, so that I can make decks accessible without breaking protected templates.
- Acceptance criteria:
  1. Each operation passes valid-apply, error, dry-run and rollback tests.
  2. A locked shape rejects a matching change with `PSA0905` unless `overrideLocks` is true.

#### T09.15.01 — setAltText and setDecorative

- Status: done
- Estimate: S
- Depends on: T09.13.02, T09.01.05, T38.16.01
- Spec: FR-SHP-430, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/SetAltTextOperation.cs, src/PowerSharp/Agent/Operations/Shapes/SetDecorativeOperation.cs
- Done when: Alternative text and title are set or cleared with length validation; `setDecorative true` clears alternative text unless `clearAltText` is false; alternative text on a decorative shape warns `PSA0911`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/AccessibilityOperationTests.cs covers limits, clearing behaviour and the warning.

#### T09.15.02 — setHyperlink for shapes

- Status: done
- Estimate: S
- Depends on: T09.01.04, T07.07.02, T07.07.03, T38.16.01
- Spec: FR-SHP-431, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/SetShapeHyperlinkApplier.cs
- Done when: Click and hover actions accept URL, slide and named-action targets or `null`, with validation delegated to the chapter 07 hyperlink rules.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/ShapeHyperlinkOperationTests.cs covers each target kind and clearing.

#### T09.15.03 — setShapeName, setHidden and setLocks

- Status: done
- Estimate: S
- Depends on: T09.13.02, T09.01.06, T38.16.01
- Spec: FR-SHP-432, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/SetShapeNameOperation.cs, src/PowerSharp/Agent/Operations/Shapes/SetHiddenOperation.cs, src/PowerSharp/Agent/Operations/Shapes/SetLocksOperation.cs
- Done when: Names validate length and control characters and warn `PSA0912` on duplicates; hidden flags apply to several targets; lock maps validate against `SupportedLocks` with `PSA0913`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/ShapePropertyOperationTests.cs.

#### T09.15.04 — Lock enforcement

- Status: done
- Estimate: M
- Depends on: T09.15.03, T09.14.06, T38.16.01
- Spec: FR-SHP-042, FR-SHP-043, FR-SHP-433, TR-SHP-012
- Files: src/PowerSharp/Agent/Operations/Shapes/ShapeOperationModule.cs (ShapeTargets.CheckLock)
- Done when: Every shape operation maps its change to the lock it violates (move, resize, rotate, aspect ratio, grouping, ungrouping, change shape type, adjust handles, edit points, select for delete), fails with `PSA0905` unless `overrideLocks` is true, and adjusts extents under `noChangeAspect` with a warning.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/LockGuardTests.cs runs each operation against a shape with the matching lock, with and without override.

### S09.16 — DeckView shape fields

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.06, T38.02.05, T38.02.08
- Spec: FR-SHP-305, FR-SHP-440..443, TR-SHP-013
- Story: As an AI agent, I want compact, budgeted descriptions of every shape at each detail level, so that I can understand a slide before editing it.
- Acceptance criteria:
  1. Snapshot tests cover every shape kind at every detail level (TR-SHP-013).
  2. Document text in names and alternative text is escaped as untrusted content.

#### T09.16.01 — Content-level fields

- Status: todo
- Estimate: S
- Depends on: T38.02.05, T38.02.08, T09.01.05
- Spec: FR-SHP-440, TR-SHP-013
- Files: src/PowerSharp/Agent/DeckView/Shapes/ShapeContentDescriber.cs
- Done when: Every shape contributes `ref`, `kind`, `name`, `altText`, `altTitle`, `decorative`, `hidden` (with `IncludeHidden`), `hyperlink` and nested `children` for groups.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/ShapeContentDescriberTests.cs snapshots a slide with every kind.

#### T09.16.02 — Layout-level fields

- Status: done
- Estimate: S
- Depends on: T09.16.01, T09.06.04
- Spec: FR-SHP-441, TR-SHP-013
- Files: src/PowerSharp/Agent/DeckView/Shapes/ShapeLayoutDescriber.cs
- Done when: Bounds in EMU and percent of slide size, rotation, flips, `z`, `paintOrder`, geometry token, non-default adjustments, connector ends and set locks are emitted.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/ShapeLayoutDescriberTests.cs snapshots grouped, rotated and connected shapes.

#### T09.16.03 — Full-level fields

- Status: done
- Estimate: XS
- Depends on: T09.16.02
- Spec: FR-SHP-442, TR-SHP-013
- Files: src/PowerSharp/Agent/DeckView/Shapes/ShapeFullDescriber.cs
- Done when: `creationId`, custom geometry summary, AlternateContent summary, unknown extension URIs, `userDrawn`, `isPhoto` and `blackWhiteMode` are emitted at `Full`.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/ShapeFullDescriberTests.cs.

#### T09.16.04 — Truncation and untrusted text

- Status: done
- Estimate: S
- Depends on: T09.16.01
- Spec: FR-SHP-305, FR-SHP-443
- Files: src/PowerSharp/Agent/Views/BudgetedWriter.cs
- Done when: Budgeted descriptions drop group children before top-level shapes and mark truncated groups; names and alternative text use the escaping of [38] §5.4.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/ShapeTruncationTests.cs and the prompt-injection fixtures of TR-AIX-003 with instructions placed in alternative text.

### S09.17 — Limits, diagnostics and fuzzing

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.02, S09.04, S05.01, S05.02, S36.06
- Spec: FR-SHP-300..305, FR-SHP-308, TR-SHP-011
- Story: As a server operator, I want shape and geometry parsing bounded and fuzzed, so that hostile files cannot crash or stall conversions.
- Acceptance criteria:
  1. Every limit of chapter 09 §8 is enforced with the stated outcome.
  2. Fuzz targets run in the nightly job with no crash, hang or unbounded allocation.

#### T09.17.01 — Limit definitions and enforcement

- Status: done
- Estimate: S
- Depends on: S05.02, T09.02.03, T09.03.04
- Spec: FR-SHP-300, FR-SHP-301, FR-SHP-302, FR-SHP-303
- Files: eng/limits/limits.json, src/PowerSharp/Formats/Pptx/Shapes/ShapeTreeReader.cs, src/PowerSharp/Shapes/Geometry/GeometryEvaluator.cs
- Done when: The seven limits exist in the limits options with the stated defaults; exceeding each produces the exception or diagnostic of chapter 09 §8; tree reading and evaluation observe cancellation.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeLimitTests.cs exceeds each limit by one and checks the outcome and cancellation.

#### T09.17.02 — Diagnostic code registration

- Status: done
- Estimate: XS
- Depends on: T05.01.01
- Spec: FR-SHP-304
- Files: src/PowerSharp/Shapes/ShapeDiagnostics.cs, docs/diagnostics/PS09xx.md
- Done when: `PS0901`–`PS0911` are registered with severities and remediation text.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeDiagnosticsTests.cs checks registration and catalog entries.

#### T09.17.03 — Untrusted text handling

- Status: done
- Estimate: XS
- Depends on: T09.16.04
- Spec: FR-SHP-305
- Files: src/PowerSharp/Agent/Views/ContentContributor.cs, src/PowerSharp/Agent/Views/DocumentModelViewBuilder.cs, src/PowerSharp/Agent/DeckView/Shapes/ShapeLayoutDescriber.cs
- Done when: Every agent representation that includes names, alternative text or titles routes them through the shared untrusted-text escaper.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/ShapeUntrustedTextTests.cs scans all describer outputs for unescaped bidi overrides and delimiter strings.

#### T09.17.04 — Fuzz targets for formulas and custom geometry

- Status: done
- Estimate: S
- Depends on: T09.04.02, S36.06
- Spec: TR-SHP-011, FR-SHP-308
- Files: fuzz/PowerSharp.Fuzz/Targets/GuideFormulaTarget.cs, fuzz/PowerSharp.Fuzz/Targets/CustomGeometryTarget.cs, fuzz/seeds/geometry/
- Done when: Two fuzz targets with seed corpora from all presets run in the harness with time and allocation budgets; evaluation time stays linear in guide and command counts.
- Tests: The fuzz harness smoke run in CI plus tests/PowerSharp.Tests/Shapes/Geometry/LinearTimeTests.cs measuring evaluation time for 1,000 and 100,000 commands.

#### T09.17.05 — Fuzz target for the shape-tree reader

- Status: done
- Estimate: S
- Depends on: T09.02.06, S36.06
- Spec: TR-SHP-011
- Files: fuzz/PowerSharp.Fuzz/Targets/ShapeTreeTarget.cs, fuzz/seeds/shape-trees/
- Done when: A structure-aware target mutates shape-tree XML (element order, IDs, AlternateContent, depth) and runs without crash or hang.
- Tests: The fuzz harness smoke run in CI.

### S09.18 — Round-trip tests

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.02, S09.04, S09.05, T09.07.03, T09.07.06, S36.03, S36.05
- Spec: TR-SHP-004, TR-SHP-007, TR-SHP-015, SR-SHP-082
- Story: As the project owner, I want shapes proven lossless on a real corpus, so that G1 holds for shape content.
- Acceptance criteria:
  1. The shape corpus round-trips with no semantic diff and validates against the schemas.
  2. Written files open in PowerPoint without repair.

#### T09.18.01 — Shape corpus

- Status: done
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-SHP-004, TR-SHP-007
- Files: corpus/shapes/manifest.json, corpus/shapes/README.md
- Done when: The corpus holds licensed files covering every shape kind, all lock attributes, partial and full transforms, nested groups, AlternateContent shapes, shape extensions, every preset token and duplicate-ID cases, each tagged in the manifest.
- Tests: tests/PowerSharp.Conformance/Shapes/ShapeCorpusManifestTests.cs checks that every tag in TR-SHP-004 has at least one file.

#### T09.18.02 — Round-trip assertions

- Status: done
- Estimate: S
- Depends on: T09.18.01, S36.03
- Spec: TR-SHP-004
- Files: tests/PowerSharp.Conformance/Shapes/ShapeRoundTripTests.cs
- Done when: Every corpus file loads and saves with no semantic XML diff in shape trees under the S36.03 harness.
- Tests: The conformance test itself, run nightly.

#### T09.18.03 — Schema validation

- Status: todo
- Estimate: S
- Depends on: T09.18.02, S36.05
- Spec: TR-SHP-015
- Files: tests/PowerSharp.Conformance/Shapes/ShapeSchemaTests.cs
- Done when: Shape XML written for the corpus validates against ECMA-376 transitional plus Office extension schemas.
- Tests: The conformance test itself.

#### T09.18.04 — PowerPoint open check

- Status: todo
- Estimate: S
- Depends on: T09.18.02
- Spec: SR-SHP-082
- Files: tests/PowerSharp.Conformance/Shapes/PowerPointOpenCheck.md
- Done when: Saved corpus files are opened in PowerPoint on the Windows reference runner with no repair prompt; results are recorded per file.
- Tests: Manual run on the reference runner, results committed to the corpus manifest.

### S09.19 — Rendering contribution

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S09.03, S09.06, S24.01, S24.02, S03.03
- Spec: FR-SHP-057, RR-SHP-001..017
- Story: As a rendering developer, I want shapes turned into display-list paths and transforms exactly as PowerPoint draws them, so that every backend shows correct outlines.
- Acceptance criteria:
  1. Display-list snapshots exist for every preset.
  2. Group, flip and rotation scenes match PowerPoint references within the TR-SHP-005 tolerance.

#### T09.19.01 — Geometry to display-list paths

- Status: done
- Estimate: M
- Depends on: T09.03.05, S03.03
- Spec: RR-SHP-001, RR-SHP-015, RR-SHP-012
- Files: src/PowerSharp.Rendering/Scene/Geometry/ShapeOutline.cs
- Done when: `EvaluatedPath` segments convert to `PathGeometry` in shape-local points with arcs already within the [03] tolerance; connectors use the same conversion as auto shapes, with arrowheads supplied by chapter 10.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Geometry/PresetGeometrySnapshotTests.cs snapshots display lists for all 187 presets (DisplayListTextWriter).

#### T09.19.02 — Shape transforms in scenes

- Status: done
- Estimate: S
- Depends on: T09.19.01, T09.02.02
- Spec: RR-SHP-001, RR-SHP-002, RR-SHP-008, RR-SHP-013
- Files: src/PowerSharp/Shapes/TransformComposer.cs, src/PowerSharp.Rendering/Scene/Building/IGroupTransformSource.cs
- Done when: Each shape pushes its rigid local-to-slide matrix, geometry evaluates at the scaled local box size, group children render in order inside the group transform, and kinds without rotation support render unrotated.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Geometry/SceneTransformsTests.cs and tests/PowerSharp.Tests/Shapes/TransformComposerTests.cs check nested, flipped and scaled groups; tests/PowerSharp.Rendering.Tests/Scene/Composition/ShapeTreeWalkerTests.cs the order.

#### T09.19.03 — Fill and stroke order, fill rule and zero-size rules

- Status: done
- Estimate: S
- Depends on: T09.19.01, S24.02
- Spec: RR-SHP-003, RR-SHP-004, RR-SHP-007
- Files: src/PowerSharp.Rendering/Scene/Paints/FillEmitter.cs, src/PowerSharp.Rendering/Scene/Strokes/LineEmitter.cs
- Done when: Paths render fill then stroke in definition order, honouring `fill="none"` and `stroke="0"`, with the even-odd rule, and zero-size shapes render strokes only.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Geometry/ShapePathEmitterTests.cs covers `can`, `cube` and `donut`, PresetGeometrySnapshotTests.cs shapes without a width or height.

#### T09.19.04 — Path fill-mode modifiers

- Status: done
- Estimate: S
- Depends on: T09.19.03, S10.07
- Spec: RR-SHP-005
- Files: src/PowerSharp.Rendering/Scene/Geometry/PathFillModeColors.cs
- Done when: `darken`, `darkenLess`, `lighten` and `lightenLess` modify solid colors, gradient stops and pattern colors per RR-SHP-005, and picture fills get the black or white overlay.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Geometry/ShapePathEmitterTests.cs checks the colors for each mode, tests/PowerSharp.Rendering.Tests/Scene/Paints/LinearGradientMapperTests.cs those of stops.

#### T09.19.05 — Hidden, unknown and fallback rendering

- Status: done
- Estimate: S
- Depends on: T09.19.02
- Spec: RR-SHP-006, RR-SHP-009, RR-SHP-016
- Files: src/PowerSharp.Rendering/Scene/Composition/ShapeTreeWalker.cs, src/PowerSharp.Rendering/Scene/Composition/PlaceholderFilter.cs
- Done when: Hidden shapes and descendants of hidden groups are skipped unless hidden content is requested; unknown kinds render their fallback or nothing; over-deep groups are skipped with `PS0911`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Composition/PlaceholderVisibilityTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Composition/ShapeTreeWalkerTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Frames/FrameFallbackTests.cs and tests/PowerSharp.Tests/Formats/Pptx/Shapes/GroupDepthTests.cs (`PS0911`).

#### T09.19.06 — Text geometry hand-off

- Status: done
- Estimate: S
- Depends on: T09.19.02, S24.03
- Spec: RR-SHP-010, RR-SHP-011
- Files: src/PowerSharp.Rendering/Scene/Text/TextBoxPlacement.cs
- Done when: Text layout receives the evaluated text rectangle and a text transform that ignores `flipH` and adds 180° for `flipV`; warped text receives the envelope paths.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Text/TextBoxPlacementTests.cs checks transforms for each flip combination, tests/PowerSharp.Rendering.Tests/Scene/Text/Warp/TextWarpEngineTests.cs warped text.

#### T09.19.07 — Geometry cache, interning and visual bounds

- Status: done
- Estimate: S
- Depends on: T09.19.01
- Spec: RR-SHP-014, RR-SHP-017
- Files: src/PowerSharp.Rendering/Scene/Caching/SessionCaches.cs
- Done when: Evaluated geometry is cached per (geometry, size) for a render session, identical paths share one resource, and marks and thumbnails use visual bounds.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Caching/SessionCachesTests.cs checks hit counts and tests/PowerSharp.Rendering.Tests/Scene/Geometry/PresetGeometrySnapshotTests.cs resource sharing on a slide with 100 identical shapes.

#### T09.19.08 — Hit testing

- Status: done
- Estimate: S
- Depends on: T09.19.01
- Spec: FR-SHP-057
- Files: src/PowerSharp/Shapes/ShapeHitTester.cs
- Done when: `HitTest` checks the fill area and, for shapes with lines, the widened stroke outline (at least 3 pt) in local space.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeHitTesterTests.cs probes inside, outside and near-edge points of rotated shapes and lines.

### S09.20 — Smart guides

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S09.12, S09.14, S38.04
- Spec: FR-SHP-237, FR-SHP-238
- Story: As an AI agent, I want moved and resized shapes to snap to nearby edges, centres and equal spacing, so that my layouts come out aligned without extra passes.
- Acceptance criteria:
  1. Snapping works for move and resize with a configurable tolerance and reports the guides used.
  2. The near-alignment lint uses the same engine.

#### T09.20.01 — Candidate guide extraction

- Status: done
- Estimate: S
- Depends on: T09.12.01
- Spec: FR-SHP-237
- Files: src/PowerSharp/Shapes/Arrangement/SmartGuides.cs
- Done when: Candidate x and y lines come from sibling shapes' edges and centres and the slide's edges and centre, indexed for fast lookup.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/SmartGuideCandidateTests.cs.

#### T09.20.02 — Snap solver for move and resize

- Status: done
- Estimate: S
- Depends on: T09.20.01
- Spec: FR-SHP-237
- Files: src/PowerSharp/Shapes/Arrangement/SnapSolver.cs
- Done when: The shape's three x-lines and three y-lines snap independently within the tolerance for moves, only moving edges snap for resizes, and a `SnapResult` lists the guides with partner refs.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/SnapSolverTests.cs.

#### T09.20.03 — Equal-spacing guides

- Status: done
- Estimate: S
- Depends on: T09.20.02
- Spec: FR-SHP-237
- Files: src/PowerSharp/Shapes/Arrangement/EqualSpacingGuides.cs
- Done when: Positions that equalize gaps to the nearest neighbours in the same row or column are offered as snap candidates.
- Tests: tests/PowerSharp.Tests/Shapes/Arrangement/EqualSpacingTests.cs.

#### T09.20.04 — Snap in operations

- Status: done
- Estimate: S
- Depends on: T09.20.03, T09.14.01, T38.16.01
- Spec: FR-SHP-238
- Files: src/PowerSharp/Agent/Operations/Shapes/SetBoundsOperation.cs, src/PowerSharp/Agent/Operations/Shapes/AddShapeOperation.cs, src/PowerSharp/Agent/Operations/Shapes/AlignShapesOperation.cs
- Done when: The `snap` parameter of `addShape`, `setBounds` and `alignShapes` applies the solver and returns the guides in the operation result.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/SnapOperationTests.cs.

#### T09.20.05 — Shared engine for near-alignment lint

- Status: done
- Estimate: S
- Depends on: T09.20.03, S38.04
- Spec: FR-SHP-238
- Files: src/PowerSharp.Rendering/Agent/Lint/Rules/TypographyRules.cs
- Done when: PSL3825 uses the smart-guide candidates and reports the guide it would snap to, with a `setBounds` suggested operation.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/NearAlignmentRuleTests.cs.

### S09.21 — Shape lint rules

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S09.16, S38.04
- Spec: FR-SHP-450, TR-SHP-014
- Story: As an AI agent, I want lint findings about shape problems with ready-to-apply fixes, so that I can clean up decks automatically.
- Acceptance criteria:
  1. PSL0901–PSL0910 run in the core package with configurable thresholds.
  2. Applying each suggested fix clears its finding.

#### T09.21.01 — Name and group rules

- Status: done
- Estimate: S
- Depends on: S38.04
- Spec: FR-SHP-450
- Files: src/PowerSharp/Lint/Shapes/ShapeNameRule.cs, src/PowerSharp/Lint/Shapes/SingleChildGroupRule.cs
- Done when: PSL0901 and PSL0902 report findings with `setShapeName` and `ungroup` suggestions.
- Tests: tests/PowerSharp.Tests/Lint/Shapes/ShapeNameRuleTests.cs, SingleChildGroupRuleTests.cs with positive and negative fixtures.

#### T09.21.02 — Connector rules

- Status: done
- Estimate: S
- Depends on: T09.11.01
- Spec: FR-SHP-450
- Files: src/PowerSharp/Lint/Shapes/ConnectorRules.cs
- Done when: PSL0903 (near-miss within 6 pt) and PSL0904 (broken references) report with `connectShapes` and `rerouteConnector` suggestions.
- Tests: tests/PowerSharp.Tests/Lint/Shapes/ConnectorRulesTests.cs.

#### T09.21.03 — Rotation and upside-down text rules

- Status: done
- Estimate: S
- Depends on: S38.04
- Spec: FR-SHP-450
- Files: src/PowerSharp/Lint/Shapes/RotationRules.cs
- Done when: PSL0905 and PSL0908 report with `setRotation` and `setFlip` suggestions.
- Tests: tests/PowerSharp.Tests/Lint/Shapes/RotationRulesTests.cs.

#### T09.21.04 — Degenerate and duplicate shape rules

- Status: done
- Estimate: S
- Depends on: T09.03.07
- Spec: FR-SHP-450
- Files: src/PowerSharp/Lint/Shapes/DegenerateShapeRule.cs, src/PowerSharp/Lint/Shapes/DuplicateShapeRule.cs
- Done when: PSL0906 and PSL0907 report with `deleteElement` suggestions; duplicate detection compares kind, frame, geometry, formatting and text.
- Tests: tests/PowerSharp.Tests/Lint/Shapes/DegenerateShapeRuleTests.cs, DuplicateShapeRuleTests.cs.

#### T09.21.05 — Spacing and nesting rules

- Status: done
- Estimate: S
- Depends on: T09.12.04
- Spec: FR-SHP-450
- Files: src/PowerSharp/Lint/Shapes/UnevenSpacingRule.cs, src/PowerSharp/Lint/Shapes/DeepNestingRule.cs
- Done when: PSL0909 (gaps differing by 0.5–4 pt) and PSL0910 (more than 5 levels) report with `distributeShapes` and `ungroup` suggestions.
- Tests: tests/PowerSharp.Tests/Lint/Shapes/UnevenSpacingRuleTests.cs, DeepNestingRuleTests.cs.

#### T09.21.06 — Suggested-fix verification

- Status: done
- Estimate: S
- Depends on: T09.21.01, T09.21.02, T09.21.03, T09.21.04, T09.21.05
- Spec: TR-SHP-014
- Files: tests/PowerSharp.Tests/Lint/Shapes/ShapeLintFixVerificationTests.cs
- Done when: For every rule, applying its suggested operations to the positive fixture removes the finding.
- Tests: The verification test itself.

### S09.22 — SVG path data, conversions and adjustment roles

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S09.04
- Spec: FR-SHP-086, FR-SHP-089, FR-SHP-165, FR-SHP-166, FR-SHP-306, FR-SHP-421
- Story: As a developer importing icons and diagrams, I want SVG path data turned into editable shapes and presets turned into freeforms, so that vector content becomes native PowerPoint geometry.
- Acceptance criteria:
  1. SVG paths covering every command import and render identically to a reference SVG renderer within 0.5 pt.
  2. Presets convert to custom geometry that evaluates to the same outline.

#### T09.22.01 — SVG path parser

- Status: done
- Estimate: M
- Depends on: T09.04.04
- Spec: FR-SHP-165, FR-SHP-306
- Files: src/PowerSharp/Shapes/Geometry/Svg/SvgPathParser.cs
- Done when: SVG 1.1 path data (all commands, absolute and relative, implicit repetition, compact number syntax) parses with error positions; inputs over 1 MiB or 100,000 commands fail with `PSA0916`.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/Svg/SvgPathParserTests.cs covers the SVG 1.1 path grammar examples and error cases.

#### T09.22.02 — SVG arcs and viewBox scaling

- Status: done
- Estimate: S
- Depends on: T09.22.01
- Spec: FR-SHP-165
- Files: src/PowerSharp/Shapes/Geometry/Svg/SvgToCustomGeometry.cs
- Done when: Elliptical arcs convert per SVG Appendix F.6 (radius scaling, flags) into cubic commands, and coordinates scale from the viewBox to a path with `w`/`h`.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/Svg/SvgArcTests.cs compares arc points with the Appendix F.6 formulas.

#### T09.22.03 — SVG path export

- Status: done
- Estimate: S
- Depends on: T09.03.05
- Spec: FR-SHP-166
- Files: src/PowerSharp/Shapes/Geometry/Svg/SvgPathWriter.cs
- Done when: `ToSvgPathData` writes evaluated geometry with a caller-chosen unit and precision, invariant culture.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/Svg/SvgPathWriterTests.cs round-trips export then import within 0.01 pt.

#### T09.22.04 — svgPath parameter of setCustomGeometry

- Status: done
- Estimate: XS
- Depends on: T09.22.02, T09.13.08, T38.16.01
- Spec: FR-SHP-421
- Files: src/PowerSharp/Agent/Operations/Shapes/SetCustomGeometryOperation.cs
- Done when: `svgPath` with `viewBox` builds custom geometry and reports `PSA0916` with the character offset on errors.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/SetCustomGeometrySvgTests.cs.

#### T09.22.05 — SVG importer fuzz target

- Status: done
- Estimate: XS
- Depends on: T09.22.01, S36.06
- Spec: TR-SHP-011
- Files: fuzz/PowerSharp.Fuzz/Targets/SvgPathTarget.cs
- Done when: The SVG path importer runs in the fuzz harness without crash, hang or unbounded allocation.
- Tests: The fuzz harness smoke run in CI.

#### T09.22.06 — Preset to custom conversion

- Status: done
- Estimate: S
- Depends on: T09.04.04
- Spec: FR-SHP-089
- Files: src/PowerSharp/Shapes/Geometry/PresetToCustomConverter.cs
- Done when: `ToCustomGeometry` produces literal-coordinate geometry with sites and text rectangle that evaluates within 1 EMU of the preset at the given size.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/PresetToCustomTests.cs converts all 187 presets and compares evaluated outlines.

#### T09.22.07 — Adjustment role table

- Status: done
- Estimate: M
- Depends on: T09.03.06
- Spec: FR-SHP-086
- Files: src/PowerSharp/Shapes/Geometry/AdjustmentRoles.data.cs
- Done when: Every adjust value of every preset has a team-authored `AdjustmentRole`, exposed through `DescribeAdjustments`.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/AdjustmentRoleTests.cs checks completeness and spot-checks 20 presets.

### S09.23 — Visual tests

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S09.19, S36.04
- Spec: RR-SHP-019, TR-SHP-005, TR-SHP-006, TR-SHP-008, TR-SHP-010
- Story: As the project owner, I want shape rendering compared with PowerPoint, so that G3 holds for geometry.
- Acceptance criteria:
  1. Every preset tile reaches SSIM ≥ 0.98 against PowerPoint references.
  2. Transform slides match within 0.5 pt.

#### T09.23.01 — Preset reference deck

- Status: todo
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-SHP-008
- Files: corpus/visual/shapes/presets.pptx, corpus/visual/shapes/README.md
- Done when: A team-authored deck shows each preset at the TR-SHP-001 sizes filled and stroked, with PowerPoint reference renders captured on the Windows reference runner.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Shapes/PresetReferenceManifestTests.cs checks that a reference exists for every tile.

#### T09.23.02 — Preset visual suite

- Status: todo
- Estimate: S
- Depends on: T09.23.01
- Spec: RR-SHP-019
- Files: tests/PowerSharp.Rendering.Tests/Visual/Shapes/PresetVisualTests.cs
- Done when: Each preset tile is rendered and compared with SSIM ≥ 0.98, failures produce diff images.
- Tests: The visual test itself in the S36.04 harness.

#### T09.23.03 — Transform and group visual tests

- Status: todo
- Estimate: S
- Depends on: T09.23.01
- Spec: TR-SHP-005
- Files: corpus/visual/shapes/transforms.pptx, tests/PowerSharp.Rendering.Tests/Visual/Shapes/TransformVisualTests.cs
- Done when: Slides with nested, rotated, flipped and non-uniformly scaled groups match PowerPoint PDF-measured corners within 0.5 pt and renders by SSIM.
- Tests: The visual test itself.

#### T09.23.04 — Connector and arrangement comparisons

- Status: review (the decks and tests are there; the reference pictures of PowerPoint are missing)
- Estimate: S
- Depends on: T09.11.06, T09.12.06
- Spec: TR-SHP-006, TR-SHP-010
- Files: tests/PowerSharp.Rendering.Tests/Visual/Shapes/ConnectorArrangementTests.cs, corpus/visual/shapes/connectors.pptx
- Done when: Reroute and alignment results are rendered next to PowerPoint's results for the same commands and compared.
- Tests: The visual test itself.

### S09.24 — Performance

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S09.19
- Spec: NFR-SHP-001..005, NFR-SHP-007..009, TR-SHP-016
- Story: As a server developer, I want geometry and shape handling fast and allocation-light, so that large decks render within budget.
- Acceptance criteria:
  1. NFR-SHP-001..005 and NFR-SHP-007..009 pass in the benchmark suite with trend storage.

#### T09.24.01 — Geometry evaluation benchmarks

- Status: done
- Estimate: S
- Depends on: T09.03.07
- Spec: NFR-SHP-001, NFR-SHP-002, NFR-SHP-003, TR-SHP-016
- Files: benchmarks/PowerSharp.Benchmarks/Shapes/GeometryEvaluationBenchmarks.cs
- Done when: Benchmarks report median and p99 time per preset, a 1,000-shape slide, and allocations per call, and fail the performance job when budgets are exceeded.
- Tests: The benchmark job output with budget assertions.

#### T09.24.02 — Generated table size check

- Status: done
- Estimate: XS
- Depends on: T09.03.01
- Spec: NFR-SHP-005
- Files: tests/PowerSharp.Tests/Shapes/Geometry/GeneratedTableSizeTests.cs
- Done when: A test measures the size contribution of the generated tables in the built assembly and fails above 160 KB.
- Tests: The size test itself.

#### T09.24.03 — Model and arrangement benchmarks

- Status: done
- Estimate: S
- Depends on: T09.12.04, T09.07.02
- Spec: NFR-SHP-004, NFR-SHP-007, NFR-SHP-009, TR-SHP-016
- Files: benchmarks/PowerSharp.Benchmarks/Shapes/ShapeTreeBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Shapes/ArrangementBenchmarks.cs
- Done when: Benchmarks cover building a 1,000-shape tree, aligning and distributing 500 shapes, smart-guide queries and duplicate-ID repair scaling.
- Tests: The benchmark job output with budget assertions.

#### T09.24.04 — Concurrency stress test

- Status: done
- Estimate: S
- Depends on: T09.06.04
- Spec: NFR-SHP-008
- Files: tests/PowerSharp.Tests/Shapes/ShapeConcurrencyTests.cs
- Done when: Eight threads evaluate geometry, transforms and bounds of the same unmodified deck concurrently with identical results and no exceptions.
- Tests: The stress test itself.

#### T09.24.05 — Shape budgets that are missed

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T09.24.01, T09.24.03
- Spec: NFR-SHP-001, NFR-SHP-003, NFR-SHP-004, NFR-SHP-007
- Files: src/PowerSharp/Shapes/Geometry/GeometryEvaluator.cs, src/PowerSharp/Shapes/Arrangement
- Done when: The benchmarks of T09.24.01 and T09.24.03 are within budget. Measured on 2026-12-24 on an idle Apple M2 Max: at most 552 bytes per evaluation beyond the segments (budget 1,024), 1.92 MB for the tree of 1,000 shapes (2 MB), distribution of 500 shapes 0.19 ms (2) and smart guides 0.18 ms (1).
- Tests: tests/PowerSharp.Tests/Benchmarks/ShapeBenchmarkTests.cs with the budgets on; the values of all presets stay the same.

### S09.25 — Smart connector routing

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S09.11, S09.14
- Spec: FR-SHP-189, FR-SHP-190, FR-SHP-307, FR-SHP-423, NFR-SHP-006
- Story: As an AI agent drawing diagrams, I want connectors routed around other shapes automatically, so that diagrams stay readable without manual adjustment.
- Acceptance criteria:
  1. Smart routes never cross obstacle interiors on the routing test set and are deterministic.
  2. Routes that fit a bent-connector preset are written as that preset; others as custom geometry with connections kept.

#### T09.25.01 — Obstacles and ports

- Status: done
- Estimate: S
- Depends on: T09.11.01
- Spec: FR-SHP-189
- Files: src/PowerSharp/Shapes/Connectors/Smart/ObstacleMap.cs
- Done when: Obstacles are the padded rotated bounds of visible shapes with site corridors excluded, and ports are offset from sites by the padding.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/Smart/ObstacleMapTests.cs.

#### T09.25.02 — Orthogonal visibility graph

- Status: done
- Estimate: M
- Depends on: T09.25.01
- Spec: FR-SHP-189, FR-SHP-307
- Files: src/PowerSharp/Shapes/Connectors/Smart/VisibilityGraph.cs
- Done when: The graph is built from obstacle edges, ports and slide edges with free segments only, and stops at 50,000 nodes.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/Smart/VisibilityGraphTests.cs.

#### T09.25.03 — Route search

- Status: done
- Estimate: M
- Depends on: T09.25.02
- Spec: FR-SHP-189, FR-SHP-190
- Files: src/PowerSharp/Shapes/Connectors/Smart/RouteSearch.cs
- Done when: A* with length plus bend penalty and deterministic tie-breaking finds routes and honours cancellation.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/Smart/RouteSearchTests.cs checks determinism over repeated runs and optimality on small grids.

#### T09.25.04 — Route emission

- Status: done
- Estimate: S
- Depends on: T09.25.03, T09.11.04
- Spec: FR-SHP-189
- Files: src/PowerSharp/Shapes/Connectors/Smart/RouteEmitter.cs
- Done when: Routes with 1–4 alternating bends become `bentConnector2`–`5`; others become one open custom-geometry path; `stCxn`/`endCxn` are kept.
- Tests: tests/PowerSharp.Tests/Shapes/Connectors/Smart/RouteEmitterTests.cs.

#### T09.25.05 — Fallback and smart mode in operations

- Status: done
- Estimate: S
- Depends on: T09.25.04, T09.14.05, T38.16.01
- Spec: FR-SHP-190, FR-SHP-423
- Files: src/PowerSharp/Agent/Operations/Shapes/RerouteConnectorOperation.cs, src/PowerSharp/Shapes/Connectors/ConnectorRouting.cs
- Done when: `routing: "smart"` and `mode: "smart"` use the router, fall back with `PSA0918` when no route exists.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Shapes/SmartRoutingOperationTests.cs.

#### T09.25.06 — Smart routing visual tests and benchmarks

- Status: done
- Estimate: S
- Depends on: T09.25.05, S36.04
- Spec: NFR-SHP-006, FR-SHP-189
- Files: tests/PowerSharp.Rendering.Tests/Visual/Shapes/SmartRoutingVisualTests.cs, benchmarks/PowerSharp.Benchmarks/Shapes/RoutingBenchmarks.cs
- Done when: A set of 50 diagrams renders without obstacle crossings, and routing stays within 5 ms per connector with 200 obstacles.
- Tests: The visual test and benchmark job.

### S09.26 — Geometry tools for agents

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S09.03, S09.04, S38.05
- Spec: FR-SHP-138, FR-SHP-168, RR-SHP-018
- Story: As an AI agent, I want to adjust shapes by handle positions, turn drawn outlines into editable shapes and see sites and handles in vision renders, so that I can refine geometry visually.
- Acceptance criteria:
  1. Handle positions solve to adjust values within 1 EMU on the handle test set.
  2. Debug marks appear only when requested.

#### T09.26.01 — Handle inversion

- Status: done
- Estimate: M
- Depends on: T09.03.07
- Spec: FR-SHP-138
- Files: src/PowerSharp/Shapes/Geometry/HandleSolver.cs
- Done when: `WithHandlePosition` solves XY and polar handles by bisection within limits per chapter 09 §6.8, with the sampling fallback.
- Tests: tests/PowerSharp.Tests/Shapes/Geometry/HandleSolverTests.cs round-trips handle positions for every preset handle at three points.

#### T09.26.02 — Display-list path to custom geometry

- Status: done
- Estimate: S
- Depends on: T09.04.04, S03.03
- Spec: FR-SHP-168
- Files: src/PowerSharp.Rendering/Shapes/PathGeometryConverter.cs
- Done when: `PathGeometryConverter.FromPath` converts a display-list `Path` (move, line, quadratic, cubic, close) into custom geometry with literal coordinates.
- Tests: tests/PowerSharp.Rendering.Tests/Shapes/PathGeometryConverterTests.cs.

#### T09.26.03 — Debug marks in vision renders

- Status: done
- Estimate: S
- Depends on: S38.05, T09.19.07
- Spec: RR-SHP-018
- Files: src/PowerSharp.Rendering/Agent/Vision/ShapeDebugMarks.cs
- Done when: Vision renders draw connection sites, adjust handles and smart guides as an overlay only when the vision options request it.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/ShapeDebugMarksTests.cs checks the pixels of the overlay.

### S09.27 — Documentation and samples

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S09.14, S09.19
- Spec: IR-SHP-012, FR-SHP-400, FR-AIX-092
- Story: As a new user, I want guides and samples for shapes, geometry, connectors and arrangement, so that I can use the API and operations correctly from day one.
- Acceptance criteria:
  1. Every public type of chapter 09 has XML documentation citing its ECMA-376 element.
  2. Samples build and run in CI.

#### T09.27.01 — API documentation remarks

- Status: done
- Estimate: S
- Depends on: T09.04.04
- Spec: IR-SHP-012
- Files: src/PowerSharp/Shapes/**/*.cs
- Done when: Every public member of the shapes namespaces has a summary and, where behaviour follows the standard, remarks citing the ECMA-376 element.
- Tests: A documentation analyzer check in CI fails on missing summaries in the shapes namespaces.

#### T09.27.02 — Conceptual guide

- Status: done
- Estimate: S
- Depends on: T09.27.01
- Spec: IR-SHP-012
- Files: docs/guide/shapes-and-geometry.md
- Done when: The guide explains the shape tree, frames and group transforms, presets and adjust values, custom geometry, connectors and arrangement with code examples that compile.
- Tests: Code snippets are extracted and compiled by the docs build.

#### T09.27.03 — Samples

- Status: done
- Estimate: S
- Depends on: T09.27.02
- Spec: FR-SHP-183, FR-SHP-230
- Files: samples/Shapes/FlowchartSample/Program.cs, samples/Shapes/FreeformSample/Program.cs
- Done when: A flowchart sample builds a connected diagram with aligned shapes and a freeform sample builds custom geometry from SVG path data; both run in CI and write PPTX files.
- Tests: CI runs both samples and validates their output with the round-trip harness.

#### T09.27.04 — Agent documentation

- Status: done
- Estimate: XS
- Depends on: T09.14.06
- Spec: FR-SHP-400, FR-AIX-092
- Files: docs/agents/operations/shapes.md
- Done when: Every shape operation, error code and lint rule is described for agents with examples, and the generated `llms-full.txt` includes it.
- Tests: The docs build checks that every operation schema has a matching documentation section.

### S09.28 — Geometry and text on shapes

- Status: in-progress
- Milestone: M1
- Priority: P0
- Depends on: S09.01, S09.03, S11.01
- Spec: IR-SHP-001, FR-SHP-002, FR-TXT-009
- Story: As a developer or agent, I want the geometry and the text of a shape as members of the shape, so that what a file holds can be read, changed and checked through the model.
- Acceptance criteria:
  1. `AutoShape` and `Connector` expose the members of chapter 09 §3.4 for geometry and text, with undo and change tracking.
  2. No geometry is kept in a table beside the model.

#### T09.28.01 — Geometry member of auto shapes and connectors

- Status: done
- Estimate: S
- Depends on: T09.03.06, T09.04.02, T09.05.01
- Spec: IR-SHP-001, FR-SHP-002
- Files: src/PowerSharp/Shapes/AutoShape.Geometry.cs, src/PowerSharp/Shapes/Connector.Geometry.cs, src/PowerSharp/Formats/Pptx/Shapes/PresetGeometryReader.cs
- Done when: `Geometry` exists on auto shapes (null means inherited or a rectangle) and connectors, is journaled and cloned with its shape, and the PPTX geometry readers and writers use it in place of their side table.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeGeometryMemberTests.cs covers set, undo, clone and a read and write of both geometry kinds.

#### T09.28.02 — Text body of auto shapes

- Status: done
- Estimate: S
- Depends on: T11.01.08
- Spec: FR-SHP-002, FR-TXT-009
- Files: src/PowerSharp/Shapes/AutoShape.TextBody.cs
- Done when: `AutoShape.TextBody` and `EnsureTextBody` implement the owner contract of T11.01.08, and the code that looks for text owners (refs, DeckView, outline, hyperlinks, statistics, XLIFF, title and alternative-text checks) finds the text of auto shapes and text boxes.
- Tests: tests/PowerSharp.Tests/Shapes/AutoShapeTextBodyTests.cs covers creation, ownership, undo, clone and one case per consumer.

### S09.29 — Customer data, connectors and slide titles

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.28
- Spec: FR-DOM-203, FR-SHP-183, FR-DOM-007, FR-SHP-024, FR-SHP-026, FR-SHP-088
- Story: As a developer, I want tags on shapes, a method that adds connectors and the title of a slide, so that common tasks need no workaround.
- Acceptance criteria:
  1. The title of a slide is found in one place.

#### T09.29.01 — Customer data on shapes

- Status: done
- Estimate: S
- Depends on: T07.17.05, T21.22.02
- Spec: FR-DOM-203, SR-DOM-010, SR-DOM-072
- Files: src/PowerSharp/Shapes/Shape.CustomData.cs
- Done when: Tags and custom XML of shapes load, can be edited, clone and save, and an empty collection writes nothing.
- Tests: tests/PowerSharp.Tests/Shapes/ShapeCustomDataTests.cs.

#### T09.29.02 — AddConnector and GetTitle

- Status: done
- Estimate: S
- Depends on: T09.11.05, T09.08.03, T09.28.02
- Spec: FR-SHP-183, FR-DOM-007
- Files: src/PowerSharp/Shapes/ShapeCollection.Add.cs, src/PowerSharp/Slides/SlideBase.Title.cs
- Done when: All three routing kinds create a connector through its end points, and statistics, outline and lint use one title lookup.
- Tests: tests/PowerSharp.Tests/Shapes/AddConnectorTests.cs and tests/PowerSharp.Tests/Slides/GetTitleTests.cs.

#### T09.29.03 — Creation ID and user-drawn flag of new shapes

- Status: done
- Estimate: XS
- Depends on: T09.08.01
- Spec: FR-SHP-024, FR-SHP-026
- Files: src/PowerSharp/Shapes/ShapeCollection.cs
- Done when: A shape made by the API gets a creation ID, and the user-drawn flag on layouts and masters; shapes read from a file keep theirs; undo restores both.
- Tests: tests/PowerSharp.Tests/Shapes/NewShapeIdentityTests.cs.

#### T09.29.04 — Connector ends after a geometry change

- Status: done
- Estimate: S
- Depends on: T09.28.01
- Spec: FR-SHP-088
- Files: src/PowerSharp/Shapes/Shape.Geometry.cs
- Done when: Setting the geometry of a shape detaches only connector ends whose site no longer exists, in the same undo step.
- Tests: tests/PowerSharp.Tests/Shapes/GeometryChangeConnectorTests.cs.
