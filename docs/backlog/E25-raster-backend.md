# E25 — Managed raster backend and image outputs

- Status: todo
- Milestones: M2, M3, M6, M7
- Priority: P0
- Spec: [25-raster-backend.md](../spec/25-raster-backend.md)
- Depends on: E03, E05, E12, E14
- Goal: `PowerSharp.Rendering` contains a managed rasterizer that implements the raster semantics of spec 03 §6 exactly, serves as the reference backend and as the raster-island renderer for vector exporters, and turns display lists into PNG, JPEG, BMP, GIF, TIFF (including multi-page TIFF) and WebP outputs with specified sizing, pixel formats and metadata, deterministically on every RID including browser-wasm and within the chapter 25 budgets.

## Scope

The epic covers `ManagedRasterBackend` and everything it needs under `src/PowerSharp.Rendering/Raster/`: the backend contract, display-list validation, command execution and pooled surfaces under raster limits; Wang flattening, 24.8 fixed-point cell accumulation, fill rules, non-antialiased coverage, span compositing and clips; glyph runs with synthetic styles and a coverage-mask cache; strokes, hairlines, thin strokes and dashes; every paint kind, including rectangle and shape gradients with exact distance transforms and, at M3, the sweep gradients and composite operators that `COLR` v1 colour glyphs need; image sampling with mip-mapped high quality, exact edge coverage and the missing-image placeholder; layers with the 16 blend modes, isolation, soft masks and the effects of spec 03 §4.5; the raster island renderer; `RasterOptions` sizing, backgrounds, pixel formats, black-and-white conversion and vision simulation; `RenderedImage` encoding with the metadata of spec §5, `SaveAsTiff` and `SaveAsImages`; browser-wasm behaviour and a Blazor demo; backend selection with native fallback; conformance goldens, analytic reference tests, visual regression, fuzzing, performance budgets, SIMD and tiling optimizations; JSON option contracts for agents; docs and samples.

Out of scope: display-list types, path geometry, reference evaluators and the fallback planner (E03); scene construction and the chapter 24 entry points such as `RenderToImage`, `RenderThumbnail` and `RenderPages` (E24); codecs, resampling, quantization, dithering and colour-vision kernels (E14, used here); the Rust core and its .NET binding (E26); animated GIF and frame-sequence exports (E30); the PDF, XPS, SVG and EMF backends (E27–E29), which call the island renderer defined here.

## Exit criteria

1. `ManagedRasterBackend` implements `IDisplayListBackend` and `IRasterIslandRenderer` with every `BackendCapabilities` flag, and every P0 requirement of spec chapter 25 is implemented by a done task.
2. The analytic reference suites TR-RAS-001..008 (coverage, fill rules, clips, strokes, paints, blend modes, soft masks, effects, sampling, islands and output formats) pass on every Tier 1 RID.
3. Every S03.12 conformance scene renders exactly to its committed golden image (TR-RAS-009), and the chapter 24 visual corpus runs through this backend in the S36.04 harness nightly (TR-RAS-010).
4. Scalar, `Vector128`, `Vector256` and `Vector512` kernels produce byte-identical surfaces (TR-RAS-011), and surface hashes are identical on every Tier 1 RID (TR-RAS-015).
5. The display-list fuzzer runs nightly with no crash, hang or allocation over the limits (TR-RAS-012).
6. A typical slide renders at 1920 × 1080 in under 25 ms on the x64 and under 40 ms on the arm64 reference runner (NFR-RAS-001), measured by the nightly benchmarks.
7. The backend builds with zero NativeAOT and trimming warnings (NFR-RAS-012).

## Stories

### S25.01 — Rasterizer core

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.08, S03.03
- Spec: FR-RAS-040..046, FR-RAS-070..074, RR-RAS-001..002, RR-RAS-011, FR-RAS-006
- Story: As a rendering developer, I want an exact analytic-coverage scan converter with fill rules, clips and a fast span compositor, so that every fill matches the spec 03 §6 semantics that the native core shares.
- Acceptance criteria:
  1. Antialiased fills of non-self-overlapping paths equal the exact covered area within one 8-bit step at every pixel (RR-RAS-002).
  2. `NonZero` and `EvenOdd` follow spec §6.3 steps 4–6, and `Antialias = false` gives 0 or 255 by the winding number at pixel centres.
  3. Paths with NaN or infinite coordinates are skipped with `PS2503`, and coordinates beyond ±2^23 device pixels never overflow the 24.8 fixed-point range.
  4. Pixel-aligned rectangular clips allocate no mask, mask clips multiply with div255, and glyph clips use the union of the run's outlines.
  5. Scalar and `Vector128` compositing kernels produce byte-identical surfaces, with the opaque fast path and transparent-run skipping in place.

#### T25.01.01 — Device transform and Wang flattening

- Status: done
- Estimate: S
- Depends on: T25.08.03
- Spec: FR-RAS-040, RR-RAS-001
- Files: src/PowerSharp.Rendering/Raster/Geometry/DeviceFlattener.cs, src/PowerSharp.Rendering/Raster/Geometry/EdgeList.cs
- Done when: Path points are transformed by the current device transform (row-vector convention of spec 03 §3) and curves are flattened in device space with the S03.03 `Flattener` using Wang's formula of spec §6.2: a quadratic into n = ⌈√(‖P0 − 2P1 + P2‖ ÷ (4τ))⌉ equal parameter steps and a cubic into n = ⌈√(3 max(‖P0 − 2P1 + P2‖, ‖P1 − 2P2 + P3‖) ÷ (4τ))⌉, with τ = 0.1 device pixel and n clamped to [1, 1024]; lines pass through unchanged; open subpaths are closed implicitly for filling; the result is a pooled `EdgeList` of device-space segments with their bounds, allocating no managed memory per path after warm-up.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Geometry/DeviceFlattenerTests.cs asserts step counts for hand-computed quadratics and cubics (n = 1 for flat curves, the 1,024 clamp), a maximum distance of 0.1 px from the exact curve on 1,000 seeded random cubics, implicit closing of open subpaths, and zero allocations with a warm pool.

#### T25.01.02 — Fixed-point conversion, coordinate guards and edge clipping

- Status: done
- Estimate: S
- Depends on: T25.01.01, T05.01.01
- Spec: FR-RAS-041, FR-RAS-044, FR-RAS-045
- Files: src/PowerSharp.Rendering/Raster/Coverage/FixedPoint.cs, src/PowerSharp.Rendering/Raster/Coverage/EdgeClipper.cs
- Done when: A path with any NaN or infinite device coordinate is skipped before rasterization with one `PS2503` warning carrying the page and command index; segments with a coordinate beyond ±2^23 device pixels are clipped in double precision to the box [−2^23, 2^23]² before conversion; device coordinates convert to 24.8 fixed point as x × 256 rounded half to even (spec §6.3 step 1); edges are clipped vertically to the clip bounds, their parts left of the clip contribute their vertical extent to the first column, and parts right of the clip are dropped (step 2); paths of zero area produce no cells.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Coverage/FixedPointTests.cs (rounding half to even at the 1/512 ties, conversion at ±2^23) and EdgeClipperTests.cs (a NaN path skipped with `PS2503` in a recording sink, a triangle with vertices at ±10^9 px renders like its pre-clipped equivalent, left-of-clip edges add cover to column 0, a collinear path produces no cells).

#### T25.01.03 — Cell walker: cover and area accumulation

- Status: done
- Estimate: M
- Depends on: T25.01.02
- Spec: FR-RAS-041, RR-RAS-002
- Files: src/PowerSharp.Rendering/Raster/Coverage/CellAccumulator.cs, src/PowerSharp.Rendering/Raster/Coverage/CellBuffer.cs
- Done when: Each fixed-point edge is walked through every cell (pixel) it crosses, split at cell boundaries in x and y; for each piece inside a cell its signed height dy (1/256 px units, positive downward) is added to the cell's `cover` and dy × (x_entry + x_exit), with x measured within the cell in 1/256 units, to its `area` (spec §6.3 step 3); cells are stored per row in pooled buffers with no per-cell allocation; horizontal pieces contribute nothing and vertical edges take a fast path; all arithmetic is `int` and identical on every RID.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Coverage/CellAccumulatorTests.cs asserts the cover and area of hand-computed cells for a vertical edge, a 45° edge, an edge through a cell corner, an edge shorter than a cell and an edge crossing 1,000 cells, and that the cover of every row of a closed path sums to 0.

#### T25.01.04 — Row sweep and fill-rule resolution

- Status: done
- Estimate: S
- Depends on: T25.01.03
- Spec: FR-RAS-042, FR-RAS-045, RR-RAS-002
- Files: src/PowerSharp.Rendering/Raster/Coverage/RowSweeper.cs, src/PowerSharp.Rendering/Raster/Coverage/FillRuleResolver.cs
- Done when: Each row visits its cells left to right with a running cover C (the sum of `cover` of the cells visited so far, including the current one); the cell pixel's signed coverage numerator is n = C × 512 − area (coverage = n ÷ 131,072) and the pixels up to the next cell use n = C × 512 (spec §6.3 step 4); `NonZero` uses f = min(131,072, |n|) and `EvenOdd` folds f = |n| mod 262,144 to f when f ≤ 131,072 and to 262,144 − f otherwise (step 5); 8-bit coverage is (f × 255 + 65,536) >> 17, which is round(coverage × 255) (step 6); the output is a list of spans (x, length, coverage) with equal neighbouring runs merged.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Coverage/RowSweeperTests.cs asserts 255 inside, 0 outside and exact partial values (64 for a quarter-covered pixel) for squares at subpixel offsets 0, 1/8 … 7/8; a self-intersecting star gives 255 at its centre with `NonZero` and 0 with `EvenOdd`; nested rings with equal and with opposite windings; merged spans.

#### T25.01.05 — Non-antialiased coverage

- Status: done
- Estimate: S
- Depends on: T25.01.04
- Spec: FR-RAS-043, RR-RAS-011, RR-RAS-001
- Files: src/PowerSharp.Rendering/Raster/Coverage/AliasedScanConverter.cs
- Done when: When `RenderContext.Antialias` is false (set from `RasterOptions.Antialias`) or a clip's antialias flag is false, coverage is 0 or 255, decided by the winding number at the pixel centre (i + 0.5, j + 0.5) under the command's fill rule and computed by counting signed crossings of the fixed-point edges at each row centre; a centre lying exactly on an edge is inside for left and top edges and outside for right and bottom edges (top-left rule), so abutting shapes never share or miss a pixel.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Coverage/AliasedScanConverterTests.cs (rectangles with edges exactly on pixel centres follow the top-left rule; two abutting rectangles cover every pixel exactly once; a self-intersecting star under both fill rules; a one-pixel-wide diagonal sliver; a non-antialiased clip leaves only 0 or 255 coverage).

#### T25.01.06 — Span compositor and SIMD kernels

- Status: done
- Estimate: M
- Depends on: T25.01.04, T25.08.04
- Spec: FR-RAS-046, FR-RAS-006, RR-RAS-003, RR-RAS-012
- Files: src/PowerSharp.Rendering/Raster/Compositing/SpanCompositor.cs, src/PowerSharp.Rendering/Raster/Compositing/Div255.cs, src/PowerSharp.Rendering/Raster/Compositing/ISpanShader.cs, src/PowerSharp.Rendering/Raster/Compositing/SpanKernels.Scalar.cs, src/PowerSharp.Rendering/Raster/Compositing/SpanKernels.Vector128.cs, src/PowerSharp.Rendering/Raster/Compositing/RasterSimd.cs
- Done when: Spans are composited source-over on premultiplied RGBA8 in gamma-encoded sRGB with s' = div255(s × coverage) and d = s' + div255(d × (255 − α_s')), where div255(x) = (x + 128 + ((x + 128) >> 8)) >> 8 (spec §6.4); zero-coverage runs and fully transparent sources are skipped; full-coverage runs of an opaque source write the packed colour directly (fill fast path); a source is either a constant premultiplied colour or an `ISpanShader` that writes one premultiplied row segment; `RasterSimd` selects the scalar or `Vector128` kernels per backend instance through an internal `ForcedSimdWidth` option that defaults from the AppContext switch `PowerSharp.Rendering.Raster.ForceSimdWidth` (0, 128, 256 or 512); cancellation is checked at least every 64 rows; `FillPath` with a solid colour renders end to end.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Compositing/Div255Tests.cs (div255(x) equals round(x ÷ 255) for every x in [0, 65,025]) and SpanCompositorTests.cs (source-over against a scalar reference for all 256 × 256 source and destination alpha pairs, fast-path and skip counters, scalar and `Vector128` surfaces byte-identical on 1,000 seeded span sets, cancellation observed within 64 rows).

#### T25.01.07 — Clip stack with rectangle and mask clips

- Status: done
- Estimate: M
- Depends on: T25.01.05, T25.01.06
- Spec: FR-RAS-070, FR-RAS-071, FR-RAS-072, FR-RAS-074, RR-RAS-011
- Files: src/PowerSharp.Rendering/Raster/Clipping/ClipStack.cs, src/PowerSharp.Rendering/Raster/Clipping/RectClip.cs, src/PowerSharp.Rendering/Raster/Clipping/ClipMask.cs
- Done when: `PushClip` intersects the current clip with the path under its fill rule and antialias flag, and `PopClip` restores the previous clip object exactly; an axis-aligned rectangle whose device edges lie on whole pixels after the transform stays an integer rectangle with no mask; other clips become 8-bit coverage masks rented from the surface pool lazily (at the first draw) and only over the clip's device bounds intersected with the parent clip; nested masks multiply coverage with div255; span coverage is multiplied by the active mask before compositing; an empty intersection marks the clip empty and drawing inside it is skipped.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Clipping/ClipStackTests.cs asserts no mask rental for pixel-aligned rectangles (pool counter), that a fill after `PopClip` is byte-identical to the same fill under the outer clip alone, that two nested 50% masks give coverage 64, that no mask exists before the first draw, that mask bounds equal the clipped device bounds, and that draws inside an empty clip touch no pixel.

#### T25.01.08 — Glyph clips

- Status: done
- Estimate: S
- Depends on: T25.01.07, S03.07
- Spec: FR-RAS-073
- Files: src/PowerSharp.Rendering/Raster/Clipping/GlyphClipBuilder.cs
- Done when: `PushClipGlyphs` builds one coverage mask from the union of the run's glyph outlines, placed with `GlyphRunGeometry` (S03.07) and the current transform and rasterized together as one non-zero path, so overlapping glyphs never exceed full coverage; a run with synthetic bold adds its emboldened outlines as fills do; an empty run produces an empty clip; T25.10.01 later places clip glyphs with the same quantized transforms as glyph fills, so clipped fills and glyph strokes align.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Clipping/GlyphClipTests.cs with the box-glyph face: a gradient fill under a glyph clip equals the same fill clipped by the equivalent union path byte for byte, overlapping glyph boxes give coverage 255 in the overlap, and an empty run clips everything.

### S25.02 — Strokes

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.01, S03.03
- Spec: FR-RAS-110..115, RR-RAS-005..006
- Story: As a rendering developer, I want strokes, hairlines and dashes rasterized through the shared stroker, so that lines look the same in raster output, raster islands and the native core.
- Acceptance criteria:
  1. Stroke outlines come from `PathGeometry` stroke and dash in user space with a flattening tolerance scaled by the inverse of the largest transform scale.
  2. Hairlines are exactly one device pixel wide under rotation, scaling and skew.
  3. Strokes thinner than one device pixel render one pixel wide with their alpha scaled by the device width.
  4. Dash offsets, caps on dashes and the miter-to-bevel fallback match spec 03 §6.3 on rendered surfaces.
  5. Cached and uncached stroke outlines render byte-identically.

#### T25.02.01 — StrokePath through the shared stroker

- Status: done
- Estimate: S
- Depends on: T25.01.06
- Spec: FR-RAS-110, RR-RAS-005
- Files: src/PowerSharp.Rendering/Raster/Strokes/StrokeRasterizer.cs, src/PowerSharp.Rendering/Raster/Strokes/StrokeTolerance.cs
- Done when: `StrokePath` calls the S03.03 `Stroker.Stroke` (after `Dasher.Dash` when the style has a dash array) in user space with the tolerance 0.1 ÷ s_max, where s_max is the largest singular value of the current transform's 2 × 2 part, transforms the outline to device space and fills it with the non-zero rule and the stroke's paint through the S25.01 pipeline; a transform with s_max = 0 or without a finite inverse draws nothing.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Strokes/StrokeRasterizerTests.cs asserts `StrokeTolerance.For` for identity, uniform 4× and anisotropic 1 × 8 transforms, the coverage of a 10-pt horizontal stroke against its exact rectangle area within one 8-bit step, and nothing drawn under a zero-scale transform.

#### T25.02.02 — Hairline rasterizer

- Status: done
- Estimate: M
- Depends on: T25.02.01
- Spec: FR-RAS-111, RR-RAS-006, FR-RAS-114
- Files: src/PowerSharp.Rendering/Raster/Strokes/HairlineRasterizer.cs
- Done when: Strokes of width 0 are flattened in device space and each segment is expanded to a band one device pixel wide centred on the centreline, with flat caps and miter joins (bevel past the style's miter limit), independent of the transform's scale or skew; the band is filled non-zero with analytic coverage, or 0/1 coverage when antialiasing is off; dashed hairlines are dashed in user space first, so dash lengths stay in points, and each dash is drawn as a hairline.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Strokes/HairlineTests.cs asserts that the coverage across a horizontal hairline sums to 255 ± 2 in every pixel column at subpixel offsets 0, 1/4 and 1/2, that a 30° hairline integrates to one pixel per unit length within 1%, identical widths under 0.1×, 10× and skewed transforms, no coverage beyond the end points, and dash lengths that scale with the transform.

#### T25.02.03 — Thin strokes below one device pixel

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T25.02.01
- Spec: FR-RAS-112
- Files: src/PowerSharp.Rendering/Raster/Strokes/ThinStrokePolicy.cs, src/PowerSharp.Rendering/Raster/Strokes/StrokeRasterizer.cs
- Done when: The device width of a stroke is its width × √|det M| of the current transform's 2 × 2 part (the geometric mean of the axis scales); when it is above 0 and below 1 pixel, the stroke is outlined with the user-space width 1 ÷ √|det M| (one device pixel, keeping the style's caps, joins and dashes) in its full colour; device widths of one pixel or more use the normal outline path.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Strokes/ThinStrokeTests.cs asserts that a thinner line looks like a 1-px line, the switch at exactly 1.0 px, the geometric-mean width under an anisotropic scale, and that square caps are kept.

#### T25.02.04 — Dashes, caps on dashes and miter fallback

- Status: done
- Estimate: S
- Depends on: T25.02.01
- Spec: FR-RAS-113, FR-RAS-114, RR-RAS-005
- Files: src/PowerSharp.Rendering/Raster/Strokes/StrokeRasterizer.cs
- Done when: Dashed strokes start at the dash offset (modulo the pattern length, restarted per subpath) along the centreline flattened at the stroke tolerance, cap every dash when `CapsOnDashes` is true and only the original subpath ends otherwise (as marked by the S03.03 dasher), and render miter joins whose 1 ÷ sin(θ ÷ 2) exceeds the miter limit as bevels.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Strokes/DashJoinTests.cs asserts on rendered surfaces dash on and off lengths within 0.5 px at offsets 0, 3 pt, −3 pt and beyond the pattern length; square caps that extend each dash by half the width only with `CapsOnDashes`; and the tip pixel of a join at angles just below and just above the miter switch for limit 10.

#### T25.02.05 — Per-page stroke outline cache

- Status: done
- Priority: P2
- Estimate: S
- Depends on: T25.02.04
- Spec: FR-RAS-115
- Files: src/PowerSharp.Rendering/Raster/Strokes/StrokeOutlineCache.cs, benchmarks/PowerSharp.Benchmarks/Raster/StrokeCacheBenchmarks.cs
- Done when: Within one page, stroke outlines are cached by (path ID, stroke ID, exact 2 × 2 part of the transform), so repeated strokes of the same path and style under translation reuse the user-space outline; the cache holds at most 4 MiB of outline points with LRU eviction, is cleared at the end of each page and is bypassed for hairlines and thin strokes; cached and uncached renders are byte-identical.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Strokes/StrokeOutlineCacheTests.cs (a hit for a translated repeat, a miss after rotation, eviction under a 1 KiB budget, byte-identical surfaces with the cache disabled); the benchmark compares a slide with 200 identical connectors with and without the cache.

### S25.03 — Paints and gradients

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.01, S03.04
- Spec: FR-RAS-130..139, RR-RAS-008, RR-RAS-001
- Story: As a rendering developer, I want every paint kind of spec 03 §4.3 shaded at pixel centres with deterministic lookup tables, so that gradients, patterns and picture fills match the reference evaluators and the native core.
- Acceptance criteria:
  1. Solid paints and linear, radial and rectangle gradients match the S03.04 reference evaluator within one 8-bit step at every pixel centre for every extend mode.
  2. Gradient colours come from a 1,024-entry premultiplied table with hard stops and single stops handled and without dithering.
  3. Shape gradients use exact Euclidean distance transforms at device resolution.
  4. Pattern tiles repeat seamlessly at whole device pixels, and image paints support every tile and flip mode.

#### T25.03.01 — Shader framework, paint space and solid paint

- Status: done
- Estimate: S
- Depends on: T25.01.06
- Spec: FR-RAS-130, FR-RAS-131, RR-RAS-001
- Files: src/PowerSharp.Rendering/Raster/Paints/ShaderFactory.cs, src/PowerSharp.Rendering/Raster/Paints/PaintSpaceMapper.cs, src/PowerSharp.Rendering/Raster/Paints/SolidShader.cs
- Done when: `ShaderFactory` creates an `ISpanShader` for the paint of each fill or stroke; paint space is the paint transform × current transform (S03.04), and its inverse is computed in double and stored as float; the paint-space point of pixel (i, j) is computed directly as origin + (i + 0.5) × ∂x + (j + 0.5) × ∂y, never accumulated along the span, so every SIMD width produces identical values; a non-invertible paint space draws nothing; `SolidPaint` converts its straight-alpha `ColorF` with `ToRgba8`, premultiplies it with div255 once per command and uses the constant-colour path of the compositor.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Paints/PaintSpaceMapperTests.cs (pixel-centre mapping under translation, rotation and scale; the value at pixel 4,095 equals the direct evaluation bit for bit; singular transforms draw nothing) and SolidShaderTests.cs (premultiplied values for alpha 0.5, opaque fast path taken).

#### T25.03.02 — Gradient lookup table

- Status: done
- Estimate: S
- Depends on: T25.03.01
- Spec: FR-RAS-135, FR-RAS-136, FR-RAS-139, FR-RAS-140
- Files: src/PowerSharp.Rendering/Raster/Paints/GradientLut.cs, src/PowerSharp.Rendering/Raster/Paints/GradientLutCache.cs, tests/PowerSharp.Rendering.Tests/Raster/Common/DeterministicMathTests.cs (DeterministicMath itself is in src/PowerSharp.Primitives/Numerics)
- Done when: Each gradient builds a 1,024-entry premultiplied RGBA8 table in which entry k stands for t = k ÷ 1023; stops are interpolated in float32 in the paint's interpolation space (`Srgb` on encoded components; `LinearSrgb` by linearizing with the sRGB transfer function, interpolating and re-encoding) and alpha mode (`Premultiplied` or `Straight`), and each premultiplied component is rounded half up to 8 bits; equal-offset stops make a hard edge where the later stop wins for t above the offset; a single stop gives a constant table; lookups use round(t × 1023) after the extend mapping, with no dithering; tables are cached per paint ID within a page; transcendental functions used by the rasterizer (the sRGB transfer functions here, `Exp` for blur kernels, `Atan2` for sweep gradients) come from `DeterministicMath`, which uses fixed polynomials in a fixed operation order instead of the platform C runtime behind `Math` and `MathF`, so tables are identical on every RID.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Paints/GradientLutTests.cs (black-to-white entries at k = 0, 511, 512 and 1023; a hard stop at 0.5 switching between entries 511 and 512; the `LinearSrgb` midpoint of black to white equal to 188; a constant table for a single stop; identical tables from repeated builds) and tests/PowerSharp.Rendering.Tests/Raster/Common/DeterministicMathTests.cs (maximum error against `double` references over dense grids, and golden bit patterns for 1,000 inputs that every Tier 1 leg must reproduce).

#### T25.03.03 — Linear gradient shader

- Status: done
- Estimate: S
- Depends on: T25.03.02
- Spec: FR-RAS-131, RR-RAS-008
- Files: src/PowerSharp.Rendering/Raster/Paints/LinearGradientShader.cs, src/PowerSharp.Rendering/Raster/Paints/ExtendMapping.cs
- Done when: For each pixel centre p in paint space, t = ((p − s) · (e − s)) ÷ ‖e − s‖² is evaluated in float32 in a fixed operation order without fused multiply-add; `ExtendMapping`, shared by every gradient, clamps t to [0, 1] for `Pad`, uses t − ⌊t⌋ for `Repeat` and folds with period 2 for `Reflect`; a zero-length axis (s = e) paints the colour of the last stop, as SVG does for a degenerate gradient vector.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Paints/LinearGradientShaderTests.cs compares every pixel of 256 × 256 renders of horizontal, diagonal and transformed gradients in each extend mode with the S03.04 `PaintEvaluator` within one 8-bit step, covers the zero-length axis, and checks scalar and `Vector128` kernels byte for byte.

#### T25.03.04 — Two-circle radial gradient shader

- Status: done
- Estimate: M
- Depends on: T25.03.02
- Spec: FR-RAS-132, RR-RAS-008
- Files: src/PowerSharp.Rendering/Raster/Paints/RadialGradientShader.cs
- Done when: With the focal circle (c0, r0) and the end circle (c1, r1), each pixel centre p takes the largest s for which r(s) = r0 + s (r1 − r0) ≥ 0 and ‖p − c(s)‖ = r(s) with c(s) = c0 + s (c1 − c0), solving the quadratic in float32 in a documented operation order with a separate linear branch when the leading coefficient is 0 (ISO 32000-2 §8.7.4.5 type 3 semantics); s is mapped to t by the extend mode; pixels with no valid s stay unpainted; focal points inside, on and outside the end circle and r0 > r1 are handled.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Paints/RadialGradientShaderTests.cs compares renders with the reference evaluator within one 8-bit step for concentric circles, a focal point inside, on and outside the end circle, r0 > r1 and each extend mode, and asserts that pixels outside the cone of an outside focal point stay transparent.

#### T25.03.05 — Rectangle gradient shader

- Status: done
- Estimate: S
- Depends on: T25.03.02
- Spec: FR-RAS-133
- Files: src/PowerSharp.Rendering/Raster/Paints/RectGradientShader.cs
- Done when: With focus rectangle F and bounds B in paint space, t_x = (F.left − x) ÷ (F.left − B.left) when x < F.left, (x − F.right) ÷ (B.right − F.right) when x > F.right and 0 otherwise, t_y likewise, and t = clamp(max(t_x, t_y), 0, 1), where a zero denominator gives 1 (spec §6.5); evaluation uses float32 in a fixed operation order at pixel centres and indexes the gradient table.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Paints/RectGradientShaderTests.cs (t = 0 inside the focus, t = 1 on the bounds, analytic values at midpoints, a focus rectangle touching the left bound giving 1 there, a point focus at each corner, agreement with the reference evaluator within one 8-bit step).

#### T25.03.06 — Shape gradient with exact Euclidean distance transform

- Status: done
- Estimate: M
- Depends on: T25.03.02
- Spec: FR-RAS-134
- Files: src/PowerSharp.Rendering/Raster/Common/EuclideanDistanceTransform.cs, src/PowerSharp.Rendering/Raster/Paints/ShapeGradientShader.cs
- Done when: The boundary path is rasterized non-zero over its device bounds plus a one-pixel border into an inside mask (coverage ≥ 128); `EuclideanDistanceTransform` implements the Felzenszwalb–Huttenlocher separable transform (lower envelope of parabolas, exact integer squared distances, float64 envelope intersections) and yields d_boundary, the distance from each inside pixel centre to the nearest outside pixel centre; d_focus is the distance from the pixel centre to the focus rectangle mapped to device space (0 inside it); t = d_focus ÷ (d_focus + d_boundary), or 0 when both are 0 (spec §6.5); buffers come from the pool, and the transform is reused by soft edge and glow (T25.05.07).
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Common/EuclideanDistanceTransformTests.cs (exact squared distances against brute force on 100 seeded random masks up to 64 × 64, a single seed pixel, an all-inside mask) and tests/PowerSharp.Rendering.Tests/Raster/Paints/ShapeGradientShaderTests.cs (a circular shape gradient against the equivalent radial gradient within two 8-bit steps, t at known points of a concave L shape, t = 0 inside the focus).

#### T25.03.07 — Pattern paint tiles

- Status: done
- Estimate: M
- Depends on: T25.03.01, T25.08.03
- Spec: FR-RAS-137
- Files: src/PowerSharp.Rendering/Raster/Paints/PatternShader.cs, src/PowerSharp.Rendering/Raster/Paints/PatternTileRenderer.cs
- Done when: The tile rectangle is mapped to device space through the pattern transform × current transform; the tile's device width and height are rounded to whole pixels, adjusting the tile scale by at most half a pixel per tile; the tile sub-list is rendered once per (paint ID, device tile size) into a pooled tile surface through the executor with `DrawList` semantics, or the tile image is materialized at that size; axis-aligned mappings repeat the tile surface with integer wrap, and rotated or skewed mappings sample it bilinearly with wrap; tile surfaces are cached within the page.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Paints/PatternShaderTests.cs (a 7.3-px hatch tile repeated over 100 tiles gives identical tiles and no seam column, the scale adjustment stays within 0.5 px, a 45° rotated pattern matches a 4× supersampled reference within two 8-bit steps, image tiles work, a repeated fill hits the tile cache).

#### T25.03.08 — Image paint tiling and flips

- Status: done
- Estimate: M
- Depends on: T25.03.01, T25.04.02, T25.04.03, T25.04.06
- Spec: FR-RAS-138
- Files: src/PowerSharp.Rendering/Raster/Paints/ImagePaintShader.cs
- Done when: `ImagePaint` maps pixel centres into image space through its transform, nine-position alignment and scale with the S03.04 `TileMapping` rules; tile mode none paints only the image rectangle, tile wraps, and flip X, flip Y and flip XY mirror odd tiles per axis; the image is materialized at its device size through T25.04.06 and sampled bilinearly (or with `InterpolationOverride`) through the S25.04 samplers with wrap or mirror addressing instead of clamping.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Paints/ImagePaintShaderTests.cs (each tile mode at tile indices −1, 0, 1 and 2 against `TileMapping`, each alignment position, continuous mirrored seams, nearest and bilinear sampling with wrap).

### S25.04 — Images and sampling

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.01, S03.06
- Spec: FR-RAS-170..178, RR-RAS-007
- Story: As a rendering developer, I want images drawn by exact inverse mapping with specified sampling kernels, so that pictures stay sharp, never bleed outside their crop and match the native core.
- Acceptance criteria:
  1. Nearest, bilinear, bicubic and high-quality sampling return the exact values defined by spec §4.8 on known images.
  2. Sampling never reads outside the source rectangle, and image edges are antialiased by the exact coverage of the destination parallelogram.
  3. Images are materialized once per size bucket at their destination device size, and materialization failures draw the missing-image placeholder with `PS2504`.
  4. Vector image resources are drawn as their sub-lists and never rasterized first.

#### T25.04.01 — DrawImage inverse mapping and source-rectangle clamp

- Status: done
- Estimate: S
- Depends on: T25.01.06
- Spec: FR-RAS-170, FR-RAS-174
- Files: src/PowerSharp.Rendering/Raster/Images/ImageDrawer.cs, src/PowerSharp.Rendering/Raster/Images/ImageMapping.cs
- Done when: `DrawImage` forms the device matrix (unit square to destination × current transform), inverts it in double, maps each destination pixel centre to (u, v) in the unit square and then into the normalized source rectangle and the texel space of the materialized image; sample coordinates are clamped to the texel rectangle of the source rectangle (its edge texels repeat), so texels outside it never contribute to any interpolation; a non-invertible matrix or an empty source rectangle draws nothing; spans are generated only over the destination parallelogram's device bounds intersected with the clip.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Images/ImageMappingTests.cs (pixel-centre to texel mapping for identity, 2× scale, 90° rotation and flips; the left-half source rectangle of a red and green image shows no green under any interpolation; a singular matrix draws nothing).

#### T25.04.02 — Nearest and bilinear samplers

- Status: done
- Estimate: S
- Depends on: T25.04.01
- Spec: FR-RAS-172, RR-RAS-007
- Files: src/PowerSharp.Rendering/Raster/Images/Samplers.cs, src/PowerSharp.Rendering/Raster/Images/TexelAddressing.cs
- Done when: `Nearest` takes the texel containing the sample point (⌊u⌋, ⌊v⌋); `Bilinear` interpolates the four texels whose centres surround the point with 8-bit fractions f_x = low 8 bits of ⌊(u − 0.5) × 256⌋ (f_y likewise), per-axis weights (256 − f, f) and the result (Σ c × w_x × w_y + 32,768) >> 16 per premultiplied channel; texel addressing offers clamp (for `DrawImage`), wrap and mirror (for image paints); the mode is the command's interpolation, `Bilinear` when unspecified, unless `InterpolationOverride` is set (RR-RAS-007).
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Images/SamplerTests.cs (exact values for a 2 × 2 checker at quarter-texel offsets in both modes, weights summing to 65,536, clamp, wrap and mirror at the edges, `InterpolationOverride` replacing the command mode, bilinear by default).

#### T25.04.03 — Bicubic Catmull–Rom sampler

- Status: done
- Estimate: S
- Depends on: T25.04.02
- Spec: FR-RAS-172
- Files: src/PowerSharp.Rendering/Raster/Images/BicubicSampler.cs
- Done when: `Bicubic` evaluates Catmull–Rom (B = 0, C = 0.5) on the 4 × 4 texels around the sample with per-axis weights from a 256-phase table quantized to 14-bit fixed point (each set sums to 16,384, the rounding residue added to the largest weight), accumulates horizontally then vertically in `int`, rounds half up, and clamps each premultiplied colour channel to [0, α] and α to [0, 255].
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Images/BicubicSamplerTests.cs (every phase's weights sum to 16,384, a constant image stays constant, the overshoot at a step edge is clamped, results stay within one 8-bit step of a double-precision Catmull–Rom, c ≤ α holds everywhere).

#### T25.04.04 — Mip pyramid and HighQuality sampling

- Status: done
- Estimate: S
- Depends on: T25.04.03
- Spec: FR-RAS-173
- Files: src/PowerSharp.Rendering/Raster/Images/MipPyramid.cs
- Done when: For `HighQuality`, when the smaller axis scale s (destination pixels per source texel, from the device matrix) is below 0.5, the sampler uses mip level ⌊log2(1 ÷ s)⌋, built by repeated 2 × 2 box averaging (a + b + c + d + 2) >> 2 per premultiplied channel with the last row or column replicated for odd sizes, and samples it bicubically with coordinates scaled by 2^−level; otherwise it samples level 0 bicubically; levels are built lazily and kept with the materialized image until the end of the page.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Images/MipPyramidTests.cs (level choice at s = 0.5, 0.49, 0.25 and 0.124; box values on odd-sized images; a one-texel checker downscaled 8× renders as uniform 50% grey within one step; levels built only on demand).

#### T25.04.05 — Parallelogram edge coverage and image opacity

- Status: done
- Estimate: S
- Depends on: T25.04.02
- Spec: FR-RAS-175, FR-RAS-176
- Files: src/PowerSharp.Rendering/Raster/Images/ImageDrawer.cs, src/PowerSharp.Rendering/Raster/Images/ImageEdgeCoverage.cs
- Done when: The destination parallelogram is rasterized as a path with the S25.01 analytic coverage (or 0/1 coverage when antialiasing is off), so image edges are antialiased by exact area; each sampled premultiplied colour is multiplied by the 8-bit `DrawImage` opacity and by the edge coverage with div255 before source-over compositing; opacity 0 draws nothing and samples nothing.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Images/ImageEdgeTests.cs (an edge at a half-pixel offset gives coverage 128, the edge coverage of a rotated image equals that of the equivalent filled parallelogram, opacity 0.5 halves premultiplied values, opacity 0 performs no sampling).

#### T25.04.06 — Materializer integration and missing-image placeholder

- Status: done
- Estimate: M
- Depends on: T25.04.01, S14.15
- Spec: FR-RAS-171, FR-RAS-178
- Files: src/PowerSharp.Rendering/Raster/Images/ImageSource.cs, src/PowerSharp.Rendering/Raster/Images/PlaceholderDrawer.cs
- Done when: Raster images are materialized through `IImageMaterializer.Materialize(resource, targetPixelSize, ct)` with the target size equal to the destination's device size (lengths of the transformed unit-square edges, rounded up) divided by the visible fraction of the source rectangle and capped by the intrinsic size, so decoding and image effects happen once per size bucket; materialized buffers are released at the end of the page; a materialization exception other than cancellation draws the chapter 14 missing-image placeholder (#F2F2F2 fill, #A6A6A6 one-pixel border, centred team-authored icon) in the destination parallelogram and reports `PS2504` with the image ID; `OperationCanceledException` propagates.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Images/ImageSourceTests.cs with the S03.06 `FakeImageMaterializer` (target sizes for 1:1, 0.25× and 4× draws and a half-width crop, one materialization for two draws in the same bucket, buffers released per page, a throwing materializer gives the placeholder pixels and `PS2504`, cancellation propagates).

#### T25.04.07 — Vector image resources as sub-lists

- Status: done
- Estimate: S
- Depends on: T25.04.01
- Spec: FR-RAS-177
- Files: src/PowerSharp.Rendering/Raster/Images/VectorImageDrawer.cs
- Done when: `DrawImage` of a vector resource (EMF, WMF or SVG interpreted by chapter 14) executes its sub-list with `DrawList` semantics through `VectorImage.DestinationTransform(resource, drawMatrix)` (S03.06), clipped to the destination parallelogram, with the crop rectangle mapped into the sub-list's intrinsic space and, when opacity is below 1, inside an isolated layer with that opacity; the backend never rasterizes vector content to an intermediate image.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Images/VectorImageDrawerTests.cs (a vector image renders byte-identically to the equivalent clipped `DrawList`, a crop to the top-left quarter, opacity 0.5 equals an isolated layer with that opacity, no materializer call recorded).

### S25.05 — Layers, blending and effects

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.01, S03.05
- Spec: FR-RAS-200..240, RR-RAS-003..004, RR-RAS-009..010
- Story: As a rendering developer, I want layers with all 16 blend modes, isolation, soft masks and every effect of spec 03 §4.5, so that transparency and effects render exactly as specified in raster output and raster islands.
- Acceptance criteria:
  1. `PopLayer` applies effects, soft mask, opacity and blend mode in that order and composites onto the parent within the current clip.
  2. All 16 blend modes follow the W3C formulas in float32 with the general compositing formula, for isolated and non-isolated groups, in gamma-encoded sRGB.
  3. Alpha and luminosity soft masks multiply the layer as specified.
  4. Blur, soft edge, glow, shadows, reflection and fill overlay follow spec §6.7 and compose in the spec 03 §4.5 order, and radii above the limit are clamped with `PS2502`.

#### T25.05.01 — Layer lifecycle, bounds and opacity

- Status: done
- Estimate: M
- Depends on: T25.08.06
- Spec: FR-RAS-200, FR-RAS-206, FR-RAS-207, RR-RAS-004
- Files: src/PowerSharp.Rendering/Raster/Layers/LayerStack.cs, src/PowerSharp.Rendering/Raster/Layers/LayerCompositor.cs
- Done when: `PushLayer` computes the device bounds through T25.08.06, rents a layer surface and redirects drawing to it; `PopLayer` applies, in order, effects (T25.05.06 to T25.05.08), soft mask (T25.05.05), opacity and the blend-mode composite onto the parent within the current clip (spec §6.6); opacity is the 8-bit factor round(opacity × 255) applied with div255 to every premultiplied channel; the layer's `ClipPathId` clips the composite; a layer whose bounds are empty after clipping skips its commands while keeping scopes balanced; layer buffers return to the pool at `PopLayer`.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Layers/LayerLifecycleTests.cs (opacity 0.5 on two overlapping opaque squares shows no double darkening in the overlap, unlike per-command alpha; an empty-bounds layer skips its commands (counter); the layer clip applies at composite time; the pool is balanced after nested layers).

#### T25.05.02 — Isolated and non-isolated group compositing

- Status: done
- Estimate: M
- Depends on: T25.05.01
- Spec: FR-RAS-201, FR-RAS-204, RR-RAS-003
- Files: src/PowerSharp.Rendering/Raster/Layers/GroupCompositor.cs
- Done when: Isolated layers start transparent; non-isolated layers start with a copy of the backdrop over their bounds and are composited with the W3C Compositing Level 1 non-isolated group formula, which removes the initial backdrop contribution using its alpha so the backdrop is not counted twice; a non-isolated `Normal` layer with opacity 1 and no mask or effects draws straight into the parent without a layer surface (`LayerParams.IsPassThrough`, a layer clip becoming a pushed clip); compositing works on premultiplied 8-bit values in gamma-encoded sRGB and never in linear light.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Layers/GroupCompositingTests.cs (a non-isolated Multiply group over a gradient backdrop against a float64 W3C reference within one 8-bit step; the isolated variant differs as the reference predicts; a pass-through layer rents no surface and equals direct drawing byte for byte; 50% white over black gives 128, not the linear-light 188).

#### T25.05.03 — Separable blend modes

- Status: done
- Estimate: M
- Depends on: T25.05.02
- Spec: FR-RAS-202, FR-RAS-204, RR-RAS-009
- Files: src/PowerSharp.Rendering/Raster/Blending/SeparableBlend.cs, src/PowerSharp.Rendering/Raster/Blending/BlendCompositor.cs
- Done when: Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn, HardLight, SoftLight, Difference and Exclusion are evaluated on unpremultiplied float32 colours (C = c ÷ α, 0 when α = 0) with the W3C Compositing Level 1 formulas (ColorDodge and ColorBurn with their 0 and 1 special cases, SoftLight with its D(x) branch at 0.25), combined with c_o = c_s (1 − α_b) + c_b (1 − α_s) + α_s α_b B(C_b, C_s) and α_o = α_s + α_b (1 − α_s) (spec §6.4) in a fixed operation order without fused multiply-add, and rounded half up to 8 bits; `Normal` keeps the integer source-over path.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Blending/SeparableBlendTests.cs (each mode on a grid of 256 source × 256 backdrop values at three alpha levels against a float64 W3C reference within one 8-bit step, ColorDodge and ColorBurn edge cases at 0 and 255, the SoftLight branch boundary, identical results for every SIMD width).

#### T25.05.04 — Non-separable blend modes

- Status: done
- Estimate: S
- Depends on: T25.05.03
- Spec: FR-RAS-203, RR-RAS-009
- Files: src/PowerSharp.Rendering/Raster/Blending/NonSeparableBlend.cs
- Done when: Hue, Saturation, Color and Luminosity use the W3C `Lum` (0.3 R + 0.59 G + 0.11 B), `ClipColor`, `SetLum`, `Sat` and `SetSat` functions on unpremultiplied float32 colours, with the general formula and rounding of T25.05.03; `SetSat` handles inputs whose maximum equals their minimum, and `ClipColor` brings out-of-gamut results back into [0, 1].
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Blending/NonSeparableBlendTests.cs (each mode against a float64 reference on 4,096 seeded colour pairs within one 8-bit step, grey inputs for `SetSat`, `ClipColor` on saturated colours, a Luminosity layer over a gradient backdrop against its golden).

#### T25.05.05 — Alpha and luminosity soft masks

- Status: done
- Estimate: S
- Depends on: T25.05.01
- Spec: FR-RAS-205, FR-DLS-042
- Files: src/PowerSharp.Rendering/Raster/Layers/SoftMaskRenderer.cs
- Done when: At `PopLayer`, the mask sub-list is rendered into an 8-bit mask surface over the layer bounds with the layer's transform; `Alpha` masks multiply the layer by the mask alpha; `Luminosity` masks multiply it by the BT.709 luminance of the mask composited on its backdrop colour (black when none), computed as (54 R + 183 G + 19 B + 128) >> 8 on 8-bit values, times the mask alpha (spec FR-RAS-205); the optional 256-entry transfer table of the mask (FR-DLS-042) maps the mask value before the multiplication.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Layers/SoftMaskTests.cs (an alpha-gradient mask fades the layer linearly within one step; luminance of white, black and 50% grey; the effect of a non-black backdrop colour; a transfer table that inverts the mask; an empty mask removes the layer).

#### T25.05.06 — Gaussian blur, box approximation and radius limits

- Status: done
- Estimate: M
- Depends on: T25.08.04, T25.03.02
- Spec: FR-RAS-231, FR-RAS-238, FR-RAS-239, RR-RAS-010
- Files: src/PowerSharp.Rendering/Raster/Effects/GaussianBlur.cs, src/PowerSharp.Rendering/Raster/Effects/BoxBlurApproximation.cs, src/PowerSharp.Rendering/Raster/Effects/EffectRadius.cs
- Done when: Blur runs separably on 16-bit premultiplied intermediates with σ = radius ÷ 2 in device pixels and a kernel of half-width ⌈3σ⌉ whose weights, computed with `DeterministicMath.Exp`, are quantized to 16-bit fixed point summing to 65,536 (residue on the centre weight), with transparent pixels outside the surface; above σ = 8 device pixels the three-box approximation of the Filter Effects specification (d = ⌊σ × 3 √(2π) ÷ 4 + 0.5⌋, three boxes of size d when d is odd, two of size d and one of size d + 1 when it is even) is used, selected by one constant so open question 8 can change it; `Blur` without grow clips the result to the original content bounds and with grow extends them by the radius; radii above `MaxBlurRadiusPoints`, converted to device pixels, are clamped with `PS2502`.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Effects/GaussianBlurTests.cs (kernel weights sum to 65,536 and match a float64 Gaussian within 1/65,536 each; a symmetric impulse response; σ = 8 uses the exact kernel and σ = 8.01 the box path; the box path stays within the spec 03 §7 parity tolerance of the exact kernel; bounds with and without grow; clamping with `PS2502` at 501 pt).

#### T25.05.07 — Soft edge and glow by distance transform

- Status: done
- Estimate: M
- Depends on: T25.05.06, T25.03.06
- Spec: FR-RAS-232, FR-RAS-233
- Files: src/PowerSharp.Rendering/Raster/Effects/SoftEdgeEffect.cs, src/PowerSharp.Rendering/Raster/Effects/GlowEffect.cs
- Done when: Soft edge computes M = 1 where the exact Euclidean distance (T25.03.06 transform) from the pixel centre to the nearest pixel with A < 128 exceeds r ÷ 2 and 0 elsewhere, feathers it with G_{r÷4}, and multiplies C by the result (spec §6.7); glow computes D = 1 where the distance to the nearest pixel with A ≥ 128 is below r ÷ 2 and 0 elsewhere, blurs it with G_{r÷4}, colourizes it with the glow colour premultiplied by its alpha and composites it beneath the content; radii are device pixels obtained from the page-space effect lengths and the device scale.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Effects/MorphologyEffectTests.cs (a soft edge on a 100-px square leaves pixels farther than r ÷ 2 + 3σ from the edge unchanged and fades edge pixels monotonically; the glow of a disc falls off radially and symmetrically within one step; radius 0 is the identity; glow beneath semi-transparent content shows through it).

#### T25.05.08 — Shadows, reflection, fill overlay and effect composition order

- Status: done
- Estimate: L
- Depends on: T25.05.03, T25.05.06, T25.05.07, T25.03.01
- Spec: FR-RAS-230, FR-RAS-234, FR-RAS-235, FR-RAS-236, FR-RAS-237, RR-RAS-010
- Files: src/PowerSharp.Rendering/Raster/Effects/ShadowEffects.cs, src/PowerSharp.Rendering/Raster/Effects/ReflectionEffect.cs, src/PowerSharp.Rendering/Raster/Effects/FillOverlayEffect.cs, src/PowerSharp.Rendering/Raster/Effects/EffectPipeline.cs
- Done when: `EffectPipeline` follows the S03.05 `EffectCompositionPlan`: soft edge, blur, inner shadow and fill overlay on the content, then reflection, outer shadow, glow and content composited source-over from bottom to top into an effect surface sized by `EffectBounds.Compute`; the outer shadow is S = colourize(transform(G_{blur÷2}(A))) with scale (s_x, s_y) and skew (k_x, k_y) about the alignment point of the content bounds followed by translation by distance along direction (bilinear resampling of the transformed alpha); the inner shadow is S = G_{blur÷2}(shift(1 − A, distance, direction)) × colour composited source-atop inside A; the reflection mirrors C about the alignment edge, multiplies it by the alpha ramp from start opacity at the start position to end opacity at the end position along the fade direction, blurs it with G_{blur÷2}, then scales, skews and offsets it; the fill overlay blends its paint over C with the effect's blend mode inside A; all intermediates are 16-bit.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Effects/EffectPipelineTests.cs (an outer shadow at distance 10 px and 45° moves the shadow centroid by (7.07, 7.07) ± 0.1 px; a skewed shadow about the bottom alignment point; the inner shadow stays inside A; reflection alpha at the start and end positions; a Multiply fill overlay changes only pixels inside A; every input order of a five-effect stack gives the same output; the output layer order matches its golden).

### S25.06 — Raster island renderer

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.05
- Spec: FR-RAS-260..264
- Story: As a PDF, XPS or SVG exporter implementer, I want the layers my format cannot express rasterized into pixel-aligned islands with an optional backdrop, so that effects and blend modes survive fixed-layout export while the rest of the page stays vector.
- Acceptance criteria:
  1. `RenderIsland` rasterizes exactly the requested layer subtree within its bounds at the requested DPI (default 300) into premultiplied RGBA with transparency.
  2. With `IncludeBackdrop`, the island contains the earlier page content within the bounds composited under the layer.
  3. Islands above `MaxRasterIslandPixels` render at the highest DPI that fits and report `PS0510` (chapter 05), and a layer index of −1 renders the whole page.
  4. Adjacent islands meet without seams, and island bytes are identical on every RID.

#### T25.06.01 — RenderIsland request handling and subtree extraction

- Status: done
- Estimate: M
- Depends on: T25.05.08
- Spec: FR-RAS-260, FR-RAS-265, FR-DLS-074
- Files: src/PowerSharp.Rendering/Raster/Islands/RasterIslandRenderer.cs, src/PowerSharp.Rendering/Raster/Islands/IslandRequestValidator.cs
- Done when: `IRasterIslandRenderer.Render` (S03.08 contract) and `RenderIsland(RasterIslandRequest)` check that `LayerCommandIndex` points at a `PushLayer` of the page and that the bounds are finite and non-empty (`ArgumentException` otherwise), replay the transform and clip state in effect at that command, rasterize the layer and its subtree up to the matching `PopLayer` into a transparent premultiplied RGBA8 surface covering the bounds at the requested DPI (default 300), and return the pixels with their page-space placement rectangle; no other page content is drawn.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Islands/RasterIslandRendererTests.cs (a shadowed layer in the middle of a page renders only that layer; the transform and clip in effect at the command apply; an invalid index throws; the island equals the same region cropped from a 300-DPI full-page render of a page that contains only that layer).

#### T25.06.02 — Island grid alignment

- Status: done
- Estimate: S
- Depends on: T25.06.01
- Spec: FR-RAS-263
- Files: src/PowerSharp.Rendering/Raster/Islands/IslandGrid.cs
- Done when: Islands use k = DPI ÷ 72 and an offset that puts the bounds origin, snapped down to the island grid anchored at the page origin (multiples of 1 ÷ k points), at device (0, 0) (spec §6.1); the far edge is snapped up, so the island covers whole grid pixels and its placement rectangle is exact in page space; `IslandGrid` is public and `[EditorBrowsable(Advanced)]` so the native binding computes the same grid; islands abutting in page space produce pixel columns that tile the grid without gap or overlap.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Islands/IslandGridTests.cs (snapping of fractional bounds at 300 DPI, the placement rectangle equals the grid-aligned bounds, two adjacent islands of a split gradient rectangle reassemble byte-identically into the island of the union).

#### T25.06.03 — Backdrop inclusion

- Status: done
- Estimate: S
- Depends on: T25.06.01
- Spec: FR-RAS-261
- Files: src/PowerSharp.Rendering/Raster/Islands/IslandBackdrop.cs
- Done when: With `IncludeBackdrop`, the page background and the commands before `LayerCommandIndex` whose builder-computed bounds intersect the island bounds are drawn into the island surface first, entering the scopes open at the layer command so the backdrop sees the same clips, and the layer is then composited onto them with its blend mode; the result is the composited region that a blend-mode fallback places on the page (spec 03 §5.2).
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Islands/IslandBackdropTests.cs (a Multiply layer over a gradient: the island with backdrop equals the full-page render cropped to the bounds byte for byte; commands entirely outside the bounds are not executed (recording counter); without backdrop the island is transparent outside the layer content).

#### T25.06.04 — DPI reduction under MaxRasterIslandPixels

- Status: done
- Estimate: S
- Depends on: T25.06.02
- Spec: FR-RAS-262
- Files: src/PowerSharp.Rendering/Raster/Islands/IslandResolutionPolicy.cs
- Done when: When the island's grid-aligned pixel count at the requested DPI exceeds `MaxRasterIslandPixels` (`RasterLimits.MaxRasterIslandPixels`, default 64 Mi pixels), the renderer picks the highest DPI d not above the requested one whose grid-aligned pixel count fits (computed analytically, then lowered in steps of 1/100 DPI, at most 64 steps, until it fits), renders at d and reports `PS0510` (chapter 05 RR-DIA-002) with the island bounds and the requested and used DPI; when the S03.08 planner already lowered the DPI with `PS0301`, `PS0510` appears only if the renderer lowers it further; the placement rectangle reflects the used DPI.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Islands/IslandResolutionPolicyTests.cs (a 30 × 30 inch island at 300 DPI is reduced to fit 67,108,864 pixels with `PS0510` naming both DPIs; a fitting island is unchanged with no diagnostic; the pixel count after grid snapping never exceeds the limit).

#### T25.06.05 — Island determinism across RIDs

- Status: done
- Estimate: S
- Depends on: T25.06.03, T25.06.04, S03.12
- Spec: FR-RAS-264
- Files: tests/PowerSharp.Rendering.Tests/Raster/Islands/IslandDeterminismTests.cs, tests/fixtures/raster/island-hashes.json
- Done when: Islands of every effect, blend-mode and soft-mask conformance scene at 150 and 300 DPI hash (SHA-256 of the pixel bytes) to the values committed in `island-hashes.json` on every Tier 1 RID and every SIMD width, and repeated renders in one process are byte-identical; the hashes are regenerated only when `POWERSHARP_UPDATE_SNAPSHOTS=1` is set.
- Tests: The test itself on the Tier 1 CI legs, plus a run with `ForcedSimdWidth` 0 (scalar) and 128.

### S25.07 — Raster output encoders

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.09, S14.02, S14.03, S14.04, S14.13, S24.01
- Spec: FR-RAS-320..328, SR-RAS-001..008
- Story: As an application developer, I want rendered pages saved as PNG, JPEG, BMP, GIF and TIFF (including multi-page TIFF) with correct metadata, so that outputs open in every viewer with the right size, colour depth and resolution.
- Acceptance criteria:
  1. `RenderedImage.Save` and `Encode` produce every format of FR-RAS-320 except WebP (added by S25.22 at M6), and the files decode with the chapter 14 decoders to the rendered pixels.
  2. Unsupported pixel-format combinations convert to the nearest supported format with `PS2505` or `PS2508`.
  3. PNG, JPEG, BMP, GIF and TIFF files carry the metadata of spec §5 and no timestamps or host names.
  4. `SaveAsTiff` writes one page per output page in order with bounded memory, using CCITT Group 4 for `Indexed1` and LZW otherwise by default.
  5. `SaveAsImages` writes each page to its stream in page order.

#### T25.07.01 — RenderedImage Save and Encode dispatch

- Status: done
- Estimate: S
- Depends on: T25.09.08
- Spec: FR-RAS-320, FR-RAS-322, SR-RAS-007
- Files: src/PowerSharp.Rendering/Raster/RenderedImage.cs, src/PowerSharp.Rendering/Raster/Output/Encoding/RasterEncoder.cs
- Done when: `Save(Stream, RasterFormat?)`, `Save(string path)` and `Encode(RasterFormat?)` take the format from the argument, else from the options the image was rendered with, else (path overload) from the extension (`.png`, `.jpg`, `.jpeg`, `.bmp`, `.gif`, `.tif`, `.tiff`, `.webp`, case-insensitive), and build the chapter 14 encoder options: `PngEncoderOptions` with `Level = PngCompression` and the DPI, `JpegEncoderOptions` with `Quality = JpegQuality` and the DPI, `BmpEncoderOptions`, `GifEncoderOptions` and `TiffEncoderOptions`; `RasterFormat.WebP` throws `FeatureNotSupportedException` until T25.22.01 dispatches it; an unknown extension throws `ArgumentException` listing the supported ones; no encoder receives a timestamp, host name or file path.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/RasterEncoderTests.cs (format precedence, the extension table, quality and compression reaching the encoder options through a test seam, the unknown-extension error, `Encode` equal to `Save` into a `MemoryStream`, two renders under fake `TimeProvider` values an hour apart giving byte-identical files).

#### T25.07.02 — Pixel-format compatibility per output format

- Status: done
- Estimate: S
- Depends on: T25.07.01
- Spec: FR-RAS-320, FR-RAS-321
- Files: src/PowerSharp.Rendering/Raster/Output/Encoding/PixelFormatCompatibility.cs, src/PowerSharp.Rendering/Raster/RasterPipeline.cs
- Done when: A table lists the pixel formats each `RasterFormat` supports (PNG and TIFF all; JPEG `Gray8` and `Rgb24`; BMP `Indexed1`, `Indexed4`, `Indexed8`, `Rgb24` and `Rgba32`; GIF the indexed formats; WebP `Rgb24` and `Rgba32`) and resolves other requests to the nearest supported one: JPEG with `Rgba32` flattens to `Rgb24` and reports `PS2505` once when a pixel had α < 255; JPEG with `Indexed1` uses `Gray8` and with `Indexed4` or `Indexed8` uses `Rgb24`; BMP and GIF with `Gray8` use `Indexed8` with a grey palette; GIF with `Rgb24` or `Rgba32` quantizes to `Indexed8` with a transparent index; WebP with `Gray8` or an indexed format widens to `Rgb24` (or `Rgba32` with transparency); every substitution reports `PS2508` with the requested and used formats; when the output format is known at render time the pipeline resolves the pixel format before post-processing, and `Save` to another format converts the stored pixels.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/PixelFormatCompatibilityTests.cs (the full 6 × 6 table of format and pixel format with the expected resolved format and diagnostic; no `PS2505` for an opaque page; one conversion only when the format is known at render time).

#### T25.07.03 — PNG and JPEG metadata

- Status: done
- Estimate: S
- Depends on: T25.07.02
- Spec: SR-RAS-001, SR-RAS-002, FR-RAS-284
- Files: src/PowerSharp.Rendering/Raster/Output/Encoding/PngOutput.cs, src/PowerSharp.Rendering/Raster/Output/Encoding/JpegOutput.cs
- Done when: PNG output contains IHDR, sRGB with rendering intent 0, pHYs with round(DPI ÷ 0.0254) pixels per metre in both axes and unit 1, PLTE and tRNS for indexed images with transparency, IDAT and IEND, and no tIME, tEXt, zTXt or iTXt chunk; JPEG output contains JFIF APP0 with density unit 1 and the rounded DPI in both axes, uses 4:4:4 chroma subsampling when `JpegQuality` ≥ 90 and 4:2:0 otherwise, and has no Exif or COM segment.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/PngJpegMetadataTests.cs (the chunk list and a pHYs value of 3,780 at 96 DPI; tRNS only with transparency; JFIF densities 96 and 150; SOF sampling factors at quality 89 and 90; the files decode with the chapter 14 decoders).

#### T25.07.04 — BMP and GIF output

- Status: done
- Estimate: S
- Depends on: T25.07.02
- Spec: SR-RAS-003, SR-RAS-004
- Files: src/PowerSharp.Rendering/Raster/Output/Encoding/BmpOutput.cs, src/PowerSharp.Rendering/Raster/Output/Encoding/GifOutput.cs
- Done when: BMP output uses BITMAPINFOHEADER for 1, 4, 8 and 24 bits and BITMAPV5HEADER with an sRGB colour space and alpha mask for `Rgba32`, with pels per metre round(DPI ÷ 0.0254) in both axes; GIF output is GIF89a with one global palette, a Graphic Control Extension only when a transparent index is used (pixels with α < 128 before quantization are transparent) and no Netscape loop, comment or other application extension.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/BmpGifOutputTests.cs (header sizes 40 and 124, bit counts, pels per metre, the GCE present only with transparency, no application extension, round trips through the chapter 14 decoders).

#### T25.07.05 — TIFF options, page encoding and CCITT conversion

- Status: done
- Estimate: M
- Depends on: T25.07.02
- Spec: FR-RAS-323, FR-RAS-324, SR-RAS-005, SR-RAS-006
- Files: src/PowerSharp.Rendering/Raster/Output/Tiff/TiffOptions.cs, src/PowerSharp.Rendering/Raster/Output/Tiff/TiffPageEncoder.cs, src/PowerSharp.Rendering/PublicAPI.Unshipped.txt
- Done when: `TiffOptions` exists as in spec §3.3 (`Raster` with `Format = Tiff` and `Dpi = 96`, `Render`, `Compression = Default`, `PixelFormat = Rgb24`, `BlackWhite = Auto`, `WritePageNames = true`) with validation; `TiffOutputCompression.Default` resolves to CCITT Group 4 for `Indexed1` and to LZW with horizontal predictor otherwise; a CCITT compression with any other pixel format converts the page to `Indexed1` with `BlackWhite` and reports `PS2507`; each page carries the SR-RAS-005 tags (NewSubfileType, ImageWidth, ImageLength, BitsPerSample, Compression, PhotometricInterpretation WhiteIsZero for CCITT, BlackIsZero for grey, RGB or palette, StripOffsets, SamplesPerPixel, RowsPerStrip, StripByteCounts, XResolution, YResolution, ResolutionUnit 2, Predictor 2 for LZW and Deflate on 8-bit samples, ExtraSamples 2 for RGBA, ColorMap for palettes, T4Options or T6Options 0 for CCITT, Software "PowerSharp" with the package version) through the chapter 14 `TiffEncoderOptions` and `TiffPageInfo`; with `WritePageNames`, PageName holds the page title as UTF-8 with control characters removed and truncated on a code-point boundary to at most 255 bytes.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/Tiff/TiffPageEncoderTests.cs (the default compression per pixel format, `PS2507` for `CcittGroup3` with `Rgb24`, the tag set of one page per pixel format, truncation of a 300-byte title with a multi-byte character at the boundary, removal of control characters).

#### T25.07.06 — Multi-page SaveAsTiff

- Status: done
- Estimate: M
- Depends on: T25.07.05, T25.11.01, T25.12.02, S07.01
- Spec: FR-RAS-325, FR-RAS-326, SR-RAS-005, SR-RAS-006
- Files: src/PowerSharp.Rendering/Raster/Output/Tiff/MultiPageTiffExporter.cs, src/PowerSharp.Rendering/Raster/Output/RasterExportExtensions.cs
- Done when: `SaveAsTiff(presentation, output, options, pages, ct)` creates a chapter 24 `RenderSession` with `TiffOptions.Render`, enumerates `GetPages(pages ?? PageSelection.AllSlides)` under the configured page layout (slides, notes pages or handout pages), builds pages with `BuildPages`, rasterizes up to `MaxDegreeOfParallelism` pages ahead through the `PageScheduler` of T25.11.01 with the backend chosen by the T25.12.02 selector, converts each page to the TIFF pixel format and appends it to a chapter 14 `TiffWriter` strictly in page order, then calls `Complete` so PageNumber holds (index, total) (spec §6.9); NewSubfileType is 0 for a single page and 2 for multi-page files; each page keeps its own size and resolution, so slides and notes pages may mix; PageName comes from `SlideBase.GetTitle()` of the page's source slide; no more than the in-flight pages are held in memory; a failure on any page aborts the export with the exception and leaves the stream incomplete.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/Tiff/SaveAsTiffTests.cs (a 3-slide deck: page order, PageNumber totals, per-page DPI, NewSubfileType 0 versus 2, a hidden slide excluded unless selected; a synthetic page source mixing portrait and landscape sizes; a page that throws aborts the export; the peak number of live surfaces measured by the pool never exceeds the in-flight count).

#### T25.07.07 — SaveAsImages

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T25.07.06
- Spec: FR-RAS-327
- Files: src/PowerSharp.Rendering/Raster/Output/RasterExportExtensions.cs
- Done when: `SaveAsImages(presentation, output, options, render, ct)` renders every page of the session's default selection under the render page layout (all slides; hidden ones only with `IncludeHiddenSlides`), calls `output(pageRef)` once per page in page order, encodes the page into the returned stream with `RenderedImage.Save(stream, options.Format)`, flushes it and leaves it open (the caller owns it), and may rasterize ahead up to `MaxDegreeOfParallelism` pages while writing in order.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/SaveAsImagesTests.cs (callback order and `PageRef` values for 5 slides, the format honoured, streams left open, hidden-slide handling, cancellation between pages).

### S25.08 — Surfaces, memory and backend contract

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.08, S05.02
- Spec: FR-RAS-001..006, FR-RAS-020..024, FR-RAS-380..383
- Story: As a backend implementer, I want the backend class, command execution, pooled surfaces and raster limits in place, so that every drawing feature plugs into one validated, bounded and cancellable pipeline.
- Acceptance criteria:
  1. `ManagedRasterBackend` declares every `BackendCapabilities` flag except the M3 flags of S25.21 and executes every command of a validated display list into a pooled surface; the public `Render` overload and the document flow are completed by the raster pipeline of S25.09.
  2. Unbalanced scopes and unknown resource IDs are rejected with `ArgumentException` before any pixel is written.
  3. Surfaces are premultiplied RGBA8 with 64-byte-aligned rows from the chapter 05 pool, and every buffer is returned after success, failure or cancellation.
  4. Oversized surfaces are refused before allocation (downscaled with `PS2501`, or `ResourceLimitExceededException`), and layers beyond the limits are drawn directly into their parent with `PS2502`.
  5. Builder-accepted lists never make the rasterizer throw, size arithmetic is overflow-checked, and the backend performs no I/O.

#### T25.08.01 — Backend class, options and capabilities

- Status: done
- Estimate: S
- Depends on: S01.08
- Spec: FR-RAS-001
- Files: src/PowerSharp.Rendering/Raster/ManagedRasterBackend.cs, src/PowerSharp.Rendering/Raster/RasterBackendOptions.cs, src/PowerSharp.Rendering/PublicAPI.Unshipped.txt
- Done when: `ManagedRasterBackend` (sealed, namespace `PowerSharp.Rendering.Raster`) implements `IDisplayListBackend` and `IRasterIslandRenderer` from S03.08 and reports `Capabilities` as the OR of every `BackendCapabilities` member except `SweepGradients` and `CompositeOperators`, which T25.21.03 adds at M3; `RasterBackendOptions` (sealed record with `Validate()`) carries `RasterLimits`, the chapter 05 `ResourceBudget`, the `IImageMaterializer`, the `IDiagnosticsSink` and the glyph mask cache budget; the public surface is recorded in `PublicAPI.Unshipped.txt` with XML documentation.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/ManagedRasterBackendTests.cs asserts that `Capabilities` equals the OR of every flag except the two M3 flags, and that `RasterBackendOptions.Validate` rejects negative limits and a negative cache budget.

#### T25.08.02 — Display-list validation before drawing

- Status: done
- Estimate: S
- Depends on: T25.08.01
- Spec: FR-RAS-004
- Files: src/PowerSharp.Rendering/Raster/Execution/DisplayListValidator.cs
- Done when: Before drawing, one pass over the command span and every referenced sub-list (each visited once) checks that transform, clip, layer, tag and artifact scopes are balanced and properly nested, that every resource ID (path, paint, stroke, image, glyph run, sub-list, link, tag) indexes an existing resource of the right kind, and that `DrawList` references form no cycle; any violation throws `ArgumentException` naming the command index, the opcode and the offending ID before a pixel is written; the pass is O(commands) and allocates nothing beyond a pooled scope stack.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Execution/DisplayListValidatorTests.cs feeds raw command spans and resource tables (an unbalanced `PopLayer`, a dangling paint ID, a stroke ID used as a paint, a sub-list cycle) and asserts the `ArgumentException` details and an untouched destination surface; a valid builder-made list passes.

#### T25.08.03 — Command dispatch, state stack and DrawList

- Status: done
- Estimate: M
- Depends on: T25.08.02, T25.08.04
- Spec: FR-RAS-002, FR-RAS-003, FR-RAS-006
- Files: src/PowerSharp.Rendering/Raster/Execution/CommandExecutor.cs, src/PowerSharp.Rendering/Raster/Execution/RasterState.cs, src/PowerSharp.Rendering/Raster/RenderContext.cs
- Done when: `CommandExecutor` walks the commands in order with a state stack of transform (pre-multiplied in the row-vector convention of spec 03 §3), clip and layer entries; `BeginTag`, `EndTag`, `BeginArtifact`, `EndArtifact`, `Link` and element annotations draw nothing; `DrawList` executes the sub-list with its matrix pre-multiplied onto the current transform, inheriting clip and layer state, and nesting deeper than `RasterLimits.MaxLayerDepth` skips the sub-list with `PS2502`; drawing opcodes dispatch through one switch to handler methods that later tasks fill in (until then they draw nothing); cancellation is checked between commands; `RenderContext` carries the target surface, state, limits, diagnostics, budget, the antialias flag and the interpolation override; an internal `RenderToSurface(page, context)` executes a validated list for tests and for the raster pipeline; no display list is retained after a page completes.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Execution/CommandExecutorTests.cs (transform composition order with a recording handler; tag, artifact and link commands leave the surface untouched; a `DrawList` inside a translated clip inherits both; recursion past the depth limit reports `PS2502` once; a token cancelled after the third command stops before the fourth).

#### T25.08.04 — Pooled premultiplied surfaces and 16-bit intermediates

- Status: done
- Estimate: M
- Depends on: T25.08.01
- Spec: FR-RAS-020, FR-RAS-021, FR-RAS-024
- Files: src/PowerSharp.Rendering/Raster/Surfaces/Surface.cs, src/PowerSharp.Rendering/Raster/Surfaces/Surface16.cs, src/PowerSharp.Rendering/Raster/Surfaces/SurfacePool.cs
- Done when: `Surface` is premultiplied RGBA8, row-major, with a stride rounded up to a multiple of 64 bytes and the first row 64-byte aligned within its pooled buffer; `Surface16` holds 16 bits per channel for filter and effect intermediates (8 to 16 bits as v × 257, back as (v × 255 + 32,767) ÷ 65,535); all buffers are rented from the chapter 05 `BudgetedBufferPool` of the session `ResourceBudget`; a render scope tracks every rented buffer and returns it on success, on an exception and on cancellation, and debug builds assert that none is outstanding when the scope ends.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Surfaces/SurfacePoolTests.cs (stride and alignment for widths 1, 15, 16 and 1,000; 8-to-16-to-8-bit round trips of all 256 values; budget charged and released; zero outstanding buffers after a render whose handler throws and after cancellation).

#### T25.08.05 — Raster limits and output downscale

- Status: done
- Estimate: S
- Depends on: T25.08.04, T05.01.01
- Spec: FR-RAS-022, FR-RAS-380, FR-RAS-382
- Files: src/PowerSharp.Rendering/Raster/RasterLimits.cs, src/PowerSharp.Rendering/Raster/Surfaces/SurfaceSizePolicy.cs, eng/limits/limits.json, docs/spec/25-raster-backend.md, docs/spec/05-diagnostics-limits-resources.md
- Done when: `RasterLimits` (defaults of spec §3.3) enforces the chapter 05 catalog limits `MaxRenderPixels`, `MaxRasterIslandPixels` and `MemoryBudgetBytes` and registers `MaxRenderDimension`, `MaxRasterLayerDepth`, `MaxRasterLayerPixels` and `MaxEffectRadiusPoints` in `eng/limits/limits.json` with the spec §8 defaults, so each limit has one name and one set of preset values (both chapters updated in the same change), and `RasterLimits.From(ResourceLimits)` reads them; a requested surface above `MaxPixels` or `MaxDimension` is refused before allocation: with the limit action `Clamp` both dimensions shrink by the same factor to the largest size that fits (floor, minimum 1) and `PS2501` reports the requested and used sizes, and with `Fail` a `ResourceLimitExceededException` names the limit and its value; width × height and stride × height use checked `long` arithmetic.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Surfaces/SurfaceSizePolicyTests.cs (a 40,000 × 30,000 request fails with `PS0511` naming `MaxRenderPixels`, or with the `Clamp` action is scaled to fit 268,435,456 pixels with the aspect ratio kept; a 1 × 40,000 request is scaled to `MaxRenderDimension` with `PS2501`; `int.MaxValue` dimensions do not overflow).

#### T25.08.06 — Layer surface sizing and limits

- Status: done
- Estimate: S
- Depends on: T25.08.03, T25.08.05
- Spec: FR-RAS-023
- Files: src/PowerSharp.Rendering/Raster/Surfaces/LayerSurfaceAllocator.cs
- Done when: Layer surfaces are sized to the layer's `Bounds` hint transformed to device space (the current clip bounds when the hint is absent), intersected with the current clip bounds and the parent surface, and rounded outward to whole pixels (floor of the minimum, ceiling of the maximum); a layer nested deeper than `MaxLayerDepth`, or whose pixels would bring the live layer pixels above `MaxLayerPixels`, draws its content directly into the parent with the layer opacity multiplied into each drawing command and without effects, soft mask or blend mode, and reports `PS2502` with the depth or pixel count.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Surfaces/LayerSurfaceAllocatorTests.cs (outward rounding of fractional bounds, intersection with clip and parent, a missing bounds hint, flattening at depth 65 with `PS2502`, a layer over `MaxLayerPixels` drawn directly).

#### T25.08.07 — No-throw guards, overflow checks and I/O audit

- Status: done
- Estimate: S
- Depends on: T25.08.03
- Spec: FR-RAS-381, FR-RAS-382, FR-RAS-383
- Files: src/PowerSharp.Rendering/Raster/Execution/CommandExecutor.cs, src/PowerSharp.Rendering/Raster/Execution/HandlerGuards.cs, tests/PowerSharp.Rendering.Tests/Raster/Execution/RasterIoAuditTests.cs
- Done when: Every drawing handler checks its preconditions (finite geometry, non-empty device bounds, resource kinds, sizes within limits) and reports the matching `PS25xx` diagnostic instead of throwing, so only validation `ArgumentException`s, `ResourceLimitExceededException` under the `Fail` action and `OperationCanceledException` can escape a render, and no catch-all handler hides bugs; size and offset arithmetic in surfaces, layers, masks, effects and islands runs in `checked` contexts; an audit test reads the compiled `PowerSharp.Rendering` assembly with `System.Reflection.Metadata` and asserts that no method of the `PowerSharp.Rendering.Raster` namespace other than `RenderedImage.Save(string)` references `System.IO.File`, `FileStream`, `Directory`, `Path.GetTempPath` or any `System.Net` type.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Execution/NoThrowTests.cs (200 seeded random builder-accepted lists with extreme values render without exceptions; an injected overflow in a test handler yields a diagnostic, not an exception) and RasterIoAuditTests.cs (the member-reference scan).

### S25.09 — Raster options and colour post-processing

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.08
- Spec: FR-RAS-280..284, FR-RAS-300..305
- Story: As an application developer, I want one options record that controls output size, DPI, background, pixel format and colour post-processing, so that slide images come out at the size and colour depth my pipeline needs.
- Acceptance criteria:
  1. Size resolution follows `Width` and `Height`, one dimension, `Scale`, `Dpi` and `MaxLongEdge` in that order and maps the page exactly onto the pixel grid.
  2. Page, transparent and colour backgrounds behave as specified, and outputs without alpha are flattened onto white or the background colour.
  3. Every `RasterPixelFormat` is produced with the formulas of spec §4.13, including Wu quantization, dithering and every `BlackWhiteConversion` mode with `Auto` per spec §6.8.
  4. Vision simulation runs before pixel-format conversion, and post-processing is identical for surfaces from either backend.
  5. `ManagedRasterBackend.Render` and the document flow return `RenderedImage` values through one shared pipeline.

#### T25.09.01 — RasterOptions record, enums and validation

- Status: done
- Estimate: S
- Depends on: T24.01.01
- Spec: FR-RAS-280, IR-ARC-005
- Files: src/PowerSharp.Rendering/Raster/Output/RasterOptions.cs, src/PowerSharp.Rendering/Raster/Output/RasterEnums.cs, src/PowerSharp.Rendering/PublicAPI.Unshipped.txt
- Done when: `RasterOptions` is a sealed record with the properties and defaults of spec §3.3 (`Width`, `Height`, `Scale`, `Dpi` 96, `MaxLongEdge`, `PreserveAspectRatio` true, `Format` Png, `PixelFormat` Rgba32, `Background` Page, `BackgroundColor`, `Antialias` true, `InterpolationOverride`, `BlackWhite` Auto using the chapter 24 enum, `IndexedDither` FloydSteinberg, `Simulation` None, `JpegQuality` 90, `PngCompression` Optimal, `TiffCompression` (`TiffOutputCompression`) Default, `Backend` Auto); the enums `RasterFormat`, `RasterPixelFormat`, `TiffCompression`, `RasterBackground`, `VisionSimulation` and `RasterBackendKind` exist as listed (the clash of `TiffCompression` with the chapter 14 enum of the same name is raised for API review); `Validate()` throws `ArgumentException` naming the property for non-positive or non-finite `Width`, `Height`, `Scale`, `Dpi` or `MaxLongEdge`, `JpegQuality` outside 1–100, `Background = Color` without `BackgroundColor`, and undefined enum values.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/RasterOptionsTests.cs (defaults, one row per invalid value, `with` copies validated).

#### T25.09.02 — Output size resolution and device transform

- Status: done
- Estimate: S
- Depends on: T25.09.01, T25.08.05
- Spec: FR-RAS-280, FR-RAS-281, FR-RAS-284
- Files: src/PowerSharp.Rendering/Raster/Output/RasterSizing.cs
- Done when: `RasterSizing.Resolve(pageSizePoints, options)` returns the pixel width and height and the scales k_x and k_y: with `Width` and `Height` both set the page is fitted inside (k = min(W ÷ w, H ÷ h)) or stretched when `PreserveAspectRatio` is false; with one of them the other follows from the aspect ratio; otherwise `Scale` pixels per point, otherwise `Dpi` ÷ 72; `MaxLongEdge` then caps both by one factor; pixel dimensions are round(page size × k) with a minimum of 1, and k is recomputed as pixels ÷ page size so the device transform S(k_x, k_y) maps the page exactly onto the pixel grid (spec §6.1); the effective DPI is 72 × k_x, and stretched outputs carry 72 × k_x and 72 × k_y as separate resolution metadata; the result passes through the surface size policy of T25.08.05.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/RasterSizingTests.cs (a 16-row precedence table on 960 × 540 pt and 540 × 960 pt pages, rounding at .5, the minimum of 1, `MaxLongEdge` capping, the page corner mapping exactly onto the last pixel edge, the effective DPI).

#### T25.09.03 — Background modes and alpha flattening

- Status: done
- Estimate: S
- Depends on: T25.09.02
- Spec: FR-RAS-282, FR-RAS-283
- Files: src/PowerSharp.Rendering/Raster/Output/BackgroundPolicy.cs, src/PowerSharp.Rendering/Raster/Output/PostProcessing/AlphaFlattener.cs, src/PowerSharp.Rendering/Raster/Execution/CommandExecutor.cs
- Done when: `Page` fills `DisplayList.Background` first, or white when it is null and the output format or pixel format has no alpha; `Transparent` starts transparent and draws page content only, skipping `DisplayList.Background` and the commands inside background artifacts (where chapter 24 emits non-solid backgrounds); `Color` fills `BackgroundColor` (converted with `ColorF.ToRgba8` and premultiplied) first; after rendering, outputs without alpha are flattened onto the background colour (white by default) with c = c' + div255(bg × (255 − α)) per channel.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/BackgroundPolicyTests.cs (each mode with alpha and non-alpha formats checked at corner pixels, a background artifact skipped under `Transparent`, a 50% red pixel flattened onto white gives (255, 127, 127), `Color` with a semi-transparent colour).

#### T25.09.04 — Rgba32, Rgb24 and Gray8 conversion

- Status: done
- Estimate: S
- Depends on: T25.09.03, S14.12, S14.13
- Spec: FR-RAS-300, FR-RAS-301
- Files: src/PowerSharp.Rendering/Raster/Output/PostProcessing/PixelFormatConverter.cs
- Done when: `Rgba32` unpremultiplies with c = 0 when a = 0 and min(255, (c' × 255 + a ÷ 2) ÷ a) otherwise (chapter 14 §6.11.1, through the chapter 14 converter); `Rgb24` flattens first and drops alpha; `Gray8` flattens and computes L = (77 R + 150 G + 29 B + 128) >> 8; the result is a chapter 14 `RasterImage` in straight alpha with the effective DPI, produced in one pass over the rows with no per-pixel allocation.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/PixelFormatConverterTests.cs (unpremultiply results for every (c', a) pair with c' ≤ a, grey values of the primaries and mid-grey, `Rgb24` of a transparent page is white, DPI propagation).

#### T25.09.05 — Indexed8 and Indexed4 quantization

- Status: done
- Estimate: S
- Depends on: T25.09.04
- Spec: FR-RAS-302
- Files: src/PowerSharp.Rendering/Raster/Output/PostProcessing/IndexedConverter.cs
- Done when: `Indexed8` and `Indexed4` quantize the flattened image (or, for PNG and GIF with transparency, the image with alpha binarized at 128) with the chapter 14 Wu quantizer to at most 256 or 16 colours and dither it with `IndexedDither` (`FloydSteinberg`, `Bayer8x8` or `None`) through the chapter 14 kernels; transparent pixels map to a reserved transparent palette entry when the target format supports it; palette and indices are identical for identical input.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/IndexedConverterTests.cs (palette size limits, an image with at most 16 colours reproduced exactly, dithering changes only quantized pixels, a deterministic palette hash, a transparent entry only for alpha-capable formats).

#### T25.09.06 — Indexed1 black-and-white conversion

- Status: done
- Estimate: S
- Depends on: T25.09.04
- Spec: FR-RAS-303
- Files: src/PowerSharp.Rendering/Raster/Output/PostProcessing/BlackWhiteConverter.cs
- Done when: The luminance L of FR-RAS-301 (after flattening) converts to 1 bit by `BlackWhite`: `Threshold25`, `Threshold50` and `Threshold75` make pixels with L ≥ 64, 128 and 192 white; `Otsu` uses Otsu's threshold over the 256-bin histogram (ties to the lower threshold); `OrderedDither` uses the 8 × 8 Bayer matrix and `FloydSteinberg` error diffusion through the chapter 14 kernels; `Auto` builds the luminance histogram and uses `Threshold50` when fewer than 10% of the pixels have 32 ≤ L ≤ 223 and `FloydSteinberg` otherwise (spec §6.8), recording the chosen mode in a debug counter.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/BlackWhiteConverterTests.cs (threshold boundaries at L = 63 and 64, 127 and 128, 191 and 192; Otsu's threshold on a bimodal histogram; Bayer and Floyd–Steinberg goldens on a 64 × 64 gradient; `Auto` picks `Threshold50` for a page with 9.9% mid-tones and `FloydSteinberg` at 10%).

#### T25.09.07 — Vision simulation post-process

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T25.09.08
- Spec: FR-RAS-304, FR-RAS-305
- Files: src/PowerSharp.Rendering/Raster/Output/PostProcessing/VisionSimulator.cs, src/PowerSharp.Rendering/Raster/Output/RasterSimulation.cs, src/PowerSharp.Rendering/Raster/Output/PostProcessing/PostProcessor.cs
- Done when: `Simulation` becomes the first post-processing stage of the T25.09.08 pipeline, applied to the rendered surface before flattening and pixel-format conversion: `Luminance` replaces each pixel by its BT.709 luma on the encoded values, (54 R + 183 G + 19 B + 128) >> 8; `Protanopia`, `Deuteranopia`, `Tritanopia` and `Achromatopsia` call the chapter 14 colour-vision kernel at full severity; `PowerPointGrayscale` is not a post-process: `RasterSimulation.RequiresGrayscaleScene(options)` returns true so the chapter 24 entry points build the page in `OutputColorMode.Grayscale`, and the backend leaves such pages unchanged; alpha is preserved; the step is managed code on the surface whichever backend rendered it.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/VisionSimulatorTests.cs (`None` is the identity, luma of the primaries, delegation per kind on a known colour, alpha unchanged, simulation applied before `Gray8` conversion, `RequiresGrayscaleScene` true only for `PowerPointGrayscale`).

#### T25.09.08 — Raster pipeline, RenderedImage and document flow

- Status: done
- Estimate: M
- Depends on: T25.09.05, T25.09.06, S14.02
- Spec: FR-RAS-005, FR-RAS-305, FR-RAS-284
- Files: src/PowerSharp.Rendering/Raster/RasterPipeline.cs, src/PowerSharp.Rendering/Raster/IRasterEngine.cs, src/PowerSharp.Rendering/Raster/RenderedImage.cs, src/PowerSharp.Rendering/Raster/ManagedRasterBackend.cs, src/PowerSharp.Rendering/Raster/RasterBackendOptions.cs, src/PowerSharp.Rendering/Raster/Output/PostProcessing/PostProcessor.cs
- Done when: `RasterPipeline.Render(page, options, engine, ct)` resolves the size (T25.09.02), rents the target surface from the engine, applies the background policy, lets the `IRasterEngine` (`[EditorBrowsable(Advanced)]`; the managed engine wraps the command executor and the native core plugs in through S25.12) draw the validated list, then post-processes in managed code through an ordered stage list (flattening, pixel-format conversion and unpremultiplication; T25.09.07 inserts simulation first); it returns a `RenderedImage` (`Width`, `Height`, `Dpi` = 72 × k, `Pixels` as a chapter 14 `RasterImage` in straight alpha, `PresentationVersion`, `Backend`, `Dispose`) and returns the surface to the pool as soon as the converted image exists; `ManagedRasterBackend.Render(page, options, ct)` uses the managed engine; `BeginDocument`, `RenderPage` and `EndDocument` render each page with `RasterBackendOptions.PageOptions` and pass it to `RasterBackendOptions.PageSink` in order (`InvalidOperationException` outside a document or without a sink); the backend implements the chapter 14 `IDisplayListRasterizer` by rendering at the requested pixel size into a premultiplied `RasterImage` with a transparent background; `PresentationVersion` is 0 for a bare display list and set by the chapter 24 entry points through an advanced overload.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/RasterPipelineTests.cs (stage order with a recording engine; a fake engine standing in for the native core gets identical post-processing; three pages through the S03.08 `BackendRunner` reach the sink in order; `Render` without a document; `RenderPage` without a sink throws; `IDisplayListRasterizer.Rasterize` returns the requested size; the pool is balanced after success, failure and cancellation).

### S25.10 — Glyph run rendering

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.01, S12.01, S03.07
- Spec: FR-RAS-090..095
- Story: As a rendering developer, I want glyph runs filled from shared outlines with synthetic styles, strokes and a mask cache, so that text renders consistently in images, raster islands and both rasterizers.
- Acceptance criteria:
  1. Glyph outlines come through `IFontFaceRef` (served by the shared `PowerSharp.Text` outline cache), are placed by the run matrix and filled non-zero, unhinted and with linear coverage.
  2. Synthetic bold, synthetic oblique and vertical orientation match the S03.07 glyph geometry.
  3. Glyph strokes draw after the fill with the run's stroke style and paint, and runs with neither fill nor stroke draw nothing.
  4. Rendering with and without the glyph mask cache is byte-identical, and a warm cache makes re-rendering a text-heavy page faster.

#### T25.10.01 — Glyph outlines, run transforms and quantized placement

- Status: done
- Estimate: M
- Depends on: T25.01.08
- Spec: FR-RAS-090, FR-RAS-094
- Files: src/PowerSharp.Rendering/Raster/Text/GlyphRunRenderer.cs, src/PowerSharp.Rendering/Raster/Text/GlyphPlacement.cs, src/PowerSharp.Rendering/Raster/Clipping/GlyphClipBuilder.cs
- Done when: `DrawGlyphRun` takes each glyph's em-unit outline from `IFontFaceRef.GetOutline` (which `PowerSharp.Text` faces serve from the shared outline cache) and places it with the per-glyph matrix of `GlyphRunGeometry.GetGlyphTransforms` (em size, origin, offset, orientation and oblique skew) × the current transform; `GlyphPlacement` splits the glyph-to-device matrix into the device em size rounded to 1/64 pixel, the 2 × 2 part normalized by the em size and rounded to 1/4096, and the device origin split into a whole pixel plus a subpixel phase rounded to 1/4 pixel, and this quantization applies with or without the cache (FR-RAS-093); each glyph is rasterized as its own non-zero coverage mask with analytic coverage and no hinting, gamma or contrast adjustment, and composited with the fill paint at its whole-pixel position; glyph clips (T25.01.08) switch to the same quantized placement, so a gradient fill clipped to a run aligns with that run's glyph strokes.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Text/GlyphRunRendererTests.cs (a box-glyph run equals filling each outline placed at its quantized origin byte for byte; origins at 0.1-px steps snap to the 1/4-px grid; em size and matrix quantization boundaries; each glyph ID of a repeated run is fetched once per render from a counting face; an opaque fill under the glyph clip of a run covers exactly the pixels of the same run's glyph fill).

#### T25.10.02 — Vertical orientation and per-glyph offsets

- Status: done
- Estimate: S
- Depends on: T25.10.01
- Spec: FR-RAS-090
- Files: src/PowerSharp.Rendering/Raster/Text/GlyphRunRenderer.cs
- Done when: Vertical runs place each glyph at `GlyphRun.GetGlyphOrigin(i)` with vertical advances and offsets, rotate glyphs flagged `Rotated90` by 90° about their origin on the em-box centre line and keep `Upright` glyphs unrotated; per-glyph offsets apply before quantization; mixed-orientation runs render glyph by glyph in visual order.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Text/VerticalRunTests.cs (box-glyph positions and rotations of a mixed vertical run match the `GlyphRunGeometry` transforms within the 1/4-px quantization; an upright and a rotated glyph at the same origin differ by exactly the rotation).

#### T25.10.03 — Synthetic bold and oblique

- Status: done
- Estimate: S
- Depends on: T25.10.01, T25.02.01
- Spec: FR-RAS-091, FR-RAS-090
- Files: src/PowerSharp.Rendering/Raster/Text/SyntheticGlyphs.cs
- Done when: When the run's synthetic bold width w (em units) is not 0, each glyph mask is the non-zero fill of its outline together with its emboldened outline of width w from S03.07 `SyntheticStyle.EmboldenOutline` (round joins), drawn in the fill paint; synthetic oblique is part of the per-glyph matrix (skew about the baseline origin) before quantization; the bold width and the skew are part of the glyph mask cache key.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Text/SyntheticGlyphTests.cs (an emboldened box glyph grows by w ÷ 2 on each side in coverage; a 12° oblique skew shifts the top edge by tan(12°) × height; bold and oblique combined; cache keys differ between bold and regular glyphs).

#### T25.10.04 — Glyph strokes and runs without paint

- Status: done
- Estimate: S
- Depends on: T25.10.01, T25.02.01
- Spec: FR-RAS-092, FR-RAS-095
- Files: src/PowerSharp.Rendering/Raster/Text/GlyphRunRenderer.cs
- Done when: When the run has a stroke, the glyph outlines placed with the same quantized transforms as the fill are stroked with the run's stroke style and stroke paint through the S25.02 stroke rasterizer after the fill; a stroke-only run draws only the stroke; a run with neither fill nor stroke draws nothing and performs no outline lookup.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Text/GlyphStrokeTests.cs (the stroke composited over the fill in order, a stroke-only run, a run without paint touching no pixel and calling no outline lookup, stroke and fill aligned at the quantized origin).

#### T25.10.05 — Glyph coverage mask cache

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T25.10.03
- Spec: FR-RAS-093, NFR-RAS-011
- Files: src/PowerSharp.Rendering/Raster/Text/GlyphMaskCache.cs, src/PowerSharp.Rendering/Raster/RasterBackendOptions.cs
- Done when: Glyph coverage masks are cached by (face identity, glyph ID, device em size rounded to 1/64 pixel, normalized 2 × 2 transform rounded to 1/4096, subpixel phase rounded to 1/4 pixel, synthetic bold width) as 8-bit masks with their whole-pixel offsets in a byte-bounded LRU (default 16 MiB, `RasterBackendOptions.GlyphCacheBytes`) shared by the renders of one backend instance and safe for concurrent page renders (immutable entries published with `Interlocked.CompareExchange`); hits, misses and evictions are counted on `Meter("PowerSharp")` as glyph-cache instruments; rendering with and without the cache is byte-identical.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Text/GlyphMaskCacheTests.cs (key quantization boundaries; byte-identical surfaces for a 500-glyph page with the cache disabled and enabled; eviction under a 64 KiB budget; 8 threads rendering the same page concurrently produce identical surfaces; hit and miss counters through a `MeterListener`).

### S25.11 — WebAssembly and platform behaviour

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.08
- Spec: FR-RAS-350..351, NFR-RAS-010, TR-RAS-013
- Story: As a web developer, I want the managed rasterizer to run in the browser single-threaded with SIMD where available, so that slides render client-side with the same pixels as on the server.
- Acceptance criteria:
  1. The backend creates no threads within a page on any RID, and page-level parallelism runs sequentially on browser-wasm.
  2. On browser-wasm, `Vector128` (PackedSimd) and scalar kernels give the same output as x64.
  3. A headless-browser test renders slides on browser-wasm and matches the x64 output byte for byte.
  4. The browser-wasm render time of the typical slide is tracked as a trend.

#### T25.11.01 — No threads within a page and sequential page scheduling

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-RAS-350, FR-PLT-012, FR-PLT-014
- Files: src/PowerSharp.Rendering/Raster/Output/PageScheduler.cs, tests/PowerSharp.Rendering.Tests/Raster/Platform/ThreadingTests.cs
- Done when: Rendering a page runs entirely on the calling thread, with no `Task.Run`, `Parallel`, thread-pool work item or timer anywhere in `PowerSharp.Rendering.Raster`; page-ahead rendering in `SaveAsTiff` and `SaveAsImages` goes through `PageScheduler`, which consults the shared `ParallelismPolicy` of FR-PLT-014 and runs pages sequentially on the calling thread on browser-wasm and wasi-wasm, with `MaxDegreeOfParallelism = 1` and when `PowerSharp.Threading.ForceSequential` is set, while results are always delivered in page order.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Platform/ThreadingTests.cs (the managed thread ID is unchanged and `ThreadPool.CompletedWorkItemCount` does not move during a render; with `ForceSequential` a 6-page `PageScheduler` run stays on one thread and in order; an IL scan of the Raster namespace finds no threading member references outside `PageScheduler`).

#### T25.11.02 — Portable SIMD kernels for browser-wasm

- Status: done
- Estimate: M
- Depends on: T25.11.01, S25.01, S25.03, S25.04, S25.05
- Spec: FR-RAS-351, RR-RAS-012
- Files: src/PowerSharp.Rendering/Raster/Compositing/RasterSimd.cs, src/PowerSharp.Rendering/Raster/Compositing/SpanKernels.Vector128.cs, tests/PowerSharp.Rendering.Tests/Raster/Platform/PortableKernelTests.cs
- Done when: Every raster kernel uses only cross-platform `Vector128<T>` operations, with no `System.Runtime.Intrinsics.X86` or `System.Runtime.Intrinsics.Arm` type outside `IsSupported`-guarded wide paths, so browser-wasm builds with `WasmEnableSIMD` map them to PackedSimd and builds without SIMD run the scalar kernels; `RasterSimd.Describe()` reports the selected width for diagnostics and telemetry; scalar and `Vector128` kernels give byte-identical surfaces.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Platform/PortableKernelTests.cs (an IL scan of the kernel types for platform-specific intrinsics outside guarded paths; scalar and `Vector128` byte equality on seeded compositing, gradient, sampling and blur workloads; `Describe()` under each forced width).

#### T25.11.03 — browser-wasm render test in a headless browser

- Status: todo
- Priority: P1
- Estimate: M
- Depends on: T25.11.02, T03.11.01, T25.13.02
- Spec: TR-RAS-013, FR-RAS-351
- Files: tests/PowerSharp.Rendering.Wasm.Tests/PowerSharp.Rendering.Wasm.Tests.csproj, tests/PowerSharp.Rendering.Wasm.Tests/Program.cs, tools/WasmHeadlessRunner/WasmHeadlessRunner.cs, .github/workflows/weekly.yml
- Done when: A browser-wasm test app, built single-threaded once with `WasmEnableSIMD` and once without, renders the S03.11 typical slide display list and every S03.12 conformance scene at 96 DPI with the managed backend and prints the SHA-256 of each surface; `WasmHeadlessRunner` (a C# file-based app) serves the published app on localhost, runs it in headless Chromium, collects the hashes from the console and compares them with the committed linux-x64 hashes of S25.13, failing on any difference; the weekly workflow runs both builds.
- Tests: The runner's comparison in the weekly workflow; a deliberately changed expected hash makes it fail, recorded in the PR.

#### T25.11.04 — browser-wasm render trend

- Status: todo
- Milestone: M6
- Priority: P2
- Estimate: S
- Depends on: T25.11.03, T25.16.01
- Spec: NFR-RAS-010
- Files: tests/PowerSharp.Rendering.Wasm.Tests/Program.cs, tools/WasmHeadlessRunner/WasmHeadlessRunner.cs
- Done when: The browser-wasm app times 20 renders of the typical slide at 1920 × 1080 after 3 warm-up renders in headless Chromium and reports the median; the runner appends it to the performance trend store as `raster.wasm.typical1080p` and flags medians above 400 ms in the job summary without failing the job (the budget is a SHOULD tracked as a trend).
- Tests: The weekly job output shows the median and the trend entry; a run with an injected 500 ms delay shows the flag.

### S25.12 — Backend selection and native fallback

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.08
- Spec: FR-RAS-353..354
- Story: As an application developer, I want to choose the managed or native rasterizer through `RasterOptions.Backend` without any discovery mechanism, so that I get the native core where it is enabled and the managed backend everywhere else with the same pixels.
- Acceptance criteria:
  1. `Auto` uses the native core only when its factory is supplied, loaded and enabled for the RID by the chapter 26 gate, and the managed backend otherwise.
  2. `Native` falls back to managed with `PS2601` when the core is unavailable, and `Managed` never touches native code.
  3. The native factory reaches the selector only through explicit options, never through reflection, module initializers or static registries.
  4. The parity harness can render one display list with both backends, and repeated renders with the same backend are byte-identical.

#### T25.12.01 — Backend factory contract and registry

- Status: done
- Estimate: S
- Depends on: T25.09.08
- Spec: FR-RAS-353, FR-ARC-080
- Files: src/PowerSharp.Rendering/Raster/Backends/IRasterBackendFactory.cs, src/PowerSharp.Rendering/Raster/Backends/RasterBackendRegistry.cs, src/PowerSharp.Rendering/Raster/RasterBackendOptions.cs, src/PowerSharp.Rendering/Raster/Output/RasterOptions.cs, docs/spec/25-raster-backend.md, src/PowerSharp.Rendering/PublicAPI.Unshipped.txt
- Done when: `IRasterBackendFactory` (`[EditorBrowsable(Advanced)]`) exposes `Kind`, `IsAvailable`, `IsEnabledForCurrentPlatform` (the chapter 26 gate decision), `UnavailableReason` (the diagnostics of the load attempt) and `CreateEngine(RasterBackendOptions)` returning an `IRasterEngine` (T25.09.08) that also renders islands; `RasterBackendRegistry` is an immutable value (`ManagedOnly`, `WithNative(factory)`) carried by `RasterBackendOptions.Backends` and reachable from `RasterOptions` through a `[JsonIgnore]` `BackendOptions` property; the `PowerSharp.Rendering.Native` package (E26) supplies the factory and callers pass it explicitly, with no static state, reflection or module initializer; where callers supply the factory is added to spec §13 as an open question for API review.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Backends/BackendFactoryContractTests.cs (a fake factory flows from `RasterOptions.BackendOptions` to the selector; `BackendOptions` is absent from the JSON form; an architecture test confirms that no type in `PowerSharp.Rendering` references `PowerSharp.Rendering.Native`).

#### T25.12.02 — Backend selection for Auto, Managed and Native

- Status: done
- Estimate: S
- Depends on: T25.12.01
- Spec: FR-RAS-353
- Files: src/PowerSharp.Rendering/Raster/Backends/RasterBackendSelector.cs
- Done when: `RasterBackendSelector.Select(options, diagnostics)` returns the managed engine for `Managed` without touching the factory; for `Auto` the native engine only when a factory is supplied and both `IsAvailable` and `IsEnabledForCurrentPlatform` are true, and otherwise the managed engine with no diagnostic; for `Native` the native engine whenever it is available (gate ignored, matching the chapter 26 `Prefer` mode) and otherwise the managed engine with `PS2601` carrying the factory's reason or "no native factory supplied"; island renderers follow the same rule; the result reports the chosen `RasterBackendKind`; the chapter 24 entry points, `SaveAsTiff` and `SaveAsImages` select through it.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Backends/RasterBackendSelectorTests.cs (the truth table over kind × factory supplied × available × gate enabled with the expected engine and diagnostic; `Managed` never calls the fake factory, checked by a call counter).

#### T25.12.03 — Selection diagnostics and telemetry

- Status: done
- Estimate: S
- Depends on: T25.12.02, S01.08
- Spec: FR-RAS-353, FR-ARC-085
- Files: src/PowerSharp.Rendering/Raster/Backends/RasterBackendTelemetry.cs, src/PowerSharp.Rendering/Raster/RenderedImage.cs
- Done when: Every render-page span of `ActivitySource("PowerSharp")` carries the tags `powersharp.render.backend` (`managed` or `native`) and `powersharp.render.simd_width`; the counter `powersharp.render.native_fallbacks` (tags: requested kind, reason) on `Meter("PowerSharp")` counts every fallback from `Native` and every `Auto` render that found an enabled but failing factory; `RenderedImage.Backend` reports the backend that produced the pixels.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Backends/RasterBackendTelemetryTests.cs with an `ActivityListener` and a `MeterListener` (tags on a managed render, the fallback counter for `Native` without a factory, the `RenderedImage.Backend` value).

#### T25.12.04 — Parity hook and same-backend byte identity

- Status: done
- Estimate: S
- Depends on: T25.12.02
- Spec: FR-RAS-354, RR-RAS-013
- Files: src/PowerSharp.Rendering/Raster/Backends/RasterParityRenderer.cs
- Done when: `RasterParityRenderer.RenderBoth(page, options, nativeFactory, ct)` (`[EditorBrowsable(Advanced)]`, consumed by the S36.07 parity harness) renders one display list with the managed engine and with the supplied native factory and returns both premultiplied surfaces before post-processing and both post-processed images, or only the managed result with the fallback reason when the native engine is unavailable; its `VerifyRepeatable` option renders twice per engine and fails when the two surfaces or encoded files of the same engine differ in any byte.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Backends/RasterParityRendererTests.cs (a fake native factory wrapping a second managed engine yields identical surfaces; an unavailable native engine returns the managed result and the reason; `VerifyRepeatable` passes over 10 renders of a mixed-content display list and detects an engine that perturbs one byte).

### S25.13 — Conformance with 03 §6

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S03.12, S25.05
- Spec: RR-RAS-012..014, TR-RAS-009, TR-RAS-015
- Story: As the maintainer of the raster contract, I want golden images of every conformance scene produced by the managed backend and checked exactly on every RID, so that the managed backend defines the reference output that the native core and the other backends are measured against.
- Acceptance criteria:
  1. Every S03.12 scene has committed golden PNG files at its manifest DPIs, generated by the managed backend through an explicit tool command.
  2. The managed backend reproduces every golden exactly on every Tier 1 RID and SIMD width.
  3. A CI job hashes rendered surfaces on every Tier 1 RID and fails on any difference between RIDs.

#### T25.13.01 — Golden image generator

- Status: done
- Estimate: M
- Depends on: T25.02.02, T25.02.03, T25.02.04, S25.03, S25.04, T25.10.02, T25.10.03, T25.10.04, T25.07.03
- Spec: RR-RAS-014, TR-RAS-009, TR-DLS-002
- Files: tools/RegenerateRasterGoldens/RegenerateRasterGoldens.cs, tests/scenes/golden/README.md, tests/scenes/golden/hashes.json
- Done when: The C# file-based tool renders every scene listed in `tests/scenes/scenes.json` at each of its manifest DPIs (72, 96, 300) with the managed backend (`RasterBackground.Page`, `Rgba32`), writes `tests/scenes/golden/<dpi>/<scene>.png` with fixed PNG settings and records each surface's SHA-256 in `tests/scenes/golden/hashes.json`; it runs only when invoked explicitly, never from tests, and the README states when regeneration is legitimate (a reviewed change to spec §6, spec 03 §6 or the scene itself) and how to review the image diff.
- Tests: Running the tool twice produces byte-identical files; the conformance test of T25.13.02 consumes them.

#### T25.13.02 — Exact conformance test

- Status: done
- Estimate: S
- Depends on: T25.13.01
- Spec: TR-RAS-009, RR-RAS-014
- Files: tests/PowerSharp.Rendering.Tests/Raster/Conformance/ConformanceSceneTests.cs, tests/PowerSharp.Rendering.Tests/Raster/Conformance/ImageDiff.cs
- Done when: A data-driven test renders each manifest scene at each of its DPIs and compares the surface byte for byte with its golden decoded by the chapter 14 PNG decoder; on a mismatch it writes the actual image, the expected image and a difference image (changed pixels highlighted, with the maximum channel delta and the changed-pixel count) to the test results directory; a scene listed without a golden fails with a message naming the regeneration command.
- Tests: The test itself; a deliberately perturbed golden in a fixture directory produces the three images and a failure.

#### T25.13.03 — Determinism suite

- Status: done
- Estimate: S
- Depends on: T25.13.02
- Spec: RR-RAS-012
- Files: tests/PowerSharp.Rendering.Tests/Raster/Conformance/DeterminismTests.cs
- Done when: Every scene renders byte-identically across 5 repeated renders, with a fresh and with a reused backend instance, with cold and warm glyph, gradient and stroke caches, from 4 threads rendering different pages concurrently, and with every SIMD width the machine supports forced through `ForcedSimdWidth`; a difference reports the first differing pixel and the kernels involved.
- Tests: The test itself on every Tier 1 CI leg.

#### T25.13.04 — Cross-RID determinism job

- Status: review (first run of the comparison of raster hashes in the job determinism of ci.yml)
- Estimate: S
- Depends on: T25.13.03, T02.03.02, T02.03.03
- Spec: TR-RAS-015, RR-RAS-012
- Files: .github/workflows/ci.yml, tools/RasterHashCompare/RasterHashCompare.cs, tests/PowerSharp.Rendering.Tests/Raster/Conformance/HashCompareTests.cs
- Done when: Each Tier 1 leg (win-x64, linux-x64, linux-arm64, osx-arm64) writes a JSON file with the SHA-256 surface hash of every scene × DPI and of the typical slide, uploads it as an artifact, and a gather job compares all files with `RasterHashCompare`, failing with the scene, DPI and RIDs of every mismatch; the gather job is part of the required `ci` aggregate check.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Conformance/HashCompareTests.cs runs the comparison logic on fixture files with one differing entry and asserts the reported scene, DPI and RIDs; the CI job runs on every pull request.

### S25.14 — Analytic reference tests

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.05, S36.01
- Spec: TR-RAS-001..008, TR-RAS-011
- Story: As a rasterizer maintainer, I want every algorithm checked against an independent double-precision reference, so that coverage, paints, blending, effects, sampling, islands and outputs are proven correct rather than merely stable.
- Acceptance criteria:
  1. Coverage of random polygons is within one 8-bit step of the exact areas, and fill rules, clips, hairlines, thin strokes, dashes and joins have goldens with analytic checks.
  2. Every paint type and extend mode, all 16 blend modes with isolated and non-isolated groups, and both soft-mask kinds are within one 8-bit step of double-precision references.
  3. Each effect reaches SSIM ≥ 0.995 against its reference, and the composition order matches its golden.
  4. Sampling, island and output-format tests pass, and scalar, `Vector128`, `Vector256` and `Vector512` kernels produce byte-identical surfaces.

#### T25.14.01 — Double-precision coverage reference

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: TR-RAS-001, RR-RAS-002
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/ExactCoverage.cs, tests/PowerSharp.Rendering.Tests/Raster/Reference/CoverageReferenceTests.cs
- Done when: `ExactCoverage` clips a polygon against each pixel square with Sutherland–Hodgman in double precision and returns the covered area; 10,000 seeded random simple polygons (3 to 64 vertices, convex and concave, sizes from 0.1 to 500 px at random subpixel positions) rendered antialiased under `NonZero` and `EvenOdd` differ from round(area × 255) by at most one 8-bit step at every pixel; self-overlapping polygons are reported separately against the clamped-sum expectation of spec §6.3.
- Tests: The test itself, with the fixed seeds listed in the file and failure reports naming the seed, the pixel and both values.

#### T25.14.02 — Fill-rule, clip and stroke goldens with analytic checks

- Status: done
- Estimate: M
- Depends on: T25.14.01, T25.02.02, T25.02.03, T25.02.04
- Spec: TR-RAS-002, RR-RAS-005, RR-RAS-006, RR-RAS-011
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/GeometryGoldenTests.cs, tests/fixtures/raster/geometry/README.md
- Done when: Goldens under `tests/fixtures/raster/geometry/` cover fill rules (stars, nested rings), antialiased and non-antialiased clips, nested clips, hairlines under rotation and scale, thin strokes, dash offsets, caps on dashes, and every join × cap combination at miter limits around the switch angle; each golden test also checks an analytic property: integrated coverage equals the exact area within 0.5%, hairlines integrate to one pixel per unit length within 1%, dash on and off lengths are within 0.5 px, and miter tips exist below the limit and not above it.
- Tests: The test itself; goldens are rewritten only when `POWERSHARP_UPDATE_SNAPSHOTS=1` is set.

#### T25.14.03 — Gradient and paint references

- Status: done
- Estimate: S
- Depends on: T36.01.01, S25.03
- Spec: TR-RAS-003, RR-RAS-008
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/PaintReferenceTests.cs
- Done when: Every paint type (solid, linear, radial, rectangle, shape, pattern and image) in every extend and tile mode is rendered at 256 × 256 and compared at every pixel centre with a double-precision evaluation through the S03.04 reference evaluator (shape gradients with a brute-force exact distance), within one 8-bit step; the shared analytic paint fixtures under `tests/fixtures/paints/` are rendered and checked at their sample points within their tolerances.
- Tests: The test itself, with per-paint failure reports (worst pixel, expected and actual values).

#### T25.14.04 — Blend-mode and soft-mask references

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: TR-RAS-004, RR-RAS-009, RR-RAS-003
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/W3cCompositingReference.cs, tests/PowerSharp.Rendering.Tests/Raster/Reference/BlendReferenceTests.cs
- Done when: A float64 implementation of W3C Compositing Level 1 (separable and non-separable modes, the general formula, isolated and non-isolated groups, alpha and luminosity masks) renders the same layered scenes as the backend, and all 16 modes over a gradient backdrop with source alphas 0.25, 0.5 and 1, isolated and non-isolated, plus both mask kinds, agree with the backend within one 8-bit step at every pixel.
- Tests: The test itself, with per-mode failure reports.

#### T25.14.05 — Effect references with SSIM

- Status: todo
- Estimate: M
- Depends on: T36.01.01, S36.04
- Spec: TR-RAS-005, RR-RAS-010
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/EffectReference.cs, tests/PowerSharp.Rendering.Tests/Raster/Reference/EffectReferenceTests.cs
- Done when: Double-precision reference implementations of Gaussian blur (exact kernel), soft edge, glow, outer shadow, inner shadow, reflection and fill overlay following spec §6.7 produce images that the backend matches at SSIM ≥ 0.995 per effect, measured with the SSIM implementation of the S36.04 visual harness over luminance and alpha; the composition order of a five-effect stack matches a committed golden exactly.
- Tests: The test itself, plus SSIM sanity cases (identical images give 1.0, a one-pixel shift gives less than 1).

#### T25.14.06 — Image sampling and island tests

- Status: done
- Estimate: M
- Depends on: T36.01.01, S25.04, S25.06
- Spec: TR-RAS-006, TR-RAS-007
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/SamplingReferenceTests.cs, tests/PowerSharp.Rendering.Tests/Raster/Reference/IslandReferenceTests.cs
- Done when: Exact expected sample values, computed by independent integer implementations of the formulas of T25.04.02 to T25.04.04, are asserted for each interpolation mode on 4 × 4 test images at 0.25×, 1× and 4× with subpixel offsets, together with the edge coverage of rotated images and source-rectangle clamping (no bleeding from neighbouring texels); island tests cover backdrop inclusion (equal to the cropped full-page render), DPI reduction with `PS0510`, and four islands tiling a gradient without seams.
- Tests: The tests themselves.

#### T25.14.07 — Output format and TIFF structure tests

- Status: done
- Estimate: M
- Depends on: T36.01.01, S25.07
- Spec: TR-RAS-008, SR-RAS-001..007
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/OutputFormatMatrixTests.cs, tests/PowerSharp.Rendering.Tests/Raster/Reference/TiffTagDump.cs, tests/fixtures/raster/tiff/README.md
- Done when: Every `RasterFormat` × `RasterPixelFormat` combination except WebP (with the conversions of T25.07.02) is encoded from a fixed test page, decoded with the chapter 14 decoders and compared with the expected pixels (exactly for lossless formats, PSNR ≥ 40 dB for JPEG at quality 90); the metadata of spec §5 is checked per format; Floyd–Steinberg and Bayer dithering and every `BlackWhiteConversion` mode have goldens; multi-page TIFF files are dumped tag by tag with `TiffTagDump` and compared with committed `.tagdump.txt` files under `tests/fixtures/raster/tiff/`.
- Tests: The tests themselves; goldens and tag dumps are rewritten only when `POWERSHARP_UPDATE_SNAPSHOTS=1` is set.

#### T25.14.08 — SIMD equivalence tests

- Status: todo
- Estimate: S
- Depends on: T25.13.02
- Spec: TR-RAS-011, RR-RAS-012
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/SimdEquivalenceTests.cs
- Done when: Every conformance scene and the typical slide are rendered with `ForcedSimdWidth` 0 (scalar), 128, 256 and 512 in one test process, widths the CPU does not support being reported as skipped with the reason, and all surfaces are byte-identical; until the wide kernels of S25.17 exist, widths 256 and 512 exercise their fallback to the narrower kernels; the Tier 1 x64 leg with AVX-512 hardware runs the 512 case.
- Tests: The test itself on every Tier 1 CI leg.

### S25.15 — Visual regression and fuzzing

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S36.04, S36.06, S25.05
- Spec: TR-RAS-010, TR-RAS-012, FR-RAS-381
- Story: As a maintainer, I want the managed backend in the visual regression harness and under a display-list fuzzer, so that rendering regressions and crashes are caught before users see them.
- Acceptance criteria:
  1. The chapter 24 visual corpus renders through this backend in the S36.04 harness every night.
  2. The fuzzer generates valid and invalid display lists and finds no crash, hang or allocation over the limits within its time box.
  3. Every fuzzer finding is minimized, fixed and kept as a regression input with a unit test.

#### T25.15.01 — Managed backend in the visual regression harness

- Status: todo
- Estimate: M
- Depends on: S24.01, T25.02.02, T25.02.03, T25.02.04, S25.03, S25.04, T25.09.08, T25.10.02, T25.10.03, T25.10.04
- Spec: TR-RAS-010
- Files: tests/PowerSharp.Rendering.Tests/Visual/ManagedRasterVisualRenderer.cs, tests/PowerSharp.Rendering.Tests/Visual/RasterVisualSuite.cs
- Done when: An adapter implementing the S36.04 harness renderer contract builds each page of each chapter 24 visual-corpus deck through `RenderSession` and rasterizes it with `ManagedRasterBackend` at the harness DPI (`Rgba32`, page background); the harness compares the images with the PowerPoint reference renders using the per-fixture thresholds it owns, and the nightly visual job publishes the report with per-page SSIM and difference images.
- Tests: The nightly visual job; a locally injected colour change in one fixture fails it with that fixture named.

#### T25.15.02 — Random display-list generator

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: TR-RAS-012
- Files: fuzz/PowerSharp.Fuzz.Raster/RandomDisplayListGenerator.cs, tests/PowerSharp.Rendering.Tests/Raster/Fuzz/RandomDisplayListGeneratorTests.cs
- Done when: A seeded generator builds display lists through `DisplayListBuilder` covering every command, paint kind, stroke option, blend mode, mask kind, effect, image interpolation, glyph run on the box-glyph face and nesting up to the limits, with extreme values (coordinates near ±2^23 device pixels and below 1/256 pixel, zero-area paths, radii at the clamp limit, 1 × 1 and 32,768-pixel-wide outputs); it also emits invalid inputs as raw command spans and resource tables (unbalanced scopes, dangling IDs, sub-list cycles) for the validator; the same seed always yields the same list.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Fuzz/RandomDisplayListGeneratorTests.cs (determinism per seed, every opcode and paint kind produced within 1,000 seeds, every generated valid list accepted by the builder).

#### T25.15.03 — Raster fuzz target

- Status: done
- Estimate: S
- Depends on: T25.15.02, T25.15.05, T25.02.02, T25.02.03, T25.02.04, S25.03, S25.04, T25.10.02, T25.10.03, T25.10.04
- Spec: TR-RAS-012, FR-RAS-381, FR-RAS-382
- Files: fuzz/PowerSharp.Fuzz/PowerSharp.Fuzz.csproj (compiles the folder in), fuzz/PowerSharp.Fuzz.Raster/RasterFuzzTarget.cs, fuzz/PowerSharp.Fuzz.Raster/seeds/README.md, tests/PowerSharp.Rendering.Tests/Raster/Fuzz/RasterFuzzSmokeTests.cs
- Done when: The S36.06 harness drives a target that maps the fuzzer bytes to a generator seed and mutation choices, renders the resulting list at a size taken from the input under `ResourceLimits.Untrusted`, and fails on any exception other than `ArgumentException` from validation of invalid inputs and `ResourceLimitExceededException` under the `Fail` action, on a render longer than 10 s and on pooled memory above the budget; the seed corpus contains every S03.12 scene; the nightly fuzz job runs the target time-boxed.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Fuzz/RasterFuzzSmokeTests.cs runs 1,000 iterations in the unit-test run; the nightly job publishes its corpus and findings.

#### T25.15.04 — Fuzz triage and regression inputs

- Status: done
- Estimate: S
- Depends on: T25.15.03
- Spec: TR-RAS-012
- Files: docs/testing/raster-fuzzing.md, fuzz/PowerSharp.Fuzz.Raster/seeds/regressions/README.md, tests/PowerSharp.Rendering.Tests/Raster/Fuzz/FuzzRegressionTests.cs
- Done when: The triage guide explains how to reproduce a finding from its input, minimize it with the harness, file it with the failing command and limits, and add the minimized input under `seeds/regressions/` together with a unit test; `FuzzRegressionTests` renders every regression input in CI with the same assertions as the fuzz target.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Fuzz/FuzzRegressionTests.cs (every regression input passes; an empty directory passes).

#### T25.15.05 — Memory of dashed strokes on long paths

- Status: done
- Priority: P1
- Estimate: M
- Depends on: T25.15.02
- Spec: FR-RAS-381
- Files: src/PowerSharp.Graphics/Paths/Dasher.cs, src/PowerSharp.Rendering/Raster
- Done when: Dashes that are outside the clip, with the reach of the stroke, are left out before they are outlined, so that a dashed stroke on a path much longer than the picture (generated list 63, input `06 3F`, picture of 1 x 1 pixel) stays under the memory budget of the raster fuzz target and draws the same pixels as before; the phase of the visible dashes does not change.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/DashedStrokeMemoryTests.cs draws the list of the finding under the budget and compares clipped with unclipped dashes on shorter paths.

### S25.16 — Raster performance budgets

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S25.05, S25.07
- Spec: NFR-RAS-001..008, NFR-RAS-011..012, TR-RAS-014
- Story: As a server developer, I want the managed rasterizer to meet its time and memory budgets, measured every night, so that rendering decks at scale is predictable.
- Acceptance criteria:
  1. Benchmarks cover NFR-RAS-001..008 and NFR-RAS-011 and run in the nightly performance suite with trend storage.
  2. A typical slide renders at 1920 × 1080 in under 25 ms on x64 and under 40 ms on arm64 (NFR-RAS-001).
  3. Peak memory and managed allocations per page stay within NFR-RAS-006.
  4. The raster code builds with zero NativeAOT and trimming warnings.

#### T25.16.01 — Raster benchmark scenes

- Status: todo
- Estimate: M
- Depends on: T03.11.01, S25.06, T25.10.02, T25.10.03, T25.10.04
- Spec: TR-RAS-014, NFR-RAS-001, NFR-RAS-002, NFR-RAS-003, NFR-RAS-004, NFR-RAS-008
- Files: benchmarks/PowerSharp.Benchmarks/Raster/RasterBenchmarkScenes.cs, benchmarks/PowerSharp.Benchmarks/Raster/RenderBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Raster/IslandBenchmarks.cs
- Done when: Benchmarks written against the shared benchmark harness of chapter 35 render, single-threaded after warm-up, the S03.11 `TypicalSlideScene` at 1920 × 1080 and 3840 × 2160, an effects-heavy slide of 10 shapes with 10-pt blurred outer shadows and glow at 1920 × 1080, a vision render with a 1,568-pixel long edge, and a 2 × 2 inch raster island at 300 DPI; each reports the median time and allocated bytes against its declared budget (25 ms on x64 and 40 ms on arm64, 90 ms, 60 ms, 30 ms and 30 ms) and is registered in the nightly performance suite.
- Tests: A one-iteration dry run of every benchmark in CI; the nightly suite stores the results in the trend store.

#### T25.16.02 — Render-plus-encode benchmarks

- Status: todo
- Priority: P1
- Estimate: S
- Depends on: T25.16.01
- Spec: NFR-RAS-005
- Files: benchmarks/PowerSharp.Benchmarks/Raster/RenderEncodeBenchmarks.cs
- Done when: Benchmarks measure render plus encode of the typical slide at 1920 × 1080 for PNG with `Optimal` compression (budget 110 ms) and JPEG at quality 90 (budget 45 ms), plus PNG with `Fastest` to inform open question 6, and report the encoding share separately.
- Tests: A dry run in CI; nightly trend entries.

#### T25.16.03 — Span-loop profiling and optimization

- Status: todo
- Estimate: L
- Depends on: T25.16.01, T25.13.02, T25.14.08
- Spec: NFR-RAS-001, NFR-RAS-002, NFR-RAS-003
- Files: src/PowerSharp.Rendering/Raster/Coverage/CellAccumulator.cs, src/PowerSharp.Rendering/Raster/Coverage/RowSweeper.cs, src/PowerSharp.Rendering/Raster/Compositing/SpanCompositor.cs, src/PowerSharp.Rendering/Raster/Effects/GaussianBlur.cs, docs/performance/raster-profile.md
- Done when: CPU profiles (dotnet-trace) of the T25.16.01 benchmarks on the x64 and arm64 reference runners are summarized in `docs/performance/raster-profile.md` with the top hot paths; optimizations such as bucketed cell sorting, span merging, `Vector128` blur passes and row-wise shader evaluation bring the typical slide under 25 ms on x64 and 40 ms on arm64 and the 4K and effects-heavy slides within 90 ms and 60 ms, while every conformance golden and the SIMD equivalence suite stay byte-identical.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Conformance/ConformanceSceneTests.cs and tests/PowerSharp.Rendering.Tests/Raster/Reference/SimdEquivalenceTests.cs stay green; benchmark results before and after are attached to the pull request.

#### T25.16.04 — Memory and allocation measurements

- Status: todo
- Priority: P1
- Estimate: M
- Depends on: T25.16.01
- Spec: NFR-RAS-006
- Files: tests/PowerSharp.Rendering.Tests/Raster/Performance/RasterMemoryTests.cs, benchmarks/PowerSharp.Benchmarks/Raster/RasterMemoryBenchmarks.cs
- Done when: A test renders the typical slide at 1920 × 1080 after warm-up and asserts that the peak pooled bytes (the budget high-water mark) stay at or below 3 × the surface size + 16 MiB and that managed allocations (`GC.GetAllocatedBytesForCurrentThread`) stay below 256 KB per page excluding pooled buffers; the benchmark lists the allocation sites when the threshold is exceeded.
- Tests: The test itself on the Tier 1 legs; the benchmark in the nightly suite.

#### T25.16.05 — 100-slide throughput benchmark

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T25.07.07, S07.01, S09.01, S11.01, S14.01
- Spec: NFR-RAS-007
- Files: benchmarks/PowerSharp.Benchmarks/Raster/BenchmarkDeck.cs, benchmarks/PowerSharp.Benchmarks/Raster/DeckThroughputBenchmarks.cs
- Done when: `BenchmarkDeck.Create(100, seed)` builds a 100-slide deck through the public model API, each slide with the typical mix of NFR-DLS-001 (40 shapes, 2 images, 500 glyphs); the benchmark renders it to 1920 × 1080 PNG files in memory streams with `SaveAsImages` and `MaxDegreeOfParallelism = 4` and reports the wall time against the 3 s budget and the pages per second, with scene-building and rasterization times taken from the activity spans.
- Tests: A dry run with 5 slides in CI; nightly trend entries.

#### T25.16.06 — Raster trim and NativeAOT analysis

- Status: done
- Estimate: S
- Depends on: S02.01
- Spec: NFR-RAS-012, NFR-ARC-001
- Files: tests/PowerSharp.Rendering.Tests/Raster/Platform/TrimSafetyTests.cs
- Done when: `PowerSharp.Rendering` builds with `IsAotCompatible` and `IsTrimmable` and zero IL2xxx and IL3xxx warnings attributable to the `PowerSharp.Rendering.Raster` namespace; a trim-safety test reads the compiled assembly with `System.Reflection.Metadata` and asserts that the namespace references no `Type.GetType`, `Activator.CreateInstance`, `MakeGenericType`, `MakeGenericMethod`, `Expression.Compile`, `System.Reflection.Emit` or C# runtime-binder member; the published path is covered by the render step of the AOT smoke app owned by E02.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Platform/TrimSafetyTests.cs; the library build on every Tier 1 leg.

#### T25.16.07 — Warm glyph-cache re-render benchmark

- Status: todo
- Priority: P2
- Estimate: S
- Depends on: T25.16.01, T25.10.05
- Spec: NFR-RAS-011, TR-RAS-014
- Files: benchmarks/PowerSharp.Benchmarks/Raster/GlyphCacheBenchmarks.cs
- Done when: A benchmark renders a text-heavy page (3,000 glyphs in four faces at 9 to 28 pt) at 1920 × 1080, first with an empty glyph mask cache and then again with the warm cache of the same backend instance, and reports both medians and the speed-up against the NFR-RAS-011 floor of 30%, together with the cache hit rate from the glyph-cache counters; the benchmark is registered in the nightly performance suite.
- Tests: A one-iteration dry run in CI; nightly trend entries with the speed-up checked against 30%.

### S25.17 — SIMD and tiling optimization pass

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: T25.13.02
- Spec: NFR-RAS-009, FR-RAS-240
- Story: As a server developer, I want wide-vector kernels and cache-friendly tiled effects, so that rendering throughput improves on modern CPUs without changing a single output byte.
- Acceptance criteria:
  1. `Vector256` span compositing and gradient fills are at least 2.5× faster than the scalar path.
  2. Effects processed in 256 × 256 tiles with borders give byte-identical output to untiled processing.
  3. Every kernel width passes the SIMD equivalence and conformance suites.

#### T25.17.01 — Vector256 and Vector512 compositing kernels

- Status: todo
- Estimate: M
- Depends on: none
- Spec: NFR-RAS-009, RR-RAS-012
- Files: src/PowerSharp.Rendering/Raster/Compositing/SpanKernels.Vector256.cs, src/PowerSharp.Rendering/Raster/Compositing/SpanKernels.Vector512.cs, src/PowerSharp.Rendering/Raster/Compositing/RasterSimd.cs
- Done when: Source-over, coverage-multiply, mask-multiply and solid-fill kernels exist for `Vector256` and `Vector512` with the same integer arithmetic as the scalar path (div255 on 16-bit lanes), are selected when `Vector256.IsHardwareAccelerated` or `Vector512.IsHardwareAccelerated` is true and no lower width is forced, and process span tails with the narrower kernels; outputs are byte-identical to the scalar kernels.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Reference/SimdEquivalenceTests.cs gains kernel-level cases (random spans of lengths 0 to 1,000 at every alignment), and its scene-level cases pass at widths 256 and 512.

#### T25.17.02 — Vector256 gradient and sampling kernels

- Status: todo
- Estimate: M
- Depends on: T25.17.01
- Spec: NFR-RAS-009, RR-RAS-012
- Files: src/PowerSharp.Rendering/Raster/Paints/GradientKernels.Vector256.cs, src/PowerSharp.Rendering/Raster/Images/SamplerKernels.Vector256.cs
- Done when: Linear, radial and rectangle gradient t evaluation with table lookups, and bilinear sampling, have `Vector256` kernels that compute per-pixel values from the span origin (no accumulation across lanes) in the same float32 operation order as the scalar path, so their results are byte-identical.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Reference/SimdEquivalenceTests.cs kernel cases for every gradient kind and extend mode and for bilinear sampling at random phases.

#### T25.17.03 — Tiled effect processing

- Status: todo
- Priority: P2
- Estimate: M
- Depends on: none
- Spec: FR-RAS-240
- Files: src/PowerSharp.Rendering/Raster/Effects/EffectTiler.cs, src/PowerSharp.Rendering/Raster/Effects/EffectPipeline.cs
- Done when: Effect passes over surfaces larger than 256 × 256 run per 256 × 256 tile with a border equal to the pass's reach (⌈3σ⌉ for blurs, r ÷ 2 plus the feather reach for soft edge and glow, the transformed offset plus the blur reach for shadows and reflections), reading the border from neighbouring tiles and writing only the tile interior, so results equal untiled processing byte for byte; tiling never changes effect bounds.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Effects/EffectTilerTests.cs (tiled and untiled results are byte-identical for every effect on 1,000 × 700 surfaces with radii 0.5, 8, 40 and 200 px, including a tile boundary that crosses a shadow offset).

#### T25.17.04 — SIMD and tiling benchmark validation

- Status: todo
- Estimate: S
- Depends on: T25.17.02, T25.17.03, T25.16.01
- Spec: NFR-RAS-009, FR-RAS-240
- Files: benchmarks/PowerSharp.Benchmarks/Raster/SimdKernelBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Raster/EffectTilingBenchmarks.cs, docs/performance/raster-profile.md
- Done when: Benchmarks compare scalar, `Vector128`, `Vector256` and `Vector512` span compositing and gradient fills on 1,920-pixel rows and report the speed-ups, with `Vector256` at least 2.5× scalar on the x64 reference runner (NFR-RAS-009), and compare tiled with untiled effects on the effects-heavy slide; the results are recorded in `docs/performance/raster-profile.md`.
- Tests: A dry run in CI; nightly trend entries with the speed-up ratio checked against 2.5.

### S25.18 — AI surface: raster option contracts

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S38.10, S25.09
- Spec: FR-RAS-400..403
- Story: As an AI agent developer, I want raster and TIFF options as published JSON contracts with precise validation errors, so that agents can request renders and exports with parameters they can check before calling.
- Acceptance criteria:
  1. `RasterOptions` and `TiffOptions` have source-generated JSON contracts and schemas published with the chapter 38 schemas.
  2. Invalid agent parameters are rejected with PSA2501 to PSA2504 carrying JSON Pointers and expected and found values.
  3. Vision renders accept `Simulation`, and tool results with raster images report pixel size, DPI and the backend used.

#### T25.18.01 — Source-generated JSON contracts

- Status: done
- Estimate: S
- Depends on: T25.07.05, T25.12.01
- Spec: FR-RAS-400, NFR-AIX-003
- Files: src/PowerSharp.Rendering/Raster/Contracts/RasterJsonContext.cs, src/PowerSharp.Rendering/Raster/Contracts/RenderOptionsContract.cs
- Done when: A source-generated `JsonSerializerContext` (camelCase properties, enums as camelCase strings) serializes and deserializes `RasterOptions` and `TiffOptions`; `TiffOptions.Render` maps to `RenderOptionsContract`, the JSON-safe subset of the chapter 24 options (page layout, hidden slides, colour mode, ink), while service-typed members such as resolvers, sinks, overlays, caches and `BackendOptions` are excluded; round trips preserve every value, defaults are omitted on write, and unknown properties are rejected.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Contracts/RasterJsonTests.cs (round trips of fully populated and of default options, enum spelling, rejection of an unknown property, serialization without reflection-based fallback).

#### T25.18.02 — Published JSON schemas

- Status: done
- Estimate: S
- Depends on: T25.18.01, S36.05
- Spec: FR-RAS-400, FR-AIX-090
- Files: src/PowerSharp.Rendering/Raster/Contracts/RasterSchemas.cs, schemas/agent/raster-options.schema.json, schemas/agent/tiff-options.schema.json
- Done when: Schemas for both contracts are generated at build time with `JsonSchemaExporter`, versioned with the chapter 38 `$id` scheme, carry the ranges derived from `RasterLimits.Default` and spec §4 (dimensions 1–32,768, `Scale` and `Dpi` above 0, `JpegQuality` 1–100), defaults and enum values, and are shipped in the package and published with the chapter 38 schema set.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Contracts/RasterSchemaTests.cs (the committed schema files equal the generated ones; valid and invalid sample documents validate as expected with the S36.05 schema validation harness).

#### T25.18.03 — Agent parameter validation PSA2501 to PSA2504

- Status: done
- Estimate: M
- Depends on: T25.18.01, S38.03
- Spec: FR-RAS-401, FR-AIX-034, FR-AIX-091
- Files: src/PowerSharp.Rendering/Raster/Contracts/RasterParameterValidator.cs, docs/agents/error-codes/PSA25xx.md
- Done when: `RasterParameterValidator.Validate(options, pageSize, strictPixelFormat)` returns chapter 38 `OpError` values with a JSON Pointer to the offending property and the expected and found values: PSA2501 for `Width`, `Height`, `Scale`, `Dpi` or `MaxLongEdge` out of range or a resolved size over `MaxRenderPixels` or `MaxRenderDimension`; PSA2502 for a pixel format the output format does not support when strict conversion is requested; PSA2503 for a `TiffOutputCompression` other than `Default` with a non-TIFF format, or a CCITT compression with a pixel format other than `Indexed1` under strict conversion; PSA2504 for a background colour that is missing, non-finite or outside [0, 1]; each code has a catalog entry with remediation text.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Contracts/RasterParameterValidatorTests.cs (one case per code and boundary, pointers and expected and found values, no error for valid options, catalog entries for all four codes).

#### T25.18.04 — Simulation in vision renders

- Status: done
- Priority: P1
- Estimate: S
- Depends on: S38.05, T25.09.07
- Spec: FR-RAS-402, FR-RAS-304, FR-AIX-060
- Files: src/PowerSharp.Rendering/Agent/Vision/VisionRenderOptions.cs, src/PowerSharp.Rendering/Agent/Vision/VisionRenderer.cs
- Done when: `VisionRenderOptions` gains `Simulation` (default `None`), which vision renders, element crops and contact sheets pass to their raster options; `PowerPointGrayscale` builds the scene in grayscale colour mode (through `RasterSimulation.RequiresGrayscaleScene`) and the other kinds run the T25.09.07 post-process; the vision options schema includes the property.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Contracts/VisionSimulationTests.cs (a `Deuteranopia` vision render equals the `None` render passed through the kernel; `PowerPointGrayscale` produces a grayscale scene; the default leaves the output unchanged; the schema lists the enum values).

#### T25.18.05 — Raster image metadata for tool results

- Status: done
- Priority: P1
- Estimate: S
- Depends on: T25.12.03, T25.18.01
- Spec: FR-RAS-403, FR-AIS-012
- Files: src/PowerSharp.Rendering/Raster/Contracts/RasterImageInfo.cs, src/PowerSharp.Rendering/Raster/RenderedImage.cs
- Done when: `RenderedImage.Info` returns a `RasterImageInfo` record (width, height, DPI, format, pixel format, backend used, presentation version) with a source-generated JSON contract and a published schema, so the chapter 39 `render_slide` and `export_presentation` tools embed it unchanged in their compact results.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Contracts/RasterImageInfoTests.cs (values for a managed render, the JSON spelling, the published schema).

### S25.19 — Docs and samples

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S25.07
- Spec: FR-RAS-320..327
- Story: As an application developer, I want a guide and runnable samples for image output, TIFF and pixel formats, so that I can produce the images my pipeline needs without reading the spec.
- Acceptance criteria:
  1. The raster output guide covers sizing, backgrounds, pixel formats, black-and-white modes, formats and metadata, multi-page TIFF and backend selection.
  2. Samples for PNG thumbnails, multi-page TIFF with CCITT Group 4, 1-bit BMP and indexed GIF build and run in CI.
  3. Every public raster type and member has reviewed XML documentation.

#### T25.19.01 — Raster output guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-RAS-320, FR-RAS-325, FR-RAS-280
- Files: docs/guides/raster-output.md
- Done when: The guide documents the size-resolution precedence with examples, the background modes, every pixel format and `BlackWhiteConversion` mode with sample images, format support and metadata, multi-page TIFF with page layouts, `SaveAsImages`, backend selection and the diagnostics PS2501 to PS2508, and includes a migration table for users of `TiffOptions`, `ImagePixelFormat` and `TiffCompressionTypes`-style APIs taken from the coverage matrix of spec §11, written from the spec without any third-party documentation.
- Tests: The snippets compile and run, the relative links are checked and the sample pictures are compared in tests/PowerSharp.Rendering.Tests/Docs/RasterOutputGuideTests.cs.

#### T25.19.02 — TIFF and pixel-format samples

- Status: done
- Estimate: S
- Depends on: T02.03.02, T02.03.03
- Spec: FR-RAS-325, FR-RAS-327, FR-RAS-302, FR-RAS-303
- Files: samples/PowerSharp.Samples.RasterOutput/PowerSharp.Samples.RasterOutput.csproj, samples/PowerSharp.Samples.RasterOutput/Program.cs, .github/workflows/ci.yml
- Done when: The sample renders slide thumbnails to PNG, writes a multi-page TIFF (CCITT Group 4, `Indexed1`, `Auto` black and white), a 1-bit BMP and an indexed GIF from a team-authored deck, and prints each output's size and diagnostics; a CI step builds and runs it and verifies the file signatures and the TIFF page count.
- Tests: The CI sample step on linux-x64.

#### T25.19.03 — XML documentation review and API baseline

- Status: todo
- Estimate: S
- Depends on: T25.19.01
- Spec: IR-ARC-003, IR-ARC-004, FR-RAS-320
- Files: src/PowerSharp.Rendering/Raster/ManagedRasterBackend.cs, src/PowerSharp.Rendering/Raster/RenderedImage.cs, src/PowerSharp.Rendering/Raster/Output/RasterOptions.cs, src/PowerSharp.Rendering/Raster/Output/Tiff/TiffOptions.cs, src/PowerSharp.Rendering/PublicAPI.Unshipped.txt, docs/decisions.md
- Done when: Every public raster type and member has XML documentation with a summary, units (pixels, points, DPI), defaults, exceptions and diagnostics, and remarks citing the standard (W3C Compositing and Blending, ISO 32000-2, TIFF 6.0, the PNG specification) where behaviour follows it; the API baseline matches the reviewed surface, and the API review sign-off, including the `TiffOutputCompression` naming (resolved in spec §3.3) and where callers supply the native factory, is recorded in `docs/decisions.md`.
- Tests: A build with documentation warnings as errors; the API review sign-off.

### S25.20 — Browser rendering demo (Enhancement)

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: T25.11.02
- Spec: FR-RAS-352
- Story: As a web developer, I want a Blazor WebAssembly sample that renders slides in the browser, so that I can see and copy a working client-side rendering path.
- Acceptance criteria:
  1. The sample opens a PPTX chosen by the user and shows each slide on a canvas rendered by the managed backend, with no server round trip.
  2. The browser rendering path, its font requirements and its limits are documented.
  3. The sample builds and passes a headless smoke test in the weekly workflow.

#### T25.20.01 — Blazor WebAssembly sample project

- Status: todo
- Estimate: M
- Depends on: S24.01, S21.01
- Spec: FR-RAS-352
- Files: samples/PowerSharp.Samples.BrowserRendering/PowerSharp.Samples.BrowserRendering.csproj, samples/PowerSharp.Samples.BrowserRendering/Program.cs, samples/PowerSharp.Samples.BrowserRendering/Pages/Index.razor, samples/PowerSharp.Samples.BrowserRendering/wwwroot/fonts/README.md
- Done when: A standalone Blazor WebAssembly app (`WasmEnableSIMD`, trimming, invariant globalization) loads a PPTX from a file input into memory, builds pages with `RenderSession`, renders the selected slide with `ManagedRasterBackend` at the canvas size, offers previous and next navigation, and shows the render time and diagnostics; fonts come from a font provider over OFL-licensed fonts bundled with the sample together with their licence files, because browsers expose no system fonts.
- Tests: The headless smoke test of T25.20.03.

#### T25.20.02 — Canvas display

- Status: todo
- Estimate: S
- Depends on: T25.20.01
- Spec: FR-RAS-352
- Files: samples/PowerSharp.Samples.BrowserRendering/wwwroot/canvas.js, samples/PowerSharp.Samples.BrowserRendering/Interop/CanvasInterop.cs
- Done when: The straight-alpha RGBA pixels of `RenderedImage.Pixels` are copied into a canvas `ImageData` with one bulk memory transfer through `[JSImport]` interop (no PNG encoding), the canvas is sized in device pixels (CSS size × `devicePixelRatio`), and the slide is re-rendered when the canvas size changes.
- Tests: The smoke test of T25.20.03 reads the canvas pixels back and hashes them.

#### T25.20.03 — Headless smoke test of the sample

- Status: todo
- Estimate: S
- Depends on: T25.20.02, T25.11.03
- Spec: FR-RAS-352
- Files: tools/WasmHeadlessRunner/WasmHeadlessRunner.cs, .github/workflows/weekly.yml
- Done when: `WasmHeadlessRunner` gains a mode that publishes the sample, opens a bundled team-authored test deck, renders slide 1, reads the canvas pixels and compares their hash with the managed linux-x64 render of the same slide at the same size; the weekly workflow runs it.
- Tests: The weekly workflow job; a changed expected hash makes it fail.

#### T25.20.04 — Browser rendering guide

- Status: todo
- Estimate: S
- Depends on: T25.20.01
- Spec: FR-RAS-352
- Files: docs/guides/browser-rendering.md
- Done when: The guide explains the browser rendering path (managed backend only, single-threaded execution, the SIMD build flag, fonts that the application must supply, memory limits, trimming and download size) with the sample as its walkthrough, and links the NFR-RAS-010 trend.
- Tests: The documentation link check in CI.

### S25.21 — Sweep gradients and composite operators

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S03.14, S25.05
- Spec: FR-DLS-038, FR-DLS-047, FR-DLS-048, FR-DLS-079, RR-DLS-003, TR-DLS-008, FR-RAS-001, FR-RAS-141, FR-RAS-208
- Story: As the colour-font renderer, I want the managed rasterizer to draw sweep gradients and Porter-Duff composite operators natively, so that `COLR` v1 colour glyphs render exactly in raster output and in the raster islands of backends that lack the new capabilities.
- Acceptance criteria:
  1. Sweep gradients are evaluated at each pixel centre from its angle about the centre, with every extend mode and the OpenType 1.9.1 wrap-around and equal-angle rules.
  2. Every composite operator follows the W3C general compositing formula on premultiplied colours after blending, including the operators that clear the backdrop where the source is transparent.
  3. `ManagedRasterBackend` declares `SweepGradients` and `CompositeOperators`, and raster islands containing either render correctly for backends without them.
  4. The T03.14.06 conformance scenes render exactly to their goldens and agree with the S03.14 reference evaluators within one 8-bit step.

#### T25.21.01 — Sweep-gradient shader

- Status: done
- Estimate: M
- Depends on: T25.03.02, S03.14
- Spec: FR-DLS-038, RR-DLS-003, FR-RAS-135, FR-RAS-141
- Files: src/PowerSharp.Rendering/Raster/Paints/SweepGradientShader.cs, src/PowerSharp.Rendering/Raster/Paints/ShaderFactory.cs, tests/PowerSharp.Rendering.Tests/Raster/Paints/SweepGradientShaderTests.cs
- Done when: For each pixel centre p mapped into paint space (paint transform × current transform, as in T25.03.01), the angle θ of p about the centre is computed with `DeterministicMath.Atan2` and normalized to [0, 2π), measured from the positive x axis toward the positive y axis; the gradient parameter t = (θ − start) ÷ (end − start) follows the wrap-around and equal-angle rules of `PaintSweepGradient` in OpenType 1.9.1 exactly as the S03.14 reference evaluator implements them, is mapped by the shared `ExtendMapping` (pad, repeat, reflect) and indexes the 1,024-entry gradient table of T25.03.02; the pixel at the centre itself takes θ = 0; no dithering is applied.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Paints/SweepGradientShaderTests.cs compares every pixel of 256 × 256 renders with the S03.14 reference evaluator within one 8-bit step for a full turn, a partial range from 45° to 135° in each extend mode, equal start and end angles, a start angle above the end angle, and a non-uniform paint transform, and checks scalar and `Vector128` kernels byte for byte.

#### T25.21.02 — Composite operators at PopLayer

- Status: done
- Estimate: M
- Depends on: T25.05.03, S03.14
- Spec: FR-DLS-047, FR-DLS-048, RR-DLS-003, FR-RAS-204, FR-RAS-208
- Files: src/PowerSharp.Rendering/Raster/Blending/CompositeOperators.cs, src/PowerSharp.Rendering/Raster/Layers/LayerCompositor.cs, tests/PowerSharp.Rendering.Tests/Raster/Blending/CompositeOperatorTests.cs
- Done when: `PopLayer` blends the layer result with `Blend` (T25.05.03) and then composites it onto the parent with `LayerParams.Composite` by the W3C general formula c_o = c_s × F_a + c_b × F_b and α_o = α_s × F_a + α_b × F_b on premultiplied colours, with (F_a, F_b) = Clear (0, 0), Copy (1, 0), Destination (0, 1), SourceOver (1, 1 − α_s), DestinationOver (1 − α_b, 1), SourceIn (α_b, 0), DestinationIn (0, α_s), SourceOut (1 − α_b, 0), DestinationOut (0, 1 − α_s), SourceAtop (α_b, 1 − α_s), DestinationAtop (1 − α_b, α_s), Xor (1 − α_b, 1 − α_s) and PlusLighter (1, 1) with results clamped to 1; integer operators use div255 and blended layers the float32 path with rounding half up; operators that change the backdrop where the source is transparent (Clear, Copy, SourceIn, DestinationIn, SourceOut, DestinationAtop) are applied over the whole layer bounds within the current clip; `SourceOver` keeps the existing fast path; with the isolated group per colour glyph of FR-DLS-048 the backdrop is the glyph group's own surface.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Blending/CompositeOperatorTests.cs checks every operator on the fixed table of premultiplied source and backdrop pairs used by the S03.14 reference compositor (fully transparent and fully opaque cases included), the effect of unbounded operators outside the source coverage but inside the layer bounds, a Multiply blend followed by `SourceIn`, and PlusLighter clamping.

#### T25.21.03 — Capability flags and island support

- Status: done
- Estimate: S
- Depends on: T25.21.01, T25.21.02
- Spec: FR-RAS-001, FR-DLS-079
- Files: src/PowerSharp.Rendering/Raster/ManagedRasterBackend.cs, src/PowerSharp.Rendering/Raster/Execution/DisplayListValidator.cs, src/PowerSharp.Rendering/Raster/Islands/RasterIslandRenderer.cs, tests/PowerSharp.Rendering.Tests/Raster/ManagedRasterBackendTests.cs
- Done when: `Capabilities` adds `SweepGradients` and `CompositeOperators`, so it again equals the OR of every `BackendCapabilities` member and the fallback planner leaves both constructs vector for raster output; the validator accepts sweep-gradient paints and every composite operator; the island renderer renders the islands that the planner creates for backends without the flags (a path-clipped sweep-gradient fill, or a colour glyph's isolated group containing non-default operators) with the same pixels as a full-page render of that region.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/ManagedRasterBackendTests.cs (`Capabilities` equals the OR of every flag) and tests/PowerSharp.Rendering.Tests/Raster/Islands/ColrIslandTests.cs (a recording backend without the two flags receives islands equal byte for byte to the cropped full-page render).

#### T25.21.04 — Sweep and composite conformance goldens

- Status: done
- Estimate: S
- Depends on: T25.21.03, T25.13.01
- Spec: TR-DLS-008, RR-DLS-003
- Files: tests/scenes/golden/hashes.json, tests/fixtures/raster/island-hashes.json, tests/PowerSharp.Rendering.Tests/Raster/Conformance/ColrConformanceTests.cs
- Done when: The scenes added by T03.14.06 (`tests/scenes/paint/sweep-*.dl.txt` and `tests/scenes/composite/operator-*.dl.txt`) get golden images through the T25.13.01 tool and pass the exact conformance test of T25.13.02 on every Tier 1 RID; each sweep scene agrees with the S03.14 reference evaluator, and each operator scene over a gradient backdrop inside an isolated group with the reference compositor over the fills as they are drawn, within one 8-bit step at every pixel (over the fills of the reference evaluator the roundings of the paint and the compositing add up to two steps at a few pixels); their island hashes are added for the native parity runs.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Conformance/ColrConformanceTests.cs, plus the existing conformance and cross-RID hash jobs picking up the new scenes.

### S25.22 — WebP output (Enhancement)

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S25.07, S14.22
- Spec: FR-RAS-328, SR-RAS-008, FR-RAS-320
- Story: As a web application developer, I want rendered pages saved as WebP, so that web pipelines receive compact lossless images, or lossy ones when I ask for them.
- Acceptance criteria:
  1. `RasterFormat.WebP` encodes losslessly (VP8L) for `Rgb24` and `Rgba32` by default, and lossy only when `JpegQuality` below 100 is set explicitly.
  2. Lossy images with alpha use VP8X with an ALPH chunk, and no file carries EXIF, XMP or ICCP chunks.
  3. WebP takes part in the output-format tests, `SaveAsImages`, the agent contracts and the raster output guide.

#### T25.22.01 — WebP encoder dispatch and quality selection

- Status: done
- Estimate: S
- Depends on: S14.22
- Spec: FR-RAS-328, FR-RAS-320
- Files: src/PowerSharp.Rendering/Raster/Output/Encoding/WebPOutput.cs, src/PowerSharp.Rendering/Raster/Output/Encoding/RasterEncoder.cs, src/PowerSharp.Rendering/Raster/Output/RasterOptions.cs, src/PowerSharp.Rendering/Raster/Contracts/RasterOptionsContract.cs, src/PowerSharp.Rendering/Caching/RenderCacheKey.cs
- Done when: `RasterFormat.WebP` (and the `.webp` extension) dispatches to the chapter 14 WebP encoder instead of throwing; pixel formats follow the T25.07.02 table (`Gray8` and indexed formats widened to `Rgb24`, or `Rgba32` with transparency, with `PS2508`); the encoder runs lossless unless `JpegQuality` was assigned explicitly with a value below 100, which the `init` accessor of `RasterOptions.JpegQuality` records in a flag that `with` copies preserve.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/WebPOutputTests.cs (lossless by default with an exact decode round trip, explicit quality 80 selects lossy, explicit quality 100 stays lossless, the flag survives a `with` copy, widening with `PS2508`).

#### T25.22.02 — WebP container layout

- Status: done
- Estimate: S
- Depends on: T25.22.01
- Spec: SR-RAS-008, SR-RAS-007
- Files: src/PowerSharp.Rendering/Raster/Output/Encoding/WebPOutput.cs, tests/PowerSharp.Rendering.Tests/Raster/Output/WebPContainerTests.cs
- Done when: Lossless output is a RIFF `WEBP` file with a single VP8L chunk; lossy output without alpha uses a single VP8 chunk and lossy output with alpha uses VP8X with the alpha flag, an ALPH chunk and a VP8 chunk; no EXIF, XMP, ICCP or ANIM chunk is written; RIFF and chunk sizes are exact with even padding; identical pixels and options give byte-identical files on every RID.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Output/WebPContainerTests.cs (chunk sequences for the three cases, size fields, padding, absence of metadata chunks, byte-identical output across repeated encodes).

#### T25.22.03 — WebP in output tests, contracts and docs

- Status: done
- Estimate: S
- Depends on: T25.22.02, T25.14.07, T25.18.03, T25.19.01
- Spec: FR-RAS-328, TR-RAS-008
- Files: tests/PowerSharp.Rendering.Tests/Raster/Reference/OutputFormatMatrixTests.cs, tests/PowerSharp.Rendering.Tests/Raster/Output/SaveAsImagesTests.cs, src/PowerSharp.Rendering/Raster/Contracts/RasterParameterValidator.cs, docs/guides/raster-output.md
- Done when: The output-format matrix covers WebP with every pixel format (exact for lossless, PSNR ≥ 40 dB for lossy at quality 90 as FR-RAS-328 says), `SaveAsImages` writes WebP pages, the agent validator reports PSA2502 for pixel formats WebP does not support under strict conversion, and the raster output guide documents WebP, its lossless default and open question 10.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Reference/OutputFormatMatrixTests.cs and SaveAsImagesTests.cs (WebP cases), tests/PowerSharp.Rendering.Tests/Raster/Contracts/RasterParameterValidatorTests.cs (the WebP PSA2502 case).
