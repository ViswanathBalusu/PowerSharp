# E03 — Display list and rendering contract

- Status: todo
- Milestones: M2, M3, M4
- Priority: P0
- Spec: [03-display-list.md](../spec/03-display-list.md)
- Depends on: E01, E04
- Goal: `PowerSharp.Graphics` provides the immutable, backend-neutral display list with its builder, shared path geometry, paint evaluators, effect and image descriptors, glyph runs, backend contract with one shared fallback planner, debug and binary serializations and a conformance-scene library, so that scene construction, every backend and the native core agree on one drawing contract.

## Scope

Display-list types and resources, the builder (balance, validation, interning, sub-lists, bounds, limits, element annotations), path geometry (arcs, flattening, bounds, stroker, dasher, hairlines, hit testing, union), paints and their reference evaluators, layer parameters, effect stacks and their bounds, image resources with the materializer contract and pass-through rules, glyph runs with cluster maps, synthetic styles and vertical orientation, the backend interface with capability negotiation, fallback planner and raster-island contract, the debug text format with snapshot helpers and content hash, the `PSDL` binary encoding with a managed decoder and golden files for E26, performance budgets, and the conformance-scene library.

Out of scope: turning model objects into commands (E24), rasterization and the island renderer implementation (E25), font parsing and shaping (E12), image decoding and image-effect pixel algorithms (E14), the native decoder (E26), PDF, XPS, SVG and HTML backends (E27–E30).

## Exit criteria

1. Every type of spec 03 §4 exists in `PowerSharp.Graphics` as an immutable public type with a baselined API and XML documentation.
2. The builder rejects unbalanced scopes and invalid input, interns resources, supports sub-lists, limits, element annotations and per-command bounds; the typical slide builds in under 2 ms and allocates under 512 KB.
3. Flattening, bounds, stroking, dashing and hit testing pass the property-based suite; union is available at M4.
4. Reference evaluators exist for every paint kind and their analytic fixtures are shared with E25 and E26.
5. The fallback planner covers every row of spec 03 §5.2, and island bounds and resolution follow §5.1 with diagnostics.
6. Debug text writer and reader round-trip every conformance scene; snapshot helpers are used by E24 tests.
7. The binary format is documented, the encoder and managed decoder round-trip, golden files are shared with E26, and the decoder is fuzzed.
8. The conformance-scene library covers TR-DLS-002 and is consumed by E25 visual tests and E26 parity tests.

## Stories

### S03.01 — Core display-list types

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T01.01.02, S04.01
- Spec: IR-DLS-001..008
- Story: As a backend or scene-construction implementer, I want the display list's value types, typed resource IDs and compact command representation, so that every producer and consumer shares one precise vocabulary.
- Acceptance criteria:
  1. `DisplayList`, `PageInfo`, `Command`, `ColorF`, typed resource IDs and float geometry types exist with the semantics of spec 03 §3–4.
  2. `Command` contains no object references and a display list enumerates without allocating.
  3. A built display list can be read from eight threads concurrently with identical results.
  4. No public type exposes `System.Drawing` types.

#### T03.01.01 — Premultiplied colour and 8-bit colour conversion

- Status: done
- Estimate: S
- Depends on: T04.03.01, T04.03.05
- Spec: IR-DLS-002, IR-DLS-007
- Files: src/PowerSharp.Graphics/PremultipliedColorF.cs, src/PowerSharp.Graphics/ColorFExtensions.cs
- Done when: The display list uses `ColorF` from PowerSharp.Primitives (T04.03.01) and converts EMU with `ToPagePoints` (FR-CORE-025); it defines no colour type of its own. `PremultipliedColorF` exists, `Premultiply()` and `Unpremultiply()` extensions on `ColorF` reject NaN and infinities, and `FromRgba8`/`ToRgba8` quantize through the chapter 04 `Quantization` of T04.03.05 (tie rule of FR-CORE-198).
- Tests: tests/PowerSharp.Graphics.Tests/PremultipliedColorFTests.cs (8-bit round trip for all 256 values, premultiply and unpremultiply at alpha 0, 1/255 and 1, NaN rejection).

#### T03.01.02 — Matrix helpers and integer pixel size

- Status: done
- Estimate: S
- Depends on: T04.02.05, T04.02.06
- Spec: IR-DLS-008
- Files: src/PowerSharp.Graphics/Geometry/MatrixMath.cs, src/PowerSharp.Graphics/Geometry/Size2I.cs
- Done when: Display-list geometry uses `SizeF`, `RectangleF` (T04.02.05) and `Affine` (T04.02.06) from PowerSharp.Primitives, with `System.Numerics.Vector2` points; this task adds only the integer pixel size `Size2I` and `MatrixMath.AxisScales`, `GeometricMeanScale` and `IsAxisAligned` for `Matrix3x2` in the row-vector convention of spec 03 §3 (invertibility comes from `Affine.TryInvert`).
- Tests: tests/PowerSharp.Graphics.Tests/Geometry/MatrixMathTests.cs (rotation by 30°, skew, non-uniform scale, singular matrix) and Size2ITests.cs.

#### T03.01.03 — Typed resource IDs and resource tables

- Status: done
- Estimate: S
- Depends on: none
- Spec: IR-DLS-003, IR-DLS-006
- Files: src/PowerSharp.Graphics/Resources/ResourceIds.cs, src/PowerSharp.Graphics/Resources/DisplayListResources.cs
- Done when: `PathId`, `PaintId`, `StrokeId`, `ImageId`, `GlyphRunId`, `SubListId`, `LinkId` and `TagId` are `readonly record struct`s over `int`; `DisplayListResources` holds immutable arrays per kind with typed indexers and `TryGet` methods and exposes counts; tables are frozen when the builder finishes.
- Tests: tests/PowerSharp.Graphics.Tests/Resources/DisplayListResourcesTests.cs (typed lookup, out-of-range `ArgumentOutOfRangeException`, frozen tables unchanged after builder reuse).

#### T03.01.04 — Opcodes, Command struct and payload side tables

- Status: done
- Estimate: M
- Depends on: T03.01.03
- Spec: IR-DLS-001, IR-DLS-004
- Files: src/PowerSharp.Graphics/Commands/Opcode.cs, src/PowerSharp.Graphics/Commands/Command.cs, src/PowerSharp.Graphics/Commands/CommandViews.cs
- Done when: `Opcode` lists every command of spec 03 §4.1 plus `BeginElement`/`EndElement` (FR-DLS-019); `Command` is an unmanaged struct of at most 16 bytes (opcode and payload index); side tables hold matrices, clip parameters, layer parameters, image draw parameters, glyph-run draw parameters, tags and link targets; typed read-only views (`FillPathView`, `DrawImageView`, …) expose the fields of each opcode.
- Tests: tests/PowerSharp.Graphics.Tests/Commands/CommandTests.cs asserts `RuntimeHelpers.IsReferenceOrContainsReferences<Command>() == false`, `Unsafe.SizeOf<Command>() <= 16`, and that each view returns the fields stored for its opcode.

#### T03.01.05 — DisplayList, PageInfo and the shared test-utilities project

- Status: done
- Estimate: S
- Depends on: T03.01.04, T03.01.01, T03.01.02
- Spec: IR-DLS-001, IR-DLS-005, IR-DLS-006
- Files: src/PowerSharp.Graphics/DisplayList.cs, src/PowerSharp.Graphics/PageInfo.cs, src/PowerSharp.Graphics/PageKind.cs, src/PowerSharp.Graphics/PublicAPI.Unshipped.txt, tests/PowerSharp.Graphics.Testing/PowerSharp.Graphics.Testing.csproj
- Done when: `DisplayList` exposes `PageSize`, `Background`, `Info`, `Commands` (`ReadOnlySpan<Command>`), `Resources` and per-command bounds storage, with no mutating members; `PageInfo` carries kind (`Slide`, `NotesPage`, `HandoutPage`, `ShapeThumbnail`, `Other`), index, label, language tag and the source element ref string; the non-shipped `tests/PowerSharp.Graphics.Testing` project exists for helpers used by E03, E24, E25 and E27 tests; public API is baselined with XML docs.
- Tests: tests/PowerSharp.Graphics.Tests/DisplayListTests.cs (eight threads enumerate the same list and compare results; a reflection check over the public surface finds no setters or mutable collections).

### S03.02 — Display-list builder

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.01
- Spec: FR-DLS-010..019
- Story: As a scene-construction implementer, I want a builder that keeps scopes balanced, validates input, interns resources, builds sub-lists, computes bounds and records element annotations, so that every display list is well-formed and compact by construction.
- Acceptance criteria:
  1. Unbalanced or mismatched scopes and references to missing resources are rejected with messages naming the scope or resource.
  2. Structurally equal paths, paints, strokes and images get one resource ID.
  3. Sub-lists share resources, cannot reference unfinished sub-lists and respect the nesting limit.
  4. Every drawing command and scope has conservative page-space bounds, and every annotated element has bounds.
  5. Size limits come from the resource limits and fail with `ResourceLimitExceededException`.

#### T03.02.01 — Scope stack and balance validation

- Status: done
- Estimate: M
- Depends on: T03.01.05, T03.05.01
- Spec: FR-DLS-010, FR-DLS-012
- Files: src/PowerSharp.Graphics/Building/DisplayListBuilder.cs, src/PowerSharp.Graphics/Building/ScopeStack.cs, src/PowerSharp.Graphics/Building/BuilderScopes.cs
- Done when: The builder has push and pop methods for transform, clip, glyph clip, layer, tag and artifact scopes plus `ref struct` helpers usable with `using` (`builder.Transform(m)`, `builder.Layer(p)`); a pop that does not match the innermost open scope throws `InvalidOperationException` naming both scopes; `Build()` with open scopes throws listing them innermost first; transforms pre-multiply the current transform as in spec 03 §4.1.
- Tests: tests/PowerSharp.Graphics.Tests/Building/BuilderScopeTests.cs (balanced nesting 100 deep, mismatched pop, unclosed scopes at `Build()`, current-transform composition order).

#### T03.02.02 — Input validation and resource existence

- Status: done
- Estimate: S
- Depends on: T03.02.01, T03.03.01, T03.04.01
- Spec: FR-DLS-010, FR-DLS-013
- Files: src/PowerSharp.Graphics/Building/BuilderValidation.cs
- Done when: Every builder entry point rejects non-finite coordinates, matrices and colors, negative stroke widths, odd-count or non-positive dash arrays, opacity outside [0, 1], empty gradient stop lists and resource IDs not issued by this builder, with `ArgumentException` naming the parameter and field (`stroke.DashArray[3]`).
- Tests: tests/PowerSharp.Graphics.Tests/Building/BuilderValidationTests.cs with one data row per rejected input and the expected parameter name.

#### T03.02.03 — Structural interning of resources

- Status: done
- Estimate: M
- Depends on: T03.02.01, T03.03.01, T03.04.01, T03.06.01, T03.07.02
- Spec: FR-DLS-011, FR-DLS-014
- Files: src/PowerSharp.Graphics/Building/ResourceInterner.cs, src/PowerSharp.Graphics/Building/StructuralHasher.cs
- Done when: Paths, paints, strokes, images and glyph runs are interned by structural equality with exact float bit comparison; hashing uses `XxHash3` from `System.IO.Hashing` over a canonical byte form with full comparison on collision; IDs are assigned in first-use order, so the same build sequence always yields the same IDs.
- Tests: tests/PowerSharp.Graphics.Tests/Building/InterningTests.cs (identical paths share an ID; `0f` and `-0f` do not; 10,000 distinct paths get distinct IDs; two builds of the same sequence yield identical resource tables).

#### T03.02.04 — Sub-lists and DrawList nesting

- Status: done
- Estimate: M
- Depends on: T03.02.01
- Spec: FR-DLS-015
- Files: src/PowerSharp.Graphics/Building/SubListBuilder.cs, src/PowerSharp.Graphics/Building/DisplayListBuilder.cs
- Done when: `BeginSubList()` returns a nested builder sharing the parent's interner and resource tables; `EndSubList()` returns a `SubListId` usable by `DrawList`, `PatternPaint`, soft masks and vector images; drawing an unfinished sub-list throws (so cycles cannot be built); `DrawList` nesting deeper than the limit (default 32) throws.
- Tests: tests/PowerSharp.Graphics.Tests/Building/SubListTests.cs (a path used in parent and sub-list gets one ID; unfinished sub-list reference throws; depth 33 throws; a sub-list used by two `DrawList` commands is stored once).

#### T03.02.05 — Conservative per-command and per-scope bounds

- Status: done
- Estimate: M
- Depends on: T03.02.04, T03.03.04, T03.05.03, T03.06.05, T03.07.02
- Spec: FR-DLS-016
- Files: src/PowerSharp.Graphics/Building/BoundsTracker.cs
- Done when: Fill bounds are tight path bounds under the current transform; stroke bounds inflate by half the width times the larger of the miter limit and √2 (square caps); hairlines inflate by 1 pt; glyph-run bounds use font ascent, descent and advances; image bounds are the transformed unit square; `DrawList` bounds are the sub-list bounds under its matrix; layer bounds are the union of children expanded by the effect bounds of S03.05 and intersected with the layer clip; bounds are stored per command.
- Tests: tests/PowerSharp.Graphics.Tests/Building/BoundsTests.cs with analytic expectations for each command kind, a rotated stroke and a layer with an outer shadow.

#### T03.02.06 — Builder size limits

- Status: done
- Estimate: S
- Depends on: T03.02.04, S05.02
- Spec: FR-DLS-017
- Files: src/PowerSharp.Graphics/Building/BuilderLimits.cs, src/PowerSharp.Graphics/Building/DisplayListBuilder.cs
- Done when: `BuilderLimits` reads maximum commands, path points, resources per kind and sub-list depth from the resource-limits options of E05 (defaults 1,000,000 commands, 10,000,000 path points, 100,000 resources per kind, depth 32); exceeding one throws `ResourceLimitExceededException` with the limit name and value.
- Tests: tests/PowerSharp.Graphics.Tests/Building/BuilderLimitTests.cs with small limits for each kind.

#### T03.02.07 — Dropping commands that cannot draw

- Status: done
- Estimate: S
- Depends on: T03.02.05
- Spec: FR-DLS-018
- Files: src/PowerSharp.Graphics/Building/NoOpFilter.cs
- Done when: The builder skips fills and strokes of empty paths, drawing inside a clip whose bounds are empty, and layers with opacity 0 (including their content), while always keeping `Link`, tag, artifact and element-annotation commands; `DisplayList.DroppedCommandCount` reports the number skipped.
- Tests: tests/PowerSharp.Graphics.Tests/Building/NoOpFilterTests.cs (each skipped case, links inside a zero-opacity layer kept, count reported).

#### T03.02.08 — Element annotations for vision marks and hit testing

- Status: done
- Estimate: M
- Depends on: T03.02.05
- Spec: FR-DLS-019
- Files: src/PowerSharp.Graphics/Building/ElementAnnotations.cs, src/PowerSharp.Graphics/ElementIndex.cs
- Done when: `BeginElement(string canonicalRef)`/`EndElement()` scopes nest (group → child shape) and draw nothing; `DisplayList.Elements` returns an `ElementIndex` mapping each ref to its page-space bounds (union of its commands' bounds, including commands inside sub-lists drawn within the scope) and to its command range; annotations survive interning and are listed in debug text.
- Tests: tests/PowerSharp.Graphics.Tests/Building/ElementAnnotationTests.cs (nested group bounds, element drawn through a sub-list, element with only a link command, unbalanced `EndElement` rejected).

#### T03.02.09 — Importing a display list as a sub-list

- Status: done
- Estimate: S
- Depends on: T03.02.03, T03.02.04
- Spec: FR-DLS-102, FR-DLS-015
- Files: src/PowerSharp.Graphics/Building/DisplayListBuilder.Import.cs, tests/PowerSharp.Graphics.Tests/Building/ImportSubListTests.cs
- Done when: `DisplayListBuilder.ImportSubList(DisplayList source)` returns a `SubListId` whose commands draw exactly as the source, with every resource copied into the parent's tables under new typed IDs and interned against existing identical resources; nesting depth and size limits count the imported content.
- Tests: ImportSubListTests (a two-level source with shared paints keeps one copy, IDs never collide, debug text of `DrawList` of the import equals the source's commands, depth limit enforced).

### S03.03 — Path geometry

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.01
- Spec: FR-DLS-020..029, NFR-DLS-003, TR-DLS-003
- Story: As a backend implementer, I want one shared implementation of arcs, flattening, bounds, stroking, dashing, hairline policy and hit testing, so that every backend and both rasterizers produce the same geometry.
- Acceptance criteria:
  1. Arcs convert to cubics within 0.03% radial error.
  2. Flattening stays within tolerance and is bit-identical across platforms.
  3. Stroke outlines have the specified width, joins, caps and miter fallback; dashes have the specified lengths, offsets and caps.
  4. Property-based tests over seeded random paths pass for bounds, flattening, stroking and dashing.

#### T03.03.01 — Path, PathBuilder, fill rules and StrokeStyle

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-DLS-020, FR-DLS-022, FR-DLS-013
- Files: src/PowerSharp.Graphics/Paths/Path.cs, src/PowerSharp.Graphics/Paths/PathBuilder.cs, src/PowerSharp.Graphics/Paths/PathVerb.cs, src/PowerSharp.Graphics/Paths/FillRule.cs, src/PowerSharp.Graphics/Paths/StrokeStyle.cs
- Done when: `Path` is immutable (verb bytes and `Vector2` points) with subpath enumeration, structural equality and a lazily cached bounds slot; `PathBuilder` implements `MoveTo`, `LineTo`, `QuadTo`, `CubicTo` and `Close`, starts the next subpath at the closed subpath's start, inserts an implicit `MoveTo` when drawing starts without one, and keeps zero-length subpaths; `StrokeStyle` (width ≥ 0, cap `Flat`/`Square`/`Round`, join `Miter`/`Round`/`Bevel`, miter limit ≥ 1 default 10, dash array and offset, `CapsOnDashes`) validates per FR-DLS-013.
- Tests: tests/PowerSharp.Graphics.Tests/Paths/PathBuilderTests.cs (verb sequences, close semantics, zero-length subpaths, equality and hash) and StrokeStyleTests.cs (validation rows).

#### T03.03.02 — Arc conversion

- Status: done
- Estimate: S
- Depends on: T03.03.01
- Spec: FR-DLS-023
- Files: src/PowerSharp.Graphics/Paths/ArcConverter.cs, src/PowerSharp.Graphics/Paths/PathBuilder.cs
- Done when: `PathBuilder.ArcTo` accepts center form (center, radii, x-axis rotation, start angle, sweep) and the SVG endpoint form (radii, rotation, large-arc and sweep flags, end point, with out-of-range radii scaled up as in SVG 1.1 Appendix F.6); arcs split into segments of at most 90° using control distance k = 4/3·tan(θ/4); zero radii produce a line; sweeps clamp to ±360°.
- Tests: tests/PowerSharp.Graphics.Tests/Paths/ArcConverterTests.cs samples 1,000 points per segment and asserts radial error ≤ 0.03% of the radius; endpoint-form cases for each flag combination, too-small radii and coincident endpoints.

#### T03.03.03 — Flattening with Wang's formula

- Status: done
- Estimate: M
- Depends on: T03.03.01
- Spec: FR-DLS-024, NFR-DLS-003, TR-DLS-003
- Files: src/PowerSharp.Graphics/Paths/Flattener.cs
- Done when: Quadratic and cubic segments flatten to polylines whose maximum distance from the curve is within the tolerance (default 0.1 device pixel, given in target space), with segment counts from Wang's formula (cubic: ⌈√(0.75·M/tol)⌉, quadratic: ⌈√(0.25·M/tol)⌉, M = largest second difference of the control points); evaluation uses a fixed operation order without fused multiply-add so results are bit-identical on x64 and arm64; output goes to a caller-supplied buffer writer.
- Tests: tests/PowerSharp.Graphics.Tests/Paths/FlattenerTests.cs (seeded random curves: distance from 64 samples per curve to the polyline ≤ tolerance; a golden point list compared bit for bit on every Tier 1 CI leg; zero allocations with a supplied buffer after warm-up).

#### T03.03.04 — Tight bounds and path transform

- Status: done
- Estimate: S
- Depends on: T03.03.01
- Spec: FR-DLS-021, FR-DLS-025, TR-DLS-003
- Files: src/PowerSharp.Graphics/Paths/PathBounds.cs, src/PowerSharp.Graphics/Paths/PathTransform.cs
- Done when: Bounds come from segment endpoints and the roots of each curve's derivative (quadratic and cubic extrema); `Path.Bounds` is cached thread-safely; `PathTransform.Transform(path, matrix)` maps every point (affine maps keep curve types) and bounds of the result are recomputed from the transformed geometry.
- Tests: tests/PowerSharp.Graphics.Tests/Paths/PathBoundsTests.cs (cubic with control points far outside, rotated ellipse vs analytic bounds within 1e-4 pt, property test: every flattened point lies inside the bounds).

#### T03.03.05 — Stroker: offsets, joins, caps and miter fallback

- Status: done
- Estimate: L
- Depends on: T03.03.03, T03.03.04
- Spec: FR-DLS-026, FR-DLS-021, NFR-DLS-003, TR-DLS-003
- Files: src/PowerSharp.Graphics/Paths/Stroker.cs, src/PowerSharp.Graphics/Paths/StrokeJoins.cs, src/PowerSharp.Graphics/Paths/StrokeCaps.cs
- Done when: `Stroker.Stroke(path, style, transform, tolerance)` returns a nonzero-fillable outline: the centerline is flattened at half the tolerance and offset by w/2 on both sides; joins `Miter` (falls back to `Bevel` when 1/sin(θ/2) exceeds the miter limit), `Round` and `Bevel`; caps `Flat`, `Square` (extends by w/2) and `Round`; closed subpaths join at their start; zero-length subpaths produce a circle for round caps, an axis-aligned square for square caps and nothing for flat caps; width 0 is rejected (hairlines stay hairlines, FR-DLS-028).
- Tests: tests/PowerSharp.Graphics.Tests/Paths/StrokerTests.cs (outline distance from the centerline in [w/2 − tol, w/2 + tol] at sampled points away from joins and caps; miter/bevel switch just below and above the limit angle for limit 10; round-join radius; each cap; closed rectangle without a cap; zero-length cases; seeded random property test).

#### T03.03.06 — Dasher

- Status: done
- Estimate: M
- Depends on: T03.03.03
- Spec: FR-DLS-027, TR-DLS-003
- Files: src/PowerSharp.Graphics/Paths/Dasher.cs
- Done when: `Dasher.Dash(path, dashArray, offset, tolerance)` walks arc length along the flattened centerline, starts at the offset modulo the pattern length (negative offsets supported), splits at dash boundaries, keeps a dash continuous across joins, restarts the pattern for each subpath, and marks which dash ends are original subpath ends so the stroker applies caps to every dash when `CapsOnDashes` is true and only to original ends otherwise.
- Tests: tests/PowerSharp.Graphics.Tests/Paths/DasherTests.cs (summed dash lengths on a straight line, offset larger than the pattern, negative offset, dash spanning a corner, restart per subpath, cap marking for both flag values, seeded random property test of total dash length).

#### T03.03.07 — Hairline policy and hit testing

- Status: done
- Estimate: S
- Depends on: T03.03.03
- Spec: FR-DLS-028, FR-DLS-029
- Files: src/PowerSharp.Graphics/Paths/HitTester.cs, src/PowerSharp.Graphics/Paths/Hairline.cs
- Done when: `Hairline.IsHairline(style)` identifies width 0 and documents that backends draw one device pixel wide; `HitTester.ContainsPoint(path, point, fillRule, tolerance)` computes the winding number on the flattened path; `HitTester.IsOnStroke(path, style, point, tolerance)` measures distance to the centerline (≤ w/2 + tolerance; hairlines use the tolerance alone).
- Tests: tests/PowerSharp.Graphics.Tests/Paths/HitTesterTests.cs (self-intersecting star under both fill rules, points on edges within tolerance, stroke hit near a miter join, hairline hit).

#### T03.03.08 — Float precision study for large pages

- Status: done
- Estimate: S
- Depends on: T03.03.04
- Spec: TR-DLS-007, IR-DLS-007
- Files: tests/PowerSharp.Graphics.Tests/Precision/FloatPrecisionTests.cs, docs/spec/03-display-list.md
- Done when: A test places content on a 56-inch (4032 pt) page under eight nested transforms (rotations, scales 0.01–100, translations) and measures the page-space error of `float` against a `double` reference; the result (maximum error in points and in device pixels at 600 DPI) is recorded in the PR and open question 1 of spec 03 is closed with the decision (keep `float`, or switch path coordinates to `double`).
- Tests: tests/PowerSharp.Graphics.Tests/Precision/FloatPrecisionTests.cs asserts the measured error stays below 1/64 device pixel at 600 DPI, or documents the failure that triggers the switch.

#### T03.03.09 — DeterministicMath in geometry and paint evaluation

- Status: done
- Estimate: S
- Depends on: T04.02.01, T04.02.02, T03.03.02
- Spec: FR-DLS-103
- Files: src/PowerSharp.Graphics/PowerSharp.Graphics.csproj, eng/BannedSymbols.Math.txt, docs/rendering/determinism.md
- Done when: Arc conversion, flattening, stroking, gradients and effect evaluators call `DeterministicMath` for sin, cos, tan, atan2, exp, log and pow; a banned-symbol file makes `System.Math`/`MathF` transcendental methods a build error in PowerSharp.Graphics (basic arithmetic, `Sqrt`, `Abs`, `Min`, `Max` and rounding stay allowed).
- Tests: tests/PowerSharp.Graphics.Tests/Determinism/GeometryHashTests.cs compares content hashes of the conformance scenes with committed values recorded on another OS in CI.

### S03.04 — Paints and reference evaluators

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.01
- Spec: FR-DLS-030..037, TR-DLS-005
- Story: As a rasterizer or vector-backend implementer, I want every paint kind representable with normalized stops and a reference evaluator that defines its color at any point, so that all backends agree on gradients, patterns and image fills.
- Acceptance criteria:
  1. Solid, linear, radial, rect, shape, pattern and image paints exist with their fields from spec 03 §4.3.
  2. Stops are normalized; interpolation space, alpha interpolation and extend mode are recorded.
  3. The reference evaluator matches analytic values at stop boundaries, extend regions and focus regions.
  4. Commands with non-invertible paint transforms are dropped with `PS0304`.

#### T03.04.01 — Paint types and gradient stops

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-DLS-030, FR-DLS-031, FR-DLS-032, FR-DLS-036
- Files: src/PowerSharp.Graphics/Paints/Paint.cs, src/PowerSharp.Graphics/Paints/SolidPaint.cs, src/PowerSharp.Graphics/Paints/LinearGradientPaint.cs, src/PowerSharp.Graphics/Paints/RadialGradientPaint.cs, src/PowerSharp.Graphics/Paints/RectGradientPaint.cs, src/PowerSharp.Graphics/Paints/ShapeGradientPaint.cs, src/PowerSharp.Graphics/Paints/PatternPaint.cs, src/PowerSharp.Graphics/Paints/ImagePaint.cs, src/PowerSharp.Graphics/Paints/GradientStops.cs
- Done when: `Paint` is an abstract class with exactly the seven sealed kinds of spec 03 §4.3 and structural equality; `GradientStops` clamps offsets to [0, 1], stable-sorts by offset keeping input order for equal offsets, and treats a single stop as solid; gradients carry `GradientSpace` (`Srgb`, `LinearSrgb`), `AlphaInterpolation` (`Premultiplied`, `Straight`), `ExtendMode` (`Pad`, `Repeat`, `Reflect`) and a transform; `PatternPaint` holds a tile sub-list or tile image, tile rectangle and transform; `ImagePaint` holds image, tile mode (none, tile, flip X, flip Y, flip XY), nine-position alignment, scale X/Y and transform.
- Tests: tests/PowerSharp.Graphics.Tests/Paints/PaintTypeTests.cs and GradientStopsTests.cs (clamping, stable sort, hard stops, single stop, equality of equivalent paints).

#### T03.04.02 — Paint transforms and the non-invertible case

- Status: done
- Estimate: S
- Depends on: T03.04.01, T03.02.02, T05.01.01
- Spec: FR-DLS-037
- Files: src/PowerSharp.Graphics/Paints/PaintSpace.cs, src/PowerSharp.Graphics/Building/BuilderValidation.cs
- Done when: Paint space is defined as paint transform × current transform; the builder computes it for each fill or stroke and drops the command when it is not invertible, reporting `PS0304` (warning, with page index and paint kind) to the diagnostics sink.
- Tests: tests/PowerSharp.Graphics.Tests/Paints/PaintSpaceTests.cs (composition order; singular matrix drops the command and a recording sink receives `PS0304`).

#### T03.04.03 — Reference evaluator for solid, linear and radial paints

- Status: done
- Estimate: M
- Depends on: T03.04.01
- Spec: FR-DLS-033, FR-DLS-034, FR-DLS-032
- Files: src/PowerSharp.Graphics/Paints/Evaluation/PaintEvaluator.cs, src/PowerSharp.Graphics/Paints/Evaluation/GradientRamp.cs, src/PowerSharp.Graphics/Paints/Evaluation/AxialShading.cs, src/PowerSharp.Graphics/Paints/Evaluation/RadialShading.cs
- Done when: `PaintEvaluator.Evaluate(paint, pagePoint)` returns a straight-alpha `ColorF`; the ramp interpolates linearly per component in sRGB-encoded or linear-light space and in premultiplied or straight alpha as recorded; axial t is the projection onto the start–end axis; radial follows the two-circle model of ISO 32000-2 §8.7.4.5 (largest s with r(s) ≥ 0, focal point on or outside the end circle handled); `Pad`, `Repeat` and `Reflect` map t outside [0, 1].
- Tests: tests/PowerSharp.Graphics.Tests/Paints/LinearRadialEvaluatorTests.cs with analytic values at stop boundaries, beyond both ends for each extend mode, at the focal point, and for a focal point outside the end circle.

#### T03.04.04 — Reference evaluator for rect and shape gradients

- Status: done
- Estimate: M
- Depends on: T03.04.03, T03.03.03
- Spec: FR-DLS-035
- Files: src/PowerSharp.Graphics/Paints/Evaluation/RectGradient.cs, src/PowerSharp.Graphics/Paints/Evaluation/ShapeGradient.cs, src/PowerSharp.Graphics/Paints/Evaluation/DistanceField.cs
- Done when: Rect t = max(|dx|/hx, |dy|/hy) between the focus rectangle and the bounds, clamped, 0 inside the focus rectangle; shape t = d_focus / (d_focus + d_boundary) using exact point-to-segment distances on the flattened boundary; `DistanceField.Build(path, focus, pixelSize)` produces a device-resolution field for rasterizers whose error against the exact distance is below 0.5 device pixel.
- Tests: tests/PowerSharp.Graphics.Tests/Paints/RectShapeGradientTests.cs (t = 0 in focus, t = 1 on bounds, analytic midpoints; a circular shape gradient matches a radial gradient within 1e-3; distance-field error bound on three shapes).

#### T03.04.05 — Reference evaluator for pattern and image paints

- Status: done
- Estimate: M
- Depends on: T03.04.03, T03.06.03
- Spec: FR-DLS-033, FR-DLS-036
- Files: src/PowerSharp.Graphics/Paints/Evaluation/TileMapping.cs, src/PowerSharp.Graphics/Paints/Evaluation/PatternEvaluator.cs, src/PowerSharp.Graphics/Paints/Evaluation/ImagePaintEvaluator.cs, src/PowerSharp.Graphics/Paints/Evaluation/ITileSource.cs
- Done when: `TileMapping` maps a page point to (tile index, point in tile) with alignment, scale and flips (mirror on odd tile indices per axis for flip modes; no repetition for mode none); pattern tiles come from an `ITileSource` (so Graphics needs no rasterizer); image paints sample through `IImageMaterializer` with nearest and bilinear filtering.
- Tests: tests/PowerSharp.Graphics.Tests/Paints/TileMappingTests.cs (each alignment position, each flip mode at tile indices −1, 0, 1, 2, mode none outside the tile).

#### T03.04.06 — Analytic paint fixtures shared with E25 and E26

- Status: done
- Estimate: S
- Depends on: T03.04.04, T03.04.05
- Spec: TR-DLS-005
- Files: tests/fixtures/paints/README.md, tests/fixtures/paints/*.json, tests/PowerSharp.Graphics.Tests/Paints/PaintFixtureTests.cs
- Done when: JSON fixtures list, per paint kind and extend mode, the paint definition and expected colors at sampled points (stop boundaries, extend regions, focus regions) with tolerances; the managed evaluator passes them; the README states that E25 and E26 tests consume the same files.
- Tests: tests/PowerSharp.Graphics.Tests/Paints/PaintFixtureTests.cs loads every fixture and asserts each sample within its tolerance.

### S03.05 — Layers and effects

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.01
- Spec: FR-DLS-040..046
- Story: As a backend implementer, I want layer parameters, soft masks and validated effect stacks with exact bounds expansion and a fixed composition plan, so that effects are rendered identically and raster islands are sized correctly.
- Acceptance criteria:
  1. Layers carry opacity, the 16 blend modes, isolation, clip, soft mask, effect stack and bounds hint.
  2. Effect fields are validated and each effect reports its output bounds.
  3. Pass-through layers are detected.
  4. The composition plan orders effects as in spec 03 §4.5 regardless of input order.

#### T03.05.01 — LayerParams, BlendMode and SoftMask

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-DLS-040, FR-DLS-042, FR-DLS-045
- Files: src/PowerSharp.Graphics/Layers/LayerParams.cs, src/PowerSharp.Graphics/Layers/BlendMode.cs, src/PowerSharp.Graphics/Layers/SoftMask.cs
- Done when: `LayerParams` matches spec 03 §4.5 with validation (opacity in [0, 1]); `BlendMode` lists the 16 W3C Compositing Level 1 modes; `SoftMask` has kind (`Alpha`, `Luminosity`), sub-list, backdrop color (luminosity) and an optional 256-entry transfer table; `LayerParams.IsPassThrough` is true for opacity 1, `Normal`, no mask, no clip and no effects.
- Tests: tests/PowerSharp.Graphics.Tests/Layers/LayerParamsTests.cs (validation, pass-through truth table, mask equality).

#### T03.05.02 — Effect primitives and EffectStack

- Status: done
- Estimate: M
- Depends on: T03.05.01
- Spec: FR-DLS-043
- Files: src/PowerSharp.Graphics/Effects/Effect.cs, src/PowerSharp.Graphics/Effects/OuterShadowEffect.cs, src/PowerSharp.Graphics/Effects/InnerShadowEffect.cs, src/PowerSharp.Graphics/Effects/GlowEffect.cs, src/PowerSharp.Graphics/Effects/SoftEdgeEffect.cs, src/PowerSharp.Graphics/Effects/ReflectionEffect.cs, src/PowerSharp.Graphics/Effects/BlurEffect.cs, src/PowerSharp.Graphics/Effects/FillOverlayEffect.cs, src/PowerSharp.Graphics/Effects/EffectStack.cs
- Done when: One sealed record per effect of spec 03 §4.5 with every listed field (alignment as a nine-position enum, angles in radians) and validation (non-negative radii and distances, opacities and positions in [0, 1], finite angles, non-zero scale factors); `EffectStack` is an immutable ordered list with structural equality.
- Tests: tests/PowerSharp.Graphics.Tests/Effects/EffectValidationTests.cs with one row per invalid field per effect, plus equality tests.

#### T03.05.03 — Effect bounds expansion

- Status: done
- Estimate: M
- Depends on: T03.05.02, T03.01.02
- Spec: FR-DLS-044
- Files: src/PowerSharp.Graphics/Effects/EffectBounds.cs
- Done when: `EffectBounds.Compute(contentBounds, stack)` returns the union of content bounds and each effect's output bounds: outer shadow scaled and skewed about its alignment anchor, offset by distance along the direction, grown by 3σ (σ = blur radius / 2); reflection mirrored about the edge given by its alignment, scaled, offset by distance and grown by 3σ; glow grown by its radius; blur grown by 3σ when it grows bounds; soft edge, inner shadow and fill overlay add nothing.
- Tests: tests/PowerSharp.Graphics.Tests/Effects/EffectBoundsTests.cs with analytic expectations per effect, a skewed shadow, a bottom-aligned reflection and a full stack.

#### T03.05.04 — Effect length and direction conversion

- Status: done
- Estimate: S
- Depends on: T03.05.02
- Spec: FR-DLS-046
- Files: src/PowerSharp.Graphics/Effects/EffectSpace.cs
- Done when: `EffectSpace.ToPageLength(length, transform)` multiplies by the geometric mean of the transform's axis scales; `ToPageDirection(angle, transform)` maps a direction vector through the linear part and returns its angle; both are used by scene construction (E24) so effect values are page-space as spec 03 §4.5 requires.
- Tests: tests/PowerSharp.Graphics.Tests/Effects/EffectSpaceTests.cs (uniform scale, non-uniform scale, rotation, flip).

#### T03.05.05 — Effect composition plan

- Status: done
- Estimate: S
- Depends on: T03.05.02
- Spec: FR-DLS-041
- Files: src/PowerSharp.Graphics/Effects/EffectCompositionPlan.cs
- Done when: `EffectCompositionPlan.Create(stack)` returns ordered passes: soft edge, blur, inner shadow, fill overlay applied to the content, then output layers bottom to top: reflection, outer shadow, glow, content; the order is a data table that E10 can change in one place when measurements of PowerPoint renders require it.
- Tests: tests/PowerSharp.Graphics.Tests/Effects/EffectCompositionPlanTests.cs (every permutation of a full stack yields the same plan; missing effects are omitted).

### S03.06 — Images

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.01, T01.07.01
- Spec: FR-DLS-050..055
- Story: As a backend implementer, I want image resources that describe source, crop, effects and vector content, a materializer contract with caching and explicit pass-through rules, so that images are processed once and embedded unchanged only when that is exact.
- Acceptance criteria:
  1. `ImageResource` carries every field of FR-DLS-051 including crop padding and vector sub-lists.
  2. Descriptors exist for all 17 DrawingML blip effects.
  3. The materializer contract caches by resource and size bucket and is thread-safe.
  4. Pass-through eligibility follows FR-DLS-054 exactly.

#### T03.06.01 — ImageResource and image source descriptor

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-DLS-050, FR-DLS-051
- Files: src/PowerSharp.Graphics/Images/ImageResource.cs, src/PowerSharp.Graphics/Images/ImageFormat.cs, src/PowerSharp.Graphics/Images/ImageColorSpace.cs
- Done when: `ImageResource` holds `BlobId`, format (`Png`, `Jpeg`, `Gif`, `Bmp`, `Tiff`, `WebP`, `Emf`, `Wmf`, `Svg`, `Other`), intrinsic pixel size, DPI, color space, optional ICC profile `BlobId`, a normalized crop rectangle that may extend beyond [0, 1] (transparent padding), the image-effect chain, and for vector formats the sub-list ID with its intrinsic size in points; structural equality supports interning.
- Tests: tests/PowerSharp.Graphics.Tests/Images/ImageResourceTests.cs (validation, crop with padding, equality, vector resource without pixel size).

#### T03.06.02 — Image-effect descriptors

- Status: done
- Estimate: M
- Depends on: T03.06.01
- Spec: FR-DLS-052
- Files: src/PowerSharp.Graphics/Images/Effects/ImageEffect.cs, src/PowerSharp.Graphics/Images/Effects/ImageEffects.cs, src/PowerSharp.Graphics/Images/Effects/ImageEffectChain.cs
- Done when: Sealed records exist for `alphaBiLevel` (threshold), `alphaCeiling`, `alphaFloor`, `alphaInv` (color), `alphaMod` (nested chain), `alphaModFix` (amount), `alphaRepl` (alpha), `biLevel` (threshold), `blur` (radius, grow), `clrChange` (from, to, use alpha), `clrRepl` (color), `duotone` (two colors), `fillOverlay` (paint, blend), `grayscl`, `hsl` (hue angle, saturation, luminance), `lum` (brightness, contrast) and `tint` (hue, amount), with ranges validated; `ImageEffectChain` keeps document order.
- Tests: tests/PowerSharp.Graphics.Tests/Images/ImageEffectTests.cs (one validation row per parameter, nested `alphaMod`, chain equality).

#### T03.06.03 — IImageMaterializer contract and cache

- Status: done
- Estimate: M
- Depends on: T03.06.02
- Spec: FR-DLS-053
- Files: src/PowerSharp.Graphics/Images/IImageMaterializer.cs, src/PowerSharp.Graphics/Images/MaterializedImage.cs, src/PowerSharp.Graphics/Images/MaterializationCache.cs, tests/PowerSharp.Graphics.Testing/FakeImageMaterializer.cs
- Done when: `Materialize(ImageResource, Size2I targetPixelSize, CancellationToken)` returns a `MaterializedImage` (premultiplied RGBA8 in a pooled buffer, size, stride, `IDisposable`); `MaterializationCache` wraps any implementation, buckets target sizes to the next power of two per axis capped at the intrinsic size, bounds memory with LRU eviction, and decodes each key once under concurrency; E14 provides the decoding implementation.
- Tests: tests/PowerSharp.Graphics.Tests/Images/MaterializationCacheTests.cs (bucket computation, hits, eviction under a small budget, 16 concurrent requests trigger one decode, buffers returned on dispose).

#### T03.06.04 — Pass-through eligibility

- Status: done
- Estimate: S
- Depends on: T03.06.02
- Spec: FR-DLS-054
- Files: src/PowerSharp.Graphics/Images/PassThrough.cs, src/PowerSharp.Graphics/Images/ImageResource.cs
- Done when: `ImageResource.IsPassThroughEligible` is true only with no effects, a full-image crop, no ICC conversion requirement and a raster format; `IsPassThroughEligibleFor(PassThroughFormats formats)` also requires the format to be in the backend's set.
- Tests: tests/PowerSharp.Graphics.Tests/Images/PassThroughTests.cs covering the full truth table of the five conditions.

#### T03.06.05 — DrawImage parameters and destination mapping

- Status: done
- Estimate: S
- Depends on: T03.06.01, T03.01.04
- Spec: FR-DLS-055
- Files: src/PowerSharp.Graphics/Images/ImageInterpolation.cs, src/PowerSharp.Graphics/Images/ImagePlacement.cs
- Done when: `DrawImage` stores the unit-square-to-destination matrix, normalized source rectangle, interpolation (`Nearest`, `Bilinear` default, `Bicubic`, `HighQuality`) and opacity; `ImagePlacement.Map(destRect, rotation, flipH, flipV)` builds the matrix used by scene construction.
- Tests: tests/PowerSharp.Graphics.Tests/Images/ImagePlacementTests.cs (corners of the unit square for flip H, flip V, 90° rotation and their combination).

#### T03.06.06 — Vector image resources

- Status: done
- Estimate: S
- Depends on: T03.06.01, T03.02.04
- Spec: FR-DLS-051, FR-DLS-055
- Files: src/PowerSharp.Graphics/Images/VectorImage.cs
- Done when: Vector images (EMF, WMF, SVG interpreted by E14) carry a sub-list in their intrinsic coordinate space (points) and an intrinsic size; `VectorImage.DestinationTransform(resource, drawMatrix)` maps intrinsic space into the unit square of `DrawImage`; backends that cannot draw sub-lists use the materializer's raster fallback.
- Tests: tests/PowerSharp.Graphics.Tests/Images/VectorImageTests.cs (transform composition with crop, raster fallback requested at the destination pixel size).

### S03.07 — Glyph runs

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.01, T03.03.01
- Spec: FR-DLS-060..065
- Story: As a text-layout or backend implementer, I want glyph runs that carry font references, positions, cluster maps, synthetic styles and orientation, so that rasterizers draw outlines and fixed-layout backends embed fonts with correct text extraction.
- Acceptance criteria:
  1. `IFontFaceRef` gives identity, outlines, metrics and the font program; E12 implements it and a box-glyph test face exists.
  2. Glyph runs validate their arrays and carry bidi level, language and source text.
  3. Cluster maps answer text-to-glyph and glyph-to-text queries for ligatures, decompositions and RTL runs.
  4. Synthetic bold, oblique and vertical orientation produce the same per-glyph geometry for every backend.

#### T03.07.01 — IFontFaceRef contract and box-glyph test face

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-DLS-061
- Files: src/PowerSharp.Graphics/Text/IFontFaceRef.cs, src/PowerSharp.Graphics/Text/FontFaceIdentity.cs, src/PowerSharp.Graphics/Text/FontProgram.cs, src/PowerSharp.Graphics/Text/FontFaceMetrics.cs, tests/PowerSharp.Graphics.Testing/BoxGlyphFontFace.cs
- Done when: `IFontFaceRef` exposes `Identity` (family, weight, stretch, style, face index, SHA-256 of the font program), `UnitsPerEm`, `GetOutline(uint glyphId)` returning a `Path` in em units, horizontal and vertical metrics (ascender, descender, line gap, advance per glyph) and `Program` (bytes as `ReadOnlyMemory<byte>` or `BlobId`, format `TrueType`, `Cff`, `Cff2`, `Woff2`); `BoxGlyphFontFace` is a team-authored synthetic face (glyph n is a box with a notch encoding n) used by tests and conformance scenes without font licensing concerns.
- Tests: tests/PowerSharp.Graphics.Tests/Text/FontFaceIdentityTests.cs (equality, hash) and BoxGlyphFontFaceTests.cs (outline bounds per glyph, metrics).

#### T03.07.02 — GlyphRun type and validation

- Status: done
- Estimate: M
- Depends on: T03.07.01
- Spec: FR-DLS-060, FR-DLS-065
- Files: src/PowerSharp.Graphics/Text/GlyphRun.cs, src/PowerSharp.Graphics/Text/GlyphPositions.cs
- Done when: `GlyphRun` holds face, em size (points, > 0), glyph IDs (`uint`), per-glyph advances and offsets (points), baseline origin, orientation, bidi level (0–125), BCP 47 language tag, source text and cluster map; constructors reject mismatched array lengths and non-finite values; structural equality supports interning; decorations are not part of the type.
- Tests: tests/PowerSharp.Graphics.Tests/Text/GlyphRunTests.cs (valid run, each mismatch, invalid bidi level, equality of equal runs from different arrays).

#### T03.07.03 — Cluster map

- Status: done
- Estimate: M
- Depends on: T03.07.02
- Spec: FR-DLS-062, FR-DLS-060
- Files: src/PowerSharp.Graphics/Text/ClusterMap.cs
- Done when: Glyphs are stored in visual order; each glyph maps to the UTF-16 range of its cluster; clusters are monotonic (increasing for even bidi levels, decreasing for odd); many-to-one and one-to-many clusters are supported; `GetGlyphRange(textRange)` and `GetTextRange(glyphRange)` answer queries used by PDF ToUnicode/ActualText and hit testing; construction rejects ranges that split a surrogate pair or leave text uncovered.
- Tests: tests/PowerSharp.Graphics.Tests/Text/ClusterMapTests.cs (an "ffi" ligature, a decomposed Devanagari cluster, an Arabic RTL run, a surrogate-pair emoji, invalid splits).

#### T03.07.04 — Synthetic bold and oblique

- Status: done
- Estimate: S
- Depends on: T03.07.02, T03.03.05
- Spec: FR-DLS-063
- Files: src/PowerSharp.Graphics/Text/SyntheticStyle.cs
- Done when: `SyntheticStyle` holds the bold stroke width in em units (0 = none) and the oblique skew angle in radians (0 = none); `SyntheticStyle.ObliqueTransform(origin, angle)` skews horizontally about the baseline origin; `EmboldenOutline(path, width)` strokes the outline with round joins and unions it with the fill per FR-DLS-100's fallback, so every backend embolden glyphs identically.
- Tests: tests/PowerSharp.Graphics.Tests/Text/SyntheticStyleTests.cs (skew matrix values, emboldened box bounds grow by half the width on each side).

#### T03.07.05 — Vertical glyph runs

- Status: done
- Estimate: S
- Depends on: T03.07.02
- Spec: FR-DLS-064
- Files: src/PowerSharp.Graphics/Text/GlyphOrientation.cs, src/PowerSharp.Graphics/Text/GlyphRun.cs
- Done when: Runs have orientation `Horizontal` or `Vertical`; vertical runs carry per-glyph `Upright` or `Rotated90` flags, vertical advances and offsets, with the origin on the em-box center line; `GlyphRun.GetGlyphOrigin(i)` returns each glyph's origin for both orientations.
- Tests: tests/PowerSharp.Graphics.Tests/Text/VerticalRunTests.cs (mixed upright and rotated glyphs, cumulative vertical advances).

#### T03.07.06 — Glyph-run geometry helpers

- Status: done
- Estimate: S
- Depends on: T03.07.04, T03.07.05
- Spec: FR-DLS-060, FR-DLS-084
- Files: src/PowerSharp.Graphics/Text/GlyphRunGeometry.cs
- Done when: `GlyphRunGeometry.GetGlyphTransforms(run)` returns one matrix per glyph (em-unit outline space to page space, including offsets, orientation and oblique skew); `GetOutline(run)` returns the combined page-space path used by glyph clips, the `TextAsGlyphs` fallback and the binary encoding.
- Tests: tests/PowerSharp.Graphics.Tests/Text/GlyphRunGeometryTests.cs (box glyphs land at expected page positions for horizontal, vertical and oblique runs).

#### T03.07.07 — Synthetic style carried by glyph runs

- Status: done
- Estimate: S
- Depends on: T03.07.02, T03.07.04
- Spec: FR-DLS-063
- Files: src/PowerSharp.Graphics/Text/GlyphRun.cs, src/PowerSharp.Rendering/Raster/Clipping/GlyphClipBuilder.cs
- Done when: `GlyphRun` carries its `SyntheticStyle` (spec 03 §4.7), validated and compared with the rest of the run, the display-list builder keeps it, and `GlyphClipBuilder.StyleOf` returns it, so the raster glyph renderer (T25.10.03) applies synthetic bold and oblique from the display list instead of only through its test overload.
- Tests: tests/PowerSharp.Graphics.Tests/Text/GlyphRunTests.cs covers the style in construction, equality and validation; tests/PowerSharp.Rendering.Tests/Raster/Text/SyntheticGlyphTests.cs draws a styled run built through the display-list builder.

### S03.08 — Backend contract and raster islands

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.02, S03.05
- Spec: FR-DLS-070..078
- Story: As an exporter implementer, I want one backend interface with capability negotiation and a shared planner that rewrites unsupported constructs into raster islands or simpler commands, so that each backend implements only what its format can express.
- Acceptance criteria:
  1. Backends declare capabilities and receive pages in order with cancellation.
  2. The planner returns the input unchanged for a fully capable backend and applies every rule of spec 03 §5.2 otherwise.
  3. Island bounds are confined to the layer's effect bounds within clip and page; resolution defaults to 300 DPI and respects the pixel limit with `PS0301`.
  4. Every applied fallback is reported as `PS0302` and counted.
  5. Recording and null backends support tests in other epics.

#### T03.08.01 — IDisplayListBackend, capabilities and backend runner

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-DLS-070, FR-DLS-072
- Files: src/PowerSharp.Graphics/Backends/IDisplayListBackend.cs, src/PowerSharp.Graphics/Backends/BackendCapabilities.cs, src/PowerSharp.Graphics/Backends/DocumentInfo.cs, src/PowerSharp.Graphics/Backends/BackendRunner.cs
- Done when: The interface and flags match spec 03 §5; `DocumentInfo` carries title, author, language, page-count hint and whether a structure tree is wanted; `BackendRunner.Render(backend, pages, plannerOptions, ct)` calls `BeginDocument`, plans and renders each page in order, calls `EndDocument`, checks cancellation between pages, and calls `EndDocument` only after a successful run.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/BackendRunnerTests.cs with the recording backend (call order, cancellation after page 2, exception propagation).

#### T03.08.02 — Fallback planner: capability analysis

- Status: done
- Estimate: M
- Depends on: T03.08.01
- Spec: FR-DLS-073, FR-DLS-070
- Files: src/PowerSharp.Graphics/Backends/FallbackPlanner.cs, src/PowerSharp.Graphics/Backends/FallbackPlan.cs
- Done when: `FallbackPlanner.Plan(list, capabilities)` finds every construct that needs a missing capability: layers with effects, non-`Normal` blend modes, soft masks, rect and shape gradient fills, pattern paints, image tiling, glyph runs (`TextAsGlyphs`), tags and links, isolation; it returns the original list instance when nothing is missing and a `FallbackPlan` listing the affected command indices and rules otherwise.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/FallbackPlannerTests.cs (one fixture per capability, nested constructs, all capabilities present returns the same instance).

#### T03.08.03 — Fallback rewrites

- Status: done
- Estimate: L
- Depends on: T03.08.02, T03.08.04, T03.08.05, T03.07.06
- Spec: FR-DLS-073, FR-DLS-070
- Files: src/PowerSharp.Graphics/Backends/FallbackRewriter.cs, src/PowerSharp.Graphics/Backends/IslandImageResource.cs
- Done when: The rewriter applies spec 03 §5.2: effects, blend modes and soft masks become island draws (`DrawImage` of an `IslandImageResource` that references the layer subtree and its bounds, resolved by the backend through `IRasterIslandRenderer`); rect and shape gradient fills become an island for the fill clipped to the path, with any stroke kept vector; pattern paints become a clip plus tile `DrawList` commands covering the fill bounds (capped at 10,000 tiles, beyond which an island is used); missing `TextAsGlyphs` turns glyph runs into filled and stroked outline paths; tags and links are removed when unsupported.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/FallbackRewriterTests.cs with debug-text snapshots per rule (scenes from S03.12 once available, hand-built lists before).

#### T03.08.04 — IRasterIslandRenderer contract and island resolution

- Status: done
- Estimate: S
- Depends on: T03.08.01, T05.01.01, S05.02
- Spec: FR-DLS-074, FR-DLS-075
- Files: src/PowerSharp.Graphics/Backends/IRasterIslandRenderer.cs, src/PowerSharp.Graphics/Backends/RasterIsland.cs, src/PowerSharp.Graphics/Backends/IslandResolution.cs
- Done when: `IRasterIslandRenderer.Render(IslandRequest, CancellationToken)` (source list, command range or sub-list, page-space bounds, DPI, background policy) returns a `RasterIsland` with premultiplied RGBA8 pixels and the page-space placement rectangle aligned to its pixel grid; `IslandResolution.Choose(bounds, requestedDpi, pixelLimit)` defaults to 300 DPI, honours backend overrides and lowers DPI to fit the pixel-buffer limit, reporting `PS0301` with the original and chosen DPI; E25 implements the renderer.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/IslandResolutionTests.cs (default, override, a 56-inch island reduced to the limit with `PS0301`).

#### T03.08.05 — Island bounds

- Status: done
- Estimate: M
- Depends on: T03.08.02, T03.02.05
- Spec: FR-DLS-071, FR-DLS-076
- Files: src/PowerSharp.Graphics/Backends/IslandBounds.cs
- Done when: Island bounds are the layer's effect bounds intersected with the active clip and the page, expanded outward to whole pixels of a grid anchored at the page origin at the chosen DPI; blend-mode islands also collect the earlier commands that intersect the bounds (the backdrop) so the island renders backdrop and layer composited; empty bounds produce no island.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/IslandBoundsTests.cs (shadow partly off the page, clip intersection, pixel snapping at 300 DPI, backdrop command selection, empty result).

#### T03.08.06 — Fallback diagnostics and metrics

- Status: done
- Estimate: S
- Depends on: T03.08.03, T05.01.01, T01.08.03
- Spec: FR-DLS-077
- Files: src/PowerSharp.Graphics/Backends/FallbackReporting.cs
- Done when: Each applied fallback reports info diagnostic `PS0302` with capability, page index, command index and island pixel size, and increments the counter `powersharp.render.fallbacks` (tags: capability, backend) on `Meter("PowerSharp")`.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/FallbackReportingTests.cs with a recording diagnostics sink and a `MeterListener`.

#### T03.08.07 — Recording and null backends for tests

- Status: done
- Estimate: S
- Depends on: T03.08.01
- Spec: FR-DLS-078
- Files: tests/PowerSharp.Graphics.Testing/RecordingBackend.cs, tests/PowerSharp.Graphics.Testing/NullBackend.cs
- Done when: `RecordingBackend` takes configurable capabilities and records `BeginDocument`, each planned page (as debug text once S03.09 exists, as a command list before) and `EndDocument`; `NullBackend` accepts everything and draws nothing; both are used by E24, E25 and E27 tests.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/RecordingBackendTests.cs (recorded sequence for a two-page document).

### S03.09 — Debug text serializer and snapshot helpers

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.02
- Spec: FR-DLS-090..095, NFR-DLS-004
- Story: As a scene-construction implementer, I want a stable, readable text form of display lists with a parser, snapshot assertions, a structural comparer and a content hash, so that scene tests are reviewable diffs and unchanged pages are recognized cheaply.
- Acceptance criteria:
  1. Structurally equal display lists serialize to identical text on every platform and run.
  2. Text written by the writer parses back to a structurally equal list.
  3. Snapshot mismatches print a unified diff; snapshots update only with the environment variable set.
  4. The content hash is equal for structurally equal lists and differs when any drawn value changes.

#### T03.09.01 — Text format grammar

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-DLS-091
- Files: docs/formats/psdl-text.md
- Done when: The document gives the grammar (EBNF) of the text form: header (page size, background, page info), resource definitions on first use (`path1 = M 0 0 L 10 0 C … Z`), one line per command with two-space indentation per open scope, element annotations, float formatting (rounded to 1/4096 pt, invariant shortest round-trip form, `-0` printed as `0`), escaping of strings, and a complete example.
- Tests: Manual review; the example in the document is parsed by the reader tests of T03.09.03.

#### T03.09.02 — DisplayListTextWriter

- Status: done
- Estimate: M
- Depends on: T03.09.01, T03.07.06
- Spec: FR-DLS-090, FR-DLS-091, NFR-DLS-004
- Files: src/PowerSharp.Graphics/Debug/DisplayListTextWriter.cs
- Done when: The writer implements the grammar for every command, paint, stroke, effect, image and glyph-run field; resources are named by first use, so lists that differ only in resource ID assignment produce identical text; output never contains hash codes, addresses or file paths; the typical slide serializes in under 1 ms.
- Tests: tests/PowerSharp.Graphics.Tests/Debug/TextWriterTests.cs (snapshot of a list using every command; two equal lists built in different orders give identical text; output identical on all Tier 1 CI legs via a committed snapshot).

#### T03.09.03 — DisplayListTextReader

- Status: done
- Estimate: M
- Depends on: T03.09.02
- Spec: FR-DLS-092
- Files: src/PowerSharp.Graphics/Debug/DisplayListTextReader.cs, src/PowerSharp.Graphics/Debug/IFontFaceResolver.cs
- Done when: The reader parses the grammar into builder calls, resolves font faces by identity through an `IFontFaceResolver` and image blobs through a caller-supplied lookup, reports errors with line and column, and writer → reader → writer is identical.
- Tests: tests/PowerSharp.Graphics.Tests/Debug/TextReaderTests.cs (the grammar document's example, round trip of the every-command list, an error at a known line and column).

#### T03.09.04 — Snapshot assertion helpers

- Status: done
- Estimate: S
- Depends on: T03.09.02
- Spec: FR-DLS-093
- Files: tests/PowerSharp.Graphics.Testing/DisplayListSnapshot.cs
- Done when: `DisplayListSnapshot.AssertMatches(list, snapshotPath)` compares the text form with the committed `.dl.txt` file, prints a unified diff of the first 40 differing lines on mismatch, writes `<name>.received.dl.txt` next to a missing or mismatching snapshot and fails, and overwrites the snapshot only when `POWERSHARP_UPDATE_SNAPSHOTS=1`.
- Tests: tests/PowerSharp.Graphics.Tests/Debug/SnapshotTests.cs using temporary directories for match, mismatch, missing and update mode.

#### T03.09.05 — Structural comparer

- Status: done
- Estimate: S
- Depends on: T03.09.02
- Spec: FR-DLS-094
- Files: src/PowerSharp.Graphics/Debug/DisplayListComparer.cs
- Done when: `DisplayListComparer.FindFirstDifference(a, b)` returns null for structurally equal lists or the first differing command with its scope path (`layer[2]/clip[0]/#5`) and field name (`paint.stops[1].color`).
- Tests: tests/PowerSharp.Graphics.Tests/Debug/ComparerTests.cs (equal lists, differing stop color inside a layer, extra command at the end).

#### T03.09.06 — Display-list content hash

- Status: done
- Estimate: S
- Depends on: T03.09.02
- Spec: FR-DLS-095
- Files: src/PowerSharp.Graphics/Debug/DisplayListHash.cs, src/PowerSharp.Graphics/DisplayList.cs
- Done when: `DisplayList.ContentHash` is an `XxHash128` over the canonical traversal used by the writer (first-use resource order, rounded floats, element annotations, image `BlobId`s and font identities) computed lazily once; it is used by the render cache (E40) and render diffs (E38).
- Tests: tests/PowerSharp.Graphics.Tests/Debug/ContentHashTests.cs (equal for lists built in different orders, different for a 1/4096 pt move, a color change, an element-ref change and an image blob change).

### S03.10 — Binary encoding

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S03.09
- Spec: FR-DLS-080..086, TR-DLS-001, TR-DLS-004, TR-DLS-006, NFR-DLS-002
- Story: As the native-core implementer, I want a documented, versioned, validated binary form of display lists with a managed decoder and shared golden files, so that the Rust core consumes exactly what the managed side produces.
- Acceptance criteria:
  1. `docs/formats/psdl.md` specifies every byte of the format and is signed off by the E26 owner.
  2. Encoding is deterministic; the managed decoder round-trips every conformance scene to identical debug text.
  3. Malformed input is rejected without out-of-bounds reads, including under fuzzing.
  4. Golden files are shared with E26 and CI fails when encoder output changes without regeneration.

#### T03.10.01 — Binary format document

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-DLS-081, FR-DLS-082, FR-DLS-086
- Files: docs/formats/psdl.md
- Done when: The document specifies the header (magic `PSDL`, major and minor `u16`, flags `u32`, section count `u32`), the section table (kind, flags with the required bit, offset, length; 8-byte alignment), the section kinds (strings, paths, strokes, paints, images, glyph outlines, glyph runs, glyph-run info, sub-lists, links, tags, element annotations, commands, bounds), the layout of every record and opcode payload, the image-handle callback table, and the versioning rules (major change on incompatible layout, minor for appended fields and optional sections).
- Tests: Manual review recorded with the E26 owner's sign-off in the PR.

#### T03.10.02 — Encoder: header, section table, strings, paths and strokes

- Status: done
- Estimate: M
- Depends on: T03.10.01
- Spec: FR-DLS-080, FR-DLS-082, FR-DLS-083
- Files: src/PowerSharp.Graphics/Binary/PsdlWriter.cs, src/PowerSharp.Graphics/Binary/PsdlSectionWriter.cs
- Done when: `PsdlWriter.Write(list, IBufferWriter<byte>)` writes little-endian data with `BinaryPrimitives`, 8-byte-aligned sections, UTF-8 strings, paths as verb bytes plus `f32` point pairs, and strokes, in resource-ID order so output is deterministic.
- Tests: tests/PowerSharp.Graphics.Tests/Binary/PsdlWriterTests.cs (byte-exact header and section table for a one-path list; two writes of equal lists are byte-identical).

#### T03.10.03 — Encoder: paints, images, glyph runs, sub-lists and commands

- Status: done
- Estimate: M
- Depends on: T03.10.02, T03.07.06
- Spec: FR-DLS-080, FR-DLS-084
- Files: src/PowerSharp.Graphics/Binary/PsdlWriter.cs, src/PowerSharp.Graphics/Binary/PsdlCommandWriter.cs, src/PowerSharp.Graphics/Binary/ImageHandleTable.cs
- Done when: All paints, effect stacks, soft masks, image handles (resource ID → `u32` handle resolved by the managed callback table), sub-lists, links, tags, element annotations and commands (opcode `u8` plus payload) are written; glyph runs become references to deduplicated outline paths per (face identity, glyph ID) plus per-glyph transforms, and an optional glyph-run-info section keeps face identity, glyph IDs, clusters and text for managed decoding.
- Tests: tests/PowerSharp.Graphics.Tests/Binary/PsdlCommandWriterTests.cs (one list per command kind with byte-level expectations for payload sizes; outline deduplication across two runs).

#### T03.10.04 — Managed decoder with validation

- Status: done
- Estimate: L
- Depends on: T03.10.03
- Spec: FR-DLS-083, FR-DLS-085, FR-DLS-086
- Files: src/PowerSharp.Graphics/Binary/PsdlReader.cs, src/PowerSharp.Graphics/Binary/PsdlValidation.cs
- Done when: `PsdlReader.Read(ReadOnlySpan<byte>, PsdlReadOptions)` validates magic, version, every offset, length, count and index before use and throws `InvalidDataException` with the byte offset on any violation; rejects a different major version; skips unknown optional sections and rejects unknown required ones; rebuilds glyph runs from the info section through an `IFontFaceResolver`; output re-serializes to the same debug text as the input list.
- Tests: tests/PowerSharp.Graphics.Tests/Binary/PsdlReaderTests.cs (round trip of every conformance scene, truncated input at every byte offset of a small list, out-of-range index, major mismatch, unknown optional and required sections).

#### T03.10.05 — Golden files and regeneration tool

- Status: done
- Estimate: S
- Depends on: T03.10.04, S03.12
- Spec: TR-DLS-001, TR-DLS-006
- Files: tests/fixtures/psdl/README.md, tests/fixtures/psdl/*.psdl, tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs, tests/PowerSharp.Graphics.Tests/Binary/GoldenFileTests.cs
- Done when: One golden `.psdl` per conformance scene exists under `tests/fixtures/psdl/`; `dotnet run tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs` is the only way to rewrite them; the README states that E26 decoder tests read the same files; a test fails when encoder output differs from a golden.
- Tests: tests/PowerSharp.Graphics.Tests/Binary/GoldenFileTests.cs (byte comparison for every scene; decode of every golden re-serializes to the scene's text).

#### T03.10.06 — Decoder fuzz target

- Status: done
- Estimate: S
- Depends on: T03.10.05, S36.06
- Spec: TR-DLS-004, FR-DLS-083
- Files: fuzz/PowerSharp.Fuzz.Psdl/PsdlDecoderTarget.cs, fuzz/PowerSharp.Fuzz.Psdl/seeds/README.md
- Done when: A fuzz target registered with the S36.06 harness decodes arbitrary bytes and accepts only success or `InvalidDataException`; seeds are the golden files; the nightly fuzz job of E02 runs it.
- Tests: tests/PowerSharp.Graphics.Tests/Binary/FuzzSmokeTests.cs runs 10,000 seeded mutations in under 30 s with no other exception type.

#### T03.10.07 — Encoding and decoding benchmark

- Status: done
- Estimate: S
- Depends on: T03.10.04, T03.11.01, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-DLS-002
- Files: benchmarks/PowerSharp.Benchmarks/Graphics/PsdlBenchmarks.cs
- Done when: Benchmarks encode and decode the typical slide; medians are under 0.5 ms each on the reference runner and are recorded in the nightly performance trend.
- Tests: The benchmark itself; results attached to the PR.

### S03.11 — Performance budget

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S03.02, S03.07
- Spec: NFR-DLS-001, NFR-DLS-003, IR-DLS-004
- Story: As a server developer, I want building and processing display lists to be fast and allocation-light, so that rendering thousands of slides stays within budget.
- Acceptance criteria:
  1. Building the typical slide (40 shapes, 2 images, 500 glyphs) takes under 2 ms after warm-up and allocates under 512 KB.
  2. Flattening, stroking and dashing with pooled buffers allocate nothing per call.
  3. Allocation tests run on every pull request; timing benchmarks run nightly.

#### T03.11.01 — Typical-slide scene generator

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-DLS-001
- Files: tests/PowerSharp.Graphics.Testing/TypicalSlideScene.cs
- Done when: A deterministic generator drives a builder through a typical slide: 40 shapes (solid fills, gradient fills, strokes with dashes, three groups with transforms), 2 images, 500 glyphs in 12 runs with the box-glyph face, one layer with an outer shadow, and element annotations per shape.
- Tests: tests/PowerSharp.Graphics.Tests/Performance/TypicalSlideSceneTests.cs asserts the counts and a committed debug-text snapshot.

#### T03.11.02 — Build-time benchmark

- Status: done
- Estimate: S
- Depends on: T03.11.01, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-DLS-001
- Files: benchmarks/PowerSharp.Benchmarks/Graphics/DisplayListBuildBenchmarks.cs
- Done when: The benchmark builds the typical slide after warm-up; the median is under 2 ms on the reference runner and results feed the nightly performance trend.
- Tests: The benchmark itself; results attached to the PR.

#### T03.11.03 — Build allocation test

- Status: done
- Estimate: S
- Depends on: T03.11.01
- Spec: NFR-DLS-001, IR-DLS-004
- Files: tests/PowerSharp.Graphics.Tests/Performance/BuildAllocationTests.cs
- Done when: A unit test measures `GC.GetAllocatedBytesForCurrentThread()` around the third build of the typical slide and asserts under 512 KB, and asserts that enumerating `Commands` allocates 0 bytes.
- Tests: The test itself, running on every pull request.

#### T03.11.04 — Geometry allocation tests

- Status: done
- Estimate: S
- Depends on: T03.03.05, T03.03.06
- Spec: NFR-DLS-003
- Files: tests/PowerSharp.Graphics.Tests/Performance/GeometryAllocationTests.cs
- Done when: Tests assert 0 bytes allocated per call after warm-up for flattening, stroking and dashing a 200-segment path into caller-supplied pooled buffers.
- Tests: The tests themselves, running on every pull request.

#### T03.11.05 — Builder hot-path optimization

- Status: review (code done, 387 KB for a page; the time of 2 ms needs a pair of runs on a quiet computer)
- Estimate: M
- Depends on: T03.11.02, T03.11.03
- Spec: NFR-DLS-001, IR-DLS-004
- Files: src/PowerSharp.Graphics/Building/DisplayListBuilder.cs, src/PowerSharp.Graphics/Building/ResourceInterner.cs, src/PowerSharp.Graphics/Building/BuilderPool.cs
- Done when: Builders rent command and side-table arrays from `ArrayPool` and accept capacity hints, a `BuilderPool` reuses builders across pages, and interning hashes with `stackalloc` scratch space; the benchmark and allocation test meet their budgets with a profile summary in the PR.
- Tests: T03.11.02 and T03.11.03 pass at the budgets.

### S03.12 — Conformance scenes

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.09, S03.03, S03.04, S03.05, S03.06, S03.07
- Spec: TR-DLS-002, RR-DLS-001, RR-DLS-002
- Story: As a rasterizer or native-core implementer, I want a named library of display lists that exercises every drawing feature and edge case, so that the managed rasterizer, the native core and vector backends are tested against the same scenes.
- Acceptance criteria:
  1. Scenes cover fill rules, antialiased edges, strokes, dashes, joins, gradients, patterns, images, blend modes, soft masks, effects, clips and glyphs.
  2. Every scene is a committed `.dl.txt` file that parses and re-serializes identically.
  3. A manifest names each scene with its category, purpose, page size, DPIs and tolerance class.
  4. E25 visual tests (S36.04) and E26 parity tests (S36.07) consume the library.

#### T03.12.01 — Scene manifest and loader

- Status: done
- Estimate: S
- Depends on: none
- Spec: TR-DLS-002
- Files: tests/scenes/scenes.json, tests/scenes/README.md, tests/PowerSharp.Graphics.Testing/ConformanceScenes.cs, tests/PowerSharp.Graphics.Tests/Scenes/SceneLibraryTests.cs
- Done when: `scenes.json` lists name, category, file, page size, render DPIs (72, 96, 300), tolerance class and purpose per scene; `ConformanceScenes.Load(name)` parses the file with the text reader, resolving the box-glyph face and images under `tests/scenes/assets/` (team-authored, license noted in the README); a test checks every listed scene exists, parses and re-serializes identically, and every file is listed.
- Tests: tests/PowerSharp.Graphics.Tests/Scenes/SceneLibraryTests.cs.

#### T03.12.02 — Fill-rule, antialiasing and precision scenes

- Status: done
- Estimate: S
- Depends on: T03.12.01
- Spec: TR-DLS-002, RR-DLS-001
- Files: tests/scenes/fill/*.dl.txt
- Done when: Scenes cover nonzero and even-odd self-intersecting stars, nested rings with both windings, edges at subpixel offsets 0, 1/8 … 7/8, slivers thinner than a pixel, shapes smaller than a pixel, near-horizontal and near-vertical edges, and a 56-inch page with content at its far corner.
- Tests: Covered by SceneLibraryTests; each scene has an entry in the manifest.

#### T03.12.03 — Stroke and dash scenes

- Status: done
- Estimate: M
- Depends on: T03.12.01
- Spec: TR-DLS-002, RR-DLS-001
- Files: tests/scenes/stroke/*.dl.txt
- Done when: Scenes cover every join × cap combination, miter limits just below and above the switch angle, hairlines under rotation and scaling, zero-length subpaths with each cap, closed and open paths, dash offsets (positive, negative, beyond the pattern), caps on dashes on and off, dashes across sharp joins, and very wide strokes on tight curves.
- Tests: Covered by SceneLibraryTests.

#### T03.12.04 — Paint scenes

- Status: done
- Estimate: M
- Depends on: T03.12.01
- Spec: TR-DLS-002, RR-DLS-001
- Files: tests/scenes/paint/*.dl.txt
- Done when: Scenes cover solid colors with alpha, linear and radial gradients with each extend mode, a focal point inside, on and outside the end circle, hard stops, both interpolation spaces and alpha modes, rect gradients with several focus rectangles, shape gradients on convex and concave shapes, pattern paints from sub-lists and images, and image paints in each tile and flip mode.
- Tests: Covered by SceneLibraryTests.

#### T03.12.05 — Image scenes

- Status: done
- Estimate: S
- Depends on: T03.12.01
- Spec: TR-DLS-002, RR-DLS-001
- Files: tests/scenes/image/*.dl.txt, tests/scenes/assets/
- Done when: Scenes cover crops with transparent padding, rotation and skew, each interpolation mode at 0.25×, 1× and 4×, opacity, a vector image, and image-effect chains (grayscale, duotone, `alphaModFix`, `biLevel`, `lum`, `hsl`) using team-authored test images.
- Tests: Covered by SceneLibraryTests.

#### T03.12.06 — Compositing, clip and effect scenes

- Status: done
- Estimate: M
- Depends on: T03.12.01
- Spec: TR-DLS-002, RR-DLS-001
- Files: tests/scenes/composite/*.dl.txt, tests/scenes/effects/*.dl.txt
- Done when: Scenes cover all 16 blend modes over a gradient backdrop, isolated and non-isolated groups, alpha and luminosity soft masks with backdrop colors, nested layer opacity, path clips with antialiasing on and off, glyph clips with gradient fill, nested clips, each effect alone with extreme parameters, and a full stack in composition order.
- Tests: Covered by SceneLibraryTests.

#### T03.12.07 — Glyph scenes

- Status: done
- Estimate: S
- Depends on: T03.12.01
- Spec: TR-DLS-002, RR-DLS-001
- Files: tests/scenes/glyph/*.dl.txt
- Done when: Scenes use the box-glyph face for runs with ligature clusters, an RTL run, a vertical run with mixed orientation, synthetic bold and oblique, stroked glyphs, glyph runs with gradient fills, and very small (4 pt) and very large (400 pt) em sizes.
- Tests: Covered by SceneLibraryTests.

#### T03.12.08 — Scene catalog and consumer hand-off

- Status: done
- Estimate: S
- Depends on: T03.12.02, T03.12.03, T03.12.04, T03.12.05, T03.12.06, T03.12.07
- Spec: TR-DLS-002, RR-DLS-002
- Files: docs/testing/conformance-scenes.md
- Done when: The catalog lists every scene with what it checks and which rule of spec 03 §6 it targets, explains how E25 visual tests (S36.04) render each scene at the manifest DPIs and how E26 parity tests (S36.07) compare the two rasterizers with the tolerance of spec 03 §7, and how to add a scene.
- Tests: A test in SceneLibraryTests checks that every manifest entry is mentioned in the catalog.

### S03.13 — Boolean union of outlines

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: T03.03.05
- Spec: FR-DLS-100
- Story: As a producer of compound lines, glow and synthetic bold, I want a robust nonzero union of outlines, so that I can build one merged outline instead of relying on the overlapping-fill fallback.
- Acceptance criteria:
  1. The union's filled coverage equals the nonzero fill of its inputs on the seeded property-based suite.
  2. Synthetic bold switches from the FR-DLS-100 fallback to the union with no visual change beyond the spec 03 §7 tolerance.

#### T03.13.01 — Sweep-line edge intersection

- Status: done
- Estimate: M
- Depends on: T03.03.05
- Spec: FR-DLS-100
- Files: src/PowerSharp.Graphics/Paths/SweepLine.cs, tests/PowerSharp.Graphics.Tests/Paths/SweepLineTests.cs
- Done when: Flattened input edges are split at every intersection by a sweep line that handles coincident edges, collinear overlaps and vertices lying on edges, using snapped coordinates so the result is bit-identical across platforms, and each resulting region carries its nonzero winding number.
- Tests: SweepLineTests covers crossing segments, shared edges, collinear overlaps, a vertex on an edge and nested rings, asserting split points and winding numbers.

#### T03.13.02 — PathGeometry.Union and output assembly

- Status: done
- Estimate: M
- Depends on: T03.13.01
- Spec: FR-DLS-100
- Files: src/PowerSharp.Graphics/Paths/PathUnion.cs, src/PowerSharp.Graphics/Paths/PathGeometry.cs
- Done when: `PathGeometry.Union(IReadOnlyList<Path>, tolerance)` flattens its inputs, runs the sweep line, keeps regions with nonzero winding and assembles closed contours with deterministic orientation and start points, returning a path whose filled coverage equals the nonzero fill of all inputs.
- Tests: tests/PowerSharp.Graphics.Tests/Paths/PathUnionTests.cs covers overlapping rectangles, shared edges, nested rings and a stroked compound line.

#### T03.13.03 — Union property suite and synthetic-bold switch

- Status: done
- Estimate: S
- Depends on: T03.13.02
- Spec: FR-DLS-100, TR-DLS-003
- Files: tests/PowerSharp.Graphics.Tests/Paths/PathUnionPropertyTests.cs, src/PowerSharp.Graphics/Text/SyntheticStyle.cs
- Done when: Seeded random polygons are unioned and compared with a rasterized nonzero reference at 4× resolution; `SyntheticStyle.EmboldenOutline` uses `PathGeometry.Union` instead of the FR-DLS-100 fallback, and the fallback stays available for producers that have not switched.
- Tests: PathUnionPropertyTests (500 seeded cases, coverage difference below one reference pixel); the glyph scenes of T03.12.07 still match their snapshots.

### S03.14 — Sweep gradients and composite operators for colour fonts

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S03.04, S03.05
- Spec: FR-DLS-038, FR-DLS-047, FR-DLS-048, FR-DLS-079, FR-DLS-087, RR-DLS-003, TR-DLS-008
- Story: As the colour-font renderer (`COLR` v1 in [12](../spec/12-fonts-text-layout.md)), I want sweep gradients and Porter-Duff composite operators in the display list, so that colour glyphs stay vector in every backend that supports them and fall back to raster islands elsewhere.
- Acceptance criteria:
  1. The sweep-gradient reference evaluator matches analytic values at stop boundaries, extend regions and angle wrap-around.
  2. Every composite operator matches the W3C general formula on a table of premultiplied colour pairs.
  3. Backends without the new capabilities receive raster islands, and the new conformance scenes pass in both rasterizers within the section 7 tolerance.

#### T03.14.01 — SweepGradientPaint and its reference evaluator

- Status: done
- Estimate: M
- Depends on: T03.04.01, T03.04.03
- Spec: FR-DLS-038, TR-DLS-005
- Files: src/PowerSharp.Graphics/Paints/SweepGradientPaint.cs, src/PowerSharp.Graphics/Paints/Reference/SweepGradientEvaluator.cs, tests/PowerSharp.Graphics.Tests/Paints/SweepGradientEvaluatorTests.cs
- Done when: `SweepGradientPaint` (center, start and end angles in radians, stops, extend, interpolation space, transform) validates its fields, and the reference evaluator computes the gradient parameter, wrap-around and the equal-angle case as `PaintSweepGradient` in OpenType 1.9.1 defines, after the y-down angle conversion.
- Tests: SweepGradientEvaluatorTests checks analytic colours at 0, 90, 180 and 270 degrees, at stop boundaries, in pad, repeat and reflect regions, for a partial range (45 to 135 degrees), for equal angles and under a non-uniform transform.

#### T03.14.02 — CompositeOperator and the reference compositor

- Status: done
- Estimate: M
- Depends on: T03.05.01
- Spec: FR-DLS-047, FR-DLS-048
- Files: src/PowerSharp.Graphics/Layers/CompositeOperator.cs, src/PowerSharp.Graphics/Layers/LayerParams.cs, src/PowerSharp.Graphics/Layers/Reference/Compositor.cs, src/PowerSharp.Graphics/Layers/ColrCompositeModes.cs
- Done when: `LayerParams.Composite` exists with default `SourceOver`; the reference compositor applies the blend mode and then the operator with the W3C general formula on premultiplied colours; `ColrCompositeModes.Map` returns the (`BlendMode`, `CompositeOperator`) pair for each of the 28 `COLR` v1 composite modes.
- Tests: tests/PowerSharp.Graphics.Tests/Layers/CompositorTests.cs checks every operator on a fixed table of premultiplied source and backdrop pairs (including fully transparent and fully opaque cases) against hand-computed values, and ColrCompositeModesTests checks the 28-entry mapping.

#### T03.14.03 — Capability flags and fallbacks

- Status: done
- Estimate: S
- Depends on: T03.08.03, T03.14.01, T03.14.02
- Spec: FR-DLS-079
- Files: src/PowerSharp.Graphics/Backends/BackendCapabilities.cs, src/PowerSharp.Graphics/Backends/FallbackPlanner.cs
- Done when: `SweepGradients` and `CompositeOperators` exist; the fallback planner turns sweep-gradient fills into path-clipped raster islands for backends without `SweepGradients`, and layers with a non-default operator into islands over their nearest isolated ancestor (or the layer and its backdrop region) for backends without `CompositeOperators`.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/FallbackPlannerTests.cs uses the recording backend of T03.08.07 with and without each flag and asserts the island bounds and the commands left vector.

#### T03.14.04 — Debug text format for the new paint and operator

- Status: done
- Estimate: S
- Depends on: T03.09.03, T03.14.01, T03.14.02
- Spec: FR-DLS-087
- Files: src/PowerSharp.Graphics/Debug/DisplayListTextWriter.cs, src/PowerSharp.Graphics/Debug/DisplayListTextReader.cs, docs/formats/display-list-text.md
- Done when: The text grammar has a `sweep` paint form and a `composite=` layer attribute, the writer emits them only when used (existing snapshots stay byte-identical), and the reader parses them back.
- Tests: tests/PowerSharp.Graphics.Tests/Debug/TextRoundTripTests.cs round-trips a list with a sweep gradient and a layer per composite operator; existing snapshot files are unchanged.

#### T03.14.05 — Binary encoding for the new paint and operator

- Status: done
- Estimate: S
- Depends on: T03.10.03, T03.10.04, T03.14.01, T03.14.02
- Spec: FR-DLS-087, FR-DLS-086
- Files: src/PowerSharp.Graphics/Binary/PsdlEncoder.Paints.cs, src/PowerSharp.Graphics/Binary/PsdlDecoder.cs, docs/formats/psdl.md, tests/fixtures/psdl/sweep-composite.psdl
- Done when: The paint section has a sweep-gradient kind and the layer payload carries the operator under a minor version bump, the format document describes both byte by byte, and the managed decoder round-trips them; older golden files still decode.
- Tests: tests/PowerSharp.Graphics.Tests/Binary/PsdlRoundTripTests.cs (new golden file regenerated by the T03.10.05 tool, debug text identical after decode).

#### T03.14.06 — Sweep-gradient and composite-operator conformance scenes

- Status: done
- Estimate: S
- Depends on: T03.12.01, T03.14.01, T03.14.02
- Spec: TR-DLS-008, RR-DLS-003
- Files: tests/scenes/paint/sweep-*.dl.txt, tests/scenes/composite/operator-*.dl.txt, docs/testing/conformance-scenes.md
- Done when: Scenes cover each extend mode, full and partial angle ranges and a transformed sweep gradient, and every composite operator over a gradient backdrop inside an isolated group; the catalog lists them for the E25 and E26 parity runs.
- Tests: SceneLibraryTests loads every new scene and checks it against the reference evaluators.

### S03.15 — Associated content on structure tags

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S03.02, S03.09
- Spec: FR-DLS-101, FR-DLS-104
- Story: As the PDF and HTML exporters, I want structure tags to carry associated content such as an equation's MathML, so that tagged PDF 2.0 and HTML output expose formulas to assistive technology.
- Acceptance criteria:
  1. A `Formula` tag carries MathML bytes with media type `application/mathml+xml` through the builder, debug text and binary encoding unchanged.
  2. Backends without `StructureTags` ignore associated content without error.
  3. Payloads above the chapter 05 limit are rejected with a diagnostic, not truncated.

#### T03.15.01 — StructureTag associated content items

- Status: done
- Estimate: S
- Depends on: T03.01.03
- Spec: FR-DLS-101
- Files: src/PowerSharp.Graphics/Tags/StructureTag.cs, src/PowerSharp.Graphics/Tags/AssociatedContent.cs
- Done when: `StructureTag` has an `AssociatedContent` list of (media type, bytes, optional name) items held in the display list's resource tables; the builder validates media types (RFC 6838 syntax) and enforces the per-item and per-list byte limits of chapter 05 with a diagnostic.
- Tests: tests/PowerSharp.Graphics.Tests/Tags/AssociatedContentTests.cs (a Formula tag with MathML, an empty list, an invalid media type, a payload over the limit).

#### T03.15.02 — Debug text and binary encoding of associated content

- Status: done
- Estimate: S
- Depends on: T03.15.01, T03.09.03, T03.10.04
- Spec: FR-DLS-101, FR-DLS-087
- Files: src/PowerSharp.Graphics/Debug/DisplayListTextWriter.cs, src/PowerSharp.Graphics/Debug/DisplayListTextReader.cs, src/PowerSharp.Graphics/Binary/PsdlEncoder.Tags.cs, src/PowerSharp.Graphics/Binary/PsdlDecoder.cs, docs/formats/psdl.md
- Done when: The text form lists associated content as media type, byte length and SHA-256 (bytes stay out of snapshots), the binary form stores the bytes in an optional section, and both round-trip.
- Tests: tests/PowerSharp.Graphics.Tests/Tags/AssociatedContentRoundTripTests.cs (text and binary round trips; existing snapshots unchanged).

#### T03.15.03 — Backend contract for associated content

- Status: done
- Estimate: XS
- Depends on: T03.15.01, T03.08.07
- Spec: FR-DLS-101
- Files: src/PowerSharp.Graphics/Backends/IDisplayListBackend.cs, docs/rendering/backend-contract.md
- Done when: Backends receive associated content with `BeginTag`; the contract documents that PDF 2.0 writes each item as an associated file of the structure element and HTML inlines MathML, and that backends without `StructureTags` ignore it.
- Tests: tests/PowerSharp.Graphics.Tests/Backends/RecordingBackendTests.cs asserts the recording backend sees the payload and the null backend ignores it.

#### T03.15.04 — Link and Annot roles and reading order

- Status: done
- Estimate: S
- Depends on: T03.15.01
- Spec: FR-DLS-104
- Files: src/PowerSharp.Graphics/Tags/StructureRole.cs, src/PowerSharp.Graphics/Tags/StructureTag.cs, docs/rendering/backend-contract.md
- Done when: `StructureRole` has `Link` and `Annot`; `StructureTag.ReadingOrder` is an optional non-negative integer validated as unique among siblings; the backend contract states that exporters order sibling structure elements by it and fall back to drawing order.
- Tests: tests/PowerSharp.Graphics.Tests/Tags/ReadingOrderTests.cs (siblings out of drawing order, missing indices, duplicate index rejected) and the text and binary round trips of T03.15.02 extended with both roles.
