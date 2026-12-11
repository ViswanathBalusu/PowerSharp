// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The OS/2 and Windows metrics table <c>OS/2</c> (OpenType 1.9.1, "OS/2"; chapter 12 section 4.1, FR-LYT-007), versions 0 to 5:
/// weight and width classes, embedding permissions, <c>fsSelection</c>, typographic and Windows metrics, strikeout and
/// sub/superscript metrics, character and code-page ranges, PANOSE and the vendor ID.
/// </summary>
/// <remarks>
/// <para>
/// A font without the table, and a table that is shorter than the 68 bytes that every version has, get the defaults that
/// <see cref="CreateDefault"/> derives from <c>head</c> (<c>macStyle</c>) and <c>hhea</c> (FR-LYT-007); <see cref="IsSynthesized"/>
/// tells them apart. The strikeout and sub/superscript metrics, x-height and cap height are 0 in the defaults, because
/// <c>FontMetrics</c> derives them from the glyphs (chapter 12 section 6.1.3).
/// </para>
/// <para>
/// The fields of a version come only when the declared version has them and the table is long enough. Version 0 tables of 68 to 77
/// bytes (the Apple layout without typographic and Windows metrics) take those metrics from <c>hhea</c>. A table that is shorter than
/// its declared version needs is read as far as it goes (PS1202), and a version above 5 is read as version 5. A weight class of 1
/// to 9 is multiplied by 100 and one of 0 becomes 400 or above 1000 becomes 1000; a width class outside 1 to 9 becomes 5 (all
/// PS1202). The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class Os2Table
{
    /// <summary>The length of the fields every version has, up to <c>usLastCharIndex</c>.</summary>
    public const int MinimumLength = 68;

    /// <summary>The length of a table of version 0 with typographic and Windows metrics.</summary>
    public const int Version0Length = 78;

    /// <summary>The length of a table of version 1.</summary>
    public const int Version1Length = 86;

    /// <summary>The length of a table of version 2, 3 or 4.</summary>
    public const int Version2Length = 96;

    /// <summary>The length of a table of version 5.</summary>
    public const int Version5Length = 100;

    /// <summary><c>fsSelection</c> bit 0: italic.</summary>
    public const ushort SelectionItalic = 1 << 0;

    /// <summary><c>fsSelection</c> bit 5: bold.</summary>
    public const ushort SelectionBold = 1 << 5;

    /// <summary><c>fsSelection</c> bit 6: regular.</summary>
    public const ushort SelectionRegular = 1 << 6;

    /// <summary><c>fsSelection</c> bit 7: <c>USE_TYPO_METRICS</c>.</summary>
    public const ushort SelectionUseTypoMetrics = 1 << 7;

    /// <summary><c>fsSelection</c> bit 8: <c>WWS</c>, the names are weight, width and slope only.</summary>
    public const ushort SelectionWws = 1 << 8;

    /// <summary><c>fsSelection</c> bit 9: oblique.</summary>
    public const ushort SelectionOblique = 1 << 9;

    private readonly byte[] _panose;

    private Os2Table(byte[] panose)
    {
        _panose = panose;
    }

    /// <summary>Gets the version as read; 0 for the defaults of a font without the table.</summary>
    public int Version { get; private init; }

    /// <summary>Gets a value indicating whether the values come from <c>head</c> and <c>hhea</c> because the font has no usable table.</summary>
    public bool IsSynthesized { get; private init; }

    /// <summary>Gets <c>xAvgCharWidth</c>.</summary>
    public short XAvgCharWidth { get; private init; }

    /// <summary>Gets <c>usWeightClass</c>, 1 to 1000 after repair.</summary>
    public int WeightClass { get; private init; }

    /// <summary>Gets <c>usWidthClass</c>, 1 (ultra-condensed) to 9 (ultra-expanded) after repair.</summary>
    public int WidthClass { get; private init; }

    /// <summary>Gets <c>fsType</c>, the embedding permission bits.</summary>
    public ushort FsType { get; private init; }

    /// <summary>Gets <c>ySubscriptXSize</c>.</summary>
    public short SubscriptXSize { get; private init; }

    /// <summary>Gets <c>ySubscriptYSize</c>.</summary>
    public short SubscriptYSize { get; private init; }

    /// <summary>Gets <c>ySubscriptXOffset</c>.</summary>
    public short SubscriptXOffset { get; private init; }

    /// <summary>Gets <c>ySubscriptYOffset</c>.</summary>
    public short SubscriptYOffset { get; private init; }

    /// <summary>Gets <c>ySuperscriptXSize</c>.</summary>
    public short SuperscriptXSize { get; private init; }

    /// <summary>Gets <c>ySuperscriptYSize</c>.</summary>
    public short SuperscriptYSize { get; private init; }

    /// <summary>Gets <c>ySuperscriptXOffset</c>.</summary>
    public short SuperscriptXOffset { get; private init; }

    /// <summary>Gets <c>ySuperscriptYOffset</c>.</summary>
    public short SuperscriptYOffset { get; private init; }

    /// <summary>Gets <c>yStrikeoutSize</c>, the thickness of the strikeout line.</summary>
    public short StrikeoutSize { get; private init; }

    /// <summary>Gets <c>yStrikeoutPosition</c>, the position of the strikeout line above the baseline.</summary>
    public short StrikeoutPosition { get; private init; }

    /// <summary>Gets <c>sFamilyClass</c>.</summary>
    public short FamilyClass { get; private init; }

    /// <summary>Gets the ten PANOSE bytes.</summary>
    public ReadOnlySpan<byte> Panose => _panose;

    /// <summary>Gets <c>ulUnicodeRange1</c> (bits 0 to 31).</summary>
    public uint UnicodeRange1 { get; private init; }

    /// <summary>Gets <c>ulUnicodeRange2</c> (bits 32 to 63).</summary>
    public uint UnicodeRange2 { get; private init; }

    /// <summary>Gets <c>ulUnicodeRange3</c> (bits 64 to 95).</summary>
    public uint UnicodeRange3 { get; private init; }

    /// <summary>Gets <c>ulUnicodeRange4</c> (bits 96 to 127).</summary>
    public uint UnicodeRange4 { get; private init; }

    /// <summary>Gets <c>achVendID</c> as a tag, see <see cref="SfntTag"/>.</summary>
    public uint VendorId { get; private init; }

    /// <summary>Gets <c>fsSelection</c>.</summary>
    public ushort FsSelection { get; private init; }

    /// <summary>Gets <c>usFirstCharIndex</c>.</summary>
    public ushort FirstCharIndex { get; private init; }

    /// <summary>Gets <c>usLastCharIndex</c>.</summary>
    public ushort LastCharIndex { get; private init; }

    /// <summary>Gets <c>sTypoAscender</c>; from <c>hhea</c> when the table does not have it.</summary>
    public short TypoAscender { get; private init; }

    /// <summary>Gets <c>sTypoDescender</c>; from <c>hhea</c> when the table does not have it.</summary>
    public short TypoDescender { get; private init; }

    /// <summary>Gets <c>sTypoLineGap</c>; from <c>hhea</c> when the table does not have it.</summary>
    public short TypoLineGap { get; private init; }

    /// <summary>Gets <c>usWinAscent</c>; from <c>hhea</c> when the table does not have it.</summary>
    public int WinAscent { get; private init; }

    /// <summary>Gets <c>usWinDescent</c> (positive below the baseline); from <c>hhea</c> when the table does not have it.</summary>
    public int WinDescent { get; private init; }

    /// <summary>Gets a value indicating whether the table has <c>sTypoAscender</c>, <c>sTypoDescender</c>, <c>sTypoLineGap</c>, <c>usWinAscent</c> and <c>usWinDescent</c>.</summary>
    public bool HasVerticalMetrics { get; private init; }

    /// <summary>Gets <c>ulCodePageRange1</c> (version 1 and later; 0 otherwise).</summary>
    public uint CodePageRange1 { get; private init; }

    /// <summary>Gets <c>ulCodePageRange2</c> (version 1 and later; 0 otherwise).</summary>
    public uint CodePageRange2 { get; private init; }

    /// <summary>Gets a value indicating whether the table has the code page ranges (version 1 and later).</summary>
    public bool HasCodePageRanges { get; private init; }

    /// <summary>Gets <c>sxHeight</c> (version 2 and later; 0 otherwise).</summary>
    public short XHeight { get; private init; }

    /// <summary>Gets <c>sCapHeight</c> (version 2 and later; 0 otherwise).</summary>
    public short CapHeight { get; private init; }

    /// <summary>Gets a value indicating whether the table has <c>sxHeight</c>, <c>sCapHeight</c>, <c>usDefaultChar</c>, <c>usBreakChar</c> and <c>usMaxContext</c> (version 2 and later).</summary>
    public bool HasHeights { get; private init; }

    /// <summary>Gets <c>usDefaultChar</c> (version 2 and later).</summary>
    public ushort DefaultChar { get; private init; }

    /// <summary>Gets <c>usBreakChar</c> (version 2 and later).</summary>
    public ushort BreakChar { get; private init; }

    /// <summary>Gets <c>usMaxContext</c> (version 2 and later).</summary>
    public ushort MaxContext { get; private init; }

    /// <summary>Gets a value indicating whether the table has the optical point sizes (version 5).</summary>
    public bool HasOpticalPointSizes { get; private init; }

    /// <summary>Gets <c>usLowerOpticalPointSize</c> in twips (version 5); 0 otherwise.</summary>
    public ushort LowerOpticalPointSize { get; private init; }

    /// <summary>Gets <c>usUpperOpticalPointSize</c> in twips (version 5); 0 otherwise.</summary>
    public ushort UpperOpticalPointSize { get; private init; }

    /// <summary>Gets a value indicating whether <c>fsSelection</c> bit 0 (italic) is set.</summary>
    public bool IsItalic => (FsSelection & SelectionItalic) != 0;

    /// <summary>Gets a value indicating whether <c>fsSelection</c> bit 5 (bold) is set.</summary>
    public bool IsBold => (FsSelection & SelectionBold) != 0;

    /// <summary>Gets a value indicating whether <c>fsSelection</c> bit 6 (regular) is set.</summary>
    public bool IsRegular => (FsSelection & SelectionRegular) != 0;

    /// <summary>Gets a value indicating whether <c>fsSelection</c> bit 7 (<c>USE_TYPO_METRICS</c>) is set.</summary>
    public bool UseTypoMetrics => (FsSelection & SelectionUseTypoMetrics) != 0;

    /// <summary>Gets a value indicating whether <c>fsSelection</c> bit 8 (<c>WWS</c>) is set.</summary>
    public bool IsWws => (FsSelection & SelectionWws) != 0;

    /// <summary>Gets a value indicating whether <c>fsSelection</c> bit 9 (oblique) is set.</summary>
    public bool IsOblique => (FsSelection & SelectionOblique) != 0;

    /// <summary>Tells whether the font claims to cover a Unicode range bit of <c>ulUnicodeRange1</c> to <c>ulUnicodeRange4</c>.</summary>
    /// <param name="bit">The bit number, 0 to 127.</param>
    /// <returns><see langword="true"/> when the bit is set; <see langword="false"/> for a bit outside 0 to 127.</returns>
    public bool HasUnicodeRange(int bit)
    {
        if ((uint)bit > 127)
        {
            return false;
        }

        uint word = (bit >> 5) switch
        {
            0 => UnicodeRange1,
            1 => UnicodeRange2,
            2 => UnicodeRange3,
            _ => UnicodeRange4,
        };
        return (word & (1u << (bit & 31))) != 0;
    }

    /// <summary>Tells whether the font claims to cover a code page bit of <c>ulCodePageRange1</c> or <c>ulCodePageRange2</c>.</summary>
    /// <param name="bit">The bit number, 0 to 63.</param>
    /// <returns><see langword="true"/> when the bit is set; <see langword="false"/> for a bit outside 0 to 63.</returns>
    public bool HasCodePageRange(int bit)
    {
        if ((uint)bit > 63)
        {
            return false;
        }

        return ((bit < 32 ? CodePageRange1 : CodePageRange2) & (1u << (bit & 31))) != 0;
    }

    /// <summary>Reads the <c>OS/2</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="head">The <c>head</c> table; its <c>macStyle</c> gives the style of the defaults.</param>
    /// <param name="hhea">The <c>hhea</c> table, or <see langword="null"/>; its metrics fill what the table lacks.</param>
    /// <returns>The table, or the defaults when the face has none.</returns>
    public static Os2Table Load(SfntDirectory directory, DiagnosticsReporter reporter, HeadTable head, HheaTable? hhea)
    {
        ArgumentNullException.ThrowIfNull(head);
        return TableDiagnostics.TryOpen(directory, SfntTag.Os2, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data.Span, head.MacStyle, hhea, diagnostics)
            : CreateDefault(head.MacStyle, hhea);
    }

    /// <summary>Makes the defaults of a font without an <c>OS/2</c> table (FR-LYT-007).</summary>
    /// <param name="macStyle"><c>macStyle</c> of <c>head</c>: bit 0 gives weight 700 and the bold bit, bit 1 the italic bit; otherwise the regular bit is set.</param>
    /// <param name="hhea">The <c>hhea</c> table, or <see langword="null"/>. Its ascender, descender and line gap become the typographic metrics and the Windows metrics.</param>
    /// <returns>The defaults: weight 400 or 700, width 5, <c>fsType</c> 0, no strikeout, sub/superscript, height or range data.</returns>
    public static Os2Table CreateDefault(ushort macStyle, HheaTable? hhea)
    {
        bool bold = (macStyle & 0x0001) != 0;
        bool italic = (macStyle & 0x0002) != 0;
        int selection = (italic ? SelectionItalic : 0) | (bold ? SelectionBold : 0) | (!bold && !italic ? SelectionRegular : 0);
        short ascender = hhea?.Ascender ?? 0;
        short descender = hhea?.Descender ?? 0;
        return new Os2Table(new byte[10])
        {
            Version = 0,
            IsSynthesized = true,
            WeightClass = bold ? 700 : 400,
            WidthClass = 5,
            FsSelection = (ushort)selection,
            TypoAscender = ascender,
            TypoDescender = descender,
            TypoLineGap = hhea?.LineGap ?? 0,
            WinAscent = Math.Max(0, (int)ascender),
            WinDescent = Math.Max(0, -(int)descender),
            HasVerticalMetrics = hhea is not null,
        };
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="macStyle"><c>macStyle</c> of <c>head</c>, for the defaults used when the table is unusable.</param>
    /// <param name="hhea">The <c>hhea</c> table, or <see langword="null"/>.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table; the defaults of <see cref="CreateDefault"/> (PS1202) when it is shorter than <see cref="MinimumLength"/>.</returns>
    public static Os2Table Parse(ReadOnlySpan<byte> data, ushort macStyle, HheaTable? hhea, in TableDiagnostics diagnostics)
    {
        if (data.Length < MinimumLength)
        {
            diagnostics.Fault(0, "The OS/2 table is shorter than 68 bytes and is ignored; defaults from head and hhea are used.");
            return CreateDefault(macStyle, hhea);
        }

        int version = BinaryPrimitives.ReadUInt16BigEndian(data);
        int effective = Math.Min(version, 5);
        int expected = effective switch
        {
            0 => Version0Length,
            1 => Version1Length,
            5 => Version5Length,
            _ => Version2Length,
        };

        // Version 0 may be the 68-byte Apple layout; every other version reports a table that is too short.
        if (data.Length < expected && !(effective == 0 && data.Length >= MinimumLength))
        {
            diagnostics.Fault(data.Length, "The OS/2 table is shorter than its version needs; the fields that are missing take defaults.");
        }

        var reader = new FontDataReader(data);
        reader.Skip(2);
        short xAvg = reader.ReadInt16();
        int weight = reader.ReadUInt16();
        int width = reader.ReadUInt16();
        ushort fsType = reader.ReadUInt16();
        short subXSize = reader.ReadInt16();
        short subYSize = reader.ReadInt16();
        short subXOffset = reader.ReadInt16();
        short subYOffset = reader.ReadInt16();
        short supXSize = reader.ReadInt16();
        short supYSize = reader.ReadInt16();
        short supXOffset = reader.ReadInt16();
        short supYOffset = reader.ReadInt16();
        short strikeSize = reader.ReadInt16();
        short strikePosition = reader.ReadInt16();
        short familyClass = reader.ReadInt16();
        byte[] panose = reader.ReadBytes(10).ToArray();
        uint range1 = reader.ReadUInt32();
        uint range2 = reader.ReadUInt32();
        uint range3 = reader.ReadUInt32();
        uint range4 = reader.ReadUInt32();
        uint vendor = reader.ReadUInt32();
        ushort selection = reader.ReadUInt16();
        ushort firstChar = reader.ReadUInt16();
        ushort lastChar = reader.ReadUInt16();

        bool hasVertical = data.Length >= Version0Length;
        short typoAscender = hhea?.Ascender ?? 0;
        short typoDescender = hhea?.Descender ?? 0;
        short typoLineGap = hhea?.LineGap ?? 0;
        int winAscent = Math.Max(0, (int)typoAscender);
        int winDescent = Math.Max(0, -(int)typoDescender);
        if (hasVertical)
        {
            typoAscender = reader.ReadInt16();
            typoDescender = reader.ReadInt16();
            typoLineGap = reader.ReadInt16();
            winAscent = reader.ReadUInt16();
            winDescent = reader.ReadUInt16();
        }

        bool hasCodePages = effective >= 1 && data.Length >= Version1Length;
        uint codePage1 = 0;
        uint codePage2 = 0;
        if (hasCodePages)
        {
            codePage1 = reader.ReadUInt32();
            codePage2 = reader.ReadUInt32();
        }

        bool hasHeights = effective >= 2 && data.Length >= Version2Length;
        short xHeight = 0;
        short capHeight = 0;
        ushort defaultChar = 0;
        ushort breakChar = 0;
        ushort maxContext = 0;
        if (hasHeights)
        {
            xHeight = reader.ReadInt16();
            capHeight = reader.ReadInt16();
            defaultChar = reader.ReadUInt16();
            breakChar = reader.ReadUInt16();
            maxContext = reader.ReadUInt16();
        }

        bool hasOptical = effective >= 5 && data.Length >= Version5Length;
        ushort lowerOptical = 0;
        ushort upperOptical = 0;
        if (hasOptical)
        {
            lowerOptical = reader.ReadUInt16();
            upperOptical = reader.ReadUInt16();
        }

        if (weight == 0)
        {
            diagnostics.Fault(4, "usWeightClass is 0; 400 is used.");
            weight = 400;
        }
        else if (weight < 10)
        {
            diagnostics.Fault(4, "usWeightClass is 1 to 9; it is multiplied by 100.");
            weight *= 100;
        }
        else if (weight > 1000)
        {
            diagnostics.Fault(4, "usWeightClass is above 1000; 1000 is used.");
            weight = 1000;
        }

        if (width is < 1 or > 9)
        {
            diagnostics.Fault(6, "usWidthClass is outside 1 to 9; 5 is used.");
            width = 5;
        }

        return new Os2Table(panose)
        {
            Version = version,
            XAvgCharWidth = xAvg,
            WeightClass = weight,
            WidthClass = width,
            FsType = fsType,
            SubscriptXSize = subXSize,
            SubscriptYSize = subYSize,
            SubscriptXOffset = subXOffset,
            SubscriptYOffset = subYOffset,
            SuperscriptXSize = supXSize,
            SuperscriptYSize = supYSize,
            SuperscriptXOffset = supXOffset,
            SuperscriptYOffset = supYOffset,
            StrikeoutSize = strikeSize,
            StrikeoutPosition = strikePosition,
            FamilyClass = familyClass,
            UnicodeRange1 = range1,
            UnicodeRange2 = range2,
            UnicodeRange3 = range3,
            UnicodeRange4 = range4,
            VendorId = vendor,
            FsSelection = selection,
            FirstCharIndex = firstChar,
            LastCharIndex = lastChar,
            TypoAscender = typoAscender,
            TypoDescender = typoDescender,
            TypoLineGap = typoLineGap,
            WinAscent = winAscent,
            WinDescent = winDescent,
            HasVerticalMetrics = hasVertical,
            CodePageRange1 = codePage1,
            CodePageRange2 = codePage2,
            HasCodePageRanges = hasCodePages,
            XHeight = xHeight,
            CapHeight = capHeight,
            HasHeights = hasHeights,
            DefaultChar = defaultChar,
            BreakChar = breakChar,
            MaxContext = maxContext,
            HasOpticalPointSizes = hasOptical,
            LowerOpticalPointSize = lowerOptical,
            UpperOpticalPointSize = upperOptical,
        };
    }
}
