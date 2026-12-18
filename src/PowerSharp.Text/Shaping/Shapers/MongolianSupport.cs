// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The Mongolian free variation selectors in the Arabic shaper (chapter 12 section 6.10.1 and FR-LYT-171): U+180B to U+180D
/// (FVS1 to FVS3) and U+180F (FVS4) choose one of the glyph variants of the letter they follow.
/// </summary>
/// <remarks>
/// <para>
/// A face offers the variants in one of two ways, and both work without help from this class because the stages of the pipeline keep
/// the selector next to its letter:
/// </para>
/// <list type="bullet">
/// <item><description>
/// <c>cmap</c> format 14: the mapping stage (<see cref="MappingStage.Map"/>) maps a letter followed by a selector of the same grapheme
/// cluster to the glyph the subtable lists for the sequence (U+180B to U+180D and U+180F are variation selectors for it), and the letter
/// keeps that glyph through the joining features unless one of their lookups lists it.
/// </description></item>
/// <item><description>
/// <c>GSUB</c>: the selector keeps an entry of its own in the buffer, with the glyph of its character, until the finishing stage hides it,
/// so ligature, contextual and chaining lookups match the sequence of letter and selector wherever the face lists the selector's glyph.
/// The joining analysis treats the selectors as transparent (Joining_Type T), so a selector neither breaks the join of the letters
/// around it nor takes a joining form of its own.
/// </description></item>
/// </list>
/// <para>
/// What this class adds is the one thing the joining analysis cannot give a selector: the feature of the letter's joining form. The
/// joining features (<c>isol</c>, <c>init</c>, <c>medi</c>, <c>fina</c>) are applied only to the glyphs the analysis gave their mask,
/// and a transparent character gets none. A face that keys a positional lookup on the selector itself (a single substitution of the
/// selector's glyph inside <c>fina</c>, say) would never see it. <see cref="InheritFormMasks"/> therefore gives each selector the mask
/// of the glyph it follows, which makes the selector part of the form of its letter: every lookup of the letter's feature may match it,
/// and no lookup of another form does. Lookups that start on the letter are not affected. The Microsoft script specifications do not
/// describe the selectors; this is the default chosen (reported as a spec gap in T12.08.02).
/// </para>
/// <para>
/// A selector without a face mapping for its sequence and without lookups that mention it changes nothing: the letter keeps its glyph
/// and the selector is hidden like any default-ignorable character (<see cref="DefaultIgnorables"/>).
/// </para>
/// </remarks>
internal static class MongolianSupport
{
    /// <summary>Tells whether a character is one of the Mongolian free variation selectors.</summary>
    /// <param name="codePoint">The character.</param>
    /// <returns><see langword="true"/> for U+180B to U+180D and U+180F.</returns>
    public static bool IsFreeVariationSelector(int codePoint)
    {
        return codePoint is (>= 0x180B and <= 0x180D) or 0x180F;
    }

    /// <summary>
    /// Gives every free variation selector the feature mask of the glyph it follows in its grapheme cluster, after the joining analysis
    /// gave that glyph the mask of its joining form. A selector that follows no glyph of its cluster (it starts the cluster, which
    /// only damaged or unusual text does) keeps the global mask; so does a selector after another selector, which takes the mask of
    /// the letter before both.
    /// </summary>
    /// <param name="buffer">The buffer after the joining masks were set, outside a substitution pass.</param>
    public static void InheritFormMasks(ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Span<GlyphInfo> info = buffer.Info;
        int letter = -1;
        for (int i = 0; i < info.Length; i++)
        {
            if (!IsFreeVariationSelector(info[i].CodePoint))
            {
                letter = i;
                continue;
            }

            if (letter >= 0 && info[letter].Cluster == info[i].Cluster)
            {
                info[i].Mask |= info[letter].Mask;
            }
        }
    }
}
