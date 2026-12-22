// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws highlights, underlines and strikethroughs, whose outlines come from text layout (FR-SCN-137 to FR-SCN-140).</summary>
internal static class DecorationEmitter
{
    internal static void Emit(PageBuildState page, TextDecoration decoration)
    {
        EffectiveRunProperties run = page.TextInputs.Paints[decoration.StyleKey].Run;

        // The model knows only underlines that follow the text until T11.28.01.
        ColorSpec? color = decoration.Kind == TextDecorationKind.Highlight ? run.Highlight : GlyphRunEmitter.GetColor(run.Fill);
        if (color is not null && !decoration.Outline.IsEmpty)
        {
            DisplayListBuilder builder = page.Builder;
            builder.FillPath(builder.AddPath(decoration.Outline), builder.AddPaint(new SolidPaint(page.Colors.Resolve(color))), FillRule.NonZero);
        }
    }
}
