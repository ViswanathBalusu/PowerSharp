// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Lays out n-ary operators (chapter 19 section 6.6.4; T19.14.04): the operator at its display size, or stretched to its body with <c>m:grow</c>, centered
/// on the axis, with its limits under and over it or beside it, and the body after it.
/// </summary>
internal static class NaryLayout
{
    /// <summary>Lays out an n-ary operator.</summary>
    /// <param name="context">The context.</param>
    /// <param name="nary">The operator.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>An operator on the left, and on the right what its body ends with.</returns>
    public static MathAtomLayout Layout(MathLayoutContext context, MathNary nary, MathStyleLevel style)
    {
        float size = context.SizeOf(nary, style);
        MathAtomLayout body = context.Row(nary.Base, style, MathStyleRole.Same);
        MathLayoutBox? sub = nary.EffectiveHideSubscript ? null : ScriptLayout.Script(context, nary.Subscript, style, MathStyleRole.Subscript);
        MathLayoutBox? sup = nary.EffectiveHideSuperscript ? null : ScriptLayout.Script(context, nary.Superscript, style, MathStyleRole.Superscript);
        bool isStacked = nary.EffectiveLimitLocation == MathLimitLocation.UnderOver && (style.IsDisplay || !context.Calibration.InlineLimitsStandBeside);
        MathLayoutBox head = MathLayoutBox.Empty;
        if (MathLayoutContext.FirstRune(nary.EffectiveOperator) is { } character)
        {
            MathLayoutBox sign = Operator(context, nary, character, body.Box, size, style.IsDisplay);
            float drop = StretchyGlyphs.ShiftToCenter(sign, context.Get(MathConstant.AxisHeight, size));
            head = isStacked
                ? LimitLayout.Place(context, sign, sign.Width, drop, sign.ItalicCorrection, sub, sup, size)
                : PlaceBeside(context, sign, drop, sub, sup, size, style);
        }

        var builder = new MathBoxBuilder();
        builder.Add(head, 0);
        if (body.Box.Width <= 0)
        {
            return MathAtomLayout.Of(builder.Build(head.Width), MathAtomClass.Op);
        }

        float x = head.Width + GetBodySpace(context, body.Left, size, style, isBeside: !isStacked && (sub is not null || sup is not null));
        builder.Add(body.Box, x);
        return new MathAtomLayout(builder.Build(x + body.Box.Width, body.Box.ItalicCorrection), MathAtomClass.Op, context.GetEndClass(body.Right));
    }

    private static MathLayoutBox Operator(MathLayoutContext context, MathNary nary, Rune character, MathLayoutBox body, float size, bool isDisplayStyle)
    {
        RunProperties? format = MathLayoutContext.FormatOf(nary);
        MathLayoutBox sign = StretchyGlyphs.LargeOperator(context, character, size, isDisplayStyle, format);
        if (!nary.EffectiveGrow)
        {
            return sign;
        }

        float target = context.Calibration.DividesDelimitersLikeContent
            ? body.Height - (context.Calibration.DelimiterShortfallEm * size)
            : DelimiterLayout.GetSymmetricHeight(body, context.Get(MathConstant.AxisHeight, size));
        if (target <= sign.Height)
        {
            return sign;
        }

        MathLayoutBox stretched = StretchyGlyphs.Vertical(context, character, size, target, target, format);
        return stretched.Height > sign.Height ? stretched : sign;
    }

    private static MathLayoutBox PlaceBeside(MathLayoutContext context, MathLayoutBox sign, float drop, MathLayoutBox? sub, MathLayoutBox? sup, float size, MathStyleLevel style)
    {
        var centered = new MathLayoutBox(sign.Width, sign.Ascent - drop, sign.Descent + drop, sign.ItalicCorrection, [new MathPositionedBox(0, drop, sign)]);

        // The operator of the text style of an upright sign is a glyph like a letter; an integral sign and a stretched sign are extended shapes.
        bool isExtended = sign.Content is not MathGlyphContent { Glyphs.Count: 1 } content
            || context.Math is not { } math
            || style.IsDisplay
            || math.IsExtendedShape(content.Glyphs[0].GlyphId);
        if (isExtended || sign.ItalicCorrection != 0)
        {
            return ScriptLayout.PlaceAfter(context, centered, MathScriptBase.LargeOperator, sub, sup, size, style.IsCramped, areAligned: false);
        }

        MathLayoutBox placed = ScriptLayout.PlaceAfter(context, centered, MathScriptBase.Text, sub, sup, size, style.IsCramped, areAligned: false);
        return sub is null && sup is null ? placed : placed.WithMetrics(placed.Width - context.Get(MathConstant.SpaceAfterScript, size), placed.Ascent, placed.Descent);
    }

    private static float GetBodySpace(MathLayoutContext context, MathAtomClass bodyClass, float size, MathStyleLevel style, bool isBeside)
    {
        if (context.Calibration.NaryBodyFollowsSpacingTable || bodyClass == MathAtomClass.Rel)
        {
            return AtomSpacing.GetSpacing(MathAtomClass.Op, bodyClass, style, size);
        }

        return bodyClass == MathAtomClass.Open || (isBeside && style.IsDisplay && bodyClass != MathAtomClass.Inner) ? 0 : AtomSpacing.GetSpacing(MathAtomClass.Op, MathAtomClass.Ord, style, size);
    }
}
