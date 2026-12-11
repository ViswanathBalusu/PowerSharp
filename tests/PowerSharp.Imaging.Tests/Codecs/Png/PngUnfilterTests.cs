// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Tests of the reversal of the five PNG filter types (T14.02.05, FR-IMG-214, W3C PNG Third Edition section 9) against a reference that
/// is written from the specification in the test, including the vector path of "Up" against its scalar loop.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-214")]
public sealed class PngUnfilterTests
{
    private static byte[] Noise(int length, int seed)
    {
        byte[] bytes = new byte[length];
        uint state = (uint)seed * 2_654_435_761u + 1;
        for (int index = 0; index < length; index++)
        {
            state = (state * 1_664_525u) + 1_013_904_223u;
            bytes[index] = (byte)(state >> 24);
        }

        return bytes;
    }

    // Section 9: Recon(x) = Filt(x) + predictor, with a, b, c of the reconstructed bytes and 0 outside the row or above the first row.
    private static byte[] Reference(byte type, byte[] filtered, byte[]? previous, int unit)
    {
        byte[] recon = new byte[filtered.Length];
        for (int index = 0; index < filtered.Length; index++)
        {
            int a = index >= unit ? recon[index - unit] : 0;
            int b = previous is null ? 0 : previous[index];
            int c = previous is not null && index >= unit ? previous[index - unit] : 0;
            int p = a + b - c;
            int paeth = Math.Abs(p - a) <= Math.Abs(p - b) && Math.Abs(p - a) <= Math.Abs(p - c) ? a : Math.Abs(p - b) <= Math.Abs(p - c) ? b : c;
            int predictor = type switch
            {
                1 => a,
                2 => b,
                3 => (a + b) >> 1,
                4 => paeth,
                _ => 0,
            };
            recon[index] = (byte)(filtered[index] + predictor);
        }

        return recon;
    }

    [TestMethod]
    public void EveryFilterType_MatchesTheReference_ForEveryUnitLengthAndFirstRow()
    {
        foreach (byte type in new byte[] { 0, 1, 2, 3, 4 })
        {
            foreach (int unit in new[] { 1, 2, 3, 4, 6, 8 })
            {
                foreach (int length in new[] { 0, 1, 2, 3, 7, 8, 15, 16, 17, 31, 32, 33, 64, 100, 257 })
                {
                    foreach (bool firstRow in new[] { true, false })
                    {
                        byte[] filtered = Noise(length, (type * 1000) + (unit * 100) + length);
                        byte[]? previous = firstRow ? null : Noise(length, length + 7);
                        byte[] expected = Reference(type, filtered, previous, unit);
                        byte[] actual = (byte[])filtered.Clone();

                        Assert.IsTrue(PngUnfilter.TryReverse(type, actual, previous, unit));

                        CollectionAssert.AreEqual(expected, actual, $"Type {type}, unit {unit}, length {length}, first row {firstRow}.");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void UpVectorPath_EqualsTheScalarLoop()
    {
        for (int length = 0; length <= 200; length++)
        {
            byte[] row = Noise(length, length);
            byte[] previous = Noise(length, length + 1000);
            byte[] vector = (byte[])row.Clone();
            byte[] scalar = (byte[])row.Clone();

            PngUnfilter.ReverseUp(vector, previous);
            PngUnfilter.ReverseUpScalar(scalar, previous);

            CollectionAssert.AreEqual(scalar, vector, $"Length {length}.");
        }
    }

    [TestMethod]
    public void UndefinedFilterType_IsRefusedAndTheRowIsLeftAlone()
    {
        byte[] row = Noise(12, 3);
        byte[] copy = (byte[])row.Clone();

        foreach (byte type in new byte[] { 5, 6, 128, 255 })
        {
            Assert.IsFalse(PngUnfilter.TryReverse(type, row, copy, 3));
            CollectionAssert.AreEqual(copy, row);
        }
    }

    [TestMethod]
    public void PaethPredictor_FollowsSection94_IncludingTies()
    {
        // Exhaustive over a grid that crosses every tie between the three distances.
        for (int a = 0; a < 256; a += 17)
        {
            for (int b = 0; b < 256; b += 15)
            {
                for (int c = 0; c < 256; c += 5)
                {
                    int p = a + b - c;
                    int pa = Math.Abs(p - a);
                    int pb = Math.Abs(p - b);
                    int pc = Math.Abs(p - c);
                    int expected = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;

                    Assert.AreEqual(expected, PngUnfilter.PaethPredictor((byte)a, (byte)b, (byte)c), $"a {a}, b {b}, c {c}");
                }
            }
        }

        Assert.AreEqual(10, PngUnfilter.PaethPredictor(10, 10, 10), "All equal: a.");
        Assert.AreEqual(20, PngUnfilter.PaethPredictor(10, 20, 10), "p = b: b wins over c.");
    }

    [TestMethod]
    public void PreviousRowOfTheWrongLength_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => PngUnfilter.TryReverse(2, new byte[4], new byte[3], 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PngUnfilter.TryReverse(2, new byte[4], new byte[4], 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PngUnfilter.TryReverse(2, new byte[4], new byte[4], 9));
    }
}
