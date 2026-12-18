// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// Emoji sequences in shaping (chapter 12 section 6.10.1, FR-LYT-178, UTS #51): ZWJ, modifier, keycap, tag and flag sequences shape as
/// one cluster, through the face's own substitutions where it has them and as their components where it has not.
/// </summary>
/// <remarks>
/// <para>
/// No stage of this class forms a sequence; the font does, through the default features (<c>ccmp</c>, <c>locl</c>, <c>rlig</c>,
/// <c>rclt</c>, <c>calt</c>, <c>clig</c>, <c>liga</c>), which is where colour emoji fonts put their ligatures, and colour tables
/// (<c>COLR</c>, <c>SVG</c>, <c>sbix</c>, <c>CBDT</c>) attach their pictures to the glyphs the substitution produced. What the pipeline
/// guarantees for emoji is:
/// </para>
/// <list type="bullet">
/// <item><description>
/// One cluster per sequence: the normalization stage makes one grapheme cluster of every emoji sequence (UAX #29 rules GB9, GB11, GB12
/// and GB13, which UTS #51 keeps in step with its sequences), every glyph of the sequence has its cluster, and a ligature that forms
/// takes it as a whole.
/// </description></item>
/// <item><description>
/// Components when the face has no ligature: joiners (U+200D), variation selectors (U+FE0E, U+FE0F) and tag characters (U+E0020 to
/// U+E007F) are default-ignorable and become invisible glyphs of zero advance, so a ZWJ sequence shows its elements side by side, a
/// modifier sequence its base and its skin-tone swatch, a tag sequence its base flag and a flag sequence its two regional indicators.
/// </description></item>
/// <item><description>
/// A keycap sequence without ligature shows its base and the combining enclosing keycap (U+20E3), which <see cref="PositionKeycaps"/>
/// centres on the base: left alone, the enclosing mark would have no advance and be drawn after the base instead of around it.
/// </description></item>
/// </list>
/// </remarks>
internal static class EmojiShaping
{
    private const char CombiningEnclosingKeycap = '\u20E3';

    /// <summary>
    /// Centres the combining enclosing keycap of every keycap sequence the face did not turn into one glyph on the glyph it follows: the
    /// ink of the keycap gets the centre of the ink of the base, in both directions. A keycap whose GPOS lookups placed it, or whose
    /// base or keycap has no ink, stays where it is. Vertical items are left alone.
    /// </summary>
    /// <param name="buffer">The buffer after positioning, with the attachments resolved and the advances of marks zero.</param>
    /// <param name="face">The face.</param>
    /// <param name="item">The text of the item.</param>
    /// <param name="itemStart">The UTF-16 index of the item in the context text, which cluster values count from.</param>
    /// <returns>The number of keycaps moved.</returns>
    public static int PositionKeycaps(ShapingBuffer buffer, FontFace face, ReadOnlySpan<char> item, int itemStart)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        if (buffer.IsVertical || item.IndexOf(CombiningEnclosingKeycap) < 0)
        {
            return 0;
        }

        Span<GlyphInfo> info = buffer.Info;
        Span<GlyphPosition> positions = buffer.Positions;
        int moved = 0;
        var segments = new EmojiSequenceEnumerator(item);
        while (segments.MoveNext())
        {
            if (segments.Kind != EmojiSequenceKind.Keycap)
            {
                continue;
            }

            if (TryFindKeycap(info, itemStart + segments.Start, out int keycap, out int baseIndex)
                && Center(buffer, face, info, positions, baseIndex, keycap))
            {
                moved++;
            }
        }

        return moved;
    }

    /// <summary>Finds the glyph of the enclosing keycap of a cluster and the visible glyph before it that is its base.</summary>
    private static bool TryFindKeycap(ReadOnlySpan<GlyphInfo> info, int cluster, out int keycap, out int baseIndex)
    {
        keycap = -1;
        baseIndex = -1;
        for (int i = 0; i < info.Length; i++)
        {
            if (info[i].Cluster != cluster)
            {
                continue;
            }

            if (info[i].CodePoint == CombiningEnclosingKeycap && (info[i].Properties & GlyphProperties.Ligature) == 0)
            {
                keycap = i;
            }
            else if (keycap < 0 && (info[i].Properties & GlyphProperties.DefaultIgnorable) == 0)
            {
                baseIndex = i;
            }
        }

        return keycap >= 0 && baseIndex >= 0;
    }

    private static bool Center(ShapingBuffer buffer, FontFace face, ReadOnlySpan<GlyphInfo> info, Span<GlyphPosition> positions, int baseIndex, int keycap)
    {
        if (positions[keycap].XOffset != 0 || positions[keycap].YOffset != 0 || info[baseIndex].GlyphId >= face.GlyphCount || info[keycap].GlyphId >= face.GlyphCount)
        {
            return false;
        }

        RectangleF baseBounds = face.GetGlyphMetrics(info[baseIndex].GlyphId).Bounds;
        RectangleF keycapBounds = face.GetGlyphMetrics(info[keycap].GlyphId).Bounds;
        if (baseBounds.Width <= 0 || baseBounds.Height <= 0 || keycapBounds.Width <= 0 || keycapBounds.Height <= 0)
        {
            return false;
        }

        // The pens of the two glyphs: the keycap has no advance and follows the base in the order of the text, so in a left-to-right
        // item its pen is the end of the base and in a right-to-left item, where the keycap is drawn first, the start of the base.
        // Every glyph between them is invisible with a zero advance.
        long baseToKeycap = buffer.Direction == TextDirection.RightToLeft ? 0 : positions[baseIndex].XAdvance;
        double baseCentreX = positions[baseIndex].XOffset + ((baseBounds.Left + baseBounds.Right) / 2.0);
        double baseCentreY = positions[baseIndex].YOffset + ((baseBounds.Top + baseBounds.Bottom) / 2.0);
        double keycapCentreX = baseToKeycap + ((keycapBounds.Left + keycapBounds.Right) / 2.0);
        double keycapCentreY = (keycapBounds.Top + keycapBounds.Bottom) / 2.0;
        positions[keycap] = positions[keycap] with
        {
            XOffset = Clamp(Math.Round(baseCentreX - keycapCentreX)),
            YOffset = Clamp(Math.Round(baseCentreY - keycapCentreY)),
        };
        return true;
    }

    private static int Clamp(double value)
    {
        return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }
}
