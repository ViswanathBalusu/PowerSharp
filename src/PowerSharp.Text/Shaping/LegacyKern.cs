// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// Kerning from the legacy <c>kern</c> table (chapter 12 section 6.10.1, step 6; FR-LYT-146): when the GPOS of the face has no
/// <c>kern</c> feature for the item's script and language, the pairs of the <c>kern</c> table adjust the advances.
/// </summary>
/// <remarks>
/// <para>
/// The table applies to horizontal items only (it holds horizontal, in-stream subtables; <see cref="KernTable"/>), when the run's kerning
/// threshold lets <c>kern</c> apply at the item's em size (FR-LYT-145, <see cref="FeatureSettings.IsKerningEnabled"/>) and when the
/// language system that the feature plan chose in GPOS has no <c>kern</c> feature (none at all when the face has no GPOS or GPOS has
/// neither the script nor <c>DFLT</c>).
/// </para>
/// <para>
/// The pairs are glyphs next to each other in visual order, as the table lists them (left glyph, right glyph): each glyph with the next
/// glyph that is neither a mark (by its glyph class) nor a default-ignorable character, those being passed over. In a right-to-left item
/// the left glyph of a pair is the later one in logical order. The value of the pair, accumulated over the subtables by
/// <see cref="KernTable.GetKerning"/>, is added to the advance of the left glyph, so that the space between the two glyphs changes; a
/// positive value moves them apart. It runs before attachments are resolved (<see cref="GposApplier.Finish"/>), so marks attached to a
/// glyph follow it. A pair with a value is unsafe to break (<see cref="SafeToBreak"/>).
/// </para>
/// </remarks>
internal static class LegacyKern
{
    /// <summary>Tells whether the legacy <c>kern</c> table applies to an item.</summary>
    /// <param name="face">The face.</param>
    /// <param name="plan">The feature plan of the item.</param>
    /// <param name="request">The request of the item.</param>
    /// <returns><see langword="true"/> when the face has a <c>kern</c> table with subtables, the item is horizontal, kerning is on at its em size and GPOS has no <c>kern</c> feature for it.</returns>
    public static bool Applies(FontFace face, FeaturePlan plan, in ShapingRequest request)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(plan);
        return !request.Vertical
            && request.Features.IsKerningEnabled(request.EmSize)
            && face.Kern is { Subtables.Count: > 0 }
            && !HasGposKern(face.Gpos, plan.Gpos);
    }

    /// <summary>Tells whether the language system chosen in GPOS has a <c>kern</c> feature, as a feature or as its required feature.</summary>
    /// <param name="gpos">The GPOS table, or <see langword="null"/>.</param>
    /// <param name="selection">The language system the plan chose in it.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public static bool HasGposKern(GposTable? gpos, LanguageSystemSelection selection)
    {
        if (gpos is null || !selection.Found || gpos.Scripts.Find(selection.ScriptTag) is not { } script)
        {
            return false;
        }

        LangSysTable? langSys = selection.LanguageTag == LanguageSystemTags.DefaultLanguageTag ? script.DefaultLanguage : script.FindLanguage(selection.LanguageTag);
        if (langSys is null)
        {
            return false;
        }

        FeatureList features = gpos.Features;
        if (langSys.RequiredFeatureIndex >= 0 && features.GetTag(langSys.RequiredFeatureIndex) == FeatureTags.Kern)
        {
            return true;
        }

        foreach (ushort index in langSys.FeatureIndices)
        {
            if (features.GetTag(index) == FeatureTags.Kern)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Applies the pairs of a <c>kern</c> table to the advances of a positioned buffer.</summary>
    /// <param name="buffer">The buffer, with its default advances and GPOS positions, before attachments are resolved.</param>
    /// <param name="kern">The table.</param>
    /// <returns>The number of pairs that changed an advance.</returns>
    public static int Apply(ShapingBuffer buffer, KernTable kern)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(kern);
        Span<GlyphInfo> info = buffer.Info;
        Span<GlyphPosition> positions = buffer.Positions;
        bool reverse = buffer.Direction == TextDirection.RightToLeft;
        int applied = 0;
        int first = Next(info, -1);
        while (first >= 0)
        {
            int second = Next(info, first);
            if (second < 0)
            {
                break;
            }

            int left = reverse ? second : first;
            int right = reverse ? first : second;
            int value = kern.GetKerning(info[left].GlyphId, info[right].GlyphId);
            if (value != 0)
            {
                GlyphPosition position = positions[left];
                positions[left] = position with { XAdvance = (int)Math.Clamp((long)position.XAdvance + value, int.MinValue, int.MaxValue) };
                SafeToBreak.Mark(buffer, first, second + 1, true);
                applied++;
            }

            first = second;
        }

        return applied;
    }

    /// <summary>Finds the next glyph after <paramref name="from"/> that is neither a mark nor a default-ignorable character; -1 when there is none.</summary>
    private static int Next(ReadOnlySpan<GlyphInfo> info, int from)
    {
        for (int k = from + 1; k < info.Length; k++)
        {
            if (info[k].Class != GlyphClass.Mark && (info[k].Properties & GlyphProperties.DefaultIgnorable) == 0)
            {
                return k;
            }
        }

        return -1;
    }
}
