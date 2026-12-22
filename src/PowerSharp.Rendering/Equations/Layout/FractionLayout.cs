// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Lays out fractions (chapter 19 section 6.6.4; T19.14.01): MathML Core <c>mfrac</c> with and without a bar, and the skewed and linear forms.</summary>
internal static class FractionLayout
{
    // The fraction slash is the character that math fonts stretch; the division slash and the solidus stand in for it.
    private static readonly Rune[] s_slashes = [new(0x2044), new(0x2215), new('/')];

    /// <summary>Lays out a fraction.</summary>
    /// <param name="context">The context.</param>
    /// <param name="fraction">The fraction.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathFraction fraction, MathStyleLevel style)
    {
        float size = context.SizeOf(fraction, style);
        MathFractionKind kind = fraction.EffectiveKind;
        bool keepsSize = context.IsDisplay && context.Calibration.DisplayFractionsKeepSize;
        (MathStyleRole top, MathStyleRole bottom) = kind switch
        {
            MathFractionKind.Linear => (MathStyleRole.Same, MathStyleRole.Same),
            _ when keepsSize && kind != MathFractionKind.NoBar => (MathStyleRole.TableCell, MathStyleRole.TableCell),
            MathFractionKind.Skewed => (MathStyleRole.SkewedFractionPart, MathStyleRole.SkewedFractionPart),
            _ => (MathStyleRole.FractionNumerator, MathStyleRole.FractionDenominator),
        };
        bool isStacked = kind is not (MathFractionKind.Linear or MathFractionKind.Skewed);
        MathLayoutBox numerator = context.Argument(fraction.Numerator, style, top);
        MathLayoutBox denominator = context.Argument(fraction.Denominator, isStacked ? style.Cramped() : style, bottom);
        RunProperties? format = MathLayoutContext.FormatOf(fraction);
        return kind switch
        {
            MathFractionKind.NoBar => Stack(context, numerator, denominator, size, style.IsDisplay),
            MathFractionKind.Skewed => Skew(context, numerator, denominator, size, format),
            MathFractionKind.Linear => Line(context, numerator, denominator, size, format),
            _ => WithBar(context, numerator, denominator, GetPadding(context, fraction.Numerator, size), GetPadding(context, fraction.Denominator, size), size, style.IsDisplay, format),
        };
    }

    private static float GetPadding(MathLayoutContext context, MathArgument part, float size)
    {
        bool isNested = context.Calibration.ExtendsNestedFractionBars && part.Nodes.Count == 1 && part.Nodes[0] is MathFraction { EffectiveKind: MathFractionKind.Bar };
        return isNested ? MathLayoutCalibration.NestedFractionPaddingEm * size : 0;
    }

    private static MathLayoutBox WithBar(MathLayoutContext context, MathLayoutBox numerator, MathLayoutBox denominator, float topPadding, float bottomPadding, float size, bool isDisplay, RunProperties? format)
    {
        float axis = context.Get(MathConstant.AxisHeight, size);
        float thickness = context.Get(MathConstant.FractionRuleThickness, size);
        float up = Math.Max(
            context.Get(isDisplay ? MathConstant.FractionNumeratorDisplayStyleShiftUp : MathConstant.FractionNumeratorShiftUp, size),
            axis + (thickness / 2) + context.Get(isDisplay ? MathConstant.FractionNumDisplayStyleGapMin : MathConstant.FractionNumeratorGapMin, size) + numerator.Descent);
        float down = Math.Max(
            context.Get(isDisplay ? MathConstant.FractionDenominatorDisplayStyleShiftDown : MathConstant.FractionDenominatorShiftDown, size),
            (thickness / 2) + context.Get(isDisplay ? MathConstant.FractionDenomDisplayStyleGapMin : MathConstant.FractionDenominatorGapMin, size) + denominator.Ascent - axis);
        float topWidth = numerator.FullWidth + (2 * topPadding);
        float bottomWidth = denominator.FullWidth + (2 * bottomPadding);
        float width = Math.Max(topWidth, bottomWidth);
        float overhang = (topWidth >= width && topPadding > 0) || (bottomWidth >= width && bottomPadding > 0) ? MathLayoutCalibration.NestedFractionOverhangEm * size : 0;
        var builder = new MathBoxBuilder();
        builder.Add(numerator, (width - numerator.FullWidth) / 2, -up);
        if (width > 0 && thickness > 0)
        {
            builder.Add(MathLayoutBox.Rule(width + overhang, thickness, format), -overhang, (thickness / 2) - axis);
        }

        builder.Add(denominator, (width - denominator.FullWidth) / 2, down);
        return builder.Build(width);
    }

    private static MathLayoutBox Stack(MathLayoutContext context, MathLayoutBox top, MathLayoutBox bottom, float size, bool isDisplay)
    {
        float up = context.Get(isDisplay ? MathConstant.StackTopDisplayStyleShiftUp : MathConstant.StackTopShiftUp, size);
        float down = context.Get(isDisplay ? MathConstant.StackBottomDisplayStyleShiftDown : MathConstant.StackBottomShiftDown, size);
        float missing = context.Get(isDisplay ? MathConstant.StackDisplayStyleGapMin : MathConstant.StackGapMin, size) - (up - top.Descent + down - bottom.Ascent);
        if (missing > 0)
        {
            up += missing / 2;
            down += missing / 2;
        }

        float width = Math.Max(top.FullWidth, bottom.FullWidth);
        var builder = new MathBoxBuilder();
        builder.Add(top, (width - top.FullWidth) / 2, -up);
        builder.Add(bottom, (width - bottom.FullWidth) / 2, down);
        return builder.Build(width);
    }

    // The gap between the parts lies on the axis and the slash is centered in it. The slash is the largest one that is not taller than the parts.
    private static MathLayoutBox Skew(MathLayoutContext context, MathLayoutBox numerator, MathLayoutBox denominator, float size, RunProperties? format)
    {
        float axis = context.Get(MathConstant.AxisHeight, size);
        float across = context.Get(MathConstant.SkewedFractionHorizontalGap, size);
        float between = context.Get(MathConstant.SkewedFractionVerticalGap, size);
        float up = axis + (between / 2) + numerator.Descent;
        float down = (between / 2) + denominator.Ascent - axis;
        float top = up + numerator.Ascent;
        float bottom = down + denominator.Descent;
        MathLayoutBox slash = Slash(context, size, top + bottom, format);
        float left = numerator.FullWidth;
        float overhang = Math.Max(0, ((slash.Width - across) / 2) - left);
        var builder = new MathBoxBuilder();
        builder.Add(numerator, overhang, -up);
        builder.Add(slash, overhang + left + ((across - slash.Width) / 2), StretchyGlyphs.ShiftToCenter(slash, (top - bottom) / 2));
        builder.Add(denominator, overhang + left + across, down);
        return builder.Build(overhang + left + Math.Max(across + denominator.FullWidth, (across + slash.Width) / 2));
    }

    private static MathLayoutBox Line(MathLayoutContext context, MathLayoutBox numerator, MathLayoutBox denominator, float size, RunProperties? format)
    {
        // The fraction slash of many fonts is kerned into the digits around it, which it must not be into any other content.
        Rune character = Array.Find(s_slashes, rune => context.TryGetGlyph(rune, out FontFace? face, out ushort glyph) && !IsKerned(face!, glyph));
        MathLayoutBox slash = context.CharacterBox(character == default ? s_slashes[^1] : character, size, format);
        var builder = new MathBoxBuilder();
        builder.Add(numerator, 0);
        builder.Add(slash, numerator.FullWidth, StretchyGlyphs.ShiftToCenter(slash, context.Get(MathConstant.AxisHeight, size)));
        float x = numerator.FullWidth + slash.Width;
        builder.Add(denominator, x);
        return builder.Build(x + denominator.Width, denominator.ItalicCorrection);
    }

    private static bool IsKerned(FontFace face, ushort glyph)
    {
        GlyphMetrics metrics = face.GetGlyphMetrics(glyph);
        return metrics.Bounds.Left < 0 || metrics.Bounds.Right > metrics.Advance;
    }

    private static MathLayoutBox Slash(MathLayoutContext context, float size, float height, RunProperties? format)
    {
        Rune slash = Array.Find(s_slashes, rune => context.TryGetGlyph(rune, out _, out _));
        MathLayoutBox own = context.CharacterBox(slash == default ? s_slashes[^1] : slash, size, format);
        if (context.Math is not { } math || !math.Face.TryGetGlyph(slash.Value, out ushort glyph) || math.GetVerticalConstruction(glyph, size) is not { } construction)
        {
            return own;
        }

        ushort chosen = glyph;
        foreach (MathVariant variant in construction.Variants)
        {
            chosen = variant.Advance <= height ? variant.Glyph : chosen;
        }

        return chosen == glyph ? own : context.GlyphBox(math.Face, chosen, size, slash.ToString(), format);
    }
}
