// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType;

/// <summary>One record of the table directory of an sfnt font (OpenType 1.9.1, "Table directory"): where a table is and its checksum.</summary>
/// <param name="Tag">The four-byte tag as a big-endian <c>uint32</c>; see <see cref="SfntTag"/>.</param>
/// <param name="Checksum">The checksum the font gives for the padded table; see <see cref="SfntDirectory.VerifyChecksum"/>.</param>
/// <param name="Offset">The offset of the table from the start of the file (also in a collection).</param>
/// <param name="Length">The length of the table in bytes, without padding.</param>
internal readonly record struct SfntTableRecord(uint Tag, uint Checksum, uint Offset, uint Length)
{
    /// <summary>Gets the offset after the last byte of the table.</summary>
    public long End => (long)Offset + Length;

    /// <summary>Gets the tag as text for diagnostics.</summary>
    public string TagText => SfntTag.ToText(Tag);
}

/// <summary>Four-byte table, version and feature tags of OpenType, held as big-endian <c>uint32</c> values.</summary>
internal static class SfntTag
{
    /// <summary>The tag <c>ttcf</c> of a font collection.</summary>
    public const uint TrueTypeCollection = 0x74746366;

    /// <summary>The tag <c>DSIG</c> of a digital signature table.</summary>
    public const uint Dsig = 0x44534947;

    /// <summary>The tag <c>head</c>.</summary>
    public const uint Head = 0x68656164;

    /// <summary>The tag <c>hhea</c>.</summary>
    public const uint Hhea = 0x68686561;

    /// <summary>The tag <c>hmtx</c>.</summary>
    public const uint Hmtx = 0x686D7478;

    /// <summary>The tag <c>maxp</c>.</summary>
    public const uint Maxp = 0x6D617870;

    /// <summary>The tag <c>cmap</c>.</summary>
    public const uint Cmap = 0x636D6170;

    /// <summary>The tag <c>name</c>.</summary>
    public const uint Name = 0x6E616D65;

    /// <summary>The tag <c>OS/2</c>.</summary>
    public const uint Os2 = 0x4F532F32;

    /// <summary>The tag <c>post</c>.</summary>
    public const uint Post = 0x706F7374;

    /// <summary>The tag <c>glyf</c>.</summary>
    public const uint Glyf = 0x676C7966;

    /// <summary>The tag <c>loca</c>.</summary>
    public const uint Loca = 0x6C6F6361;

    /// <summary>The tag <c>CFF </c> (with a trailing space).</summary>
    public const uint Cff = 0x43464620;

    /// <summary>The tag <c>CFF2</c>.</summary>
    public const uint Cff2 = 0x43464632;

    /// <summary>The tag <c>GDEF</c>.</summary>
    public const uint Gdef = 0x47444546;

    /// <summary>The tag <c>GSUB</c>.</summary>
    public const uint Gsub = 0x47535542;

    /// <summary>The tag <c>GPOS</c>.</summary>
    public const uint Gpos = 0x47504F53;

    /// <summary>Makes a tag from four characters, each of which must be ASCII (the low byte of a larger character is used).</summary>
    /// <param name="first">The first character.</param>
    /// <param name="second">The second character.</param>
    /// <param name="third">The third character.</param>
    /// <param name="fourth">The fourth character.</param>
    /// <returns>The tag.</returns>
    public static uint Make(char first, char second, char third, char fourth)
    {
        return ((uint)(first & 0xFF) << 24) | ((uint)(second & 0xFF) << 16) | ((uint)(third & 0xFF) << 8) | (uint)(fourth & 0xFF);
    }

    /// <summary>Makes a tag from up to four ASCII characters; a shorter tag is padded with spaces, as OpenType says.</summary>
    /// <param name="text">The characters, at most four.</param>
    /// <returns>The tag.</returns>
    /// <exception cref="ArgumentException"><paramref name="text"/> has more than four characters.</exception>
    public static uint Make(ReadOnlySpan<char> text)
    {
        if (text.Length > 4)
        {
            throw new ArgumentException("A tag has at most four characters.", nameof(text));
        }

        return Make(
            text.Length > 0 ? text[0] : ' ',
            text.Length > 1 ? text[1] : ' ',
            text.Length > 2 ? text[2] : ' ',
            text.Length > 3 ? text[3] : ' ');
    }

    /// <summary>Writes a tag as four characters for diagnostics. A byte outside the printable ASCII range 0x20 to 0x7E becomes <c>?</c>.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns>A string of four characters.</returns>
    public static string ToText(uint tag)
    {
        return string.Create(4, tag, static (span, value) =>
        {
            for (int i = 0; i < 4; i++)
            {
                byte part = (byte)(value >> (24 - (8 * i)));
                span[i] = part is >= 0x20 and <= 0x7E ? (char)part : '?';
            }
        });
    }
}

/// <summary>
/// The table directory of one sfnt font or of one face of a collection (OpenType 1.9.1, "Table directory"; chapter 12 section 4.1,
/// FR-LYT-001 to FR-LYT-003): the offset table and the table records, with the faults of the records repaired, and access to the
/// table data through a <see cref="TableSource"/> that reads each table on first use.
/// </summary>
/// <remarks>
/// <para>
/// Parsing reads only the 12-byte offset table and <c>16 * numTables</c> bytes of records. It accepts the versions
/// <c>0x00010000</c>, <c>true</c> (<c>0x74727565</c>) and <c>OTTO</c>; <c>numTables</c> must be 1 to <see cref="MaxTables"/>
/// (<c>Font.MaxTables</c>) and the records must fit in the file. A violation makes the face unusable: PS1201 is reported and
/// <see cref="CorruptDocumentException"/> or <see cref="UnsupportedFormatException"/> is thrown. <c>searchRange</c>,
/// <c>entrySelector</c> and <c>rangeShift</c> are not used, and records need not be sorted by tag (FR-LYT-001): the records are
/// kept in the order of the file.
/// </para>
/// <para>
/// Faults of single records leave the face usable and are reported with PS1202 (tolerant mode, FR-LYT-024). They are applied in
/// file order: a record whose offset plus length exceeds the file is dropped; a record whose tag was already kept is dropped (the
/// first kept record of a tag wins); a record that partly overlaps the range of another is kept, because every read is bounds-checked,
/// and reported. Records with the same offset and length share storage and are not a fault, and empty records overlap nothing.
/// Checksums are not verified while opening (that would read every table); <see cref="VerifyChecksum"/> checks a table that was
/// loaded.
/// </para>
/// <para>The directory is immutable and thread-safe.</para>
/// </remarks>
internal sealed class SfntDirectory
{
    /// <summary>The most tables a font may have: <c>Font.MaxTables</c> (chapter 12 section 8.2).</summary>
    public const int MaxTables = TextLimits.MaxTables;

    /// <summary>The version of a TrueType-outline sfnt, <c>0x00010000</c>.</summary>
    public const uint TrueTypeVersion = 0x00010000;

    /// <summary>The version <c>true</c> that Apple fonts use for TrueType outlines.</summary>
    public const uint AppleTrueTypeVersion = 0x74727565;

    /// <summary>The version <c>OTTO</c> of an sfnt with CFF or CFF2 outlines.</summary>
    public const uint OpenTypeCffVersion = 0x4F54544F;

    /// <summary>The length of the offset table in bytes.</summary>
    public const int OffsetTableLength = 12;

    /// <summary>The length of one table record in bytes.</summary>
    public const int TableRecordLength = 16;

    private readonly SfntTableRecord[] _records;

    private SfntDirectory(TableSource source, int faceIndex, long directoryOffset, uint sfntVersion, SfntTableRecord[] records)
    {
        Source = source;
        FaceIndex = faceIndex;
        DirectoryOffset = directoryOffset;
        SfntVersion = sfntVersion;
        _records = records;
    }

    /// <summary>Gets the file that the tables are read from.</summary>
    public TableSource Source { get; }

    /// <summary>Gets the index of the face in its collection; 0 for a single font.</summary>
    public int FaceIndex { get; }

    /// <summary>Gets the offset of the offset table from the start of the file.</summary>
    public long DirectoryOffset { get; }

    /// <summary>Gets the <c>sfntVersion</c> of the offset table.</summary>
    public uint SfntVersion { get; }

    /// <summary>Gets a value indicating whether the font has CFF outlines (<c>OTTO</c>); other versions have TrueType outlines.</summary>
    public bool IsCffFlavor => SfntVersion == OpenTypeCffVersion;

    /// <summary>Gets the number of accepted table records.</summary>
    public int Count => _records.Length;

    /// <summary>Gets the accepted table records in the order of the file.</summary>
    public ReadOnlySpan<SfntTableRecord> Records => _records;

    /// <summary>Counts the faces of a file: the number of fonts of a <c>ttcf</c> collection, otherwise 1 for a font that starts with an sfnt version.</summary>
    /// <param name="source">The file.</param>
    /// <param name="reporter">The reporter for the faults of the collection header.</param>
    /// <returns>The number of faces; at least 1.</returns>
    /// <exception cref="CorruptDocumentException">The file is shorter than 4 bytes or the collection header is damaged (PS1201).</exception>
    /// <exception cref="UnsupportedFormatException">The collection version is not supported (PS1201).</exception>
    public static int CountFaces(TableSource source, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);
        return ReadStartTag(source, reporter) == SfntTag.TrueTypeCollection ? FontCollectionHeader.Parse(source, reporter).FaceCount : 1;
    }

    /// <summary>Opens the directory of a face of a file: of a single font (<paramref name="faceIndex"/> 0) or of a face of a collection.</summary>
    /// <param name="source">The file.</param>
    /// <param name="faceIndex">The index of the face; 0 for a single font.</param>
    /// <param name="reporter">The reporter that receives PS1201 for an unusable face and PS1202 for repaired records.</param>
    /// <returns>The directory.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="faceIndex"/> is not a face of the file.</exception>
    /// <exception cref="CorruptDocumentException">The data is damaged beyond repair or a limit is exceeded (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The file is not an sfnt font or collection that is supported (PS1201, reported first).</exception>
    public static SfntDirectory Open(TableSource source, int faceIndex, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentOutOfRangeException.ThrowIfNegative(faceIndex);

        if (ReadStartTag(source, reporter) != SfntTag.TrueTypeCollection)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(faceIndex, 0);
            return Parse(source, 0, 0, reporter);
        }

        var header = FontCollectionHeader.Parse(source, reporter);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(faceIndex, header.FaceCount);
        return Parse(source, header.FaceOffsets[faceIndex], faceIndex, reporter);
    }

    /// <summary>Parses the offset table and table records at an offset of the file.</summary>
    /// <param name="source">The file.</param>
    /// <param name="directoryOffset">The offset of the offset table: 0 for a single font, an entry of the collection header otherwise.</param>
    /// <param name="faceIndex">The index of the face for diagnostics; 0 for a single font.</param>
    /// <param name="reporter">The reporter that receives PS1201 for an unusable face and PS1202 for repaired records.</param>
    /// <returns>The directory.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="faceIndex"/> is negative.</exception>
    /// <exception cref="CorruptDocumentException">The data is damaged beyond repair or a limit is exceeded (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The data is not an sfnt font that is supported (PS1201, reported first).</exception>
    public static SfntDirectory Parse(TableSource source, long directoryOffset, int faceIndex, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentOutOfRangeException.ThrowIfNegative(faceIndex);

        string? name = source.Name;
        if (!source.TryRead(directoryOffset, OffsetTableLength, out ReadOnlyMemory<byte> header))
        {
            FontFaults.ThrowUnusable(reporter, name, Math.Max(directoryOffset, 0), "The data ends before the sfnt offset table.");
        }

        var reader = new FontDataReader(header.Span);
        uint version = reader.ReadUInt32();
        int tableCount = reader.ReadUInt16();
        CheckVersion(version, reporter, name, directoryOffset);

        if (tableCount == 0)
        {
            FontFaults.ThrowUnusable(reporter, name, directoryOffset, "The font has no tables.");
        }

        if (tableCount > MaxTables)
        {
            FontFaults.ThrowUnusable(reporter, name, directoryOffset, "The font has more tables than Font.MaxTables (512).");
        }

        long recordsOffset = directoryOffset + OffsetTableLength;
        if (!source.TryRead(recordsOffset, (long)tableCount * TableRecordLength, out ReadOnlyMemory<byte> raw))
        {
            FontFaults.ThrowUnusable(reporter, name, recordsOffset, "The table directory is truncated.");
        }

        var records = new SfntTableRecord[tableCount];
        int kept = 0;
        reader = new FontDataReader(raw.Span);
        for (int i = 0; i < tableCount; i++)
        {
            long recordPosition = recordsOffset + ((long)i * TableRecordLength);
            var record = new SfntTableRecord(reader.ReadTag(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32());
            string structure = "face " + faceIndex.ToString(CultureInfo.InvariantCulture) + "/" + record.TagText;

            if (!FontDataReader.IsRangeValid(source.Length, record.Offset, record.Length))
            {
                FontFaults.ReportFault(reporter, name, recordPosition, structure, "The table lies outside the font data and is ignored.");
                continue;
            }

            if (IndexOf(records, kept, record.Tag) >= 0)
            {
                FontFaults.ReportFault(reporter, name, recordPosition, structure, "The tag is listed twice; the first record is kept and this one is ignored.");
                continue;
            }

            records[kept] = record;
            kept++;
        }

        if (kept != tableCount)
        {
            Array.Resize(ref records, kept);
        }

        ReportOverlaps(records, source, faceIndex, recordsOffset, reporter);
        return new SfntDirectory(source, faceIndex, directoryOffset, version, records);
    }

    /// <summary>Computes the checksum of a table (OpenType 1.9.1, "Calculating checksums"): the sum of its big-endian <c>uint32</c> words, zero-padded to a multiple of 4, modulo 2^32.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <returns>The checksum.</returns>
    public static uint ComputeChecksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        int whole = data.Length & ~3;
        for (int i = 0; i < whole; i += 4)
        {
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(data.Slice(i)));
        }

        uint tail = 0;
        for (int i = whole; i < data.Length; i++)
        {
            tail |= (uint)data[i] << (24 - (8 * (i - whole)));
        }

        return unchecked(sum + tail);
    }

    /// <summary>
    /// Checks the checksum of a table against its record. For <c>head</c> the <c>checkSumAdjustment</c> field (bytes 8 to 11) counts
    /// as zero, as the specification says. A mismatch is repaired by ignoring the checksum (FR-LYT-024); the caller reports PS1202.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="table">The bytes of the table, <see cref="SfntTableRecord.Length"/> long.</param>
    /// <returns><see langword="true"/> when the computed checksum equals the one of the record.</returns>
    public static bool VerifyChecksum(in SfntTableRecord record, ReadOnlySpan<byte> table)
    {
        uint actual = ComputeChecksum(table);
        if (record.Tag == SfntTag.Head && table.Length >= 12)
        {
            actual = unchecked(actual - BinaryPrimitives.ReadUInt32BigEndian(table.Slice(8)));
        }

        return actual == record.Checksum;
    }

    /// <summary>Finds the record of a tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="record">The record, or <c>default</c> when the font has no such table.</param>
    /// <returns><see langword="true"/> when the table is listed (and its range lies in the file).</returns>
    public bool TryGetRecord(uint tag, out SfntTableRecord record)
    {
        int index = IndexOf(_records, _records.Length, tag);
        if (index < 0)
        {
            record = default;
            return false;
        }

        record = _records[index];
        return true;
    }

    /// <summary>Tells whether the font lists a table.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns><see langword="true"/> when the table is listed.</returns>
    public bool Contains(uint tag)
    {
        return IndexOf(_records, _records.Length, tag) >= 0;
    }

    /// <summary>Gets the data of a table, reading it on first use; the faces of a collection that list the same range share it.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="data">The table data, empty when the font has no such table or the table is empty.</param>
    /// <returns><see langword="true"/> when the font lists the table.</returns>
    public bool TryGetTable(uint tag, out ReadOnlyMemory<byte> data)
    {
        if (TryGetRecord(tag, out SfntTableRecord record) && Source.TryGetTable(record, out data))
        {
            return true;
        }

        data = default;
        return false;
    }

    private static uint ReadStartTag(TableSource source, DiagnosticsReporter reporter)
    {
        if (!source.TryRead(0, 4, out ReadOnlyMemory<byte> start))
        {
            FontFaults.ThrowUnusable(reporter, source.Name, 0, "The font data is shorter than 4 bytes.");
        }

        return BinaryPrimitives.ReadUInt32BigEndian(start.Span);
    }

    private static void CheckVersion(uint version, DiagnosticsReporter reporter, string? name, long offset)
    {
        switch (version)
        {
            case TrueTypeVersion:
            case AppleTrueTypeVersion:
            case OpenTypeCffVersion:
                return;
            case SfntTag.TrueTypeCollection:
                FontFaults.ThrowUnsupported(reporter, name, offset, "A face of a collection is itself a collection.");
                return;
            case 0x774F4646:
                FontFaults.ThrowUnsupported(reporter, name, offset, "The data is a WOFF font; decode it to an sfnt first.");
                return;
            case 0x774F4632:
                FontFaults.ThrowUnsupported(reporter, name, offset, "The data is a WOFF2 font; decode it to an sfnt first.");
                return;
            default:
                FontFaults.ThrowUnsupported(
                    reporter,
                    name,
                    offset,
                    "The sfnt version 0x" + version.ToString("X8", CultureInfo.InvariantCulture) + " is not supported.");
                return;
        }
    }

    private static int IndexOf(SfntTableRecord[] records, int count, uint tag)
    {
        for (int i = 0; i < count; i++)
        {
            if (records[i].Tag == tag)
            {
                return i;
            }
        }

        return -1;
    }

    private static void ReportOverlaps(SfntTableRecord[] records, TableSource source, int faceIndex, long recordsOffset, DiagnosticsReporter reporter)
    {
        // Sort the non-empty ranges by offset (the index in the low bits makes the order total, so equal offsets keep file order),
        // then every range that starts before the highest end seen so far overlaps an earlier one.
        if (records.Length < 2)
        {
            return;
        }

        ulong[] keys = new ulong[records.Length];
        int count = 0;
        for (int i = 0; i < records.Length; i++)
        {
            if (records[i].Length > 0)
            {
                keys[count] = ((ulong)records[i].Offset << 32) | (uint)i;
                count++;
            }
        }

        Array.Sort(keys, 0, count);
        long highestEnd = 0;
        SfntTableRecord previous = default;
        for (int k = 0; k < count; k++)
        {
            int index = (int)(keys[k] & 0xFFFFFFFF);
            SfntTableRecord current = records[index];
            bool sharesStorage = k > 0 && current.Offset == previous.Offset && current.Length == previous.Length;
            if (k > 0 && current.Offset < highestEnd && !sharesStorage)
            {
                string structure = "face " + faceIndex.ToString(CultureInfo.InvariantCulture) + "/" + current.TagText;
                long recordPosition = recordsOffset + ((long)index * TableRecordLength);
                FontFaults.ReportFault(reporter, source.Name, recordPosition, structure, "The table overlaps another table; it is read as listed.");
            }

            highestEnd = Math.Max(highestEnd, current.End);
            previous = current;
        }
    }
}
