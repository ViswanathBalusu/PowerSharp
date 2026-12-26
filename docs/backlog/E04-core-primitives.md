# E04 — Core primitives

- Status: todo
- Milestones: M0, M1, M2
- Priority: P0
- Spec: [04-core-primitives.md](../spec/04-core-primitives.md)
- Depends on: E01, E02, E36
- Goal: Every chapter can express lengths, angles, percentages, geometry and colors with exact, deterministic, culture-invariant value types, parse and write every OOXML simple type it meets, and resolve DrawingML colors with PowerPoint-matching transforms.

## Scope

`Length`, `Angle`, `Ratio`, `Rational` and conversions; geometry value types, affine helpers and deterministic math; the color model (`ColorSpec`, the 28 transforms, resolution, metrics, text forms); XML Schema and OOXML simple-type codecs; invariant formatting and its analyzer; the DrawingML color read/write mapping used by every chapter that stores colors; the value literal grammar and schemas for agent operations; calibration against PowerPoint renders; determinism, fuzzing, performance and documentation for all of it. Theme slot lookup and color maps are E08; fills and gradients E10; PPT and ODF color records E22 and E23.

## Exit criteria

1. All P0 requirements of chapter 04 are implemented with ≥ 95% line coverage of the units, geometry, colors and values code in `PowerSharp.Primitives`.
2. The cross-RID determinism hash (TR-CORE-007) matches on every Tier 1 and Tier 2 RID.
3. The palette vectors of spec 04 §6.10 pass, and the PowerPoint calibration results are recorded in the chapter.
4. The color codec round-trips the M1 corpus with zero semantic differences in color elements, and every emitted value validates against the Transitional and Strict schemas.
5. The primitives JSON schema `$defs` are published and referenced by chapter 38 operations.

## Stories

### S04.01 — Units: Length, Angle, Ratio and conversions

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.01
- Spec: FR-CORE-001..066, IR-CORE-001, IR-CORE-006
- Story: As a library implementer, I want exact unit types with documented rounding, so that every chapter stores and converts lengths, angles and percentages the same way.
- Acceptance criteria:
  1. `Length`, `Angle`, `Ratio` and `Rational` exist with the members of spec 04 §3.2 and pass their unit tests.
  2. Every integral value in points, twips, centipoints, millimeters, centimeters, inches and picas round-trips exactly.
  3. Overflow, NaN and infinity inputs throw the documented exceptions.

#### T04.01.01 — Length storage, constants and checked arithmetic

- Status: done
- Estimate: M
- Depends on: T01.01.02, T01.01.03
- Spec: FR-CORE-001..006, FR-CORE-009
- Files: src/PowerSharp.Primitives/Units/Length.cs, src/PowerSharp.Primitives/Units/LengthUnit.cs
- Done when: `Length` is a `readonly record struct` over a `long` EMU with the constants of spec 04 §3.2, `MinCoordinate`/`MaxCoordinate`, `IsCoordinate`/`IsCoordinate32`, checked `+`, `-`, unary `-`, `* long`, comparison operators, `Abs`, `Min`, `Max`, `Clamp`, and the generic-math operator interfaces; overflow throws `OverflowException`.
- Tests: tests/PowerSharp.Primitives.Tests/Units/LengthTests.cs asserts constants, coordinate bounds ±1, overflow at `long.MaxValue`, ordering and hashing, and a generic `Sum<T>` helper over `Length`.

#### T04.01.02 — Length conversions and rounding modes

- Status: done
- Estimate: M
- Depends on: T04.01.01
- Spec: FR-CORE-020..029
- Files: src/PowerSharp.Primitives/Units/Length.Conversions.cs, src/PowerSharp.Primitives/Units/RoundingMode.cs, src/PowerSharp.Primitives/Numerics/Rounding.cs
- Done when: All `From*`/`To*` methods, `From(value, unit, dpi)`, `To(unit, dpi)` and `ToPagePoints` exist; double inputs round ties away from zero; integral-unit conversions support every `RoundingMode`; invalid DPI and non-finite inputs throw `ArgumentOutOfRangeException`; `* double` and `/ double` operators follow FR-CORE-004.
- Tests: tests/PowerSharp.Primitives.Tests/Units/LengthConversionTests.cs asserts exact round-trips for integral units and for whole pixels at the nine DPIs of FR-CORE-028, tie cases (0.5 EMU), each `RoundingMode` on negative and positive halves, and `ToPagePoints` against `(float)(emu / 12700.0)`.

#### T04.01.03 — Master units, twips and centipoints

- Status: done
- Estimate: S
- Depends on: T04.01.02
- Spec: FR-CORE-021, FR-CORE-022, FR-CORE-026
- Files: src/PowerSharp.Primitives/Units/Length.LegacyUnits.cs
- Done when: `FromMasterUnits` (× 1587.5), `ToMasterUnits`, twip, centipoint and hundredth-millimeter conversions are exact or rounded per the caller's mode, with checked multiplication.
- Tests: tests/PowerSharp.Primitives.Tests/Units/LegacyUnitTests.cs covers odd master-unit counts (half-EMU results), negative values with each rounding mode, and overflow at the Int64 limit.

#### T04.01.04 — Angle type

- Status: done
- Estimate: M
- Depends on: T04.02.01
- Spec: FR-CORE-040..044, FR-CORE-046
- Files: src/PowerSharp.Primitives/Units/Angle.cs
- Done when: `Angle` stores `int` units with `Zero`, `Quarter`, `Half`, checked arithmetic, `FromDegrees`, `FromRadians`, `Degrees`, `Radians`, `Normalize`, `NormalizeSigned`, `IsMultipleOfQuarter` and `SinCos` (exact for quarter turns, `DeterministicMath` otherwise); no implicit normalization.
- Tests: tests/PowerSharp.Primitives.Tests/Units/AngleTests.cs asserts normalization of −1, 21,600,000 and Int32 extremes, exact `SinCos` at every quarter turn from −720° to 720°, rounding ties, and that 21,600,000 is kept as created.

#### T04.01.05 — Ratio type

- Status: done
- Estimate: S
- Depends on: T04.01.01
- Spec: FR-CORE-060..062, FR-CORE-064
- Files: src/PowerSharp.Primitives/Units/Ratio.cs
- Done when: `Ratio` stores `int` units with `Zero`, `One`, `FromPercent`, `FromFraction`, `Percent`, `ToFraction`, `Clamp`, checked arithmetic, and `Of(Length)` computed exactly with `Int128`.
- Tests: tests/PowerSharp.Primitives.Tests/Units/RatioTests.cs asserts `Of` exactness for 10,000 random pairs against a `BigInteger` reference, tie rounding, and rejection of NaN and overflow.

#### T04.01.06 — Rational for CT_Ratio

- Status: done
- Estimate: XS
- Depends on: T01.01.03
- Spec: FR-CORE-065, FR-CORE-066
- Files: src/PowerSharp.Primitives/Units/Rational.cs
- Done when: `Rational` keeps numerator and denominator as written, offers `Reduce`, `ValueEquals` and `ToDouble` (throwing `InvalidOperationException` for a zero denominator), and documents the PS0430 handling for readers.
- Tests: tests/PowerSharp.Primitives.Tests/Units/RationalTests.cs covers 100/100 versus 1/1 equality, reduction of negative fractions, and the zero-denominator exception.

#### T04.01.07 — Unit formatting

- Status: done
- Estimate: S
- Depends on: T04.01.02, T04.01.04, T04.01.05, T04.06.01
- Spec: FR-CORE-007, FR-CORE-008, FR-CORE-045, FR-CORE-063
- Files: src/PowerSharp.Primitives/Units/Length.Formatting.cs, src/PowerSharp.Primitives/Units/Angle.Formatting.cs, src/PowerSharp.Primitives/Units/Ratio.Formatting.cs
- Done when: `ToString()`, `ToString(format, provider)`, `TryFormat` (UTF-16) and `TryFormat` (UTF-8) produce the forms of FR-CORE-007, FR-CORE-045 and FR-CORE-063 without allocation and independent of the provider's culture.
- Tests: tests/PowerSharp.Primitives.Tests/Units/UnitFormattingTests.cs asserts each format string, decimal suffixes, trailing-zero removal and zero allocations measured with `GC.GetAllocatedBytesForCurrentThread`.

#### T04.01.08 — Unit parsing for API callers

- Status: done
- Estimate: S
- Depends on: T04.01.07, T04.05.02
- Spec: FR-CORE-010, FR-CORE-045, FR-CORE-063
- Files: src/PowerSharp.Primitives/Units/UnitParsing.cs
- Done when: `Parse` and `TryParse` on `Length`, `Angle` and `Ratio` accept the absolute forms of the literal grammar (spec 04 §6.13, no percent lengths) with exact decimal conversion, and `Parse` throws `FormatException` with the offending position.
- Tests: tests/PowerSharp.Primitives.Tests/Units/UnitParsingTests.cs covers each unit suffix, whitespace between number and unit, leading '+', ".5in", rejection of exponents and Unicode digits, and round-trip with the formatters.

### S04.02 — Geometry primitives

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.01
- Spec: FR-CORE-080..096, FR-CORE-110..113
- Story: As a rendering and geometry implementer, I want exact model geometry types, page-space types and deterministic math, so that transforms and bounds are identical on every platform.
- Acceptance criteria:
  1. `Point2D`, `Size2D`, `Rect2D`, `Insets`, `RelativeRect`, `PointF`, `SizeF`, `RectangleF`, `Affine`, `EllipseMath`, `Tolerance` and `DeterministicMath` exist as in spec 04 §3.3.
  2. Quarter-turn rotations produce exact matrices; inversion of singular matrices fails cleanly.
  3. `DeterministicMath` results are within 1 ULP of a high-precision reference and bit-identical across RIDs.

#### T04.02.01 — Deterministic trigonometry

- Status: done (NativeAOT golden run pending the ILCompiler package)
- Estimate: L
- Depends on: T01.01.03
- Spec: FR-CORE-110, FR-CORE-111, FR-CORE-113
- Files: src/PowerSharp.Primitives/Numerics/DeterministicMath.Trig.cs, src/PowerSharp.Primitives/Numerics/DeterministicMath.Constants.cs
- Done when: `SinCos` and `Atan2` use exact multi-part range reduction and fixed-order polynomial evaluation with no `Math` transcendental calls and no fused multiply-add; special values (±0, NaN, ±∞, quadrant boundaries) follow IEEE conventions; the derivation of the coefficients is documented in the file header.
- Tests: tests/PowerSharp.Primitives.Tests/Numerics/DeterministicTrigTests.cs compares 1,000,000 random and 10,000 edge inputs with a `decimal`/`BigInteger` high-precision reference (error ≤ 1 ULP) and asserts exact results at multiples of π/2 produced from `Angle`.

#### T04.02.02 — Deterministic power, exponential and logarithm

- Status: done (NativeAOT golden run pending the ILCompiler package)
- Estimate: M
- Depends on: T04.02.01
- Spec: FR-CORE-110, FR-CORE-111
- Files: src/PowerSharp.Primitives/Numerics/DeterministicMath.Exp.cs
- Done when: `Pow`, `Exp` and `Log` are implemented with fixed algorithms accurate to 1 ULP on the domains used by the sRGB transfer functions and color metrics ([0, 1] bases, exponents 2.4 and 1/2.4, CIELAB cube roots), with IEEE special-case handling.
- Tests: tests/PowerSharp.Primitives.Tests/Numerics/DeterministicExpTests.cs compares with a high-precision reference over dense grids of [0, 1] and random wider inputs, and checks `Pow(x, 2.4)` monotonicity on [0, 1].

#### T04.02.03 — Point2D, Size2D, Rect2D and Insets

- Status: done
- Estimate: M
- Depends on: T04.01.02
- Spec: FR-CORE-080..085, FR-CORE-088
- Files: src/PowerSharp.Primitives/Geometry/Point2D.cs, src/PowerSharp.Primitives/Geometry/Size2D.cs, src/PowerSharp.Primitives/Geometry/Rect2D.cs, src/PowerSharp.Primitives/Geometry/Insets.cs
- Done when: The types exist with the members of spec 04 §3.3; edges use checked arithmetic; `Center` rounds ties away from zero; `Contains` uses half-open edges; `Intersect` returns null for empty results; `Union` ignores empty operands; `ToPageRect` uses `ToPagePoints`.
- Tests: tests/PowerSharp.Primitives.Tests/Geometry/Rect2DTests.cs covers edge containment, empty and negative extents, normalization, inflate and deflate past zero, and overflow at coordinate extremes.

#### T04.02.04 — RelativeRect

- Status: done
- Estimate: S
- Depends on: T04.02.03, T04.01.05
- Spec: FR-CORE-086
- Files: src/PowerSharp.Primitives/Geometry/RelativeRect.cs
- Done when: `RelativeRect` with `None` and `ApplyTo` implements `CT_RelativeRect` semantics with exact `Ratio.Of` arithmetic for positive and negative insets.
- Tests: tests/PowerSharp.Primitives.Tests/Geometry/RelativeRectTests.cs covers crop-style insets, negative (extending) insets, insets summing past 100%, and `None`.

#### T04.02.05 — Page-space types and tolerances

- Status: done
- Estimate: S
- Depends on: T01.01.03
- Spec: FR-CORE-087, FR-CORE-096
- Files: src/PowerSharp.Primitives/Geometry/PointF.cs, src/PowerSharp.Primitives/Geometry/SizeF.cs, src/PowerSharp.Primitives/Geometry/RectangleF.cs, src/PowerSharp.Primitives/Geometry/Tolerance.cs
- Done when: `PointF`, `SizeF` and `RectangleF` exist with `Vector2` conversions and no `System.Drawing` reference; `Tolerance` offers epsilon and ULP comparisons with the 1/4096 pt default.
- Tests: tests/PowerSharp.Primitives.Tests/Geometry/PageTypesTests.cs asserts `Vector2` round-trips, ULP distance across zero and for subnormals, and an assembly-reference check that `System.Drawing` is not referenced.

#### T04.02.06 — Affine helpers

- Status: done
- Estimate: M
- Depends on: T04.01.04, T04.02.05
- Spec: FR-CORE-089..092, FR-CORE-094
- Files: src/PowerSharp.Primitives/Geometry/Affine.cs
- Done when: `Rotation`, `Flip`, `RectToRect`, `TransformBounds` and `TryInvert` exist on `Matrix3x2` with row-vector semantics, clockwise rotation in y-down space, exact quarter-turn entries, and the 1e-12 determinant threshold.
- Tests: tests/PowerSharp.Primitives.Tests/Geometry/AffineTests.cs asserts exact matrices for 0°, 90°, 180°, 270°, the rotation direction against a hand-computed point, flips about a center, bounds of a rotated rectangle, and `TryInvert` false for a degenerate matrix.

#### T04.02.07 — Affine decomposition and ellipse helpers

- Status: done
- Estimate: S
- Depends on: T04.02.06, T04.02.02
- Spec: FR-CORE-093, FR-CORE-095
- Files: src/PowerSharp.Primitives/Geometry/AffineDecomposition.cs, src/PowerSharp.Primitives/Geometry/EllipseMath.cs
- Done when: `Decompose` returns translation, scale, rotation and skew with reflections as negative scale X and recomposes within 1e-6; `EllipseMath` converts between parametric and polar angles in every quadrant and evaluates points.
- Tests: tests/PowerSharp.Primitives.Tests/Geometry/DecompositionTests.cs (1,000 random matrices recomposed) and tests/PowerSharp.Primitives.Tests/Geometry/EllipseMathTests.cs (quadrant boundaries, circles where both angles coincide, degenerate radii).

### S04.03 — Color model and the 28 color transforms

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S04.01, S04.02
- Spec: FR-CORE-130..177, FR-CORE-190..199
- Story: As an implementer of themes, fills, text and charts, I want one color model with exact transform semantics, so that every declared color resolves to the color PowerPoint shows.
- Acceptance criteria:
  1. `ColorSpec` represents all six DrawingML color models, unknown tokens and opaque content, with value equality.
  2. All 28 transforms apply in order in the spaces of spec 04 §6.8, and the palette vectors of §6.10 pass within ±1 per channel.
  3. Scheme resolution through `IColorContext` handles recursion, cycles, missing slots and `phClr`.

#### T04.03.01 — ColorSpec, ColorKind and value records

- Status: done
- Estimate: M
- Depends on: T04.01.05, T04.01.04
- Spec: FR-CORE-130..134, FR-CORE-136, FR-CORE-142
- Files: src/PowerSharp.Primitives/Colors/ColorSpec.cs, src/PowerSharp.Primitives/Colors/ColorKind.cs, src/PowerSharp.Primitives/Colors/ColorValues.cs, src/PowerSharp.Primitives/Colors/OpaqueXml.cs
- Done when: `ColorSpec` is a sealed immutable class with the factories, `WithTransforms`, `AddTransform`, `WithAlpha`, opaque children and attributes, and value equality and hashing over every member; `Rgb24`, `Rgba32`, `ColorF`, `ScRgbValue` and `HslValue` exist; `FromHex` accepts six hex digits with an optional '#'.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/ColorSpecTests.cs covers each factory, equality including transform order and opaque content, `WithAlpha` replacement of all three alpha kinds, and `FromHex` rejection of 3- and 8-digit input.

#### T04.03.02 — Scheme and system color enumerations and token tables

- Status: done
- Estimate: S
- Depends on: T01.01.03
- Spec: FR-CORE-137, FR-CORE-138, FR-CORE-140
- Files: src/PowerSharp.Primitives/Colors/SchemeColor.cs, src/PowerSharp.Primitives/Colors/SystemColor.cs, src/PowerSharp.Primitives/Colors/ColorTokens.cs
- Done when: Both enumerations have one member per schema token plus `Unknown`; static frozen tables map members to exact tokens and back from UTF-16 and UTF-8 spans without allocation; unknown tokens map to `Unknown`.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/ColorTokenTests.cs asserts the 17 scheme and 30 system tokens, case sensitivity ("Accent1" is unknown), and zero allocations per lookup.

#### T04.03.03 — Preset colors generated from ECMA-376

- Status: done
- Estimate: M
- Depends on: T04.03.02
- Spec: FR-CORE-139, FR-CORE-141, FR-CORE-143
- Files: eng/data/st-presetcolorval.tsv, tools/CodeGen/PresetColors.cs, src/PowerSharp.Primitives/Colors/PresetColor.g.cs, src/PowerSharp.Primitives/Colors/PresetColors.g.cs
- Done when: The TSV lists every `ST_PresetColorVal` token of ECMA-376-1:2016 with its RGB value and whether it exists in the 1st edition, transcribed from the standards and reviewed; the generator emits the enumeration, `GetRgb`, `GetCanonical`, `GetToken` and `IsFirstEditionToken`, and reports any difference from the CSS Color 4 named colors; CI fails if generated files are stale.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/PresetColorTests.cs asserts the token count from the TSV, alias canonicalization (dkBlue and darkBlue, grey and gray), selected RGB values, and that every token round-trips through `GetToken`.

#### T04.03.04 — ColorTransform and ColorTransformKind

- Status: done
- Estimate: S
- Depends on: T04.03.01
- Spec: FR-CORE-135, FR-CORE-160..162
- Files: src/PowerSharp.Primitives/Colors/ColorTransform.cs, src/PowerSharp.Primitives/Colors/ColorTransformKind.cs
- Done when: The 28 kinds exist in schema order; one validating factory per kind; the record constructor stores any value; `RatioValue`, `AngleValue`, `HasValue`, `IsInSchemaRange` and `ElementName` work; a span lookup maps local names to kinds; `ColorSpec.Lighter` and `Darker` append the documented pairs.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/ColorTransformTests.cs asserts the schema order, each factory's range bounds ±1, `IsInSchemaRange` for stored out-of-range values, and the name lookup for all 28 names.

#### T04.03.05 — Color spaces and quantization

- Status: done
- Estimate: M
- Depends on: T04.02.02, T04.03.01
- Spec: FR-CORE-172..174, FR-CORE-198
- Files: src/PowerSharp.Primitives/Colors/Spaces/SrgbTransfer.cs, src/PowerSharp.Primitives/Colors/Spaces/HslConversion.cs, src/PowerSharp.Primitives/Colors/Spaces/RunningColor.cs, src/PowerSharp.Primitives/Colors/Quantization.cs
- Done when: sRGB encode and decode follow spec 04 §6.5 with `DeterministicMath`; RGB↔HSL follows §6.7 exactly including tie order and achromatic handling; `RunningColor` holds double components and alpha; quantization to `Rgba32` follows FR-CORE-198 with the tie rule in one place.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/ColorSpaceTests.cs asserts encode/decode round-trips within 1e-12 over [0, 1], HSL round-trips for all 16,777,216 sRGB colors after quantization, achromatic hue 0, and quantization of 127.5/255.

#### T04.03.06 — Transform engine: alpha, hue, saturation and luminance

- Status: done
- Estimate: M
- Depends on: T04.03.04, T04.03.05
- Spec: FR-CORE-163, FR-CORE-168..170, FR-CORE-174, FR-CORE-175
- Files: src/PowerSharp.Primitives/Colors/Transforms/TransformEngine.cs, src/PowerSharp.Primitives/Colors/Transforms/HslTransforms.cs, src/PowerSharp.Primitives/Colors/Transforms/AlphaTransforms.cs
- Done when: The engine applies transforms in list order, converting between RGB and HSL only when needed, with the clamping and hue normalization of spec 04 §6.8; the 14 palette vectors of §6.10 produce the expected hex within ±1.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/HslTransformTests.cs (≥ 10 vectors per kind from the independent reference, palette vectors, achromatic hue changes, clamping at 0 and 1, repeated transforms).

#### T04.03.07 — Transform engine: tint, shade, comp, inv, gray, gamma and RGB families

- Status: done
- Estimate: M
- Depends on: T04.03.06
- Spec: FR-CORE-164..167, FR-CORE-171, FR-CORE-172, FR-CORE-176
- Files: src/PowerSharp.Primitives/Colors/Transforms/RgbTransforms.cs, src/PowerSharp.Primitives/Colors/Transforms/TransformSpaceTable.cs
- Done when: The remaining 14 kinds follow spec 04 §6.8; the working space of tint, shade, inv, gray and the red, green and blue families is read from an internal `TransformSpaceTable` (default linear) so that calibration can change it.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/RgbTransformTests.cs (≥ 10 vectors per kind, comp of red equals cyan, inv involution, gray of pure primaries, gamma followed by invGamma identity within 1e-12, table switch changes results as expected).

#### T04.03.08 — Color resolver

- Status: done
- Estimate: M
- Depends on: T04.03.07, T04.03.03
- Spec: FR-CORE-177, FR-CORE-190..197, FR-CORE-199
- Files: src/PowerSharp.Primitives/Colors/IColorContext.cs, src/PowerSharp.Primitives/Colors/SystemColorPolicy.cs, src/PowerSharp.Primitives/Colors/SystemColorTable.cs, src/PowerSharp.Primitives/Colors/ColorResolver.cs, src/PowerSharp.Primitives/Colors/ColorResolution.cs
- Done when: `Resolve` and `Explain` implement spec 04 §6.9: base colors per kind, recursive scheme resolution with depth 8 and cycle detection, PS0401/PS0402/PS0403/PS0404/PS0405/PS0407 codes returned in `ColorResolution`, the system color table of §6.11 and policy overrides, and the 256-transform cap.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/ColorResolverTests.cs with a fake context covers each kind, a scheme slot whose spec has its own transforms, a phClr chain, a self-referencing cycle, depth 9, missing slots, `lastClr` versus table versus override, and `Explain` step lists.

### S04.04 — Color metrics and text forms

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S04.03
- Spec: FR-CORE-210..216, TR-CORE-012, TR-CORE-013
- Story: As the lint and AI-surface implementer, I want contrast, color-difference and text-form helpers, so that accessibility checks, off-brand checks and agent output use one tested implementation.
- Acceptance criteria:
  1. WCAG 2.2 contrast ratios match published values within 0.01.
  2. CIEDE2000 matches the 34 Sharma reference pairs within 1e-4.
  3. Hex, CSS and VML text forms are culture-invariant.

#### T04.04.01 — Relative luminance and contrast ratio

- Status: done
- Estimate: S
- Depends on: T04.03.05
- Spec: FR-CORE-210, FR-CORE-211, TR-CORE-012
- Files: src/PowerSharp.Primitives/Colors/ColorMetrics.Contrast.cs
- Done when: `RelativeLuminance` uses the 0.04045 threshold and the WCAG coefficients; `ContrastRatio` composites a translucent foreground over the opaque background before computing the ratio.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/ContrastTests.cs asserts 21:1 for black on white, 4.54:1 for #767676 on white, 1:1 for equal colors, and the 50%-alpha black case.

#### T04.04.02 — CIELAB and CIEDE2000

- Status: done
- Estimate: M
- Depends on: T04.03.05
- Spec: FR-CORE-212, TR-CORE-013
- Files: src/PowerSharp.Primitives/Colors/Spaces/Cielab.cs, src/PowerSharp.Primitives/Colors/ColorMetrics.DeltaE.cs
- Done when: sRGB → XYZ (D65) → CIELAB and CIEDE2000 with kL = kC = kH = 1 are implemented with `DeterministicMath`.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/DeltaE2000Tests.cs asserts the 34 Sharma, Wu and Dalal (2005) pairs within 1e-4, symmetry, and zero for identical colors.

#### T04.04.03 — Nearest theme color and contrast adjustment

- Status: done
- Estimate: S
- Depends on: T04.04.01, T04.04.02, T04.03.08
- Spec: FR-CORE-215, FR-CORE-216
- Files: src/PowerSharp.Primitives/Colors/ColorMetrics.Theme.cs
- Done when: `NearestSchemeColor` searches the twelve theme slots of a context by CIEDE2000; `AdjustForContrast` searches HSL luminance (hue and saturation fixed) by bisection for the smallest change that meets the target ratio and returns the best achievable color otherwise.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/ThemeMetricsTests.cs covers an exact theme match (distance 0), gray text on white raised to 4.5:1, and an unreachable target on mid-gray backgrounds.

#### T04.04.04 — Color text formats

- Status: done
- Estimate: S
- Depends on: T04.03.05
- Spec: FR-CORE-213
- Files: src/PowerSharp.Primitives/Colors/ColorText.Format.cs, src/PowerSharp.Primitives/Colors/ColorTextFormat.cs
- Done when: `ColorText.Format` writes Hex6, Hex8, CssHex (alpha only when below 1), CssRgb (`rgb(r g b / a)`) and Vml (`#rrggbb`) with invariant formatting and allocation-free span overloads.
- Tests: tests/PowerSharp.Primitives.Tests/Colors/ColorTextFormatTests.cs asserts each format for opaque and translucent colors and under the tr-TR culture.

### S04.05 — XML Schema and OOXML simple-type codecs

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T04.01.01
- Spec: FR-CORE-230..288, SR-CORE-040, SR-CORE-043..047
- Story: As a format reader and writer implementer, I want one lenient, allocation-free codec per simple type, so that every part parses values identically and malformed values become diagnostics instead of crashes.
- Acceptance criteria:
  1. Every type in spec 04 §5.3 has a parser returning a status and diagnostic code, and never throws on document input.
  2. Transitional and Strict percentage and on/off syntaxes are both handled as specified.
  3. Universal measures and percent strings convert with exact decimal arithmetic.

#### T04.05.01 — Parse results, whitespace collapse and integers

- Status: done
- Estimate: M
- Depends on: T04.01.01
- Spec: FR-CORE-230, FR-CORE-231, FR-CORE-235, FR-CORE-236, FR-CORE-239, FR-CORE-240
- Files: src/PowerSharp.Primitives/Values/ValueParseResult.cs, src/PowerSharp.Primitives/Values/ValueParseStatus.cs, src/PowerSharp.Primitives/Values/XmlWhitespace.cs, src/PowerSharp.Primitives/Values/OoxmlValues.Integers.cs
- Done when: `ValueParseResult<T>`, the status enumeration with severity order, XML whitespace collapse for UTF-16 and UTF-8 spans, and `ParseInteger` (sign, ASCII digits, range clamping, lenient rounding of fractional input, 256-character cap, empty detection) exist.
- Tests: tests/PowerSharp.Primitives.Tests/Values/IntegerCodecTests.cs covers "+5", " 7 ", "1 2", Arabic-Indic digits, "0x10", "1e3", "12.5" in lenient and strict modes, Int64 bounds ±1, a 257-character input, and the empty string.

#### T04.05.02 — Exact decimal text arithmetic

- Status: done
- Estimate: S
- Depends on: T01.01.03
- Spec: FR-CORE-251, FR-CORE-272
- Files: src/PowerSharp.Primitives/Values/DecimalText.cs
- Done when: A span-based scanner splits sign, digits, fraction and suffix as in spec 04 §6.2 and scales the mantissa by a rational unit factor with `Int128`, rounding ties away from zero with a sticky bit for more than 30 fraction digits.
- Tests: tests/PowerSharp.Primitives.Tests/Values/DecimalTextTests.cs compares 100,000 random decimals with a `BigInteger` reference for each unit factor and covers ".5", "5.", "-0.0", leading zeros and 31+ fraction digits.

#### T04.05.03 — Booleans

- Status: done
- Estimate: S
- Depends on: T04.05.01
- Spec: FR-CORE-232..234
- Files: src/PowerSharp.Primitives/Values/OoxmlValues.Booleans.cs
- Done when: `ParseBoolean`, `ParseOnOff` (syntax-aware on/off) and `ParseVmlTrueFalse` (t, f, true, false, blank, capitalized variants as non-canonical) exist with PS0412 and PS0414 codes.
- Tests: tests/PowerSharp.Primitives.Tests/Values/BooleanCodecTests.cs covers every accepted token, "TRUE", "yes", whitespace, and the Strict/Transitional difference for "on".

#### T04.05.04 — Doubles and decimals

- Status: done
- Estimate: M
- Depends on: T04.05.01
- Spec: FR-CORE-237, FR-CORE-238
- Files: src/PowerSharp.Primitives/Values/OoxmlValues.Floating.cs
- Done when: `ParseDouble` validates the `xsd:double` lexical space itself (including INF, +INF, -INF, NaN) and then converts with the correctly rounded invariant runtime parser; `ParseDecimal` accepts the `xsd:decimal` lexical space and reports more than 28 significant digits as `Rounded`.
- Tests: tests/PowerSharp.Primitives.Tests/Values/FloatingCodecTests.cs covers exponents with signs, "1E", ".", "INF" variants, subnormals, the shortest-round-trip corpus from T04.06.02, and decimal precision limits.

#### T04.05.05 — Coordinates and universal measures

- Status: done
- Estimate: M
- Depends on: T04.05.02, T04.01.02
- Spec: FR-CORE-250..254, SR-CORE-040, SR-CORE-045
- Files: src/PowerSharp.Primitives/Values/OoxmlValues.Coordinates.cs, src/PowerSharp.Primitives/Values/CoordinateType.cs
- Done when: `ParseCoordinate` enforces each `CoordinateType` range of spec 04 §5.3 (clamping with PS0411), accepts universal measures only where the type allows them (non-canonical elsewhere in lenient mode), and `ParseUniversalMeasure` converts mm, cm, in, pt, pc and pi exactly.
- Tests: tests/PowerSharp.Primitives.Tests/Values/CoordinateCodecTests.cs covers each type's bounds ±1, "1in" = 914,400, "1pi" = "1pc", "-2.5mm", universal measures in unqualified types (lenient and strict), and `ST_LineWidth` above 20,116,800.

#### T04.05.06 — Angles and percentages

- Status: done
- Estimate: M
- Depends on: T04.05.02, T04.01.04, T04.01.05
- Spec: FR-CORE-260, FR-CORE-261, FR-CORE-270..273, SR-CORE-041
- Files: src/PowerSharp.Primitives/Values/OoxmlValues.Angles.cs, src/PowerSharp.Primitives/Values/OoxmlValues.Percentages.cs, src/PowerSharp.Primitives/Values/OoxmlValueSyntax.cs
- Done when: `ParseAngle` enforces the four angle types (modulo normalization for `ST_PositiveFixedAngle`), and `ParsePercentage` accepts integer and percent-string forms per syntax with exact conversion, the four ranges, PS0411, PS0412 and PS0413.
- Tests: tests/PowerSharp.Primitives.Tests/Values/AnglePercentCodecTests.cs covers "75000" and "75%" in both syntaxes, "33.3335%" rounding, "-100.5%" for `ST_FixedPercentage`, 21,600,000 for a hue, and `ST_FixedAngle` exclusive bounds.

#### T04.05.07 — Hex colors, GUIDs, date-times and binary encodings

- Status: done
- Estimate: M
- Depends on: T04.05.01, T04.03.01
- Spec: FR-CORE-280..284, SR-CORE-047
- Files: src/PowerSharp.Primitives/Values/OoxmlValues.Hex.cs, src/PowerSharp.Primitives/Values/OoxmlValues.Guid.cs, src/PowerSharp.Primitives/Values/W3cDateTime.cs, src/PowerSharp.Primitives/Values/Base64Text.cs
- Done when: Hex colors parse in either case; GUIDs parse braced and (non-canonically) unbraced; `W3cDateTime` keeps precision and offset presence for all six precisions; base64 and hexBinary decode streaming into caller buffers skipping XML whitespace.
- Tests: tests/PowerSharp.Primitives.Tests/Values/MiscCodecTests.cs covers "4472c4", "4472C", GUID case and brace variants, each W3CDTF precision with "Z" and offsets, leap seconds rejected, and base64 with embedded newlines split across buffer boundaries.

#### T04.05.08 — Escaped strings, language tags, complex-type attributes and ODF lengths

- Status: done
- Estimate: M
- Depends on: T04.05.05, T04.05.06, T04.01.06, T04.02.04
- Spec: FR-CORE-285..288, SR-CORE-043..046
- Files: src/PowerSharp.Primitives/Values/Xstring.cs, src/PowerSharp.Primitives/Values/LanguageTag.cs, src/PowerSharp.Primitives/Values/ComplexTypeCodecs.cs, src/PowerSharp.Primitives/Values/OdfLength.cs
- Done when: `DecodeXstring`/`EncodeXstring` follow FR-CORE-285; `ST_Lang` checks BCP 47 syntax; codecs for `CT_Point2D`, `CT_PositiveSize2D` (negative clamped), `CT_RelativeRect` (zero defaults) and `CT_Ratio` exist; ODF and CSS length strings parse and format.
- Tests: tests/PowerSharp.Primitives.Tests/Values/XstringTests.cs (control characters, lone surrogates, "_x005F_", text that looks like an escape) and tests/PowerSharp.Primitives.Tests/Values/ComplexTypeCodecTests.cs (attribute defaults, negative sizes, ODF "1.27cm" and "96px").

### S04.06 — Invariant formatting

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.02
- Spec: FR-CORE-300..306, TR-CORE-009, TR-CORE-016
- Story: As the project owner, I want every number in every output formatted the same way on every machine, so that saved files never depend on the host culture.
- Acceptance criteria:
  1. `InvariantFormat` produces the forms of spec 04 §6.12 without allocation.
  2. Culture-sensitive formatting in library code fails the build.
  3. The codec and formatting suites pass under six cultures and both globalization modes.

#### T04.06.01 — Integer and decimal formatting

- Status: done
- Estimate: S
- Depends on: T01.01.03
- Spec: FR-CORE-301, FR-CORE-303, FR-CORE-305
- Files: src/PowerSharp.Primitives/Values/InvariantFormat.Integers.cs, src/PowerSharp.Primitives/Values/InvariantFormat.Decimal.cs
- Done when: `TryFormat` for `int`, `long` and `decimal` write ASCII digits to UTF-16 and UTF-8 spans with no sign for positives, no grouping, no exponent and "0" for negative zero.
- Tests: tests/PowerSharp.Primitives.Tests/Values/IntegerFormattingTests.cs covers extremes, negative zero decimals, small destination buffers returning false, and zero allocations.

#### T04.06.02 — Shortest round-trip double formatting

- Status: done
- Estimate: L
- Depends on: T04.06.01
- Spec: FR-CORE-302, FR-CORE-304, FR-CORE-305
- Files: src/PowerSharp.Primitives/Values/InvariantFormat.Double.cs, src/PowerSharp.Primitives/Values/ShortestDigits.cs
- Done when: PowerSharp's own shortest-round-trip digit generation (from a published algorithm) and the layout rules of spec 04 §6.12 produce fixed notation for decimal exponents −7 to 20, exponent notation otherwise for `xsd:double`/`xsd:float` fields, and NaN/INF only where allowed.
- Tests: tests/PowerSharp.Primitives.Tests/Values/DoubleFormattingTests.cs checks 10,000,000 random doubles and floats round-trip through `ParseDouble`, compares digit strings with the runtime's "R" output, and asserts the layout examples of §6.12.

#### T04.06.03 — Simple-type formatters

- Status: done
- Estimate: M
- Depends on: T04.06.01, T04.05.06, T04.05.07
- Spec: FR-CORE-252, FR-CORE-254, FR-CORE-274, FR-CORE-275, FR-CORE-280, FR-CORE-281, FR-CORE-283
- Files: src/PowerSharp.Primitives/Values/OoxmlValues.Formatting.cs
- Done when: Each simple type has `TryFormat` overloads for UTF-16 and UTF-8 that clamp to the schema range (reporting PS0420 through an out parameter), write coordinates as integers, percentages per syntax (integers for Transitional and 1st edition, percent strings for Strict), uppercase hex and braced GUIDs, and UTC W3CDTF for new values.
- Tests: tests/PowerSharp.Primitives.Tests/Values/SimpleTypeFormattingTests.cs round-trips every type through its parser in both syntaxes and asserts clamping codes.

#### T04.06.04 — Culture-sensitivity analyzer rule

- Status: done
- Estimate: M
- Depends on: T01.03.03
- Spec: FR-CORE-300, TR-CORE-016
- Files: tools/PowerSharp.Analyzers/CultureSensitiveFormattingAnalyzer.cs, tests/PowerSharp.Analyzers.Tests/CultureSensitiveFormattingAnalyzerTests.cs
- Done when: Analyzer rule PSR006 reports, in library projects, `ToString()` and `Parse` on numeric types without an invariant provider, `string.Format` and interpolated strings with numeric holes, and `Convert.ToString` of numbers; it is an error in CI.
- Tests: Analyzer tests with positive cases for each pattern and negative cases for `InvariantFormat`, `CultureInfo.InvariantCulture` and non-numeric interpolation.

#### T04.06.05 — Culture and globalization-mode matrix

- Status: done
- Estimate: S
- Depends on: T04.06.03
- Spec: FR-CORE-306, TR-CORE-009
- Files: tests/PowerSharp.Primitives.Tests/Values/CultureMatrixTests.cs, tests/PowerSharp.Primitives.Tests.InvariantOff/PowerSharp.Primitives.Tests.InvariantOff.csproj
- Done when: The codec and formatting suites run under tr-TR, ar-SA, fa-IR, de-DE, hi-IN and the invariant culture, in one project with `InvariantGlobalization=true` and one with it off.
- Tests: The matrix itself; CI runs both projects on Tier 1 RIDs.

### S04.07 — DrawingML color read mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.01, S06.03, S04.03, S04.05
- Spec: SR-CORE-001..010, SR-CORE-020..026, SR-CORE-041, SR-CORE-070, SR-CORE-072
- Story: As an implementer of any chapter that stores colors, I want one reader for color elements, so that themes, fills, text and charts read colors identically.
- Acceptance criteria:
  1. Every color model and transform element of spec 04 §5.1 and §5.2 reads into `ColorSpec`.
  2. Unknown tokens, unknown elements and attributes, and invalid values are kept for round-trip and reported.
  3. Transitional, Strict and 1st-edition packages read with the same code.

#### T04.07.01 — Color choice element reader

- Status: done
- Estimate: M
- Depends on: T04.03.08, T04.05.06, T04.05.07
- Spec: SR-CORE-001..008
- Files: src/PowerSharp/Formats/Pptx/Drawing/DrawingColorReader.cs
- Done when: Given an `XmlReader` positioned on a color-choice parent, the reader returns a `ColorSpec` for each of the six models, keeps the first of several choices and hands the rest to the caller's preservation sink (PS0406), turns unknown elements into `Unknown` specs with raw XML, and reports PS0410/PS0417 for invalid required attributes.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Drawing/DrawingColorReaderTests.cs with XML fixtures for each model, missing attributes, an unknown color element and two choices in one parent.

#### T04.07.02 — Transform element reader

- Status: done
- Estimate: M
- Depends on: T04.07.01, T04.03.04
- Spec: SR-CORE-009, SR-CORE-020..026
- Files: src/PowerSharp/Formats/Pptx/Drawing/DrawingColorReader.Transforms.cs
- Done when: All 28 transform elements read in document order with the value types of spec 04 §5.2; out-of-range values are stored as read; invalid or missing `val` makes the element an opaque child at its position with PS0410.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Drawing/TransformReaderTests.cs covers each element, repeated transforms, out-of-range `alpha` and `hue`, and an invalid `lumMod` preserved in position.

#### T04.07.03 — Opaque children and attributes

- Status: done
- Estimate: S
- Depends on: T04.07.02
- Spec: SR-CORE-010, FR-CORE-136
- Files: src/PowerSharp/Formats/Pptx/Drawing/DrawingColorReader.Opaque.cs
- Done when: Unknown child elements (after MCE processing) are captured as raw XML with their transform index and required namespace declarations, and unknown attributes on color and transform elements are captured with their element index.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Drawing/OpaqueColorContentTests.cs covers an extension child between two transforms, an unknown attribute on `a:lumMod`, and a namespace declared only on the root.

#### T04.07.04 — Syntax-aware reading

- Status: done
- Estimate: S
- Depends on: T04.07.02
- Spec: SR-CORE-041, SR-CORE-070
- Files: src/PowerSharp/Formats/Pptx/Drawing/DrawingColorReader.cs, src/PowerSharp/Formats/Pptx/PptxReadContext.cs, src/PowerSharp/Formats/Pptx/PptxValueReader.cs
- Done when: The part read context carries the package's `OoxmlValueSyntax` from chapter 06's conformance detection and the color reader passes it to every percentage codec; 1st-edition packages read as Transitional.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Drawing/ColorSyntaxTests.cs reads the same color in Transitional ("75000"), Strict ("75%") and a Strict package with integer values (non-canonical, PS0412).

#### T04.07.05 — Office behaviour review for colors and simple types

- Status: done
- Estimate: S
- Depends on: T04.07.04
- Spec: SR-CORE-072
- Files: docs/spec/04-core-primitives.md, tests/PowerSharp.Tests/Formats/Pptx/Drawing/OfficeDeviationTests.cs
- Done when: The [MS-OI29500] notes that concern the color elements and the simple types of spec 04 §5.3 are listed in §5.4 with their note identifiers, and each accepted deviation has a reader test.
- Tests: One fixture per listed deviation asserting the documented read behaviour.

### S04.08 — DrawingML color write mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.02, S04.07, S04.06
- Spec: SR-CORE-011, SR-CORE-012, SR-CORE-026, SR-CORE-042..044, SR-CORE-071
- Story: As an implementer of any chapter that writes colors, I want one writer for color elements, so that output is schema-valid, deterministic and faithful to what was read.
- Acceptance criteria:
  1. Every `ColorSpec` writes back to the element it was read from, with transforms, opaque content and alias tokens unchanged.
  2. Out-of-range values are clamped on write with PS0420, and output validates in both conformance classes.

#### T04.08.01 — Color element writer

- Status: done
- Estimate: M
- Depends on: T04.06.03, T04.07.01
- Spec: SR-CORE-011, SR-CORE-012, SR-CORE-042
- Files: src/PowerSharp/Formats/Pptx/Drawing/DrawingColorWriter.cs
- Done when: The writer emits each of the six models with attributes in schema order, the DrawingML namespace of the target conformance, uppercase hex, `lastClr` when known (from the system table for API-created system colors), and `Unknown` specs verbatim.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Drawing/DrawingColorWriterTests.cs compares written XML with fixtures for each model in Transitional and Strict.

#### T04.08.02 — Transform writer with clamping

- Status: done
- Estimate: S
- Depends on: T04.08.01
- Spec: SR-CORE-026
- Files: src/PowerSharp/Formats/Pptx/Drawing/DrawingColorWriter.Transforms.cs
- Done when: Transforms are written in order with the value form of the target syntax; values outside the schema range are clamped and reported with PS0420 once per (part, element).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Drawing/TransformWriterTests.cs covers all 28 elements, clamping of a stored 150% alpha, and diagnostic de-duplication.

#### T04.08.03 — Opaque content re-emission

- Status: done
- Estimate: S
- Depends on: T04.08.02, T04.07.03
- Spec: SR-CORE-010
- Files: src/PowerSharp/Formats/Pptx/Drawing/DrawingColorWriter.Opaque.cs
- Done when: Opaque children are written at their recorded index among transforms with their namespace declarations, and opaque attributes on their original element.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Drawing/OpaqueColorRoundTripTests.cs reads and writes the fixtures of T04.07.03 and compares with the XML semantic diff of S36.03.

#### T04.08.04 — Strict and 1st-edition write modes

- Status: done
- Estimate: S
- Depends on: T04.08.02, T04.03.03
- Spec: SR-CORE-071, SR-CORE-043, SR-CORE-044
- Files: src/PowerSharp/Formats/Pptx/Drawing/DrawingColorWriter.Compatibility.cs, src/PowerSharp/Formats/Pptx/Drawing/RelativeRectWriter.cs
- Done when: In 1st-edition mode, percentages are integers and preset tokens absent from the 1st edition are replaced by the 1st-edition token with the same RGB; `CT_RelativeRect` zero attributes are omitted; `CT_Ratio` is written as stored.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Drawing/ColorCompatibilityWriterTests.cs covers a preset token marked as post-1st-edition in the TSV being replaced by its 1st-edition equivalent, a Strict percent string, and `<a:srcRect/>` for an all-zero rectangle.

### S04.09 — Color calibration against PowerPoint

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S04.03, S36.04, T36.21.02
- Spec: FR-CORE-175, FR-CORE-176, FR-CORE-198, TR-CORE-005
- Story: As a user converting decks, I want transformed colors to look exactly as in PowerPoint, so that rendered output matches the original.
- Acceptance criteria:
  1. A calibration deck with swatches for every transform kind is rendered by PowerPoint and by PowerSharp.
  2. The working space of each calibrated transform and the quantization tie rule are decided from measurements and recorded in spec 04 §6.8 and §6.10.
  3. All swatches match within ±1 per channel after calibration, or the residual is documented.

#### T04.09.01 — Calibration deck generator

- Status: todo
- Estimate: M
- Depends on: T36.21.01
- Spec: TR-CORE-005
- Files: tools/calibration/ColorCalibrationDeck.cs, corpus/calibration/color-transforms.pptx.manifest.json
- Done when: A tool writes, with the independent test package builder (not PowerSharp's writer), a deck with one swatch per transform kind at 0%, 25%, 50%, 75% and 100% (hue family at 0°, 90°, 180°, 270°) over twelve base colors, with a JSON sidecar listing each swatch's spec and center position.
- Tests: tests/PowerSharp.Conformance/Calibration/CalibrationDeckTests.cs opens the generated deck with PowerSharp and checks swatch count and sidecar consistency.

#### T04.09.02 — Swatch sampling and comparison

- Status: todo
- Estimate: S
- Depends on: T04.09.01, T36.15.01
- Spec: TR-CORE-005
- Files: tools/calibration/SampleSwatches.cs
- Done when: Given the PowerPoint reference render of the calibration deck, the tool samples each swatch center (3×3 median), resolves the swatch spec with each candidate space and tie rule, and writes a CSV of per-channel errors.
- Tests: tests/PowerSharp.Conformance/Calibration/SwatchSamplingTests.cs on a synthetic PNG with known colors.

#### T04.09.03 — Decide spaces and tie rule

- Status: todo
- Estimate: S
- Depends on: T04.09.02, T04.03.07
- Spec: FR-CORE-176, FR-CORE-198
- Files: src/PowerSharp.Primitives/Colors/Transforms/TransformSpaceTable.cs, src/PowerSharp.Primitives/Colors/Quantization.cs, docs/spec/04-core-primitives.md
- Done when: For each calibrated kind the space with the lower maximum error is selected in `TransformSpaceTable`, the tie rule is set, and spec 04 §6.8 and §6.10 record the decision with the measured errors.
- Tests: Golden tests of T04.03.06 and T04.03.07 updated to the decided spaces and still passing.

#### T04.09.04 — Calibration regression test

- Status: todo
- Estimate: S
- Depends on: T04.09.03
- Spec: TR-CORE-005, FR-CORE-175
- Files: tests/PowerSharp.Rendering.Tests/Visual/Calibration/ColorCalibrationVisualTests.cs
- Done when: The visual suite renders the calibration deck with PowerSharp and compares swatch colors with the stored PowerPoint reference within ±1 per channel, failing with a per-swatch report.
- Tests: The visual test itself, run nightly.

### S04.10 — AI surface: value literals, schemas and DeckView forms

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: T38.02.05, T38.02.08, S38.03, S04.04, S04.05
- Spec: FR-CORE-320..329, FR-CORE-341, IR-CORE-005, TR-CORE-014
- Story: As an AI agent, I want to write lengths, angles, ratios and colors in natural forms and get canonical values back, so that I can edit decks without unit conversions or color arithmetic.
- Acceptance criteria:
  1. Every literal form of spec 04 §6.13 parses; every error yields a PSA04xx code with expected form and hint.
  2. Canonical output pasted back into an operation yields the same value.
  3. The primitives schema `$defs` are published and referenced by chapter 38 operations.

#### T04.10.01 — Length, angle and ratio literal parsers

- Status: done
- Estimate: M
- Depends on: T04.01.08
- Spec: FR-CORE-322..324, FR-CORE-341
- Files: src/PowerSharp/Agent/Literals/UnitLiterals.cs, src/PowerSharp/Agent/Literals/ReferenceDimension.cs
- Done when: Parsers accept JSON numbers and strings per spec 04 §6.13, resolve percent lengths against the reference dimension declared by the operation (rejecting them when none is declared), interpret ratio numbers as fractions with the [0, 1] guard, and reject literals over 1,024 characters.
- Tests: tests/PowerSharp.Tests/Agent/Literals/UnitLiteralTests.cs covers each unit, percent with and without a reference, "0.75" versus "75%", 75 for a [0, 1] parameter (PSA0403), and the length cap.

#### T04.10.02 — Color literal parser

- Status: done
- Estimate: M
- Depends on: T04.10.01, T04.03.03
- Spec: FR-CORE-325, TR-CORE-014
- Files: src/PowerSharp/Agent/Literals/ColorLiteralParser.cs, src/PowerSharp/Agent/Literals/ColorLiteralJson.cs, docs/articles/primitives/colors.md, samples/Primitives/UnitsAndColors/Program.cs, samples/Primitives/UnitsAndColors/UnitsAndColors.expected.txt
- Done when: The string grammar (hex, rgb, hsl, scrgb, scheme names and aliases, preset and `sys:` names, transform calls, `lighter`/`darker`) and the JSON object form parse into `ColorSpec`; names are case-insensitive. The colors guide (docs/articles/primitives/colors.md §10) documents the grammar with compiled examples, replacing the note that it is not yet implemented (moved here from T04.15.02, which landed before the parser). The UnitsAndColors sample (T04.15.04) also parses a color literal, with its transcript updated.
- Tests: tests/PowerSharp.Tests/Agent/Literals/ColorLiteralTests.cs covers every grammar branch, `#36c` expansion, `#RRGGBBAA` alpha, `rgb(68 114 196 / 50%)`, `accent1 lighter(40%)` expansion, and equivalence of string and object forms.

#### T04.10.03 — Canonical literal output

- Status: done
- Estimate: S
- Depends on: T04.10.02
- Spec: FR-CORE-214, FR-CORE-328
- Files: src/PowerSharp.Primitives/Colors/ColorText.Describe.cs, src/PowerSharp/Agent/Literals/CanonicalLiterals.cs
- Done when: `ColorText.Describe` and the unit echo formatters produce the canonical forms of spec 04 §6.13, and parsing the output yields an equal value for every spec without opaque content.
- Tests: tests/PowerSharp.Tests/Agent/Literals/CanonicalEchoTests.cs round-trips 10,000 random specs and units through describe and parse.

#### T04.10.04 — Literal error reporting

- Status: done
- Estimate: S
- Depends on: T04.10.02, S38.03
- Spec: FR-CORE-326
- Files: src/PowerSharp/Agent/Literals/LiteralErrors.cs
- Done when: Each failure maps to PSA0401–PSA0410 with the JSON Pointer of the value, `expected` from the grammar, and `hint`; unknown color names get up to three suggestions by edit distance over preset tokens, scheme names and aliases.
- Tests: tests/PowerSharp.Tests/Agent/Literals/LiteralErrorTests.cs asserts the code, pointer, expected and hint for one failing input per code, including "cornflowerblu" suggesting `cornflowerBlue`.

#### T04.10.05 — JSON converters and primitives schema

- Status: done
- Estimate: M
- Depends on: T04.10.03, S38.10
- Spec: IR-CORE-005, FR-CORE-320, FR-CORE-321
- Files: src/PowerSharp.Primitives/Serialization/UnitJsonConverters.cs, src/PowerSharp.Primitives/Serialization/ColorSpecJsonConverter.cs, src/PowerSharp/Agent/Schemas/powersharp.primitives.schema.json
- Done when: AOT-safe `JsonConverter`s read literals and write canonical forms for `Length`, `Angle`, `Ratio`, `ColorSpec` and `ColorTransform`; the schema file defines `$defs` `length`, `angle`, `ratio`, `color` and `colorTransform`, is versioned, embedded and published with the operation schemas.
- Tests: tests/PowerSharp.Tests/Agent/Schemas/PrimitivesSchemaTests.cs validates 200 valid and 200 invalid literals against the schema and checks agreement with the parsers.

#### T04.10.06 — DeckView value rendering

- Status: done
- Estimate: S
- Depends on: T04.10.03, T38.02.05, T38.02.08
- Spec: FR-CORE-327, FR-CORE-329
- Files: src/PowerSharp/Agent/View/ValueRendering.cs
- Done when: Helpers render lengths, angles, ratios, insets and colors in the JSON and prompt-text forms of spec 04 §12.1, including resolved hex, optional `explain`, and the nearest theme slot when within ΔE 2.0 of an unreferenced slot.
- Tests: tests/PowerSharp.Tests/Agent/View/ValueRenderingTests.cs snapshot-tests each form at each detail level.

### S04.11 — Cross-RID determinism

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S04.03, T02.03.02, T02.03.03
- Spec: NFR-CORE-008, TR-CORE-007, FR-CORE-112, FR-CORE-197
- Story: As the owner of deterministic output, I want proof that every primitive computes the same bits on every platform, so that saved files never differ between servers.
- Acceptance criteria:
  1. A golden hash over 100,000 results matches on every Tier 1 and Tier 2 RID in CI.
  2. A mismatch names the first differing function and input.

#### T04.11.01 — Determinism vectors and golden hash

- Status: done
- Estimate: S
- Depends on: T04.03.08, T04.02.07
- Spec: TR-CORE-007, NFR-CORE-008
- Files: tests/PowerSharp.Primitives.Tests/Determinism/DeterminismVectors.cs, tests/PowerSharp.Primitives.Tests/Determinism/golden-hash.txt
- Done when: A seeded generator produces 100,000 inputs across conversions, transforms, resolution, HSL, contrast, CIEDE2000 and `DeterministicMath`; results are hashed with SHA-256 over their IEEE bit patterns and compared with the golden file; on mismatch the test bisects to the first differing result.
- Tests: The test itself on the developer RID; a deliberately perturbed result shows the bisection report.

#### T04.11.02 — CI determinism job

- Status: todo
- Estimate: S
- Depends on: T04.11.01
- Spec: TR-CORE-007
- Files: .github/workflows/ci.yml, .github/workflows/nightly.yml
- Done when: The determinism test runs on every Tier 1 RID per PR and on every Tier 2 RID nightly, and failures name the RID.
- Tests: CI run output recorded in the PR.

#### T04.11.03 — Accuracy audit of deterministic functions

- Status: done
- Estimate: S
- Depends on: T04.02.02
- Spec: FR-CORE-111, FR-CORE-112
- Files: tests/PowerSharp.Primitives.Tests/Numerics/AccuracyAuditTests.cs, tests/PowerSharp.Primitives.Tests/Numerics/BannedMathUsageTests.cs
- Done when: An arbitrary-precision reference confirms the 1-ULP bound on dense grids, and a metadata scan of `PowerSharp.Primitives` asserts no calls to `Math.Sin`, `Math.Cos`, `Math.Pow`, `Math.Exp`, `Math.Log`, `Math.Atan2` or their `MathF` versions from the units, geometry and color namespaces.
- Tests: The two test classes.

### S04.12 — Round-trip and schema conformance of colors and values

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.03, S36.05, S04.08
- Spec: TR-CORE-006, TR-CORE-010, TR-CORE-011
- Story: As a user saving decks, I want colors and values written back exactly as they were read, so that round-trips never change what PowerPoint shows.
- Acceptance criteria:
  1. The corpus scan reports no unexplained `Invalid` values.
  2. Color fixtures round-trip with zero semantic XML differences.
  3. All emitted values validate against the Transitional and Strict schemas.

#### T04.12.01 — Corpus scan of colors and simple types

- Status: done
- Estimate: M
- Depends on: T04.07.04, T36.02.04
- Spec: TR-CORE-006
- Files: tests/PowerSharp.Conformance/Primitives/ValueCorpusScan.cs
- Done when: The scan visits every part of the round-trip corpus, parses every color element and every attribute whose schema type is in spec 04 §5.3, and writes counts per (type, status); every `Invalid` result must come from a file tagged `malformed` in its manifest or the test fails.
- Tests: The scan itself in the nightly conformance run; a fixture corpus of three files in unit tests.

#### T04.12.02 — Color round-trip fixtures

- Status: done
- Estimate: S
- Depends on: T04.08.03, T36.03.03
- Spec: TR-CORE-010
- Files: tests/PowerSharp.Conformance/Primitives/ColorRoundTripTests.cs, tests/PowerSharp.Conformance/Primitives/Fixtures/colors-*.xml
- Done when: Fixtures cover every transform kind, alias tokens, unknown tokens, opaque children and attributes, and Strict syntax; each round-trips with zero semantic differences.
- Tests: The fixture tests.

#### T04.12.03 — Schema validity of emitted values

- Status: done
- Estimate: S
- Depends on: T04.08.04, T36.05.02
- Spec: TR-CORE-011
- Files: tests/PowerSharp.Conformance/Primitives/ValueSchemaTests.cs
- Done when: Writers' outputs for every simple type, including clamped values, validate against the ECMA-376-1:2016 Transitional and Strict schemas through the schema harness.
- Tests: The validation tests for both conformance classes.

### S04.13 — Fuzzing of codecs and literal parsers

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.06, S04.05
- Spec: TR-CORE-008, FR-CORE-340, FR-CORE-342
- Story: As a server operator, I want hostile attribute values and agent literals to be harmless, so that untrusted input cannot crash or stall a conversion.
- Acceptance criteria:
  1. Fuzz targets exist for every codec, the color resolver and every literal parser.
  2. Nightly fuzzing finds no exceptions, unset statuses or super-linear running times.

#### T04.13.01 — Fuzz targets for value codecs

- Status: todo
- Estimate: S
- Depends on: T04.05.08, T36.06.02
- Spec: TR-CORE-008, FR-CORE-340
- Files: fuzz/PowerSharp.Fuzz/Targets/ValueCodecTargets.cs, fuzz/seeds/values/
- Done when: One target per codec feeds UTF-16 and UTF-8 inputs with the oracle "no exception, status set, output re-parses"; seeds include every corpus attribute value class.
- Tests: Each target runs 1,000,000 iterations in the fuzz smoke job without findings.

#### T04.13.02 — Fuzz targets for color resolution and literals

- Status: in-progress (color-resolution needs 650,000 more inputs)
- Estimate: S
- Depends on: T04.10.02, T36.06.02
- Spec: TR-CORE-008, FR-CORE-342
- Files: fuzz/PowerSharp.Fuzz/Targets/ColorTargets.cs, fuzz/PowerSharp.Fuzz/Targets/LiteralTargets.cs
- Done when: Targets build random specs (deep scheme chains, cycles, 10,000 transforms) against a fuzzed context, and random literal strings and JSON objects, with the oracle of TR-CORE-008 and a per-input step budget.
- Tests: Each target runs 1,000,000 iterations in the fuzz smoke job without findings.

#### T04.13.03 — Linear-time guards

- Status: done
- Estimate: S
- Depends on: T04.05.08, T04.10.02
- Spec: FR-CORE-340
- Files: tests/PowerSharp.Primitives.Tests/Values/LinearTimeTests.cs
- Done when: Adversarial inputs (long digit runs, long runs of '_x' prefixes, deeply nested transform calls) are parsed at sizes 1 KB, 10 KB and 100 KB, and the time ratio stays within 15× per 10× size step.
- Tests: The test class, run in the unit suite with generous absolute limits.

### S04.14 — Performance

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S04.05, S04.06, S04.03, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-CORE-001..010, TR-CORE-015
- Story: As a server developer, I want parsing, formatting and color resolution to be allocation-free and fast, so that large decks load and save quickly.
- Acceptance criteria:
  1. Benchmarks cover every NFR of chapter 04 and meet their budgets on the reference runner.
  2. Regressions above 10% raise alerts in the performance suite.

#### T04.14.01 — Codec and formatting benchmarks

- Status: done
- Estimate: S
- Depends on: T04.06.03
- Spec: NFR-CORE-001, NFR-CORE-002, NFR-CORE-009, TR-CORE-015
- Files: benchmarks/PowerSharp.Benchmarks/Primitives/ValueCodecBenchmarks.cs
- Done when: Benchmarks measure parse and format time and allocations for integers, coordinates, angles, percentages (both syntaxes), preset tokens from UTF-8 and doubles, and report against the NFR budgets.
- Tests: Benchmark run output stored as the baseline; CI compares with it.

#### T04.14.02 — Color and deterministic-math benchmarks

- Status: todo
- Estimate: S
- Depends on: T04.03.08, T04.02.02
- Spec: NFR-CORE-003, NFR-CORE-004, NFR-CORE-007
- Files: benchmarks/PowerSharp.Benchmarks/Primitives/ColorBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Primitives/DeterministicMathBenchmarks.cs
- Done when: Benchmarks measure scheme resolution with four transforms through a cached context, token lookups, and `DeterministicMath` against `Math` on x64 and arm64.
- Tests: Benchmark run output stored as the baseline.

#### T04.14.03 — Allocation and size gates

- Status: done
- Estimate: S
- Depends on: T04.14.01
- Spec: NFR-CORE-002, NFR-CORE-010
- Files: tests/PowerSharp.Primitives.Tests/Performance/AllocationGateTests.cs, eng/size-budgets.json
- Done when: Unit tests assert zero allocated bytes for every `TryFormat` path and for codec parsing; the build records the contribution of this chapter's namespaces to the assembly size and fails above 400 KB.
- Tests: The gate tests.

### S04.15 — Documentation and samples

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S04.03, S04.05, S05.01
- Spec: IR-CORE-002, IR-CORE-004, FR-CORE-343
- Story: As a developer using PowerSharp, I want clear guidance on units, rounding and colors, so that I use the value types correctly and understand diagnostics.
- Acceptance criteria:
  1. Conceptual articles explain units, precision and rounding, and the color model and resolution.
  2. Every PS04xx and PSA04xx code has a catalog entry with remediation text.
  3. Samples compile and run in CI.

#### T04.15.01 — Units and precision guide

- Status: done
- Estimate: S
- Depends on: T04.01.08
- Spec: IR-CORE-002
- Files: docs/articles/primitives/units.md
- Done when: The article explains EMU, angle and ratio precision, every conversion, rounding modes, `ToPagePoints`, and when to use `Rational`, with runnable snippets.
- Tests: Snippets compiled by the docs build.

#### T04.15.02 — Color model guide

- Status: done
- Estimate: S
- Depends on: T04.03.08
- Spec: IR-CORE-002
- Files: docs/articles/primitives/colors.md
- Done when: The article explains declared versus resolved colors, each model, the 28 transforms with examples, `Lighter`/`Darker`, resolution contexts, system colors and the literal grammar.
- Tests: Snippets compiled by the docs build.

#### T04.15.03 — Diagnostic and error catalog entries

- Status: done
- Estimate: S
- Depends on: T05.01.05
- Spec: FR-CORE-343
- Files: eng/diagnostics/registry.json
- Done when: Every PS04xx code of spec 04 §8 and every PSA04xx code of §12.3 is registered with name, severity, category, owning chapter, message template and remediation text.
- Tests: The registry validation of T05.01.06 passes with the new entries.

#### T04.15.04 — Samples

- Status: done
- Estimate: S
- Depends on: T04.15.02
- Spec: IR-CORE-002, IR-CORE-004
- Files: samples/Primitives/UnitsAndColors/Program.cs, samples/Primitives/UnitsAndColors/UnitsAndColors.csproj
- Done when: A sample converts units, builds and resolves colors with a simple context, prints contrast ratios, and parses agent literals; it runs in CI.
- Tests: CI runs the sample and compares its output with a stored transcript.
