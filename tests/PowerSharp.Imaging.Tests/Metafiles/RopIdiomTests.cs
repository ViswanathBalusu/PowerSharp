// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging.Tests.Metafiles.Wmf;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>
/// The transparent blit of clip art (T14.18.03): the bitmap with SRCINVERT, the mask with SRCAND and the bitmap with SRCINVERT again show the
/// bitmap where the mask is black and leave the ground where it is white.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-402")]
[Requirement("FR-IMG-408")]
public sealed class RopIdiomTests
{
    private const uint Invert = 0x00660046;
    private const uint And = 0x008800C6;

    private static readonly byte[] s_header = EmfBuilder.Header(2, 2, 32);

    // Red and green above blue and white.
    private static readonly byte[] s_bits = EmfBuilder.Bytes(EmfBuilder.Pixels(2, 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF));

    // One bit per pixel: black and white above white and black, stored from the bottom up.
    private static readonly byte[] s_maskHeader = EmfBuilder.Header(2, 2, 1, 0x000000, 0xFFFFFF);
    private static readonly byte[] s_mask = [0x80, 0, 0, 0, 0x40, 0, 0, 0];

    private static readonly int[] s_place = [10, 10, 40, 40];
    private static readonly int[] s_whole = [0, 0, 2, 2];

    private static EmfBuilder Ground()
    {
        return new EmfBuilder().NoPen().Brush(1, 0xC08040).Rectangle(0, 0, 100, 100);
    }

    private static string Quarters(MetafileSampler image)
    {
        return $"{image.At(20, 20)} {image.At(40, 20)} {image.At(20, 40)} {image.At(40, 40)}";
    }

    [TestMethod]
    public void TheThreeRecords_DrawAMaskedBitmap()
    {
        using var image = new MetafileSampler(Ground()
            .StretchDibits(s_place, s_whole, s_header, s_bits, Invert)
            .StretchDibits(s_place, s_whole, s_maskHeader, s_mask, And)
            .StretchDibits(s_place, s_whole, s_header, s_bits, Invert)
            .ToArray());
        Assert.AreEqual("FF0000 4080C0 4080C0 FFFFFF", Quarters(image));
        Assert.IsEmpty(image.Codes);
    }

    [TestMethod]
    public void RecordsThatOnlySetColors_MayStandBetween()
    {
        using var image = new MetafileSampler(Ground()
            .Blt(77, s_place, Invert, s_whole, s_header, s_bits)
            .Record(24, 0).Record(25, 0xFFFFFF)
            .Blt(77, s_place, And, s_whole, s_maskHeader, s_mask)
            .Blt(77, s_place, Invert, s_whole, s_header, s_bits)
            .ToArray());
        Assert.AreEqual("FF0000 4080C0 4080C0 FFFFFF", Quarters(image));
    }

    [TestMethod]
    public void AnotherDrawingRecordBetween_IsNoIdiom()
    {
        using var image = new MetafileSampler(Ground()
            .StretchDibits(s_place, s_whole, s_header, s_bits, Invert)
            .Rectangle(60, 60, 70, 70)
            .StretchDibits(s_place, s_whole, s_maskHeader, s_mask, And)
            .StretchDibits(s_place, s_whole, s_header, s_bits, Invert)
            .ToArray());
        // Bitmaps of full colors blend to the same result, but the records are drawn one by one.
        StringAssert.Contains(DisplayListTextWriter.ToText(image.Image.Content), "Difference", StringComparison.Ordinal);
    }

    [TestMethod]
    public void AnotherPlace_IsNoIdiom()
    {
        using var image = new MetafileSampler(Ground()
            .StretchDibits(s_place, s_whole, s_header, s_bits, Invert)
            .StretchDibits([50, 50, 40, 40], s_whole, s_maskHeader, s_mask, And)
            .StretchDibits(s_place, s_whole, s_header, s_bits, Invert)
            .ToArray());

        // Twice inverted is the ground.
        Assert.AreEqual("4080C0 4080C0 4080C0 4080C0", Quarters(image));
    }

    [TestMethod]
    public void TheIdiomOfAWindowsMetafile()
    {
        byte[] color = [.. s_header, .. s_bits];
        byte[] mask = [.. s_maskHeader, .. s_mask];
        byte[] data = new WmfTests.Builder().Window().NoPen(0).Brush(0xC08040).Select(1).Rectangle(0, 0, 100, 100)
            .Record(0x0F43, Invert, 0, 2, 2, 0, 0, 40, 40, 10, 10, color)
            .Record(0x0F43, And, 0, 2, 2, 0, 0, 40, 40, 10, 10, mask)
            .Record(0x0F43, Invert, 0, 2, 2, 0, 0, 40, 40, 10, 10, color)
            .ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000 4080C0 4080C0 FFFFFF", Quarters(image));
    }
}
