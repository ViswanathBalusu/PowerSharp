// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Images;

/// <summary>Writes a vector image as inline canvases of its sub-list (spec 28 FR-XPS-085).</summary>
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

        Matrix3x2 transform = Matrix3x2.CreateTranslation(-x, -y) * Matrix3x2.CreateScale(1f / width, 1f / height) * view.Transform;
        emitter.EmitClipped(page, content, transform, new RectangleF(x, y, width, height), view.Opacity);
    }
}
