// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>What the scripts of a base stand beside.</summary>
internal enum MathScriptBase
{
    /// <summary>A letter or a text: the scripts keep their usual height.</summary>
    Text,

    /// <summary>A structure or a stretched glyph: the scripts follow its top and bottom.</summary>
    Box,

    /// <summary>A large operator: a box whose subscript moves back by the italic correction.</summary>
    LargeOperator,
}

/// <summary>
/// Lays out scripts (chapter 19 section 6.6.4, FR-MTH-186; T19.14.03): MathML Core <c>msub</c>, <c>msup</c>, <c>msubsup</c> and <c>mmultiscripts</c>
/// with the italic correction and the math kerning of the letters they join.
/// </summary>
internal static class ScriptLayout
{
    /// <summary>Lays out a structure with scripts.</summary>
    /// <param name="context">The context.</param>
    /// <param name="node">The structure.</param>
    /// <param name="style">The style it stands in.</param>
    /// <param name="isFunctionName">Whether it is in a function name.</param>
    /// <returns>The structure, spaced like its base.</returns>
    public static MathAtomLayout Layout(MathLayoutContext context, MathNode node, MathStyleLevel style, bool isFunctionName)
    {
        (MathArgument body, MathArgument? sub, MathArgument? sup) = node switch
        {
            MathSubscript subscript => (subscript.Base, subscript.Subscript, (MathArgument?)null),
            MathSuperscript superscript => (superscript.Base, null, superscript.Superscript),
            MathSubSuperscript both => (both.Base, both.Subscript, both.Superscript),
            MathPreSubSuperscript pre => (pre.Base, pre.Subscript, pre.Superscript),
            _ => throw new ArgumentException("The node has no scripts.", nameof(node)),
        };
        float size = context.SizeOf(node, style);
        MathAtomLayout content = context.Row(body, style, MathStyleRole.Same, isFunctionName);
        MathLayoutBox? below = Script(context, sub, style, MathStyleRole.Subscript);
        MathLayoutBox? above = Script(context, sup, style, MathStyleRole.Superscript);
        MathScriptBase kind = IsText(body) ? MathScriptBase.Text : MathScriptBase.Box;
        MathLayoutBox box = node is MathPreSubSuperscript
            ? PlaceBefore(context, content.Box, kind, below, above, size, style.IsCramped)
            : PlaceAfter(context, content.Box, kind, below, above, size, style.IsCramped, node is MathSubSuperscript { EffectiveAlignScripts: true });
        return body.Nodes.Count == 1 ? content with { Box = box } : MathAtomLayout.Of(box);
    }

    /// <summary>Lays out a script argument.</summary>
    /// <param name="context">The context.</param>
    /// <param name="argument">The argument, or <see langword="null"/>.</param>
    /// <param name="style">The style of the structure.</param>
    /// <param name="role">The role.</param>
    /// <returns>The box, or <see langword="null"/> for an argument without content.</returns>
    public static MathLayoutBox? Script(MathLayoutContext context, MathArgument? argument, MathStyleLevel style, MathStyleRole role)
    {
        // The style of a superscript differs from that of a subscript only in that it is not cramped.
        MathStyleRole used = role == MathStyleRole.Subscript && !context.Calibration.SubscriptsAreCramped ? MathStyleRole.Superscript : role;
        return argument is { Nodes.Count: > 0 } ? context.Argument(argument, style, used) : null;
    }

    /// <summary>Places scripts after a base.</summary>
    /// <param name="context">The context.</param>
    /// <param name="content">The base.</param>
    /// <param name="kind">What the base is.</param>
    /// <param name="sub">The subscript, or <see langword="null"/>.</param>
    /// <param name="sup">The superscript, or <see langword="null"/>.</param>
    /// <param name="size">The font size of the base.</param>
    /// <param name="isCramped">Whether the style is cramped.</param>
    /// <param name="areAligned">Whether both scripts start at one place (<c>m:alnScr</c>).</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox PlaceAfter(MathLayoutContext context, MathLayoutBox content, MathScriptBase kind, MathLayoutBox? sub, MathLayoutBox? sup, float size, bool isCramped, bool areAligned)
    {
        (float down, float up) = GetShifts(context, content, kind != MathScriptBase.Text, sub, sup, size, isCramped);
        bool isOperator = kind == MathScriptBase.LargeOperator;
        MathPlacedGlyph? last = isOperator ? null : MathGlyphEnds.Last(content);
        float supX = content.Width + (isOperator ? 0 : content.ItalicCorrection + Kern(context, last, content, sup, up, isSuperscript: true));
        float subX = content.Width + (isOperator ? -content.ItalicCorrection : Kern(context, last, content, sub, down, isSuperscript: false));
        if (areAligned && sub is not null && sup is not null)
        {
            float shared = context.Calibration.AlignedScriptsShareTheSuperscriptPosition ? supX : subX;
            supX = shared;
            subX = shared;
        }

        var builder = new MathBoxBuilder();
        builder.Add(content, 0);
        float right = content.FullWidth;
        if (sub is not null)
        {
            builder.Add(sub, subX, down);
            right = Math.Max(content.Width, subX + sub.FullWidth);
        }

        if (sup is not null)
        {
            builder.Add(sup, supX, -up);
            right = Math.Max(right, supX + sup.FullWidth);
        }

        // PowerPoint leaves no space after the limits of an n-ary operator.
        bool hasSpace = !isOperator && (sub is not null || sup is not null);
        return builder.Build(right + (hasSpace ? context.Get(MathConstant.SpaceAfterScript, size) : 0));
    }

    private static MathLayoutBox PlaceBefore(MathLayoutContext context, MathLayoutBox content, MathScriptBase kind, MathLayoutBox? sub, MathLayoutBox? sup, float size, bool isCramped)
    {
        if (sub is null && sup is null)
        {
            return content;
        }

        (float down, float up) = GetShifts(context, content, kind != MathScriptBase.Text, sub, sup, size, isCramped);
        float start = context.Get(MathConstant.SpaceAfterScript, size) + Math.Max(sub?.FullWidth ?? 0, sup?.FullWidth ?? 0);
        var builder = new MathBoxBuilder();
        if (sub is not null)
        {
            builder.Add(sub, start - sub.FullWidth, down);
        }

        if (sup is not null)
        {
            builder.Add(sup, start - sup.FullWidth, -up);
        }

        builder.Add(content, start);
        return builder.Build(start + content.Width, content.ItalicCorrection);
    }

    private static (float Down, float Up) GetShifts(MathLayoutContext context, MathLayoutBox content, bool followsBox, MathLayoutBox? sub, MathLayoutBox? sup, float size, bool isCramped)
    {
        float down = 0;
        float up = 0;
        if (sub is not null)
        {
            down = Math.Max(context.Get(MathConstant.SubscriptShiftDown, size), sub.Ascent - context.Get(MathConstant.SubscriptTopMax, size));
            down = followsBox ? Math.Max(down, content.Descent + context.Get(MathConstant.SubscriptBaselineDropMin, size)) : down;
        }

        if (sup is not null)
        {
            up = Math.Max(
                context.Get(isCramped ? MathConstant.SuperscriptShiftUpCramped : MathConstant.SuperscriptShiftUp, size),
                context.Get(MathConstant.SuperscriptBottomMin, size) + sup.Descent);
            up = followsBox ? Math.Max(up, content.Ascent - context.Get(MathConstant.SuperscriptBaselineDropMax, size)) : up;
        }

        if (sub is null || sup is null)
        {
            return (down, up);
        }

        float missing = context.Get(MathConstant.SubSuperscriptGapMin, size) - (up - sup.Descent + down - sub.Ascent);
        if (!(missing > 0))
        {
            return (down, up);
        }

        // MathML Core raises the superscript as far as SuperscriptBottomMaxWithSubscript and lowers the subscript by the rest.
        float room = context.Get(MathConstant.SuperscriptBottomMaxWithSubscript, size) - (up - sup.Descent);
        if (context.Calibration.SplitsScriptGap)
        {
            return (down + (missing / 2), up + Math.Max(missing / 2, room));
        }

        float raise = Math.Clamp(room, 0, missing);
        return (down + missing - raise, up + raise);
    }

    // OpenType MATH, MathKernInfo: the kerning at the height where the script begins and at the height where the base ends; the smaller one joins the glyphs.
    private static float Kern(MathLayoutContext context, MathPlacedGlyph? last, MathLayoutBox content, MathLayoutBox? script, float shift, bool isSuperscript)
    {
        if (context.Math is not { } math || script is null || last is not { } left || !ReferenceEquals(left.Face, math.Face))
        {
            return 0;
        }

        // A script that does not begin with a glyph still moves by the kerning of the base.
        MathPlacedGlyph? first = MathGlyphEnds.First(script) is { } glyph && ReferenceEquals(glyph.Face, math.Face) ? glyph : null;
        bool onlyScript = context.Calibration.KernsAtScriptEdgeOnly;
        float atScript = isSuperscript
            ? At(MathKernCorner.TopRight, onlyScript ? content.Ascent : shift - script.Descent, MathKernCorner.BottomLeft, -script.Descent)
            : At(MathKernCorner.BottomRight, script.Ascent - shift, MathKernCorner.TopLeft, script.Ascent);
        if (onlyScript)
        {
            return atScript;
        }

        float atBase = isSuperscript
            ? At(MathKernCorner.TopRight, content.Ascent, MathKernCorner.BottomLeft, content.Ascent - shift)
            : At(MathKernCorner.BottomRight, -content.Descent, MathKernCorner.TopLeft, shift - content.Descent);
        return Math.Min(atScript, atBase);

        float At(MathKernCorner baseCorner, float baseHeight, MathKernCorner scriptCorner, float scriptHeight)
        {
            return math.GetKern(left.GlyphId, baseCorner, baseHeight, left.FontSize) + (first is { } right ? math.GetKern(right.GlyphId, scriptCorner, scriptHeight, right.FontSize) : 0);
        }
    }

    private static bool IsText(MathArgument argument)
    {
        IReadOnlyList<MathNode> nodes = argument.Nodes;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i] is not MathRun)
            {
                return false;
            }
        }

        return true;
    }
}
