// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The vertical origin table <c>VORG</c> (OpenType 1.9.1, "VORG"; chapter 12 section 4.1, FR-LYT-016): the y coordinate of the
/// vertical origin of the glyphs of a font with CFF outlines. A glyph without an entry has <see cref="DefaultVertOriginY"/>.
/// </summary>
/// <remarks>
/// <para>
/// The table keeps its bytes and answers by binary search over the records, so that parsing allocates nothing. A table shorter than
/// its 8-byte header or of another major version than 1 is ignored (<see langword="null"/>, PS1202). A record count that does not fit
/// is cut to the records that are there, and the records are cut at the first one whose glyph index does not increase (the search
/// needs ascending glyph indexes); each is one PS1202. The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class VorgTable
{
    /// <summary>The tag <c>VORG</c>.</summary>
    public const uint Tag = 0x564F5247;

    /// <summary>The length of the header in bytes.</summary>
    public const int HeaderLength = 8;

    private const int RecordLength = 4;

    private readonly ReadOnlyMemory<byte> _records;

    private VorgTable(int minorVersion, short defaultVertOriginY, ReadOnlyMemory<byte> records)
    {
        MinorVersion = minorVersion;
        DefaultVertOriginY = defaultVertOriginY;
        _records = records;
    }

    /// <summary>Gets the minor version as read; 0 in every published version.</summary>
    public int MinorVersion { get; }

    /// <summary>Gets the vertical origin y of the glyphs that have no record, in font units.</summary>
    public short DefaultVertOriginY { get; }

    /// <summary>Gets the number of glyphs with a record of their own, after repairs.</summary>
    public int RecordCount => _records.Length / RecordLength;

    /// <summary>Reads the <c>VORG</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static VorgTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, Tag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202).</returns>
    public static VorgTable? Parse(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics)
    {
        ReadOnlySpan<byte> span = data.Span;
        if (span.Length < HeaderLength)
        {
            diagnostics.Fault(0, "The VORG table is shorter than its 8-byte header and is ignored.");
            return null;
        }

        int major = BinaryPrimitives.ReadUInt16BigEndian(span);
        if (major != 1)
        {
            diagnostics.Fault(0, "The VORG major version " + major.ToString(CultureInfo.InvariantCulture) + " is not supported; the table is ignored.");
            return null;
        }

        int minor = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(2));
        short defaultY = BinaryPrimitives.ReadInt16BigEndian(span.Slice(4));
        int count = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(6));
        int available = (span.Length - HeaderLength) / RecordLength;
        if (count > available)
        {
            diagnostics.Fault(span.Length, "The VORG table is shorter than its record count; the records that are missing are dropped.");
            count = available;
        }

        int previous = -1;
        for (int i = 0; i < count; i++)
        {
            int glyph = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(HeaderLength + (i * RecordLength)));
            if (glyph <= previous)
            {
                diagnostics.Fault(HeaderLength + (i * RecordLength), "The VORG records are not in ascending glyph order; the records from here on are dropped.");
                count = i;
                break;
            }

            previous = glyph;
        }

        return new VorgTable(minor, defaultY, data.Slice(HeaderLength, count * RecordLength));
    }

    /// <summary>Gets the vertical origin y of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The value of the glyph's record, or <see cref="DefaultVertOriginY"/> when it has none.</returns>
    public short GetVertOriginY(int glyphId)
    {
        return TryGetVertOriginY(glyphId, out short value) ? value : DefaultVertOriginY;
    }

    /// <summary>Gets the vertical origin y of a glyph when it has a record of its own.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="value">The vertical origin y in font units.</param>
    /// <returns><see langword="true"/> when the glyph has a record.</returns>
    public bool TryGetVertOriginY(int glyphId, out short value)
    {
        value = 0;
        if ((uint)glyphId > ushort.MaxValue)
        {
            return false;
        }

        ReadOnlySpan<byte> records = _records.Span;
        int low = 0;
        int high = records.Length / RecordLength - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            ReadOnlySpan<byte> record = records.Slice(middle * RecordLength, RecordLength);
            int glyph = BinaryPrimitives.ReadUInt16BigEndian(record);
            if (glyph == glyphId)
            {
                value = BinaryPrimitives.ReadInt16BigEndian(record.Slice(2));
                return true;
            }

            if (glyph < glyphId)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return false;
    }
}
