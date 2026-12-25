// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// Accuracy, special values, monotonicity and internals of the deterministic exponential, logarithm and power
/// (T04.02.02, FR-CORE-110, FR-CORE-111, FR-CORE-113). The reference is <see cref="HighPrecisionExp"/>, a BigInteger
/// implementation with at least 400 fraction bits; the bound is 1 ULP of the exact result (FR-CORE-111).
/// </summary>
// Its tests use every processor themselves; beside them, small tests of other classes got none for ten seconds.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-110")]
[Requirement("FR-CORE-111")]
[Requirement("FR-CORE-113")]
public sealed class DeterministicExpTests
{
    private const double MaxUlps = 1.0;
    private const int RandomCount = 1_000_000;
    private const int Partitions = 32;
    private const double SmallestNormal = 2.2250738585072014E-308;
    public TestContext TestContext { get; set; } = null!;

    // ---- Accuracy ---------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Exp_OneMillionRandomArguments_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        ulong seed = (ulong)TestRandom.Create().NextInt64();
        Accuracy accuracy = RunPartitioned(seed, (rng, i, local) => CheckExp(ExpTestInputs.RandomExpArgument(rng, i), local));
        Report("Exp random", accuracy);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Exp_EdgeArguments_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        List<double> edges = ExpTestInputs.EdgeExpArguments();
        Assert.IsGreaterThanOrEqualTo(10_000, edges.Count);
        Accuracy accuracy = RunList(edges, CheckExp);
        Report($"Exp edges ({edges.Count})", accuracy);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Log_OneMillionRandomArguments_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        ulong seed = (ulong)TestRandom.Create().NextInt64();
        Accuracy accuracy = RunPartitioned(seed, (rng, i, local) => CheckLog(ExpTestInputs.RandomLogArgument(rng, i), local));
        Report("Log random", accuracy);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Log_EdgeArguments_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        List<double> edges = ExpTestInputs.EdgeLogArguments();
        Assert.IsGreaterThanOrEqualTo(10_000, edges.Count);
        Accuracy accuracy = RunList(edges, CheckLog);
        Report($"Log edges ({edges.Count})", accuracy);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Log_DenseGridOfTheUnitInterval_IsWithinOneUlpOfTheHighPrecisionReference()
    {
        const int Steps = 1 << 20;
        List<double> grid = new(Steps);
        for (int i = 1; i <= Steps; i++)
        {
            grid.Add(i / (double)Steps);
        }

        Accuracy accuracy = RunList(grid, CheckLog);
        Report($"Log grid of (0, 1] ({grid.Count})", accuracy);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Pow_OneMillionRandomPairs_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        ulong seed = (ulong)TestRandom.Create().NextInt64();
        Accuracy accuracy = RunPartitioned(seed, (rng, i, local) =>
        {
            (double x, double y) = ExpTestInputs.RandomPowPair(rng, i);
            CheckPow(x, y, local);
        });
        Report("Pow random", accuracy);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Pow_EdgePairs_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        List<(double X, double Y)> pairs = ExpTestInputs.EdgePowPairs();
        Assert.IsGreaterThanOrEqualTo(10_000, pairs.Count);
        Accuracy accuracy = RunList(pairs, (pair, local) => CheckPow(pair.X, pair.Y, local));
        Report($"Pow edges ({pairs.Count})", accuracy);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Pow_SrgbAndCielabExponents_DenseGridsOfTheUnitInterval_AreWithinOneUlp()
    {
        // x^2.4 (sRGB decode), x^(1/2.4) (sRGB encode) and x^(1/3) (CIELAB) on a dense grid of [0, 1], plus the exact
        // decode argument (c + 0.055) / 1.055 of every 16-bit component value (spec 04 section 6.5).
        const int Steps = 1 << 18;
        List<(double X, double Y)> pairs = [];
        foreach (double y in new[] { 2.4, 1.0 / 2.4, 1.0 / 3.0 })
        {
            for (int i = 1; i <= Steps; i++)
            {
                pairs.Add((i / (double)Steps, y));
            }
        }

        for (int c = 0; c <= 65535; c++)
        {
            pairs.Add((((c / 65535.0) + 0.055) / 1.055, 2.4));
        }

        Accuracy accuracy = RunList(pairs, (pair, local) => CheckPow(pair.X, pair.Y, local));
        Report($"Pow sRGB/CIELAB grids ({pairs.Count})", accuracy);
    }

    // ---- Monotonicity and consistency -------------------------------------------------------------------------

    [TestMethod]
    public void Pow_ColorExponents_AreMonotonicOnTheUnitInterval()
    {
        foreach (double y in new[] { 2.4, 1.0 / 2.4, 1.0 / 3.0 })
        {
            // A dense grid of [0, 1].
            const int Steps = 1 << 19;
            double previous = DeterministicMath.Pow(0.0, y);
            for (int i = 1; i <= Steps; i++)
            {
                double x = i / (double)Steps;
                double value = DeterministicMath.Pow(x, y);
                Assert.IsGreaterThanOrEqualTo(previous, value, string.Create(CultureInfo.InvariantCulture, $"pow({x:R}, {y:R}) is below the previous grid value"));
                previous = value;
            }

            Assert.AreEqual(1.0, previous);

            // Runs of consecutive doubles, where a non-monotonic rounding would show.
            foreach (double start in new[] { 1e-300, 1e-10, 0.0031308, 0.04045, 0.0521327014218009, 0.008856, 0.25, 0.5, 0.75, 0.999 })
            {
                double x = start;
                previous = DeterministicMath.Pow(x, y);
                for (int i = 0; i < 20_000; i++)
                {
                    x = Math.BitIncrement(x);
                    double value = DeterministicMath.Pow(x, y);
                    Assert.IsGreaterThanOrEqualTo(previous, value, string.Create(CultureInfo.InvariantCulture, $"pow({x:R}, {y:R}) is below pow of the previous double"));
                    previous = value;
                }
            }
        }
    }

    [TestMethod]
    public void ExpAndLog_AreMonotonicOverRunsOfConsecutiveDoubles()
    {
        foreach (double start in new[] { -745.2, -708.4, -1.0, -1e-10, 0.0, 1e-300, 0.5, 1.0, 2.0, 709.7 })
        {
            double x = start;
            double previous = DeterministicMath.Exp(x);
            for (int i = 0; i < 10_000; i++)
            {
                x = Math.BitIncrement(x);
                double value = DeterministicMath.Exp(x);
                Assert.IsGreaterThanOrEqualTo(previous, value, string.Create(CultureInfo.InvariantCulture, $"exp({x:R})"));
                previous = value;
            }
        }

        foreach (double start in new[] { double.Epsilon, 1e-300, 0.70507, 0.99, 0.9999999999999, 1.0, 1.4101, 2.0, 1e300 })
        {
            double x = start;
            double previous = DeterministicMath.Log(x);
            for (int i = 0; i < 10_000; i++)
            {
                x = Math.BitIncrement(x);
                double value = DeterministicMath.Log(x);
                Assert.IsGreaterThanOrEqualTo(previous, value, string.Create(CultureInfo.InvariantCulture, $"log({x:R})"));
                previous = value;
            }
        }
    }

    [TestMethod]
    public void Pow_IntegerPowersWithRepresentableResults_AreExact()
    {
        for (int b = 2; b <= 100; b++)
        {
            BigInteger power = BigInteger.One;
            for (int n = 0; n <= 64; n++)
            {
                if (power > (BigInteger.One << 53))
                {
                    break;
                }

                Assert.AreEqual((double)power, DeterministicMath.Pow(b, n), $"{b}^{n}");
                Assert.AreEqual(n % 2 == 0 ? (double)power : -(double)power, DeterministicMath.Pow(-b, n), $"(-{b})^{n}");
                power *= b;
            }
        }

        for (int e = -1074; e <= 1023; e++)
        {
            Assert.AreEqual(Math.ScaleB(1.0, e), DeterministicMath.Pow(2.0, e), $"2^{e}");
            Assert.AreEqual(Math.ScaleB(1.0, e), DeterministicMath.Pow(0.5, -e), $"0.5^{-e}");
        }

        Assert.AreEqual(2.0, DeterministicMath.Pow(4.0, 0.5));
        Assert.AreEqual(0.5, DeterministicMath.Pow(0.25, 0.5));
        Assert.AreEqual(2.0, DeterministicMath.Pow(8.0, 1.0 / 3.0));
        Assert.AreEqual(1.0, DeterministicMath.Exp(0.0));
        Assert.AreEqual(1.0, DeterministicMath.Exp(-0.0));
        AssertBits(0.0, DeterministicMath.Log(1.0));
    }

    [TestMethod]
    public void Pow_ExponentOneAndOneHalf_AgreeWithTheIdentityAndTheCorrectlyRoundedSquareRoot()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 100_000; i++)
        {
            double x = Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(2044) - 1021);
            Assert.AreEqual(x, DeterministicMath.Pow(x, 1.0), $"x = {x:R}");

            // Math.Sqrt is correctly rounded (IEEE 754), so a 1-ULP pow differs from it by at most one step.
            double root = Math.Sqrt(x);
            double pow = DeterministicMath.Pow(x, 0.5);
            Assert.IsTrue(pow == root || pow == Math.BitIncrement(root) || pow == Math.BitDecrement(root), $"x = {x:R}: pow {pow:R}, sqrt {root:R}");
        }
    }

    [TestMethod]
    public void Pow_NegativeBaseWithIntegerExponent_HasTheMagnitudeOfThePositiveBaseAndTheSignOfOddPowers()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 100_000; i++)
        {
            double x = rng.NextUnit() * 100.0;
            double y = i % 3 == 0 ? rng.NextInt(2001) - 1000 : Math.ScaleB(1.0, 53 + rng.NextInt(100)) * (rng.NextBool() ? 1 : -1);
            if (x == 0.0)
            {
                continue;
            }

            double positive = DeterministicMath.Pow(x, y);
            double negative = DeterministicMath.Pow(-x, y);
            bool odd = DeterministicMath.IntegerKind(y) == DeterministicMath.OddInteger;
            AssertBits(odd ? -positive : positive, negative);
        }

        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(-8.0, 1.0 / 3.0)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(-2.0, 0.5)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(-2.0, 2.0000000000000004)));
        Assert.AreEqual(-8.0, DeterministicMath.Pow(-2.0, 3.0));
        Assert.AreEqual(-0.125, DeterministicMath.Pow(-2.0, -3.0));
        Assert.AreEqual(1.0, DeterministicMath.Pow(-1.0, 1e300));
        Assert.AreEqual(-1.0, DeterministicMath.Pow(-1.0, 9007199254740991.0));
        Assert.AreEqual(1.0, DeterministicMath.Pow(-1.0, -9007199254740992.0));
        Assert.AreEqual(double.PositiveInfinity, DeterministicMath.Pow(-2.0, 1e300));
        Assert.AreEqual(0.0, DeterministicMath.Pow(-2.0, -1e300));
        AssertBits(-0.0, DeterministicMath.Pow(-2.0, -1075.0 - 2.0));
        AssertBits(double.NegativeInfinity, DeterministicMath.Pow(-2.0, 1025.0));
    }

    [TestMethod]
    public void ExpAndLog_RoundTrip_ToAFewUlps()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 100_000; i++)
        {
            double x = rng.NextSigned() * 700.0;
            double back = DeterministicMath.Log(DeterministicMath.Exp(x));
            Assert.IsLessThanOrEqualTo(Math.Max(Math.Abs(x), 1.0) * 1e-15, Math.Abs(back - x), $"x = {x:R}");

            double v = Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(2000) - 1000);
            double again = DeterministicMath.Exp(DeterministicMath.Log(v));

            // The error of log v (half an ULP of up to 693) is magnified by e^(log v) = v.
            Assert.IsLessThanOrEqualTo(v * 2e-13, Math.Abs(again - v), $"v = {v:R}");
        }
    }

    [TestMethod]
    public void LogCore_DoubleDoubleResult_HasARelativeErrorBelowTwoToTheMinus66()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        double worst = 0.0;
        double worstX = 0.0;
        for (int i = 0; i < 20_000; i++)
        {
            double x = ExpTestInputs.RandomLogArgument(rng, i);
            if (x == 1.0)
            {
                continue;
            }

            double hi = DeterministicMath.LogCore(x, out double lo);
            BigInteger exact = HighPrecisionExp.Log(x);
            BigInteger approx = HighPrecisionTrig.ToFixed(hi, HighPrecisionExp.Bits) + HighPrecisionTrig.ToFixed(lo, HighPrecisionExp.Bits);
            double relative = (double)BigInteger.Abs(approx - exact) / (double)BigInteger.Abs(exact);
            if (relative > worst)
            {
                worst = relative;
                worstX = x;
            }

            Assert.AreEqual(hi, hi + lo, $"x = {x:R}: hi is not the rounded sum");
        }

        TestContext.WriteLine($"LogCore: max relative error 2^{Math.Log2(worst):F2} at {worstX:R}");
        Assert.IsLessThan(Math.ScaleB(1.0, -66), worst, $"x = {worstX:R}");
    }

    // ---- Special values ---------------------------------------------------------------------------------------

    [TestMethod]
    public void Exp_SpecialValues_FollowIeee754()
    {
        Assert.AreEqual(1.0, DeterministicMath.Exp(0.0));
        Assert.AreEqual(1.0, DeterministicMath.Exp(-0.0));
        Assert.AreEqual(double.PositiveInfinity, DeterministicMath.Exp(double.PositiveInfinity));
        AssertBits(0.0, DeterministicMath.Exp(double.NegativeInfinity));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Exp(double.NaN)));
        Assert.AreEqual(double.PositiveInfinity, DeterministicMath.Exp(ExpTestInputs.ExpOverflowThreshold + 1e-13));
        Assert.AreEqual(double.PositiveInfinity, DeterministicMath.Exp(709.79));
        Assert.AreEqual(double.PositiveInfinity, DeterministicMath.Exp(double.MaxValue));
        Assert.IsLessThan(double.PositiveInfinity, DeterministicMath.Exp(ExpTestInputs.ExpOverflowThreshold));
        AssertBits(0.0, DeterministicMath.Exp(-745.2));
        AssertBits(0.0, DeterministicMath.Exp(-double.MaxValue));
        Assert.AreEqual(double.Epsilon, DeterministicMath.Exp(ExpTestInputs.ExpUnderflowThreshold));
        Assert.AreEqual(1.0, DeterministicMath.Exp(double.Epsilon));
        Assert.AreEqual(1.0, DeterministicMath.Exp(-double.Epsilon));
    }

    [TestMethod]
    public void Log_SpecialValues_FollowIeee754()
    {
        Assert.AreEqual(double.NegativeInfinity, DeterministicMath.Log(0.0));
        Assert.AreEqual(double.NegativeInfinity, DeterministicMath.Log(-0.0));
        AssertBits(0.0, DeterministicMath.Log(1.0));
        Assert.AreEqual(double.PositiveInfinity, DeterministicMath.Log(double.PositiveInfinity));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Log(-1.0)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Log(-double.Epsilon)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Log(double.NegativeInfinity)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Log(double.NaN)));
        Assert.AreEqual(-744.4400719213812, DeterministicMath.Log(double.Epsilon));
        Assert.AreEqual(709.782712893384, DeterministicMath.Log(double.MaxValue));
    }

    [TestMethod]
    public void Pow_AllSpecialCombinationsOfIso9899AnnexF_AreAsSpecified()
    {
        double inf = double.PositiveInfinity;
        double nan = double.NaN;

        // pow(x, +-0) = 1 for any x, even NaN; pow(+1, y) = 1 for any y, even NaN.
        foreach (double x in new[] { 0.0, -0.0, 1.0, -1.0, 2.5, -2.5, inf, -inf, nan })
        {
            AssertBits(1.0, DeterministicMath.Pow(x, 0.0));
            AssertBits(1.0, DeterministicMath.Pow(x, -0.0));
            AssertBits(1.0, DeterministicMath.Pow(1.0, x));
        }

        // Other NaN operands.
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(nan, 1.0)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(nan, -inf)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(2.0, nan)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(-1.0, nan)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(0.0, nan)));

        // pow(+-0, y).
        AssertBits(inf, DeterministicMath.Pow(0.0, -3.0));
        AssertBits(-inf, DeterministicMath.Pow(-0.0, -3.0));
        AssertBits(inf, DeterministicMath.Pow(0.0, -2.0));
        AssertBits(inf, DeterministicMath.Pow(-0.0, -2.0));
        AssertBits(inf, DeterministicMath.Pow(-0.0, -0.5));
        AssertBits(inf, DeterministicMath.Pow(-0.0, -1e300));
        AssertBits(inf, DeterministicMath.Pow(0.0, -inf));
        AssertBits(inf, DeterministicMath.Pow(-0.0, -inf));
        AssertBits(0.0, DeterministicMath.Pow(0.0, 3.0));
        AssertBits(-0.0, DeterministicMath.Pow(-0.0, 3.0));
        AssertBits(0.0, DeterministicMath.Pow(-0.0, 2.0));
        AssertBits(0.0, DeterministicMath.Pow(-0.0, 0.5));
        AssertBits(0.0, DeterministicMath.Pow(-0.0, 1e300));
        AssertBits(0.0, DeterministicMath.Pow(0.0, inf));
        AssertBits(0.0, DeterministicMath.Pow(-0.0, inf));

        // pow(-1, +-inf) = 1.
        AssertBits(1.0, DeterministicMath.Pow(-1.0, inf));
        AssertBits(1.0, DeterministicMath.Pow(-1.0, -inf));

        // pow(x, +-inf).
        foreach (double x in new[] { 0.5, -0.5, double.Epsilon, -0.9999999999999999 })
        {
            AssertBits(inf, DeterministicMath.Pow(x, -inf));
            AssertBits(0.0, DeterministicMath.Pow(x, inf));
        }

        foreach (double x in new[] { 2.0, -2.0, 1.0000000000000002, -double.MaxValue, inf, -inf })
        {
            AssertBits(0.0, DeterministicMath.Pow(x, -inf));
            AssertBits(inf, DeterministicMath.Pow(x, inf));
        }

        // pow(-inf, y).
        AssertBits(-0.0, DeterministicMath.Pow(-inf, -3.0));
        AssertBits(0.0, DeterministicMath.Pow(-inf, -2.0));
        AssertBits(0.0, DeterministicMath.Pow(-inf, -0.5));
        AssertBits(-inf, DeterministicMath.Pow(-inf, 3.0));
        AssertBits(inf, DeterministicMath.Pow(-inf, 2.0));
        AssertBits(inf, DeterministicMath.Pow(-inf, 0.5));

        // pow(+inf, y).
        AssertBits(0.0, DeterministicMath.Pow(inf, -3.0));
        AssertBits(0.0, DeterministicMath.Pow(inf, -0.5));
        AssertBits(inf, DeterministicMath.Pow(inf, 3.0));
        AssertBits(inf, DeterministicMath.Pow(inf, 0.5));

        // Finite negative base with a finite non-integer exponent.
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(-2.0, 0.5)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(-double.Epsilon, 1.5)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Pow(-double.MaxValue, -0.25)));

        // Overflow and underflow keep the sign of odd powers of negative bases.
        AssertBits(inf, DeterministicMath.Pow(10.0, 400.0));
        AssertBits(-inf, DeterministicMath.Pow(-10.0, 401.0));
        AssertBits(0.0, DeterministicMath.Pow(10.0, -400.0));
        AssertBits(-0.0, DeterministicMath.Pow(-10.0, -401.0));
    }

    [TestMethod]
    public void IntegerKind_ClassifiesEveryExponentRange()
    {
        Assert.AreEqual(DeterministicMath.OddInteger, DeterministicMath.IntegerKind(1.0));
        Assert.AreEqual(DeterministicMath.OddInteger, DeterministicMath.IntegerKind(-3.0));
        Assert.AreEqual(DeterministicMath.EvenInteger, DeterministicMath.IntegerKind(2.0));
        Assert.AreEqual(DeterministicMath.EvenInteger, DeterministicMath.IntegerKind(-1024.0));
        Assert.AreEqual(DeterministicMath.OddInteger, DeterministicMath.IntegerKind(9007199254740991.0));
        Assert.AreEqual(DeterministicMath.EvenInteger, DeterministicMath.IntegerKind(9007199254740992.0));
        Assert.AreEqual(DeterministicMath.OddInteger, DeterministicMath.IntegerKind(4503599627370497.0));
        Assert.AreEqual(DeterministicMath.EvenInteger, DeterministicMath.IntegerKind(1e300));
        Assert.AreEqual(DeterministicMath.EvenInteger, DeterministicMath.IntegerKind(double.MaxValue));
        Assert.AreEqual(DeterministicMath.NotInteger, DeterministicMath.IntegerKind(0.5));
        Assert.AreEqual(DeterministicMath.NotInteger, DeterministicMath.IntegerKind(4503599627370495.5));
        Assert.AreEqual(DeterministicMath.NotInteger, DeterministicMath.IntegerKind(0.9999999999999999));
        Assert.AreEqual(DeterministicMath.NotInteger, DeterministicMath.IntegerKind(double.Epsilon));
        Assert.AreEqual(DeterministicMath.NotInteger, DeterministicMath.IntegerKind(-2.2250738585072014E-308));
        for (int k = -1000; k <= 1000; k++)
        {
            Assert.AreEqual(k % 2 == 0 ? DeterministicMath.EvenInteger : DeterministicMath.OddInteger, k == 0 ? DeterministicMath.EvenInteger : DeterministicMath.IntegerKind(k), $"k = {k}");
            Assert.AreEqual(DeterministicMath.NotInteger, DeterministicMath.IntegerKind(k + 0.25), $"k = {k} + 0.25");
        }
    }

    [TestMethod]
    public void Functions_AllocateNothing()
    {
        double[] arguments = [0.3, 2.0, -700.0, 709.5, -745.0, 1e-310, 1e300];
        double sink = 0;
        for (int i = 0; i < 100; i++)
        {
            foreach (double x in arguments)
            {
                sink += DeterministicMath.Exp(x) + DeterministicMath.Log(Math.Abs(x)) + DeterministicMath.Pow(Math.Abs(x), 0.75) + DeterministicMath.Pow(-x, 2.0);
            }
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20_000; i++)
        {
            foreach (double x in arguments)
            {
                sink += DeterministicMath.Exp(x) + DeterministicMath.Log(Math.Abs(x)) + DeterministicMath.Pow(Math.Abs(x), 0.75) + DeterministicMath.Pow(-x, 2.0);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(0L, after - before);
        Assert.IsFalse(double.IsNaN(sink));
    }

    // ---- Tables and constants ---------------------------------------------------------------------------------

    [TestMethod]
    public void ExpTable_HoldsTwoToTheJOver128AsDoubleDoubles()
    {
        ReadOnlySpan<double> hi = DeterministicMath.ExpTableHi;
        ReadOnlySpan<double> lo = DeterministicMath.ExpTableLo;
        Assert.AreEqual(128, hi.Length);
        Assert.AreEqual(128, lo.Length);
        Assert.AreEqual(1.0, hi[0]);
        Assert.AreEqual(0.0, lo[0]);
        for (int j = 0; j < 128; j++)
        {
            HighPrecisionExp.ExpWork((HighPrecisionExp.Ln2Fixed * j) >> 7, out BigInteger mantissa, out int exponent);
            BigInteger exact = mantissa << (HighPrecisionExp.WorkBits + exponent);
            BigInteger sum = HighPrecisionTrig.ToFixed(hi[j], HighPrecisionExp.WorkBits) + HighPrecisionTrig.ToFixed(lo[j], HighPrecisionExp.WorkBits);
            Assert.IsLessThan(BigInteger.One << (HighPrecisionExp.WorkBits - 105), BigInteger.Abs(sum - exact), $"j = {j}");
            Assert.AreEqual(hi[j], hi[j] + lo[j], $"j = {j}: hi must be the rounded sum");
            Assert.AreEqual(HighPrecisionExp.ToDouble(mantissa, exponent), hi[j], $"j = {j}: hi must be the nearest double");
        }
    }

    [TestMethod]
    public void LogTables_ReduceEveryIntervalBelowTwoToTheMinus8AndHoldMinusLogCAsDoubleDoubles()
    {
        ReadOnlySpan<double> c = DeterministicMath.LogInvC;
        ReadOnlySpan<double> hi = DeterministicMath.LogCHi;
        ReadOnlySpan<double> lo = DeterministicMath.LogCLo;
        Assert.AreEqual(128, c.Length);
        Assert.AreEqual(128, hi.Length);
        Assert.AreEqual(128, lo.Length);
        Assert.AreEqual(1.0, c[75]);
        Assert.AreEqual(0.0, hi[75]);
        Assert.AreEqual(0.0, lo[75]);
        Assert.AreEqual(1.0 - Math.ScaleB(1.0, -9), BitConverter.UInt64BitsToDouble(DeterministicMath.LogOffsetBits + (75UL << 45)), "interval 75 starts at 1 - 2^-9");
        Assert.AreEqual(1.0 + Math.ScaleB(1.0, -8), BitConverter.UInt64BitsToDouble(DeterministicMath.LogOffsetBits + (76UL << 45)), "interval 75 ends at 1 + 2^-8");
        for (int i = 0; i < 128; i++)
        {
            // r = z c - 1 at both ends of the interval [a, b), computed exactly.
            double a = BitConverter.UInt64BitsToDouble(DeterministicMath.LogOffsetBits + ((ulong)i << 45));
            double last = BitConverter.UInt64BitsToDouble(DeterministicMath.LogOffsetBits + ((ulong)(i + 1) << 45) - 1UL);
            foreach (double z in new[] { a, last })
            {
                BigInteger r = (HighPrecisionTrig.ToFixed(z, 1200) * HighPrecisionTrig.ToFixed(c[i], 1200)) - (BigInteger.One << 2400);
                Assert.IsLessThan(BigInteger.One << (2400 - 8), BigInteger.Abs(r), $"i = {i}, z = {z:R}");
            }

            // log(1/c) = -log(c) as a double-double.
            if (i != 75)
            {
                BigInteger exact = -HighPrecisionExp.Log(c[i]);
                BigInteger sum = HighPrecisionTrig.ToFixed(hi[i], HighPrecisionExp.Bits) + HighPrecisionTrig.ToFixed(lo[i], HighPrecisionExp.Bits);
                Assert.IsLessThan(BigInteger.Abs(exact), BigInteger.Abs(sum - exact) << 105, $"i = {i}: the error must be below 2^-105 relative");
                Assert.AreEqual(hi[i], hi[i] + lo[i], $"i = {i}: hi must be the rounded sum");
            }
        }
    }

    [TestMethod]
    public void SplitConstantsOfLn2_HaveTheDocumentedWidthsAndSumToLn2()
    {
        BigInteger ln2 = HighPrecisionExp.Ln2Fixed;
        int bits = HighPrecisionExp.WorkBits;

        // Ln2Hi has at most 42 significant bits and Ln2By128Hi at most 35.
        Assert.AreEqual(0UL, BitConverter.DoubleToUInt64Bits(DeterministicMath.Ln2Hi) & ((1UL << 11) - 1UL));
        Assert.AreEqual(0UL, BitConverter.DoubleToUInt64Bits(DeterministicMath.Ln2By128Hi) & ((1UL << 18) - 1UL));
        BigInteger sum = HighPrecisionTrig.ToFixed(DeterministicMath.Ln2Hi, bits) + HighPrecisionTrig.ToFixed(DeterministicMath.Ln2Lo, bits);
        Assert.IsLessThan(BigInteger.One << (bits - 95), BigInteger.Abs(sum - ln2));
        BigInteger sum128 = HighPrecisionTrig.ToFixed(DeterministicMath.Ln2By128Hi, bits) + HighPrecisionTrig.ToFixed(DeterministicMath.Ln2By128Lo, bits);
        Assert.IsLessThan(BigInteger.One << (bits - 95), BigInteger.Abs(sum128 - (ln2 >> 7)));

        // 128 / ln 2 is the nearest double.
        BigInteger inverse = (BigInteger.One << ((2 * bits) + 7)) / ln2;
        Assert.AreEqual(DeterministicMath.InvLn2By128, HighPrecisionExp.ToDouble(inverse, -bits));
    }

    [TestMethod]
    public void PolynomialCoefficients_AreTheRoundedTaylorCoefficients()
    {
        // e^r: 1/n!; log(1 + r): (-1)^(n+1) / n. IEEE division is correctly rounded, so 1.0 / d is the nearest double.
        (double Coefficient, int Denominator)[] coefficients =
        [
            (DeterministicMath.ExpC3, 6),
            (DeterministicMath.ExpC4, 24),
            (DeterministicMath.ExpC5, 120),
            (DeterministicMath.ExpC6, 720),
            (DeterministicMath.LogP3, 3),
            (DeterministicMath.LogP4, -4),
            (DeterministicMath.LogP5, 5),
            (DeterministicMath.LogP6, -6),
            (DeterministicMath.LogP7, 7),
            (DeterministicMath.LogP8, -8),
            (DeterministicMath.LogP9, 9),
        ];
        foreach ((double coefficient, int denominator) in coefficients)
        {
            AssertBits(1.0 / denominator, coefficient);
        }
    }

    [TestMethod]
    public void ScaleConstants_AreExactPowersOfTwo()
    {
        AssertBits(Math.ScaleB(1.0, 54), DeterministicMath.TwoTo54);
        AssertBits(Math.ScaleB(1.0, -64), DeterministicMath.TwoToMinus64);
        Assert.AreEqual(DeterministicMath.MinNormalBits, BitConverter.DoubleToUInt64Bits(2.2250738585072014E-308));
        Assert.AreEqual(0.705078125, BitConverter.UInt64BitsToDouble(DeterministicMath.LogOffsetBits));
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private static void AssertBits(double expected, double actual)
    {
        Assert.AreEqual(
            BitConverter.DoubleToInt64Bits(expected),
            BitConverter.DoubleToInt64Bits(actual),
            string.Create(CultureInfo.InvariantCulture, $"expected {expected:R} ({BitConverter.DoubleToInt64Bits(expected):X16}), actual {actual:R} ({BitConverter.DoubleToInt64Bits(actual):X16})"));
    }

    private void Report(string name, Accuracy accuracy)
    {
        TestContext.WriteLine($"{name}: max error {accuracy.Normal.Error:F4} ULP at {accuracy.Normal.Describe()}; subnormal results {accuracy.Subnormal.Error:F4} ULP at {accuracy.Subnormal.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, accuracy.Normal.Error, accuracy.Normal.Describe());
        Assert.IsLessThanOrEqualTo(MaxUlps, accuracy.Subnormal.Error, accuracy.Subnormal.Describe());
    }

    private static Accuracy RunPartitioned(ulong seed, Action<SplitMix64, int, Accuracy> check)
    {
        Accuracy total = new();
        Parallel.For(0, Partitions, partition =>
        {
            SplitMix64 rng = new(seed + ((ulong)partition * 0x1000193UL));
            Accuracy local = new();
            for (int i = 0; i < RandomCount / Partitions; i++)
            {
                check(rng, i, local);
            }

            total.Merge(local);
        });
        return total;
    }

    private static Accuracy RunList<T>(List<T> items, Action<T, Accuracy> check)
    {
        Accuracy total = new();
        Parallel.ForEach(items, () => new Accuracy(), (item, _, local) =>
        {
            check(item, local);
            return local;
        }, total.Merge);
        return total;
    }

    private static void CheckExp(double x, Accuracy accuracy)
    {
        double actual = DeterministicMath.Exp(x);
        HighPrecisionExp.Range range = HighPrecisionExp.Exp(x, out BigInteger mantissa, out int exponent);
        accuracy.Add(ErrorOf(actual, range, mantissa, exponent), actual, x, 0.0);
    }

    private static void CheckLog(double x, Accuracy accuracy)
    {
        double actual = DeterministicMath.Log(x);
        double error = HighPrecisionTrig.UlpError(actual, HighPrecisionExp.Log(x), HighPrecisionExp.Bits);
        accuracy.Add(error, actual, x, 0.0);
    }

    private static void CheckPow(double x, double y, Accuracy accuracy)
    {
        double actual = DeterministicMath.Pow(x, y);
        double magnitude = actual;
        double error;
        if (x < 0.0 && DeterministicMath.IntegerKind(y) == DeterministicMath.OddInteger)
        {
            // An odd power of a negative base is negative (or -0); compare its magnitude.
            magnitude = -actual;
        }

        if (double.IsNegative(magnitude))
        {
            error = double.PositiveInfinity;
        }
        else
        {
            HighPrecisionExp.Range range = HighPrecisionExp.Pow(x, y, out BigInteger mantissa, out int exponent);
            error = ErrorOf(magnitude, range, mantissa, exponent);
        }

        accuracy.Add(error, magnitude, x, y);
    }

    private static double ErrorOf(double actual, HighPrecisionExp.Range range, BigInteger mantissa, int exponent)
    {
        return range switch
        {
            HighPrecisionExp.Range.Overflow => double.IsPositiveInfinity(actual) ? 0.0 : double.PositiveInfinity,
            HighPrecisionExp.Range.Underflow => BitConverter.DoubleToInt64Bits(actual) == 0L ? 0.0 : double.PositiveInfinity,
            _ => HighPrecisionExp.UlpError(actual, mantissa, exponent),
        };
    }

    /// <summary>The worst errors of normal (or infinite or zero) results and of subnormal results.</summary>
    private sealed class Accuracy
    {
        private readonly Lock _lock = new();

        internal WorstCase Normal { get; } = new();

        internal WorstCase Subnormal { get; } = new();

        internal void Add(double error, double result, double x, double y)
        {
            double magnitude = Math.Abs(result);
            WorstCase target = magnitude > 0.0 && magnitude < SmallestNormal ? Subnormal : Normal;
            target.Add(error, x, y);
        }

        internal void Merge(Accuracy other)
        {
            lock (_lock)
            {
                Normal.Merge(other.Normal);
                Subnormal.Merge(other.Subnormal);
            }
        }
    }

    /// <summary>Tracks the largest error and the input that produced it.</summary>
    private sealed class WorstCase
    {
        private double _a;
        private double _b;

        internal double Error { get; private set; }

        internal void Add(double error, double a, double b)
        {
            if (error > Error || double.IsNaN(error))
            {
                Error = double.IsNaN(error) ? double.PositiveInfinity : error;
                _a = a;
                _b = b;
            }
        }

        internal void Merge(WorstCase other)
        {
            if (other.Error > Error)
            {
                Error = other.Error;
                _a = other._a;
                _b = other._b;
            }
        }

        internal string Describe()
        {
            return string.Create(CultureInfo.InvariantCulture, $"({_a:R}, {_b:R}) error {Error:F4} ULP");
        }
    }
}
