// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Pictures;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the image of a picture between its fill and its line, inside of its geometry (FR-SCN-210, RR-SCN-019).</summary>
internal sealed class PictureEmitter : IElementPart
{
    public void Emit(ElementContext element)
    {
        if (element.Shape is not PictureFrame picture)
        {
            return;
        }

        using ColorModeFilter.ColorModeScope role = ColorModeFilter.OpenRole(element.Builder, PaintRole.Picture);
        bool isDrawn = false;
        FillOverlayEmitter.Draw(element, () => isDrawn = TryDraw(element, picture), overlay => FillEmitter.Emit(element, overlay, element.Transform, element.Size, true));
        if (!isDrawn)
        {
            MissingImageEmitter.Report(element.Page, picture.Fill.Blip, element.Ref);
            MissingImageEmitter.Emit(element);
        }
    }

    private static bool TryDraw(ElementContext element, PictureFrame picture)
    {
        PageBuildState page = element.Page;
        Formatting.PictureFill fill = element.Look?.Picture ?? picture.Fill;
        using BuilderScope transform = page.Builder.Transform(element.Transform);
        foreach (ShapePath path in element.Outline.Paths)
        {
            if (path.Fill == PathFillMode.None || path.Path.IsEmpty)
            {
                continue;
            }

            var area = new FillArea(fill, path.Path, element.Size, page.Colors.Theme, element.Ref)
            {
                FillRule = ShapeOutline.FillRule,
                Shape = picture,
                Mode = path.Fill,
                ToPage = element.Transform,
            };
            if (!PictureFillEmitter.TryDraw(page, fill, area))
            {
                return false;
            }
        }

        return true;
    }
}
