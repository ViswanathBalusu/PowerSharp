// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Color;
using static PowerSharp.Testing.Fonts.ColorTestFont;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>Pictures of <c>sbix</c> and <c>CBDT</c> (T12.16.04, FR-LYT-337).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BitmapGlyphTests
{
    [TestMethod]
    [Requirement("FR-LYT-337")]
    [DataRow(1f, 10)]
    [DataRow(10f, 10)]
    [DataRow(10.5f, 20)]
    [DataRow(40f, 40)]
    [DataRow(500f, 40)]
    public void Strike_IsTheSmallestThatIsLargeEnough(float pixelsPerEm, int expected)
    {
        FontFace face = FontFace.Load(Create(("sbix", Sbix((20, Png(255, 0, 0)), (40, Png(0, 255, 0)), (10, Png(0, 0, 255))))))[0];

        ColorGlyphBitmap bitmap = face.GetBitmapGlyph(4, pixelsPerEm)!;

        Assert.AreEqual((ColorGlyphFormats.Sbix, expected), (bitmap.Format, bitmap.PixelsPerEm));
        Assert.IsNull(face.GetBitmapGlyph(1, pixelsPerEm));
    }

    /// <summary>The picture has 10 pixels in a strike of 20, so it is half an em wide; it lies 4 pixels to the right and 2 down.</summary>
    [TestMethod]
    [Requirement("FR-LYT-337")]
    public void Sbix_IsPlacedFromItsLowerLeftCorner()
    {
        using var scene = new ColorGlyphScene(ColorGlyphScene.Blank, [("sbix", Sbix((20, Png(255, 0, 0))))]);

        Assert.AreEqual((255, 255, 255), scene.At(17, 5));
        Assert.AreEqual((255, 0, 0), scene.At(23, 5));
        Assert.AreEqual((255, 0, 0), scene.At(66, -6));
        Assert.AreEqual((255, 255, 255), scene.At(73, 5));

        // The upper half of the picture is black.
        Assert.AreEqual((0, 0, 0), scene.At(40, 36));
        Assert.AreEqual((255, 255, 255), scene.At(40, 43));
        Assert.AreEqual(ColorGlyphScene.Blank, scene.Run(0).SourceText);
    }

    [TestMethod]
    [Requirement("FR-LYT-337")]
    [DataRow(1, 17)]
    [DataRow(1, 18)]
    [DataRow(2, 19)]
    [DataRow(3, 17)]
    [DataRow(4, 17)]
    [DataRow(5, 19)]
    public void Cbdt_ReadsEveryIndexFormat(int indexFormat, int imageFormat)
    {
        byte[] png = Png(0, 255, 0);
        byte[] metrics = [10, 20, 4, 8, 20];
        byte[] big = [.. metrics, 0, 0, 0];
        byte[] image = imageFormat switch
        {
            17 => [.. metrics, .. U32(png.Length), .. png],
            18 => [.. big, .. U32(png.Length), .. png],
            _ => [.. U32(png.Length), .. png],
        };
        byte[] header = [.. U16(indexFormat, imageFormat), .. U32(4)];
        byte[] index = indexFormat switch
        {
            1 => [.. header, .. U32(0, image.Length)],
            2 => [.. header, .. U32(image.Length), .. big],
            3 => [.. header, .. U16(0, image.Length)],
            4 => [.. header, .. U32(1), .. U16(4, 0, 0, image.Length)],
            _ => [.. header, .. U32(image.Length), .. big, .. U32(1), .. U16(4)],
        };
        byte[] strike = [.. U32(56, 8 + index.Length, 1, 0), .. new byte[24], .. U16(4, 4), 20, 20, 32, 1];
        byte[] cblc = [.. U16(3, 0), .. U32(1), .. strike, .. U16(4, 4), .. U32(8), .. index];
        FontFace face = FontFace.Load(Create(("CBLC", cblc), ("CBDT", [.. U16(3, 0), .. image])))[0];

        ColorGlyphBitmap bitmap = face.GetBitmapGlyph(4, 100)!;

        Assert.AreEqual(ColorGlyphFormats.Cbdt, bitmap.Format);
        CollectionAssert.AreEqual(png, bitmap.Data.ToArray());
        Assert.AreEqual((200f, -100f), (bitmap.Origin.X, bitmap.Origin.Y));
        Assert.AreEqual((1000f, 500f), (bitmap.Size!.Value.Width, bitmap.Size.Value.Height));

        // Every shorter table and every changed byte is read without an exception.
        for (int i = 0; i < cblc.Length; i++)
        {
            byte[] changed = [.. cblc];
            changed[i] ^= 0xFF;
            _ = FontFace.Load(Create(("CBLC", cblc[..i]), ("CBDT", image)))[0].GetBitmapGlyph(4, 100);
            _ = FontFace.Load(Create(("CBLC", changed), ("CBDT", image)))[0].GetBitmapGlyph(4, 100);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-337")]
    public void DamagedSbix_FallsBackToTheOutline()
    {
        byte[] sbix = Sbix((20, Png(255, 0, 0)));
        for (int i = 0; i < 60; i++)
        {
            byte[] changed = [.. sbix];
            changed[i] ^= 0xFF;
            _ = FontFace.Load(Create(("sbix", sbix[..i])))[0].GetBitmapGlyph(4, 100);
            _ = FontFace.Load(Create(("sbix", changed)))[0].GetBitmapGlyph(4, 100);
        }

        using var scene = new ColorGlyphScene(ColorGlyphScene.Blank, [("sbix", Sbix((20, [1, 2, 3, 4])))]);
        Assert.IsNotNull(scene.Runs[0].FillPaint);
    }

    /// <summary>Strikes that have a picture of glyph 4 only.</summary>
    private static byte[] Sbix(params (int Size, byte[] Data)[] strikes)
    {
        byte[] offsets = [];
        byte[] body = [];
        foreach ((int size, byte[] data) in strikes)
        {
            offsets = [.. offsets, .. U32(8 + (4 * strikes.Length) + body.Length)];
            int start = 4 + (4 * (GlyphCount + 1));
            byte[] glyph = [.. U16(4, -2), .. "png "u8, .. data];
            body = [.. body, .. U16(size, 72)];
            for (int i = 0; i <= GlyphCount; i++)
            {
                body = [.. body, .. U32(i <= 4 ? start : start + glyph.Length)];
            }

            body = [.. body, .. glyph];
        }

        return [.. U16(1, 1), .. U32(strikes.Length), .. offsets, .. body];
    }

    /// <summary>A picture of 10 by 10 pixels: black above, the color below.</summary>
    private static byte[] Png(byte red, byte green, byte blue)
    {
        using var image = RasterImage.Create(10, 10, PixelFormat.Rgba32);
        for (int y = 0; y < 10; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 10; x++)
            {
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = y < 5 ? ((byte)0, (byte)0, (byte)0, (byte)255) : (red, green, blue, (byte)255);
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return stream.ToArray();
    }
}
