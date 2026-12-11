// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The font header table <c>head</c> (OpenType 1.9.1, "head"; chapter 12 section 4.1, FR-LYT-004): units per em, flags, the style
/// bits of <c>macStyle</c>, the format of <c>loca</c> and the font bounding box.
/// </summary>
/// <remarks>
/// <para>
/// A table shorter than 54 bytes or with <see cref="UnitsPerEm"/> outside 16 to 16384 makes the face unusable (PS1201,
/// chapter 12 section 6.1.1). A wrong magic number is reported (PS1202) and tolerated. An <see cref="IndexToLocFormat"/> that is
/// neither 0 nor 1 is reported and kept as read: only the <c>loca</c> parser knows the glyph count and the table length that decide
/// the format. A table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class HeadTable
{
    /// <summary>The length of the table in bytes.</summary>
    public const int Length = 54;

    /// <summary>The value <c>0x5F0F3CF5</c> that <see cref="MagicNumber"/> must have.</summary>
    public const uint ExpectedMagicNumber = 0x5F0F3CF5;

    /// <summary>The smallest <see cref="UnitsPerEm"/>.</summary>
    public const int MinUnitsPerEm = 16;

    /// <summary>The largest <see cref="UnitsPerEm"/>.</summary>
    public const int MaxUnitsPerEm = 16384;

    private HeadTable()
    {
    }

    /// <summary>Gets the table version (major in the high 16 bits, as read); 0x00010000 in every published version.</summary>
    public uint Version { get; private init; }

    /// <summary>Gets <c>fontRevision</c> as the raw 16.16 fixed-point value.</summary>
    public int FontRevision { get; private init; }

    /// <summary>Gets <c>checkSumAdjustment</c>.</summary>
    public uint CheckSumAdjustment { get; private init; }

    /// <summary>Gets <c>magicNumber</c> as read.</summary>
    public uint MagicNumber { get; private init; }

    /// <summary>Gets the <c>flags</c> bit field.</summary>
    public ushort Flags { get; private init; }

    /// <summary>Gets the number of font units per em, 16 to 16384.</summary>
    public int UnitsPerEm { get; private init; }

    /// <summary>Gets <c>created</c>: seconds since 1904-01-01T00:00:00Z, as read.</summary>
    public long Created { get; private init; }

    /// <summary>Gets <c>modified</c>: seconds since 1904-01-01T00:00:00Z, as read.</summary>
    public long Modified { get; private init; }

    /// <summary>Gets the smallest x of the glyph bounding boxes in font units.</summary>
    public short XMin { get; private init; }

    /// <summary>Gets the smallest y of the glyph bounding boxes in font units.</summary>
    public short YMin { get; private init; }

    /// <summary>Gets the largest x of the glyph bounding boxes in font units.</summary>
    public short XMax { get; private init; }

    /// <summary>Gets the largest y of the glyph bounding boxes in font units.</summary>
    public short YMax { get; private init; }

    /// <summary>Gets the <c>macStyle</c> bit field: bit 0 bold, bit 1 italic, bit 2 underline, bit 3 outline, bit 4 shadow, bit 5 condensed, bit 6 extended.</summary>
    public ushort MacStyle { get; private init; }

    /// <summary>Gets the smallest readable size in pixels per em.</summary>
    public ushort LowestRecPpem { get; private init; }

    /// <summary>Gets <c>fontDirectionHint</c>, deprecated and ignored by layout.</summary>
    public short FontDirectionHint { get; private init; }

    /// <summary>Gets <c>indexToLocFormat</c>: 0 for short <c>loca</c> offsets, 1 for long ones; any other value is a fault that the <c>loca</c> parser resolves.</summary>
    public short IndexToLocFormat { get; private init; }

    /// <summary>Gets <c>glyphDataFormat</c>; 0 in every published version.</summary>
    public short GlyphDataFormat { get; private init; }

    /// <summary>Gets a value indicating whether <see cref="IndexToLocFormat"/> is 0 or 1.</summary>
    public bool HasValidIndexToLocFormat => IndexToLocFormat is 0 or 1;

    /// <summary>Gets a value indicating whether <see cref="MagicNumber"/> is <see cref="ExpectedMagicNumber"/>.</summary>
    public bool HasValidMagicNumber => MagicNumber == ExpectedMagicNumber;

    /// <summary>Gets a value indicating whether <c>macStyle</c> bit 0 (bold) is set.</summary>
    public bool IsBold => (MacStyle & 0x0001) != 0;

    /// <summary>Gets a value indicating whether <c>macStyle</c> bit 1 (italic) is set.</summary>
    public bool IsItalic => (MacStyle & 0x0002) != 0;

    /// <summary>Gets a value indicating whether <c>flags</c> bit 0 is set: the baseline is at y = 0.</summary>
    public bool BaselineAtZero => (Flags & 0x0001) != 0;

    /// <summary>Gets a value indicating whether <c>flags</c> bit 1 is set: the left side bearing point is at x = 0.</summary>
    public bool LeftSideBearingAtZero => (Flags & 0x0002) != 0;

    /// <summary>Reads the <c>head</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none.</returns>
    /// <exception cref="CorruptDocumentException">The table is unusable (PS1201, reported first).</exception>
    public static HeadTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, SfntTag.Head, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data.Span, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table.</returns>
    /// <exception cref="CorruptDocumentException">The table is shorter than <see cref="Length"/> or <see cref="UnitsPerEm"/> is out of range (PS1201, reported first).</exception>
    public static HeadTable Parse(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        if (data.Length < Length)
        {
            diagnostics.ThrowUnusable(0, "The head table is shorter than 54 bytes.");
        }

        var reader = new FontDataReader(data);
        uint version = reader.ReadUInt32();
        int fontRevision = reader.ReadInt32();
        uint checkSumAdjustment = reader.ReadUInt32();
        uint magic = reader.ReadUInt32();
        ushort flags = reader.ReadUInt16();
        int unitsPerEm = reader.ReadUInt16();
        long created = reader.ReadInt64();
        long modified = reader.ReadInt64();
        short xMin = reader.ReadInt16();
        short yMin = reader.ReadInt16();
        short xMax = reader.ReadInt16();
        short yMax = reader.ReadInt16();
        ushort macStyle = reader.ReadUInt16();
        ushort lowestRecPpem = reader.ReadUInt16();
        short fontDirectionHint = reader.ReadInt16();
        short indexToLocFormat = reader.ReadInt16();
        short glyphDataFormat = reader.ReadInt16();

        if (unitsPerEm is < MinUnitsPerEm or > MaxUnitsPerEm)
        {
            diagnostics.ThrowUnusable(18, "unitsPerEm is outside 16 to 16384.");
        }

        if (magic != ExpectedMagicNumber)
        {
            diagnostics.Fault(12, "The magic number of the head table is wrong; it is ignored.");
        }

        if (indexToLocFormat is not (0 or 1))
        {
            diagnostics.Fault(50, "indexToLocFormat is neither 0 nor 1; the loca table decides the offset format.");
        }

        return new HeadTable
        {
            Version = version,
            FontRevision = fontRevision,
            CheckSumAdjustment = checkSumAdjustment,
            MagicNumber = magic,
            Flags = flags,
            UnitsPerEm = unitsPerEm,
            Created = created,
            Modified = modified,
            XMin = xMin,
            YMin = yMin,
            XMax = xMax,
            YMax = yMax,
            MacStyle = macStyle,
            LowestRecPpem = lowestRecPpem,
            FontDirectionHint = fontDirectionHint,
            IndexToLocFormat = indexToLocFormat,
            GlyphDataFormat = glyphDataFormat,
        };
    }
}
