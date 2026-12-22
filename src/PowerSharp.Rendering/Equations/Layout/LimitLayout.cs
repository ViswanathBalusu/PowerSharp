// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Lays out what stands under and over a base (chapter 19 section 6.6.4; T19.14.04): MathML Core <c>munder</c>, <c>mover</c> and <c>munderover</c> with the
/// limit constants. PowerPoint uses them for stretched bases too.
/// </summary>
internal static class LimitLayout
{
    /// <summary>Lays out a base with one limit.</summary>
    /// <param name="context">The context.</param>
    /// <param name="node">The structure.</param>
    /// <param name="body">The base.</param>
    /// <param name="limit">The limit.</param>
    /// <param name="isUpper">Whether the limit is above.</param>
    /// <param name="style">The style it stands in.</param>
    /// <param name="isFunctionName">Whether it is in a function name.</param>
    /// <returns>The structure, spaced like its base.</returns>
    public static MathAtomLayout Layout(MathLayoutContext context, MathNode node, MathArgument body, MathArgument limit, bool isUpper, MathStyleLevel style, bool isFunctionName)
    {
        MathAtomLayout content = context.Row(body, style, MathStyleRole.Same, isFunctionName);
        MathLayoutBox? placed = ScriptLayout.Script(context, limit, style, isUpper ? MathStyleRole.Superscript : MathStyleRole.Subscript);
        MathLayoutBox box = Place(context, content.Box, content.Box.FullWidth, 0, 0, isUpper ? null : placed, isUpper ? placed : null, context.SizeOf(node, style));
        return body.Nodes.Count == 1 ? content with { Box = box } : MathAtomLayout.Of(box);
    }

    /// <summary>Centers limits under and over a base.</summary>
    /// <param name="context">The context.</param>
    /// <param name="content">The base.</param>
    /// <param name="width">The width of the base.</param>
    /// <param name="drop">How far the base is lowered.</param>
    /// <param name="slant">The italic correction of a large operator: the upper limit moves right and the lower one left by half of it.</param>
    /// <param name="under">The lower limit, or <see langword="null"/>.</param>
    /// <param name="over">The upper limit, or <see langword="null"/>.</param>
    /// <param name="size">The font size of the base.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Place(MathLayoutContext context, MathLayoutBox content, float width, float drop, float slant, MathLayoutBox? under, MathLayoutBox? over, float size)
    {
        float underX = ((width - (under?.FullWidth ?? width)) / 2) - (slant / 2);
        float overX = ((width - (over?.FullWidth ?? width)) / 2) + (slant / 2);
        float left = -Math.Min(0, Math.Min(under is null ? 0 : underX, over is null ? 0 : overX));
        float right = width;
        var builder = new MathBoxBuilder();
        builder.Add(content, left, drop);
        if (under is not null)
        {
            float shift = Math.Max(context.Get(MathConstant.LowerLimitBaselineDropMin, size), context.Get(MathConstant.LowerLimitGapMin, size) + under.Ascent);
            builder.Add(under, left + underX, content.Descent + drop + shift);
            right = Math.Max(right, underX + under.FullWidth);
        }

        if (over is not null)
        {
            float shift = Math.Max(context.Get(MathConstant.UpperLimitBaselineRiseMin, size), context.Get(MathConstant.UpperLimitGapMin, size) + over.Descent);
            builder.Add(over, left + overX, drop - content.Ascent - shift);
            right = Math.Max(right, overX + over.FullWidth);
        }

        return builder.Build(left + right);
    }
}
