// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Tests.Metafiles.Wmf;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>
/// The right-to-left layout and monochrome device bitmaps (T14.18.04). A layout mirrors at the reference device, which is 1000 pixels wide, so
/// the frame of these files is its last 100 pixels, as GDI records pictures of such a layout.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-409")]
[Requirement("FR-IMG-485")]
public sealed class RtlAndBitmap16Tests
{
    private const uint SourceCopy = 0x00CC0020;

    private static readonly byte[] s_header = EmfBuilder.Header(2, 2, 32);

    // Red and green above blue and white.
    private static readonly byte[] s_bits = EmfBuilder.Bytes(EmfBuilder.Pixels(2, 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF));

    private static EmfBuilder Mirrored(int layout)
    {
        return new EmfBuilder { Frame = [22860, 0, 25400, 2540] }.Record(115, layout).NoPen().Brush(1, 0x0000FF);
    }

    private static string Quarters(MetafileSampler image)
    {
        return $"{image.At(60, 20)} {image.At(80, 20)} {image.At(60, 40)} {image.At(80, 40)}";
    }

    [TestMethod]
    public void Shapes_AreMirroredAtTheDevice()
    {
        using var image = new MetafileSampler(Mirrored(1).Rectangle(10, 10, 30, 30).ToArray());
        Assert.AreEqual("FFFFFF FF0000 FFFFFF", $"{image.At(20, 20)} {image.At(80, 20)} {image.At(95, 20)}");
        Assert.IsEmpty(image.Codes);
    }

    [TestMethod]
    public void Bitmaps_AreMirrored_UnlessTheirOrientationIsKept()
    {
        using var turned = new MetafileSampler(Mirrored(1).Blt(77, [10, 10, 40, 40], SourceCopy, [0, 0, 2, 2], s_header, s_bits).ToArray());
        Assert.AreEqual("00FF00 FF0000 FFFFFF 0000FF", Quarters(turned));

        using var kept = new MetafileSampler(Mirrored(9).Blt(77, [10, 10, 40, 40], SourceCopy, [0, 0, 2, 2], s_header, s_bits).ToArray());
        Assert.AreEqual("FF0000 00FF00 0000FF FFFFFF", Quarters(kept));

        // GDI mirrors the pixels of StretchDIBits in both.
        using var stretched = new MetafileSampler(Mirrored(9).StretchDibits([10, 10, 40, 40], [0, 0, 2, 2], s_header, s_bits).ToArray());
        Assert.AreEqual("00FF00 FF0000 FFFFFF 0000FF", Quarters(stretched));
    }

    [TestMethod]
    public void Text_KeepsItsGlyphs_AndItsBoxIsMirrored()
    {
        (float left, float right) = Bounds(Mirrored(1).Font(2, -16, "Noto Sans").Select(2).Text(20, 50, "Hello"));
        Assert.AreEqual(80f, right, 1.5f);
        Assert.IsTrue(left is > 40 and < 60);

        // TA_RIGHT puts the box to the right of the mirrored point.
        (left, _) = Bounds(Mirrored(1).Record(22, 2).Font(2, -16, "Noto Sans").Select(2).Text(60, 50, "Hello"));
        Assert.AreEqual(40f, left, 2f);
    }

    private static (float Left, float Right) Bounds(EmfBuilder builder)
    {
        using var image = new MetafileSampler(builder.ToArray(), withFonts: true);
        (GlyphRun run, Matrix3x2 matrix) = image.Runs[0];
        RectangleF box = PathTransform.Transform(GlyphRunGeometry.GetOutline(run, SyntheticStyle.None), matrix).Bounds;
        Assert.IsGreaterThan(0f, matrix.M11);
        return (box.Left, box.Right);
    }

    [TestMethod]
    public void MonochromeDeviceBitmaps_Decode_AndOtherDepthsAreSkipped()
    {
        // A Bitmap16 of 8 by 1: type, width, height, bytes of a row, planes, bits, and the row, whose left half has set bits.
        byte[] bitmap = EmfBuilder.Bytes((short)0, (short)8, (short)1, (short)2, (byte)1, (byte)1, (byte)0xF0, (byte)0);
        using var image = new MetafileSampler(new WmfTests.Builder().Window().Record(0x0B23, SourceCopy, 1, 8, 0, 0, 40, 40, 10, 10, bitmap).ToArray());

        // Set bits take the background color, white, and clear bits the text color, black.
        Assert.AreEqual("FFFFFF 000000", $"{image.At(12, 20)} {image.At(40, 20)}");

        byte[] colors = EmfBuilder.Bytes((short)0, (short)2, (short)1, (short)8, (byte)1, (byte)32, 0, 0);
        using var skipped = new MetafileSampler(new WmfTests.Builder().Window().Record(0x0B23, SourceCopy, 1, 2, 0, 0, 40, 40, 10, 10, colors).ToArray());
        CollectionAssert.Contains(skipped.Codes, "PS1409");
    }
}
