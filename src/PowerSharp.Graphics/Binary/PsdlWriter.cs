// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Binary;

/// <summary>
/// Writes the binary form of a display list, PSDL version 1.0 or 1.1 (docs/formats/psdl.md, spec 03 section 8, FR-DLS-080, FR-DLS-082,
/// FR-DLS-083, FR-DLS-084): the form in which display lists are handed to the native rendering core and kept in caches.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> The file is the 16-byte header (magic <c>PSDL</c>, major and minor version, flags, section count), the section table
/// (kind, flags with the required bit, offset and length of each section) and the sections in ascending kind order, each starting at a
/// multiple of 8 bytes and followed by zero padding. Every number is little endian; every section is one array of fixed-stride records.
/// </para>
/// <para>
/// <b>One byte sequence per list.</b> Equal display lists give equal bytes on every platform and in every process: resource tables are
/// written in resource-ID order, the slices that records name (path verbs and points, dashes, gradient stops, glyphs, layer effects,
/// associated content) in the order of their owners, image effects depth first, the strings once each sorted by their UTF-8 bytes, floats
/// as their exact bit patterns (<c>-0</c> stays <c>-0</c>) and every unused byte as 0 (docs/formats/psdl.md section 10). Strings are UTF-8;
/// an unpaired UTF-16 surrogate becomes U+FFFD, as <see cref="Encoding.UTF8"/> does.
/// </para>
/// <para>
/// <b>What is written.</b> The page description, the command streams of the page and of every sub-list (opcode byte plus payload), and every
/// resource of the list, including resources that no command reaches: paths, strokes, paints with their gradient stops, images with their
/// effect chains and handles, glyph runs, layers with their effect stacks and soft masks, structure tags with their associated content, link targets,
/// element annotations and, when the list has them, the command bounds. Glyph runs are stored the way the native side draws them: an outline
/// path per distinct (face, glyph) in em units, shared by every glyph that uses it, and a matrix per glyph from
/// <see cref="GlyphRunGeometry.GetGlyphTransforms(GlyphRun)"/> (the outlines have the synthetic bold of the run applied and the matrices its oblique skew); the optional glyph-run information keeps the face identity, glyph IDs,
/// positions, clusters and source text for a managed decoder. Images are stored as handles of an <see cref="ImageHandleTable"/>, never as
/// pixels.
/// </para>
/// <para>
/// <b>Minor versions.</b> The writer puts the lowest minor version that holds what it writes in the header (docs/formats/psdl.md section
/// 11): 0 for a list that uses nothing newer, so its bytes are those of version 1.0, and 1 for a list with a sweep gradient (paint kind 7)
/// or a layer whose composite operator is not source-over (the <c>composite</c> byte of a 44-byte <c>LAYERS</c> record, FR-DLS-087), and 2 for a
/// list with a screen tip of a link or a header scope, a span or a list numbering of a structure tag.
/// </para>
/// <para>
/// The writer keeps no state between calls and does not change the list, so any number of threads may write the same list at once.
/// </para>
/// </remarks>
public static class PsdlWriter
{
    // The format version (docs/formats/psdl.md section 11). The major part changes only with an incompatible layout. MinorVersion is the newest
    // minor version that the writer and the reader know; the writer puts the lowest one that holds the list into the header, so a list without
    // the additions of minor version 1 is written as version 1.0. They are internal: a public const would compile into callers and go stale
    // (FR-CMP-006), and readers find the version in the file.
    internal const ushort MajorVersion = 1;

    internal const ushort MinorVersion = 2;

    // The minor version that adds sweep gradients (PAINTS kind 7) and the composite operator of a layer (LAYERS byte 40, stride 44); task
    // T03.14.05, FR-DLS-087.
    internal const ushort SweepAndCompositeMinorVersion = 1;

    // The minor version that adds the screen tip of a link (LINKS byte 16, stride 20) and the table and list attributes of a structure tag (TAGS
    // bytes 48 to 59, stride 60).
    internal const ushort TipAndTableMinorVersion = 2;

    /// <summary>Writes the binary form of a display list to a buffer writer, with the default options.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="output">The destination; the bytes of the file are appended to what it already holds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An array of the list is too large for the 32-bit counts of the format, or a resource-table entry is not of the type that its table
    /// holds (an image entry that is not an <see cref="ImageResource"/>, a glyph-run entry that is not a <see cref="GlyphRun"/>, a tag entry
    /// that is not a <see cref="StructureTag"/>); nothing is written.
    /// </exception>
    public static void Write(DisplayList list, IBufferWriter<byte> output)
    {
        Write(list, output, PsdlWriteOptions.Default);
    }

    /// <summary>Writes the binary form of a display list to a buffer writer.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="output">The destination; the bytes of the file are appended to what it already holds.</param>
    /// <param name="options">The image handles to store and whether the glyph-run information is written.</param>
    /// <exception cref="ArgumentNullException"><paramref name="list"/>, <paramref name="output"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The image handle table of <paramref name="options"/> was created for another display list.</exception>
    /// <exception cref="InvalidOperationException">
    /// An array of the list is too large for the 32-bit counts of the format, or a resource-table entry is not of the type that its table
    /// holds; nothing is written.
    /// </exception>
    public static void Write(DisplayList list, IBufferWriter<byte> output, PsdlWriteOptions options)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (options.ImageHandles is { } handles && !ReferenceEquals(handles.List, list))
        {
            throw new ArgumentException("The image handle table was created for another display list; create one with ImageHandleTable.Create for this list.", nameof(options));
        }

        var file = new FileLayout(list, options);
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

    // An IMAGE_EFFECTS record in file order: the effect and, for an AlphaModulate record, the position of its nested chain.
    private readonly record struct ImageEffectEntry(ImageEffect Effect, uint NestedFirst);

    // The key of a deduplicated glyph outline (docs/formats/psdl.md section 5.8): the face identity, the glyph ID and the bits of the synthetic
    // bold width of the run, which the stored outline has already applied.
    private readonly record struct OutlineKey(FontFaceIdentity Face, uint GlyphId, uint BoldWidthBits);

    // The plan of one file: everything whose size must be known before the section table can be written, gathered in one walk of the
    // list, then the bytes in one pass.
    private sealed class FileLayout
    {
        private const uint PageStride = 56;
        private const uint SubListStride = 12;
        private const uint StringIndexStride = 8;
        private const uint PathStride = 16;
        private const uint PointStride = 8;
        private const uint StrokeStride = 24;
        private const uint DashStride = 4;
        private const uint PaintStride = 80;
        private const uint StopStride = 20;
        private const uint ImageStride = 128;
        private const uint ImageEffectStride = 48;
        private const uint OutlineStride = 24;
        private const uint RunStride = 24;
        private const uint GlyphStride = 32;
        private const uint LayerStrideMinor0 = 40;
        private const uint LayerStrideMinor1 = 44;
        private const uint EffectStride = 56;
        private const uint MaskStride = 288;
        private const uint LinkStrideMinor0 = 16;
        private const uint LinkStrideMinor2 = 20;
        private const uint TagStrideMinor0 = 48;
        private const uint TagStrideMinor2 = 60;
        private const uint ElementStride = 4;
        private const uint BoundsStride = 16;
        private const uint RunInfoStride = 72;
        private const uint GlyphInfoStride = 24;
        private const uint RunTextStride = 2;
        private const uint ContentStride = 16;

        private readonly DisplayList _list;
        private readonly ImageHandleTable? _handles;
        private readonly bool _includeRunInfo;
        private readonly StringTable _strings = new();
        private readonly List<Section> _sections = [];

        // The command streams: the page, then the sub-lists in SubListId order.
        private readonly SubList[] _subLists;
        private readonly uint[] _subListBytes;
        private readonly uint _pageBytes;
        private readonly uint _commandBytes;

        // The records that the encoder numbers itself, in stream order (section 5.9 and 5.10).
        private readonly List<LayerParams> _layers = [];
        private readonly List<string> _elementRefs = [];

        // The typed resource tables.
        private readonly Paint[] _paints;
        private readonly ImageResource[] _images;
        private readonly GlyphRun[] _runs;
        private readonly LinkTarget[] _links;
        private readonly StructureTag[] _tags;

        // The geometry whose verbs and points fill PATH_VERBS and PATH_POINTS, in tiling order: the paths of the list in PathId order,
        // followed by the embedded glyph outlines in outline order.
        private readonly List<Path> _geometry = [];
        private readonly int _pathCount;
        private readonly long _pathVerbCount;
        private readonly long _pathPointCount;

        // Image effects laid out depth first, and the first record of the top-level chain of each image.
        private readonly List<ImageEffectEntry> _imageEffects = [];
        private readonly uint[] _imageEffectFirst;

        // Glyphs in GlyphRunId order and visual order: the outline record and the matrix of each.
        private readonly Dictionary<OutlineKey, int> _outlineIndexes = [];
        private readonly List<uint> _glyphOutlines = [];
        private readonly List<Matrix3x2> _glyphMatrices = [];

        private readonly uint _verbCount;
        private readonly uint _pointCount;
        private readonly uint _dashCount;
        private readonly uint _stopCount;
        private readonly uint _effectCount;
        private readonly uint _maskCount;
        private readonly uint _glyphCount;
        private readonly uint _runTextLength;
        private readonly uint _contentCount;
        private readonly uint _contentByteCount;

        // The minor version of the file: the lowest that holds the list (docs/formats/psdl.md section 11).
        private readonly ushort _minor;

        internal FileLayout(DisplayList list, PsdlWriteOptions options)
        {
            _list = list;
            _handles = options.ImageHandles;
            _includeRunInfo = options.IncludeGlyphRunInfo;

            _paints = TypedPaints(list);
            _images = Typed<ImageResource>(list.Resources.Images.AsSpan(), "image", nameof(ImageResource));
            _runs = Typed<GlyphRun>(list.Resources.GlyphRuns.AsSpan(), "glyph-run", nameof(GlyphRun));
            _links = Typed<LinkTarget>(list.Resources.Links.AsSpan(), "link target", nameof(LinkTarget));
            _tags = Typed<StructureTag>(list.Resources.Tags.AsSpan(), "structure tag", nameof(StructureTag));

            // Command streams (sections 5.1 and 5.2), and the layers and element refs they number, in stream order.
            _subLists = list.Resources.SubLists.AsSpan().ToArray();
            _subListBytes = new uint[_subLists.Length];
            _pageBytes = ToCount(PsdlCommandWriter.MeasureStream(list.Commands), "bytes of page commands");
            long commandBytes = _pageBytes;
            CollectNumbered(list.Commands, list.Payloads);
            for (int i = 0; i < _subLists.Length; i++)
            {
                SubList subList = _subLists[i];
                _subListBytes[i] = ToCount(PsdlCommandWriter.MeasureStream(subList.Commands), "bytes of sub-list commands");
                commandBytes += _subListBytes[i];
                CollectNumbered(subList.Commands, subList.Payloads);
            }

            _commandBytes = ToCount(commandBytes, "bytes of commands");

            CollectStrings(list);

            // Paths first, then the glyph outlines (section 5.4 and 5.8).
            _geometry.AddRange(list.Resources.Paths.AsSpan());
            _pathCount = _geometry.Count;
            foreach (Path path in _geometry)
            {
                _pathVerbCount += path.VerbCount;
                _pathPointCount += path.PointCount;
            }

            long verbs = _pathVerbCount;
            long points = _pathPointCount;
            long runText = 0;
            foreach (GlyphRun run in _runs)
            {
                // The matrices carry the oblique skew of the run; the stored outlines carry its bold width (section 5.8).
                Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run, run.SyntheticStyle);
                ReadOnlySpan<uint> glyphIds = run.GlyphIds;
                FontFaceIdentity face = run.Face.Identity;
                float boldWidth = run.SyntheticStyle.BoldWidth;
                uint boldBits = BitConverter.SingleToUInt32Bits(boldWidth);
                for (int i = 0; i < glyphIds.Length; i++)
                {
                    var key = new OutlineKey(face, glyphIds[i], boldBits);
                    if (!_outlineIndexes.TryGetValue(key, out int outline))
                    {
                        Path path = SyntheticStyle.EmboldenOutline(run.Face.GetOutline(glyphIds[i]), boldWidth);
                        outline = _geometry.Count - _pathCount;
                        _outlineIndexes.Add(key, outline);
                        _geometry.Add(path);
                        verbs += path.VerbCount;
                        points += path.PointCount;
                    }

                    _glyphOutlines.Add((uint)outline);
                    _glyphMatrices.Add(matrices[i]);
                }

                runText += run.SourceText.Length;
            }

            _verbCount = ToCount(verbs, "path verbs");
            _pointCount = ToCount(points, "path points");
            _glyphCount = ToCount(_glyphOutlines.Count, "glyphs");
            _runTextLength = _includeRunInfo ? ToCount(runText, "UTF-16 code units of glyph-run text") : 0;

            long dashes = 0;
            foreach (StrokeStyle stroke in list.Resources.Strokes.AsSpan())
            {
                dashes += stroke.DashArray.Length;
            }

            _dashCount = ToCount(dashes, "dash entries");

            long stops = 0;
            foreach (Paint paint in _paints)
            {
                stops += StopsOf(paint)?.Count ?? 0;
            }

            _stopCount = ToCount(stops, "gradient stops");

            _imageEffectFirst = new uint[_images.Length];
            for (int i = 0; i < _images.Length; i++)
            {
                _imageEffectFirst[i] = (uint)_imageEffects.Count;
                LayOutImageEffects(_images[i].Effects);
            }

            long effects = 0;
            int masks = 0;
            foreach (LayerParams layer in _layers)
            {
                effects += layer.Effects?.Count ?? 0;
                masks += layer.Mask is null ? 0 : 1;
            }

            _effectCount = ToCount(effects, "layer effects");
            _maskCount = (uint)masks;

            long contentItems = 0;
            long contentBytes = 0;
            foreach (StructureTag tag in _tags)
            {
                contentItems += tag.AssociatedContent.Length;
                contentBytes += tag.AssociatedContentBytes;
            }

            _contentCount = ToCount(contentItems, "associated content items");
            _contentByteCount = ToCount(contentBytes, "bytes of associated content");
            _minor = UsesMinorVersion2(_links, _tags) ? TipAndTableMinorVersion
                : UsesMinorVersion1(_paints, _layers) ? SweepAndCompositeMinorVersion : (ushort)0;

            // Ascending kind order; a section without records is left out, except PAGE (docs/formats/psdl.md section 10 rule 2).
            _sections.Add(new Section(PsdlSectionKind.Page, 1, PageStride));
            AddIfNotEmpty(PsdlSectionKind.Commands, _commandBytes, 1);
            AddIfNotEmpty(PsdlSectionKind.SubLists, (uint)_subLists.Length, SubListStride);
            AddIfNotEmpty(PsdlSectionKind.StringIndex, (uint)_strings.Count, StringIndexStride);
            AddIfNotEmpty(PsdlSectionKind.StringBytes, (uint)_strings.ByteCount, 1);
            AddIfNotEmpty(PsdlSectionKind.Paths, (uint)_pathCount, PathStride);
            AddIfNotEmpty(PsdlSectionKind.PathVerbs, _verbCount, 1);
            AddIfNotEmpty(PsdlSectionKind.PathPoints, _pointCount, PointStride);
            AddIfNotEmpty(PsdlSectionKind.Strokes, (uint)list.Resources.StrokeCount, StrokeStride);
            AddIfNotEmpty(PsdlSectionKind.Dashes, _dashCount, DashStride);
            AddIfNotEmpty(PsdlSectionKind.Paints, (uint)_paints.Length, PaintStride);
            AddIfNotEmpty(PsdlSectionKind.GradientStops, _stopCount, StopStride);
            AddIfNotEmpty(PsdlSectionKind.Images, (uint)_images.Length, ImageStride);
            AddIfNotEmpty(PsdlSectionKind.ImageEffects, ToCount(_imageEffects.Count, "image effects"), ImageEffectStride);
            AddIfNotEmpty(PsdlSectionKind.GlyphOutlines, (uint)_outlineIndexes.Count, OutlineStride);
            AddIfNotEmpty(PsdlSectionKind.GlyphRuns, (uint)_runs.Length, RunStride);
            AddIfNotEmpty(PsdlSectionKind.Glyphs, _glyphCount, GlyphStride);
            AddIfNotEmpty(PsdlSectionKind.Layers, ToCount(_layers.Count, "layers"), _minor == 0 ? LayerStrideMinor0 : LayerStrideMinor1);
            AddIfNotEmpty(PsdlSectionKind.Effects, _effectCount, EffectStride);
            AddIfNotEmpty(PsdlSectionKind.Masks, _maskCount, MaskStride);
            AddIfNotEmpty(PsdlSectionKind.Links, (uint)_links.Length, _minor < TipAndTableMinorVersion ? LinkStrideMinor0 : LinkStrideMinor2);
            AddIfNotEmpty(PsdlSectionKind.Tags, (uint)_tags.Length, _minor < TipAndTableMinorVersion ? TagStrideMinor0 : TagStrideMinor2);
            AddIfNotEmpty(PsdlSectionKind.Elements, ToCount(_elementRefs.Count, "element annotations"), ElementStride);
            AddIfNotEmpty(PsdlSectionKind.Bounds, (uint)list.CommandBounds.Length, BoundsStride);
            if (_includeRunInfo)
            {
                AddIfNotEmpty(PsdlSectionKind.RunInfo, (uint)_runs.Length, RunInfoStride);
                AddIfNotEmpty(PsdlSectionKind.GlyphInfo, _glyphCount, GlyphInfoStride);
                AddIfNotEmpty(PsdlSectionKind.RunText, _runTextLength, RunTextStride);
            }

            AddIfNotEmpty(PsdlSectionKind.AssociatedContent, _contentCount, ContentStride);
            AddIfNotEmpty(PsdlSectionKind.ContentBytes, _contentByteCount, 1);
        }

        internal void Write(IBufferWriter<byte> output)
        {
            var writer = new PsdlSectionWriter(output);

            // Header (docs/formats/psdl.md section 2.1).
            writer.WriteBytes("PSDL"u8);
            writer.WriteU16(MajorVersion);
            writer.WriteU16(_minor);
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

        private static Paint[] TypedPaints(DisplayList list)
        {
            Paint[] paints = list.Resources.Paints.AsSpan().ToArray();
            foreach (Paint paint in paints)
            {
                switch (paint)
                {
                    case SolidPaint or LinearGradientPaint or RadialGradientPaint or RectGradientPaint or ShapeGradientPaint or PatternPaint or ImagePaint or SweepGradientPaint:
                        break;
                    default:
                        throw new NotSupportedException(
                            string.Create(CultureInfo.InvariantCulture, $"The binary format has no paint record for the paint type {paint.GetType().Name}."));
                }
            }

            return paints;
        }

        private static T[] Typed<T>(ReadOnlySpan<object> entries, string what, string typeName)
            where T : class
        {
            var typed = new T[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                typed[i] = entries[i] as T ?? throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"The {what} table holds entry {i}, which is not a {typeName}, so it has no binary form."));
            }

            return typed;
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

        private static GradientStops? StopsOf(Paint paint)
        {
            return paint switch
            {
                LinearGradientPaint linear => linear.Stops,
                RadialGradientPaint radial => radial.Stops,
                RectGradientPaint rect => rect.Stops,
                ShapeGradientPaint shape => shape.Stops,
                SweepGradientPaint sweep => sweep.Stops,
                _ => null,
            };
        }

        // Whether the list needs minor version 2: a screen tip, or an attribute of a table cell or a list.
        private static bool UsesMinorVersion2(LinkTarget[] links, StructureTag[] tags)
        {
            return Array.Exists(links, static link => link.ScreenTip is not null) || Array.Exists(tags, static tag => tag.HasTableOrListAttributes);
        }

        // Whether the list needs minor version 1 (docs/formats/psdl.md section 11): a sweep gradient, or a layer whose composite operator is not
        // the default. Anything else is written as version 1.0, byte for byte as before minor version 1 existed.
        private static bool UsesMinorVersion1(Paint[] paints, List<LayerParams> layers)
        {
            foreach (Paint paint in paints)
            {
                if (paint is SweepGradientPaint)
                {
                    return true;
                }
            }

            foreach (LayerParams layer in layers)
            {
                if (layer.Composite != CompositeOperator.SourceOver)
                {
                    return true;
                }
            }

            return false;
        }

        // The numeric value of the ImageEffectKind enumeration of docs/formats/psdl.md section 3.3; the library has no such enumeration,
        // so the values are the order of the image effect records in that table.
        private static byte ImageEffectKindOf(ImageEffect effect)
        {
            return effect switch
            {
                AlphaBiLevelEffect => 0,
                AlphaCeilingEffect => 1,
                AlphaFloorEffect => 2,
                AlphaInverseEffect => 3,
                AlphaModulateEffect => 4,
                AlphaModulateFixedEffect => 5,
                AlphaReplaceEffect => 6,
                BiLevelEffect => 7,
                BlurImageEffect => 8,
                ColorChangeEffect => 9,
                ColorReplaceEffect => 10,
                DuotoneEffect => 11,
                FillOverlayImageEffect => 12,
                GrayscaleEffect => 13,
                HslEffect => 14,
                LuminanceEffect => 15,
                TintEffect => 16,
                _ => throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"The binary format has no image effect record for {effect.GetType().Name}.")),
            };
        }

        private static void Put(Span<float> parameters, int at, ColorF color)
        {
            parameters[at] = color.R;
            parameters[at + 1] = color.G;
            parameters[at + 2] = color.B;
            parameters[at + 3] = color.A;
        }

        private static void Put(Span<float> parameters, int at, RectangleF rect)
        {
            parameters[at] = rect.X;
            parameters[at + 1] = rect.Y;
            parameters[at + 2] = rect.Width;
            parameters[at + 3] = rect.Height;
        }

        // The layers and element refs of one stream, in the order its PushLayer and BeginElement commands come.
        private void CollectNumbered(ReadOnlySpan<Command> commands, CommandPayloads payloads)
        {
            foreach (Command command in commands)
            {
                if (command.Opcode == Opcode.PushLayer)
                {
                    _layers.Add(command.AsPushLayer(payloads).Parameters);
                }
                else if (command.Opcode == Opcode.BeginElement)
                {
                    _elementRefs.Add(command.AsBeginElement(payloads).ElementRef);
                }
            }
        }

        // Every string that a field of the file refers to (docs/formats/psdl.md section 7).
        private void CollectStrings(DisplayList list)
        {
            PageInfo info = list.Info;
            _strings.Add(info.Label);
            _strings.AddOptional(info.Language);
            _strings.AddOptional(info.SourceElementRef);
            foreach (string elementRef in _elementRefs)
            {
                _strings.Add(elementRef);
            }

            foreach (LinkTarget link in _links)
            {
                _strings.AddOptional(link.Uri);
                _strings.AddOptional(link.EmailAddress);
                _strings.AddOptional(link.EmailSubject);
                _strings.AddOptional(link.ScreenTip);
            }

            foreach (StructureTag tag in _tags)
            {
                _strings.AddOptional(tag.AlternateText);
                _strings.AddOptional(tag.ActualText);
                _strings.AddOptional(tag.Language);
                _strings.AddOptional(tag.Title);
                foreach (AssociatedContent item in tag.AssociatedContent)
                {
                    _strings.Add(item.MediaType);
                    _strings.AddOptional(item.Name);
                }
            }

            if (_includeRunInfo)
            {
                foreach (GlyphRun run in _runs)
                {
                    _strings.Add(run.Face.Identity.Family);
                    _strings.AddOptional(run.Language);
                }
            }

            _strings.Freeze();
        }

        // Image effects depth first (docs/formats/psdl.md section 5.7): the records of a chain back to back, then the nested chain of each
        // of its AlphaModulate records in order, each followed by its own nested chains.
        private void LayOutImageEffects(ImageEffectChain chain)
        {
            int start = _imageEffects.Count;
            ReadOnlySpan<ImageEffect> effects = chain.AsSpan();
            foreach (ImageEffect effect in effects)
            {
                _imageEffects.Add(new ImageEffectEntry(effect, 0));
            }

            for (int i = 0; i < effects.Length; i++)
            {
                if (effects[i] is AlphaModulateEffect modulate)
                {
                    _imageEffects[start + i] = new ImageEffectEntry(modulate, (uint)_imageEffects.Count);
                    LayOutImageEffects(modulate.Content);
                }
            }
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
                case PsdlSectionKind.Commands:
                    WriteCommands(ref writer);
                    break;
                case PsdlSectionKind.SubLists:
                    WriteSubLists(ref writer);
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
                case PsdlSectionKind.Paints:
                    WritePaints(ref writer);
                    break;
                case PsdlSectionKind.GradientStops:
                    foreach (Paint paint in _paints)
                    {
                        if (StopsOf(paint) is { } stops)
                        {
                            foreach (GradientStop stop in stops.AsSpan())
                            {
                                writer.WriteF32(stop.Offset);
                                writer.WriteColor(stop.Color);
                            }
                        }
                    }

                    break;
                case PsdlSectionKind.Images:
                    WriteImages(ref writer);
                    break;
                case PsdlSectionKind.ImageEffects:
                    foreach (ImageEffectEntry entry in _imageEffects)
                    {
                        WriteImageEffect(ref writer, entry);
                    }

                    break;
                case PsdlSectionKind.GlyphOutlines:
                    WriteGlyphOutlines(ref writer);
                    break;
                case PsdlSectionKind.GlyphRuns:
                    WriteGlyphRuns(ref writer);
                    break;
                case PsdlSectionKind.Glyphs:
                    WriteGlyphs(ref writer);
                    break;
                case PsdlSectionKind.Layers:
                    WriteLayers(ref writer);
                    break;
                case PsdlSectionKind.Effects:
                    foreach (LayerParams layer in _layers)
                    {
                        if (layer.Effects is { } stack)
                        {
                            foreach (Effect effect in stack.AsSpan())
                            {
                                WriteEffect(ref writer, effect);
                            }
                        }
                    }

                    break;
                case PsdlSectionKind.Masks:
                    foreach (LayerParams layer in _layers)
                    {
                        if (layer.Mask is { } mask)
                        {
                            WriteMask(ref writer, mask);
                        }
                    }

                    break;
                case PsdlSectionKind.Links:
                    WriteLinks(ref writer);
                    break;
                case PsdlSectionKind.Tags:
                    WriteTags(ref writer);
                    break;
                case PsdlSectionKind.Elements:
                    foreach (string elementRef in _elementRefs)
                    {
                        writer.WriteU32(_strings.IndexOf(elementRef));
                    }

                    break;
                case PsdlSectionKind.Bounds:
                    foreach (RectangleF bounds in _list.CommandBounds)
                    {
                        writer.WriteRect(bounds);
                    }

                    break;
                case PsdlSectionKind.RunInfo:
                    WriteRunInfo(ref writer);
                    break;
                case PsdlSectionKind.GlyphInfo:
                    WriteGlyphInfo(ref writer);
                    break;
                case PsdlSectionKind.RunText:
                    foreach (GlyphRun run in _runs)
                    {
                        foreach (char c in run.SourceText)
                        {
                            writer.WriteU16(c);
                        }
                    }

                    break;
                case PsdlSectionKind.AssociatedContent:
                    WriteAssociatedContent(ref writer);
                    break;
                case PsdlSectionKind.ContentBytes:
                    foreach (StructureTag tag in _tags)
                    {
                        foreach (AssociatedContent item in tag.AssociatedContent)
                        {
                            writer.WriteBytes(item.Bytes.Span);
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
                writer.WriteColor(background);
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
            writer.WriteU32((uint)_list.CommandCount);
            writer.WriteU32(_pageBytes);
            writer.WriteU32(0);
        }

        // COMMANDS: the page stream, then the stream of every sub-list in SubListId order (section 5.2 and 6). PushLayer and BeginElement
        // take the LAYERS and ELEMENTS records in the same order in which CollectNumbered listed them.
        private void WriteCommands(ref PsdlSectionWriter writer)
        {
            uint nextLayer = 0;
            uint nextElement = 0;
            PsdlCommandWriter.WriteStream(ref writer, _list.Commands, _list.Payloads, ref nextLayer, ref nextElement);
            foreach (SubList subList in _subLists)
            {
                PsdlCommandWriter.WriteStream(ref writer, subList.Commands, subList.Payloads, ref nextLayer, ref nextElement);
            }
        }

        // SUBLISTS: offset, command count and byte length of each sub-list stream; the streams tile COMMANDS after the page stream.
        private void WriteSubLists(ref PsdlSectionWriter writer)
        {
            uint offset = _pageBytes;
            for (int i = 0; i < _subLists.Length; i++)
            {
                writer.WriteU32(offset);
                writer.WriteU32((uint)_subLists[i].CommandCount);
                writer.WriteU32(_subListBytes[i]);
                offset += _subListBytes[i];
            }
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

        // PAINTS: one record of 80 bytes per paint in PaintId order; the stop ranges of the gradients tile GRADIENT_STOPS (section 5.6).
        private void WritePaints(ref PsdlSectionWriter writer)
        {
            uint stopFirst = 0;
            foreach (Paint paint in _paints)
            {
                WritePaint(ref writer, paint, ref stopFirst);
            }
        }

        private static void WritePaint(ref PsdlSectionWriter writer, Paint paint, ref uint stopFirst)
        {
            Span<float> geometry = stackalloc float[8];
            geometry.Clear();
            byte extend = 0;
            byte space = 0;
            byte alpha = 0;
            byte tileMode = 0;
            byte alignment = 0;
            byte tileSource = 0;
            uint reference = 0;
            Matrix3x2 transform = default;
            switch (paint)
            {
                case SolidPaint solid:
                    Put(geometry, 0, solid.Color);
                    break;
                case LinearGradientPaint linear:
                    geometry[0] = linear.Start.X;
                    geometry[1] = linear.Start.Y;
                    geometry[2] = linear.End.X;
                    geometry[3] = linear.End.Y;
                    extend = (byte)linear.Extend;
                    space = (byte)linear.Space;
                    alpha = (byte)linear.AlphaInterpolation;
                    transform = linear.Transform;
                    break;
                case RadialGradientPaint radial:
                    geometry[0] = radial.FocalCenter.X;
                    geometry[1] = radial.FocalCenter.Y;
                    geometry[2] = radial.Center.X;
                    geometry[3] = radial.Center.Y;
                    geometry[4] = radial.FocalRadius;
                    geometry[5] = radial.Radius;
                    extend = (byte)radial.Extend;
                    space = (byte)radial.Space;
                    alpha = (byte)radial.AlphaInterpolation;
                    transform = radial.Transform;
                    break;
                case RectGradientPaint rect:
                    Put(geometry, 0, rect.Focus);
                    Put(geometry, 4, rect.Bounds);
                    space = (byte)rect.Space;
                    alpha = (byte)rect.AlphaInterpolation;
                    transform = rect.Transform;
                    break;
                case ShapeGradientPaint shape:
                    reference = (uint)shape.Boundary.Index;
                    Put(geometry, 0, shape.Focus);
                    space = (byte)shape.Space;
                    alpha = (byte)shape.AlphaInterpolation;
                    transform = shape.Transform;
                    break;
                case PatternPaint pattern:
                    if (pattern.TileSubList is { } tile)
                    {
                        reference = (uint)tile.Index;
                    }
                    else
                    {
                        tileSource = 1;
                        reference = (uint)pattern.TileImage.GetValueOrDefault().Index;
                    }

                    Put(geometry, 0, pattern.TileRect);
                    transform = pattern.Transform;
                    break;
                case ImagePaint image:
                    reference = (uint)image.Image.Index;
                    geometry[0] = image.ScaleX;
                    geometry[1] = image.ScaleY;
                    tileMode = (byte)image.TileMode;
                    alignment = (byte)image.Alignment;
                    transform = image.Transform;
                    break;
                case SweepGradientPaint sweep:
                    // Minor version 1: g0, g1 the center; g2 the start angle; g3 the end angle, in radians as the paint holds them.
                    geometry[0] = sweep.Center.X;
                    geometry[1] = sweep.Center.Y;
                    geometry[2] = sweep.StartAngle;
                    geometry[3] = sweep.EndAngle;
                    extend = (byte)sweep.Extend;
                    space = (byte)sweep.Space;
                    alpha = (byte)sweep.AlphaInterpolation;
                    transform = sweep.Transform;
                    break;
                default:
                    throw new InvalidOperationException(
                        string.Create(CultureInfo.InvariantCulture, $"The binary format has no paint record for {paint.GetType().Name}."));
            }

            uint stopCount = (uint)(StopsOf(paint)?.Count ?? 0);
            writer.WriteU8((byte)paint.Kind);
            writer.WriteU8(extend);
            writer.WriteU8(space);
            writer.WriteU8(alpha);
            writer.WriteU8(tileMode);
            writer.WriteU8(alignment);
            writer.WriteU8(tileSource);
            writer.WriteU8(0);
            writer.WriteU32(stopCount == 0 ? 0 : stopFirst);
            writer.WriteU32(stopCount);
            writer.WriteU32(reference);
            writer.WriteU32(0);
            writer.WriteMatrix(transform);
            foreach (float value in geometry)
            {
                writer.WriteF32(value);
            }

            stopFirst += stopCount;
        }

        // IMAGES: one record of 128 bytes per image in ImageId order (section 5.7).
        private void WriteImages(ref PsdlSectionWriter writer)
        {
            for (int i = 0; i < _images.Length; i++)
            {
                ImageResource image = _images[i];
                var id = new ImageId(i);
                writer.WriteU8((byte)image.Format);
                writer.WriteU8((byte)image.ColorSpace);
                writer.WriteBool(image.IsVector);
                writer.WriteBool(image.IccProfile.HasValue);
                writer.WriteU32(_handles?.GetHandle(id) ?? (uint)i);
                writer.WriteU32((uint)image.PixelSize.Width);
                writer.WriteU32((uint)image.PixelSize.Height);
                writer.WriteF32(image.DpiX);
                writer.WriteF32(image.DpiY);
                writer.WriteRect(image.Crop);
                writer.WriteU32(_imageEffectFirst[i]);
                writer.WriteU32((uint)image.Effects.Count);
                if (image.VectorContent is { } content)
                {
                    SizeF size = image.VectorSize.GetValueOrDefault();
                    writer.WriteU32((uint)content.Index);
                    writer.WriteF32(size.Width);
                    writer.WriteF32(size.Height);
                }
                else
                {
                    writer.WriteU32(PsdlSectionWriter.None);
                    writer.WriteU32(0);
                    writer.WriteU32(0);
                }

                writer.WriteU32(0);
                writer.WriteBlob(image.Source);
                if (image.IccProfile is { } icc)
                {
                    writer.WriteBlob(icc);
                }
                else
                {
                    writer.WriteZeros(32);
                }
            }
        }

        // IMAGE_EFFECTS: one record of 48 bytes (section 5.7).
        private static void WriteImageEffect(ref PsdlSectionWriter writer, ImageEffectEntry entry)
        {
            Span<float> parameters = stackalloc float[8];
            parameters.Clear();
            bool flag = false;
            byte blend = 0;
            uint reference = 0;
            uint nestedCount = 0;
            switch (entry.Effect)
            {
                case AlphaBiLevelEffect alphaBiLevel:
                    parameters[0] = alphaBiLevel.Threshold;
                    break;
                case AlphaCeilingEffect or AlphaFloorEffect or GrayscaleEffect:
                    break;
                case AlphaInverseEffect inverse:
                    if (inverse.Color is { } color)
                    {
                        flag = true;
                        Put(parameters, 0, color);
                    }

                    break;
                case AlphaModulateEffect modulate:
                    reference = entry.NestedFirst;
                    nestedCount = (uint)modulate.Content.Count;
                    break;
                case AlphaModulateFixedEffect fixedAmount:
                    parameters[0] = fixedAmount.Amount;
                    break;
                case AlphaReplaceEffect replace:
                    parameters[0] = replace.Alpha;
                    break;
                case BiLevelEffect biLevel:
                    parameters[0] = biLevel.Threshold;
                    break;
                case BlurImageEffect blur:
                    parameters[0] = blur.Radius;
                    flag = blur.Grow;
                    break;
                case ColorChangeEffect change:
                    Put(parameters, 0, change.From);
                    Put(parameters, 4, change.To);
                    flag = change.UseAlpha;
                    break;
                case ColorReplaceEffect replaceColor:
                    Put(parameters, 0, replaceColor.Color);
                    break;
                case DuotoneEffect duotone:
                    Put(parameters, 0, duotone.Color1);
                    Put(parameters, 4, duotone.Color2);
                    break;
                case FillOverlayImageEffect overlay:
                    reference = (uint)overlay.Paint.Index;
                    blend = (byte)overlay.Blend;
                    break;
                case HslEffect hsl:
                    reference = (uint)hsl.Hue.Units;
                    parameters[0] = hsl.Saturation;
                    parameters[1] = hsl.Luminance;
                    break;
                case LuminanceEffect luminance:
                    parameters[0] = luminance.Brightness;
                    parameters[1] = luminance.Contrast;
                    break;
                case TintEffect tint:
                    reference = (uint)tint.Hue.Units;
                    parameters[0] = tint.Amount;
                    break;
                default:
                    throw new InvalidOperationException(
                        string.Create(CultureInfo.InvariantCulture, $"The binary format has no image effect record for {entry.Effect.GetType().Name}."));
            }

            writer.WriteU8(ImageEffectKindOf(entry.Effect));
            writer.WriteBool(flag);
            writer.WriteU8(0);
            writer.WriteU8(blend);
            writer.WriteU32(reference);
            writer.WriteU32(nestedCount);
            foreach (float value in parameters)
            {
                writer.WriteF32(value);
            }

            writer.WriteU32(0);
        }

        // GLYPH_OUTLINES: one record of 24 bytes per distinct outline, all embedded; their ranges follow those of the paths (section 5.8).
        private void WriteGlyphOutlines(ref PsdlSectionWriter writer)
        {
            uint verbFirst = (uint)_pathVerbCount;
            uint pointFirst = (uint)_pathPointCount;
            for (int i = _pathCount; i < _geometry.Count; i++)
            {
                Path outline = _geometry[i];
                writer.WriteU32(1);
                writer.WriteU32(verbFirst);
                writer.WriteU32((uint)outline.VerbCount);
                writer.WriteU32(pointFirst);
                writer.WriteU32((uint)outline.PointCount);
                writer.WriteU32(0);
                verbFirst += (uint)outline.VerbCount;
                pointFirst += (uint)outline.PointCount;
            }
        }

        // GLYPH_RUNS: one record of 24 bytes per run in GlyphRunId order; the glyph ranges tile GLYPHS (section 5.8). The bold width and
        // the oblique angle are those of the run's synthetic style; the outlines and the matrices have already applied them.
        private void WriteGlyphRuns(ref PsdlSectionWriter writer)
        {
            uint glyphFirst = 0;
            foreach (GlyphRun run in _runs)
            {
                writer.WriteU32(glyphFirst);
                writer.WriteU32((uint)run.GlyphCount);
                writer.WriteF32(run.EmSize);
                writer.WriteF32(run.SyntheticStyle.BoldWidth);
                writer.WriteF32(run.SyntheticStyle.ObliqueAngle);
                writer.WriteU8((byte)run.Orientation);
                writer.WriteZeros(3);
                glyphFirst += (uint)run.GlyphCount;
            }
        }

        // GLYPHS: one record of 32 bytes per glyph: the outline record, the matrix from em units to page space and the form (section 5.8).
        private void WriteGlyphs(ref PsdlSectionWriter writer)
        {
            int glyph = 0;
            foreach (GlyphRun run in _runs)
            {
                foreach (VerticalGlyphForm form in run.GlyphForms)
                {
                    writer.WriteU32(_glyphOutlines[glyph]);
                    writer.WriteMatrix(_glyphMatrices[glyph]);
                    writer.WriteU8((byte)form);
                    writer.WriteZeros(3);
                    glyph++;
                }
            }
        }

        // LAYERS: one record per PushLayer command in stream order, of 40 bytes in a file of minor version 0 and of 44 bytes, the last four
        // being the composite operator and three reserved bytes, in a file of minor version 1; the effect ranges tile EFFECTS and the masks
        // are numbered in layer order (section 5.9).
        private void WriteLayers(ref PsdlSectionWriter writer)
        {
            uint effectFirst = 0;
            uint mask = 0;
            foreach (LayerParams layer in _layers)
            {
                uint effectCount = (uint)(layer.Effects?.Count ?? 0);
                writer.WriteF32(layer.Opacity);
                writer.WriteU8((byte)layer.Blend);
                writer.WriteBool(layer.Isolated);
                writer.WriteBool(layer.Bounds.HasValue);
                writer.WriteU8(0);
                writer.WriteU32(layer.ClipPathId is { } clip ? (uint)clip.Index : PsdlSectionWriter.None);
                writer.WriteU32(layer.Mask is null ? PsdlSectionWriter.None : mask++);
                writer.WriteU32(effectFirst);
                writer.WriteU32(effectCount);
                if (layer.Bounds is { } bounds)
                {
                    writer.WriteRect(bounds);
                }
                else
                {
                    writer.WriteZeros(16);
                }

                if (_minor != 0)
                {
                    writer.WriteU8((byte)layer.Composite);
                    writer.WriteZeros(3);
                }

                effectFirst += effectCount;
            }
        }

        // EFFECTS: one record of 56 bytes per layer effect (section 5.9).
        private static void WriteEffect(ref PsdlSectionWriter writer, Effect effect)
        {
            Span<float> parameters = stackalloc float[12];
            parameters.Clear();
            byte alignment = 0;
            bool flag = false;
            byte blend = 0;
            uint reference = 0;
            switch (effect)
            {
                case OuterShadowEffect shadow:
                    Put(parameters, 0, shadow.Color);
                    parameters[4] = shadow.BlurRadius;
                    parameters[5] = shadow.Distance;
                    parameters[6] = shadow.Direction;
                    parameters[7] = shadow.ScaleX;
                    parameters[8] = shadow.ScaleY;
                    parameters[9] = shadow.SkewX;
                    parameters[10] = shadow.SkewY;
                    alignment = (byte)shadow.Alignment;
                    flag = shadow.RotateWithShape;
                    break;
                case InnerShadowEffect inner:
                    Put(parameters, 0, inner.Color);
                    parameters[4] = inner.BlurRadius;
                    parameters[5] = inner.Distance;
                    parameters[6] = inner.Direction;
                    break;
                case GlowEffect glow:
                    Put(parameters, 0, glow.Color);
                    parameters[4] = glow.Radius;
                    break;
                case SoftEdgeEffect softEdge:
                    parameters[0] = softEdge.Radius;
                    break;
                case ReflectionEffect reflection:
                    parameters[0] = reflection.BlurRadius;
                    parameters[1] = reflection.StartOpacity;
                    parameters[2] = reflection.EndOpacity;
                    parameters[3] = reflection.StartPosition;
                    parameters[4] = reflection.EndPosition;
                    parameters[5] = reflection.Distance;
                    parameters[6] = reflection.Direction;
                    parameters[7] = reflection.FadeDirection;
                    parameters[8] = reflection.ScaleX;
                    parameters[9] = reflection.ScaleY;
                    parameters[10] = reflection.SkewX;
                    parameters[11] = reflection.SkewY;
                    alignment = (byte)reflection.Alignment;
                    flag = reflection.RotateWithShape;
                    break;
                case BlurEffect blur:
                    parameters[0] = blur.Radius;
                    flag = blur.GrowBounds;
                    break;
                case FillOverlayEffect overlay:
                    reference = (uint)overlay.Paint.Index;
                    blend = (byte)overlay.Blend;
                    break;
                default:
                    throw new InvalidOperationException(
                        string.Create(CultureInfo.InvariantCulture, $"The binary format has no layer effect record for {effect.GetType().Name}."));
            }

            writer.WriteU8((byte)effect.Kind);
            writer.WriteU8(alignment);
            writer.WriteBool(flag);
            writer.WriteU8(blend);
            writer.WriteU32(reference);
            foreach (float value in parameters)
            {
                writer.WriteF32(value);
            }
        }

        // MASKS: one record of 288 bytes per layer that has a soft mask (section 5.9).
        private static void WriteMask(ref PsdlSectionWriter writer, SoftMask mask)
        {
            writer.WriteU8((byte)mask.Kind);
            writer.WriteBool(mask.HasTransferTable);
            writer.WriteU16(0);
            writer.WriteU32((uint)mask.SubList.Index);
            if (mask.Kind == SoftMaskKind.Luminosity && mask.BackdropColor is { } backdrop)
            {
                writer.WriteColor(backdrop);
            }
            else
            {
                writer.WriteZeros(16);
            }

            writer.WriteZeros(8);
            if (mask.HasTransferTable)
            {
                writer.WriteBytes(mask.TransferTable);
            }
            else
            {
                writer.WriteZeros(SoftMask.TransferTableLength);
            }
        }

        // LINKS: one record per link target in LinkId order (section 5.10). The screen tip is a string index plus 1, so that 0 means none.
        private void WriteLinks(ref PsdlSectionWriter writer)
        {
            foreach (LinkTarget link in _links)
            {
                writer.WriteU8((byte)link.Kind);
                writer.WriteU8((byte)link.Action.GetValueOrDefault());
                writer.WriteU16(0);
                writer.WriteU32(link.Kind switch
                {
                    LinkTargetKind.Uri => _strings.IndexOf(link.Uri!),
                    LinkTargetKind.Email => _strings.IndexOf(link.EmailAddress!),
                    _ => (uint)link.PageIndex.GetValueOrDefault(),
                });
                writer.WriteU32(link.Kind == LinkTargetKind.Email ? _strings.IndexOrNone(link.EmailSubject) : 0);
                writer.WriteU32(0);
                if (_minor >= TipAndTableMinorVersion)
                {
                    writer.WriteU32(link.ScreenTip is { } tip ? _strings.IndexOf(tip) + 1 : 0);
                }
            }
        }

        // TAGS: one record of 48 bytes, 60 since minor version 2, per structure tag in TagId order; the associated content ranges tile ASSOCIATED_CONTENT (section 5.10).
        private void WriteTags(ref PsdlSectionWriter writer)
        {
            uint contentFirst = 0;
            foreach (StructureTag tag in _tags)
            {
                ushort flags = (ushort)((tag.BoundingBox.HasValue ? 1 : 0) | (tag.ReadingOrder.HasValue ? 2 : 0));
                uint contentCount = (uint)tag.AssociatedContent.Length;
                writer.WriteU8((byte)tag.Role);
                writer.WriteU8(0);
                writer.WriteU16(flags);
                writer.WriteU32(_strings.IndexOrNone(tag.AlternateText));
                writer.WriteU32(_strings.IndexOrNone(tag.ActualText));
                writer.WriteU32(_strings.IndexOrNone(tag.Language));
                writer.WriteU32(_strings.IndexOrNone(tag.Title));
                if (tag.BoundingBox is { } box)
                {
                    writer.WriteRect(box);
                }
                else
                {
                    writer.WriteZeros(16);
                }

                writer.WriteU32((uint)tag.ReadingOrder.GetValueOrDefault());
                writer.WriteU32(contentFirst);
                writer.WriteU32(contentCount);
                contentFirst += contentCount;
                if (_minor >= TipAndTableMinorVersion)
                {
                    // 0 means that an attribute is not given.
                    writer.WriteU8(tag.HeaderScope is { } scope ? (byte)(scope + 1) : (byte)0);
                    writer.WriteU8(tag.ListNumbering is { } numbering ? (byte)(numbering + 1) : (byte)0);
                    writer.WriteU16(0);
                    writer.WriteU32((uint)tag.RowSpan.GetValueOrDefault());
                    writer.WriteU32((uint)tag.ColumnSpan.GetValueOrDefault());
                }
            }
        }

        // ASSOCIATED_CONTENT: one record of 16 bytes per item, in tag order; the byte ranges tile CONTENT_BYTES (section 5.10).
        private void WriteAssociatedContent(ref PsdlSectionWriter writer)
        {
            uint byteFirst = 0;
            foreach (StructureTag tag in _tags)
            {
                foreach (AssociatedContent item in tag.AssociatedContent)
                {
                    uint length = (uint)item.Bytes.Length;
                    writer.WriteU32(_strings.IndexOf(item.MediaType));
                    writer.WriteU32(_strings.IndexOrNone(item.Name));
                    writer.WriteU32(byteFirst);
                    writer.WriteU32(length);
                    byteFirst += length;
                }
            }
        }

        // RUN_INFO: one record of 72 bytes per run in GlyphRunId order; the text ranges tile RUN_TEXT (section 5.12).
        private void WriteRunInfo(ref PsdlSectionWriter writer)
        {
            uint textFirst = 0;
            foreach (GlyphRun run in _runs)
            {
                FontFaceIdentity face = run.Face.Identity;
                uint textLength = (uint)run.SourceText.Length;
                writer.WriteU32(_strings.IndexOf(face.Family));
                writer.WriteU32((uint)face.Weight);
                writer.WriteU32((uint)face.FaceIndex);
                writer.WriteU8((byte)face.Stretch);
                writer.WriteU8((byte)face.Style);
                writer.WriteU8((byte)run.BidiLevel);
                writer.WriteU8(0);
                writer.WritePoint(run.Origin);
                writer.WriteU32(_strings.IndexOrNone(run.Language));
                writer.WriteU32(textFirst);
                writer.WriteU32(textLength);
                writer.WriteU32(0);
                writer.WriteBytes(face.ContentHash);
                textFirst += textLength;
            }
        }

        // GLYPH_INFO: one record of 24 bytes per glyph, parallel to GLYPHS (section 5.12).
        private void WriteGlyphInfo(ref PsdlSectionWriter writer)
        {
            foreach (GlyphRun run in _runs)
            {
                ReadOnlySpan<uint> glyphIds = run.GlyphIds;
                ReadOnlySpan<float> advances = run.Positions.Advances;
                ReadOnlySpan<PointF> offsets = run.Positions.Offsets;
                ReadOnlySpan<GlyphCluster> clusters = run.Clusters;
                for (int i = 0; i < glyphIds.Length; i++)
                {
                    writer.WriteU32(glyphIds[i]);
                    writer.WriteF32(advances[i]);
                    writer.WritePoint(offsets[i]);
                    writer.WriteU32((uint)clusters[i].Start);
                    writer.WriteU32((uint)clusters[i].Length);
                }
            }
        }
    }
}
