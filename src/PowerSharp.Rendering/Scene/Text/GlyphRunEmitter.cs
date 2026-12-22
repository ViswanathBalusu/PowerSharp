// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws glyph runs with their fill (FR-SCN-130). The transform of the text frame is current.</summary>
internal static class GlyphRunEmitter
{
    /// <summary>Draws a run. One without a fill is drawn invisibly, which keeps the text searchable.</summary>
    internal static void Emit(PageBuildState page, PositionedGlyphRun run)
    {
        if (run.Run.GlyphCount == 0)
        {
            return;
        }

        DisplayListBuilder builder = page.Builder;
        TextPaintSource source = page.TextInputs.Paints[run.Style.StyleKey];
        ColorSpec? color = source.BulletColor ?? GetColor(source.Run.Fill);
        PaintId? paint = color is null ? null : builder.AddPaint(new SolidPaint(page.Colors.Resolve(color)));
        builder.DrawGlyphRun(builder.AddGlyphRun(run.Run), paint);
    }

    /// <summary>Gets one color for a fill. T24.03.03 draws the others as they are; until then they show the color that comes first.</summary>
    internal static ColorSpec? GetColor(Fill fill)
    {
        return fill switch
        {
            NoFill => null,
            SolidFill solid => solid.Color,
            GradientFill { Stops: [var first, ..] } => first.Color,
            PatternFill { Foreground: { } foreground } => foreground,
            _ => ColorSpec.FromScheme(SchemeColor.Text1),
        };
    }
}
