// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>The gray outline that marks the place of an element which is not, or not completely, drawn.</summary>
internal static class MissingPartBox
{
    private static readonly StrokeStyle s_stroke = new(0.75f);
    private static readonly SolidPaint s_paint = new(new ColorF(0.5f, 0.5f, 0.5f, 1f));

    internal static void Emit(ElementContext element)
    {
        DisplayListBuilder builder = element.Builder;
        SizeF size = element.Size;
        using BuilderScope transform = builder.Transform(element.Transform);
        var box = new PathBuilder()
            .MoveTo(Vector2.Zero)
            .LineTo(new Vector2(size.Width, 0f))
            .LineTo(new Vector2(size.Width, size.Height))
            .LineTo(new Vector2(0f, size.Height))
            .Close()
            .ToPath();
        builder.StrokePath(builder.AddPath(box), builder.AddStroke(s_stroke), builder.AddPaint(s_paint));
    }
}
