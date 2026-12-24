// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws bullets where text layout puts them (FR-SCN-141): characters and numbers as glyph runs, pictures as images.</summary>
internal static class BulletEmitter
{
    private static readonly RectangleF s_whole = new(0, 0, 1, 1);

    internal static void Emit(PositionedBullet bullet, in TextLineFrame line)
    {
        if (bullet.PictureId >= 0)
        {
            EmitPicture(bullet, line);
            return;
        }

        line.ThreeD?.Draw(bullet.GlyphRuns, [], line);
        foreach (PositionedGlyphRun run in bullet.GlyphRuns)
        {
            GlyphRunEmitter.Emit(run, line);
        }
    }

    // The whole picture fills the box, which has its aspect ratio.
    private static void EmitPicture(PositionedBullet bullet, in TextLineFrame line)
    {
        PageBuildState page = line.Element.Page;
        RectangleF box = bullet.Bounds;
        if (!(box.Width > 0 && box.Height > 0))
        {
            return;
        }

        if (ImageResourceFactory.Create(page, new Blip(page.TextInputs.Pictures[bullet.PictureId]), s_whole, page.Colors.Theme) is not { } image)
        {
            page.ReportFallback("picture bullet", "picture bullet " + line.Element.Ref, line.Element.Ref);
            return;
        }

        DisplayListBuilder builder = page.Builder;
        builder.DrawImage(builder.AddImage(image), new Matrix3x2(box.Width, 0, 0, box.Height, box.X, box.Y), s_whole);
    }
}
