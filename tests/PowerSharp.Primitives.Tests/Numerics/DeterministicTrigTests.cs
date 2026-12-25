// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// Accuracy, special values, symmetry and internals of the deterministic trigonometric functions (T04.02.01,
/// FR-CORE-110, FR-CORE-111, FR-CORE-113). The reference is <see cref="HighPrecisionTrig"/>, a BigInteger
/// implementation with at least 320 fraction bits; the bound is 1 ULP of the exact result (FR-CORE-111).
/// </summary>
// Its tests use every processor themselves; beside them, small tests of other classes got none for ten seconds.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-110")]
[Requirement("FR-CORE-111")]
[Requirement("FR-CORE-113")]
public sealed class DeterministicTrigTests
{
    private const double MaxUlps = 1.0;
    private const int RandomCount = 1_000_000;
    private const int Partitions = 32;
    public TestContext TestContext { get; set; } = null!;

    // ---- Accuracy ---------------------------------------------------------------------------------------------

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SinCos_OneMillionRandomArguments_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        ulong seed = (ulong)TestRandom.Create().NextInt64();
        WorstCase worstSin = new();
        WorstCase worstCos = new();
        Parallel.For(0, Partitions, partition =>
        {
            SplitMix64 rng = new(seed + ((ulong)partition * 0x1000193UL));
            WorstCase localSin = new();
            WorstCase localCos = new();
            for (int i = 0; i < RandomCount / Partitions; i++)
            {
                double x = TrigTestInputs.RandomArgument(rng, i);
                CheckSinCos(x, localSin, localCos);
            }

            worstSin.Merge(localSin);
            worstCos.Merge(localCos);
        });

        TestContext.WriteLine($"SinCos random: max sin error {worstSin.Error:F4} ULP at {worstSin.Describe()}; max cos error {worstCos.Error:F4} ULP at {worstCos.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, worstSin.Error, $"sin: {worstSin.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, worstCos.Error, $"cos: {worstCos.Describe()}");
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SinCos_EdgeArguments_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        List<double> edges = TrigTestInputs.EdgeArguments();
        Assert.IsGreaterThanOrEqualTo(10_000, edges.Count);
        WorstCase worstSin = new();
        WorstCase worstCos = new();
        Parallel.ForEach(edges, () => (Sin: new WorstCase(), Cos: new WorstCase()), (x, _, local) =>
        {
            CheckSinCos(x, local.Sin, local.Cos);
            return local;
        }, local =>
        {
            worstSin.Merge(local.Sin);
            worstCos.Merge(local.Cos);
        });

        TestContext.WriteLine($"SinCos edges ({edges.Count}): max sin error {worstSin.Error:F4} ULP at {worstSin.Describe()}; max cos error {worstCos.Error:F4} ULP at {worstCos.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, worstSin.Error, $"sin: {worstSin.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, worstCos.Error, $"cos: {worstCos.Describe()}");
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Tan_RandomAndEdgeArguments_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        ulong seed = (ulong)TestRandom.Create().NextInt64();
        List<double> edges = TrigTestInputs.EdgeArguments();
        WorstCase worst = new();
        Parallel.For(0, Partitions, partition =>
        {
            SplitMix64 rng = new(seed + ((ulong)partition * 0x1000193UL));
            WorstCase local = new();
            for (int i = 0; i < 20_000; i++)
            {
                CheckTan(TrigTestInputs.RandomArgument(rng, i), local);
            }

            for (int i = partition; i < edges.Count; i += Partitions)
            {
                CheckTan(edges[i], local);
            }

            worst.Merge(local);
        });

        TestContext.WriteLine($"Tan: max error {worst.Error:F4} ULP at {worst.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, worst.Error, worst.Describe());
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Atan2_OneMillionRandomPairs_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        ulong seed = (ulong)TestRandom.Create().NextInt64();
        WorstCase worst = new();
        Parallel.For(0, Partitions, partition =>
        {
            SplitMix64 rng = new(seed + ((ulong)partition * 0x1000193UL));
            WorstCase local = new();
            for (int i = 0; i < RandomCount / Partitions; i++)
            {
                (double y, double x) = TrigTestInputs.RandomPair(rng, i);
                CheckAtan2(y, x, local);
            }

            worst.Merge(local);
        });

        TestContext.WriteLine($"Atan2 random: max error {worst.Error:F4} ULP at {worst.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, worst.Error, worst.Describe());
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Atan2_EdgePairs_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        List<(double Y, double X)> pairs = TrigTestInputs.EdgePairs();
        Assert.IsGreaterThanOrEqualTo(10_000, pairs.Count);
        WorstCase worst = new();
        Parallel.ForEach(pairs, () => new WorstCase(), (pair, _, local) =>
        {
            CheckAtan2(pair.Y, pair.X, local);
            return local;
        }, worst.Merge);

        TestContext.WriteLine($"Atan2 edges ({pairs.Count}): max error {worst.Error:F4} ULP at {worst.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, worst.Error, worst.Describe());
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Atan_RandomArguments_AreWithinOneUlpOfTheHighPrecisionReference()
    {
        ulong seed = (ulong)TestRandom.Create().NextInt64();
        WorstCase worst = new();
        Parallel.For(0, Partitions, partition =>
        {
            SplitMix64 rng = new(seed + ((ulong)partition * 0x1000193UL));
            WorstCase local = new();
            for (int i = 0; i < 10_000; i++)
            {
                double x = TrigTestInputs.RandomArgument(rng, i);
                if (x == 0.0)
                {
                    continue;
                }

                double actual = DeterministicMath.Atan(x);
                BigInteger exact = HighPrecisionTrig.Atan2(x, 1.0, out int bits);
                local.Add(HighPrecisionTrig.UlpError(actual, exact, bits), x, 1.0);
            }

            worst.Merge(local);
        });

        TestContext.WriteLine($"Atan: max error {worst.Error:F4} ULP at {worst.Describe()}");
        Assert.IsLessThanOrEqualTo(MaxUlps, worst.Error, worst.Describe());
    }

    [TestMethod]
    public void SinCos_QuarterTurnMultiplesAsDoubles_AreWithinOneUlpOfTheExactValueOfThatDouble()
    {
        // A double multiple of pi/2 is not a multiple of pi/2, so sin(pi) is 1.22e-16 and not zero; exact results at
        // quarter turns are the job of Angle.SinCos (FR-CORE-044), which checks the integer units first.
        WorstCase worstSin = new();
        WorstCase worstCos = new();
        for (int k = -2880; k <= 2880; k++)
        {
            if (k == 0)
            {
                continue;
            }

            CheckSinCos(k * (Math.PI / 2), worstSin, worstCos);
        }

        Assert.IsLessThanOrEqualTo(MaxUlps, worstSin.Error, worstSin.Describe());
        Assert.IsLessThanOrEqualTo(MaxUlps, worstCos.Error, worstCos.Describe());
        (double sin, double cos) = DeterministicMath.SinCos(Math.PI);
        Assert.AreEqual(1.2246467991473532E-16, sin);
        Assert.AreEqual(-1.0, cos);
        (sin, cos) = DeterministicMath.SinCos(Math.PI / 2);
        Assert.AreEqual(1.0, sin);
        Assert.AreEqual(6.123233995736766E-17, cos);
    }

    // ---- Special values ---------------------------------------------------------------------------------------

    [TestMethod]
    public void SinCosFamily_SignedZero_KeepTheSignOfZeroAndCosineIsOne()
    {
        (double sin, double cos) = DeterministicMath.SinCos(0.0);
        AssertBits(0.0, sin);
        Assert.AreEqual(1.0, cos);
        (sin, cos) = DeterministicMath.SinCos(-0.0);
        AssertBits(-0.0, sin);
        Assert.AreEqual(1.0, cos);
        AssertBits(0.0, DeterministicMath.Sin(0.0));
        AssertBits(-0.0, DeterministicMath.Sin(-0.0));
        Assert.AreEqual(1.0, DeterministicMath.Cos(-0.0));
        AssertBits(0.0, DeterministicMath.Tan(0.0));
        AssertBits(-0.0, DeterministicMath.Tan(-0.0));
        AssertBits(0.0, DeterministicMath.Atan(0.0));
        AssertBits(-0.0, DeterministicMath.Atan(-0.0));
    }

    [TestMethod]
    public void SinCosFamily_NaNAndInfinities_ReturnNaN()
    {
        foreach (double x in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            (double sin, double cos) = DeterministicMath.SinCos(x);
            Assert.IsTrue(double.IsNaN(sin), $"sin({x})");
            Assert.IsTrue(double.IsNaN(cos), $"cos({x})");
            Assert.IsTrue(double.IsNaN(DeterministicMath.Sin(x)), $"Sin({x})");
            Assert.IsTrue(double.IsNaN(DeterministicMath.Cos(x)), $"Cos({x})");
            Assert.IsTrue(double.IsNaN(DeterministicMath.Tan(x)), $"Tan({x})");
        }
    }

    [TestMethod]
    public void SinCosFamily_TinyArguments_ReturnTheArgumentAndOne()
    {
        foreach (double x in new[] { double.Epsilon, 1e-300, 1e-20, 7.450580596923828E-09 })
        {
            foreach (double s in new[] { x, -x })
            {
                (double sin, double cos) = DeterministicMath.SinCos(s);
                Assert.AreEqual(s, sin);
                Assert.AreEqual(1.0, cos);
                Assert.AreEqual(s, DeterministicMath.Tan(s));
            }
        }
    }

    [TestMethod]
    public void Atan_Infinities_ReturnHalfPiRoundedToDouble()
    {
        Assert.AreEqual(Math.PI / 2, DeterministicMath.Atan(double.PositiveInfinity));
        Assert.AreEqual(-Math.PI / 2, DeterministicMath.Atan(double.NegativeInfinity));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Atan(double.NaN)));
        Assert.AreEqual(Math.PI / 4, DeterministicMath.Atan(1.0));
        Assert.AreEqual(-Math.PI / 4, DeterministicMath.Atan(-1.0));
    }

    [TestMethod]
    public void Atan2_AllSpecialCombinationsOfIso9899AnnexF_AreAsSpecified()
    {
        const double Pi = Math.PI;
        const double HalfPi = Math.PI / 2;
        const double QuarterPi = Math.PI / 4;
        const double ThreeQuarterPi = 2.356194490192345;
        double inf = double.PositiveInfinity;

        // atan2(+-0, x): +-0 for x > 0 or +0, +-pi for x < 0 or -0.
        AssertBits(0.0, DeterministicMath.Atan2(0.0, 0.0));
        AssertBits(-0.0, DeterministicMath.Atan2(-0.0, 0.0));
        AssertBits(Pi, DeterministicMath.Atan2(0.0, -0.0));
        AssertBits(-Pi, DeterministicMath.Atan2(-0.0, -0.0));
        AssertBits(Pi, DeterministicMath.Atan2(0.0, -3.0));
        AssertBits(-Pi, DeterministicMath.Atan2(-0.0, -3.0));
        AssertBits(0.0, DeterministicMath.Atan2(0.0, 3.0));
        AssertBits(-0.0, DeterministicMath.Atan2(-0.0, 3.0));
        AssertBits(Pi, DeterministicMath.Atan2(0.0, -inf));
        AssertBits(-Pi, DeterministicMath.Atan2(-0.0, -inf));
        AssertBits(0.0, DeterministicMath.Atan2(0.0, inf));
        AssertBits(-0.0, DeterministicMath.Atan2(-0.0, inf));

        // atan2(y, +-0) is +-pi/2.
        AssertBits(HalfPi, DeterministicMath.Atan2(2.0, 0.0));
        AssertBits(HalfPi, DeterministicMath.Atan2(2.0, -0.0));
        AssertBits(-HalfPi, DeterministicMath.Atan2(-2.0, 0.0));
        AssertBits(-HalfPi, DeterministicMath.Atan2(-2.0, -0.0));

        // Infinities.
        AssertBits(QuarterPi, DeterministicMath.Atan2(inf, inf));
        AssertBits(-QuarterPi, DeterministicMath.Atan2(-inf, inf));
        AssertBits(ThreeQuarterPi, DeterministicMath.Atan2(inf, -inf));
        AssertBits(-ThreeQuarterPi, DeterministicMath.Atan2(-inf, -inf));
        AssertBits(HalfPi, DeterministicMath.Atan2(inf, 5.0));
        AssertBits(HalfPi, DeterministicMath.Atan2(inf, -5.0));
        AssertBits(-HalfPi, DeterministicMath.Atan2(-inf, 5.0));
        AssertBits(-HalfPi, DeterministicMath.Atan2(-inf, -5.0));
        AssertBits(HalfPi, DeterministicMath.Atan2(inf, 0.0));
        AssertBits(0.0, DeterministicMath.Atan2(5.0, inf));
        AssertBits(-0.0, DeterministicMath.Atan2(-5.0, inf));
        AssertBits(Pi, DeterministicMath.Atan2(5.0, -inf));
        AssertBits(-Pi, DeterministicMath.Atan2(-5.0, -inf));

        // NaN.
        Assert.IsTrue(double.IsNaN(DeterministicMath.Atan2(double.NaN, 1.0)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Atan2(1.0, double.NaN)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Atan2(double.NaN, double.NaN)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Atan2(0.0, double.NaN)));
        Assert.IsTrue(double.IsNaN(DeterministicMath.Atan2(double.NaN, inf)));
    }

    [TestMethod]
    public void Atan2_QuadrantBoundaries_AreAtTheExactMultiplesOfQuarterPi()
    {
        Assert.AreEqual(Math.PI / 4, DeterministicMath.Atan2(1.0, 1.0));
        Assert.AreEqual(Math.PI / 4, DeterministicMath.Atan2(1e-300, 1e-300));
        Assert.AreEqual(Math.PI / 4, DeterministicMath.Atan2(1e300, 1e300));
        Assert.AreEqual(-Math.PI / 4, DeterministicMath.Atan2(-3.0, 3.0));
        Assert.AreEqual(2.356194490192345, DeterministicMath.Atan2(2.0, -2.0));
        Assert.AreEqual(-2.356194490192345, DeterministicMath.Atan2(-2.0, -2.0));
        Assert.AreEqual(Math.PI / 2, DeterministicMath.Atan2(1e-300, 0.0));
        Assert.AreEqual(Math.PI / 2, DeterministicMath.Atan2(1e300, 1e-300));
    }

    // ---- Symmetry and consistency -----------------------------------------------------------------------------

    [TestMethod]
    public void Functions_NegatedArgument_FollowOddAndEvenSymmetryBitForBit()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 100_000; i++)
        {
            double x = TrigTestInputs.RandomArgument(rng, i);
            (double sin, double cos) = DeterministicMath.SinCos(x);
            (double sinNeg, double cosNeg) = DeterministicMath.SinCos(-x);
            AssertBits(-sin, sinNeg);
            AssertBits(cos, cosNeg);
            AssertBits(-DeterministicMath.Tan(x), DeterministicMath.Tan(-x));
            AssertBits(-DeterministicMath.Atan(x), DeterministicMath.Atan(-x));

            (double y, double ax) = TrigTestInputs.RandomPair(rng, i);
            AssertBits(-DeterministicMath.Atan2(y, ax), DeterministicMath.Atan2(-y, ax));
        }
    }

    [TestMethod]
    public void SinAndCos_SingleFunctions_AreBitIdenticalToSinCos()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 100_000; i++)
        {
            double x = TrigTestInputs.RandomArgument(rng, i);
            (double sin, double cos) = DeterministicMath.SinCos(x);
            AssertBits(sin, DeterministicMath.Sin(x));
            AssertBits(cos, DeterministicMath.Cos(x));
        }
    }

    [TestMethod]
    public void SinCos_PythagoreanIdentityAndAngleSum_HoldToAFewUlps()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 100_000; i++)
        {
            double x = rng.NextSigned() * 50.0;
            (double sin, double cos) = DeterministicMath.SinCos(x);
            Assert.IsLessThan(4.5e-16, Math.Abs((sin * sin) + (cos * cos) - 1.0), $"x = {x:R}");

            // sin(2x) = 2 sin x cos x
            (double sin2, _) = DeterministicMath.SinCos(2.0 * x);
            Assert.IsLessThan(6e-16 * Math.Max(1.0, Math.Abs(sin2)), Math.Abs(sin2 - (2.0 * sin * cos)), $"x = {x:R}");
        }
    }

    [TestMethod]
    public void Atan_OfTan_RoundTripsInsideTheRange()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 100_000; i++)
        {
            double x = rng.NextSigned() * 1.5;
            double back = DeterministicMath.Atan(DeterministicMath.Tan(x));
            Assert.IsLessThan(1e-14 * Math.Max(1.0, Math.Abs(x)), Math.Abs(back - x), $"x = {x:R}");
        }
    }

    [TestMethod]
    public void Atan2_OfSinCos_RecoversTheAngleInTheCanonicalRange()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 100_000; i++)
        {
            double x = rng.NextSigned() * 3.1;
            (double sin, double cos) = DeterministicMath.SinCos(x);
            double back = DeterministicMath.Atan2(sin, cos);
            Assert.IsLessThan(1e-15, Math.Abs(back - x), $"x = {x:R}");
        }
    }

    [TestMethod]
    public void Functions_AllocateNothing()
    {
        // Warm up every tier (small, Cody-Waite, Payne-Hanek) so that JIT work is not counted.
        double[] arguments = [0.3, 2.0, 1000.0, 3e6, 1e300];
        double sink = 0;
        for (int i = 0; i < 100; i++)
        {
            foreach (double x in arguments)
            {
                (double s, double c) = DeterministicMath.SinCos(x);
                sink += s + c + DeterministicMath.Tan(x) + DeterministicMath.Atan2(x, 3.0) + DeterministicMath.Atan(x);
            }
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20_000; i++)
        {
            foreach (double x in arguments)
            {
                (double s, double c) = DeterministicMath.SinCos(x);
                sink += s + c + DeterministicMath.Tan(x) + DeterministicMath.Atan2(x, 3.0) + DeterministicMath.Atan(x);
            }
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(0L, after - before);
        Assert.IsFalse(double.IsNaN(sink));
    }

    // ---- Range reduction and constants ------------------------------------------------------------------------

    [TestMethod]
    public void ReduceCodyWaite_RandomArguments_SatisfiesTheReductionEquationToTwoToTheMinus70()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 20_000; i++)
        {
            double ax = i % 2 == 0
                ? 0.7853981633974484 + (rng.NextUnit() * 1048575.0)
                : Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(20));
            if (ax >= 1048576.0 || ax <= 0.7853981633974483)
            {
                continue;
            }

            int n = DeterministicMath.ReduceCodyWaite(ax, out double y, out double yLo);
            AssertReduction(ax, n, y, yLo, n);
        }
    }

    [TestMethod]
    public void ReducePayneHanek_RandomAndWorstCaseArguments_SatisfiesTheReductionEquationToTwoToTheMinus64()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        List<double> arguments = [6381956970095103.0 * Math.ScaleB(1.0, 797), 1.0, 1.5, 2.0, 1048576.0, 1e22, double.MaxValue, 1e300];
        for (int i = 0; i < 10_000; i++)
        {
            arguments.Add(Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(1023)));
        }

        foreach (double ax in arguments)
        {
            int n = DeterministicMath.ReducePayneHanek(ax, out double y, out double yLo);
            AssertReduction(ax, n, y, yLo, null);
        }
    }

    [TestMethod]
    public void ReducePayneHanek_OnTheCodyWaiteRange_AgreesWithCodyWaiteModuloTheQuadrant()
    {
        SplitMix64 rng = new((ulong)TestRandom.Create().NextInt64());
        for (int i = 0; i < 20_000; i++)
        {
            double ax = 1.0 + (rng.NextUnit() * 1048575.0);
            int nCw = DeterministicMath.ReduceCodyWaite(ax, out double yCw, out double yLoCw);
            int nPh = DeterministicMath.ReducePayneHanek(ax, out double yPh, out double yLoPh);
            if ((nCw & 3) == nPh)
            {
                double difference = Math.Abs((yCw - yPh) + (yLoCw - yLoPh));
                Assert.IsLessThanOrEqualTo(Math.Abs(yCw) * Math.ScaleB(1.0, -68), difference, $"x = {ax:R}");
            }
            else
            {
                // Only possible when |y| is within rounding of pi/4, so both reductions are valid.
                Assert.IsGreaterThan(0.78, Math.Abs(yCw), $"x = {ax:R}");
                Assert.IsGreaterThan(0.78, Math.Abs(yPh), $"x = {ax:R}");
            }
        }
    }

    [TestMethod]
    public void TwoOverPiBits_MatchesTheBigIntegerComputationOfTwoOverPi()
    {
        // 2/pi * 2^1536 = 2^1537 / pi, computed with pi to 3,000 bits (Machin).
        BigInteger expected = (BigInteger.One << (1537 + HighPrecisionTrig.PiScale)) / HighPrecisionTrig.PiFixed;
        ReadOnlySpan<ulong> table = DeterministicMath.TwoOverPiBits;
        Assert.AreEqual(24, table.Length);
        BigInteger actual = BigInteger.Zero;
        foreach (ulong word in table)
        {
            actual = (actual << 64) | word;
        }

        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void CodyWaitePieces_HaveAtMost33SignificantBitsAndSumToHalfPiWithin2ToTheMinus150()
    {
        double[] threeParts =
        [
            DeterministicMath.PiOver2Part1,
            DeterministicMath.PiOver2Part2,
            DeterministicMath.PiOver2Part3,
        ];
        foreach (double part in threeParts)
        {
            ulong bits = BitConverter.DoubleToUInt64Bits(part);
            Assert.AreEqual(0UL, bits & ((1UL << 20) - 1), $"{part:R} has more than 33 significant bits");
        }

        BigInteger sum = BigInteger.Zero;
        foreach (double part in new[] { threeParts[0], threeParts[1], threeParts[2], DeterministicMath.PiOver2Part4 })
        {
            sum += HighPrecisionTrig.ToFixed(part, HighPrecisionTrig.PiScale);
        }

        BigInteger halfPi = HighPrecisionTrig.PiFixed >> 1;
        var error = BigInteger.Abs(sum - halfPi);
        Assert.IsLessThan(BigInteger.One << (HighPrecisionTrig.PiScale - 150), error);
    }

    [TestMethod]
    public void DoubleDoubleConstants_AreWithin2ToTheMinus105OfTheirValues()
    {
        BigInteger pi = HighPrecisionTrig.PiFixed;
        BigInteger limit = BigInteger.One << (HighPrecisionTrig.PiScale - 105);
        AssertDoubleDouble(DeterministicMath.PiHi, DeterministicMath.PiLo, pi, limit);
        AssertDoubleDouble(DeterministicMath.PiOver2Hi, DeterministicMath.PiOver2Lo, pi >> 1, limit);
        AssertBits(DeterministicMath.PiOver2Hi, DeterministicMath.PiHi / 2.0);
        AssertBits(Math.PI, DeterministicMath.PiHi);
        AssertBits(Math.PI / 4, DeterministicMath.PiOver4);
        BigInteger threeQuarterPi = (pi * 3) >> 2;
        Assert.IsLessThanOrEqualTo(BigInteger.One << (HighPrecisionTrig.PiScale - 52), BigInteger.Abs(HighPrecisionTrig.ToFixed(DeterministicMath.ThreePiOver4, HighPrecisionTrig.PiScale) - threeQuarterPi));

        // 2/pi is the double nearest the exact value.
        BigInteger twoOverPi = (BigInteger.One << (1 + HighPrecisionTrig.PiScale + 64)) / pi;
        BigInteger fixedValue = HighPrecisionTrig.ToFixed(DeterministicMath.TwoOverPi, 64);
        Assert.IsLessThanOrEqualTo(BigInteger.One << (64 - 54), BigInteger.Abs(twoOverPi - fixedValue));
    }

    [TestMethod]
    public void AtanTable_HoldsAtanOfKOverEightAsDoubleDoubles()
    {
        ReadOnlySpan<double> hi = DeterministicMath.AtanTableHi;
        ReadOnlySpan<double> lo = DeterministicMath.AtanTableLo;
        Assert.AreEqual(9, hi.Length);
        Assert.AreEqual(9, lo.Length);
        Assert.AreEqual(0.0, hi[0]);
        for (int k = 1; k <= 8; k++)
        {
            BigInteger exact = HighPrecisionTrig.Atan2(k, 8.0, out int bits);
            BigInteger sum = HighPrecisionTrig.ToFixed(hi[k], bits) + HighPrecisionTrig.ToFixed(lo[k], bits);
            Assert.IsLessThan(BigInteger.One << (bits - 105), BigInteger.Abs(sum - exact), $"k = {k}");
            Assert.AreEqual(hi[k], hi[k] + lo[k], $"k = {k}: hi must be the rounded sum");
        }
    }

    [TestMethod]
    public void ScaleConstants_AreExactPowersOfTwo()
    {
        AssertBits(Math.ScaleB(1.0, -27), DeterministicMath.TinyArgument);
        AssertBits(Math.ScaleB(1.0, -30), DeterministicMath.TinyRatio);
        AssertBits(Math.ScaleB(1.0, 500), DeterministicMath.LargeScaleLimit);
        AssertBits(Math.ScaleB(1.0, -400), DeterministicMath.SmallScaleLimit);
        AssertBits(Math.ScaleB(1.0, -550), DeterministicMath.ScaleDown);
        AssertBits(Math.ScaleB(1.0, 550), DeterministicMath.ScaleUp);
        AssertBits(Math.ScaleB(1.0, 20), DeterministicMath.MediumReductionLimit);
        AssertBits(Math.ScaleB(1.0, 27) + 1.0, DeterministicMath.SplitFactor);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private static void AssertBits(double expected, double actual)
    {
        Assert.AreEqual(
            BitConverter.DoubleToInt64Bits(expected),
            BitConverter.DoubleToInt64Bits(actual),
            string.Create(CultureInfo.InvariantCulture, $"expected {expected:R} ({BitConverter.DoubleToInt64Bits(expected):X16}), actual {actual:R} ({BitConverter.DoubleToInt64Bits(actual):X16})"));
    }

    private static void AssertDoubleDouble(double hi, double lo, BigInteger value, BigInteger limit)
    {
        BigInteger sum = HighPrecisionTrig.ToFixed(hi, HighPrecisionTrig.PiScale) + HighPrecisionTrig.ToFixed(lo, HighPrecisionTrig.PiScale);
        Assert.IsLessThan(limit, BigInteger.Abs(sum - value));
        Assert.AreEqual(hi, hi + lo);
    }

    /// <summary>Checks x = n pi/2 + (y + yLo) with the exact n of the reference and a relative error below 2^-70 (2^-64 for Payne-Hanek, whose fraction has 128 bits).</summary>
    private static void AssertReduction(double ax, int n, double y, double yLo, int? fullN)
    {
        BigInteger x = HighPrecisionTrig.ToFixed(ax, HighPrecisionTrig.PiScale);
        BigInteger halfPi = HighPrecisionTrig.PiFixed >> 1;
        BigInteger q = fullN is null ? (x + (halfPi >> 1)) / halfPi : fullN.Value;
        if (fullN is null)
        {
            Assert.AreEqual((int)(q & 3), n, $"quadrant of {ax:R}");
        }

        BigInteger residual = x - (q * halfPi);
        BigInteger reduced = HighPrecisionTrig.ToFixed(y, HighPrecisionTrig.PiScale) + HighPrecisionTrig.ToFixed(yLo, HighPrecisionTrig.PiScale);
        var error = BigInteger.Abs(residual - reduced);
        var magnitude = BigInteger.Abs(reduced);

        // |y| is at most pi/4 (a little more is allowed for Cody-Waite) and the error is below 2^-70 |y| (Cody-Waite) or 2^-64 |y| (Payne-Hanek).
        Assert.IsLessThanOrEqualTo(((halfPi >> 1) * 1000001) / 1000000, magnitude, $"|y| of {ax:R}");
        Assert.IsLessThanOrEqualTo(magnitude >> (fullN is null ? 64 : 70), error, $"error of reduction of {ax:R}: n = {n}, y = {y:R}, yLo = {yLo:R}");
    }

    private static void CheckSinCos(double x, WorstCase worstSin, WorstCase worstCos)
    {
        (double sin, double cos) = DeterministicMath.SinCos(x);
        HighPrecisionTrig.SinCos(x, out BigInteger exactSin, out BigInteger exactCos, out int bits);
        worstSin.Add(HighPrecisionTrig.UlpError(sin, exactSin, bits), x, 0.0);
        worstCos.Add(HighPrecisionTrig.UlpError(cos, exactCos, bits), x, 0.0);
    }

    private static void CheckTan(double x, WorstCase worst)
    {
        if (x == 0.0)
        {
            return;
        }

        double actual = DeterministicMath.Tan(x);
        HighPrecisionTrig.SinCos(x, out BigInteger sin, out BigInteger cos, out int bits);
        BigInteger exact = HighPrecisionTrig.Divide(sin, cos, bits);
        worst.Add(HighPrecisionTrig.UlpError(actual, exact, bits), x, 0.0);
    }

    private static void CheckAtan2(double y, double x, WorstCase worst)
    {
        double actual = DeterministicMath.Atan2(y, x);
        BigInteger exact = HighPrecisionTrig.Atan2(y, x, out int bits);
        worst.Add(HighPrecisionTrig.UlpError(actual, exact, bits), y, x);
    }

    /// <summary>Tracks the largest error and the input that produced it; thread-safe merging.</summary>
    private sealed class WorstCase
    {
        private readonly Lock _lock = new();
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
            lock (_lock)
            {
                if (other.Error > Error)
                {
                    Error = other.Error;
                    _a = other._a;
                    _b = other._b;
                }
            }
        }

        internal string Describe()
        {
            return string.Create(CultureInfo.InvariantCulture, $"({_a:R}, {_b:R}) error {Error:F4} ULP");
        }
    }
}
