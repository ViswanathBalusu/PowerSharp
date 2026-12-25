# Determinism of geometry and paint evaluation

Applies to every library under `src`; the examples are of `PowerSharp.Graphics`: arc conversion, flattening, bounds, stroking, dashing, hit testing,
gradients and effect evaluators.
Requirement: FR-DLS-103 in [spec 03](../spec/03-display-list.md), tasks T03.03.08 and T03.03.09. The same page records the
float precision study that settles open question 1 of spec 03.

## 1. The rule

Every number that geometry and paint evaluation produce is bit-identical on every platform (Windows, Linux, macOS, x64 and arm64).
Two things make that true:

1. **Arithmetic.** `+ - * /` and `Math.Sqrt` are correctly rounded by IEEE 754, so they give the same bits everywhere as long as
   no code fuses a multiply and an add and the order of operations is fixed. The flattener, the bounds code and the transforms use
   `double` in a fixed order and convert to `float` once.
2. **Transcendental functions.** `Math.Sin`, `Math.Cos`, `Math.Atan2`, `Math.Pow` and the rest call the C runtime or a vector kernel
   of the host. Their last bit differs between operating systems, processors and runtime versions. Library code
   calls `PowerSharp.Primitives.Geometry.DeterministicMath` instead (spec 04, FR-CORE-110 to FR-CORE-113).

| Need | Call | Notes |
|---|---|---|
| sin, cos | `DeterministicMath.Sin`, `Cos`, `SinCos` | `SinCos` shares one argument reduction. |
| sin and cos of degrees | `DeterministicMath.SinCosDegrees`, `Angle.SinCos` | Exact at multiples of 90 degrees. |
| tan | `DeterministicMath.Tan` | |
| asin, atan, atan2 | `DeterministicMath.Asin`, `Atan`, `Atan2` | acos: `Atan2(Math.Sqrt((1 - x) * (1 + x)), x)` for finite x in [-1, 1]. |
| exp, log, log10, pow | `DeterministicMath.Exp`, `Log`, `Log10`, `Pow` | `Log10` is exact for a power of ten. log2: `Log(x) / Log(2.0)` in `double`. |
| cbrt, hypot | `DeterministicMath.Cbrt`, `Hypot` | `Cbrt` is exact for a cube. |
| square root | `Math.Sqrt`, `MathF.Sqrt` | Correctly rounded, allowed. |
| rotation matrix | `Affine.Rotation`, or `DeterministicMath.SinCos` and the `Matrix3x2` constructor | `Matrix3x2.CreateRotation` and `CreateSkew` use `MathF`. |

Functions that are exact stay allowed: `Math.Abs`, `Min`, `Max`, `Clamp`, `Sign`, `CopySign`, `Floor`, `Ceiling`, `Round`, `Truncate`,
`IEEERemainder`, `FusedMultiplyAdd`, `ILogB`, `ScaleB`, `BitIncrement`, `BitDecrement`, and the constants `Math.PI` and `Math.E`.

## 2. Enforcement

* `eng/BannedSymbols.Math.txt` lists the symbols that are not allowed in a library. `Directory.Build.props` passes it to
  `Microsoft.CodeAnalysis.BannedApiAnalyzers` through an `AdditionalFiles` item for every library, next to `eng/BannedSymbols.txt`. A use is RS0030, an error because warnings are errors.
* The file covers `Math` and `MathF`, the generic-math entry points of `double`, `float` and `Half` (`double.Atan2` and friends are
  public static in .NET 10), the vectorized `Sin`, `Cos`, `Exp`, `Log`, `SinCos` and `Hypot` of `Vector`, `Vector2/3/4` and
  `Vector64/128/256/512`, `Complex`, the `System.Numerics` factories that compute trigonometry inside (`Matrix3x2.CreateRotation`,
  `CreateSkew`, `Matrix4x4.CreateRotationX/Y/Z`, `CreateFromAxisAngle`, `CreatePerspectiveFieldOfView`, `Quaternion.CreateFromAxisAngle`,
  `Slerp` and others) and the generic-math interfaces `ITrigonometricFunctions<T>`, `IHyperbolicFunctions<T>`,
  `IExponentialFunctions<T>`, `ILogarithmicFunctions<T>`, `IPowerFunctions<T>` and `IRootFunctions<T>`.
* `tests/PowerSharp.Graphics.Tests/Determinism/BannedTranscendentalsTests.cs` checks by reflection that the file lists every
  transcendental method of those types (a new overload in a later runtime fails the test until it is added), that every entry
  resolves and has a reason, that no allowed function is listed and that every library gets the file.
* A justified exception is a local `#pragma warning disable RS0030` with the reason in a comment. There is no project-wide `NoWarn`.
* Adding a function: put it in `PowerSharp.Primitives` as a `DeterministicMath` member first (spec 04), then point the reason of the
  matching entry at it.

## 3. Content hashes

`tests/PowerSharp.Graphics.Tests/Determinism/GeometryHashTests.cs` computes four scenes from seeded inputs and compares the SHA-256
of the result bits with committed values:

| Scene | Content |
|---|---|
| arcs | 24 rotated ellipse arcs in center form (sweeps up to more than a full turn) and 16 endpoint-form arcs (all flag combinations, radii that are scaled up) |
| flatten | 40 seeded random paths with lines, quadratics and cubics, flattened at 0.1 under random rotation, scale and translation |
| bounds | 60 seeded random paths: bounds, bounds under a transform and the transformed path |
| gradients | linear and radial gradients (pad, reflect, repeat, focal circle, sRGB and linear-light interpolation, with and without a transform) at 374 sample points each |

The values were recorded on Windows x64. The test runs on every Tier 1 leg of the CI matrix, so a platform whose results differ in the last
bit fails with the hash it computed. After an intended change of an algorithm, check the new output and commit the hash from the
failure message. Stroking and dashing (T03.03.05, T03.03.06) and the rectangle and shape gradients (S03.04) join the scenes when they are
done.

## 4. Float precision on large pages (T03.03.08, TR-DLS-007)

Open question 1 of spec 03 asked whether path coordinates must be `double` on very large pages (custom slide sizes up to 56 inches,
4,032 pt). `tests/PowerSharp.Graphics.Tests/Precision/FloatPrecisionTests.cs` measures it.

**Method.** A path of two cubics and a line, with leaf coordinates that make the content about 1,800 pt wide on the page, sits under
eight nested transforms. Each transform has a random rotation, a scale between 0.01 and 100 and a translation of up to a quarter of the
page measured in its parent space; the outermost translation centers the content on the 4,032 pt page. The reference keeps everything
in `double`. The pipelines under test store the leaf points and each of the eight matrices as `float`, as a display list does.
2,000 seeded trials per family; the budget of TR-DLS-007 is 1/64 device pixel at 600 DPI, which is 0.001875 pt.

**Results** (maximum distance from the reference over all points and trials):

| Family | Pipeline | Max error (pt) | Max error (px at 600 DPI) |
|---|---|---|---|
| Cumulative scale in [0.01, 100] | Float matrices composed in float as `DisplayListBuilder.PushTransform` does, points mapped in double (library) | 0.001203 | 0.0100 |
| | Stored float matrices composed in double | 0.000778 | 0.0065 |
| | Eight float point transformations in a row | 0.001325 | 0.0110 |
| | Floor for float storage (float points and matrices, exact arithmetic) | 0.000855 | 0.0071 |
| | Exact (double) points, float matrices, exact arithmetic | 0.000855 | 0.0071 |
| Alternating scales 100, 0.01, ... | Library pipeline | 0.001334 | 0.0111 |
| Alternating scales 0.01, 100, ... | Library pipeline | 0.001474 | 0.0123 |
| Cumulative scale in [1e-4, 1e4] (not real documents) | Library pipeline | 0.001466 | 0.0122 |
| Flattened curve vertices against the exact curve point | Library pipeline | 0.001297 | 0.0108 |
| Tight bounds against the exact extent | Library pipeline | 0.001116 | 0.0093 |
| EMU to points up to 56 in (IR-DLS-007) | `Length.ToPagePoints` | 0.000122 | 0.0010 |

**Findings.**

* The worst case of every family is 0.001474 pt, 0.0123 device pixel, 79 percent of the budget. The test asserts the budget for the
  library pipeline in every family except the one outside real documents.
* The error is set by the float storage of the matrices, above all their translations, which reach several thousand points, and by
  the half unit in the last place of the result (0.000122 pt at 4,032 pt). Replacing the leaf points by `double` removes less than 10
  percent of it (0.000855 against 0.000855 pt), because the matrices stay `float`. Making only the path coordinates `double` therefore
  buys nothing; only double matrices as well would, and the budget does not need it.
* Mapping points in `double` and rounding once (`Flattener`, `PathTransform`) matters little here; composing the eight matrices in
  `double` instead of `float` lowers the maximum by about 35 percent. `DisplayListBuilder.CurrentTransform` composes in `float`
  with `Matrix3x2.Multiply`; backends that compose themselves should do it in `double`.
* The criterion of 1/64 pixel holds up to about 760 DPI on a 56-inch page. Above that
  the budget in points is smaller than the error.
* `Matrix3x2.Multiply` equals strict float arithmetic bit for bit on the test machine; a test fails on a platform whose
  implementation fuses the multiply and add.

**Decision.** Keep `float` for path coordinates, matrices and every display-list coordinate. Do not switch to `double`. Revisit if a
backend renders 56-inch pages above 760 DPI (then compose matrices in `double` first) or if the page size limit grows.
