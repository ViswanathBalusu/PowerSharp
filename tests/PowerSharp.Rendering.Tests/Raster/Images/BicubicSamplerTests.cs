// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster.Images;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-172")]
public sealed class BicubicSamplerTests
{
    private const int Size = 8;

    private static byte[] Sample(byte[] texels, double x, double y)
    {
        var axis = new TexelAddressing(0, Size - 1, TexelAddressMode.Clamp);
        var grid = new TexelGrid(texels, Size * 4, axis, axis);
        byte[] pixel = new byte[4];
        BicubicSampler.Sample(in grid, x, y, pixel);
        return pixel;
    }

    private static byte[] Fill(Func<int, int, (byte R, byte G, byte B, byte A)> texel)
    {
        byte[] texels = new byte[Size * Size * 4];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                (byte r, byte g, byte b, byte a) = texel(x, y);
                int o = ((y * Size) + x) * 4;
                (texels[o], texels[o + 1], texels[o + 2], texels[o + 3]) = (r, g, b, a);
            }
        }

        return texels;
    }

    // Catmull-Rom (B = 0, C = 0.5) of Mitchell and Netravali.
    private static double Kernel(double x)
    {
        x = Math.Abs(x);
        return x <= 1 ? (1.5 * x * x * x) - (2.5 * x * x) + 1
            : x < 2 ? (-0.5 * x * x * x) + (2.5 * x * x) - (4 * x) + 2
            : 0;
    }

    [TestMethod]
    public void EveryPhaseSumsTo16384()
    {
        for (int phase = 0; phase < 256; phase++)
        {
            ReadOnlySpan<short> w = BicubicSampler.Weights(phase);
            Assert.AreEqual(16384, w[0] + w[1] + w[2] + w[3], $"phase {phase}");
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(Kernel((phase / 256.0) - (i - 1)) * 16384, w[i], 1.5, $"phase {phase}, weight {i}");
            }
        }
    }

    [TestMethod]
    public void AConstantImageStaysConstant()
    {
        byte[] texels = Fill(static (_, _) => (13, 77, 190, 201));
        for (double p = 0; p <= Size; p += 0.0625)
        {
            CollectionAssert.AreEqual(new byte[] { 13, 77, 190, 201 }, Sample(texels, p, Size - p));
        }
    }

    [TestMethod]
    public void TheOvershootAtAStepEdge_IsClamped()
    {
        byte[] texels = Fill(static (x, _) => x < 4 ? ((byte)0, (byte)0, (byte)0, (byte)255) : ((byte)255, (byte)255, (byte)255, (byte)255));

        // A quarter texel before the step the kernel goes below 0, a quarter after it above 255.
        Assert.AreEqual(0, Sample(texels, 3.25, 3.5)[0]);
        Assert.AreEqual(255, Sample(texels, 4.75, 3.5)[0]);
    }

    [TestMethod]
    public void RandomTexels_StayWithinOneStepOfTheDoubleKernel_AndPremultiplied()
    {
        var random = new Random(25_04_03);
        byte[] texels = Fill((_, _) =>
        {
            int a = random.Next(256);
            return ((byte)random.Next(a + 1), (byte)random.Next(a + 1), (byte)random.Next(a + 1), (byte)a);
        });

        for (int n = 0; n < 4000; n++)
        {
            // Positions on the 1/256 grid, where the table has the exact phase.
            double x = 0.5 + (random.Next(Size * 256) / 256.0);
            double y = 0.5 + (random.Next(Size * 256) / 256.0);
            int column = (int)Math.Floor(x - 0.5);
            int row = (int)Math.Floor(y - 0.5);
            double[] sum = new double[4];
            for (int j = row - 1; j <= row + 2; j++)
            {
                for (int i = column - 1; i <= column + 2; i++)
                {
                    double w = Kernel(x - 0.5 - i) * Kernel(y - 0.5 - j);
                    int o = ((Math.Clamp(j, 0, Size - 1) * Size) + Math.Clamp(i, 0, Size - 1)) * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        sum[c] += w * texels[o + c];
                    }
                }
            }

            double alpha = Math.Clamp(sum[3], 0, 255);
            byte[] pixel = Sample(texels, x, y);
            Assert.AreEqual(alpha, pixel[3], 1.0, $"alpha at {x},{y}");
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(Math.Clamp(sum[c], 0, alpha), pixel[c], 1.0, $"channel {c} at {x},{y}");
                Assert.IsLessThanOrEqualTo(pixel[3], pixel[c]);
            }
        }
    }
}
