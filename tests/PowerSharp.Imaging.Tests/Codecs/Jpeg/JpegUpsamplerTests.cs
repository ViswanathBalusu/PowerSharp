// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of <see cref="JpegUpsampler"/> (T14.03.04, FR-IMG-252): sampling factors 1 to 4 in any combination, triangular filtering of 2:1
/// ratios in one or both directions, replication of every other ratio, edge samples, and no reading of the padding of the last blocks.
/// The expected rows come from <see cref="JpegColorReference"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-252")]
public sealed class JpegUpsamplerTests
{
    private const int Poison = 7;

    // Samples in the range of 20 to 230 that differ from neighbour to neighbour.
    private static int Pattern(int x, int y)
    {
        return 20 + ((((x * 37) + (y * 91) + (x * y * 13)) % 211) & 0xFF);
    }

    private static RasterImage CreatePlane(JpegComponent component)
    {
        var plane = RasterImage.Create(component.PaddedBlocksPerLine * 8, component.PaddedBlocksPerColumn * 8, PixelFormat.Gray8);
        for (int y = 0; y < plane.Height; y++)
        {
            Span<byte> row = plane.GetRowSpan(y);
            for (int x = 0; x < plane.Width; x++)
            {
                row[x] = x < component.Width && y < component.Height ? (byte)Pattern(x, y) : (byte)Poison;
            }
        }

        return plane;
    }

    private static void AssertUpsampling(int hi, int vi, int hmax, int vmax, int width, int height, JpegUpsampling expectedKind)
    {
        // The first component carries the finest factors so that the second has the ratios under test.
        byte[] components = [1, (byte)((hmax << 4) | vmax), 0, 2, (byte)((hi << 4) | vi), 0];
        var frame = JpegFrame.Create(JpegBytes.Sof0, 8, width, height, components);
        JpegComponent component = frame.Components[1];
        Assert.AreEqual(hmax, frame.MaxHorizontalSampling);
        Assert.AreEqual(vmax, frame.MaxVerticalSampling);
        var upsampler = new JpegUpsampler(component, hmax, vmax, width);
        Assert.AreEqual(expectedKind, upsampler.Kind);

        using RasterImage plane = CreatePlane(component);
        byte[] row = new byte[width + 3];
        for (int y = 0; y < height; y++)
        {
            Array.Fill(row, (byte)0xEE);
            upsampler.ReadRow(plane, y, row);
            for (int x = 0; x < width; x++)
            {
                int expected = JpegColorReference.Sample(Pattern, component.Width, component.Height, hi, vi, hmax, vmax, x, y);
                Assert.AreEqual(expected, row[x], $"{hi}x{vi} of {hmax}x{vmax}, image {width}x{height}, pixel ({x}, {y})");
            }

            Assert.AreEqual(0xEE, row[width], "The row must not be written past the width of the image.");
        }
    }

    [TestMethod]
    [DataRow(1, 1, 1, 1, 17, 9, "Copy")]
    [DataRow(2, 2, 2, 2, 17, 9, "Copy")]
    [DataRow(1, 1, 2, 1, 17, 9, "Horizontal")]
    [DataRow(1, 1, 2, 1, 16, 8, "Horizontal")]
    [DataRow(2, 1, 4, 1, 33, 5, "Horizontal")]
    [DataRow(2, 3, 4, 3, 41, 12, "Horizontal")]
    [DataRow(1, 1, 1, 2, 17, 9, "Vertical")]
    [DataRow(3, 1, 3, 2, 20, 7, "Vertical")]
    [DataRow(1, 2, 1, 4, 9, 33, "Vertical")]
    [DataRow(1, 1, 2, 2, 17, 9, "Both")]
    [DataRow(1, 1, 2, 2, 16, 16, "Both")]
    [DataRow(1, 1, 2, 2, 1, 1, "Both")]
    [DataRow(2, 2, 4, 4, 37, 27, "Both")]
    [DataRow(2, 1, 4, 2, 50, 19, "Both")]
    public void ReadRow_TwoToOneRatios_UseTheTriangularFilter(int hi, int vi, int hmax, int vmax, int width, int height, string kind)
    {
        AssertUpsampling(hi, vi, hmax, vmax, width, height, Enum.Parse<JpegUpsampling>(kind));
    }

    [TestMethod]
    [DataRow(1, 1, 4, 1, 70, 10)]
    [DataRow(1, 1, 3, 1, 50, 9)]
    [DataRow(1, 1, 4, 4, 33, 33)]
    [DataRow(1, 1, 3, 3, 25, 25)]
    [DataRow(1, 1, 1, 4, 9, 33)]
    [DataRow(1, 1, 1, 3, 9, 25)]
    [DataRow(2, 2, 3, 3, 40, 40)]
    [DataRow(3, 3, 4, 4, 45, 37)]
    [DataRow(3, 1, 4, 1, 45, 7)]
    [DataRow(1, 1, 2, 3, 21, 22)]
    [DataRow(1, 1, 4, 2, 70, 19)]
    [DataRow(2, 1, 3, 2, 31, 31)]
    public void ReadRow_OtherRatios_ReplicateSamples(int hi, int vi, int hmax, int vmax, int width, int height)
    {
        AssertUpsampling(hi, vi, hmax, vmax, width, height, JpegUpsampling.Replicate);
    }

    [TestMethod]
    public void ReadRow_Horizontal_HasTheWeightsOfTheTriangleAtTheEdges()
    {
        // A single row of samples 10, 100, 40: the outputs are (3a + p + 1) >> 2 and (3a + n + 2) >> 2 with the edge sample repeated.
        var frame = JpegFrame.Create(JpegBytes.Sof0, 8, 6, 1, [1, 0x21, 0, 2, 0x11, 0]);
        JpegComponent component = frame.Components[1];
        using var plane = RasterImage.Create(component.PaddedBlocksPerLine * 8, component.PaddedBlocksPerColumn * 8, PixelFormat.Gray8);
        Span<byte> samples = plane.GetRowSpan(0);
        samples[0] = 10;
        samples[1] = 100;
        samples[2] = 40;
        byte[] row = new byte[6];

        new JpegUpsampler(component, 2, 1, 6).ReadRow(plane, 0, row);

        // 10: (30 + 10 + 1) >> 2 = 10 and (30 + 100 + 2) >> 2 = 33; 100: (300 + 10 + 1) >> 2 = 77 and (300 + 40 + 2) >> 2 = 85;
        // 40: (120 + 100 + 1) >> 2 = 55 and (120 + 40 + 2) >> 2 = 40.
        CollectionAssert.AreEqual(new byte[] { 10, 33, 77, 85, 55, 40 }, row);
    }

    [TestMethod]
    public void ReadRow_BothDirections_HasTheWeightsOfTheTriangle()
    {
        // A 2 × 2 component 10 20 / 30 90 becomes 4 × 4 samples; the first row of output pairs the first row of input with the repeated edge.
        var frame = JpegFrame.Create(JpegBytes.Sof0, 8, 4, 4, [1, 0x22, 0, 2, 0x11, 0]);
        JpegComponent component = frame.Components[1];
        using var plane = RasterImage.Create(component.PaddedBlocksPerLine * 8, component.PaddedBlocksPerColumn * 8, PixelFormat.Gray8);
        plane.GetRowSpan(0)[0] = 10;
        plane.GetRowSpan(0)[1] = 20;
        plane.GetRowSpan(1)[0] = 30;
        plane.GetRowSpan(1)[1] = 90;
        var upsampler = new JpegUpsampler(component, 2, 2, 4);
        byte[] row = new byte[4];

        // Row 0: sums 3 × row 0 + row 0 = 40, 80; pairs (3 s + s' + 8) >> 4 and (3 s + s' + 7) >> 4: (120 + 40 + 8) >> 4 = 10, (120 + 80 + 7) >> 4 = 12,
        // (240 + 40 + 8) >> 4 = 18, (240 + 80 + 7) >> 4 = 20.
        upsampler.ReadRow(plane, 0, row);
        CollectionAssert.AreEqual(new byte[] { 10, 12, 18, 20 }, row);

        // Row 1: sums 3 × row 0 + row 1 = 60, 150: (180 + 60 + 8) >> 4 = 15, (180 + 150 + 7) >> 4 = 21, (450 + 60 + 8) >> 4 = 32, (450 + 150 + 7) >> 4 = 37.
        upsampler.ReadRow(plane, 1, row);
        CollectionAssert.AreEqual(new byte[] { 15, 21, 32, 37 }, row);

        // Row 2: sums 3 × row 1 + row 0 = 100, 290: (300 + 100 + 8) >> 4 = 25, (300 + 290 + 7) >> 4 = 37, (870 + 100 + 8) >> 4 = 61,
        // (870 + 290 + 7) >> 4 = 72. Row 3: sums 3 × row 1 + row 1 = 120, 360: 30, 45, 75, 90.
        upsampler.ReadRow(plane, 2, row);
        CollectionAssert.AreEqual(new byte[] { 25, 37, 61, 72 }, row);
        upsampler.ReadRow(plane, 3, row);
        CollectionAssert.AreEqual(new byte[] { 30, 45, 75, 90 }, row);
    }

    [TestMethod]
    public void ReadRow_ConstantComponents_KeepTheirValueWhateverTheRatio()
    {
        foreach ((int hi, int vi, int hmax, int vmax) in new[] { (1, 1, 2, 2), (1, 1, 2, 1), (1, 1, 1, 2), (1, 1, 4, 1), (3, 2, 4, 4) })
        {
            var frame = JpegFrame.Create(JpegBytes.Sof0, 8, 29, 21, [1, (byte)((hmax << 4) | vmax), 0, 2, (byte)((hi << 4) | vi), 0]);
            JpegComponent component = frame.Components[1];
            using var plane = RasterImage.Create(component.PaddedBlocksPerLine * 8, component.PaddedBlocksPerColumn * 8, PixelFormat.Gray8);
            for (int y = 0; y < plane.Height; y++)
            {
                plane.GetRowSpan(y).Fill(173);
            }

            var upsampler = new JpegUpsampler(component, hmax, vmax, 29);
            byte[] row = new byte[29];
            for (int y = 0; y < 21; y++)
            {
                upsampler.ReadRow(plane, y, row);
                Assert.IsTrue(row.All(static v => v == 173), $"{hi}x{vi} of {hmax}x{vmax}, row {y}");
            }
        }
    }
}
