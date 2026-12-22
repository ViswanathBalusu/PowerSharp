// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Fonts;

/// <summary>The glyph substitutions that the layout of mathematics asks for (chapter 19 section 6.6; OpenType features <c>ssty</c> and <c>flac</c>).</summary>
public sealed partial class FontFace
{
    private static readonly uint s_scriptStyleFeature = SfntTag.Make("ssty");
    private static readonly uint s_flattenedAccentFeature = SfntTag.Make("flac");

    private LookupSubtable[]? _scriptStyleSubtables;
    private LookupSubtable[]? _flattenedAccentSubtables;

    /// <summary>Gets the form of a glyph for subscripts and superscripts in a formula (the OpenType feature <c>ssty</c>).</summary>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="scriptLevel">1 for a script, 2 or more for a script of a script. A glyph with one form has it at both levels.</param>
    /// <param name="variant">The form, or <paramref name="glyphId"/> when the face has none.</param>
    /// <returns><see langword="true"/> when the face has a form for the level.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scriptLevel"/> is below 1.</exception>
    public bool TryGetMathScriptGlyph(ushort glyphId, int scriptLevel, out ushort variant)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(scriptLevel, 1);
        return TryGetAlternate(GetSubtables(ref _scriptStyleSubtables, s_scriptStyleFeature), glyphId, scriptLevel - 1, out variant);
    }

    /// <summary>Gets the flat form of an accent for a tall letter in a formula (the OpenType feature <c>flac</c>).</summary>
    /// <param name="glyphId">The glyph of the accent.</param>
    /// <param name="variant">The flat form, or <paramref name="glyphId"/> when the face has none.</param>
    /// <returns><see langword="true"/> when the face has a flat form.</returns>
    public bool TryGetFlattenedAccentGlyph(ushort glyphId, out ushort variant)
    {
        return TryGetAlternate(GetSubtables(ref _flattenedAccentSubtables, s_flattenedAccentFeature), glyphId, 0, out variant);
    }

    private bool TryGetAlternate(LookupSubtable[] subtables, ushort glyphId, int index, out ushort variant)
    {
        foreach (LookupSubtable subtable in subtables)
        {
            switch (subtable)
            {
                case SingleSubstitutionSubtable single when single.TrySubstitute(glyphId, out variant):
                    return variant < GlyphCount;
                case SequenceSubstitutionSubtable alternates when alternates.TryGetGlyphs(glyphId, out UInt16Array glyphs) && glyphs.Count > 0:
                    variant = glyphs[Math.Min(index, glyphs.Count - 1)];
                    return variant < GlyphCount;
            }
        }

        variant = glyphId;
        return false;
    }

    // The substitutions of the first feature with the tag. Math fonts register these features for every script alike.
    private LookupSubtable[] GetSubtables(ref LookupSubtable[]? cache, uint tag)
    {
        if (Volatile.Read(ref cache) is { } known)
        {
            return known;
        }

        var found = new List<LookupSubtable>();
        if (Gsub is { } gsub)
        {
            FeatureList features = gsub.Features;
            for (int i = 0; i < features.Count && found.Count == 0; i++)
            {
                if (features.GetTag(i) != tag || features.GetFeature(i) is not { } feature)
                {
                    continue;
                }

                foreach (ushort lookupIndex in feature.LookupIndices)
                {
                    LayoutLookup? lookup = gsub.GetLookup(lookupIndex);
                    for (int k = 0; k < (lookup?.SubtableCount ?? 0); k++)
                    {
                        if (lookup!.GetSubtable(k) is SingleSubstitutionSubtable or SequenceSubstitutionSubtable { LookupType: (int)GsubLookupType.Alternate })
                        {
                            found.Add(lookup.GetSubtable(k)!);
                        }
                    }
                }
            }
        }

        LookupSubtable[] subtables = [.. found];
        Volatile.Write(ref cache, subtables);
        return subtables;
    }
}
