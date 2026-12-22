// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>The icon of audio without a poster: a loudspeaker with two sound waves, drawn by the PowerSharp team in a square of 100 units.</summary>
internal static class AudioIcon
{
    private static readonly SolidPaint s_paint = new(new ColorF(0x59 / 255f, 0x59 / 255f, 0x59 / 255f, 1f));

    /// <summary>Draws the icon as large as the box of the element allows, in its middle.</summary>
    internal static void Emit(ElementContext element)
    {
        SizeF size = element.Size;
        float scale = MathF.Min(size.Width, size.Height) / 100f;
        if (!(scale > 0f))
        {
            return;
        }

        DisplayListBuilder list = element.Builder.BeginSubList();
        PathBuilder path = new PathBuilder()
            .MoveTo(new Vector2(8, 35))
            .LineTo(new Vector2(26, 35))
            .LineTo(new Vector2(50, 12))
            .LineTo(new Vector2(50, 88))
            .LineTo(new Vector2(26, 65))
            .LineTo(new Vector2(8, 65))
            .Close()
            .MoveTo(new Vector2(60, 34))
            .CubicTo(new Vector2(70, 42), new Vector2(70, 58), new Vector2(60, 66))
            .LineTo(new Vector2(65, 72))
            .CubicTo(new Vector2(79, 61), new Vector2(79, 39), new Vector2(65, 28))
            .Close()
            .MoveTo(new Vector2(72, 20))
            .CubicTo(new Vector2(90, 35), new Vector2(90, 65), new Vector2(72, 80))
            .LineTo(new Vector2(77, 86))
            .CubicTo(new Vector2(99, 68), new Vector2(99, 32), new Vector2(77, 14))
            .Close();
        list.FillPath(list.AddPath(path.ToPath()), list.AddPaint(s_paint));
        SubListId icon = list.EndSubList();
        var origin = new Vector2((size.Width - (100f * scale)) / 2f, (size.Height - (100f * scale)) / 2f);
        element.Builder.DrawList(icon, Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(origin) * element.Transform);
    }
}
