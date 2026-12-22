// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Lays out radicals (chapter 19 section 6.6.4; T19.14.02): MathML Core <c>msqrt</c> and <c>mroot</c> with a stretched U+221A and an overbar.</summary>
internal static class RadicalLayout
{
    private static readonly Rune s_radical = new(0x221A);

    /// <summary>Lays out a radical.</summary>
    /// <param name="context">The context.</param>
    /// <param name="radical">The radical.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathRadical radical, MathStyleLevel style)
    {
        float size = context.SizeOf(radical, style);
        RunProperties? format = MathLayoutContext.FormatOf(radical);
        MathLayoutBox content = context.Argument(radical.Base, style, MathStyleRole.RadicalBase);
        float thickness = context.Get(MathConstant.RadicalRuleThickness, size);
        float textGap = context.Get(MathConstant.RadicalVerticalGap, size);
        float gap = style.IsDisplay ? context.Get(MathConstant.RadicalDisplayStyleVerticalGap, size) : textGap;
        float extra = context.Get(MathConstant.RadicalExtraAscender, size);

        // The top of the overbar above the baseline, and the height that the sign must cover from there.
        float top = content.Ascent + gap + thickness;
        float target = Math.Max(0, top + content.Descent);
        MathLayoutBox sign = Sign(context, size, top, target, format);
        if (context.Calibration.CentersRadicalSigns)
        {
            float surplus = sign.Height - (content.Height + textGap + thickness);
            top = Math.Max(top, content.Ascent + textGap + thickness + (surplus / 2));
        }

        float x = 0;
        var builder = new MathBoxBuilder();
        float signDrop = sign.Ascent - top;
        if (!radical.EffectiveHideDegree && radical.Degree.Nodes.Count > 0)
        {
            MathLayoutBox degree = context.Argument(radical.Degree, style, MathStyleRole.RadicalDegree);
            float before = Math.Max(0, context.Get(MathConstant.RadicalKernBeforeDegree, size));
            float after = Math.Max(-degree.FullWidth - before, context.Get(MathConstant.RadicalKernAfterDegree, size));
            float raise = context.Get(MathConstant.RadicalDegreeBottomRaisePercent, size) / 100 * sign.Height;
            builder.Add(degree, before, sign.Descent + signDrop - raise - degree.Descent);
            x = before + degree.FullWidth + after;
        }

        builder.Add(sign, x, signDrop);
        x += sign.Width;
        float width = content.FullWidth;
        if (width > 0 && thickness > 0)
        {
            builder.Add(MathLayoutBox.Rule(width, thickness, format), x, thickness - top);
        }

        builder.Add(content, x);
        return builder.Build(x + width, Math.Max(builder.Ascent, top + extra), builder.Descent);
    }

    private static MathLayoutBox Sign(MathLayoutContext context, float size, float ascent, float target, RunProperties? format)
    {
        if (context.Math is { } math && math.Face.TryGetGlyph(s_radical.Value, out _))
        {
            return StretchyGlyphs.Vertical(context, s_radical, size, target, target, format);
        }

        MathShape shape = context.Degraded is { } degraded
            ? degraded.CreateRadical(ascent, target - ascent, size)
            : SynthesizedMathGlyphs.SynthesizeRadical(ascent, target - ascent, size, context.Get(MathConstant.RadicalRuleThickness, size));
        return MathLayoutBox.OfShape(shape, format);
    }
}
