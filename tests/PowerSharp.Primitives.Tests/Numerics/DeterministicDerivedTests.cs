// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// Accuracy, exact cases, special values and golden bits of the arc sine, the decimal logarithm, the cube root, the hypotenuse and the sine and
/// cosine of degrees (FR-CORE-110, FR-CORE-111, FR-CORE-113). The references are BigInteger values; the bound is 1 ULP of the exact result.
/// </summary>
// Its tests use every processor themselves; beside them, small tests of other classes got none for ten seconds.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-110")]
[Requirement("FR-CORE-111")]
[Requirement("FR-CORE-113")]
public sealed class DeterministicDerivedTests
{
    private const int RandomCount = 64_000;
    private const int Partitions = 32;

    // Enough for the bits of the smallest double and for the 53 bits of a result next to it.
    private const int WideBits = 1300;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Asin_IsWithinOneUlp()
    {
        Check(
            static (rng, i) => (i & 3) switch
            {
                0 => rng.NextSigned(),
                1 => 1.0 - Math.ScaleB(rng.NextUnit(), -rng.NextInt(50)),
                2 => Math.ScaleB(rng.NextSigned(), -rng.NextInt(60)),
                _ => 0.70710678118654757 + (rng.NextSigned() * 1e-3),
            },
            static x =>
            {
                double r = DeterministicMath.Asin(x);
                if (r == 0.0)
                {
                    return x == 0.0 ? 0.0 : double.PositiveInfinity;
                }

                // One Newton step from the result: the rest is of the order of the square of its error.
                HighPrecisionTrig.SinCos(r, out BigInteger sin, out BigInteger cos, out int bits);
                BigInteger exact = HighPrecisionTrig.ToFixed(r, bits) + HighPrecisionTrig.Divide(HighPrecisionTrig.ToFixed(x, bits) - sin, cos, bits);
                return HighPrecisionTrig.UlpError(r, exact, bits);
            });
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Log10_IsWithinOneUlp()
    {
        BigInteger ln10 = HighPrecisionExp.Log(10.0);
        Check(
            static (rng, i) => (i & 1) == 0 ? AnyPositive(rng) : 1.0 + (rng.NextSigned() * Math.ScaleB(1.0, -1 - rng.NextInt(40))),
            x => HighPrecisionTrig.UlpError(
                DeterministicMath.Log10(x), HighPrecisionTrig.Divide(HighPrecisionExp.Log(x), ln10, HighPrecisionExp.Bits), HighPrecisionExp.Bits));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Cbrt_IsWithinOneUlp()
    {
        Check(
            static (rng, i) => (i & 1) == 0 ? AnyPositive(rng) : -1000.0 * rng.NextUnit(),
            static x =>
            {
                double r = DeterministicMath.Cbrt(x);
                BigInteger root = HighPrecisionTrig.ToFixed(r, WideBits);
                BigInteger square = (root * root) >> WideBits;
                BigInteger rest = HighPrecisionTrig.ToFixed(x, WideBits) - ((square * root) >> WideBits);
                return HighPrecisionTrig.UlpError(r, root + HighPrecisionTrig.Divide(rest, 3 * square, WideBits), WideBits);
            });
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Hypot_IsWithinOneUlp()
    {
        int seed = TestRandom.Create().Next();
        Check(
            static (rng, _) => AnyPositive(rng),
            x =>
            {
                SplitMix64 rng = new(BitConverter.DoubleToUInt64Bits(x) ^ (ulong)seed);
                double y = Math.ScaleB(x * (0.5 + rng.NextUnit()), -rng.NextInt(32));
                double r = DeterministicMath.Hypot(x, y);
                if (double.IsInfinity(r))
                {
                    return Math.ScaleB(x, -2) + Math.ScaleB(y, -2) > double.MaxValue / 8.0 ? 0.0 : double.PositiveInfinity;
                }

                Assert.AreEqual(r, DeterministicMath.Hypot(-y, x));
                BigInteger a = HighPrecisionTrig.ToFixed(x, WideBits);
                BigInteger b = HighPrecisionTrig.ToFixed(y, WideBits);
                BigInteger root = HighPrecisionTrig.ToFixed(r, WideBits);
                return HighPrecisionTrig.UlpError(r, root + (((a * a) + (b * b) - (root * root)) / (2 * root)), WideBits);
            });
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SinCosDegrees_IsWithinOneUlp()
    {
        Check(
            static (rng, i) => (i & 3) switch
            {
                0 => rng.NextSigned() * 720.0,
                1 => rng.NextInt(720) - 360,
                2 => (90.0 * (rng.NextInt(9) - 4)) + Math.ScaleB(rng.NextSigned(), -rng.NextInt(40)),
                _ => Math.ScaleB(rng.NextSigned(), rng.NextInt(200) - 100),
            },
            static x =>
            {
                (double sin, double cos) = DeterministicMath.SinCosDegrees(x);
                double turn = x % 360.0;
                if (turn == 0.0)
                {
                    return sin == 0.0 && cos == 1.0 ? 0.0 : double.PositiveInfinity;
                }

                int bits = HighPrecisionTrig.BitsFor(turn) + 8;
                BigInteger angle = (HighPrecisionTrig.ToFixed(turn, bits) * HighPrecisionTrig.PiFixed / 180) >> HighPrecisionTrig.PiScale;
                HighPrecisionTrig.SinCosFixed(angle, bits, out BigInteger exactSin, out BigInteger exactCos);
                if (turn % 90.0 == 0.0)
                {
                    // The reference is rounded; the function is exact here.
                    return Math.Abs(sin) + Math.Abs(cos) == 1.0 && sin * cos == 0.0 && HighPrecisionTrig.UlpError(sin + cos, exactSin + exactCos, bits) < 1e-9
                        ? 0.0
                        : double.PositiveInfinity;
                }

                return Math.Max(HighPrecisionTrig.UlpError(sin, exactSin, bits), HighPrecisionTrig.UlpError(cos, exactCos, bits));
            });
    }

    [TestMethod]
    public void ExactResults_AreExact()
    {
        double[] powers = [1, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22];
        for (int i = 0; i < powers.Length; i++)
        {
            AssertBits(i, DeterministicMath.Log10(powers[i]), "log10");
        }

        for (int i = 1; i <= 200_000; i++)
        {
            double cube = (double)i * i * i;
            AssertBits(i, DeterministicMath.Cbrt(cube), "cbrt");
            AssertBits(-i / 64.0, DeterministicMath.Cbrt(-cube / 262_144.0), "cbrt of a fraction");
        }

        for (int i = 1; i <= 1000; i++)
        {
            AssertBits(5.0 * i, DeterministicMath.Hypot(3.0 * i, -4.0 * i), "hypot");
            AssertBits(13.0 * i, DeterministicMath.Hypot(12.0 * i, 5.0 * i), "hypot");
        }

        for (int i = -40; i <= 40; i++)
        {
            (double sin, double cos) = DeterministicMath.SinCosDegrees(90.0 * i);
            Assert.AreEqual((i & 3) switch { 1 => 1.0, 3 => -1.0, _ => 0.0 }, sin, "sin of quarter " + i.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual((i & 3) switch { 0 => 1.0, 2 => -1.0, _ => 0.0 }, cos, "cos of quarter " + i.ToString(CultureInfo.InvariantCulture));
        }

        AssertBits(Math.PI / 2, DeterministicMath.Asin(1.0), "asin");
        AssertBits(-Math.PI / 2, DeterministicMath.Asin(-1.0), "asin");
    }

    [TestMethod]
    public void SpecialValues_AreThoseOfMath()
    {
        double[] specials = [0.0, -0.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        foreach (double x in (double[])[.. specials, 1.0, -1.0])
        {
            AssertBits(Math.Asin(x), DeterministicMath.Asin(x), "asin");
            AssertBits(Math.Log10(x), DeterministicMath.Log10(x), "log10");
            AssertBits(Math.Cbrt(x), DeterministicMath.Cbrt(x), "cbrt");
            foreach (double y in specials)
            {
                AssertBits(double.Hypot(x, y), DeterministicMath.Hypot(x, y), "hypot");
            }
        }

        Assert.IsTrue(double.IsNaN(DeterministicMath.Asin(1.0000000000000002)));
        AssertBits(double.PositiveInfinity, DeterministicMath.Hypot(double.MaxValue, double.MaxValue), "hypot");
        AssertBits(5 * double.Epsilon, DeterministicMath.Hypot(3 * double.Epsilon, 4 * double.Epsilon), "hypot");
        foreach (double x in (double[])[double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            Assert.AreEqual((double.NaN, double.NaN), DeterministicMath.SinCosDegrees(x));
        }

        AssertBits(-0.0, DeterministicMath.SinCosDegrees(-0.0).Sin, "sin");
    }

    /// <summary>The bits of 300,000 results, recorded on macOS arm64. A platform, runtime or compiler that computes one bit differently fails here.</summary>
    [TestMethod]
    [Requirement("TR-CORE-007")]
    public void ResultHash_MatchesTheGoldenHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[8];
        void Append(double value)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer, BitConverter.DoubleToUInt64Bits(value));
            hash.AppendData(buffer);
        }

        SplitMix64 rng = new(0x4445524956454421UL);
        for (int i = 0; i < 50_000; i++)
        {
            double x = AnyPositive(rng);
            Append(DeterministicMath.Asin(rng.NextSigned()));
            Append(DeterministicMath.Log10(x));
            Append(DeterministicMath.Cbrt(x));
            Append(DeterministicMath.Hypot(rng.NextSigned(), rng.NextSigned()));
            (double sin, double cos) = DeterministicMath.SinCosDegrees(rng.NextSigned() * 1000.0);
            Append(sin);
            Append(cos);
        }

        Assert.AreEqual("7436dd3b2ae991547cafc5766a4ab8d767a1e33398bd9f8c7d5cf450974fdc2c", Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    private static double AnyPositive(SplitMix64 rng)
    {
        return Math.ScaleB(1.0 + rng.NextUnit(), rng.NextInt(2000) - 1000);
    }

    private static void AssertBits(double expected, double actual, string function)
    {
        if (!double.IsNaN(expected) || !double.IsNaN(actual))
        {
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(actual), string.Create(CultureInfo.InvariantCulture, $"{function}: {expected:R}, got {actual:R}"));
        }
    }

    private void Check(Func<SplitMix64, int, double> input, Func<double, double> error)
    {
        ulong seed = (ulong)TestRandom.Create().NextInt64();
        var worst = new (double Error, double Argument)[Partitions];
        _ = Parallel.For(0, Partitions, partition =>
        {
            SplitMix64 rng = new(seed + ((ulong)partition * 0x1000193UL));
            for (int i = 0; i < RandomCount / Partitions; i++)
            {
                double x = input(rng, i);
                double e = error(x);
                if (!(e <= worst[partition].Error))
                {
                    worst[partition] = (e, x);
                }
            }
        });

        (double largest, double argument) = worst.MaxBy(static item => double.IsNaN(item.Error) ? double.PositiveInfinity : item.Error);
        string message = string.Create(CultureInfo.InvariantCulture, $"The largest error is {largest:F4} ULP at {argument:R}.");
        TestContext.WriteLine(message);
        Assert.IsLessThanOrEqualTo(1.0, largest, message);
    }
}
