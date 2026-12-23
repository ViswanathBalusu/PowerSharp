// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>Tests that the vector paths of the PNG filters and of the opaque pixels give the bytes of the formulas (T29.17.01, FR-IMG-582, W3C PNG Third Edition section 9).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-582")]
public sealed class PngFilterSelectorTests
{
    private static byte[] Noise(int length, int seed)
    {
        byte[] bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static byte[] Reference(byte type, byte[] raw, byte[] previous, int unit)
    {
        byte[] filtered = new byte[raw.Length];
        for (int index = 0; index < raw.Length; index++)
        {
            byte a = index >= unit ? raw[index - unit] : (byte)0;
            byte b = previous[index];
            byte c = index >= unit ? previous[index - unit] : (byte)0;
            int predictor = type switch
            {
                1 => a,
                2 => b,
                3 => (a + b) >> 1,
                4 => PngUnfilter.PaethPredictor(a, b, c),
                _ => 0,
            };
            filtered[index] = (byte)(raw[index] - predictor);
        }

        return filtered;
    }

    [TestMethod]
    public void EveryFilterType_MatchesTheReference_ForEveryUnitAndLength_AndIsReversed()
    {
        for (byte type = 0; type < PngFilterSelector.FilterCount; type++)
        {
            foreach (int unit in new[] { 1, 2, 3, 4, 6, 8 })
            {
                foreach (int length in new[] { 0, 1, 3, 5, 7, 8, 15, 31, 32, 33, 40, 63, 64, 65, 100, 129, 1000 })
                {
                    byte[] raw = Noise(length, (type * 1000) + (unit * 100) + length);
                    byte[] previous = Noise(length, length + 7);
                    byte[] actual = new byte[length];

                    PngFilterSelector.Filter(type, unit, raw, previous, actual);

                    CollectionAssert.AreEqual(Reference(type, raw, previous, unit), actual, $"Type {type}, unit {unit}, length {length}.");
                    Assert.IsTrue(PngUnfilter.TryReverse(type, actual, previous, unit));
                    CollectionAssert.AreEqual(raw, actual, $"Reversed: type {type}, unit {unit}, length {length}.");
                }
            }
        }
    }

    [TestMethod]
    public void Paeth_MatchesThePredictor_ForEveryTieOfTheDistances()
    {
        // Every a, b and c of a grid in one row of three-byte and one of four-byte pixels: the first pixel holds a and c, the second b.
        foreach (int unit in new[] { 3, 4 })
        {
            var raw = new List<byte>();
            var previous = new List<byte>();
            for (int a = 0; a < 256; a += 15)
            {
                for (int b = 0; b < 256; b += 17)
                {
                    for (int c = 0; c < 256; c += 5)
                    {
                        raw.AddRange(Enumerable.Repeat((byte)a, unit));
                        previous.AddRange(Enumerable.Repeat((byte)c, unit));
                        raw.AddRange(Enumerable.Repeat((byte)(a ^ b), unit));
                        previous.AddRange(Enumerable.Repeat((byte)b, unit));
                    }
                }
            }

            byte[] actual = new byte[raw.Count];
            PngFilterSelector.Filter(4, unit, raw.ToArray(), previous.ToArray(), actual);

            CollectionAssert.AreEqual(Reference(4, [.. raw], [.. previous], unit), actual);
            Assert.IsTrue(PngUnfilter.TryReverse(4, actual, previous.ToArray(), unit));
            CollectionAssert.AreEqual(raw.ToArray(), actual);
        }
    }

    [TestMethod]
    public void AbsoluteSum_CountsEveryByte_AlsoOfLongRowsOfTheLargestValue()
    {
        foreach (int length in new[] { 0, 1, 31, 32, 33, 4095, 4096, 4097, 40_000 })
        {
            byte[] noise = Noise(length, length);
            Assert.AreEqual(noise.Sum(static value => (long)Math.Abs((int)(sbyte)value)), PngFilterSelector.AbsoluteSum(noise), $"Length {length}.");
            byte[] largest = [.. Enumerable.Repeat((byte)0x80, length)];
            Assert.AreEqual(128L * length, PngFilterSelector.AbsoluteSum(largest), $"Length {length}.");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OpaqueRunsAmongOtherPixels_ConvertAsTheScalarFormulas(bool swap)
    {
        byte[] pixels = Noise(4 * 1000, 5);
        for (int pixel = 0; pixel < 1000; pixel++)
        {
            // Long opaque runs, single pixels in them that are not, and stretches of any alpha.
            if (pixel % 300 < 200 && pixel % 37 != 0)
            {
                pixels[(4 * pixel) + 3] = 255;
            }
        }

        foreach (SimdLevel level in Enum.GetValues<SimdLevel>().Where(static level => level <= SimdLevels.Best))
        {
            byte[] scalar = new byte[pixels.Length];
            byte[] vector = new byte[pixels.Length];
            PixelKernels.PremultiplyRgba(pixels, scalar, swap, SimdLevel.Scalar);
            PixelKernels.PremultiplyRgba(pixels, vector, swap, level);
            CollectionAssert.AreEqual(scalar, vector, $"Premultiply, {level}.");
            PixelKernels.UnpremultiplyRgba(pixels, scalar, swap, SimdLevel.Scalar);
            PixelKernels.UnpremultiplyRgba(pixels, vector, swap, level);
            CollectionAssert.AreEqual(scalar, vector, $"Unpremultiply, {level}.");
        }
    }
}
