// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Tells whether an element hides everything behind its outline (FR-SCN-453). When that is not certain, the answer is no.</summary>
internal static class OpacityCheck
{
    internal static bool IsOpaque(ElementContext element)
    {
        if (element.Shape.Kind is not (ShapeKind.AutoShape or ShapeKind.TextBox or ShapeKind.Picture) || !CoversOutline(element) || !HasNoEffects(element) || element.Page.Animation?.IsTranslucent(element.Shape) == true)
        {
            return false;
        }

        return IsOpaque(element, element.Format.Fill.Value) || (element.Shape is PictureFrame picture && IsOpaque(element, picture.Fill));
    }

    // A path without a fill, as the lines of a bracket, leaves a part of the outline open.
    private static bool CoversOutline(ElementContext element)
    {
        ShapePath[] paths = [.. element.Outline.Paths.Where(static path => !path.Path.IsEmpty)];
        return paths.Length > 0 && paths.All(static path => path.Fill != PathFillMode.None);
    }

    private static bool HasNoEffects(ElementContext element)
    {
        if (element.Format.Effects.Value is not EffectList { IsEmpty: true })
        {
            return false;
        }

        for (GroupShape? group = element.Shape.FindAncestor<GroupShape>(); group is not null; group = group.FindAncestor<GroupShape>())
        {
            if (group.FormatOrNull?.Effects is not (null or EffectList { IsEmpty: true }))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsOpaque(ElementContext element, Fill fill)
    {
        return fill switch
        {
            SolidFill solid => element.Page.Colors.Theme.Resolve(solid.Color).A >= 1,
            PictureFill picture => IsOpaque(element, picture),
            _ => false,
        };
    }

    private static bool IsOpaque(ElementContext element, PictureFill fill)
    {
        // A picture that does not turn with its shape is as large as the turned box at least, but a stretched one with insets need not reach the edges.
        if (fill.Mode is not StretchMode stretch
            || fill.Blip.Image is not { } reference
            || !reference.TryResolve(element.Page.Snapshot.Presentation, out PresentationImage? image)
            || image.Info.HasAlpha != false
            || !fill.Blip.Effects.All(static effect => effect is GrayscaleEffect or LuminanceEffect or HslEffect or TintEffect))
        {
            return false;
        }

        var box = new RectangleF(0, 0, element.Size.Width, element.Size.Height);
        RectangleF seen = PicturePlacement.Of(box, stretch.FillRect ?? RelativeRect.None, fill.SourceRect ?? RelativeRect.None).Visible;
        const float Tolerance = 0.01f;
        return fill.RotateWithShape != false
            && seen.Left <= Tolerance && seen.Top <= Tolerance && seen.Right >= box.Right - Tolerance && seen.Bottom >= box.Bottom - Tolerance;
    }
}
