// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>
/// The metrics variations table <c>MVAR</c> (OpenType 1.9.1, "MVAR"; chapter 12 section 4.13, FR-LYT-332): value records that give the
/// delta set, in an item variation store, of font-wide values of <c>OS/2</c>, <c>hhea</c>, <c>vhea</c>, <c>post</c> and <c>gasp</c>, each
/// named by a value tag such as <c>hasc</c> (<c>OS/2.sTypoAscender</c>).
/// </summary>
/// <remarks>
/// <para>
/// The records are <c>valueRecordSize</c> bytes apart (at least the 8 bytes of tag, outer and inner index; a larger size leaves room for
/// later fields) and sorted by tag; a value whose tag has no record does not vary. Unknown and private tags are kept and simply never
/// asked for. Records out of order are sorted here (PS1202), so that a binary search still finds them; when a tag repeats, its first
/// record counts.
/// </para>
/// <para>
/// A table that is cut off, has another major version than 1, has records smaller than 8 bytes or records without a usable store is
/// ignored (<see langword="null"/>, PS1202). The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class MvarTable
{
    /// <summary>The tag <c>MVAR</c>.</summary>
    public const uint MvarTag = 0x4D564152;

    /// <summary>The value tag <c>hasc</c>: <c>OS/2.sTypoAscender</c>.</summary>
    public const uint HorizontalAscender = 0x68617363;

    /// <summary>The value tag <c>hdsc</c>: <c>OS/2.sTypoDescender</c>.</summary>
    public const uint HorizontalDescender = 0x68647363;

    /// <summary>The value tag <c>hlgp</c>: <c>OS/2.sTypoLineGap</c>.</summary>
    public const uint HorizontalLineGap = 0x686C6770;

    /// <summary>The value tag <c>hcla</c>: <c>OS/2.usWinAscent</c>.</summary>
    public const uint HorizontalClippingAscent = 0x68636C61;

    /// <summary>The value tag <c>hcld</c>: <c>OS/2.usWinDescent</c>.</summary>
    public const uint HorizontalClippingDescent = 0x68636C64;

    /// <summary>The value tag <c>vasc</c>: <c>vhea.ascent</c>.</summary>
    public const uint VerticalAscender = 0x76617363;

    /// <summary>The value tag <c>vdsc</c>: <c>vhea.descent</c>.</summary>
    public const uint VerticalDescender = 0x76647363;

    /// <summary>The value tag <c>vlgp</c>: <c>vhea.lineGap</c>.</summary>
    public const uint VerticalLineGap = 0x766C6770;

    /// <summary>The value tag <c>xhgt</c>: <c>OS/2.sxHeight</c>.</summary>
    public const uint XHeight = 0x78686774;

    /// <summary>The value tag <c>cpht</c>: <c>OS/2.sCapHeight</c>.</summary>
    public const uint CapHeight = 0x63706874;

    /// <summary>The value tag <c>sbxs</c>: <c>OS/2.ySubscriptXSize</c>.</summary>
    public const uint SubscriptXSize = 0x73627873;

    /// <summary>The value tag <c>sbys</c>: <c>OS/2.ySubscriptYSize</c>.</summary>
    public const uint SubscriptYSize = 0x73627973;

    /// <summary>The value tag <c>sbxo</c>: <c>OS/2.ySubscriptXOffset</c>.</summary>
    public const uint SubscriptXOffset = 0x7362786F;

    /// <summary>The value tag <c>sbyo</c>: <c>OS/2.ySubscriptYOffset</c>.</summary>
    public const uint SubscriptYOffset = 0x7362796F;

    /// <summary>The value tag <c>spxs</c>: <c>OS/2.ySuperscriptXSize</c>.</summary>
    public const uint SuperscriptXSize = 0x73707873;

    /// <summary>The value tag <c>spys</c>: <c>OS/2.ySuperscriptYSize</c>.</summary>
    public const uint SuperscriptYSize = 0x73707973;

    /// <summary>The value tag <c>spxo</c>: <c>OS/2.ySuperscriptXOffset</c>.</summary>
    public const uint SuperscriptXOffset = 0x7370786F;

    /// <summary>The value tag <c>spyo</c>: <c>OS/2.ySuperscriptYOffset</c>.</summary>
    public const uint SuperscriptYOffset = 0x7370796F;

    /// <summary>The value tag <c>strs</c>: <c>OS/2.yStrikeoutSize</c>.</summary>
    public const uint StrikeoutSize = 0x73747273;

    /// <summary>The value tag <c>stro</c>: <c>OS/2.yStrikeoutPosition</c>.</summary>
    public const uint StrikeoutOffset = 0x7374726F;

    /// <summary>The value tag <c>unds</c>: <c>post.underlineThickness</c>.</summary>
    public const uint UnderlineSize = 0x756E6473;

    /// <summary>The value tag <c>undo</c>: <c>post.underlinePosition</c>.</summary>
    public const uint UnderlineOffset = 0x756E646F;

    private const int HeaderLength = 12;
    private const int MinimumRecordSize = 8;

    private readonly ValueRecord[] _records;

    private MvarTable(ItemVariationStore? store, ValueRecord[] records)
    {
        Store = store;
        _records = records;
    }

    /// <summary>Gets the item variation store, or <see langword="null"/> for a table without records.</summary>
    public ItemVariationStore? Store { get; }

    /// <summary>Gets the number of value records.</summary>
    public int RecordCount => _records.Length;

    /// <summary>Reads the <c>MVAR</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static MvarTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, MvarTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it cannot be used (PS1202).</returns>
    public static MvarTable? Parse(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(0, "The MVAR table is shorter than its header and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data.Span);
        int major = reader.ReadUInt16();
        reader.ReadUInt16();
        reader.ReadUInt16();
        int recordSize = reader.ReadUInt16();
        int recordCount = reader.ReadUInt16();
        int storeOffset = reader.ReadUInt16();
        if (major != 1)
        {
            diagnostics.Fault(0, "The MVAR table has a major version other than 1 and is ignored.");
            return null;
        }

        if (recordCount == 0)
        {
            return new MvarTable(null, []);
        }

        if (recordSize < MinimumRecordSize || !reader.CheckCount(recordCount, recordSize))
        {
            diagnostics.Fault(6, "The value records of the MVAR table are too small or cut off, and the table is ignored.");
            return null;
        }

        ItemVariationStore? store = storeOffset == 0 ? null : ItemVariationStore.Parse(data, storeOffset);
        if (store is null)
        {
            diagnostics.Fault(10, "The item variation store of the MVAR table is missing, lies outside the table or is malformed; the table is ignored.");
            return null;
        }

        // recordCount records of recordSize bytes fit in the table, checked above.
        var records = new ValueRecord[recordCount];
        bool sorted = true;
        for (int i = 0; i < recordCount; i++)
        {
            ReadOnlySpan<byte> record = data.Span.Slice(HeaderLength + (i * recordSize), MinimumRecordSize);
            uint tag = (uint)((record[0] << 24) | (record[1] << 16) | (record[2] << 8) | record[3]);
            records[i] = new ValueRecord(tag, (record[4] << 8) | record[5], (record[6] << 8) | record[7], i);
            sorted &= i == 0 || records[i - 1].Tag <= tag;
        }

        if (!sorted)
        {
            diagnostics.Fault(HeaderLength, "The value records of the MVAR table are not in the order of their tags; they are sorted.");
            Array.Sort(records, static (a, b) => a.Tag != b.Tag ? a.Tag.CompareTo(b.Tag) : a.Order.CompareTo(b.Order));
        }

        return new MvarTable(store, records);
    }

    /// <summary>Gets the delta of a font-wide value.</summary>
    /// <param name="tag">The value tag, such as <see cref="XHeight"/>.</param>
    /// <param name="instance">The deltas of <see cref="Store"/> at the instance.</param>
    /// <param name="delta">The unrounded delta in the units of the value; 0 when the value does not vary.</param>
    /// <returns><see langword="true"/> when the table has a record for the tag.</returns>
    public bool TryGetDelta(uint tag, ItemVariationInstance? instance, out double delta)
    {
        delta = 0;
        int low = 0;
        int high = _records.Length - 1;
        int found = -1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            uint current = _records[middle].Tag;
            if (current < tag)
            {
                low = middle + 1;
            }
            else
            {
                if (current == tag)
                {
                    found = middle;
                }

                high = middle - 1;
            }
        }

        if (found < 0)
        {
            return false;
        }

        if (instance is not null)
        {
            delta = instance.GetDelta(_records[found].Outer, _records[found].Inner);
        }

        return true;
    }

    private readonly record struct ValueRecord(uint Tag, int Outer, int Inner, int Order);
}
