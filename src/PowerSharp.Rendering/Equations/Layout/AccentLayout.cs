// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// Lays out accents (chapter 19 section 6.6.4, FR-MTH-187; T19.15.03): the accent stands over the attachment point of its letter, rises with a base taller
/// than <c>AccentBaseHeight</c>, takes its flat form above <c>FlattenedAccentBaseHeight</c>, and grows with a wide base.
/// </summary>
internal static class AccentLayout
{
    /// <summary>Lays out an accent.</summary>
    /// <param name="context">The context.</param>
    /// <param name="accent">The accent.</param>
    /// <param name="style">The style it stands in.</param>
    /// <returns>The box, as wide as the base.</returns>
    public static MathLayoutBox Layout(MathLayoutContext context, MathAccent accent, MathStyleLevel style)
    {
        MathLayoutBox content = context.Argument(accent.Base, style, MathStyleRole.AccentBase);
        if (MathLayoutContext.FirstRune(accent.EffectiveCharacter) is not { } character)
        {
            return content;
        }

        float size = context.SizeOf(accent, style);
        RunProperties? format = MathLayoutContext.FormatOf(accent);
        bool isSingle = TryGetSingleGlyph(content, out MathPlacedGlyph letter);
        bool isFlat = content.Ascent > context.Get(MathConstant.FlattenedAccentBaseHeight, size);
        (MathLayoutBox mark, float attachment) = context.Math is { } math && math.Face.TryGetGlyph(character.Value, out ushort glyph)
            ? Choose(context, math, glyph, character, content.FullWidth, size, isSingle, isFlat, format)
            : ChooseText(context, character, content.FullWidth, size, format);

        // A letter without an attachment point of its own is held at its middle.
        float anchor = content.FullWidth / 2;
        if (isSingle && context.Math is { } font && ReferenceEquals(letter.Face, font.Face))
        {
            anchor = font.TryGetTopAccentAttachment(letter.GlyphId, letter.FontSize, out float own) ? own : content.Width / 2;
        }

        float raise = Math.Max(0, content.Ascent - context.Get(MathConstant.AccentBaseHeight, size));
        var builder = new MathBoxBuilder();
        builder.Add(content, 0);
        builder.Add(mark, anchor - attachment, -raise);
        return builder.Build(content.FullWidth);
    }

    // The accent and the place in it that goes over the anchor. A single letter keeps the glyph of an accent that is built from parts, such as an arrow, and
    // takes the largest other variant that is not wider than itself; a wide base is covered.
    private static (MathLayoutBox Box, float Attachment) Choose(MathLayoutContext context, MathFontData math, ushort glyph, Rune character, float width, float size, bool isSingle, bool isFlat, RunProperties? format)
    {
        ushort chosen = glyph;
        MathConstruction? construction = math.GetHorizontalConstruction(glyph, size);
        bool hasOwnFlatForm = isFlat && isSingle && math.Face.TryGetFlattenedAccentGlyph(glyph, out _);
        if (construction is not null && !hasOwnFlatForm)
        {
            if (construction.Assembly is { } assembly)
            {
                if (!isSingle && StretchyGlyphs.Assemble(math, assembly, size, width, character.ToString(), isVertical: false, format) is { } assembled)
                {
                    return (assembled, assembled.Width / 2);
                }
            }
            else
            {
                foreach (MathVariant variant in construction.Variants)
                {
                    chosen = variant.Advance <= width ? variant.Glyph : chosen;
                }
            }
        }

        if (isFlat && math.Face.TryGetFlattenedAccentGlyph(chosen, out ushort flat))
        {
            chosen = flat;
        }

        MathLayoutBox box = context.GlyphBox(math.Face, chosen, size, character.ToString(), format);
        GlyphMetrics metrics = math.Face.GetGlyphMetrics(chosen);

        // GlyphBox starts the box of a glyph without advance at its ink; the attachment point counts from the origin of the glyph.
        float shift = metrics.Advance <= 0 ? -metrics.Bounds.X * math.GetScale(size) : 0;
        return (box, math.TryGetTopAccentAttachment(chosen, size, out float attachment) ? attachment + shift : box.Width / 2);
    }

    // The degraded layout: the spacing accent of the text font, or a synthesized arrow, brace or bracket.
    private static (MathLayoutBox Box, float Attachment) ChooseText(MathLayoutContext context, Rune character, float width, float size, RunProperties? format)
    {
        int spacing = character.Value switch
        {
            0x0300 => 0x0060,
            0x0301 => 0x00B4,
            0x0302 => 0x02C6,
            0x0303 => 0x02DC,
            0x0304 or 0x0305 => 0x00AF,
            0x0306 => 0x02D8,
            0x0307 => 0x02D9,
            0x0308 => 0x00A8,
            0x030A => 0x02DA,
            0x030C => 0x02C7,
            0x20D6 => 0x2190,
            0x20D7 => 0x2192,
            0x20E1 => 0x2194,
            _ => character.Value,
        };
        MathLayoutBox box;
        if (SynthesizedMathGlyphs.TryGetDirection(spacing, out MathStretchDirection direction) && direction == MathStretchDirection.Horizontal)
        {
            box = StretchyGlyphs.Horizontal(context, new Rune(spacing), size, width, format);
            float lift = context.Get(MathConstant.AccentBaseHeight, size) + context.Get(MathConstant.OverbarRuleThickness, size) + box.Descent;
            box = new MathLayoutBox(box.Width, box.Ascent + lift, box.Descent - lift, 0, [new MathPositionedBox(0, -lift, box)]);
        }
        else
        {
            box = context.CharacterBox(new Rune(spacing), size, format);
        }

        return (box, box.Width / 2);
    }

    private static bool TryGetSingleGlyph(MathLayoutBox box, out MathPlacedGlyph glyph)
    {
        MathLayoutBox current = box;
        while (current.Content is null && current.Children.Count == 1)
        {
            current = current.Children[0].Box;
        }

        if (current.Content is MathGlyphContent { Glyphs.Count: 1 } content)
        {
            glyph = content.Glyphs[0];
            return true;
        }

        glyph = default;
        return false;
    }
}
