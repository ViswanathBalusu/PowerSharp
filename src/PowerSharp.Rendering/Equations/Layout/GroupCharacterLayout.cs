// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Lays out group characters: braces, arrows and other characters stretched over or under a base (chapter 19 section 6.6.4; T19.15.04). When <c>m:vertJc</c>
/// is on the side of the character, the character keeps the baseline and the base stands under or over it in script size.
/// </summary>
internal static class GroupCharacterLayout
{
    /// <summary>Lays out a group character.</summary>
    /// <param name="context">The context.</param>
    /// <param name="group">The group character.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathGroupCharacter group, MathStyleLevel style)
    {
        float size = context.SizeOf(group, style);
        bool isAbove = group.EffectivePosition == MathVerticalPosition.Top;
        bool hasBaseline = group.EffectiveVerticalJustification == group.EffectivePosition;
        MathStyleRole role = !hasBaseline ? MathStyleRole.Same : isAbove ? MathStyleRole.Subscript : MathStyleRole.Superscript;
        MathLayoutBox content = context.Argument(group.Base, style, role);
        if (MathLayoutContext.FirstRune(group.EffectiveCharacter) is not { } character)
        {
            return content;
        }

        MathLayoutBox sign = StretchyGlyphs.Horizontal(context, character, size, content.FullWidth, MathLayoutContext.FormatOf(group));
        float width = Math.Max(content.FullWidth, sign.Width);
        float contentX = (width - content.FullWidth) / 2;
        float signX = (width - sign.Width) / 2;
        float gapAbove = context.Get(MathConstant.StretchStackGapAboveMin, size);
        float gapBelow = context.Get(MathConstant.StretchStackGapBelowMin, size);
        var builder = new MathBoxBuilder();
        if (hasBaseline)
        {
            float shift = isAbove
                ? Math.Max(context.Get(MathConstant.StretchStackBottomShiftDown, size), sign.Descent + gapBelow + content.Ascent)
                : -Math.Max(context.Get(MathConstant.StretchStackTopShiftUp, size), sign.Ascent + gapAbove + content.Descent);
            builder.Add(sign, signX);
            builder.Add(content, contentX, shift);
            return builder.Build(width);
        }

        // The font draws these characters at their place over or under a letter; they move only when the base is in the way.
        float move = isAbove
            ? -Math.Max(0, content.Ascent + gapAbove + sign.Descent)
            : Math.Max(0, content.Descent + gapBelow + sign.Ascent);
        builder.Add(content, contentX);
        builder.Add(sign, signX, move);
        return builder.Build(width);
    }
}
