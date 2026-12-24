// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Xps.Diagnostics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Images;

/// <summary>Writes a vector image as inline canvases of its sub-list, or an EMF or WMF as PNG when the options ask for it (spec 28 FR-XPS-085).</summary>
internal static class XpsVectorImageWriter
{
    public static void Draw(XpsRendition rendition, XpsPageEmitter emitter, DrawImageView view, ImageResource image, DisplayList page)
    {
        if (image.VectorContent is not { } content || image.VectorSize is not { } size || !(size.Width > 0f && size.Height > 0f))
        {
            XpsDiagnostics.ReportNotWritten(rendition.Reporter, "of a metafile image");
            return;
        }

        // The source rectangle selects a part of the cropped image; that part of the sub-list goes onto the unit square and then onto the page.
        RectangleF crop = image.Crop;
        RectangleF source = view.SourceRect;
        float x = (crop.X + (source.X * crop.Width)) * size.Width;
        float y = (crop.Y + (source.Y * crop.Height)) * size.Height;
        float width = source.Width * crop.Width * size.Width;
        float height = source.Height * crop.Height * size.Height;
        if (!(width > 0f && height > 0f))
        {
            return;
        }

        var region = new RectangleF(x, y, width, height);
        if (DrawsPixels(rendition, image))
        {
            DrawPixels(rendition, emitter, view, page, content, region);
            return;
        }

        Matrix3x2 transform = Matrix3x2.CreateTranslation(-x, -y) * Matrix3x2.CreateScale(1f / width, 1f / height) * view.Transform;
        emitter.EmitClipped(page, content, transform, region, view.Opacity);
    }

    /// <summary>Tells whether a vector image is written as PNG.</summary>
    public static bool DrawsPixels(XpsRendition rendition, ImageResource image)
    {
        return rendition.Options.Images.MetafilesAsPng && image.Format is ImageFormat.Emf or ImageFormat.Wmf;
    }

    // The resolution of the options is that of the placed picture, so it grows with the scale from the space of the sub-list to the page.
    private static void DrawPixels(XpsRendition rendition, XpsPageEmitter emitter, DrawImageView view, DisplayList page, SubListId content, RectangleF region)
    {
        Matrix3x2 placed = view.Transform * emitter.CurrentTransform;
        float scale = Math.Max(new Vector2(placed.M11, placed.M12).Length() / region.Width, new Vector2(placed.M21, placed.M22).Length() / region.Height);
        float dpi = rendition.Options.Images.MetafileRasterDpi * scale;
        if (!(dpi > 0f && float.IsFinite(dpi)))
        {
            return;
        }

        using RasterIsland pixels = rendition.Backend.Render(IslandRequest.ForSubList(page, content, region, dpi), CancellationToken.None);
        if (pixels.Dpi < dpi)
        {
            rendition.Reporter.Report(DiagnosticDescriptors.RasterIslandResolutionReducedToPixel2);
        }

        int index = rendition.Images.InternIsland(pixels.Image);
        rendition.UseImage(index);

        // The pixels cover the placement, which holds the region; the region fills the unit square.
        RectangleF at = pixels.Placement;
        var toUnit = new Matrix3x2(at.Width / region.Width, 0f, 0f, at.Height / region.Height, (at.X - region.X) / region.Width, (at.Y - region.Y) / region.Height);
        emitter.PrepareContent();
        XpsImagePlacement.Write(emitter, index, new RectangleF(0f, 0f, 1f, 1f), toUnit * view.Transform, view.Opacity * emitter.Alpha);
    }
}
