// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.Text.Caching;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Text.Fonts;

/// <summary>The kind of glyph outlines of a <see cref="FontFace"/> (chapter 12 section 3.3).</summary>
public enum FontOutlineFormat
{
    /// <summary>Quadratic TrueType outlines in <c>glyf</c> and <c>loca</c>.</summary>
    TrueType = 0,

    /// <summary>Cubic Type 2 charstrings in a <c>CFF </c> table.</summary>
    Cff = 1,

    /// <summary>Cubic charstrings in a <c>CFF2</c> table, which vary through <c>blend</c> at the instances of a variable face (FR-LYT-015).</summary>
    Cff2 = 2,

    /// <summary>No outlines, only bitmaps (<c>EBDT</c>, <c>CBDT</c>, <c>sbix</c> or <c>bdat</c>); such a face is used only when no outline face matches (FR-LYT-026).</summary>
    BitmapOnly = 3,
}

/// <summary>The embedding permissions of a face: the bits of <c>OS/2</c> <c>fsType</c> (chapter 12 sections 3.3 and 6.18.5).</summary>
[Flags]
public enum FontEmbeddingPermissions
{
    /// <summary>No restriction: the font may be embedded and installed (no bit set).</summary>
    Installable = 0,

    /// <summary>Bit 1: restricted license embedding; the font must not be embedded without the owner's permission.</summary>
    Restricted = 0x0002,

    /// <summary>Bit 2: preview and print embedding; the document must be opened read-only.</summary>
    PreviewAndPrint = 0x0004,

    /// <summary>Bit 3: editable embedding.</summary>
    Editable = 0x0008,

    /// <summary>Bit 8: the font must not be subset before embedding.</summary>
    NoSubsetting = 0x0100,

    /// <summary>Bit 9: only the bitmaps of the font may be embedded.</summary>
    BitmapOnly = 0x0200,
}

/// <summary>The colour glyph tables of a face (chapter 12 sections 3.3 and 4.13).</summary>
[Flags]
public enum ColorGlyphFormats
{
    /// <summary>The face has no colour glyphs.</summary>
    None = 0,

    /// <summary>A <c>COLR</c> table with version 0 layers.</summary>
    ColrV0 = 1,

    /// <summary>A <c>COLR</c> table of version 1, with paint graphs.</summary>
    ColrV1 = 2,

    /// <summary>An <c>SVG </c> table.</summary>
    Svg = 4,

    /// <summary>An <c>sbix</c> table of bitmap glyphs.</summary>
    Sbix = 8,

    /// <summary>A <c>CBDT</c> table of colour bitmap glyphs.</summary>
    Cbdt = 16,
}

/// <summary>
/// One face of a font file or collection (chapter 12 sections 3.1 and 3.3, FR-LYT-022): its names, style, metrics, character mapping,
/// glyph outlines and raw tables, read from an OpenType (sfnt) font with TrueType or CFF outlines.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Load(ReadOnlyMemory{byte}, FontLoadOptions?)"/> opens every face of a single font or a TrueType or OpenType collection.
/// Opening reads the table directory and the small tables (<c>head</c>, <c>maxp</c>, <c>hhea</c>, <c>OS/2</c>, <c>post</c>,
/// <c>name</c>, <c>cmap</c>); the outline tables, <c>hmtx</c> and the vertical tables are read on first use (FR-LYT-003). Loading is
/// tolerant (FR-LYT-024): faults are repaired and reported with PS1202, among them table checksums that do not match (checked when a
/// table is first read), unordered <c>loca</c> entries, a short <c>hmtx</c>, malformed <c>cmap</c> format 4 segments and undecodable
/// name records. A face whose <c>head</c>, <c>maxp</c> or <c>cmap</c> is missing or broken, or that has neither outlines nor bitmaps,
/// is skipped with PS1201 (chapter 12 section 6.1.1). Type 1, BDF, PCF and Mac resource-fork fonts are skipped with PS1201
/// (FR-LYT-028); WOFF 1.0 data is inflated to the sfnt font it holds (FR-LYT-350); WOFF that is damaged or exceeds <c>Font.MaxDecompressedSize</c> is skipped with PS1201. WOFF 2.0 data is decoded to the sfnt font or
/// collection it holds (FR-LYT-352); WOFF 2.0 that is damaged or exceeds <c>Font.MaxDecompressedSize</c> is skipped with PS1201. Embedded OpenType (EOT) is
/// decoded to the sfnt it holds (FR-LYT-354); EOT that is damaged or of an unknown version, or that is compressed with an unsupported version of MicroType Express (FR-LYT-355), is skipped with PS1201.
/// </para>
/// <para>
/// The hinting and device tables (<c>gasp</c>, <c>hdmx</c>, <c>VDMX</c>, <c>cvt </c>, <c>fpgm</c>, <c>prep</c>, <c>DSIG</c>,
/// <c>LTSH</c> and <c>PCLT</c>) are never read, so they cannot influence layout (FR-LYT-027); <see cref="GetTable"/> still returns their
/// bytes. A face without outlines but with bitmap tables has <see cref="FontOutlineFormat.BitmapOnly"/> and empty outlines (FR-LYT-026).
/// </para>
/// <para>
/// The face is immutable and thread-safe (FR-LYT-022): the tables it reads on first use are read once and shared. It keeps the reporter
/// of its load, so faults found later (a broken glyph, a table checksum) go to the same sink. A face also implements
/// <see cref="IFontFaceRef"/> for glyph runs of the display list, with lengths in em units.
/// </para>
/// </remarks>
public sealed partial class FontFace : IFontFaceRef
{
    private const uint MathTag = 0x4D415448;
    private const uint ColrTag = 0x434F4C52;
    private const uint SvgTag = 0x53564720;
    private const uint SbixTag = 0x73626978;
    private const uint CbdtTag = 0x43424454;
    private const uint EbdtTag = 0x45424454;
    private const uint BdatTag = 0x62646174;
    private const uint VheaTag = 0x76686561;
    private const uint VorgTag = 0x564F5247;

    private readonly SfntDirectory _directory;
    private readonly DiagnosticsReporter _reporter;
    private readonly FontMetricOverrides? _overrides;
    private readonly bool _inCollection;
    private readonly HeadTable _head;
    private readonly MaxpTable _maxp;
    private readonly HheaTable? _hhea;
    private readonly Os2Table _os2;
    private readonly PostTable? _post;
    private readonly CmapTable _cmap;
    private readonly FontName[] _names;
    private readonly Lazy<HmtxTable?> _hmtx;
    private readonly Lazy<GlyfTable?> _glyf;
    private readonly Lazy<CffTable?> _cff;
    private readonly Lazy<Cff2Table?> _cff2;
    private readonly Lazy<VerticalMetrics> _vertical;
    private readonly Lazy<FontMetrics> _metrics;
    private readonly Lazy<FontFaceId> _id;
    private readonly Lazy<ReadOnlyMemory<byte>> _fontProgram;
    private readonly Lazy<FontFaceIdentity> _identity;
    private readonly Lazy<FontProgram> _program;

    private FontFace(SfntDirectory directory, bool inCollection, DiagnosticsReporter reporter, FontMetricOverrides? overrides = null)
    {
        _directory = directory;
        _reporter = reporter;
        _inCollection = inCollection;
        _overrides = overrides is { IsEmpty: false } ? overrides : null;

        _head = RequireTable(HeadTable.Load(Checked(SfntTag.Head), reporter), "The face has no head table.");
        _maxp = RequireTable(MaxpTable.Load(Checked(SfntTag.Maxp), reporter), "The face has no maxp table.");
        _hhea = HheaTable.Load(Checked(SfntTag.Hhea), reporter);
        _os2 = Os2Table.Load(Checked(SfntTag.Os2), reporter, _head, _hhea);
        _post = PostTable.Load(Checked(SfntTag.Post), reporter);
        var name = NameTable.Load(Checked(SfntTag.Name), reporter);
        _cmap = RequireTable(CmapTable.Load(Checked(SfntTag.Cmap), reporter, _maxp.GlyphCount), "The face has no cmap table.");

        UnitsPerEm = _head.UnitsPerEm;
        GlyphCount = _maxp.GlyphCount;
        OutlineFormat = ClassifyOutlines(directory, reporter);
        ColorFormats = FindColorFormats(directory);
        HasMathTable = directory.Contains(MathTag);
        IsSymbolFont = _cmap.HasSymbolSubtable;
        IsBold = _os2.IsBold || _head.IsBold;
        IsItalic = _os2.IsItalic || _head.IsItalic;
        Weight = _os2.WeightClass;
        Stretch = Enum.IsDefined((FontFaceStretch)_os2.WidthClass) ? (FontFaceStretch)_os2.WidthClass : FontFaceStretch.Normal;
        Slope = _os2.IsOblique ? FontFaceStyle.Oblique : IsItalic ? FontFaceStyle.Italic : FontFaceStyle.Normal;
        EmbeddingPermissions = (FontEmbeddingPermissions)(_os2.FsType & 0x030E);

        _names = DecodeNames(name);
        TypographicFamilyName = NonEmpty(name?.TypographicFamilyName);
        FamilyName = _overrides?.FamilyName ?? NonEmpty(name?.FamilyName) ?? TypographicFamilyName ?? NonEmpty(name?.PostScriptName) ?? NonEmpty(name?.FullName) ?? MissingFamilyName();
        SubfamilyName = NonEmpty(name?.SubfamilyName) ?? NonEmpty(name?.TypographicSubfamilyName) ?? StyleName(IsBold, IsItalic);
        FullName = (_overrides?.FamilyName is null ? NonEmpty(name?.FullName) : null) ?? (SubfamilyName == "Regular" ? FamilyName : FamilyName + " " + SubfamilyName);
        PostScriptName = NonEmpty(name?.PostScriptName);

        const LazyThreadSafetyMode Mode = LazyThreadSafetyMode.ExecutionAndPublication;
        _hmtx = new Lazy<HmtxTable?>(() => HmtxTable.Load(Checked(SfntTag.Hmtx), _reporter, _hhea, GlyphCount), Mode);
        _glyf = new Lazy<GlyfTable?>(LoadGlyf, Mode);
        _cff = new Lazy<CffTable?>(LoadCff, Mode);
        _cff2 = new Lazy<Cff2Table?>(LoadCff2, Mode);
        _vertical = new Lazy<VerticalMetrics>(LoadVerticalMetrics, Mode);
        _metrics = new Lazy<FontMetrics>(ComputeMetrics, Mode);
        _id = new Lazy<FontFaceId>(() => new FontFaceId(_directory.Source.Name, _directory.FaceIndex, _directory.Source.ComputeSha256()), Mode);
        _fontProgram = new Lazy<ReadOnlyMemory<byte>>(BuildFontProgram, Mode);
        _identity = new Lazy<FontFaceIdentity>(() => FontFaceIdentity.Create(FamilyName, Weight, Stretch, Slope, _directory.FaceIndex, Id.ContentHash), Mode);
        _program = new Lazy<FontProgram>(CreateDisplayListProgram, Mode);
    }

    /// <summary>Gets the identity of the face: its source, its index in the font data and the SHA-256 hash of the font data (computed on first use).</summary>
    public FontFaceId Id => _id.Value;

    /// <summary>Gets the family name: name ID 1, Windows English (United States) preferred (chapter 12 section 6.1.3); when the font has none, name ID 16, 6 or 4, or <c>Unnamed</c> (PS1202).</summary>
    public string FamilyName { get; }

    /// <summary>Gets the typographic family name, name ID 16, or <see langword="null"/>.</summary>
    public string? TypographicFamilyName { get; }

    /// <summary>Gets the subfamily name: name ID 2, else 17, else a style name made from <see cref="IsBold"/> and <see cref="IsItalic"/>.</summary>
    public string SubfamilyName { get; }

    /// <summary>Gets the full name: name ID 4, else the family name with the subfamily name.</summary>
    public string FullName { get; }

    /// <summary>Gets the PostScript name, name ID 6, or <see langword="null"/>.</summary>
    public string? PostScriptName { get; }

    /// <summary>Gets every name record that could be decoded, in the order of the <c>name</c> table.</summary>
    public IReadOnlyList<FontName> Names => _names;

    /// <summary>Gets the weight, <c>OS/2</c> <c>usWeightClass</c> from 1 to 1000 (400 regular, 700 bold).</summary>
    public int Weight { get; }

    /// <summary>Gets the width, <c>OS/2</c> <c>usWidthClass</c>.</summary>
    public FontFaceStretch Stretch { get; }

    /// <summary>Gets the slant: <see cref="FontFaceStyle.Oblique"/> when <c>fsSelection</c> bit 9 is set, else <see cref="FontFaceStyle.Italic"/> when <see cref="IsItalic"/>, else <see cref="FontFaceStyle.Normal"/>.</summary>
    public FontFaceStyle Slope { get; }

    /// <summary>Gets a value indicating whether the face is bold: <c>OS/2</c> <c>fsSelection</c> bit 5 or <c>head</c> <c>macStyle</c> bit 0.</summary>
    public bool IsBold { get; }

    /// <summary>Gets a value indicating whether the face is italic: <c>OS/2</c> <c>fsSelection</c> bit 0 or <c>head</c> <c>macStyle</c> bit 1.</summary>
    public bool IsItalic { get; }

    /// <summary>Gets the kind of glyph outlines.</summary>
    public FontOutlineFormat OutlineFormat { get; }

    /// <summary>Gets the embedding permissions of <c>OS/2</c> <c>fsType</c>.</summary>
    public FontEmbeddingPermissions EmbeddingPermissions { get; }

    /// <summary>Gets a value indicating whether the face is a symbol font: its <c>cmap</c> has a platform 3 encoding 0 subtable (FR-LYT-011).</summary>
    public bool IsSymbolFont { get; }

    /// <summary>Gets the number of font units per em, 16 to 16384.</summary>
    public int UnitsPerEm { get; }

    /// <summary>Gets the number of glyphs, <c>maxp</c> <c>numGlyphs</c>; glyph IDs are 0 to <see cref="GlyphCount"/> - 1.</summary>
    public int GlyphCount { get; }

    /// <summary>Gets the line and decoration metrics in font units (computed on first use).</summary>
    public FontMetrics Metrics => _metrics.Value;

    /// <summary>Gets a value indicating whether the face has a <c>MATH</c> table.</summary>
    public bool HasMathTable { get; }

    /// <summary>Gets the colour glyph tables of the face.</summary>
    public ColorGlyphFormats ColorFormats { get; }

    /// <inheritdoc />
    FontFaceIdentity IFontFaceRef.Identity => _identity.Value;

    /// <inheritdoc />
    FontFaceMetrics IFontFaceRef.Metrics
    {
        get
        {
            FontMetrics metrics = Metrics;
            float scale = 1f / UnitsPerEm;
            return new FontFaceMetrics(
                metrics.Ascender * scale,
                metrics.Descender * scale,
                Math.Max(metrics.LineGap, 0) * scale,
                metrics.VerticalAscender * scale,
                metrics.VerticalDescender * scale,
                Math.Max(metrics.VerticalLineGap, 0) * scale);
        }
    }

    /// <inheritdoc />
    FontProgram IFontFaceRef.Program => _program.Value;

    /// <summary>
    /// Loads the faces of font data: a single sfnt font (TrueType or CFF outlines) or every face of a TrueType or OpenType collection
    /// (FR-LYT-001, FR-LYT-002), also when WOFF 2.0 wraps it (FR-LYT-352; the faces then read the decoded sfnt data, which is what
    /// <see cref="Id"/> hashes and <see cref="GetFontProgram"/> returns). Faces that cannot be used are skipped with PS1201; faults that
    /// can be repaired are reported with PS1202.
    /// </summary>
    /// <param name="data">The font data. It is used in place and must not change while the faces live.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="FontLoadOptions.Default"/>.</param>
    /// <returns>
    /// The usable faces in collection order; only the face of <see cref="FontLoadOptions.FaceIndex"/> when it is set. Empty when the data
    /// is not a supported font (Type 1, BDF, PCF, resource fork, undecodable WOFF, WOFF 2.0 or EOT, or anything else), is damaged beyond repair, or does
    /// not have the requested face; PS1201 says why.
    /// </returns>
    /// <exception cref="DiagnosticAbortedException">The sink of <see cref="FontLoadOptions.Diagnostics"/> aborted the load.</exception>
    public static IReadOnlyList<FontFace> Load(ReadOnlyMemory<byte> data, FontLoadOptions? options = null)
    {
        options ??= FontLoadOptions.Default;
        var reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
        TableSource source;
        try
        {
            source = TableSource.FromMemory(data, reporter, options.SourceName);
        }
        catch (CorruptDocumentException)
        {
            return [];
        }

        return Load(source, options.FaceIndex, reporter, options);
    }

    /// <summary>Maps a code point to a glyph through the <c>cmap</c> subtable chosen by chapter 12 section 6.1.2, with the symbol-font rule of FR-LYT-011.</summary>
    /// <param name="codePoint">The Unicode code point.</param>
    /// <param name="glyphId">The glyph ID; 0 (<c>.notdef</c>) when the code point is not mapped.</param>
    /// <returns><see langword="true"/> when a glyph other than <c>.notdef</c> is mapped.</returns>
    public bool TryGetGlyph(int codePoint, out ushort glyphId)
    {
        return _cmap.TryGetGlyph(codePoint, out glyphId);
    }

    /// <summary>Maps a variation sequence to a glyph through the <c>cmap</c> format 14 subtable.</summary>
    /// <param name="codePoint">The base character.</param>
    /// <param name="variationSelector">The variation selector, such as U+FE0F or U+E0100.</param>
    /// <param name="glyphId">The glyph ID; 0 when the font does not list the sequence.</param>
    /// <returns><see langword="true"/> when the font lists the sequence and a glyph results; a caller falls back to <see cref="TryGetGlyph(int, out ushort)"/> otherwise.</returns>
    public bool TryGetGlyph(int codePoint, int variationSelector, out ushort glyphId)
    {
        return _cmap.TryGetGlyph(codePoint, variationSelector, out glyphId);
    }

    /// <summary>
    /// Gets the metrics of a glyph in font units (FR-LYT-005, FR-LYT-016). The horizontal advance and side bearing come from <c>hmtx</c>,
    /// for a composite glyph from the component with <c>USE_MY_METRICS</c>; without <c>hmtx</c> from the CFF charstring width, or from the
    /// glyph bounds. The vertical values come from <c>vmtx</c> and <c>VORG</c> or the fallback of FR-LYT-016.
    /// </summary>
    /// <remarks>
    /// At an instance of a variable face other than the default (FR-LYT-332) the advance and side bearings move by the deltas of <c>HVAR</c>
    /// or <c>VVAR</c>; without them, by the phantom points of <c>gvar</c>. The bounds are those of the varied outline. The values are
    /// rounded to whole font units, halves away from zero; a metric override of the load options still wins.
    /// </remarks>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="coordinates">The variation instance; the default instance for a static face, or when omitted.</param>
    /// <param name="vertical"><see langword="true"/> for the metrics of vertical text.</param>
    /// <returns>The metrics.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphId"/> is not less than <see cref="GlyphCount"/>.</exception>
    public GlyphMetrics GetGlyphMetrics(ushort glyphId, in VariationCoordinates coordinates = default, bool vertical = false)
    {
        RequireGlyph(glyphId);
        if (!coordinates.IsDefault && GetVariationTables() is { } tables)
        {
            return GetCachedVariedMetrics(glyphId, coordinates, vertical, tables);
        }

        GlyphBox box = GetGlyphBox(glyphId);
        if (vertical)
        {
            VerticalGlyphMetrics metrics = _vertical.Value.GetMetrics(glyphId, box.HasBounds ? (int)MathF.Ceiling(box.Bounds.Bottom) : null);
            return new GlyphMetrics(metrics.AdvanceHeight, metrics.TopSideBearing, metrics.OriginY, box.Bounds, true);
        }

        int advance;
        int sideBearing;
        if (_hmtx.Value is { } hmtx)
        {
            int metricsGlyph = OutlineFormat == FontOutlineFormat.TrueType && _glyf.Value is { } glyf ? glyf.GetMetricsGlyphId(glyphId) : glyphId;
            advance = hmtx.GetAdvance(metricsGlyph);
            sideBearing = hmtx.GetSideBearing(metricsGlyph);
        }
        else
        {
            int left = box.HasBounds ? (int)MathF.Floor(box.Bounds.Left) : 0;
            advance = box.HasWidth ? (int)MathF.Round(box.Width) : box.HasBounds ? Math.Max(0, (int)MathF.Ceiling(box.Bounds.Right)) : 0;
            sideBearing = left;
        }

        if (_overrides is not null && _overrides.TryGetAdvance(glyphId, out int overridden))
        {
            advance = overridden;
        }

        return new GlyphMetrics(Math.Max(advance, 0), sideBearing, 0, box.Bounds, false);
    }

    /// <summary>Gets the outline of a glyph in font units, y up, composites flattened (FR-LYT-023), at a variation instance (FR-LYT-332).</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="coordinates">The variation instance; the default instance for a static face, or when omitted. TrueType outlines vary through <c>gvar</c>, <c>CFF2</c> outlines through <c>blend</c>.</param>
    /// <returns>The outline; <see cref="GlyphOutline.Empty"/> for a glyph without contours, a broken glyph (PS1202), and every glyph of a <see cref="FontOutlineFormat.BitmapOnly"/> face.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphId"/> is not less than <see cref="GlyphCount"/>.</exception>
    public GlyphOutline GetOutline(ushort glyphId, in VariationCoordinates coordinates = default)
    {
        RequireGlyph(glyphId);
        return OutlineCache is { } cache ? cache.GetFontUnits(this, glyphId, coordinates) : ReadOutline(glyphId, coordinates);
    }

    /// <summary>Gets or sets the outline cache of the provider that opened the face; <see langword="null"/> for a face loaded by itself.</summary>
    internal OutlineCache? OutlineCache { get; set; }

    /// <summary>Gets the metric overrides of the load options, or <see langword="null"/>.</summary>
    internal FontMetricOverrides? MetricOverrides => _overrides;

    /// <summary>Reads an outline from the font tables, past the cache. The glyph ID has been checked.</summary>
    internal GlyphOutline ReadOutline(ushort glyphId, in VariationCoordinates coordinates)
    {
        if (!coordinates.IsDefault && TryGetVariedGlyph(glyphId, coordinates, out VariedGlyph varied))
        {
            return varied.Outline;
        }

        switch (OutlineFormat)
        {
            case FontOutlineFormat.TrueType:
                return _glyf.Value?.GetOutline(glyphId) ?? GlyphOutline.Empty;
            case FontOutlineFormat.Cff:
                var sink = new OutlineSink();
                return DrawCff(glyphId, sink, out _) ? sink.ToOutline() : GlyphOutline.Empty;
            case FontOutlineFormat.Cff2:
                var cff2Sink = new OutlineSink();
                return DrawCff2(glyphId, cff2Sink, null) ? cff2Sink.ToOutline() : GlyphOutline.Empty;
            default:
                return GlyphOutline.Empty;
        }
    }

    /// <summary>Gets the raw bytes of a table of the face, as the font stores them (IR-LYT-004).</summary>
    /// <param name="tag">The tag of the table, such as <c>OpenTypeTag.Create("GSUB")</c>.</param>
    /// <returns>The bytes, without padding; empty when the face has no such table. They must not be changed.</returns>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public ReadOnlyMemory<byte> GetTable(OpenTypeTag tag)
    {
        return _directory.TryGetTable(tag.Value, out ReadOnlyMemory<byte> data) ? data : ReadOnlyMemory<byte>.Empty;
    }

    /// <summary>
    /// Gets the face as a standalone sfnt font program (FR-LYT-025): the font data itself for a single font, and for a face of a
    /// collection a new font that holds only the tables of that face (without <c>DSIG</c>), with fresh checksums. The program is built on
    /// first use and kept.
    /// </summary>
    /// <returns>The bytes of the program. They must not be changed.</returns>
    /// <exception cref="CorruptDocumentException">The tables of the face would make a font larger than <c>Font.MaxFileSize</c> (PS1201, reported first).</exception>
    public ReadOnlyMemory<byte> GetFontProgram()
    {
        return _fontProgram.Value;
    }

    /// <summary>Finds a glyph by its PostScript name: through the glyph names of <c>post</c> (version 2), else the charset of a name-keyed CFF font (FR-LYT-032).</summary>
    /// <param name="glyphName">The glyph name, such as <c>A</c> or <c>uni0410</c>.</param>
    /// <param name="glyphId">The glyph ID; 0 when not found.</param>
    /// <returns><see langword="true"/> when the face has a glyph of that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="glyphName"/> is <see langword="null"/>.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public bool TryGetGlyphByName(string glyphName, out ushort glyphId)
    {
        ArgumentNullException.ThrowIfNull(glyphName);
        if (_post is { HasGlyphNames: true } && _post.TryGetGlyphId(glyphName, out glyphId))
        {
            return true;
        }

        if (OutlineFormat == FontOutlineFormat.Cff && _cff.Value is { IsCidKeyed: false } cff && cff.TryGetGlyphByName(glyphName, out int found) && found < GlyphCount)
        {
            glyphId = (ushort)found;
            return true;
        }

        glyphId = 0;
        return false;
    }

    /// <summary>Finds a glyph by a CID: through the charset of a CID-keyed CFF font, otherwise the identity mapping of CIDs to glyph IDs (FR-LYT-032).</summary>
    /// <param name="cid">The CID.</param>
    /// <param name="glyphId">The glyph ID; 0 when not found.</param>
    /// <returns><see langword="true"/> when the face has a glyph for the CID.</returns>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public bool TryGetGlyphByCid(int cid, out ushort glyphId)
    {
        glyphId = 0;
        if (cid < 0)
        {
            return false;
        }

        if (OutlineFormat == FontOutlineFormat.Cff && _cff.Value is { IsCidKeyed: true } cff)
        {
            if (cff.TryGetGlyphByCid(cid, out int found) && found < GlyphCount)
            {
                glyphId = (ushort)found;
                return true;
            }

            return false;
        }

        if (cid < GlyphCount)
        {
            glyphId = (ushort)cid;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Finds a glyph by a one-byte character code (FR-LYT-032): through the encoding of a name-keyed CFF font, else the symbol subtable
    /// (platform 3, encoding 0) with the U+F000 rule of FR-LYT-011, else a Macintosh (platform 1, encoding 0) subtable.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="glyphId">The glyph ID; 0 when not found.</param>
    /// <returns><see langword="true"/> when a glyph other than <c>.notdef</c> is found.</returns>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public bool TryGetGlyphByCode(byte code, out ushort glyphId)
    {
        if (OutlineFormat == FontOutlineFormat.Cff && _cff.Value is { IsCidKeyed: false } cff && cff.TryGetGlyphByCode(code, out int found) && found < GlyphCount)
        {
            glyphId = (ushort)found;
            return true;
        }

        if (_cmap.TryGetSymbolGlyph(code, out glyphId) && glyphId != 0)
        {
            return true;
        }

        if (_cmap.SelectedRecord is { PlatformId: 1 } && _cmap.TryGetGlyph(MacRomanEncoding.ToChar(code), out glyphId))
        {
            return true;
        }

        glyphId = 0;
        return false;
    }

    /// <summary>Formats the face for diagnostics.</summary>
    /// <returns>Text such as <c>Noto Sans Regular (TrueType, 4000 glyphs, face 0)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{FullName} ({OutlineFormat}, {GlyphCount} glyphs, face {_directory.FaceIndex})");
    }

    /// <inheritdoc />
    GraphicsPath IFontFaceRef.GetOutline(uint glyphId)
    {
        RequireGlyph(glyphId);
        return OutlineCache is { } cache
            ? cache.GetEmUnits(this, (ushort)glyphId)
            : PathTransform.Transform(GetOutline((ushort)glyphId).Path, Matrix3x2.CreateScale(1f / UnitsPerEm));
    }

    /// <inheritdoc />
    float IFontFaceRef.GetHorizontalAdvance(uint glyphId)
    {
        RequireGlyph(glyphId);
        return GetGlyphMetrics((ushort)glyphId).Advance / (float)UnitsPerEm;
    }

    /// <inheritdoc />
    float IFontFaceRef.GetVerticalAdvance(uint glyphId)
    {
        RequireGlyph(glyphId);
        return Math.Max(GetGlyphMetrics((ushort)glyphId, vertical: true).Advance, 0) / (float)UnitsPerEm;
    }

    /// <summary>Loads the faces of a font file (the internal entry of font sources); see <see cref="Load(ReadOnlyMemory{byte}, FontLoadOptions?)"/>.</summary>
    /// <param name="source">The font file.</param>
    /// <param name="faceIndex">The only face to load, or <see langword="null"/> for all.</param>
    /// <param name="reporter">The reporter, which the faces keep for the tables they read later.</param>
    /// <returns>The usable faces.</returns>
    internal static IReadOnlyList<FontFace> Load(TableSource source, int? faceIndex, DiagnosticsReporter reporter)
    {
        return Load(source, faceIndex, reporter, null);
    }

    /// <summary>Loads the faces of a font file with the tolerance and metric overrides of <paramref name="options"/> (FR-LYT-031, FR-LYT-032).</summary>
    /// <param name="source">The font file.</param>
    /// <param name="faceIndex">The only face to load, or <see langword="null"/> for all.</param>
    /// <param name="reporter">The reporter, which the faces keep for the tables they read later.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The usable faces.</returns>
    internal static IReadOnlyList<FontFace> Load(TableSource source, int? faceIndex, DiagnosticsReporter reporter, FontLoadOptions? options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);
        int count;
        bool collection;
        try
        {
            // Embedded OpenType (EOT) is decoded to the sfnt it holds (FR-LYT-029, FR-LYT-354); the decoded font replaces the source.
            source = Embedding.EotCodec.TryOpenSource(source, reporter) ?? source;

            // WOFF 2.0 is decoded to the sfnt font or collection it holds (FR-LYT-029, FR-LYT-352); the decoded font replaces the source.
            source = Embedding.Woff2Decoder.DecodeIfWoff2(source, reporter);
            source = Embedding.WoffCodec.DecodeIfWoff(source, reporter);
            int probe = (int)Math.Min(source.Length, FontRepair.SignatureLength);
            ReadOnlySpan<byte> start = source.TryRead(0, probe, out ReadOnlyMemory<byte> head) ? head.Span : default;
            if (FontRepair.DescribeUnsupportedFormat(start) is { } reason)
            {
                FontFaults.ThrowUnsupported(reporter, source.Name, 0, reason);
            }

            count = SfntDirectory.CountFaces(source, reporter);
            collection = FontCollectionHeader.IsCollection(start);
            if (faceIndex is int requested && requested >= count)
            {
                FontFaults.ThrowUnusable(reporter, source.Name, null, string.Create(CultureInfo.InvariantCulture, $"Face {requested} was requested, but the font data has {count} faces."));
            }

            if (options?.Tolerance == FontTolerance.Embedded && !collection)
            {
                // Missing tables are defaulted and every fault is reported now (FR-LYT-031); the faces then read the repaired font.
                source = EmbeddedProgramRepair.Repair(source, reporter);
            }
        }
        catch (CorruptDocumentException)
        {
            return [];
        }
        catch (UnsupportedFormatException)
        {
            return [];
        }

        var faces = new List<FontFace>(faceIndex is null ? count : 1);
        int first = faceIndex ?? 0;
        int last = faceIndex ?? count - 1;
        for (int index = first; index <= last; index++)
        {
            try
            {
                faces.Add(new FontFace(SfntDirectory.Open(source, index, reporter), collection, reporter, options?.Metrics));
            }
            catch (CorruptDocumentException)
            {
                // PS1201 was reported; the face is skipped and the others are still loaded (chapter 12 section 3.2, invariant 4).
            }
            catch (UnsupportedFormatException)
            {
                // As above.
            }
        }

        return faces.ToArray();
    }

    private static string? NonEmpty(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static double ClampAngle(double degrees)
    {
        return double.IsFinite(degrees) ? Math.Clamp(degrees, -32767, 32767) : 0;
    }

    private static string StyleName(bool bold, bool italic)
    {
        return (bold, italic) switch
        {
            (true, true) => "Bold Italic",
            (true, false) => "Bold",
            (false, true) => "Italic",
            _ => "Regular",
        };
    }

    private static FontName[] DecodeNames(NameTable? name)
    {
        if (name is null)
        {
            return [];
        }

        IReadOnlyList<NameRecord> records = name.Records;
        var names = new FontName[records.Count];
        for (int i = 0; i < names.Length; i++)
        {
            NameRecord record = records[i];
            names[i] = new FontName(record.NameId, record.PlatformId, record.EncodingId, record.LanguageId, record.LanguageTag, record.Value);
        }

        return names;
    }

    private static FontOutlineFormat ClassifyOutlines(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        bool hasGlyf = directory.Contains(SfntTag.Glyf) && directory.Contains(SfntTag.Loca);
        bool hasCff = directory.Contains(SfntTag.Cff);
        bool hasCff2 = directory.Contains(SfntTag.Cff2);
        if (hasGlyf && (!directory.IsCffFlavor || (!hasCff && !hasCff2)))
        {
            return FontOutlineFormat.TrueType;
        }

        if (hasCff)
        {
            return FontOutlineFormat.Cff;
        }

        if (hasCff2)
        {
            return FontOutlineFormat.Cff2;
        }

        if (directory.Contains(EbdtTag) || directory.Contains(CbdtTag) || directory.Contains(SbixTag) || directory.Contains(BdatTag))
        {
            return FontOutlineFormat.BitmapOnly;
        }

        FontFaults.ThrowUnusable(reporter, directory.Source.Name, directory.DirectoryOffset, "face " + directory.FaceIndex.ToString(CultureInfo.InvariantCulture) + ": the face has neither outlines (glyf, CFF, CFF2) nor bitmaps.");
        return FontOutlineFormat.BitmapOnly;
    }

    private static ColorGlyphFormats FindColorFormats(SfntDirectory directory)
    {
        ColorGlyphFormats formats = ColorGlyphFormats.None;
        if (directory.TryGetRecord(ColrTag, out SfntTableRecord colr) && colr.Length >= 4
            && directory.Source.TryRead(colr.Offset, 4, out ReadOnlyMemory<byte> header))
        {
            ReadOnlySpan<byte> span = header.Span;
            int version = (span[0] << 8) | span[1];
            int baseGlyphCount = (span[2] << 8) | span[3];
            formats |= version >= 1 ? ColorGlyphFormats.ColrV1 : ColorGlyphFormats.None;
            formats |= version == 0 || baseGlyphCount > 0 ? ColorGlyphFormats.ColrV0 : ColorGlyphFormats.None;
        }

        formats |= directory.Contains(SvgTag) ? ColorGlyphFormats.Svg : ColorGlyphFormats.None;
        formats |= directory.Contains(SbixTag) ? ColorGlyphFormats.Sbix : ColorGlyphFormats.None;
        formats |= directory.Contains(CbdtTag) ? ColorGlyphFormats.Cbdt : ColorGlyphFormats.None;
        return formats;
    }

    private void RequireGlyph(uint glyphId)
    {
        if (glyphId >= (uint)GlyphCount)
        {
            throw new ArgumentOutOfRangeException(nameof(glyphId), glyphId, "The glyph ID is not less than the glyph count of the face.");
        }
    }

    // Verifies the checksum of a table before it is read, and returns the directory so that the call reads as an argument.
    private SfntDirectory Checked(uint tag)
    {
        FontRepair.CheckChecksum(_directory, tag, _reporter);
        return _directory;
    }

    private T RequireTable<T>(T? table, string reason)
        where T : class
    {
        if (table is null)
        {
            FontFaults.ThrowUnusable(_reporter, _directory.Source.Name, _directory.DirectoryOffset, "face " + _directory.FaceIndex.ToString(CultureInfo.InvariantCulture) + ": " + reason);
        }

        return table;
    }

    private string MissingFamilyName()
    {
        FontFaults.ReportFault(_reporter, _directory.Source.Name, null, "face " + _directory.FaceIndex.ToString(CultureInfo.InvariantCulture) + "/name", "The face has no family name; 'Unnamed' is used.");
        return "Unnamed";
    }

    private GlyfTable? LoadGlyf()
    {
        if (OutlineFormat != FontOutlineFormat.TrueType)
        {
            return null;
        }

        FontRepair.CheckChecksum(_directory, SfntTag.Loca, _reporter);
        FontRepair.CheckChecksum(_directory, SfntTag.Glyf, _reporter);
        return GlyfTable.Load(_directory, _reporter, _head, _maxp);
    }

    private CffTable? LoadCff()
    {
        if (!_directory.Contains(SfntTag.Cff))
        {
            return null;
        }

        try
        {
            return CffTable.Load(Checked(SfntTag.Cff), _reporter);
        }
        catch (CorruptDocumentException)
        {
            // PS1201 was reported: the CFF table is unusable, so the glyphs have empty outlines and the face takes widths from hmtx.
            return null;
        }
    }

    private VerticalMetrics LoadVerticalMetrics()
    {
        FontRepair.CheckChecksum(_directory, VheaTag, _reporter);
        FontRepair.CheckChecksum(_directory, HmtxTable.VerticalTag, _reporter);
        FontRepair.CheckChecksum(_directory, VorgTag, _reporter);
        return VerticalMetrics.Load(_directory, _reporter, GlyphCount, _os2.TypoAscender, _os2.TypoDescender);
    }

    private bool DrawCff(int glyphId, ICharstringPathSink sink, out float width)
    {
        width = 0;
        if (_cff.Value is not { } cff)
        {
            return false;
        }

        try
        {
            return cff.TryDrawGlyph(glyphId, sink, out width);
        }
        catch (CorruptDocumentException)
        {
            // PS1201 was reported: the glyph needs more than Font.MaxCharstringOperations operations (FR-LYT-430); it draws nothing.
            return false;
        }
    }

    private Cff2Table? LoadCff2()
    {
        if (OutlineFormat != FontOutlineFormat.Cff2)
        {
            return null;
        }

        try
        {
            return Cff2Table.Load(Checked(SfntTag.Cff2), _reporter);
        }
        catch (CorruptDocumentException)
        {
            // PS1201 was reported: the CFF2 table is unusable, so the glyphs have empty outlines.
            return null;
        }
    }

    // Draws a CFF2 glyph at an instance; null variations draw the default instance.
    private bool DrawCff2(int glyphId, ICharstringPathSink sink, CharstringVariations? variations)
    {
        if (_cff2.Value is not { } cff2)
        {
            return false;
        }

        try
        {
            return cff2.TryDrawGlyph(glyphId, sink, variations);
        }
        catch (CorruptDocumentException)
        {
            // PS1201 was reported: the glyph needs more than Font.MaxCharstringOperations operations (FR-LYT-430); it draws nothing.
            return false;
        }
    }

    private GlyphBox GetGlyphBox(int glyphId)
    {
        switch (OutlineFormat)
        {
            case FontOutlineFormat.TrueType:
                if (_glyf.Value is { } glyf && glyf.TryGetHeader(glyphId, out GlyfGlyphHeader header) && header.ContourCount != 0)
                {
                    return new GlyphBox(RectangleF.FromEdges(header.XMin, header.YMin, header.XMax, header.YMax), true, 0, false);
                }

                return default;
            case FontOutlineFormat.Cff:
                var box = new ControlBoxSink();
                bool drawn = DrawCff(glyphId, box, out float width);
                return new GlyphBox(box.HasPoints ? box.ToRectangle() : default, box.HasPoints, width, drawn);
            case FontOutlineFormat.Cff2:
                var cff2Box = new ControlBoxSink();
                DrawCff2(glyphId, cff2Box, null);
                return new GlyphBox(cff2Box.HasPoints ? cff2Box.ToRectangle() : default, cff2Box.HasPoints, 0, false);
            default:
                return default;
        }
    }

    private int? GetGlyphTop(int codePoint)
    {
        if (!_cmap.TryGetGlyph(codePoint, out ushort glyphId))
        {
            return null;
        }

        GlyphBox box = GetGlyphBox(glyphId);
        return box.HasBounds ? (int)MathF.Ceiling(box.Bounds.Bottom) : null;
    }

    private FontMetrics ComputeMetrics()
    {
        int unitsPerEm = UnitsPerEm;
        int xHeight;
        int capHeight;
        if (!_os2.IsSynthesized && _os2.HasHeights)
        {
            xHeight = _os2.XHeight;
            capHeight = _os2.CapHeight;
        }
        else
        {
            xHeight = GetGlyphTop('x') ?? (unitsPerEm / 2);
            capHeight = GetGlyphTop('H') ?? (unitsPerEm * 7 / 10);
        }

        CffTable? cff = _post is null && OutlineFormat == FontOutlineFormat.Cff ? _cff.Value : null;
        int underlinePosition = _post?.UnderlinePosition ?? (cff is not null ? (int)Math.Round(cff.UnderlinePosition) : -(unitsPerEm / 10));
        int underlineThickness = _post?.UnderlineThickness ?? (cff is not null ? (int)Math.Round(cff.UnderlineThickness) : unitsPerEm / 20);
        VerticalMetrics vertical = _vertical.Value;
        int? ascent = _overrides?.Ascent;
        int? descent = _overrides?.Descent;
        return new FontMetrics
        {
            UnitsPerEm = unitsPerEm,
            Ascender = ascent ?? _hhea?.Ascender ?? _os2.TypoAscender,
            Descender = descent ?? _hhea?.Descender ?? _os2.TypoDescender,
            LineGap = _hhea?.LineGap ?? _os2.TypoLineGap,
            TypoAscender = ascent ?? _os2.TypoAscender,
            TypoDescender = descent ?? _os2.TypoDescender,
            TypoLineGap = _os2.TypoLineGap,
            UseTypoMetrics = _os2.UseTypoMetrics,
            WinAscent = ascent is int a ? Math.Max(a, 0) : _os2.WinAscent,
            WinDescent = descent is int d ? Math.Max(-d, 0) : _os2.WinDescent,
            XHeight = xHeight,
            CapHeight = capHeight,
            UnderlinePosition = underlinePosition,
            UnderlineThickness = underlineThickness,
            StrikeoutPosition = _os2.IsSynthesized ? xHeight / 2 : _os2.StrikeoutPosition,
            StrikeoutSize = _os2.IsSynthesized ? underlineThickness : _os2.StrikeoutSize,
            SubscriptXSize = _os2.SubscriptXSize,
            SubscriptYSize = _os2.SubscriptYSize,
            SubscriptXOffset = _os2.SubscriptXOffset,
            SubscriptYOffset = _os2.SubscriptYOffset,
            SuperscriptXSize = _os2.SuperscriptXSize,
            SuperscriptYSize = _os2.SuperscriptYSize,
            SuperscriptXOffset = _os2.SuperscriptXOffset,
            SuperscriptYOffset = _os2.SuperscriptYOffset,
            ItalicAngle = Angle.FromDegrees(ClampAngle(_post?.ItalicAngle ?? cff?.ItalicAngle ?? 0)),
            IsFixedPitch = _post?.IsFixedPitch ?? cff?.IsFixedPitch ?? false,
            HasVerticalMetrics = vertical.HasVerticalMetrics,
            VerticalAscender = vertical.LineAscent,
            VerticalDescender = vertical.LineDescent,
            VerticalLineGap = vertical.LineGap,
        };
    }

    private ReadOnlyMemory<byte> BuildFontProgram()
    {
        if (_inCollection)
        {
            return FontProgramBuilder.Extract(_directory, _reporter);
        }

        return _directory.Source.TryRead(0, _directory.Source.Length, out ReadOnlyMemory<byte> data) ? data : ReadOnlyMemory<byte>.Empty;
    }

    private FontProgram CreateDisplayListProgram()
    {
        // The program of the display list is the whole font data, a collection included; the identity's face index selects the face.
        FontProgramFormat format = OutlineFormat switch
        {
            FontOutlineFormat.Cff => FontProgramFormat.Cff,
            FontOutlineFormat.Cff2 => FontProgramFormat.Cff2,
            _ => FontProgramFormat.TrueType,
        };
        _directory.Source.TryRead(0, _directory.Source.Length, out ReadOnlyMemory<byte> data);
        return FontProgram.Create(format, data);
    }

    /// <summary>The control box of a glyph and, for CFF, the width its charstring declares.</summary>
    private readonly record struct GlyphBox(RectangleF Bounds, bool HasBounds, float Width, bool HasWidth);

    /// <summary>Builds a <see cref="GlyphOutline"/> from the outline a Type 2 charstring draws.</summary>
    private sealed class OutlineSink : ICharstringPathSink
    {
        private readonly PathBuilder _builder = new();

        public void MoveTo(float x, float y)
        {
            _builder.MoveTo(new Vector2(x, y));
        }

        public void LineTo(float x, float y)
        {
            _builder.LineTo(new Vector2(x, y));
        }

        public void CubicTo(float x1, float y1, float x2, float y2, float x, float y)
        {
            _builder.CubicTo(new Vector2(x1, y1), new Vector2(x2, y2), new Vector2(x, y));
        }

        public void ClosePath()
        {
            _builder.Close();
        }

        public GlyphOutline ToOutline()
        {
            var path = _builder.ToPath();
            return path.IsEmpty ? GlyphOutline.Empty : new GlyphOutline(path);
        }
    }

    /// <summary>Collects the smallest rectangle around every point a charstring draws, control points included.</summary>
    private sealed class ControlBoxSink : ICharstringPathSink
    {
        private float _minX = float.MaxValue;
        private float _minY = float.MaxValue;
        private float _maxX = float.MinValue;
        private float _maxY = float.MinValue;

        public bool HasPoints => _minX <= _maxX;

        public void MoveTo(float x, float y)
        {
            Add(x, y);
        }

        public void LineTo(float x, float y)
        {
            Add(x, y);
        }

        public void CubicTo(float x1, float y1, float x2, float y2, float x, float y)
        {
            Add(x1, y1);
            Add(x2, y2);
            Add(x, y);
        }

        public void ClosePath()
        {
        }

        public RectangleF ToRectangle()
        {
            return RectangleF.FromEdges(_minX, _minY, _maxX, _maxY);
        }

        private void Add(float x, float y)
        {
            _minX = Math.Min(_minX, x);
            _minY = Math.Min(_minY, y);
            _maxX = Math.Max(_maxX, x);
            _maxY = Math.Max(_maxY, y);
        }
    }
}
