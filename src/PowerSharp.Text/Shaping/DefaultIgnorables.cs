// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// Hides default-ignorable characters (chapter 12 section 6.10.1, steps 6 and 7; FR-LYT-141): joiners, variation selectors, soft
/// hyphens, bidi controls and the other characters with the Unicode property Default_Ignorable_Code_Point become zero-advance invisible
/// glyphs, whatever glyph the face has for them.
/// </summary>
/// <remarks>
/// <para>
/// A glyph is hidden when its character is default-ignorable and no GSUB lookup substituted it or formed a ligature with it: a font that
/// substitutes a joiner means its own glyph. Hiding has two steps. Before attachments are resolved (<see cref="GposApplier.Finish"/>),
/// <see cref="ZeroAdvances"/> gives the glyph a zero advance and offset, so that marks attached across it keep their place. After
/// positioning, <see cref="Hide"/> makes it invisible: it becomes the glyph of U+0020 SPACE of the face, with a zero advance and
/// offset. A face without a space glyph has no invisible glyph to offer, so the glyph is removed instead and its characters join the
/// cluster of the glyph before it, or of the glyph after it when it comes first.
/// </para>
/// <para>
/// The characters keep taking part in shaping until then: GSUB matches them where they are listed and passes over them otherwise, the
/// zero width non-joiner blocks ligatures, and GPOS passes over them (<see cref="ContextMatcher"/>).
/// </para>
/// </remarks>
internal static class DefaultIgnorables
{
    private const int Space = 0x0020;

    /// <summary>Tells whether a glyph is hidden: its character is default-ignorable and substitution left it alone.</summary>
    /// <param name="info">The glyph.</param>
    /// <returns><see langword="true"/> when the glyph is hidden.</returns>
    public static bool IsHidden(in GlyphInfo info)
    {
        return (info.Properties & GlyphProperties.DefaultIgnorable) != 0
            && (info.Properties & (GlyphProperties.Substituted | GlyphProperties.Ligature)) == 0;
    }

    /// <summary>Gives every hidden glyph a zero advance and offset, before attachments are resolved.</summary>
    /// <param name="buffer">The positioned buffer.</param>
    /// <returns>The number of hidden glyphs.</returns>
    public static int ZeroAdvances(ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Span<GlyphInfo> info = buffer.Info;
        Span<GlyphPosition> positions = buffer.Positions;
        int hidden = 0;
        for (int i = 0; i < info.Length; i++)
        {
            if (IsHidden(info[i]))
            {
                positions[i] = default;
                hidden++;
            }
        }

        return hidden;
    }

    /// <summary>Makes every hidden glyph the invisible space glyph of the face with a zero position, or removes it when the face has no space glyph.</summary>
    /// <param name="buffer">The positioned buffer, attachments resolved.</param>
    /// <param name="face">The face.</param>
    public static void Hide(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        Span<GlyphInfo> info = buffer.Info;
        Span<GlyphPosition> positions = buffer.Positions;
        bool any = false;
        foreach (ref readonly GlyphInfo glyph in info)
        {
            if (IsHidden(glyph))
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return;
        }

        if (face.TryGetGlyph(Space, out ushort space) && space < face.GlyphCount)
        {
            for (int i = 0; i < info.Length; i++)
            {
                if (IsHidden(info[i]))
                {
                    info[i].GlyphId = space;
                    info[i].SetClass(GlyphClass.Base);
                    positions[i] = default;
                }
            }

            return;
        }

        Remove(buffer);
    }

    /// <summary>Removes the hidden glyphs; a cluster that loses its last glyph joins the glyph before it, or the glyph after it when it has none.</summary>
    private static void Remove(ShapingBuffer buffer)
    {
        Span<GlyphInfo> info = buffer.Info;
        bool[] rented = ArrayPool<bool>.Shared.Rent(info.Length);
        try
        {
            Span<bool> removed = rented.AsSpan(0, info.Length);
            int firstKept = -1;
            int leadingCluster = int.MaxValue;
            for (int i = 0; i < info.Length; i++)
            {
                removed[i] = IsHidden(info[i]);
                if (removed[i] && firstKept < 0)
                {
                    leadingCluster = Math.Min(leadingCluster, info[i].Cluster);
                }
                else if (!removed[i] && firstKept < 0)
                {
                    firstKept = i;
                }
            }

            // Removed glyphs before the first glyph that stays give their characters to its cluster; any later removed glyph's characters
            // already lie in the range of the glyph before it, which reaches the next cluster that stays.
            if (firstKept > 0 && leadingCluster < info[firstKept].Cluster)
            {
                int joined = info[firstKept].Cluster;
                for (int i = firstKept; i < info.Length && (removed[i] || info[i].Cluster == joined); i++)
                {
                    if (!removed[i])
                    {
                        info[i].Cluster = leadingCluster;
                    }
                }
            }

            buffer.RemoveGlyphs(removed);
        }
        finally
        {
            ArrayPool<bool>.Shared.Return(rented);
        }
    }
}
