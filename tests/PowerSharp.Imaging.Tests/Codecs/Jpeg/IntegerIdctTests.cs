// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the integer IDCT of the JPEG decoder (T14.03.02, FR-IMG-258): the accuracy test of IEEE 1180-1990 against a double-precision
/// reference written here, bit identity of the scalar, 128-bit, 256-bit and 512-bit paths, the DC-only shortcut and the constant tables.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-258")]
public sealed class IntegerIdctTests
{
    private const int Blocks = 10_000;

    private static readonly double[] s_basis = [.. Enumerable.Range(0, 64).Select(static i => Basis(i / 8, i % 8))];

    /// <summary>
    /// IEEE 1180-1990: 10,000 blocks of random integers in [−L, H] for (L, H) = (256, 255), (5, 5) and (300, 300), each also negated, go
    /// through a double-precision forward DCT, rounded and clipped to [−2048, 2047]; the IDCT under test and a double-precision reference
    /// IDCT (rounded and clipped to [−256, 255]) must then agree within: a peak error of 1, a mean square error of at most 0.06 per
    /// position and 0.02 overall, and a mean error of at most 0.015 per position and 0.0015 overall.
    /// </summary>
    [TestMethod]
    [DataRow(256, 255, 1)]
    [DataRow(256, 255, -1)]
    [DataRow(5, 5, 1)]
    [DataRow(5, 5, -1)]
    [DataRow(300, 300, 1)]
    [DataRow(300, 300, -1)]
    public void Transform_MeetsIeee1180Accuracy(int low, int high, int sign)
    {
        var random = new Ieee1180Random();
        long[] errorSum = new long[64];
        long[] squareSum = new long[64];
        int peak = 0;
        int[] pixels = new int[64];
        int[] coefficients = new int[64];
        int[] output = new int[64];
        for (int block = 0; block < Blocks; block++)
        {
            for (int i = 0; i < 64; i++)
            {
                pixels[i] = random.Next(low, high) * sign;
            }

            double[] forward = ForwardDct(pixels);
            for (int i = 0; i < 64; i++)
            {
                coefficients[i] = (int)Math.Clamp(Math.Round(forward[i], MidpointRounding.AwayFromZero), -2048, 2047);
            }

            double[] reference = InverseDct(coefficients);
            IntegerIdct.Transform(coefficients, output);
            for (int i = 0; i < 64; i++)
            {
                int expected = (int)Math.Clamp(Math.Round(reference[i], MidpointRounding.AwayFromZero), -256, 255);
                int actual = Math.Clamp(output[i], -256, 255);
                int error = actual - expected;
                peak = Math.Max(peak, Math.Abs(error));
                errorSum[i] += error;
                squareSum[i] += error * error;
            }
        }

        string run = string.Create(CultureInfo.InvariantCulture, $"L={low} H={high} sign={sign}");
        Assert.IsLessThanOrEqualTo(1, peak, run + ": peak error");
        double overallSquare = squareSum.Sum() / (64.0 * Blocks);
        double overallMean = errorSum.Sum() / (64.0 * Blocks);
        Assert.IsLessThanOrEqualTo(0.02, overallSquare, run + ": overall mean square error");
        Assert.IsLessThanOrEqualTo(0.0015, Math.Abs(overallMean), run + ": overall mean error");
        for (int i = 0; i < 64; i++)
        {
            Assert.IsLessThanOrEqualTo(0.06, squareSum[i] / (double)Blocks, run + ": mean square error at " + i.ToString(CultureInfo.InvariantCulture));
            Assert.IsLessThanOrEqualTo(0.015, Math.Abs(errorSum[i] / (double)Blocks), run + ": mean error at " + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Transform_ZeroInputGivesZeroOutput()
    {
        int[] output = Enumerable.Repeat(99, 64).ToArray();
        IntegerIdct.Transform(new int[64], output);
        Assert.IsTrue(output.All(static value => value == 0));
        byte[] samples = new byte[64];
        IntegerIdct.TransformToSamples(new int[64], samples);
        Assert.IsTrue(samples.All(static value => value == 128));
    }

    /// <summary>The four paths agree bit for bit, also on values far outside any valid stream, which exercise the clamps.</summary>
    [TestMethod]
    [DataRow(2048, 0.9)]
    [DataRow(2048, 0.1)]
    [DataRow(40_000, 0.5)]
    [DataRow(9_000, 0.02)]
    public void ScalarAndVectorPaths_AreBitIdentical(int range, double density)
    {
        var random = new Random(1180);
        int[] coefficients = new int[64];
        int[] scalar = new int[64];
        int[] vector128 = new int[64];
        int[] vector256 = new int[64];
        int[] vector512 = new int[64];
        int[] chosen = new int[64];
        byte[] samplesScalar = new byte[64];
        byte[] samplesOther = new byte[64];
        for (int block = 0; block < 5_000; block++)
        {
            for (int i = 0; i < 64; i++)
            {
                coefficients[i] = random.NextDouble() < density ? random.Next(-range, range + 1) : 0;
            }

            IntegerIdct.TransformScalar(coefficients, scalar);
            IntegerIdct.TransformVector128(coefficients, vector128);
            IntegerIdct.TransformVector256(coefficients, vector256);
            IntegerIdct.TransformVector512(coefficients, vector512);
            IntegerIdct.Transform(coefficients, chosen);
            CollectionAssert.AreEqual(scalar, vector128);
            CollectionAssert.AreEqual(scalar, vector256);
            CollectionAssert.AreEqual(scalar, vector512);
            CollectionAssert.AreEqual(scalar, chosen);
            IntegerIdct.TransformToSamples(coefficients, samplesScalar, SimdLevel.Scalar);
            foreach (SimdLevel level in SimdLevels.All)
            {
                IntegerIdct.Transform(coefficients, chosen, level);
                CollectionAssert.AreEqual(scalar, chosen, level.ToString());
                IntegerIdct.TransformToSamples(coefficients, samplesOther, level);
                CollectionAssert.AreEqual(samplesScalar, samplesOther, level.ToString());
            }
        }
    }

    [TestMethod]
    public void TransformToSamples_IsTheLevelShiftedClampedTransform()
    {
        var random = new Random(7);
        int[] coefficients = new int[64];
        int[] values = new int[64];
        byte[] samples = new byte[64];
        for (int block = 0; block < 2_000; block++)
        {
            for (int i = 0; i < 64; i++)
            {
                coefficients[i] = random.Next(-1500, 1501) / (1 + i);
            }

            IntegerIdct.Transform(coefficients, values);
            IntegerIdct.TransformToSamples(coefficients, samples);
            for (int i = 0; i < 64; i++)
            {
                Assert.AreEqual(Math.Clamp(values[i] + 128, 0, 255), samples[i]);
            }
        }
    }

    [TestMethod]
    public void TransformDcOnly_MatchesTheFullTransform()
    {
        int[] coefficients = new int[64];
        byte[] samples = new byte[64];
        for (int dc = -10_000; dc <= 10_000; dc += 7)
        {
            coefficients[0] = dc;
            IntegerIdct.TransformToSamples(coefficients, samples);
            byte value = IntegerIdct.TransformDcOnly(dc);
            Assert.IsTrue(samples.All(sample => sample == value), dc.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The literal tables are the rounded matrix entries ½ C(u) cos((2x + 1)uπ ÷ 16) × 2¹⁶ and × 2¹⁴.</summary>
    [TestMethod]
    public void Matrices_AreTheRoundedCosines()
    {
        for (int a = 0; a < 8; a++)
        {
            for (int b = 0; b < 8; b++)
            {
                Assert.AreEqual((int)Math.Round(Basis(a, b) * 65536, MidpointRounding.AwayFromZero), IntegerIdct.Pass1Matrix[(a * 8) + b]);
                Assert.AreEqual((int)Math.Round(Basis(b, a) * 16384, MidpointRounding.AwayFromZero), IntegerIdct.Pass2Matrix[(a * 8) + b]);
            }
        }
    }

    [TestMethod]
    public void Transform_RejectsShortSpans()
    {
        Assert.ThrowsExactly<ArgumentException>(() => IntegerIdct.Transform(new int[63], new int[64]));
        Assert.ThrowsExactly<ArgumentException>(() => IntegerIdct.TransformScalar(new int[64], new int[10]));
        Assert.ThrowsExactly<ArgumentException>(() => IntegerIdct.TransformToSamples(new int[64], new byte[63]));
    }

    // M[x][u] of T.81 A.3.3 for one dimension.
    private static double Basis(int x, int u)
    {
        return 0.5 * (u == 0 ? Math.Sqrt(0.5) : 1.0) * Math.Cos((2 * x + 1) * u * Math.PI / 16);
    }

    // The forward DCT of T.81 A.3.3 in double precision; row-major input, coefficients with the vertical frequency as the row.
    private static double[] ForwardDct(int[] pixels)
    {
        double[] result = new double[64];
        for (int v = 0; v < 8; v++)
        {
            for (int u = 0; u < 8; u++)
            {
                double sum = 0;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        sum += pixels[(y * 8) + x] * s_basis[(x * 8) + u] * s_basis[(y * 8) + v];
                    }
                }

                result[(v * 8) + u] = sum;
            }
        }

        return result;
    }

    private static double[] InverseDct(int[] coefficients)
    {
        double[] result = new double[64];
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                double sum = 0;
                for (int v = 0; v < 8; v++)
                {
                    for (int u = 0; u < 8; u++)
                    {
                        sum += coefficients[(v * 8) + u] * s_basis[(x * 8) + u] * s_basis[(y * 8) + v];
                    }
                }

                result[(y * 8) + x] = sum;
            }
        }

        return result;
    }

    // The random number generator of IEEE 1180-1990: a linear congruential generator, an integer in [−L, H].
    private sealed class Ieee1180Random
    {
        private long _state = 1;

        internal int Next(int low, int high)
        {
            _state = unchecked((_state * 1103515245) + 12345);
            long kept = _state & 0x7ffffffe;
            double x = kept / (double)0x7fffffff;
            x *= low + high + 1;
            return (int)x - low;
        }
    }
}
