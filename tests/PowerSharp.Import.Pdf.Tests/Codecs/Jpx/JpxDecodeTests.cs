// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jpx;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Codecs.Jpx;

/// <summary>
/// Tests of the wavelets, the component transformations and complete JPEG 2000 images (T31.10.04). The codestream of section J.10 and the tables of section
/// J.4 of ITU-T T.800 are data of the standard; the other images come from <see cref="JpxEncoder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-068")]
public sealed class JpxDecodeTests
{
    internal static int Sample(JpxTestComponent component, int c, int x, int y)
    {
        // A gradient with edges and some noise.
        int range = 1 << component.Depth;
        uint noise = (uint)((x * 73856093) ^ (y * 19349663) ^ (c * 83492791));
        double value = ((x + (2 * y) + (c * 9)) % 64 / 64.0 * 0.7) + (x / 7 % 2 == y / 5 % 2 ? 0.2 : 0) + ((noise >> 3) % 16 / 160.0);
        return Math.Clamp((int)(value * range), 0, range - 1) - (component.Signed ? range / 2 : 0);
    }

    private static JpxImage Decode(byte[] data, int components, long maxPixels = 1 << 20)
    {
        JpxWork work = JpxHeaderTests.Work(maxPixels);
        var header = CodestreamHeader.Read(data, work);
        Assert.IsNotNull(header);
        JpxImage? image = JpxDecoder.Decode(header, [.. Enumerable.Range(0, components)], work, out bool damaged);
        Assert.IsNotNull(image);
        Assert.IsFalse(damaged);
        return image;
    }

    private static int LargestDifference(JpxEncoder encoder)
    {
        JpxImage image = Decode(encoder.Encode((c, x, y) => Sample(encoder.Components[c], c, x, y)), encoder.Components.Length);
        Assert.AreEqual(1, image.ReducedBy);
        int largest = 0;
        for (int c = 0; c < encoder.Components.Length; c++)
        {
            JpxPlane plane = image.Planes[c]!;
            JpxTestComponent component = encoder.Components[c];
            Assert.AreEqual((encoder.Right + component.StepX - 1) / component.StepX, plane.Area.X1);
            Assert.AreEqual((encoder.Top + component.StepY - 1) / component.StepY, plane.Area.Y0);
            for (int i = 0; i < plane.Samples.Length; i++)
            {
                int x = (int)(plane.Area.X0 + (i % plane.Area.Width));
                int y = (int)(plane.Area.Y0 + (i / plane.Area.Width));
                int expected = Sample(component, c, x, y) + (component.Signed ? 1 << (component.Depth - 1) : 0);
                largest = Math.Max(largest, Math.Abs(plane.Samples[i] - expected));
            }
        }

        return largest;
    }

    internal static void AssertExact(JpxEncoder encoder)
    {
        Assert.AreEqual(0, LargestDifference(encoder));
    }

    [TestMethod]
    public void Decode_CodestreamOfTheStandard()
    {
        JpxImage image = Decode(JpxAnnexJ.Codestream, 1);
        Assert.AreEqual((1, 9), (image.Width, image.Height));
        Assert.AreSequenceEqual(JpxAnnexJ.Samples, image.Planes[0]!.Samples);
    }

    [TestMethod]
    public void Wavelet_TablesOfTheStandard()
    {
        const int Width = 13;
        int[][] source = JpxAnnexJ.Table(JpxAnnexJ.Source);
        JpxRectangle[] levels = [new(0, 0, 4, 5), new(0, 0, 7, 9), new(0, 0, Width, 17)];

        int[] exact = Arrange(JpxAnnexJ.Reversible);
        Wavelet.ReconstructReversible(exact, levels);
        Assert.AreSequenceEqual(source.SelectMany(static row => row).ToArray(), exact);

        // The printed coefficients of the 9-7 transformation are rounded, which moves the samples by a little more than one.
        float[] rounded = [.. Arrange(JpxAnnexJ.Irreversible).Select(static value => (float)value)];
        Wavelet.ReconstructIrreversible(rounded, levels);
        Assert.IsLessThan(2f, rounded.Zip(source.SelectMany(static row => row), static (a, b) => Math.Abs(a - b)).Max());

        // The transformation of the encoder of the tests gives the tables too, so the exact values of the 9-7 filters are checked by both directions.
        foreach (bool reversible in (bool[])[true, false])
        {
            Dictionary<(int, int), Dictionary<(int U, int V), double>> bands = JpxEncoder.Analyze((x, y) => source[y][x], (0, 0, Width, 17), 2, reversible);
            int index = 0;
            foreach ((int level, int kind) in ((int, int)[])[(2, 0), (2, 1), (2, 2), (2, 3), (1, 1), (1, 2), (1, 3)])
            {
                int[][] table = JpxAnnexJ.Table((reversible ? JpxAnnexJ.Reversible : JpxAnnexJ.Irreversible)[index++]);
                foreach (((int u, int v), double value) in bands[(level, kind)])
                {
                    Assert.IsLessThanOrEqualTo(0.501, Math.Abs(value - table[v][u]), $"{reversible} {level} {kind} {u} {v}");
                }
            }
        }

        static int[] Arrange(string[] tables)
        {
            int[] result = new int[Width * 17];
            (int, int)[] corners = [(0, 0), (4, 0), (0, 5), (4, 5), (7, 0), (0, 9), (7, 9)];
            for (int i = 0; i < tables.Length; i++)
            {
                int[][] table = JpxAnnexJ.Table(tables[i]);
                for (int v = 0; v < table.Length; v++)
                {
                    table[v].CopyTo(result, ((corners[i].Item2 + v) * Width) + corners[i].Item1);
                }
            }

            return result;
        }
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(1, 9)]
    [DataRow(17, 1)]
    [DataRow(2, 3)]
    [DataRow(37, 41)]
    public void Decode_Reversible_IsExact(int width, int height)
    {
        for (int levels = 0; levels <= 6; levels += 2)
        {
            // Odd offsets, for areas that begin with a high-pass coefficient.
            AssertExact(new JpxEncoder { Right = width, Bottom = height, Levels = levels });
            AssertExact(new JpxEncoder { Left = 3, Top = 5, Right = width + 3, Bottom = height + 5, Levels = levels, TileLeft = 1, TileTop = 2 });
        }
    }

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(5, true)]
    [DataRow(12, false)]
    [DataRow(16, false)]
    [DataRow(16, true)]
    public void Decode_EachDepth(int depth, bool isSigned)
    {
        AssertExact(new JpxEncoder { Right = 30, Bottom = 21, Components = [new(depth, isSigned)] });
        Assert.IsLessThanOrEqualTo(1, LargestDifference(new JpxEncoder { Right = 30, Bottom = 21, Components = [new(depth, isSigned)], Reversible = false }));
    }

    [TestMethod]
    public void Decode_Irreversible_IsClose()
    {
        foreach (bool derived in (bool[])[false, true])
        {
            foreach (int levels in (int[])[0, 1, 4])
            {
                var encoder = new JpxEncoder { Left = 1, Right = 50, Bottom = 40, Levels = levels, Reversible = false, Derived = derived };
                Assert.IsLessThanOrEqualTo(1, LargestDifference(encoder), $"{derived} {levels}");
            }
        }

        // With steps of about 2 the error grows, but not beyond some steps.
        Assert.IsInRange(1, 8, LargestDifference(new JpxEncoder { Right = 50, Bottom = 40, Reversible = false, Precision = -1 }));
    }

    [TestMethod]
    public void Decode_ComponentTransformations()
    {
        JpxTestComponent[] components = [new(8), new(8), new(8), new(4, false, 2, 2)];
        AssertExact(new JpxEncoder { Right = 33, Bottom = 20, Components = components, Transform = true });
        Assert.IsLessThanOrEqualTo(1, LargestDifference(new JpxEncoder { Right = 33, Bottom = 20, Components = components, Transform = true, Reversible = false }));
    }

    [TestMethod]
    public void Decode_RegionOfInterest()
    {
        AssertExact(new JpxEncoder { Right = 33, Bottom = 20, RegionShift = 12 });
        Assert.IsLessThanOrEqualTo(1, LargestDifference(new JpxEncoder { Right = 33, Bottom = 20, RegionShift = 16, Reversible = false }));
    }

    [TestMethod]
    public void Decode_BlockStyles_InLayers()
    {
        for (int style = 0; style < 64; style += 5)
        {
            AssertExact(new JpxEncoder { Right = 40, Bottom = 30, Style = style, Layers = 1 + (style % 7), Components = [new(12)] });
        }
    }

    [TestMethod]
    public void Decode_AboveThePixelLimit_GivesALowerResolution()
    {
        var encoder = new JpxEncoder { Left = 3, Top = 1, Right = 67, Bottom = 50, Levels = 3, TileWidth = 40, TileHeight = 33 };
        byte[] data = encoder.Encode(static (_, x, y) => (x * 3) + y);
        foreach ((int levels, long limit) in ((int, long)[])[(1, 1000), (2, 250), (3, 100)])
        {
            JpxImage image = Decode(data, 1, limit);
            Assert.AreEqual(1 << levels, image.ReducedBy);
            Assert.IsLessThanOrEqualTo(limit, (long)image.Width * image.Height);

            // The first tile is transformed on its own.
            Dictionary<(int U, int V), double> low = JpxEncoder.Analyze(static (x, y) => (x * 3) + y - 128, (3, 1, 40, 33), levels, true)[(levels, 0)];
            JpxPlane plane = image.Planes[0]!;
            foreach (((int u, int v), double value) in low)
            {
                Assert.AreEqual(Math.Clamp(value + 128, 0, 255), plane.Samples[(int)(((v - plane.Area.Y0) * plane.Area.Width) + u - plane.Area.X0)]);
            }
        }

        JpxWork work = JpxHeaderTests.Work(20);
        Assert.IsNull(JpxDecoder.Decode(CodestreamHeader.Read(data, work)!, [0], work, out _));
        Assert.IsTrue(work.IsExceeded);
    }

    [TestMethod]
    public void ReadRow_RepeatsTheSamplesOfASubsampledComponent()
    {
        var encoder = new JpxEncoder { Left = 1, Right = 9, Bottom = 4, Levels = 0, Components = [new(8), new(8, false, 2, 2)] };
        JpxImage image = Decode(encoder.Encode(static (c, x, y) => c == 0 ? x : (10 * y) + x), 2);
        ushort[] row = new ushort[image.Width];

        // The first sample is at column 2 of the reference grid and stands for column 1 too.
        image.ReadRow(1, 3, row);
        Assert.AreSequenceEqual<ushort>([11, 11, 11, 12, 12, 13, 13, 14], row);
        image.ReadRow(0, 3, row);
        Assert.AreSequenceEqual<ushort>([1, 2, 3, 4, 5, 6, 7, 8], row);
    }

    [TestMethod]
    public void Decode_CutOrChangedData_NeverFails()
    {
        byte[] data = new JpxEncoder { Right = 40, Bottom = 30, Layers = 2, TileWidth = 25, Style = JpxEncoder.Symbols, Transform = true, Components = [new(8), new(8), new(8)] }
            .Encode(static (c, x, y) => ((x * y) + c) & 0xFF);
        var random = new Random(7);
        for (int i = 0; i < 600; i++)
        {
            byte[] changed = i % 3 == 0 ? data[..random.Next(data.Length)] : [.. data];
            for (int j = 0; j < i % 3 && changed.Length > 0; j++)
            {
                changed[random.Next(i % 2 == 0 ? Math.Min(140, changed.Length) : changed.Length)] = (byte)random.Next(256);
            }

            JpxWork work = JpxHeaderTests.Work(5000);
            if (CodestreamHeader.Read(changed, work) is { } header)
            {
                JpxImage? image = JpxDecoder.Decode(header, [0], work, out _);
                Assert.IsTrue(image is null || (long)image.Width * image.Height <= 5000);
            }
        }
    }
}
