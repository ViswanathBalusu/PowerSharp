// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Binary;

/// <summary>
/// Writes the binary form of a display list, PSDL version 1.0 (docs/formats/psdl.md, spec 03 section 8, FR-DLS-080, FR-DLS-082,
/// FR-DLS-083): the form in which display lists are handed to the native rendering core and kept in caches.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> The file is the 16-byte header (magic <c>PSDL</c>, major and minor version, flags, section count), the section table
/// (kind, flags with the required bit, offset and length of each section) and the sections in ascending kind order, each starting at a
/// multiple of 8 bytes and followed by zero padding. Every number is little endian; every section is one array of fixed-stride records.
/// </para>
/// <para>
/// <b>One byte sequence per list.</b> Equal display lists give equal bytes on every platform and in every process: resource tables are
/// written in resource-ID order, the slices that records name (path verbs and points, dashes) in the order of their owners, the strings
/// once each sorted by their UTF-8 bytes, floats as their exact bit patterns (<c>-0</c> stays <c>-0</c>) and every unused byte as 0
/// (docs/formats/psdl.md section 10). Strings are UTF-8; an unpaired UTF-16 surrogate becomes U+FFFD, as <see cref="Encoding.UTF8"/> does.
/// </para>
/// <para>
/// <b>What is written.</b> This version writes the page description, the strings, the paths and the stroke styles of a list, including
/// resources that no command reaches. Commands, paints, images, glyph runs, sub-lists, link targets and structure tags are encoded by
/// the next step of the encoder (task T03.10.03); until then a list that holds one of them cannot be written and the call throws
/// <see cref="NotSupportedException"/> before it writes anything.
/// </para>
/// <para>
/// The writer keeps no state between calls and does not change the list, so any number of threads may write the same list at once.
/// </para>
/// </remarks>
public static class PsdlWriter
{
    // The format version that the writer puts in the header (docs/formats/psdl.md section 11). The major part changes only with an incompatible
    // layout. They are internal: a public const would compile into callers and go stale (FR-CMP-006), and readers find the version in the file.
    internal const ushort MajorVersion = 1;

    internal const ushort MinorVersion = 0;

    /// <summary>Writes the binary form of a display list to a buffer writer.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="output">The destination; the bytes of the file are appended to what it already holds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// The list has commands, paints, images, glyph runs, sub-lists, link targets or structure tags, which this version of the writer does not
    /// encode yet (see the remarks); nothing is written.
    /// </exception>
    /// <exception cref="InvalidOperationException">An array of the list (path points, dashes or string bytes) is too large for the 32-bit counts of the format; nothing is written.</exception>
    public static void Write(DisplayList list, IBufferWriter<byte> output)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(output);
        var file = new FileLayout(list);
        file.Write(output);
    }

    /// <summary>
    /// The distinct strings of a file and the indexes that the fields store (docs/formats/psdl.md sections 3.4, 5.3 and section 10 rule 6):
    /// strings are compared by their UTF-8 bytes and sorted by them in ascending unsigned byte order, so the table depends only on which
    /// strings the file uses, not on the order in which the encoder meets them.
    /// </summary>
    internal sealed class StringTable
    {
        private readonly Dictionary<string, byte[]> _utf8 = new(StringComparer.Ordinal);
        private Dictionary<string, uint>? _indexes;
        private byte[][] _strings = [];

        /// <summary>Gets the number of distinct strings; valid only after <see cref="Freeze"/>.</summary>
        internal int Count => _strings.Length;

        /// <summary>Gets the total number of UTF-8 bytes of the distinct strings; valid only after <see cref="Freeze"/>.</summary>
        internal long ByteCount { get; private set; }

        /// <summary>Gets the UTF-8 bytes of the distinct strings in table order; valid only after <see cref="Freeze"/>.</summary>
        internal ReadOnlySpan<byte[]> Strings => _strings;

        /// <summary>Records that a field refers to a string.</summary>
        /// <param name="value">The string.</param>
        internal void Add(string value)
        {
            if (_indexes is not null)
            {
                throw new InvalidOperationException("The string table is frozen.");
            }

            if (!_utf8.ContainsKey(value))
            {
                _utf8.Add(value, Encoding.UTF8.GetBytes(value));
            }
        }

        /// <summary>Records a string when it is present.</summary>
        /// <param name="value">The string, or <see langword="null"/> for a field that is NONE.</param>
        internal void AddOptional(string? value)
        {
            if (value is not null)
            {
                Add(value);
            }
        }

        /// <summary>Sorts the distinct UTF-8 byte sequences and numbers them; no string can be added afterwards.</summary>
        internal void Freeze()
        {
            var sorted = new List<byte[]>(_utf8.Values);
            sorted.Sort(static (a, b) => a.AsSpan().SequenceCompareTo(b));

            // Two .NET strings can have the same UTF-8 bytes (each unpaired surrogate becomes U+FFFD), so equal neighbours are merged.
            var distinct = new List<byte[]>(sorted.Count);
            long byteCount = 0;
            foreach (byte[] bytes in sorted)
            {
                if (distinct.Count == 0 || !distinct[^1].AsSpan().SequenceEqual(bytes))
                {
                    distinct.Add(bytes);
                    byteCount += bytes.Length;
                }
            }

            if (byteCount > uint.MaxValue)
            {
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"The strings of the display list have {byteCount} UTF-8 bytes; the binary format holds at most {uint.MaxValue}."));
            }

            _strings = distinct.ToArray();
            ByteCount = byteCount;
            var indexes = new Dictionary<string, uint>(_utf8.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> entry in _utf8)
            {
                indexes.Add(entry.Key, Find(entry.Value));
            }

            _indexes = indexes;
        }

        /// <summary>Gets the index that a field stores for a string recorded with <see cref="Add"/>.</summary>
        /// <param name="value">The string.</param>
        /// <returns>Its index in <c>STRING_INDEX</c>.</returns>
        internal uint IndexOf(string value)
        {
            Dictionary<string, uint> indexes = _indexes ?? throw new InvalidOperationException("The string table is not frozen yet.");
            return indexes[value];
        }

        /// <summary>Gets the index that a field stores for an optional string.</summary>
        /// <param name="value">The string, or <see langword="null"/>.</param>
        /// <returns>Its index, or NONE (<c>0xFFFFFFFF</c>) for <see langword="null"/>.</returns>
        internal uint IndexOrNone(string? value)
        {
            return value is null ? PsdlSectionWriter.None : IndexOf(value);
        }

        private uint Find(byte[] bytes)
        {
            int low = 0;
            int high = _strings.Length - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                int order = _strings[middle].AsSpan().SequenceCompareTo(bytes);
                if (order == 0)
                {
                    return (uint)middle;
                }

                if (order < 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            throw new InvalidOperationException("A string of the display list is missing from the string table.");
        }
    }

    // One section of the file: its kind and its array header. The body is written by FileLayout.WriteBody.
    private readonly record struct Section(PsdlSectionKind Kind, uint Count, uint Stride)
    {
        // Kinds 1 to 23 are required, 24 to 29 optional (docs/formats/psdl.md section 4).
        public bool Required => Kind <= PsdlSectionKind.Elements;

        public ulong Length => PsdlSectionWriter.ArrayHeaderLength + ((ulong)Count * Stride);
    }

    // The plan of one file: everything whose size must be known before the section table can be written, gathered in one walk of the
    // list, then the bytes in one pass.
    private sealed class FileLayout
    {
        private const uint PageStride = 56;
        private const uint StringIndexStride = 8;
        private const uint PathStride = 16;
        private const uint PointStride = 8;
        private const uint StrokeStride = 24;
        private const uint DashStride = 4;

        private readonly DisplayList _list;
        private readonly StringTable _strings = new();
        private readonly List<Section> _sections = [];

        // The geometry whose verbs and points fill PATH_VERBS and PATH_POINTS, in tiling order: the paths of the list in PathId order,
        // followed (from T03.10.03) by the embedded glyph outlines.
        private readonly List<Path> _geometry = [];
        private readonly int _pathCount;
        private readonly uint _verbCount;
        private readonly uint _pointCount;
        private readonly uint _dashCount;

        internal FileLayout(DisplayList list)
        {
            _list = list;
            RejectWhatIsNotEncodedYet(list);

            PageInfo info = list.Info;
            _strings.Add(info.Label);
            _strings.AddOptional(info.Language);
            _strings.AddOptional(info.SourceElementRef);
            _strings.Freeze();

            _geometry.AddRange(list.Resources.Paths.AsSpan());
            _pathCount = _geometry.Count;
            long verbs = 0;
            long points = 0;
            foreach (Path path in _geometry)
            {
                verbs += path.VerbCount;
                points += path.PointCount;
            }

            long dashes = 0;
            foreach (StrokeStyle stroke in list.Resources.Strokes.AsSpan())
            {
                dashes += stroke.DashArray.Length;
            }

            _verbCount = ToCount(verbs, "path verbs");
            _pointCount = ToCount(points, "path points");
            _dashCount = ToCount(dashes, "dash entries");

            // Ascending kind order; a section without records is left out, except PAGE (docs/formats/psdl.md section 10 rule 2).
            _sections.Add(new Section(PsdlSectionKind.Page, 1, PageStride));
            AddIfNotEmpty(PsdlSectionKind.StringIndex, (uint)_strings.Count, StringIndexStride);
            AddIfNotEmpty(PsdlSectionKind.StringBytes, (uint)_strings.ByteCount, 1);
            AddIfNotEmpty(PsdlSectionKind.Paths, (uint)_pathCount, PathStride);
            AddIfNotEmpty(PsdlSectionKind.PathVerbs, _verbCount, 1);
            AddIfNotEmpty(PsdlSectionKind.PathPoints, _pointCount, PointStride);
            AddIfNotEmpty(PsdlSectionKind.Strokes, (uint)list.Resources.StrokeCount, StrokeStride);
            AddIfNotEmpty(PsdlSectionKind.Dashes, _dashCount, DashStride);
        }

        internal void Write(IBufferWriter<byte> output)
        {
            var writer = new PsdlSectionWriter(output);

            // Header (docs/formats/psdl.md section 2.1).
            writer.WriteBytes("PSDL"u8);
            writer.WriteU16(MajorVersion);
            writer.WriteU16(MinorVersion);
            writer.WriteU32(0);
            writer.WriteU32((uint)_sections.Count);

            // Section table (section 2.2). The first section follows the table; each next one starts at the end of the previous one
            // rounded up to a multiple of 8 (section 2.3 rule 6).
            ulong offset = PsdlSectionWriter.HeaderLength + ((ulong)PsdlSectionWriter.TableEntryLength * (ulong)_sections.Count);
            foreach (Section section in _sections)
            {
                writer.WriteU32((uint)section.Kind);
                writer.WriteU32(section.Required ? 1u : 0u);
                writer.WriteU64(offset);
                writer.WriteU64(section.Length);
                offset = (ulong)PsdlSectionWriter.Align((long)(offset + section.Length));
            }

            foreach (Section section in _sections)
            {
                long start = writer.Position;
                writer.WriteArrayHeader(section.Count, section.Stride);
                WriteBody(ref writer, section.Kind);
                if ((ulong)(writer.Position - start) != section.Length)
                {
                    throw new InvalidOperationException(
                        string.Create(CultureInfo.InvariantCulture, $"The encoder wrote {writer.Position - start} bytes for section {section.Kind}, whose table entry states {section.Length}."));
                }

                writer.PadToAlignment();
            }

            writer.Flush();
        }

        private static void RejectWhatIsNotEncodedYet(DisplayList list)
        {
            string? what =
                list.CommandCount != 0 ? "commands" :
                list.Resources.PaintCount != 0 ? "paints" :
                list.Resources.ImageCount != 0 ? "images" :
                list.Resources.GlyphRunCount != 0 ? "glyph runs" :
                list.Resources.SubListCount != 0 ? "sub-lists" :
                list.Resources.LinkCount != 0 ? "link targets" :
                list.Resources.TagCount != 0 ? "structure tags" :
                null;
            if (what is not null)
            {
                throw new NotSupportedException(
                    "The binary form of commands, paints, images, glyph runs, sub-lists, link targets and structure tags is written by the next step of the encoder (task T03.10.03); this display list has "
                    + what + ".");
            }
        }

        private static uint ToCount(long count, string what)
        {
            if (count > uint.MaxValue)
            {
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"The display list has {count} {what}; the binary format holds at most {uint.MaxValue}."));
            }

            return (uint)count;
        }

        private void AddIfNotEmpty(PsdlSectionKind kind, uint count, uint stride)
        {
            if (count != 0)
            {
                _sections.Add(new Section(kind, count, stride));
            }
        }

        private void WriteBody(ref PsdlSectionWriter writer, PsdlSectionKind kind)
        {
            switch (kind)
            {
                case PsdlSectionKind.Page:
                    WritePage(ref writer);
                    break;
                case PsdlSectionKind.StringIndex:
                    WriteStringIndex(ref writer);
                    break;
                case PsdlSectionKind.StringBytes:
                    foreach (byte[] bytes in _strings.Strings)
                    {
                        writer.WriteBytes(bytes);
                    }

                    break;
                case PsdlSectionKind.Paths:
                    WritePaths(ref writer);
                    break;
                case PsdlSectionKind.PathVerbs:
                    foreach (Path path in _geometry)
                    {
                        // PathVerb is one byte wide and its values are the verb bytes of the format (docs/formats/psdl.md section 5.4).
                        foreach (PathVerb verb in path.Verbs)
                        {
                            writer.WriteU8((byte)verb);
                        }
                    }

                    break;
                case PsdlSectionKind.PathPoints:
                    foreach (Path path in _geometry)
                    {
                        foreach (Vector2 point in path.Points)
                        {
                            writer.WriteF32(point.X);
                            writer.WriteF32(point.Y);
                        }
                    }

                    break;
                case PsdlSectionKind.Strokes:
                    WriteStrokes(ref writer);
                    break;
                case PsdlSectionKind.Dashes:
                    foreach (StrokeStyle stroke in _list.Resources.Strokes.AsSpan())
                    {
                        foreach (float dash in stroke.DashArray)
                        {
                            writer.WriteF32(dash);
                        }
                    }

                    break;
                default:
                    throw new InvalidOperationException(
                        string.Create(CultureInfo.InvariantCulture, $"The encoder has no writer for section kind {kind}."));
            }
        }

        // PAGE, one record of 56 bytes (docs/formats/psdl.md section 5.1).
        private void WritePage(ref PsdlSectionWriter writer)
        {
            PageInfo info = _list.Info;
            writer.WriteF32(_list.PageSize.Width);
            writer.WriteF32(_list.PageSize.Height);
            if (_list.Background is ColorF background)
            {
                writer.WriteF32(background.R);
                writer.WriteF32(background.G);
                writer.WriteF32(background.B);
                writer.WriteF32(background.A);
            }
            else
            {
                writer.WriteZeros(16);
            }

            writer.WriteBool(_list.Background.HasValue);
            writer.WriteU8((byte)info.Kind);
            writer.WriteU16(0);
            writer.WriteU32((uint)info.Index);
            writer.WriteU32(_strings.IndexOf(info.Label));
            writer.WriteU32(_strings.IndexOrNone(info.Language));
            writer.WriteU32(_strings.IndexOrNone(info.SourceElementRef));

            // The command stream is written from T03.10.03; a list that this version accepts has no commands.
            writer.WriteU32(0);
            writer.WriteU32(0);
            writer.WriteU32(0);
        }

        // STRING_INDEX: offset and length of each string in STRING_BYTES (section 5.3). The strings are back to back in table order, so
        // the empty string, which sorts first, has offset 0.
        private void WriteStringIndex(ref PsdlSectionWriter writer)
        {
            uint offset = 0;
            foreach (byte[] bytes in _strings.Strings)
            {
                writer.WriteU32(offset);
                writer.WriteU32((uint)bytes.Length);
                offset += (uint)bytes.Length;
            }
        }

        // PATHS: the verb and point ranges of each path in PathId order; the ranges tile PATH_VERBS and PATH_POINTS (sections 3.2 and 5.4).
        private void WritePaths(ref PsdlSectionWriter writer)
        {
            uint verbFirst = 0;
            uint pointFirst = 0;
            for (int i = 0; i < _pathCount; i++)
            {
                Path path = _geometry[i];
                writer.WriteU32(verbFirst);
                writer.WriteU32((uint)path.VerbCount);
                writer.WriteU32(pointFirst);
                writer.WriteU32((uint)path.PointCount);
                verbFirst += (uint)path.VerbCount;
                pointFirst += (uint)path.PointCount;
            }
        }

        // STROKES: one record of 24 bytes per stroke style in StrokeId order; the dash ranges tile DASHES (section 5.5).
        private void WriteStrokes(ref PsdlSectionWriter writer)
        {
            uint dashFirst = 0;
            foreach (StrokeStyle stroke in _list.Resources.Strokes.AsSpan())
            {
                uint dashCount = (uint)stroke.DashArray.Length;
                writer.WriteF32(stroke.Width);
                writer.WriteF32(stroke.MiterLimit);
                writer.WriteF32(stroke.DashOffset);
                writer.WriteU32(dashFirst);
                writer.WriteU32(dashCount);
                writer.WriteU8((byte)stroke.Cap);
                writer.WriteU8((byte)stroke.Join);
                writer.WriteBool(stroke.CapsOnDashes);
                writer.WriteU8(0);
                dashFirst += dashCount;
            }
        }
    }
}
