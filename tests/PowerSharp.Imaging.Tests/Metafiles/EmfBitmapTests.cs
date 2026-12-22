// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>Tests of the bitmap, blend and gradient records (T14.05.06, spec 14 section 6.7.7).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-402")]
[Requirement("FR-IMG-403")]
[Requirement("FR-IMG-404")]
[Requirement("FR-IMG-405")]
[Requirement("RR-IMG-009")]
public sealed class EmfBitmapTests
{
    private const uint SourceCopy = 0x00CC0020;

    private static readonly byte[] s_header = EmfBuilder.Header(2, 2, 32);

    // Red and green above blue and white.
    private static readonly byte[] s_bits = EmfBuilder.Bytes(EmfBuilder.Pixels(2, 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF));

    private static EmfBuilder Ground(int color)
    {
        return new EmfBuilder().NoPen().Brush(1, color).Rectangle(0, 0, 100, 100);
    }

    private static string Quarters(MetafileSampler image)
    {
        return $"{image.At(20, 20)} {image.At(40, 20)} {image.At(20, 40)} {image.At(40, 40)}";
    }

    [TestMethod]
    public void StretchDiBits_BottomUpAndTopDown()
    {
        using var up = new MetafileSampler(new EmfBuilder().StretchDibits([10, 10, 40, 40], [0, 0, 2, 2], s_header, s_bits).ToArray());
        Assert.AreEqual("FF0000 00FF00 0000FF FFFFFF", Quarters(up));
        Assert.AreEqual(0f, up.AlphaAt(51, 20));

        byte[] topDown = EmfBuilder.Bytes(0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF);
        using var down = new MetafileSampler(new EmfBuilder().StretchDibits([10, 10, 40, 40], [0, 0, 2, 2], EmfBuilder.Header(2, -2, 32), topDown).ToArray());
        Assert.AreEqual("FF0000 00FF00 0000FF FFFFFF", Quarters(down));
    }

    [TestMethod]
    public void StretchDiBits_TakesPartsAndMirrors()
    {
        // The source counts from the lower left corner, so (0, 0, 1, 1) is the blue pixel.
        using var part = new MetafileSampler(new EmfBuilder().StretchDibits([10, 10, 40, 40], [0, 0, 1, 1], s_header, s_bits).ToArray());
        Assert.AreEqual("0000FF 0000FF 0000FF 0000FF", Quarters(part));

        using var mirrored = new MetafileSampler(new EmfBuilder().StretchDibits([50, 10, -40, 40], [0, 0, 2, 2], s_header, s_bits).ToArray());
        Assert.AreEqual("00FF00 FF0000 FFFFFF 0000FF", Quarters(mirrored));
    }

    [TestMethod]
    public void PaletteBitmap_WithIndexesOfTheLogicalPalette()
    {
        // Usage 1: the table of the bitmap has 16-bit indexes. The palette has red and green as entries 0 and 1, given as R, G, B, flags.
        byte[] header = [.. EmfBuilder.Header(8, 1, 1), 1, 0, 0, 0];
        byte[] body = EmfBuilder.Bytes(
            0, 0, -1, -1, 0, 0, 0, 0, 8, 1, 80, header.Length, 80 + header.Length, 4, 1, SourceCopy, 80, 10, header, 0xF0);
        byte[] data = new EmfBuilder().Record(49, 5, (short)0x300, (short)2, 0x000000FF, 0x0000FF00).Record(48, 5).Record(81, body).ToArray();
        using var image = new MetafileSampler(data);

        // Set bits are entry 1 of the table, which is the index 0: red.
        Assert.AreEqual("FF0000 00FF00", $"{image.At(5, 5)} {image.At(75, 5)}");
    }

    // The source pixel, the pattern 0xC0C0C0 and the ground 0x4080C0, combined with real bit operations or as the display list can show them.
    [TestMethod]
    [DataRow(0x00CC0020u, "FF0000", false)]
    [DataRow(0x00330008u, "00FFFF", false)]
    [DataRow(0x00000042u, "000000", false)]
    [DataRow(0x00FF0062u, "FFFFFF", false)]
    [DataRow(0x00F00021u, "00FF00", false)]
    [DataRow(0x00AA0029u, "4080C0", false)]
    [DataRow(0x008800C6u, "400000", false)]
    [DataRow(0x00EE0086u, "FF80C0", false)]
    [DataRow(0x00660046u, "BF80C0", false)]
    [DataRow(0x00550009u, "BF7F3F", false)]
    [DataRow(0x00E20746u, "FF0000", true)]
    public void TernaryRasterOperations(uint operation, string expected, bool isReported)
    {
        byte[] data = Ground(0xC08040).Brush(2, 0x00FF00).Blt(77, [10, 10, 40, 40], operation, [0, 0, 1, 1], s_header, s_bits).ToArray();
        using var image = new MetafileSampler(data);

        // BITBLT and STRETCHBLT count the source from the upper left corner of the bitmap: (0, 0) is red.
        Assert.AreEqual(expected, image.At(30, 30));
        Assert.AreEqual(isReported ? "PS1409" : "", string.Join(" ", image.Codes));
        Assert.AreEqual("4080C0", image.At(60, 60));
    }

    [TestMethod]
    public void PatBlt_HasNoSource()
    {
        using var image = new MetafileSampler(Ground(0xFFFFFF).Brush(2, 0x0000FF).Blt(76, [10, 10, 20, 20], 0x00F00021, [0, 0], null, null).ToArray());
        Assert.AreEqual("FF0000", image.At(20, 20));
        Assert.AreEqual("FFFFFF", image.At(35, 20));
    }

    [TestMethod]
    [DataRow(0x01FF0000u, 127)]
    [DataRow(0x01800000u, 191)]
    [DataRow(0x00800000u, 127)]
    public void AlphaBlend_WithPixelAndConstantOpacity(uint blend, int expected)
    {
        // Blue over white. The opacity is that of the pixel, 128 / 255, times the constant, 255 or 128 of 255, or for an opaque bitmap the
        // constant alone. Red and green are what is left of the white, 255 * (1 - opacity), and blue stays full.
        uint pixel = blend >> 24 == 1 ? 0x80000080 : 0x000000FF;
        byte[] data = Ground(0xFFFFFF).Blt(114, [10, 10, 40, 40], blend, [0, 0, 1, 1], EmfBuilder.Header(1, 1, 32), EmfBuilder.Bytes(pixel)).ToArray();
        using var image = new MetafileSampler(data);
        string actual = image.At(30, 30);
        Assert.AreEqual(expected, Convert.ToInt32(actual[..2], 16), 1, actual);
        Assert.AreEqual(expected, Convert.ToInt32(actual[2..4], 16), 1, actual);
        Assert.AreEqual(255, Convert.ToInt32(actual[4..], 16), 1, actual);
    }

    [TestMethod]
    public void TransparentBlt_LeavesOutTheKeyColor()
    {
        byte[] data = Ground(0x808080).Blt(116, [10, 10, 40, 40], 0x0000FF, [0, 0, 2, 2], s_header, s_bits).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("808080 00FF00 0000FF FFFFFF", Quarters(image));
    }

    [TestMethod]
    public void MaskBlt_ChoosesBetweenTwoOperations()
    {
        // Set bits of the mask use the foreground operation, SRCCOPY; the others keep the ground, 0xAA.
        byte[] mask = EmfBuilder.Header(2, 1, 1, 0, 0xFFFFFF);
        const int Fixed = 128;
        byte[] source = EmfBuilder.Header(2, 1, 32);
        byte[] bits = EmfBuilder.Bytes(0xFF0000, 0xFF0000);
        int next = Fixed + source.Length + bits.Length;
        byte[] data = Ground(0x808080).Bounded(
            78, 10, 10, 2, 1, 0xAACC0020u, 0, 0, 1f, 0f, 0f, 1f, 0f, 0f, 0xFFFFFF, 0, Fixed, source.Length, Fixed + source.Length, bits.Length,
            0, 0, 0, next, mask.Length, next + mask.Length, 4, source, bits, mask, 0x80).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000", image.At(10.5f, 10.5f));
        Assert.AreEqual("808080", image.At(11.5f, 10.5f));
    }

    [TestMethod]
    public void PlgBlt_FillsAParallelogram()
    {
        // Upper left (50, 10), upper right (90, 50), lower left (10, 50): the square stands on a corner.
        byte[] data = new EmfBuilder().Bounded(
            79, 50, 10, 90, 50, 10, 50, 0, 0, 2, 2, 1f, 0f, 0f, 1f, 0f, 0f, 0xFFFFFF, 0, 140, s_header.Length, 140 + s_header.Length, s_bits.Length,
            0, 0, 0, 0, 0, 0, 0, s_header, s_bits).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000 00FF00 0000FF", $"{image.At(50, 30)} {image.At(70, 50)} {image.At(30, 50)}");
        Assert.AreEqual(0f, image.AlphaAt(20, 20));
    }

    [TestMethod]
    public void SetDiBitsToDevice_HasTheSizeOfThePixels()
    {
        byte[] data = new EmfBuilder().Bounded(
            80, 10, 10, 0, 0, 2, 2, 76, s_header.Length, 76 + s_header.Length, s_bits.Length, 0, 0, 2, s_header, s_bits).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000 00FF00 0000FF", $"{image.At(10.5f, 10.5f)} {image.At(11.5f, 10.5f)} {image.At(10.5f, 11.5f)}");
        Assert.AreEqual(0f, image.AlphaAt(12.5f, 10.5f));
    }

    // BLACKONWHITE 1 and COLORONCOLOR 3 drop pixels, HALFTONE 4 smooths.
    [TestMethod]
    [DataRow(1, ImageInterpolation.Nearest)]
    [DataRow(3, ImageInterpolation.Nearest)]
    [DataRow(4, ImageInterpolation.Bilinear)]
    public void StretchModes(int mode, ImageInterpolation expected)
    {
        using var image = new MetafileSampler(new EmfBuilder().Record(21, mode).StretchDibits([10, 10, 40, 40], [0, 0, 2, 2], s_header, s_bits).ToArray());
        foreach (Command command in image.Image.Content.Commands)
        {
            if (command.Opcode == Opcode.DrawImage)
            {
                Assert.AreEqual(expected, command.AsDrawImage(image.Image.Content.Payloads).Interpolation);
                return;
            }
        }

        Assert.Fail("No image.");
    }

    [TestMethod]
    public void EqualBitmaps_AreOneResource()
    {
        EmfBuilder builder = new EmfBuilder().StretchDibits([10, 10, 40, 40], [0, 0, 2, 2], s_header, s_bits).StretchDibits([50, 10, 40, 40], [0, 0, 2, 2], s_header, s_bits);
        using var image = new MetafileSampler(builder.ToArray());
        Assert.AreEqual(1, image.Image.Content.Resources.ImageCount);
    }

    private static byte[] Vertex(int x, int y, int color)
    {
        return EmfBuilder.Bytes(x, y, (ushort)((color >> 8) & 0xFF00), (ushort)(color & 0xFF00), (ushort)((color << 8) & 0xFF00), (ushort)0);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void GradientRectangles_AreLinearGradients(int mode)
    {
        byte[] data = new EmfBuilder().Bounded(118, 2, 1, mode, Vertex(10, 20, 0xFF0000), Vertex(90, 80, 0x0000FF), 0, 1).ToArray();
        using var image = new MetafileSampler(data);
        LinearGradientPaint paint = image.Image.Content.Resources.Paints.Count == 1 ? FirstPaint(image) : throw new AssertFailedException("paints");
        Assert.AreEqual(new PointF(10, 20), paint.Start);
        Assert.AreEqual(mode == 0 ? new PointF(90, 20) : new PointF(10, 80), paint.End);

        // The middle has half of both colors.
        string middle = image.At(50, 50);
        Assert.AreEqual(127.5, Convert.ToInt32(middle[..2], 16), 0.6, middle);
        Assert.AreEqual("00", middle[2..4]);
        Assert.AreEqual(127.5, Convert.ToInt32(middle[4..], 16), 0.6, middle);
        Assert.AreEqual(0f, image.AlphaAt(5, 50));
    }

    private static LinearGradientPaint FirstPaint(MetafileSampler image)
    {
        foreach (Command command in image.Image.Content.Commands)
        {
            if (command.Opcode == Opcode.FillPath)
            {
                return (LinearGradientPaint)image.Image.Content.Resources.Paints[command.AsFillPath().Paint];
            }
        }

        throw new AssertFailedException("No fill.");
    }

    [TestMethod]
    public void GradientTriangle_MixesTheCorners()
    {
        byte[] data = new EmfBuilder().Bounded(118, 3, 1, 2, Vertex(0, 0, 0xFF0000), Vertex(90, 0, 0x00FF00), Vertex(0, 90, 0x0000FF), 0, 1, 2).ToArray();
        using var image = new MetafileSampler(data);

        // A third of each at the center (30, 30); outside of the long side nothing.
        string middle = image.At(30, 30);
        foreach (int i in Enumerable.Range(0, 3))
        {
            Assert.AreEqual(85, Convert.ToInt32(middle.Substring(i * 2, 2), 16), 4, middle);
        }

        Assert.AreEqual(0f, image.AlphaAt(60, 60));
    }

    [TestMethod]
    public void DamagedBitmap_IsReported_AndLaterRecordsDraw()
    {
        byte[] data = new EmfBuilder().StretchDibits([10, 10, 40, 40], [0, 0, 2, 2], s_header, [1, 2]).NoPen().Brush(1, 0x0000FF).Rectangle(60, 60, 70, 70).ToArray();
        using var image = new MetafileSampler(data);
        Assert.IsNotEmpty(image.Codes);
        Assert.AreEqual("FF0000", image.At(65, 65));
    }
}
