// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// Exhaustive tests of premultiplication over all 8-bit colour and alpha pairs (T14.12.01, FR-IMG-580, TR-IMG-018): the formulas of
/// spec 14 section 6.11.1, the round trips, and scalar against vector rows.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-580")]
public sealed class PremultiplyTests
{
    private static byte[] AllPairs()
    {
        // Pixel i: colour c = i & 255 in R, G = c x 7 (a permutation of the colours) and B = 255 - c, alpha a = i >> 8.
        byte[] pixels = new byte[4 * 65_536];
        for (int i = 0; i < 65_536; i++)
        {
            pixels[4 * i] = (byte)i;
            pixels[(4 * i) + 1] = (byte)((i & 255) * 7);
            pixels[(4 * i) + 2] = (byte)(255 - (i & 255));
            pixels[(4 * i) + 3] = (byte)(i >> 8);
        }

        return pixels;
    }

    [TestMethod]
    public void Div255_EveryProductOfTwoBytes_IsTheRoundedQuotient()
    {
        for (int x = 0; x <= 255 * 255; x++)
        {
            int expected = ((2 * x) + 255) / 510;
            if (PixelKernels.Div255(x) != expected)
            {
                Assert.Fail($"div255({x}) is {PixelKernels.Div255(x)}, expected {expected}.");
            }
        }
    }

    [TestMethod]
    public void Apply_EveryColourAndAlpha_IsDiv255OfTheProduct()
    {
        for (int a = 0; a < 256; a++)
        {
            for (int c = 0; c < 256; c++)
            {
                int product = c * a;
                int expected = (product + 128 + ((product + 128) >> 8)) >> 8;
                Assert.AreEqual((byte)expected, Premultiply.Apply((byte)c, (byte)a), $"colour {c}, alpha {a}");
            }
        }
    }

    [TestMethod]
    public void Apply_Properties_OpaqueKeepsTheColour_TransparentGivesZero_NeverAboveTheAlpha()
    {
        for (int c = 0; c < 256; c++)
        {
            Assert.AreEqual((byte)c, Premultiply.Apply((byte)c, 255));
            Assert.AreEqual((byte)0, Premultiply.Apply((byte)c, 0));
            for (int a = 0; a < 256; a++)
            {
                Assert.IsLessThanOrEqualTo((byte)a, Premultiply.Apply((byte)c, (byte)a));
            }
        }
    }

    [TestMethod]
    public void Remove_EveryColourAndAlpha_IsTheRoundedDivisionClampedTo255()
    {
        for (int a = 0; a < 256; a++)
        {
            for (int c = 0; c < 256; c++)
            {
                int expected = a == 0 ? 0 : Math.Min(255, ((c * 255) + (a / 2)) / a);
                Assert.AreEqual((byte)expected, Premultiply.Remove((byte)c, (byte)a), $"premultiplied colour {c}, alpha {a}");
            }
        }
    }

    [TestMethod]
    public void RoundTrip_PremultipliedValue_IsAFixedPointOfRemoveThenApply_ForEveryAlpha()
    {
        for (int a = 0; a < 256; a++)
        {
            for (int c = 0; c < 256; c++)
            {
                byte premultiplied = Premultiply.Apply((byte)c, (byte)a);
                byte straight = Premultiply.Remove(premultiplied, (byte)a);
                Assert.AreEqual(premultiplied, Premultiply.Apply(straight, (byte)a), $"colour {c}, alpha {a}");
            }
        }
    }

    [TestMethod]
    public void RoundTrip_OpaqueAlpha_LosesNothing()
    {
        for (int c = 0; c < 256; c++)
        {
            Assert.AreEqual((byte)c, Premultiply.Remove(Premultiply.Apply((byte)c, 255), 255));
        }
    }

    [TestMethod]
    public void RoundTrip_ErrorOfTheStraightColour_IsBoundedByTheAlpha()
    {
        // Premultiplying quantizes to a + 1 levels, so the straight colour comes back within half a level: 255 / (2 a), plus one for rounding.
        for (int a = 1; a < 256; a++)
        {
            int bound = (255 / (2 * a)) + 1;
            for (int c = 0; c < 256; c++)
            {
                int error = Math.Abs(Premultiply.Remove(Premultiply.Apply((byte)c, (byte)a), (byte)a) - c);
                Assert.IsLessThanOrEqualTo(bound, error, $"colour {c}, alpha {a}");
            }
        }
    }

    [TestMethod]
    public void Remove_AlphaZero_IsZeroWhateverTheColour()
    {
        for (int c = 0; c < 256; c++)
        {
            Assert.AreEqual((byte)0, Premultiply.Remove((byte)c, 0));
        }
    }

    [TestMethod]
    public void ApplyRow_AllPairs_VectorEqualsScalarEqualsTheSampleFormula()
    {
        byte[] pixels = AllPairs();
        byte[] scalar = new byte[pixels.Length];
        byte[] vector = new byte[pixels.Length];
        byte[] publicPath = new byte[pixels.Length];

        Premultiply.ApplyRow(pixels, scalar, false, SimdLevel.Scalar);
        Premultiply.ApplyRow(pixels, vector, false, SimdLevels.Best);
        Premultiply.ApplyRow(pixels, publicPath);

        CollectionAssert.AreEqual(scalar, vector);
        CollectionAssert.AreEqual(scalar, publicPath);
        for (int i = 0; i < 65_536; i++)
        {
            byte a = pixels[(4 * i) + 3];
            for (int c = 0; c < 3; c++)
            {
                if (scalar[(4 * i) + c] != Premultiply.Apply(pixels[(4 * i) + c], a))
                {
                    Assert.Fail($"pixel {i} sample {c}");
                }
            }

            Assert.AreEqual(a, scalar[(4 * i) + 3]);
        }
    }

    [TestMethod]
    public void RemoveRow_AllPairs_VectorEqualsScalarEqualsTheSampleFormula()
    {
        // Every colour and alpha, including the invalid pixels whose colour is above the alpha.
        byte[] pixels = AllPairs();
        byte[] scalar = new byte[pixels.Length];
        byte[] vector = new byte[pixels.Length];

        Premultiply.RemoveRow(pixels, scalar, false, SimdLevel.Scalar);
        Premultiply.RemoveRow(pixels, vector, false, SimdLevels.Best);

        CollectionAssert.AreEqual(scalar, vector);
        for (int i = 0; i < 65_536; i++)
        {
            byte a = pixels[(4 * i) + 3];
            for (int c = 0; c < 3; c++)
            {
                if (scalar[(4 * i) + c] != Premultiply.Remove(pixels[(4 * i) + c], a))
                {
                    Assert.Fail($"pixel {i} sample {c}");
                }
            }

            Assert.AreEqual(a, scalar[(4 * i) + 3]);
        }
    }

    [TestMethod]
    public void Rows_SwapRedBlue_ExchangesTheFirstAndThirdSample_VectorEqualsScalar()
    {
        byte[] pixels = AllPairs();
        byte[] plain = new byte[pixels.Length];
        byte[] scalar = new byte[pixels.Length];
        byte[] vector = new byte[pixels.Length];

        Premultiply.ApplyRow(pixels, plain, false, SimdLevel.Scalar);
        Premultiply.ApplyRow(pixels, scalar, true, SimdLevel.Scalar);
        Premultiply.ApplyRow(pixels, vector, true, SimdLevels.Best);

        CollectionAssert.AreEqual(scalar, vector);
        for (int i = 0; i < 65_536; i++)
        {
            Assert.AreEqual(plain[4 * i], scalar[(4 * i) + 2]);
            Assert.AreEqual(plain[(4 * i) + 1], scalar[(4 * i) + 1]);
            Assert.AreEqual(plain[(4 * i) + 2], scalar[4 * i]);
        }

        Premultiply.RemoveRow(pixels, scalar, true, SimdLevel.Scalar);
        Premultiply.RemoveRow(pixels, vector, true, SimdLevels.Best);
        CollectionAssert.AreEqual(scalar, vector);
    }

    [TestMethod]
    public void Rows_EveryLengthAroundTheVectorWidth_VectorEqualsScalar()
    {
        Random random = TestRandom.Create();
        for (int pixelCount = 0; pixelCount <= 41; pixelCount++)
        {
            byte[] row = new byte[4 * pixelCount];
            random.NextBytes(row);
            foreach (bool swap in new[] { false, true })
            {
                byte[] scalar = new byte[row.Length];
                byte[] vector = new byte[row.Length];
                Premultiply.ApplyRow(row, scalar, swap, SimdLevel.Scalar);
                Premultiply.ApplyRow(row, vector, swap, SimdLevels.Best);
                CollectionAssert.AreEqual(scalar, vector, $"apply, {pixelCount} pixels, swap {swap}");
                Premultiply.RemoveRow(row, scalar, swap, SimdLevel.Scalar);
                Premultiply.RemoveRow(row, vector, swap, SimdLevels.Best);
                CollectionAssert.AreEqual(scalar, vector, $"remove, {pixelCount} pixels, swap {swap}");
            }
        }
    }

    [TestMethod]
    public void Rows_InPlace_GiveTheResultOfTheOutOfPlaceCall()
    {
        Random random = TestRandom.Create();
        byte[] row = new byte[4 * 37];
        random.NextBytes(row);
        foreach (bool swap in new[] { false, true })
        {
            byte[] expected = new byte[row.Length];
            Premultiply.ApplyRow(row, expected, swap);
            byte[] inPlace = [.. row];
            Premultiply.ApplyRow(inPlace, inPlace, swap);
            CollectionAssert.AreEqual(expected, inPlace);

            Premultiply.RemoveRow(row, expected, swap);
            inPlace = [.. row];
            Premultiply.RemoveRow(inPlace, inPlace, swap);
            CollectionAssert.AreEqual(expected, inPlace);
        }
    }

    [TestMethod]
    public void Rows_InvalidBuffers_Throw()
    {
        Assert.Throws<ArgumentException>(() => Premultiply.ApplyRow(new byte[5], new byte[8]));
        Assert.Throws<ArgumentException>(() => Premultiply.ApplyRow(new byte[8], new byte[4]));
        Assert.Throws<ArgumentException>(() => Premultiply.RemoveRow(new byte[5], new byte[8]));
        byte[] buffer = new byte[16];
        Assert.Throws<ArgumentException>(() => Premultiply.ApplyRow(buffer.AsSpan(0, 8), buffer.AsSpan(4, 8)));
    }

    [TestMethod]
    public void Rows_LongerDestination_OnlyWritesTheSourceLength()
    {
        byte[] destination = new byte[12];
        Array.Fill(destination, (byte)7);

        Premultiply.ApplyRow([255, 255, 255, 128], destination);

        CollectionAssert.AreEqual(new byte[] { 128, 128, 128, 128, 7, 7, 7, 7, 7, 7, 7, 7 }, destination);
    }
}
