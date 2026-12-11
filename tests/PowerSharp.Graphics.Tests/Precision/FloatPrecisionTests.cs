// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Precision;

/// <summary>
/// The float precision study of spec 03 (TR-DLS-007, IR-DLS-007, open question 1): places paths on a 56-inch page (4,032 pt, the
/// largest custom slide size) under eight nested transforms with rotations, scales between 0.01 and 100 and translations, and
/// measures the page-space error of the <see cref="float"/> pipeline against a <see cref="double"/> reference.
/// </summary>
/// <remarks>
/// <para>
/// The reference keeps every parameter, every matrix and every point in double precision. The pipelines under test store the
/// leaf path points and each of the eight matrices as <see cref="float"/>, exactly as a display list does (spec 03 section 2),
/// and differ in where the transforms are combined. The numbers recorded in <c>docs/rendering/float-precision.md</c> come from
/// this test; the assertions fail when the measured error of the pipeline that the library implements exceeds 1/64 device pixel
/// at 600 DPI, which would trigger the switch of path coordinates to double.
/// </para>
/// <para>
/// All random choices come from a seeded <see cref="Random"/> and all trigonometry from <see cref="DeterministicMath"/>, so the
/// measured numbers are the same on every platform and in every run.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DLS-007")]
[Requirement("IR-DLS-007")]
public sealed class FloatPrecisionTests
{
    /// <summary>The page edge: 56 inches in points.</summary>
    private const double PageEdge = 4032.0;

    /// <summary>The device resolution of the precision budget.</summary>
    private const double Dpi = 600.0;

    /// <summary>The budget of TR-DLS-007: 1/64 device pixel at 600 DPI, in points.</summary>
    private const double BudgetPoints = (1.0 / 64.0) * 72.0 / Dpi;

    private const int Trials = 2000;
    private const int Levels = 8;

    public TestContext TestContext { get; set; } = null!;

    // ---- Conversion of EMU to points (IR-DLS-007) ---------------------------------------------------------------------

    [TestMethod]
    public void EmuToPagePoints_RoundsOnceAndStaysWithinHalfAnUlpUpToFiftySixInches()
    {
        // 56 in = 51,206,400 EMU. Every conversion is the correctly rounded float of the exact quotient, so the error is at most
        // half an ulp of the result (2^-13 pt = 0.000122 pt at 4,032 pt, which is 1/68 device pixel at 600 DPI).
        double worst = 0;
        var random = new Random(70007);
        for (int i = 0; i < 200_000; i++)
        {
            long emu = i < 100_000 ? (51_206_400L * i / 100_000L) : (long)(random.NextDouble() * 51_206_400.0);
            float points = new Length(emu).ToPagePoints();
            double exact = emu / 12700.0;
            worst = Math.Max(worst, Math.Abs(points - exact));
            Assert.AreEqual((float)exact, points, "one rounding of the double quotient");
        }

        TestContext.WriteLine("EMU to points, worst error over 200,000 values up to 56 in: " + worst.ToString("R", CultureInfo.InvariantCulture) + " pt");
        Assert.IsLessThanOrEqualTo(Math.Pow(2.0, -13.0), worst);
    }

    // ---- The nested-transform study (TR-DLS-007) ------------------------------------------------------------------------

    [TestMethod]
    public void PointsOnA56InchPage_EightNestedTransforms_StayWithinOneSixtyFourthPixelAt600Dpi()
    {
        Study study = Run(seed: 20260101, cumulativeScaleLimit: 100.0, ScaleFamily.Free);
        TestContext.WriteLine("Points under eight nested transforms, cumulative scale within [0.01, 100], " + Trials.ToString(CultureInfo.InvariantCulture) + " trials:");
        study.Write(TestContext);

        // The pipeline the library implements: matrices composed in float as DisplayListBuilder.PushTransform does, points mapped in
        // double and rounded once (Flattener, PathTransform).
        Assert.IsLessThanOrEqualTo(BudgetPoints, study.Builder.Max, "builder pipeline (float composition)");

        // The floor for float storage: composition in double of the stored float matrices.
        Assert.IsLessThanOrEqualTo(BudgetPoints, study.DoubleComposition.Max, "double composition of stored matrices");
    }

    [TestMethod]
    public void PointsOnA56InchPage_WiderCumulativeScaleRange_IsReported()
    {
        // Informational: cumulative scales between 1e-4 and 1e4 are far outside real documents (a group nested eight deep that
        // shrinks content by four orders of magnitude). The number is recorded in the study and is not asserted against the budget.
        Study study = Run(seed: 20260102, cumulativeScaleLimit: 10_000.0, ScaleFamily.Free);
        TestContext.WriteLine("Points under eight nested transforms, cumulative scale within [1e-4, 1e4]:");
        study.Write(TestContext);
        Assert.IsGreaterThan(0.0, study.Builder.Max);
    }

    [TestMethod]
    public void PointsOnA56InchPage_AlternatingExtremeScales_StayWithinOneSixtyFourthPixelAt600Dpi()
    {
        // The adversarial nesting inside the allowed range: the scale alternates between 100 and 0.01, so the intermediate spaces
        // are 100 times larger and 100 times smaller than the page.
        Study high = Run(seed: 20260105, cumulativeScaleLimit: 100.0, ScaleFamily.AlternatingHighFirst);
        TestContext.WriteLine("Alternating scales 100, 0.01, 100, ... (cumulative 100, 1, 100, ...):");
        high.Write(TestContext);
        Study low = Run(seed: 20260106, cumulativeScaleLimit: 100.0, ScaleFamily.AlternatingLowFirst);
        TestContext.WriteLine("Alternating scales 0.01, 100, 0.01, ... (cumulative 0.01, 1, 0.01, ...):");
        low.Write(TestContext);

        Assert.IsLessThanOrEqualTo(BudgetPoints, high.Builder.Max, "alternating, high first");
        Assert.IsLessThanOrEqualTo(BudgetPoints, low.Builder.Max, "alternating, low first");
    }

    [TestMethod]
    public void PointsOnA56InchPage_DoublePathCoordinates_WouldNotRemoveTheDominantError()
    {
        // Open question 1 asks whether path coordinates should be double. The error that remains when the leaf points are exact
        // (double) but the eight matrices are the stored floats is the matrix-storage part of the error; it is compared with the
        // error of float points and float matrices.
        Study study = Run(seed: 20260101, cumulativeScaleLimit: 100.0, ScaleFamily.Free);
        TestContext.WriteLine("Exact leaf points with float matrices (double path coordinates): max " + study.DoubleLeaf.Max.ToString("R", CultureInfo.InvariantCulture) + " pt, p99 " + study.DoubleLeaf.Percentile(0.99).ToString("R", CultureInfo.InvariantCulture) + " pt");
        TestContext.WriteLine("Float leaf points with float matrices: max " + study.Storage.Max.ToString("R", CultureInfo.InvariantCulture) + " pt, p99 " + study.Storage.Percentile(0.99).ToString("R", CultureInfo.InvariantCulture) + " pt");
        // Double leaf points remove less than a tenth of the error: the matrices (above all their translations, which reach several
        // thousand points) are what limits the precision, and they stay float in the display list.
        Assert.IsGreaterThan(0.9 * study.Storage.Max, study.DoubleLeaf.Max);
    }

    [TestMethod]
    public void MatrixMultiply_OfSystemNumerics_EqualsStrictFloatArithmeticOnThisPlatform()
    {
        // DisplayListBuilder.PushTransform composes with Matrix3x2.Multiply. If a platform's implementation fused multiply and add,
        // the composed matrices (and with them the page-space points) would differ in the last bit from other platforms; this test
        // fails on such a platform.
        var random = new Random(31337);
        for (int i = 0; i < 20000; i++)
        {
            Matrix3x2 a = RandomMatrix(random);
            Matrix3x2 b = RandomMatrix(random);
            var actual = Matrix3x2.Multiply(a, b);
            var expected = new Matrix3x2(
                (a.M11 * b.M11) + (a.M12 * b.M21),
                (a.M11 * b.M12) + (a.M12 * b.M22),
                (a.M21 * b.M11) + (a.M22 * b.M21),
                (a.M21 * b.M12) + (a.M22 * b.M22),
                (a.M31 * b.M11) + (a.M32 * b.M21) + b.M31,
                (a.M31 * b.M12) + (a.M32 * b.M22) + b.M32);
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expected.M11), BitConverter.SingleToInt32Bits(actual.M11), "M11");
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expected.M12), BitConverter.SingleToInt32Bits(actual.M12), "M12");
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expected.M21), BitConverter.SingleToInt32Bits(actual.M21), "M21");
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expected.M22), BitConverter.SingleToInt32Bits(actual.M22), "M22");
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expected.M31), BitConverter.SingleToInt32Bits(actual.M31), "M31");
            Assert.AreEqual(BitConverter.SingleToInt32Bits(expected.M32), BitConverter.SingleToInt32Bits(actual.M32), "M32");
        }
    }
    // ---- Curves, flattening and bounds ------------------------------------------------------------------------------------

    [TestMethod]
    public void FlattenedCurvesAndBounds_UnderEightNestedTransforms_StayWithinOneSixtyFourthPixelAt600Dpi()
    {
        var random = new Random(20260104);
        var boundsError = new Stats();
        var flattenError = new Stats();
        for (int trial = 0; trial < 300; trial++)
        {
            var chain = Chain.Random(random, 100.0, ScaleFamily.Free);
            double[] leaf = [.. RandomLeaf(random, 900.0 / chain.NetScale, 8)];
            chain.CenterOnPage(leaf);
            Path path = ToPath(leaf);
            Matrix3x2 composed = chain.BuilderMatrix();

            // Bounds: the float bounds of the transformed path against the extent of the densely sampled exact curves.
            RectangleF bounds = PathBounds.Compute(path, composed);
            (double minX, double minY, double maxX, double maxY) = ReferenceExtent(chain, leaf);
            boundsError.Add(Math.Max(Math.Max(Math.Abs(bounds.Left - minX), Math.Abs(bounds.Top - minY)), Math.Max(Math.Abs(bounds.Right - maxX), Math.Abs(bounds.Bottom - maxY))));

            // Flattening in target space: each vertex against the exact curve point at the parameter i/n that Wang's formula uses.
            ReadOnlySpan<Vector2> control = PathTransform.Transform(path, composed).Points;
            int[] segments =
            [
                Flattener.CubicSegmentCount(control[0], control[1], control[2], control[3], 0.1f),
                Flattener.CubicSegmentCount(control[3], control[4], control[5], control[6], 0.1f),
            ];
            var points = new ArrayBufferWriter<Vector2>();
            Flattener.Flatten(path, composed, 0.1f, points, new ArrayBufferWriter<FlatSubpath>());
            ReadOnlySpan<Vector2> written = points.WrittenSpan;
            double worst = 0;
            int index = 0;
            for (int curve = 0; curve < 2; curve++)
            {
                for (int i = 1; i <= segments[curve]; i++)
                {
                    (double x, double y) = chain.ReferenceCubic(leaf, curve, i / (double)segments[curve]);
                    worst = Math.Max(worst, Distance(written[index + i], x, y));
                }

                index += segments[curve];
            }

            flattenError.Add(worst);
        }

        TestContext.WriteLine("Curve bounds error (pt): max " + boundsError.Max.ToString("R", CultureInfo.InvariantCulture) + ", p99 " + boundsError.Percentile(0.99).ToString("R", CultureInfo.InvariantCulture));
        TestContext.WriteLine("Flattened vertex error against the exact curve point at the same parameter (pt): max " + flattenError.Max.ToString("R", CultureInfo.InvariantCulture) + ", p99 " + flattenError.Percentile(0.99).ToString("R", CultureInfo.InvariantCulture));
        Assert.IsLessThanOrEqualTo(BudgetPoints, boundsError.Max, "bounds");
        Assert.IsLessThanOrEqualTo(BudgetPoints, flattenError.Max, "flattened vertices");
    }

    // ---- Implementation ---------------------------------------------------------------------------------------------------

    private static Study Run(int seed, double cumulativeScaleLimit, ScaleFamily family)
    {
        var random = new Random(seed);
        var builder = new Stats();
        var doubleComposition = new Stats();
        var perLevel = new Stats();
        var storage = new Stats();
        var doubleLeaf = new Stats();
        for (int trial = 0; trial < Trials; trial++)
        {
            var chain = Chain.Random(random, cumulativeScaleLimit, family);
            double[] leaf = [.. RandomLeaf(random, 900.0 / chain.NetScale, 8)];
            chain.CenterOnPage(leaf);

            Path path = ToPath(leaf);
            Path viaBuilder = PathTransform.Transform(path, chain.BuilderMatrix());
            Path viaDouble = PathTransform.Transform(path, chain.DoubleCompositionMatrix());
            ReadOnlySpan<Vector2> a = viaBuilder.Points;
            ReadOnlySpan<Vector2> b = viaDouble.Points;
            ReadOnlySpan<Vector2> source = path.Points;
            double worstBuilder = 0;
            double worstDouble = 0;
            double worstPerLevel = 0;
            double worstStorage = 0;
            double worstDoubleLeaf = 0;
            for (int i = 0; i < source.Length; i++)
            {
                (double rx, double ry) = chain.Reference(leaf[2 * i], leaf[(2 * i) + 1]);
                (double ex, double ey) = chain.StoredExact(source[i]);
                worstBuilder = Math.Max(worstBuilder, Distance(a[i], rx, ry));
                worstDouble = Math.Max(worstDouble, Distance(b[i], rx, ry));
                worstPerLevel = Math.Max(worstPerLevel, Distance(chain.PerLevelFloat(source[i]), rx, ry));
                worstStorage = Math.Max(worstStorage, Math.Sqrt(((ex - rx) * (ex - rx)) + ((ey - ry) * (ey - ry))));
                (double dx, double dy) = chain.StoredExact(leaf[2 * i], leaf[(2 * i) + 1]);
                worstDoubleLeaf = Math.Max(worstDoubleLeaf, Math.Sqrt(((dx - rx) * (dx - rx)) + ((dy - ry) * (dy - ry))));
            }

            builder.Add(worstBuilder);
            doubleComposition.Add(worstDouble);
            perLevel.Add(worstPerLevel);
            storage.Add(worstStorage);
            doubleLeaf.Add(worstDoubleLeaf);
        }

        return new Study(builder, doubleComposition, perLevel, storage, doubleLeaf);
    }

    private static double Distance(Vector2 p, double x, double y)
    {
        double dx = p.X - x;
        double dy = p.Y - y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static IEnumerable<double> RandomLeaf(Random random, double range, int pointCount)
    {
        for (int i = 0; i < pointCount; i++)
        {
            yield return ((random.NextDouble() * 2.0) - 1.0) * range;
            yield return ((random.NextDouble() * 2.0) - 1.0) * range;
        }
    }

    // One subpath: M p0, C p1 p2 p3, C p4 p5 p6, L p7.
    private static Path ToPath(double[] leaf)
    {
        var builder = new PathBuilder();
        builder.MoveTo(LeafPoint(leaf, 0));
        builder.CubicTo(LeafPoint(leaf, 1), LeafPoint(leaf, 2), LeafPoint(leaf, 3));
        builder.CubicTo(LeafPoint(leaf, 4), LeafPoint(leaf, 5), LeafPoint(leaf, 6));
        builder.LineTo(LeafPoint(leaf, 7));
        return builder.ToPath();
    }

    private static Vector2 LeafPoint(double[] leaf, int index)
    {
        return new Vector2((float)leaf[2 * index], (float)leaf[(2 * index) + 1]);
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) ReferenceExtent(Chain chain, double[] leaf)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        for (int curve = 0; curve < 2; curve++)
        {
            for (int i = 0; i <= 20000; i++)
            {
                (double x, double y) = chain.ReferenceCubic(leaf, curve, i / 20000.0);
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        (double lx, double ly) = chain.Reference(leaf[14], leaf[15]);
        return (Math.Min(minX, lx), Math.Min(minY, ly), Math.Max(maxX, lx), Math.Max(maxY, ly));
    }

    /// <summary>Maxima and percentiles of one error measure over the trials.</summary>
    private sealed class Stats
    {
        private readonly List<double> _values = [];

        public double Max { get; private set; }

        public void Add(double value)
        {
            _values.Add(value);
            Max = Math.Max(Max, value);
        }

        public double Percentile(double fraction)
        {
            double[] sorted = [.. _values];
            Array.Sort(sorted);
            return sorted[(int)Math.Min(sorted.Length - 1, Math.Floor(fraction * sorted.Length))];
        }
    }

    private sealed record Study(Stats Builder, Stats DoubleComposition, Stats PerLevelFloat, Stats Storage, Stats DoubleLeaf)
    {
        public void Write(TestContext context)
        {
            Line(context, "float composition as DisplayListBuilder (builder)", Builder);
            Line(context, "double composition of stored float matrices", DoubleComposition);
            Line(context, "per-level float point transformation (naive)", PerLevelFloat);
            Line(context, "float points and matrices, mapped exactly in double (storage floor)", Storage);
            Line(context, "double points, float matrices, mapped exactly in double (matrix storage only)", DoubleLeaf);
        }

        private static void Line(TestContext context, string name, Stats stats)
        {
            context.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  {name}: max {stats.Max:R} pt = {stats.Max * Dpi / 72.0:R} px at 600 DPI (p99 {stats.Percentile(0.99):R} pt); budget {BudgetPoints:R} pt"));
        }
    }

    private enum ScaleFamily
    {
        /// <summary>Each scale log-uniform in [0.01, 100] with the cumulative scale kept within the limit.</summary>
        Free,

        /// <summary>The scales alternate 100, 0.01, 100, ...</summary>
        AlternatingHighFirst,

        /// <summary>The scales alternate 0.01, 100, 0.01, ...</summary>
        AlternatingLowFirst,
    }

    private static Matrix3x2 RandomMatrix(Random random)
    {
        float Next()
        {
            return (float)((random.NextDouble() * 2.0) - 1.0) * (float)DeterministicMath.Pow(10.0, (random.NextDouble() * 4.0) - 2.0);
        }

        return new Matrix3x2(Next(), Next(), Next(), Next(), Next() * 1000f, Next() * 1000f);
    }

    /// <summary>Eight nested transforms in double precision, with the float matrices that a display list would store for them.</summary>
    private sealed class Chain
    {
        private readonly double[] _sin = new double[Levels];
        private readonly double[] _cos = new double[Levels];
        private readonly double[] _scale = new double[Levels];
        private readonly double[] _tx = new double[Levels];
        private readonly double[] _ty = new double[Levels];

        public double NetScale { get; private set; } = 1.0;

        public static Chain Random(Random random, double cumulativeScaleLimit, ScaleFamily family)
        {
            var chain = new Chain();
            double cumulative = 1.0;
            for (int level = 0; level < Levels; level++)
            {
                double scale = family == ScaleFamily.Free ? 1.0 : (level % 2 == 0) == (family == ScaleFamily.AlternatingHighFirst) ? 100.0 : 0.01;
                while (family == ScaleFamily.Free)
                {
                    scale = DeterministicMath.Pow(10.0, (random.NextDouble() * 4.0) - 2.0);
                    if (cumulative * scale <= cumulativeScaleLimit && cumulative * scale >= 1.0 / cumulativeScaleLimit)
                    {
                        break;
                    }
                }

                // The page measured in the parent space of this level is PageEdge / cumulative units long; the child sits within a quarter of it.
                double reach = PageEdge / cumulative;
                double angle = (random.NextDouble() * 2.0 * Math.PI) - Math.PI;
                (chain._sin[level], chain._cos[level]) = DeterministicMath.SinCos(angle);
                chain._scale[level] = scale;
                chain._tx[level] = ((random.NextDouble() * 2.0) - 1.0) * 0.25 * reach;
                chain._ty[level] = ((random.NextDouble() * 2.0) - 1.0) * 0.25 * reach;
                cumulative *= scale;
            }

            chain.NetScale = cumulative;
            return chain;
        }

        /// <summary>Moves the content so that its centroid lies at the page center, by changing the outermost translation only.</summary>
        public void CenterOnPage(double[] leaf)
        {
            double sx = 0;
            double sy = 0;
            int count = leaf.Length / 2;
            for (int i = 0; i < count; i++)
            {
                (double x, double y) = Reference(leaf[2 * i], leaf[(2 * i) + 1]);
                sx += x;
                sy += y;
            }

            _tx[0] += (PageEdge / 2.0) - (sx / count);
            _ty[0] += (PageEdge / 2.0) - (sy / count);
        }

        /// <summary>The exact image of a leaf point: every matrix in double, no rounding to float anywhere.</summary>
        public (double X, double Y) Reference(double x, double y)
        {
            for (int level = Levels - 1; level >= 0; level--)
            {
                double sin = _sin[level];
                double cos = _cos[level];
                double s = _scale[level];
                double nx = (((x * cos) - (y * sin)) * s) + _tx[level];
                double ny = (((x * sin) + (y * cos)) * s) + _ty[level];
                x = nx;
                y = ny;
            }

            return (x, y);
        }

        /// <summary>The exact point of cubic number <paramref name="curve"/> (0 or 1) at parameter <paramref name="t"/>.</summary>
        public (double X, double Y) ReferenceCubic(double[] leaf, int curve, double t)
        {
            int first = curve == 0 ? 0 : 3;
            double u = 1.0 - t;
            double w0 = u * u * u;
            double w1 = 3.0 * u * u * t;
            double w2 = 3.0 * u * t * t;
            double w3 = t * t * t;
            double x = (w0 * leaf[2 * first]) + (w1 * leaf[2 * (first + 1)]) + (w2 * leaf[2 * (first + 2)]) + (w3 * leaf[2 * (first + 3)]);
            double y = (w0 * leaf[(2 * first) + 1]) + (w1 * leaf[(2 * (first + 1)) + 1]) + (w2 * leaf[(2 * (first + 2)) + 1]) + (w3 * leaf[(2 * (first + 3)) + 1]);
            return Reference(x, y);
        }

        /// <summary>The composed matrix as <c>DisplayListBuilder.PushTransform</c> computes it: each push multiplies in float.</summary>
        public Matrix3x2 BuilderMatrix()
        {
            Matrix3x2 composed = Matrix3x2.Identity;
            for (int level = 0; level < Levels; level++)
            {
                composed = Matrix3x2.Multiply(StoredMatrix(level), composed);
            }

            return composed;
        }

        /// <summary>The composed matrix when the stored float matrices are multiplied in double and rounded once.</summary>
        public Matrix3x2 DoubleCompositionMatrix()
        {
            return ComposeStored().ToFloat();
        }

        /// <summary>Applies the stored float matrices one after another to a float point, rounding to float at every step.</summary>
        public Vector2 PerLevelFloat(Vector2 point)
        {
            Vector2 p = point;
            for (int level = Levels - 1; level >= 0; level--)
            {
                p = Vector2.Transform(p, StoredMatrix(level));
            }

            return p;
        }

        /// <summary>The image of a float point under the stored float matrices, computed in double without further rounding: the least error that float storage of points and matrices allows.</summary>
        public (double X, double Y) StoredExact(Vector2 point)
        {
            return StoredExact(point.X, point.Y);
        }

        /// <summary>The image of a double point under the stored float matrices, computed in double: the error that remains when only the matrices are float.</summary>
        public (double X, double Y) StoredExact(double x, double y)
        {
            Affine64 composed = ComposeStored();
            return ((x * composed.M11) + (y * composed.M21) + composed.Dx, (x * composed.M12) + (y * composed.M22) + composed.Dy);
        }

        /// <summary>The float matrix of one level, rounded entry by entry as a display list stores it.</summary>
        private Matrix3x2 StoredMatrix(int level)
        {
            double sin = _sin[level];
            double cos = _cos[level];
            double s = _scale[level];
            return new Matrix3x2((float)(s * cos), (float)(s * sin), (float)(-s * sin), (float)(s * cos), (float)_tx[level], (float)_ty[level]);
        }

        private Affine64 ComposeStored()
        {
            Affine64 composed = Affine64.Identity;
            for (int level = 0; level < Levels; level++)
            {
                composed = Affine64.Multiply(Affine64.From(StoredMatrix(level)), composed);
            }

            return composed;
        }
    }

    /// <summary>A 3x2 matrix in double precision, row-vector convention.</summary>
    private readonly record struct Affine64(double M11, double M12, double M21, double M22, double Dx, double Dy)
    {
        public static Affine64 Identity => new(1, 0, 0, 1, 0, 0);

        public static Affine64 From(Matrix3x2 m)
        {
            return new Affine64(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);
        }

        /// <summary>Returns <c>first × second</c>: <paramref name="first"/> applies to a point before <paramref name="second"/> does.</summary>
        public static Affine64 Multiply(Affine64 first, Affine64 second)
        {
            return new Affine64(
                (first.M11 * second.M11) + (first.M12 * second.M21),
                (first.M11 * second.M12) + (first.M12 * second.M22),
                (first.M21 * second.M11) + (first.M22 * second.M21),
                (first.M21 * second.M12) + (first.M22 * second.M22),
                (first.Dx * second.M11) + (first.Dy * second.M21) + second.Dx,
                (first.Dx * second.M12) + (first.Dy * second.M22) + second.Dy);
        }

        public Matrix3x2 ToFloat()
        {
            return new Matrix3x2((float)M11, (float)M12, (float)M21, (float)M22, (float)Dx, (float)Dy);
        }
    }
}
