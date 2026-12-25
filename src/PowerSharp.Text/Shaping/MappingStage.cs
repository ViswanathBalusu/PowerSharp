// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The character-to-glyph mapping and mirroring stages of shaping (chapter 12 section 6.10.1, steps 2 and 3; FR-LYT-141): every
/// character of the buffer gets its glyph from the <c>cmap</c> of the face, variation sequences through the format 14 subtable, and in
/// a right-to-left item mirrored characters get the glyph of their mirror image (chapter 12 section 6.8).
/// </summary>
internal static class MappingStage
{
    private const int HangulChoseongFiller = 0x115F;
    private const int HangulJungseongFiller = 0x1160;

    /// <summary>Maps every character of the buffer to a glyph and sets the glyph properties.</summary>
    /// <param name="buffer">The buffer, filled by the normalization stage.</param>
    /// <param name="face">The face.</param>
    /// <remarks>
    /// A character followed by a variation selector in the same cluster takes the glyph the face lists for the sequence; when the face
    /// does not list it, the glyph of the character alone (chapter 12 section 6.10.1, step 2). The selector keeps its own entry, marked
    /// default-ignorable, for the finishing stage to hide. A character the face does not map gets glyph 0 and
    /// <see cref="GlyphProperties.Unmapped"/>; font fallback has had its chance before shaping (chapter 12 section 6.4). A glyph is a
    /// mark when its <c>GDEF</c> class is mark or, for a face without glyph classes, when its character is a nonspacing or enclosing mark
    /// that is not default-ignorable. The Hangul fillers U+115F and U+1160 are default-ignorable too, but they stand for the missing jamo of a
    /// block, and a face that has a glyph for them gives the block its width there: they are only hidden when the face does not map them.
    /// </remarks>
    public static void Map(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        GdefTable? gdef = face.Gdef;
        bool hasGlyphClasses = gdef?.GlyphClasses is not null;
        Span<GlyphInfo> infos = buffer.Info;
        for (int i = 0; i < infos.Length; i++)
        {
            ref GlyphInfo info = ref infos[i];
            int codePoint = info.CodePoint;
            GlyphProperties properties = GlyphProperties.None;
            bool selector = IsVariationSelector(codePoint);
            if (selector)
            {
                properties |= GlyphProperties.VariationSelector;
            }

            if (UnicodeTables.IsDefaultIgnorableCodePoint(codePoint))
            {
                properties |= GlyphProperties.DefaultIgnorable;
            }

            ushort glyph;
            bool mapped;
            if (!selector && i + 1 < infos.Length && infos[i + 1].Cluster == info.Cluster && IsVariationSelector(infos[i + 1].CodePoint)
                && face.TryGetGlyph(codePoint, infos[i + 1].CodePoint, out glyph))
            {
                mapped = true;
                properties |= GlyphProperties.VariationSequence;
            }
            else
            {
                mapped = face.TryGetGlyph(codePoint, out glyph);
            }

            if (!mapped)
            {
                properties |= GlyphProperties.Unmapped;
            }
            else if (codePoint is HangulChoseongFiller or HangulJungseongFiller)
            {
                properties &= ~GlyphProperties.DefaultIgnorable;
            }

            info.GlyphId = glyph;
            info.CombiningClass = UnicodeTables.GetCanonicalCombiningClass(codePoint);
            info.Properties = properties | MarkProperty(gdef, hasGlyphClasses, glyph, codePoint, properties);
        }
    }

    /// <summary>
    /// Mirrors the characters of a right-to-left item (chapter 12 sections 6.8 and 6.10.1, step 3), as the OpenType specification describes it: a character
    /// with a Bidi_Mirroring_Glyph takes the glyph of that character when the face maps it. The other Bidi_Mirrored characters are the job of the
    /// face's <c>rtlm</c> feature, which fonts write for those only (Noto Sans has it without brackets and quotation marks): they get its mask when the feature plan has it.
    /// </summary>
    /// <param name="buffer">The mapped buffer.</param>
    /// <param name="face">The face.</param>
    /// <param name="rtlmMask">The mask of <c>rtlm</c> in the item's feature plan (<see cref="FeaturePlan.GetMask"/>); 0 when the face has no <c>rtlm</c> for the item.</param>
    /// <remarks>A glyph chosen by a variation sequence is the font's explicit choice and is kept; a mirror image that neither the face nor its <c>rtlm</c> has leaves the glyph unchanged.</remarks>
    public static void Mirror(ShapingBuffer buffer, FontFace face, uint rtlmMask)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        if (buffer.Direction != TextDirection.RightToLeft)
        {
            return;
        }

        GdefTable? gdef = face.Gdef;
        bool hasGlyphClasses = gdef?.GlyphClasses is not null;
        foreach (ref GlyphInfo info in buffer.Info)
        {
            if ((info.Properties & GlyphProperties.VariationSequence) != 0 || !UnicodeTables.IsBidiMirrored(info.CodePoint))
            {
                continue;
            }

            if (!UnicodeTables.TryGetBidiMirroringGlyph(info.CodePoint, out int mirrored)
                || !face.TryGetGlyph(mirrored, out ushort glyph))
            {
                info.Mask |= rtlmMask;
                continue;
            }

            GlyphProperties properties = (info.Properties & ~(GlyphProperties.Unmapped | GlyphProperties.Mark)) | GlyphProperties.Mirrored;
            info.CodePoint = mirrored;
            info.GlyphId = glyph;
            info.Properties = properties | MarkProperty(gdef, hasGlyphClasses, glyph, mirrored, properties);
        }
    }


    /// <summary>Tells whether a code point has the Unicode property Variation_Selector.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> for U+180B to U+180D, U+180F, U+FE00 to U+FE0F and U+E0100 to U+E01EF.</returns>
    public static bool IsVariationSelector(int codePoint)
    {
        return codePoint is (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF) or (>= 0x180B and <= 0x180D) or 0x180F;
    }

    private static GlyphProperties MarkProperty(GdefTable? gdef, bool hasGlyphClasses, ushort glyph, int codePoint, GlyphProperties properties)
    {
        bool mark = hasGlyphClasses
            ? gdef!.GetGlyphClass(glyph) == GlyphClass.Mark
            : (properties & GlyphProperties.DefaultIgnorable) == 0
                && UnicodeTables.GetGeneralCategory(codePoint) is UcdGeneralCategory.NonspacingMark or UcdGeneralCategory.EnclosingMark;
        return mark ? GlyphProperties.Mark : GlyphProperties.None;
    }
}
