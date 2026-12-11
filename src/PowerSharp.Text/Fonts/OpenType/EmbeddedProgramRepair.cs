// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.OpenType;

/// <summary>
/// The load-time repair of font programs embedded in documents (chapter 12 section 4.1, FR-LYT-031): subset and damaged sfnt programs, as a
/// PDF file embeds them, are made loadable and every fault is reported with PS1202 while loading.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Repair"/> looks at the font once, before a face is opened. It reports each fault with PS1202, naming the table and what
/// was done: a table that is missing (<c>cmap</c>, <c>OS/2</c>, <c>post</c>, <c>name</c>, <c>hhea</c>, <c>hmtx</c>, <c>head</c> and
/// <c>maxp</c> as well), a checksum that does not match, and, for TrueType outlines, every fault of <c>loca</c> and <c>glyf</c> (entries
/// past the end of <c>glyf</c> or out of order, glyphs that are cut off), which the table readers repair and which are found here by
/// reading every glyph once. What the readers cannot default is made here: a missing or unusable <c>head</c>, <c>maxp</c> or
/// <c>cmap</c>, and a missing or unusable <c>hhea</c>, are replaced by tables made from the font (units per em from the CFF
/// <c>FontMatrix</c> or 2048, the bounding box and the glyph count from the outlines, the format of <c>loca</c> from its length, an empty
/// <c>cmap</c>, the line metrics from <c>OS/2</c> or the bounding box). When anything is replaced the font is written anew from its
/// tables, without <c>DSIG</c>, with correct checksums; the faces then read that program, and <see cref="FontFace.GetFontProgram"/>
/// returns it.
/// </para>
/// <para>
/// Only a font without a usable <c>head</c> and without usable outlines is unusable (PS1201). A font that has no outlines at all (no
/// <c>glyf</c> with <c>loca</c>, no <c>CFF </c>, <c>CFF2</c> or bitmap table) is unusable as well, as in any mode, because a face with
/// nothing to draw is no face. The class holds no state and is thread-safe.
/// </para>
/// </remarks>
internal static class EmbeddedProgramRepair
{
    private const int HeadLength = HeadTable.Length;
    private const int HheaLength = HheaTable.Length;
    private const uint VheaTag = 0x76686561;
    private const uint VmtxTag = 0x766D7478;
    private const uint VorgTag = 0x564F5247;
    private const uint Cff2Tag = SfntTag.Cff2;
    private const int DefaultTrueTypeUnitsPerEm = 2048;
    private const int DefaultCffUnitsPerEm = 1000;
    private const int MaxGlyphCount = ushort.MaxValue;
    private const int ShortLocaMaxGlyfLength = 0x1FFFE;

    // The tables a face reads: their checksums are verified here, the others (hinting, signature) are never read.
    private static readonly uint[] s_readTables =
    [
        SfntTag.Head,
        SfntTag.Maxp,
        SfntTag.Hhea,
        SfntTag.Hmtx,
        SfntTag.Os2,
        SfntTag.Post,
        SfntTag.Name,
        SfntTag.Cmap,
        SfntTag.Loca,
        SfntTag.Glyf,
        SfntTag.Cff,
        VheaTag,
        VmtxTag,
        VorgTag,
    ];

    /// <summary>
    /// Repairs an embedded font program and reports its faults (FR-LYT-031). The font must be a single sfnt font; a collection is not repaired.
    /// </summary>
    /// <param name="source">The font data.</param>
    /// <param name="reporter">The reporter that receives PS1202 for each fault.</param>
    /// <returns>
    /// <paramref name="source"/> when nothing had to be replaced; otherwise a source over the font written anew from the repaired tables.
    /// </returns>
    /// <exception cref="CorruptDocumentException">The font has no usable <c>head</c> and no usable outlines, no glyphs, or is damaged beyond repair (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The data is not an sfnt font (PS1201, reported first).</exception>
    public static TableSource Repair(TableSource source, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);
        var directory = SfntDirectory.Open(source, 0, reporter);
        TableSource repaired = new Repairer(directory, reporter).Run() ?? source;
        CheckOutlines(repaired == source ? directory : SfntDirectory.Open(repaired, 0, reporter), reporter);
        return repaired;
    }

    // Reads every glyph of a TrueType face once, so that the faults of loca and glyf are reported now. The faces repeat the reads on
    // first use; the reporter delivers a fault only once.
    private static void CheckOutlines(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        if (!directory.Contains(SfntTag.Glyf) || !directory.Contains(SfntTag.Loca) || !reporter.IsEnabled(DiagnosticDescriptors.FontTableFaultRepairedOrBroken))
        {
            return;
        }

        if (directory.IsCffFlavor && (directory.Contains(SfntTag.Cff) || directory.Contains(Cff2Tag)))
        {
            return;
        }

        HeadTable? head;
        MaxpTable? maxp;
        try
        {
            head = HeadTable.Load(directory, reporter);
            maxp = MaxpTable.Load(directory, reporter);
        }
        catch (CorruptDocumentException)
        {
            return;
        }

        if (head is null || maxp is null || GlyfTable.Load(directory, reporter, head, maxp) is not { } glyf)
        {
            return;
        }

        for (int glyphId = 0; glyphId < glyf.GlyphCount; glyphId++)
        {
            _ = glyf.GetOutline(glyphId);
        }
    }

    private enum OutlineKind
    {
        None,
        TrueType,
        Cff,
        BrokenCff,
        Other,
    }

    private sealed class Repairer
    {
        private readonly SfntDirectory _directory;
        private readonly DiagnosticsReporter _reporter;
        private readonly DiagnosticsReporter _quiet = new(DiagnosticsSinks.Null);
        private readonly SortedDictionary<uint, byte[]> _replacements = [];
        private readonly string? _name;

        private OutlineKind _kind;
        private CffTable? _cff;
        private ReadOnlyMemory<byte> _glyf;
        private ReadOnlyMemory<byte> _loca;
        private (short XMin, short YMin, short XMax, short YMax)? _bounds;

        public Repairer(SfntDirectory directory, DiagnosticsReporter reporter)
        {
            _directory = directory;
            _reporter = reporter;
            _name = directory.Source.Name;
        }

        /// <summary>Repairs the font.</summary>
        /// <returns>The repaired font, or <see langword="null"/> when no table had to be replaced.</returns>
        public TableSource? Run()
        {
            CheckChecksums();
            Classify();

            HeadTable? head = ParseHead();
            bool outlinesUsable = _kind is OutlineKind.TrueType or OutlineKind.Cff or OutlineKind.Other;
            if (head is null && !outlinesUsable)
            {
                FontFaults.ThrowUnusable(_reporter, _name, _directory.DirectoryOffset, "face 0: the face has no usable head table and no usable outlines.");
            }

            bool locaIsLong = head is { HasValidIndexToLocFormat: true } ? head.IndexToLocFormat == 1 : GuessLongLoca();
            MaxpTable? maxp = ParseMaxp();
            int glyphCount = maxp?.GlyphCount ?? DeriveGlyphCount(locaIsLong);
            if (glyphCount is < 1 or > MaxGlyphCount)
            {
                FontFaults.ThrowUnusable(_reporter, _name, _directory.DirectoryOffset, "face 0: the face has no glyphs and no glyph count.");
            }

            int unitsPerEm = head?.UnitsPerEm ?? ChooseUnitsPerEm();
            if (head is null)
            {
                Replace(SfntTag.Head, MakeHead(unitsPerEm, locaIsLong, glyphCount), "The head table is missing or unusable; one is made from the font, with " + unitsPerEm.ToString(CultureInfo.InvariantCulture) + " units per em and the bounds of the glyphs.");
            }

            if (maxp is null)
            {
                Replace(SfntTag.Maxp, MakeMaxp(glyphCount), "The maxp table is missing or unusable; one is made from the glyph count of the outlines (" + glyphCount.ToString(CultureInfo.InvariantCulture) + ").");
            }

            if (!HasUsableCmap(glyphCount))
            {
                Replace(SfntTag.Cmap, new byte[4], "The cmap table is missing or unusable; an empty one is used, so glyphs are found by glyph ID, CID, code or name only.");
            }

            RepairHhea(head, glyphCount, locaIsLong);
            ReportMissing(SfntTag.Os2, "The OS/2 table is missing; its values are defaulted from head and hhea.");
            ReportMissing(SfntTag.Post, "The post table is missing; the italic angle, the underline and the glyph names are defaulted.");
            ReportMissing(SfntTag.Name, "The name table is missing; the face is named 'Unnamed' unless the caller gives a family name.");
            ReportMissing(SfntTag.Hmtx, "The hmtx table is missing; advances come from the charstring widths or the glyph bounds, or from the metric overrides.");

            return _replacements.Count == 0 ? null : Rebuild();
        }

        private void CheckChecksums()
        {
            foreach (uint tag in s_readTables)
            {
                _ = FontRepair.CheckChecksum(_directory, tag, _reporter);
            }
        }

        private void Classify()
        {
            bool hasGlyf = _directory.Contains(SfntTag.Glyf) && _directory.Contains(SfntTag.Loca);
            bool hasCff = _directory.Contains(SfntTag.Cff);
            bool hasCff2 = _directory.Contains(Cff2Tag);
            if (hasGlyf && (!_directory.IsCffFlavor || (!hasCff && !hasCff2)))
            {
                _kind = OutlineKind.TrueType;
                _ = _directory.TryGetTable(SfntTag.Glyf, out _glyf);
                _ = _directory.TryGetTable(SfntTag.Loca, out _loca);
            }
            else if (hasCff)
            {
                _kind = OutlineKind.BrokenCff;
                if (_directory.TryGetTable(SfntTag.Cff, out ReadOnlyMemory<byte> data))
                {
                    try
                    {
                        _cff = CffTable.Parse(data, Quiet(SfntTag.Cff));
                        _kind = OutlineKind.Cff;
                    }
                    catch (CorruptDocumentException)
                    {
                        // The CFF table is unusable; the face keeps its other tables and draws nothing.
                    }
                }
            }
            else if (hasCff2 || _directory.Contains(SfntTag.Make("EBDT")) || _directory.Contains(SfntTag.Make("CBDT")) || _directory.Contains(SfntTag.Make("sbix")) || _directory.Contains(SfntTag.Make("bdat")))
            {
                _kind = OutlineKind.Other;
            }
            else
            {
                _kind = OutlineKind.None;
            }
        }

        private HeadTable? ParseHead()
        {
            if (!_directory.TryGetTable(SfntTag.Head, out ReadOnlyMemory<byte> data))
            {
                return null;
            }

            try
            {
                return HeadTable.Parse(data.Span, Quiet(SfntTag.Head));
            }
            catch (CorruptDocumentException)
            {
                return null;
            }
        }

        private MaxpTable? ParseMaxp()
        {
            if (!_directory.TryGetTable(SfntTag.Maxp, out ReadOnlyMemory<byte> data))
            {
                return null;
            }

            try
            {
                return MaxpTable.Parse(data.Span, Quiet(SfntTag.Maxp));
            }
            catch (CorruptDocumentException)
            {
                return null;
            }
        }

        private bool HasUsableCmap(int glyphCount)
        {
            if (!_directory.TryGetTable(SfntTag.Cmap, out ReadOnlyMemory<byte> data))
            {
                return false;
            }

            try
            {
                _ = CmapTable.Parse(data, glyphCount, Quiet(SfntTag.Cmap));
                return true;
            }
            catch (CorruptDocumentException)
            {
                return false;
            }
        }

        private void RepairHhea(HeadTable? head, int glyphCount, bool locaIsLong)
        {
            if (_directory.TryGetTable(SfntTag.Hhea, out ReadOnlyMemory<byte> existing) && HheaTable.Parse(existing.Span, Quiet(SfntTag.Hhea)) is not null)
            {
                return;
            }

            int ascender;
            int descender;
            int lineGap = 0;
            Os2Table? os2 = null;
            if (_directory.TryGetTable(SfntTag.Os2, out ReadOnlyMemory<byte> os2Data))
            {
                os2 = Os2Table.Parse(os2Data.Span, head?.MacStyle ?? 0, null, Quiet(SfntTag.Os2));
            }

            if (os2 is { IsSynthesized: false } && (os2.TypoAscender != 0 || os2.TypoDescender != 0))
            {
                ascender = os2.TypoAscender;
                descender = os2.TypoDescender;
                lineGap = os2.TypoLineGap;
            }
            else
            {
                (_, short yMin, _, short yMax) = head is { } real && (real.YMax != 0 || real.YMin != 0)
                    ? (real.XMin, real.YMin, real.XMax, real.YMax)
                    : GetBounds(locaIsLong, glyphCount);
                int unitsPerEm = head?.UnitsPerEm ?? ChooseUnitsPerEm();
                ascender = yMax > 0 ? yMax : unitsPerEm * 4 / 5;
                descender = yMin < 0 ? yMin : -(unitsPerEm / 5);
            }

            int metrics = glyphCount;
            if (_directory.TryGetTable(SfntTag.Hmtx, out ReadOnlyMemory<byte> hmtx))
            {
                metrics = GuessMetricCount(hmtx.Length, glyphCount);
            }

            byte[] table = new byte[HheaLength];
            BinaryPrimitives.WriteUInt32BigEndian(table, 0x00010000);
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(4), ClampToShort(ascender));
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(6), ClampToShort(descender));
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(8), ClampToShort(lineGap));
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(18), 1);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(34), (ushort)Math.Clamp(metrics, 1, MaxGlyphCount));
            Replace(SfntTag.Hhea, table, "The hhea table is missing or unusable; one is made from OS/2 or the bounds of the glyphs, so ascent and descent are still known.");
        }

        // numberOfHMetrics from the length of hmtx, which is 4 * n + 2 * (glyphCount - n) bytes for n full records.
        private static int GuessMetricCount(int length, int glyphCount)
        {
            if (length >= 4L * glyphCount)
            {
                return glyphCount;
            }

            long remainder = length - (2L * glyphCount);
            if (remainder >= 2 && (remainder & 1) == 0 && remainder / 2 <= glyphCount)
            {
                return (int)(remainder / 2);
            }

            return Math.Max(length / 4, 1);
        }

        private void ReportMissing(uint tag, string fault)
        {
            if (!_directory.Contains(tag))
            {
                FontFaults.ReportFault(_reporter, _name, null, Structure(tag), fault);
            }
        }

        private void Replace(uint tag, byte[] table, string fault)
        {
            _replacements[tag] = table;
            bool present = _directory.TryGetRecord(tag, out SfntTableRecord record);
            FontFaults.ReportFault(_reporter, _name, present ? record.Offset : null, Structure(tag), fault);
        }

        private static string Structure(uint tag)
        {
            return "face 0/" + SfntTag.ToText(tag).TrimEnd();
        }

        private TableDiagnostics Quiet(uint tag)
        {
            return new TableDiagnostics(_quiet, null, 0, tag, 0);
        }

        private int ChooseUnitsPerEm()
        {
            if (_cff is not null)
            {
                ReadOnlySpan<double> matrix = _cff.FontMatrix;
                if (matrix.Length >= 1 && matrix[0] > 0 && double.IsFinite(matrix[0]))
                {
                    double units = Math.Round(1.0 / matrix[0]);
                    if (units is >= HeadTable.MinUnitsPerEm and <= HeadTable.MaxUnitsPerEm)
                    {
                        return (int)units;
                    }
                }

                return DefaultCffUnitsPerEm;
            }

            return _kind == OutlineKind.TrueType ? DefaultTrueTypeUnitsPerEm : DefaultCffUnitsPerEm;
        }

        private int DeriveGlyphCount(bool locaIsLong)
        {
            switch (_kind)
            {
                case OutlineKind.TrueType:
                    return (_loca.Length / (locaIsLong ? 4 : 2)) - 1;
                case OutlineKind.Cff:
                    return _cff!.GlyphCount;
                default:
                    return 0;
            }
        }

        // The loca format when head cannot say: the format in which the entries rise and stay inside glyf, else the one glyf needs.
        private bool GuessLongLoca()
        {
            if (_kind != OutlineKind.TrueType)
            {
                return false;
            }

            bool longFits = (_loca.Length & 3) == 0 && EntriesAscend(_loca.Span, 4, _glyf.Length);
            bool shortFits = (_loca.Length & 1) == 0 && EntriesAscend(_loca.Span, 2, _glyf.Length);
            if (longFits != shortFits)
            {
                return longFits;
            }

            return _glyf.Length > ShortLocaMaxGlyfLength;
        }

        private static bool EntriesAscend(ReadOnlySpan<byte> loca, int size, long glyfLength)
        {
            int count = loca.Length / size;
            if (count < 2)
            {
                return false;
            }

            long previous = 0;
            for (int i = 0; i < count; i++)
            {
                long entry = size == 4 ? BinaryPrimitives.ReadUInt32BigEndian(loca.Slice(i * 4)) : BinaryPrimitives.ReadUInt16BigEndian(loca.Slice(i * 2)) * 2L;
                if (entry < previous || entry > glyfLength)
                {
                    return false;
                }

                previous = entry;
            }

            return true;
        }

        private (short XMin, short YMin, short XMax, short YMax) GetBounds(bool locaIsLong, int glyphCount)
        {
            if (_bounds is { } known)
            {
                return known;
            }

            int xMin = int.MaxValue;
            int yMin = int.MaxValue;
            int xMax = int.MinValue;
            int yMax = int.MinValue;
            if (_kind == OutlineKind.TrueType)
            {
                var loca = LocaTable.Parse(_loca, locaIsLong ? 1 : 0, glyphCount, _glyf.Length, Quiet(SfntTag.Loca));
                var glyf = GlyfTable.Parse(_glyf, loca, Quiet(SfntTag.Glyf));
                for (int glyphId = 0; glyphId < glyphCount; glyphId++)
                {
                    if (glyf.TryGetHeader(glyphId, out GlyfGlyphHeader header) && header.ContourCount != 0)
                    {
                        xMin = Math.Min(xMin, header.XMin);
                        yMin = Math.Min(yMin, header.YMin);
                        xMax = Math.Max(xMax, header.XMax);
                        yMax = Math.Max(yMax, header.YMax);
                    }
                }
            }
            else if (_cff is not null && _cff.FontBBox.Length >= 4)
            {
                ReadOnlySpan<double> box = _cff.FontBBox;
                if (double.IsFinite(box[0]) && double.IsFinite(box[1]) && double.IsFinite(box[2]) && double.IsFinite(box[3]) && box[0] <= box[2] && box[1] <= box[3])
                {
                    xMin = (int)Math.Floor(box[0]);
                    yMin = (int)Math.Floor(box[1]);
                    xMax = (int)Math.Ceiling(box[2]);
                    yMax = (int)Math.Ceiling(box[3]);
                }
            }

            _bounds = xMin <= xMax && yMin <= yMax
                ? (ClampToShort(xMin), ClampToShort(yMin), ClampToShort(xMax), ClampToShort(yMax))
                : ((short)0, (short)0, (short)0, (short)0);
            return _bounds.Value;
        }

        private byte[] MakeHead(int unitsPerEm, bool locaIsLong, int glyphCount)
        {
            (short xMin, short yMin, short xMax, short yMax) = GetBounds(locaIsLong, glyphCount);
            byte[] table = new byte[HeadLength];
            BinaryPrimitives.WriteUInt32BigEndian(table, 0x00010000);
            BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(12), HeadTable.ExpectedMagicNumber);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(18), (ushort)unitsPerEm);
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(36), xMin);
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(38), yMin);
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(40), xMax);
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(42), yMax);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(46), 8);
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(48), 2);
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(50), (short)(locaIsLong ? 1 : 0));
            return table;
        }

        private byte[] MakeMaxp(int glyphCount)
        {
            if (_kind == OutlineKind.TrueType)
            {
                byte[] full = new byte[MaxpTable.Length10];
                BinaryPrimitives.WriteUInt32BigEndian(full, MaxpTable.Version10);
                BinaryPrimitives.WriteUInt16BigEndian(full.AsSpan(4), (ushort)glyphCount);
                BinaryPrimitives.WriteUInt16BigEndian(full.AsSpan(14), 1);
                return full;
            }

            byte[] table = new byte[MaxpTable.Length05];
            BinaryPrimitives.WriteUInt32BigEndian(table, MaxpTable.Version05);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), (ushort)glyphCount);
            return table;
        }

        private TableSource Rebuild()
        {
            var tables = new List<KeyValuePair<uint, ReadOnlyMemory<byte>>>(_directory.Count + _replacements.Count);
            long total = 0;
            foreach (SfntTableRecord record in _directory.Records)
            {
                if (record.Tag == SfntTag.Dsig || _replacements.ContainsKey(record.Tag))
                {
                    continue;
                }

                total += (record.Length + 3L) & ~3L;
                RequireSize(total, tables.Count + _replacements.Count);
                ReadOnlyMemory<byte> data = _directory.Source.TryGetTable(record, out ReadOnlyMemory<byte> table) ? table : ReadOnlyMemory<byte>.Empty;
                tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(record.Tag, data));
            }

            foreach (KeyValuePair<uint, byte[]> replacement in _replacements)
            {
                total += (replacement.Value.Length + 3L) & ~3L;
                tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(replacement.Key, replacement.Value));
            }

            RequireSize(total, tables.Count);
            return TableSource.FromMemory(FontProgramBuilder.Build(_directory.SfntVersion, tables), _reporter, _name);
        }

        private void RequireSize(long total, int count)
        {
            if (total > TableSource.MaxFileSize || count > SfntDirectory.MaxTables)
            {
                FontFaults.ThrowUnusable(_reporter, _name, null, "The repaired font would be larger than Font.MaxFileSize (512 MiB) or have more than Font.MaxTables (512) tables.");
            }
        }

        private static short ClampToShort(int value)
        {
            return (short)Math.Clamp(value, short.MinValue, short.MaxValue);
        }
    }
}
