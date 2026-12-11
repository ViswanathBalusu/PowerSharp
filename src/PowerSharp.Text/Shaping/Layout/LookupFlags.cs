// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>Whether a sequence being matched may pass over a glyph (<see cref="ContextMatcher"/>).</summary>
internal enum SkipDecision
{
    /// <summary>The glyph takes part in the match: it must match the next element of the sequence.</summary>
    No,

    /// <summary>The glyph is passed over unless it matches the next element of the sequence itself (a default-ignorable character).</summary>
    Maybe,

    /// <summary>The lookup flags ignore the glyph: it is passed over.</summary>
    Yes,
}

/// <summary>
/// The lookup flags and mark filtering set of one lookup, applied to the glyphs of a buffer (OpenType 1.9.1, "Lookup table"; chapter 12
/// FR-LYT-142): which glyphs the lookup ignores, so that it neither applies to them nor matches them in a sequence.
/// </summary>
/// <remarks>
/// <para>
/// The test reads the class the substitution stage keeps for every glyph (<see cref="GlyphInfo.Class"/>): <c>IgnoreBaseGlyphs</c> skips
/// base glyphs (class 1), <c>IgnoreLigatures</c> ligature glyphs (class 2) and <c>IgnoreMarks</c> marks (class 3). A mark that
/// <c>IgnoreMarks</c> does not skip is skipped when the lookup has a mark filtering set (<c>UseMarkFilteringSet</c>) and the <c>GDEF</c>
/// mark glyph set of that index does not cover it, or else when the high byte of the flags names a mark attachment class and the
/// <c>GDEF</c> mark attachment class of the glyph differs. A mark filtering set the face does not have covers no glyph, so every mark is
/// skipped. Glyphs of class 0 (not in the <c>GDEF</c> glyph class definition) and class 4 (component) are never skipped.
/// </para>
/// <para><c>RightToLeft</c> concerns cursive attachment only (GPOS type 3) and has no effect here.</para>
/// </remarks>
internal readonly struct LookupFlagFilter
{
    private readonly GdefTable? _gdef;

    /// <summary>Initializes a filter.</summary>
    /// <param name="flags">The lookup flags.</param>
    /// <param name="markFilteringSet">The mark filtering set, or -1 when <see cref="LayoutLookupFlags.UseMarkFilteringSet"/> is not set.</param>
    /// <param name="gdef">The <c>GDEF</c> table of the face, or <see langword="null"/>.</param>
    public LookupFlagFilter(LayoutLookupFlags flags, int markFilteringSet, GdefTable? gdef)
    {
        Flags = flags;
        MarkFilteringSet = markFilteringSet;
        _gdef = gdef;
    }

    /// <summary>Gets the lookup flags.</summary>
    public LayoutLookupFlags Flags { get; }

    /// <summary>Gets the mark filtering set, or -1.</summary>
    public int MarkFilteringSet { get; }

    /// <summary>Gets the mark attachment class the lookup keeps (the high byte of the flags); 0 for every class.</summary>
    public int MarkAttachmentClass => (int)(Flags & LayoutLookupFlags.MarkAttachmentClassMask) >> 8;

    /// <summary>Makes the filter of a lookup.</summary>
    /// <param name="lookup">The lookup.</param>
    /// <param name="gdef">The <c>GDEF</c> table of the face, or <see langword="null"/>.</param>
    /// <returns>The filter.</returns>
    public static LookupFlagFilter For(LayoutLookup lookup, GdefTable? gdef)
    {
        return new LookupFlagFilter(lookup.Flags, lookup.MarkFilteringSet, gdef);
    }

    /// <summary>Tells whether the lookup ignores a glyph.</summary>
    /// <param name="info">The glyph.</param>
    /// <returns><see langword="true"/> when the lookup neither applies to the glyph nor matches it.</returns>
    public bool Ignores(in GlyphInfo info)
    {
        return info.Class switch
        {
            GlyphClass.Base => (Flags & LayoutLookupFlags.IgnoreBaseGlyphs) != 0,
            GlyphClass.Ligature => (Flags & LayoutLookupFlags.IgnoreLigatures) != 0,
            GlyphClass.Mark => IgnoresMark(info.GlyphId),
            _ => false,
        };
    }

    private bool IgnoresMark(ushort glyph)
    {
        if ((Flags & LayoutLookupFlags.IgnoreMarks) != 0)
        {
            return true;
        }

        if ((Flags & LayoutLookupFlags.UseMarkFilteringSet) != 0)
        {
            return _gdef is null || !_gdef.IsInMarkGlyphSet(MarkFilteringSet, glyph);
        }

        int attachmentClass = MarkAttachmentClass;
        return attachmentClass != 0 && (_gdef?.GetMarkAttachmentClass(glyph) ?? 0) != attachmentClass;
    }
}
