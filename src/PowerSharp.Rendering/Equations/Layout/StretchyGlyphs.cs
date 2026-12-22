// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Characters that grow with what they enclose (chapter 19 section 6.6.6, FR-MTH-185; T19.15.01): the glyph variants of the <c>MATH</c> table, then its glyph
/// assembly, then the largest variant, and synthesized shapes in the degraded layout or for a character that the math font cannot stretch.
/// </summary>
internal static class StretchyGlyphs
{
    /// <summary>The most repetitions of the extenders of an assembly, <c>MathMaxAssemblyRepetitions</c> (chapter 19 section 8.2).</summary>
    public static int MaxAssemblyRepetitions => ResourceLimits.Server.MathMaxAssemblyRepetitions;

    /// <summary>Stretches a character upwards.</summary>
    /// <param name="context">The context.</param>
    /// <param name="character">The character.</param>
    /// <param name="size">The font size.</param>
    /// <param name="minimum">The height that a glyph of the font must have.</param>
    /// <param name="target">The height of an assembly or a synthesized shape.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>The box. Its place on the axis is up to the caller.</returns>
    public static MathLayoutBox Vertical(MathLayoutContext context, Rune character, float size, float minimum, float target, RunProperties? format)
    {
        if (context.Math is { } math && math.Face.TryGetGlyph(character.Value, out ushort glyph))
        {
            MathLayoutBox own = context.GlyphBox(math.Face, glyph, size, character.ToString(), format);
            if (own.Height >= minimum)
            {
                return own;
            }

            if (math.GetVerticalConstruction(glyph, size) is { } construction)
            {
                foreach (MathVariant variant in construction.Variants)
                {
                    if (variant.Advance >= minimum)
                    {
                        return context.GlyphBox(math.Face, variant.Glyph, size, character.ToString(), format);
                    }
                }

                if (construction.Assembly is { } assembly && Assemble(math, assembly, size, target, character.ToString(), isVertical: true, format) is { } assembled)
                {
                    return assembled;
                }

                return construction.Variants.Length > 0
                    ? context.GlyphBox(math.Face, construction.Variants[^1].Glyph, size, character.ToString(), format)
                    : own;
            }

            return Synthesize(context, character, target, size, format, MathStretchDirection.Vertical) ?? own;
        }

        return Synthesize(context, character, target, size, format, MathStretchDirection.Vertical) ?? context.CharacterBox(character, size, format);
    }

    /// <summary>Stretches a character sideways until it covers a width.</summary>
    /// <param name="context">The context.</param>
    /// <param name="character">The character.</param>
    /// <param name="size">The font size.</param>
    /// <param name="width">The width to cover.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox Horizontal(MathLayoutContext context, Rune character, float size, float width, RunProperties? format)
    {
        if (context.Math is { } math && math.Face.TryGetGlyph(character.Value, out ushort glyph))
        {
            MathLayoutBox own = context.GlyphBox(math.Face, glyph, size, character.ToString(), format);
            if (own.Width >= width)
            {
                return own;
            }

            if (math.GetHorizontalConstruction(glyph, size) is { } construction)
            {
                foreach (MathVariant variant in construction.Variants)
                {
                    if (variant.Advance >= width)
                    {
                        return context.GlyphBox(math.Face, variant.Glyph, size, character.ToString(), format);
                    }
                }

                if (construction.Assembly is { } assembly && Assemble(math, assembly, size, width, character.ToString(), isVertical: false, format) is { } assembled)
                {
                    return assembled;
                }

                return construction.Variants.Length > 0
                    ? context.GlyphBox(math.Face, construction.Variants[^1].Glyph, size, character.ToString(), format)
                    : own;
            }

            return Synthesize(context, character, width, size, format, MathStretchDirection.Horizontal) ?? own;
        }

        return Synthesize(context, character, width, size, format, MathStretchDirection.Horizontal) ?? context.CharacterBox(character, size, format);
    }

    /// <summary>Lays out a large operator.</summary>
    /// <param name="context">The context.</param>
    /// <param name="character">The operator.</param>
    /// <param name="size">The font size.</param>
    /// <param name="isDisplayStyle">Whether the operator takes its display form: the first variant of at least <c>DisplayOperatorMinHeight</c>, else the largest.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>The box.</returns>
    public static MathLayoutBox LargeOperator(MathLayoutContext context, Rune character, float size, bool isDisplayStyle, RunProperties? format)
    {
        if (context.Math is not { } math || !math.Face.TryGetGlyph(character.Value, out ushort glyph))
        {
            return context.Degraded?.CreateLargeOperator(character.Value, size, isDisplayStyle) is { } shape
                ? MathLayoutBox.OfShape(shape, format)
                : context.CharacterBox(character, size, format);
        }

        MathLayoutBox own = context.GlyphBox(math.Face, glyph, size, character.ToString(), format);
        if (!isDisplayStyle || math.GetVerticalConstruction(glyph, size) is not { Variants.Length: > 0 } construction)
        {
            return own;
        }

        float minimum = Math.Max(context.Get(MathConstant.DisplayOperatorMinHeight, size), context.Calibration.DisplayOperatorMinRatio * own.Height);
        MathVariant chosen = construction.Variants[^1];
        foreach (MathVariant variant in construction.Variants)
        {
            if (variant.Advance >= minimum)
            {
                chosen = variant;
                break;
            }
        }

        return context.GlyphBox(math.Face, chosen.Glyph, size, character.ToString(), format);
    }

    /// <summary>Gets how far to lower a box so that its middle is at a height above the baseline.</summary>
    /// <param name="box">The box.</param>
    /// <param name="middle">The height.</param>
    /// <returns>The distance, negative to raise the box.</returns>
    public static float ShiftToCenter(MathLayoutBox box, float middle)
    {
        return ((box.Ascent - box.Descent) / 2) - middle;
    }

    /// <summary>Builds the assembly of a glyph: as few extenders as reach the target, with the surplus spread over the overlaps (OpenType MATH, GlyphAssembly).</summary>
    /// <param name="math">The math font.</param>
    /// <param name="assembly">The parts.</param>
    /// <param name="size">The font size.</param>
    /// <param name="target">The length to reach.</param>
    /// <param name="text">The character it stands for.</param>
    /// <param name="isVertical">Whether the parts go up from the bottom instead of from left to right.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>The box: a vertical assembly stands on its baseline. <see langword="null"/> when the parts cannot be joined.</returns>
    public static MathLayoutBox? Assemble(MathFontData math, MathAssembly assembly, float size, float target, string text, bool isVertical, RunProperties? format)
    {
        MathAssemblyPart[] parts = assembly.Parts;
        if (parts.Length == 0)
        {
            return null;
        }

        float minimumOverlap = assembly.MinConnectorOverlap;
        double fixedLength = 0;
        double extenderLength = 0;
        int fixedCount = 0;
        int extenderCount = 0;
        foreach (MathAssemblyPart part in parts)
        {
            if (part.IsExtender)
            {
                extenderLength += part.FullAdvance;
                extenderCount++;
            }
            else
            {
                fixedLength += part.FullAdvance;
                fixedCount++;
            }
        }

        // The length with r repetitions is fixed + r × extenders − overlap × (joints), and one more repetition must make it longer.
        double growth = extenderLength - (minimumOverlap * extenderCount);
        int repetitions = 0;
        if (extenderCount > 0)
        {
            if (!(growth > 0))
            {
                return null;
            }

            double missing = target - fixedLength + (minimumOverlap * (fixedCount - 1));
            repetitions = (int)Math.Clamp(Math.Ceiling(missing / growth), fixedCount == 0 ? 1 : 0, MaxAssemblyRepetitions);
        }

        var sequence = new List<MathAssemblyPart>(fixedCount + (extenderCount * repetitions));
        foreach (MathAssemblyPart part in parts)
        {
            for (int k = part.IsExtender ? repetitions : 1; k > 0; k--)
            {
                sequence.Add(part);
            }
        }

        // Every joint may overlap from the least to the shorter of its two connectors, and all joints use the same part of that range.
        float[] overlaps = new float[sequence.Count];
        double length = fixedLength + (extenderLength * repetitions) - ((double)minimumOverlap * (sequence.Count - 1));
        double range = 0;
        for (int i = 1; i < overlaps.Length; i++)
        {
            overlaps[i] = Math.Max(0, Math.Min(sequence[i - 1].EndConnectorLength, sequence[i].StartConnectorLength) - minimumOverlap);
            range += overlaps[i];
        }

        double used = range > 0 ? Math.Clamp((length - target) / range, 0, 1) : 0;
        length -= used * range;
        for (int i = 1; i < overlaps.Length; i++)
        {
            overlaps[i] = minimumOverlap + (float)(overlaps[i] * used);
        }

        return isVertical ? PlaceUpwards(math, sequence, overlaps, length, assembly.ItalicsCorrection, size, text, format) : PlaceSideways(math, sequence, overlaps, length, size, text, format);
    }

    private static MathLayoutBox PlaceUpwards(MathFontData math, List<MathAssemblyPart> sequence, float[] overlaps, double length, float italicCorrection, float size, string text, RunProperties? format)
    {
        float scale = math.GetScale(size);
        var glyphs = new MathPlacedGlyph[sequence.Count];
        float width = 0;
        double bottom = 0;
        for (int i = 0; i < glyphs.Length; i++)
        {
            bottom -= overlaps[i];
            GlyphMetrics metrics = math.Face.GetGlyphMetrics(sequence[i].Glyph);
            glyphs[i] = new MathPlacedGlyph(math.Face, sequence[i].Glyph, 0, (float)-(bottom - (metrics.Bounds.Y * scale)), size, 0);
            width = Math.Max(width, metrics.Advance * scale);
            bottom += sequence[i].FullAdvance;
        }

        return new MathLayoutBox(width, (float)length, 0, italicCorrection, content: new MathGlyphContent(text, glyphs, format));
    }

    private static MathLayoutBox PlaceSideways(MathFontData math, List<MathAssemblyPart> sequence, float[] overlaps, double length, float size, string text, RunProperties? format)
    {
        float scale = math.GetScale(size);
        var glyphs = new MathPlacedGlyph[sequence.Count];
        float ascent = float.NegativeInfinity;
        float descent = float.NegativeInfinity;
        double left = 0;
        for (int i = 0; i < glyphs.Length; i++)
        {
            left -= overlaps[i];
            GlyphMetrics metrics = math.Face.GetGlyphMetrics(sequence[i].Glyph);
            RectangleF ink = metrics.Bounds;

            // A combining mark has its ink before its origin and no advance.
            float bearing = metrics.Advance <= 0 ? ink.X * scale : 0;
            glyphs[i] = new MathPlacedGlyph(math.Face, sequence[i].Glyph, (float)left - bearing, 0, size, 0);
            ascent = Math.Max(ascent, (ink.Y + ink.Height) * scale);
            descent = Math.Max(descent, -ink.Y * scale);
            left += sequence[i].FullAdvance;
        }

        return new MathLayoutBox((float)Math.Max(0, length), ascent, descent, content: new MathGlyphContent(text, glyphs, format));
    }

    private static MathLayoutBox? Synthesize(MathLayoutContext context, Rune character, float target, float size, RunProperties? format, MathStretchDirection direction)
    {
        if (!SynthesizedMathGlyphs.TryGetDirection(character.Value, out MathStretchDirection own) || own != direction)
        {
            return null;
        }

        float wanted = Math.Max(0, target);
        MathShape? shape = context.Degraded is { } degraded
            ? degraded.CreateStretchy(character.Value, wanted, size)
            : SynthesizedMathGlyphs.Synthesize(character.Value, wanted, size, context.Get(MathConstant.RadicalRuleThickness, size), context.Get(MathConstant.AxisHeight, size));
        return shape is null ? null : MathLayoutBox.OfShape(shape, format);
    }
}
