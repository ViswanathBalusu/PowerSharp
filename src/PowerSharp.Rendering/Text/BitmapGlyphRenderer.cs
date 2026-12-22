// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts.Color;
using DrawnFormat = PowerSharp.Graphics.Images.ImageFormat;
using ImageFormat = PowerSharp.Primitives.Imaging.ImageFormat;

namespace PowerSharp.Rendering.Text;

/// <summary>Turns the pictures of the <c>sbix</c> and <c>CBDT</c> tables into image commands (FR-LYT-337).</summary>
internal static class BitmapGlyphRenderer
{
    /// <summary>Reads the picture of a glyph, or <see langword="null"/> when there is none that can be drawn.</summary>
    internal static ColorGlyphContent? Read(PageBuildState page, in ColorGlyphKey key)
    {
        if (key.PixelsPerEm == 0 || key.Face.GetBitmapGlyph(key.GlyphId, key.PixelsPerEm) is not { } bitmap
            || !ImageSniffer.TryIdentify(bitmap.Data.Span, out ImageInfo? info)
            || Map(info.Format) is not { } format || info.PixelWidth <= 0 || info.PixelHeight <= 0)
        {
            return null;
        }

        float unitsPerEm = key.Face.UnitsPerEm;
        float unitsPerPixel = unitsPerEm / bitmap.PixelsPerEm;
        SizeF size = bitmap.Size ?? new SizeF(info.PixelWidth * unitsPerPixel, info.PixelHeight * unitsPerPixel);
        var builder = new DisplayListBuilder(new SizeF(unitsPerEm, unitsPerEm));
        var image = ImageResource.CreateRaster(page.Snapshot.Presentation.Blobs.Add(bitmap.Data.Span), format, new Size2I(info.PixelWidth, info.PixelHeight));

        // The unit square of an image has its first row at the top; font units have the y axis up.
        builder.DrawImage(builder.AddImage(image), new Matrix3x2(size.Width, 0, 0, -size.Height, bitmap.Origin.X, bitmap.Origin.Y + size.Height), new RectangleF(0, 0, 1, 1));
        return new ColorGlyphContent(bitmap.Format, builder.Build(), Matrix3x2.CreateScale(1f / unitsPerEm));
    }

    private static DrawnFormat? Map(ImageFormat format)
    {
        return format switch
        {
            ImageFormat.Png => DrawnFormat.Png,
            ImageFormat.Jpeg => DrawnFormat.Jpeg,
            ImageFormat.Tiff => DrawnFormat.Tiff,
            _ => null,
        };
    }
}
