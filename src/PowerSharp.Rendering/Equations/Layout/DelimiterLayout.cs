// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Lays out delimiters (chapter 19 sections 6.6.4 and 6.6.6; T19.15.02): an opening, a closing and separating characters that grow with their content. A
/// character that the file declares as empty draws nothing.
/// </summary>
internal static class DelimiterLayout
{
    /// <summary>Lays out a delimiter.</summary>
    /// <param name="context">The context.</param>
    /// <param name="delimiter">The delimiter.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box as an atom that opens on the left and closes on the right.</returns>
    public static MathAtomLayout Layout(MathLayoutContext context, MathDelimiter delimiter, MathStyleLevel style)
    {
        float size = context.SizeOf(delimiter, style);
        RunProperties? format = MathLayoutContext.FormatOf(delimiter);
        IReadOnlyList<MathArgument> arguments = delimiter.Arguments;
        MathStyleRole role = arguments.Count > 1 && context.Calibration.SeparatedArgumentsAreInline ? MathStyleRole.TableCell : MathStyleRole.Same;
        var parts = new MathAtomLayout[arguments.Count];
        float ascent = 0;
        float descent = 0;
        bool hasContent = false;
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = context.Row(arguments[i], style, role);
            MathLayoutBox box = parts[i].Box;
            if (box.Width > 0)
            {
                ascent = hasContent ? Math.Max(ascent, box.Ascent) : box.Ascent;
                descent = hasContent ? Math.Max(descent, box.Descent) : box.Descent;
                hasContent = true;
            }
        }

        var extent = new MathLayoutBox(0, ascent, descent);
        bool isAlone = string.IsNullOrEmpty(delimiter.EffectiveBeginCharacter) != string.IsNullOrEmpty(delimiter.EffectiveEndCharacter)
            && !arguments.All(static argument => argument.Nodes.All(static node => node is MathRun));
        MathPositionedBox? Fence(string text)
        {
            return MathLayoutContext.FirstRune(text) is { } character
                ? Stretch(context, character, extent, size, delimiter.EffectiveGrow && hasContent, delimiter.EffectiveShape == MathDelimiterShape.Match, isAlone, format)
                : null;
        }

        var builder = new MathBoxBuilder();
        float x = 0;
        void Add(MathPositionedBox? fence)
        {
            if (fence is { } placed)
            {
                builder.Add(placed.Box, x, placed.Y);
                x += placed.Box.Width;
            }
        }

        // One separator serves every place, so that many arguments do not build many assemblies.
        MathPositionedBox? separator = parts.Length > 1 ? Fence(delimiter.EffectiveSeparatorCharacter) : null;
        MathAtomClass between = MathLayoutContext.FirstRune(delimiter.EffectiveSeparatorCharacter) is { } sign ? AtomSpacing.GetCharacterClass(sign.Value) : MathAtomClass.Ord;
        between = between is MathAtomClass.Open or MathAtomClass.Close ? MathAtomClass.Ord : between;
        Add(Fence(delimiter.EffectiveBeginCharacter));
        for (int i = 0; i < parts.Length; i++)
        {
            MathAtomLayout part = parts[i];
            if (i > 0)
            {
                x += separator is null ? 0 : AtomSpacing.GetSpacing(parts[i - 1].Right, between, style, size);
                Add(separator);
                x += separator is null ? 0 : AtomSpacing.GetSpacing(between, part.Left, style, size);
            }

            builder.Add(part.Box, x);
            x += part.Box.FullWidth;
        }

        Add(Fence(delimiter.EffectiveEndCharacter));
        MathLayoutBox result = builder.Build(x);
        return context.Calibration.DelimitersAreInner ? MathAtomLayout.Of(result, MathAtomClass.Inner) : new MathAtomLayout(result, MathAtomClass.Open, MathAtomClass.Close);
    }

    /// <summary>Gets the height that covers a box evenly on both sides of the axis.</summary>
    /// <param name="content">The box.</param>
    /// <param name="axis">The axis above the baseline.</param>
    /// <returns>The height.</returns>
    public static float GetSymmetricHeight(MathLayoutBox content, float axis)
    {
        return 2 * Math.Max(0, Math.Max(content.Ascent - axis, content.Descent + axis));
    }

    private static MathPositionedBox Stretch(MathLayoutContext context, Rune character, MathLayoutBox content, float size, bool grows, bool matches, bool isAlone, RunProperties? format)
    {
        float axis = context.Get(MathConstant.AxisHeight, size);
        MathLayoutBox own = StretchyGlyphs.Vertical(context, character, size, 0, 0, format);
        if (!grows)
        {
            return OnAxis(own);
        }

        float symmetric = GetSymmetricHeight(content, axis);
        if (!context.Calibration.DividesDelimitersLikeContent)
        {
            float exactly = matches ? content.Height : symmetric;
            MathLayoutBox exact = StretchyGlyphs.Vertical(context, character, size, exactly, exactly, format);
            return matches && exact.Height > own.Height ? At(exact, (content.Ascent - content.Descent) / 2) : OnAxis(exact);
        }

        // PowerPoint 16.0 takes the first glyph that covers the content, evenly around the axis when the content is low, and builds an assembly that is symmetric around
        // the axis when no glyph is large enough.
        float target = Math.Max(0, content.Height - (context.Calibration.DelimiterShortfallEm * size));
        bool isLow = symmetric <= context.Calibration.SymmetricDelimiterMaxEm * size;
        float covered = isLow ? symmetric : content.Height;
        float needed = isAlone ? content.Height + (context.Calibration.OneSidedDelimiterExcessEm * size) : covered - (context.Calibration.DelimiterGlyphShortfallEm * size);
        if (own.Height >= needed)
        {
            return OnAxis(own);
        }

        bool isAssembled = needed > GetLargestVariant(context, character, size);
        MathLayoutBox stretched = StretchyGlyphs.Vertical(context, character, size, needed, target, format);
        if (isAssembled || isLow)
        {
            return OnAxis(stretched);
        }

        float above = Math.Max(0, content.Ascent - axis);
        float below = Math.Max(0, content.Descent + axis);
        return At(stretched, above + below > 0 ? axis + (stretched.Height * (above - below) / (2 * (above + below))) : axis);

        MathPositionedBox OnAxis(MathLayoutBox box)
        {
            return At(box, axis);
        }

        static MathPositionedBox At(MathLayoutBox box, float middle)
        {
            return new MathPositionedBox(0, StretchyGlyphs.ShiftToCenter(box, middle), box);
        }
    }

    private static float GetLargestVariant(MathLayoutContext context, Rune character, float size)
    {
        return context.Math is { } math && math.Face.TryGetGlyph(character.Value, out ushort glyph) && math.GetVerticalConstruction(glyph, size) is { Variants.Length: > 0 } construction
            ? construction.Variants[^1].Advance
            : 0;
    }
}
