// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>Lays out bars over and under a base with the overbar and underbar constants (chapter 19 section 6.6.4; T19.15.04).</summary>
internal static class BarLayout
{
    /// <summary>Lays out a bar.</summary>
    /// <param name="context">The context.</param>
    /// <param name="bar">The bar.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathBar bar, MathStyleLevel style)
    {
        float size = context.SizeOf(bar, style);
        RunProperties? format = MathLayoutContext.FormatOf(bar);
        MathLayoutBox content = context.Argument(bar.Base, style, MathStyleRole.AccentBase);
        float width = content.FullWidth;
        bool isTop = bar.EffectivePosition == MathVerticalPosition.Top;
        float gap = context.Get(isTop ? MathConstant.OverbarVerticalGap : MathConstant.UnderbarVerticalGap, size);
        float thickness = context.Get(isTop ? MathConstant.OverbarRuleThickness : MathConstant.UnderbarRuleThickness, size);
        float extra = context.Get(isTop ? MathConstant.OverbarExtraAscender : MathConstant.UnderbarExtraDescender, size);
        var builder = new MathBoxBuilder();
        builder.Add(content, 0);
        if (!(width > 0 && thickness > 0))
        {
            return content;
        }

        var rule = MathLayoutBox.Rule(width, thickness, format);
        if (isTop)
        {
            builder.Add(rule, 0, -(content.Ascent + gap));
            return builder.Build(width, builder.Ascent + extra, builder.Descent);
        }

        builder.Add(rule, 0, content.Descent + gap + thickness);
        return builder.Build(width, builder.Ascent, builder.Descent + extra);
    }
}
