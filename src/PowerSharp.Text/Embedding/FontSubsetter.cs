// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Embedding;

/// <summary>What the subsetter does with the <c>name</c> table (chapter 12 section 6.18.3, step 3).</summary>
public enum SubsetNameTable
{
    /// <summary>The <c>name</c> table is copied as it is.</summary>
    Keep = 0,

    /// <summary>
    /// Only the records that name the font are kept: name IDs 0 to 6 (copyright, family, subfamily, unique ID, full name, version,
    /// PostScript name) and 16 and 17 (typographic family and subfamily), in every platform and language that has a language ID.
    /// </summary>
    Minimal = 1,
}

/// <summary>
/// What a font subset holds (chapter 12 section 3.6, FR-LYT-358, FR-LYT-359): the characters and glyphs to keep and which tables to
/// keep or drop.
/// </summary>
/// <param name="CodePoints">The Unicode code points whose glyphs are kept, through the <c>cmap</c> of the face. Variation selectors among them keep the glyphs of the variation sequences they form with the other code points (<c>cmap</c> format 14).</param>
/// <param name="ExtraGlyphs">Glyph IDs to keep besides those of the code points, or <see langword="null"/>; IDs beyond the glyph count are ignored.</param>
/// <param name="LayoutClosure">Whether the glyphs that <c>GSUB</c> can make from the kept glyphs are kept too (chapter 12 section 6.18.4), so that shaping the used text with the subset gives the same glyphs. The default is <see langword="true"/>.</param>
/// <param name="RetainGlyphIds">Whether the kept glyphs keep their glyph IDs, the others becoming empty glyphs (for the CID mapping of PDF); otherwise the kept glyphs are renumbered in ascending order of their original IDs. The default is <see langword="false"/>.</param>
/// <param name="KeepHinting">Whether the TrueType instructions are kept: the glyph programs and the <c>cvt </c>, <c>fpgm</c>, <c>prep</c>, <c>VDMX</c>, <c>hdmx</c> and <c>LTSH</c> tables. The default is <see langword="false"/>, which drops them.</param>
/// <param name="KeepLayoutTables">Whether <c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c> and <c>kern</c> are kept, subset to the kept glyphs. The default is <see langword="true"/>.</param>
/// <param name="Names">What is kept of the <c>name</c> table. The default is <see cref="SubsetNameTable.Keep"/>.</param>
public sealed record SubsetRequest(
    IReadOnlySet<int> CodePoints,
    IReadOnlySet<ushort>? ExtraGlyphs = null,
    bool LayoutClosure = true,
    bool RetainGlyphIds = false,
    bool KeepHinting = false,
    bool KeepLayoutTables = true,
    SubsetNameTable Names = SubsetNameTable.Keep)
{
    /// <summary>
    /// Gets a value indicating whether the glyph names of <c>post</c> are kept (format 2), as a PDF font that is used through glyph names
    /// needs them. The default is <see langword="false"/>: <c>post</c> is written in format 3, without glyph names. A face without glyph
    /// names gets format 3 either way.
    /// </summary>
    public bool KeepGlyphNames { get; init; }

    /// <summary>
    /// Gets a value indicating whether the charstrings of a face with CFF outlines are written without subroutines, each call replaced
    /// by the subroutine it runs. The default is <see langword="false"/>: the subroutines keep their numbers and the ones no kept glyph
    /// reaches are emptied. A subset whose charstrings would grow too long keeps its subroutines either way. Faces with TrueType outlines
    /// ignore it.
    /// </summary>
    public bool Desubroutinize { get; init; }

    /// <summary>
    /// Gets a value indicating whether the <c>CFF </c> table of a face with CFF outlines is written as a CID-keyed font whose <c>ROS</c> is
    /// Adobe-Identity-0 and whose charset gives every glyph of the subset the CID equal to its glyph ID, as the <c>CIDFontType0C</c>
    /// program of a PDF <c>CIDFontType0</c> font needs (ISO 32000-2 section 9.7.4.2; Adobe Technical Note #5176, section 19). A
    /// name-keyed font is converted: its Private DICT and its <c>FontMatrix</c> move to the one Font DICT of the FDArray, FDSelect
    /// selects that Font DICT for every glyph, the encoding is left out, and every accented character (<c>seac</c>), which a CID-keyed
    /// font cannot have, becomes a charstring that draws the outline of its base and accent without hints. A CID-keyed font keeps its
    /// Font DICTs and gets the new <c>ROS</c>, charset and <c>CIDCount</c>. Every other charstring and subroutine is kept byte for byte,
    /// so the outlines do not change. The default is <see langword="false"/>. Faces with TrueType outlines ignore it.
    /// </summary>
    public bool IdentityCidKeyed { get; init; }
}

/// <summary>
/// Makes subsets of fonts (chapter 12 sections 3.6 and 6.18.3, FR-LYT-358 to FR-LYT-363): a standalone font that holds only the glyphs
/// a document uses, for embedding in PPTX, PDF, XPS, SVG and HTML.
/// </summary>
/// <remarks>
/// <para>
/// The subset keeps <c>.notdef</c>, the glyphs that the <c>cmap</c> of the face maps the requested code points (and variation
/// sequences) to, the extra glyph IDs, with <see cref="SubsetRequest.LayoutClosure"/> every glyph that a <c>GSUB</c> lookup of any
/// feature can make from those (section 6.18.4), and the components of every kept composite glyph. It rebuilds <c>head</c>,
/// <c>hhea</c>, <c>hmtx</c> (with the fewest long metrics), <c>maxp</c>, <c>cmap</c> (format 4 for the BMP, format 12 when a code point
/// lies beyond it, format 14 for kept variation sequences, and a platform 3 encoding 0 subtable for a symbol font), <c>glyf</c>,
/// <c>loca</c>, <c>post</c>, <c>name</c>, <c>OS/2</c> (first and last character index), <c>vhea</c> and <c>vmtx</c>, and with
/// <see cref="SubsetRequest.KeepLayoutTables"/> subsets <c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c> and <c>kern</c> to the kept glyphs.
/// <c>gasp</c> is kept as it is. Every other table is dropped: <c>DSIG</c>, whose signature would not verify; the colour, bitmap,
/// <c>BASE</c>, <c>JSTF</c>, <c>MATH</c> and AAT tables, which refer to glyphs and are not subset; and the variation tables
/// (<c>fvar</c>, <c>gvar</c>, <c>avar</c>, <c>cvar</c>, <c>HVAR</c>, <c>VVAR</c>, <c>MVAR</c>, <c>STAT</c>, the feature variations of
/// <c>GSUB</c> and <c>GPOS</c> and the item variation store of <c>GDEF</c>), so that a subset of a variable font is its default instance.
/// A layout table that does not fit its 16-bit offsets even with extension lookups, and the <c>kern</c> table of a subset of more than
/// 4096 glyphs whose IDs are renumbered, are left out with PS1202; with retained glyph IDs such a <c>kern</c> table is kept whole.
/// </para>
/// <para>
/// A face with CFF outlines gets a <c>CFF </c> table in place of <c>glyf</c> and <c>loca</c> (FR-LYT-360): it also keeps the base and
/// accent glyphs of every kept accented character (<c>seac</c>), the subroutines its kept glyphs reach (or none, with
/// <see cref="SubsetRequest.Desubroutinize"/>), and for a CID-keyed font the CIDs of its glyphs and the Font DICTs they use; <c>VORG</c>
/// is subset to the kept glyphs and <c>maxp</c> stays version 0.5.
/// </para>
/// <para>
/// The output is deterministic (FR-LYT-361): the tables are written in tag order at 4-byte boundaries with fresh checksums and
/// <c>checkSumAdjustment</c>, nothing depends on the clock or the culture, and the same face and request give the same bytes. A face of a
/// collection gives a standalone font (FR-LYT-363). The result is read back before it is returned. The <c>fsType</c> embedding
/// permissions are not checked here; <see cref="EmbeddingPolicy.Embed"/> applies the policy of section 6.18.5 before it subsets.
/// </para>
/// </remarks>
public static class FontSubsetter
{
    /// <summary>Makes a subset of a face.</summary>
    /// <param name="face">The face; it must have TrueType or CFF outlines.</param>
    /// <param name="request">What to keep.</param>
    /// <returns>The subset.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/>, <paramref name="request"/> or its <see cref="SubsetRequest.CodePoints"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The face has CFF2 or bitmap-only outlines, which this subsetter does not handle.</exception>
    /// <exception cref="InvalidOperationException">The face has CFF outlines whose <c>CFF </c> table is unusable (PS1201 was reported when the face was read).</exception>
    public static FontSubset Subset(FontFace face, SubsetRequest request)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.CodePoints, nameof(request));
        return face.OutlineFormat switch
        {
            FontOutlineFormat.TrueType => TrueTypeSubsetWriter.Write(face, request),
            FontOutlineFormat.Cff => CffSubsetWriter.Write(face, request),
            FontOutlineFormat.Cff2 => throw new NotSupportedException("Faces with CFF2 outlines cannot be subset yet."),
            _ => throw new NotSupportedException("Faces with bitmap-only outlines cannot be subset."),
        };
    }
}

/// <summary>A font subset made by <see cref="FontSubsetter.Subset"/>: the standalone font, the subset face read from it and the glyph mapping.</summary>
public sealed class FontSubset
{
    private readonly int[] _subsetIdByOriginal;
    private readonly int[] _originalIdBySubset;
    private readonly ushort[] _keptGlyphs;

    internal FontSubset(ReadOnlyMemory<byte> fontProgram, FontFace face, ushort[] keptGlyphs, int[] subsetIdByOriginal, int[] originalIdBySubset, bool retainsGlyphIds, IReadOnlyDictionary<int, ushort> characterMap)
    {
        FontProgram = fontProgram;
        Face = face;
        _keptGlyphs = keptGlyphs;
        _subsetIdByOriginal = subsetIdByOriginal;
        _originalIdBySubset = originalIdBySubset;
        RetainsGlyphIds = retainsGlyphIds;
        CharacterMap = characterMap;
    }

    /// <summary>
    /// Gets the bytes of the subset: a standalone sfnt font with the outlines of the face (TrueType, or CFF in an <c>OTTO</c> font; a bare
    /// CFF face also gives an <c>OTTO</c> font). They must not be changed.
    /// </summary>
    public ReadOnlyMemory<byte> FontProgram { get; }

    /// <summary>Gets the subset read back as a face.</summary>
    public FontFace Face { get; }

    /// <summary>Gets the number of glyphs of the subset: the kept glyphs, or with retained glyph IDs the highest kept ID plus one.</summary>
    public int GlyphCount => _originalIdBySubset.Length;

    /// <summary>Gets a value indicating whether the kept glyphs have their original IDs (<see cref="SubsetRequest.RetainGlyphIds"/>).</summary>
    public bool RetainsGlyphIds { get; }

    /// <summary>Gets the original IDs of the kept glyphs, in ascending order; <c>.notdef</c> (0) is always the first.</summary>
    public IReadOnlyList<ushort> KeptGlyphs => _keptGlyphs;

    /// <summary>Gets the requested code points that the face maps, with the subset glyph ID of each, in ascending order of code point.</summary>
    public IReadOnlyDictionary<int, ushort> CharacterMap { get; }

    /// <summary>Finds the glyph ID that a glyph of the original face has in the subset.</summary>
    /// <param name="originalGlyphId">The glyph ID in the original face.</param>
    /// <param name="subsetGlyphId">The glyph ID in the subset; 0 when the glyph was not kept.</param>
    /// <returns><see langword="true"/> when the glyph was kept.</returns>
    public bool TryGetSubsetGlyphId(ushort originalGlyphId, out ushort subsetGlyphId)
    {
        int found = originalGlyphId < _subsetIdByOriginal.Length ? _subsetIdByOriginal[originalGlyphId] : -1;
        subsetGlyphId = found < 0 ? (ushort)0 : (ushort)found;
        return found >= 0;
    }

    /// <summary>Finds the original glyph ID of a glyph of the subset.</summary>
    /// <param name="subsetGlyphId">The glyph ID in the subset.</param>
    /// <param name="originalGlyphId">The glyph ID in the original face; 0 for an empty glyph that only holds a place.</param>
    /// <returns><see langword="true"/> when the subset glyph is a kept glyph; <see langword="false"/> for a placeholder of <see cref="RetainsGlyphIds"/> and for an ID beyond <see cref="GlyphCount"/>.</returns>
    public bool TryGetOriginalGlyphId(ushort subsetGlyphId, out ushort originalGlyphId)
    {
        int found = subsetGlyphId < _originalIdBySubset.Length ? _originalIdBySubset[subsetGlyphId] : -1;
        originalGlyphId = found < 0 ? (ushort)0 : (ushort)found;
        return found >= 0;
    }
}
