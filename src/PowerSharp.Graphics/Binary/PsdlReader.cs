// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Unicode;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Binary;

/// <summary>
/// Reads the binary form of a display list, PSDL version 1 (docs/formats/psdl.md, spec 03 section 8, FR-DLS-083, FR-DLS-085,
/// FR-DLS-086): the managed decoder that turns the bytes that <see cref="PsdlWriter"/> writes back into a <see cref="DisplayList"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Validation first.</b> The decoder checks the file in the order of docs/formats/psdl.md section 9.1: the layout of the header and the
/// section table (section 2.3), then the array header and the tiling of every section, then every record, then the references between
/// sections, then the command streams and the sub-list graph. No offset, length, count or index is used before its check; sizes are
/// computed in 64 bits; and nothing is allocated whose size is not bounded by the length of the input or by the limits of the options. Any
/// violation throws <see cref="InvalidDataException"/> whose message names the error class (Malformed, UnsupportedVersion, Unsupported or
/// Limit) and the absolute byte offset of the field that violates the format.
/// </para>
/// <para>
/// <b>Versions.</b> The decoder reads major version 1 and every minor version of it: it skips an optional section of a kind it does not
/// know, rejects a required one as unsupported, reads records with a longer stride up to the fields it knows and requires the rest to be 0,
/// and rejects an enumeration value or opcode it does not know as malformed in a file whose minor version is not above its own (1) and as
/// unsupported in a newer one. It knows minor version 1, which adds sweep gradients (paint kind 7) and the composite operator of a layer (a
/// <c>LAYERS</c> record of 44 bytes; a 40-byte record means source-over); a file of minor version 0 that uses either is malformed.
/// Another major version is an unsupported version.
/// </para>
/// <para>
/// <b>Glyph runs.</b> The main sections hold glyphs as outlines and matrices for the native side. The decoder rebuilds every
/// <see cref="GlyphRun"/> from the glyph-run information (<c>RUN_INFO</c>, <c>GLYPH_INFO</c>, <c>RUN_TEXT</c>) and gets each face from
/// <see cref="PsdlReadOptions.FontFaceResolver"/>; a file with glyph runs but without that information can be drawn but not read back.
/// </para>
/// <para>
/// <b>Round trip.</b> A list that <see cref="PsdlWriter"/> wrote reads back to a list with the same debug text and the same bytes when it is
/// written again with the default image handles. The image handles of the file are checked to be unique and are not returned.
/// </para>
/// </remarks>
public static class PsdlReader
{
    /// <summary>Reads a display list from its binary form with the default options: no font face resolver and the server limits.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The display list.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a valid PSDL file that this decoder can represent; the message names the error class and the byte offset.</exception>
    public static DisplayList Read(ReadOnlySpan<byte> bytes)
    {
        return Read(bytes, PsdlReadOptions.Default);
    }

    /// <summary>Reads a display list from its binary form.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="options">The font face resolver and the limits.</param>
    /// <returns>The display list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">
    /// The bytes are not a valid PSDL file that this decoder can represent: malformed, of another major version, using something that this
    /// decoder does not know or cannot represent (an unknown required section, a non-zero field of a newer minor version, link targets, a
    /// glyph run without its information or with a face that the resolver does not know), or above a limit. The message names the error
    /// class and the absolute byte offset of the field.
    /// </exception>
    public static DisplayList Read(ReadOnlySpan<byte> bytes, PsdlReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var decoder = new Decoder(bytes, options);
        return decoder.Decode();
    }

    // The decoder of one file. It is a ref struct because it reads the caller's span in place.
    private ref struct Decoder
    {
        private const int KindCount = 29;
        private const uint FirstOptionalKind = 24;
        private const int HueUnitsPerTurn = 21_600_000;

        private static readonly string[] s_sectionNames =
        [
            string.Empty, "PAGE", "COMMANDS", "SUBLISTS", "STRING_INDEX", "STRING_BYTES", "PATHS", "PATH_VERBS", "PATH_POINTS", "STROKES",
            "DASHES", "PAINTS", "GRADIENT_STOPS", "IMAGES", "IMAGE_EFFECTS", "GLYPH_OUTLINES", "GLYPH_RUNS", "GLYPHS", "LAYERS", "EFFECTS",
            "MASKS", "LINKS", "TAGS", "ELEMENTS", "BOUNDS", "RUN_INFO", "GLYPH_INFO", "RUN_TEXT", "ASSOCIATED_CONTENT", "CONTENT_BYTES",
        ];

        private readonly ReadOnlySpan<byte> _bytes;
        private readonly PsdlReadOptions _options;
        private readonly ResourceLimits _limits;
        private readonly long[] _sectionOffsets = new long[KindCount + 1];
        private readonly long[] _sectionLengths = new long[KindCount + 1];
        private readonly bool[] _sectionPresent = new bool[KindCount + 1];
        private readonly PsdlSection[] _sections = new PsdlSection[KindCount + 1];
        private readonly List<Edge> _edges = [];
        private PsdlValidation _v;

        // Strings, decoded once per index and once per distinct byte range; the bytes of distinct ranges are budgeted (see GetString).
        private string?[] _strings = [];
        private Dictionary<ulong, string> _stringRanges = [];
        private long _stringBudget;

        // The page.
        private SizeF _pageSize;
        private ColorF? _background;
        private PageInfo _info;
        private uint _pageCommandCount;
        private uint _pageCommandBytes;

        // The resources and records, in table order.
        private uint[] _subListOffsets = [];
        private uint[] _subListCounts = [];
        private uint[] _subListBytes = [];
        private Path[] _paths = [];
        private StrokeStyle[] _strokes = [];
        private Paint[] _paints = [];
        private object[] _images = [];
        private object[] _glyphRuns = [];
        private object[] _links = [];
        private object[] _tags = [];
        private string[] _elements = [];
        private RectangleF[] _bounds = [];
        private SoftMask[] _masks = [];
        private int[] _maskSubLists = [];
        private Effect[] _effects = [];
        private int[] _effectPaints = [];
        private LayerParams[] _layers = [];
        private int[] _layerMasks = [];
        private uint[] _layerEffectFirst = [];
        private uint[] _layerEffectCounts = [];
        private bool[] _layerUsed = [];

        // The geometry of the glyph runs from GLYPH_RUNS and GLYPHS, which the glyph-run information completes.
        private float[] _runEmSizes = [];
        private GlyphOrientation[] _runOrientations = [];
        private SyntheticStyle[] _runStyles = [];
        private uint[] _runGlyphFirst = [];
        private uint[] _runGlyphCounts = [];
        private VerticalGlyphForm[] _glyphForms = [];

        internal Decoder(ReadOnlySpan<byte> bytes, PsdlReadOptions options)
        {
            _bytes = bytes;
            _options = options;
            _limits = options.Limits ?? ResourceLimits.Server;
            _v = new PsdlValidation(bytes, 0);
        }

        // A reference of the sub-list graph of docs/formats/psdl.md section 9.3, between nodes numbered sub-lists first, then paints, then
        // images. Builder is true for the references that the display-list builder counts in SubList.Depth.
        private readonly record struct Edge(int From, int To, bool Builder);

        private readonly PsdlSection Section(PsdlSectionKind kind)
        {
            return _sections[(int)kind];
        }

        internal DisplayList Decode()
        {
            if (_bytes.Length > _limits.MaxInputBytes)
            {
                throw Fail(PsdlErrorClass.Limit, 0, $"the file has {_bytes.Length} bytes, more than the MaxInputBytes limit of {_limits.MaxInputBytes}");
            }

            ReadLayout();
            ReadArrayHeaders();
            CheckAppendedFields();
            CheckCountLimits();
            ReadStringIndex();
            ReadPage();
            ReadSubLists();
            ReadPaths();
            ReadStrokes();
            ReadPaints();
            ReadImages();
            ReadGlyphGeometry();
            ReadMasks();
            ReadEffects();
            ReadLayers();
            ReadLinks();
            ReadTags();
            ReadElements();
            ReadBounds();
            ReadGlyphRunInformation();

            PsdlSection subListSection = Section(PsdlSectionKind.SubLists);
            (Command[] pageCommands, CommandPayloads pagePayloads) = ReadStream(0, _pageCommandBytes, _pageCommandCount, -1, Section(PsdlSectionKind.Page).Record(0) + 44);
            var subListCommands = new Command[_subListOffsets.Length][];
            var subListPayloads = new CommandPayloads[_subListOffsets.Length];
            for (int i = 0; i < _subListOffsets.Length; i++)
            {
                (subListCommands[i], subListPayloads[i]) = ReadStream(_subListOffsets[i], _subListBytes[i], _subListCounts[i], i, subListSection.Record(i) + 4);
            }

            int[] depths = ComputeSubListDepths();
            var subLists = new SubList[subListCommands.Length];
            for (int i = 0; i < subLists.Length; i++)
            {
                subLists[i] = new SubList(subListCommands[i], subListPayloads[i], depths[i]);
            }

            var resources = new DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object>(
                Table<PathId, Path>(_paths),
                Table<PaintId, Paint>(_paints),
                Table<StrokeId, StrokeStyle>(_strokes),
                Table<ImageId, object>(_images),
                Table<GlyphRunId, object>(_glyphRuns),
                Table<SubListId, SubList>(subLists),
                Table<LinkId, object>(_links),
                Table<TagId, object>(_tags));
            return new DisplayList(_pageSize, _background, _info, pageCommands, _bounds, resources, pagePayloads);
        }

        private static ResourceTable<TId, TValue> Table<TId, TValue>(TValue[] values)
            where TId : struct, IResourceId
        {
            return values.Length == 0 ? ResourceTable<TId, TValue>.EmptyInstance : new ResourceTable<TId, TValue>(values);
        }

        private static InvalidDataException Fail(PsdlErrorClass errorClass, long offset, string message)
        {
            return PsdlValidation.Error(errorClass, offset, message);
        }

        private static InvalidDataException Fail(PsdlErrorClass errorClass, long offset, ref PsdlMessage message)
        {
            return PsdlValidation.Error(errorClass, offset, message.ToStringAndClear());
        }

        private static string Name(PsdlSectionKind kind)
        {
            return s_sectionNames[(int)kind];
        }

        // The smallest stride of a record array: the record size of minor version 0. LAYERS grew from 40 to 44 bytes in minor version 1, and a
        // 40-byte record, which every file of minor version 0 has, means the composite operator SourceOver (docs/formats/psdl.md section 11).
        // LINKS and TAGS grew in minor version 2.
        private static int MinimumSize(PsdlSectionKind kind)
        {
            return kind switch
            {
                PsdlSectionKind.Layers => 40,
                PsdlSectionKind.Links => 16,
                PsdlSectionKind.Tags => 48,
                _ => KnownSize(kind),
            };
        }

        // The record size that docs/formats/psdl.md section 4 gives each kind in the newest minor version that this decoder knows.
        private static int KnownSize(PsdlSectionKind kind)
        {
            return kind switch
            {
                PsdlSectionKind.Page => 56,
                PsdlSectionKind.Commands => 1,
                PsdlSectionKind.SubLists => 12,
                PsdlSectionKind.StringIndex => 8,
                PsdlSectionKind.StringBytes => 1,
                PsdlSectionKind.Paths => 16,
                PsdlSectionKind.PathVerbs => 1,
                PsdlSectionKind.PathPoints => 8,
                PsdlSectionKind.Strokes => 24,
                PsdlSectionKind.Dashes => 4,
                PsdlSectionKind.Paints => 80,
                PsdlSectionKind.GradientStops => 20,
                PsdlSectionKind.Images => 128,
                PsdlSectionKind.ImageEffects => 48,
                PsdlSectionKind.GlyphOutlines => 24,
                PsdlSectionKind.GlyphRuns => 24,
                PsdlSectionKind.Glyphs => 32,
                PsdlSectionKind.Layers => 44,
                PsdlSectionKind.Effects => 56,
                PsdlSectionKind.Masks => 288,
                PsdlSectionKind.Links => 20,
                PsdlSectionKind.Tags => 60,
                PsdlSectionKind.Elements => 4,
                PsdlSectionKind.Bounds => 16,
                PsdlSectionKind.RunInfo => 72,
                PsdlSectionKind.GlyphInfo => 24,
                PsdlSectionKind.RunText => 2,
                PsdlSectionKind.AssociatedContent => 16,
                _ => 1,
            };
        }

        // Arrays of one primitive value have a fixed stride (section 2.4); records may be longer in a newer minor version.
        private static bool HasFixedStride(PsdlSectionKind kind)
        {
            return kind is PsdlSectionKind.Commands or PsdlSectionKind.StringBytes or PsdlSectionKind.PathVerbs or PsdlSectionKind.PathPoints
                or PsdlSectionKind.Dashes or PsdlSectionKind.Elements or PsdlSectionKind.Bounds or PsdlSectionKind.RunText or PsdlSectionKind.ContentBytes;
        }

        // Ranges that tile an array (section 3.2): the range of each record starts where the previous one ended.
        private static void Tile(ref long cursor, uint first, uint count, PsdlSection array, long fieldOffset, string owner, string arrayName)
        {
            if (first != cursor)
            {
                throw Fail(PsdlErrorClass.Malformed, fieldOffset, $"the {owner} range starts at {first}; the ranges tile {arrayName}, so it starts at {cursor}");
            }

            if (cursor + count > array.Count)
            {
                throw Fail(PsdlErrorClass.Malformed, fieldOffset + 4, $"the {owner} range of {count} records from {first} runs past the {array.Count} records of {arrayName}");
            }

            cursor += count;
        }

        private static void EndTiling(long cursor, PsdlSection array, string arrayName)
        {
            if (cursor != array.Count)
            {
                throw Fail(PsdlErrorClass.Malformed, array.HeaderOffset, $"the ranges that tile {arrayName} cover {cursor} of its {array.Count} records");
            }
        }

        // ---------------------------------------------------------------- layout (docs/formats/psdl.md section 2.3)

        private void ReadLayout()
        {
            if (_bytes.Length < PsdlSectionWriter.HeaderLength)
            {
                throw Fail(PsdlErrorClass.Malformed, _bytes.Length, $"the file has {_bytes.Length} bytes, fewer than the 16 of the header");
            }

            if (!_bytes[..4].SequenceEqual("PSDL"u8))
            {
                throw Fail(PsdlErrorClass.Malformed, 0, "the file does not start with the magic PSDL");
            }

            ushort major = _v.U16(4);
            if (major != PsdlWriter.MajorVersion)
            {
                throw Fail(PsdlErrorClass.UnsupportedVersion, 4, $"the major version is {major}; this decoder reads major version {PsdlWriter.MajorVersion}");
            }

            _v = new PsdlValidation(_bytes, _v.U16(6));
            uint flags = _v.U32(8);
            if (flags != 0)
            {
                throw Fail(_v.UnknownValueClass, 8, $"the header flags are 0x{flags:x8}; version 1.{PsdlWriter.MinorVersion} defines none");
            }

            uint sectionCount = _v.U32(12);
            long tableEnd = PsdlSectionWriter.HeaderLength + ((long)PsdlSectionWriter.TableEntryLength * sectionCount);
            if (tableEnd > _bytes.Length)
            {
                throw Fail(PsdlErrorClass.Malformed, 12, $"the section table of {sectionCount} entries ends at byte {tableEnd}, past the end of the file of {_bytes.Length} bytes");
            }

            int count = (int)sectionCount;
            for (int i = 0; i < count; i++)
            {
                long entry = Entry(i);
                uint entryFlags = _v.U32(entry + 4);
                if ((entryFlags & ~1u) != 0)
                {
                    throw Fail(_v.UnknownValueClass, entry + 4, $"the flags of section entry {i} are 0x{entryFlags:x8}; only bit 0, the required bit, is defined");
                }
            }

            for (int i = 1; i < count; i++)
            {
                uint kind = _v.U32(Entry(i));
                uint previous = _v.U32(Entry(i - 1));
                if (kind <= previous)
                {
                    throw Fail(PsdlErrorClass.Malformed, Entry(i), $"section entry {i} has kind {kind}, which does not follow kind {previous}; the kinds are strictly ascending");
                }
            }

            long expected = tableEnd;
            for (int i = 0; i < count; i++)
            {
                long entry = Entry(i);
                ulong offset = _v.U64(entry + 8);
                if (offset != (ulong)expected)
                {
                    throw Fail(PsdlErrorClass.Malformed, entry + 8, $"section entry {i} starts at byte {offset}; it must start at {expected}, where the previous one ends after its padding");
                }

                ulong length = _v.U64(entry + 16);
                if (length > (ulong)(_bytes.Length - expected))
                {
                    throw Fail(PsdlErrorClass.Malformed, entry + 16, $"section entry {i} has {length} bytes from byte {expected}, which run past the end of the file of {_bytes.Length} bytes");
                }

                long end = expected + (long)length;
                long aligned = PsdlSectionWriter.Align(end);
                if (aligned > _bytes.Length)
                {
                    throw Fail(PsdlErrorClass.Malformed, end, $"the file ends inside the padding after section entry {i}; it ends at a multiple of 8");
                }

                _v.Zero(end, (int)(aligned - end), "the padding after a section");
                uint kind = _v.U32(entry);
                if (kind is >= 1 and <= KindCount)
                {
                    _sectionOffsets[kind] = expected;
                    _sectionLengths[kind] = (long)length;
                }

                expected = aligned;
            }

            if (count == 0)
            {
                throw Fail(PsdlErrorClass.Malformed, 12, "the file has no sections; the PAGE section is required");
            }

            if (expected != _bytes.Length)
            {
                throw Fail(PsdlErrorClass.Malformed, expected, $"the file has {_bytes.Length - expected} bytes after the end of its last section");
            }

            for (int i = 0; i < count; i++)
            {
                long entry = Entry(i);
                uint kind = _v.U32(entry);
                bool required = (_v.U32(entry + 4) & 1u) != 0;
                if (kind is >= 1 and <= KindCount)
                {
                    bool expectedRequired = kind < FirstOptionalKind;
                    if (required != expectedRequired)
                    {
                        throw Fail(PsdlErrorClass.Malformed, entry + 4, $"section {Name((PsdlSectionKind)kind)} has the required bit {(required ? 1 : 0)}; the format gives it {(expectedRequired ? 1 : 0)}");
                    }

                    _sectionPresent[kind] = true;
                }
                else if (required)
                {
                    throw Fail(PsdlErrorClass.Unsupported, entry, $"section kind {kind} is unknown to this decoder and its required bit is set");
                }
            }

            if (!_sectionPresent[(int)PsdlSectionKind.Page])
            {
                throw Fail(PsdlErrorClass.Malformed, PsdlSectionWriter.HeaderLength, "the file has no PAGE section");
            }
        }

        private static long Entry(int index)
        {
            return PsdlSectionWriter.HeaderLength + ((long)PsdlSectionWriter.TableEntryLength * index);
        }

        // ---------------------------------------------------------------- array headers, appended fields and limits (sections 2.4 and 9.4)

        private void ReadArrayHeaders()
        {
            for (int k = 1; k <= KindCount; k++)
            {
                var kind = (PsdlSectionKind)k;
                int known = KnownSize(kind);
                if (!_sectionPresent[k])
                {
                    _sections[k] = new PsdlSection(false, 0, 0, known);
                    continue;
                }

                long offset = _sectionOffsets[k];
                long length = _sectionLengths[k];
                if (length < PsdlSectionWriter.ArrayHeaderLength)
                {
                    throw Fail(PsdlErrorClass.Malformed, offset, $"section {Name(kind)} has {length} bytes, fewer than the 8 of its array header");
                }

                uint count = _v.U32(offset);
                uint stride = _v.U32(offset + 4);
                if (HasFixedStride(kind) && stride != known)
                {
                    throw Fail(PsdlErrorClass.Malformed, offset + 4, $"section {Name(kind)} has stride {stride}; its stride is {known}");
                }

                int minimum = MinimumSize(kind);
                if (!HasFixedStride(kind) && (stride < minimum || stride % 4 != 0))
                {
                    throw Fail(PsdlErrorClass.Malformed, offset + 4, $"section {Name(kind)} has stride {stride}; its stride is at least {minimum} and a multiple of 4");
                }

                ulong expectedLength = PsdlSectionWriter.ArrayHeaderLength + ((ulong)count * stride);
                if (expectedLength != (ulong)length)
                {
                    throw Fail(PsdlErrorClass.Malformed, offset, $"section {Name(kind)} has {count} records of {stride} bytes, {expectedLength} bytes with its header, but its table entry states {length}");
                }

                _sections[k] = new PsdlSection(true, offset, (int)count, (int)stride);
            }
        }

        // A record that is longer than this decoder knows was written by a newer minor version; the fields it appended must be 0 (section 11).
        private readonly void CheckAppendedFields()
        {
            for (int k = 1; k <= KindCount; k++)
            {
                var kind = (PsdlSectionKind)k;
                PsdlSection section = _sections[k];
                int known = KnownSize(kind);
                if (!section.Present || section.Stride <= known)
                {
                    continue;
                }

                for (int i = 0; i < section.Count; i++)
                {
                    long start = section.Record(i) + known;
                    ReadOnlySpan<byte> appended = _v.Slice(start, section.Stride - known);
                    int nonZero = appended.IndexOfAnyExcept((byte)0);
                    if (nonZero >= 0)
                    {
                        throw Fail(PsdlErrorClass.Unsupported, start + nonZero, $"record {i} of {Name(kind)} has a non-zero byte in the fields that a newer minor version appended");
                    }
                }
            }
        }

        private readonly void CheckCountLimits()
        {
            ReadOnlySpan<PsdlSectionKind> resourceKinds =
            [
                PsdlSectionKind.Paths, PsdlSectionKind.Paints, PsdlSectionKind.Strokes, PsdlSectionKind.Images, PsdlSectionKind.GlyphRuns,
                PsdlSectionKind.SubLists, PsdlSectionKind.Links, PsdlSectionKind.Tags,
            ];
            foreach (PsdlSectionKind kind in resourceKinds)
            {
                PsdlSection section = Section(kind);
                if (section.Count > _limits.MaxDisplayListResourcesPerKind)
                {
                    throw Fail(PsdlErrorClass.Limit, section.HeaderOffset, $"{Name(kind)} has {section.Count} records, more than the MaxDisplayListResourcesPerKind limit of {_limits.MaxDisplayListResourcesPerKind}");
                }
            }

            PsdlSection points = Section(PsdlSectionKind.PathPoints);
            if (points.Count > _limits.MaxDisplayListPathPoints)
            {
                throw Fail(PsdlErrorClass.Limit, points.HeaderOffset, $"PATH_POINTS has {points.Count} points, more than the MaxDisplayListPathPoints limit of {_limits.MaxDisplayListPathPoints}");
            }
        }

        // ---------------------------------------------------------------- strings (section 5.3)

        private void ReadStringIndex()
        {
            PsdlSection index = Section(PsdlSectionKind.StringIndex);
            PsdlSection bytes = Section(PsdlSectionKind.StringBytes);
            for (int i = 0; i < index.Count; i++)
            {
                long record = index.Record(i);
                uint offset = _v.U32(record);
                uint length = _v.U32(record + 4);
                if ((ulong)offset + length > (ulong)bytes.Count)
                {
                    throw Fail(PsdlErrorClass.Malformed, record, $"string {i} has {length} bytes from byte {offset}, which run past the {bytes.Count} bytes of STRING_BYTES");
                }
            }

            _strings = new string?[index.Count];
            _stringBudget = bytes.Count;
        }

        // The string that a field names. The bytes of the distinct ranges that fields use may not add up to more than STRING_BYTES holds, so
        // that overlapping ranges cannot make the decoder build more text than the file has.
        private string? GetString(long fieldOffset, bool allowNone, string field)
        {
            if (_v.U32(fieldOffset) == PsdlSectionWriter.None)
            {
                return allowNone ? null : throw Fail(PsdlErrorClass.Malformed, fieldOffset, field + " is NONE, which this field does not allow");
            }

            return GetStringAt(_v.Index(fieldOffset, Section(PsdlSectionKind.StringIndex).Count, "STRING_INDEX"));
        }

        private string GetStringAt(int i)
        {
            PsdlSection index = Section(PsdlSectionKind.StringIndex);
            if (_strings[i] is { } cached)
            {
                return cached;
            }

            long record = index.Record(i);
            uint offset = _v.U32(record);
            uint length = _v.U32(record + 4);
            ulong key = ((ulong)offset << 32) | length;
            if (!_stringRanges.TryGetValue(key, out string? value))
            {
                if (length > _stringBudget)
                {
                    throw Fail(PsdlErrorClass.Limit, record, "the string ranges that the fields use overlap so much that they hold more bytes than STRING_BYTES");
                }

                _stringBudget -= length;
                long start = Section(PsdlSectionKind.StringBytes).Record(offset);
                ReadOnlySpan<byte> utf8 = _v.Slice(start, length);
                if (!Utf8.IsValid(utf8))
                {
                    throw Fail(PsdlErrorClass.Malformed, start, $"string {i} is not well-formed UTF-8");
                }

                value = Encoding.UTF8.GetString(utf8);
                _stringRanges.Add(key, value);
            }

            _strings[i] = value;
            return value;
        }

        private string RequireString(long fieldOffset, string field)
        {
            return GetString(fieldOffset, false, field)!;
        }

        // ---------------------------------------------------------------- page and command streams (sections 5.1 and 5.2)

        private void ReadPage()
        {
            PsdlSection page = Section(PsdlSectionKind.Page);
            if (page.Count != 1)
            {
                throw Fail(PsdlErrorClass.Malformed, page.HeaderOffset, $"the PAGE section has {page.Count} records; it has exactly 1");
            }

            long r = page.Record(0);
            float width = _v.NonNegative(r, "the page width");
            float height = _v.NonNegative(r + 4, "the page height");
            bool hasBackground = _v.Bool(r + 24, "has_background");
            if (hasBackground)
            {
                _background = _v.Color(r + 8, "the page background");
            }
            else
            {
                _v.Zero(r + 8, 16, "the background of a page without one");
            }

            var kind = (PageKind)_v.Enum(r + 25, 4, "PageKind");
            _v.Zero(r + 26, 2, "a reserved field of PAGE");
            int index = _v.Int31(r + 28, "page_index");
            string label = RequireString(r + 32, "the page label");
            string? language = GetString(r + 36, true, "the page language");
            string? sourceElementRef = GetString(r + 40, true, "the source element ref");
            _pageCommandCount = _v.U32(r + 44);
            if (_pageCommandCount > _limits.MaxDisplayListCommands)
            {
                throw Fail(PsdlErrorClass.Limit, r + 44, $"the page has {_pageCommandCount} commands, more than the MaxDisplayListCommands limit of {_limits.MaxDisplayListCommands}");
            }

            _pageCommandBytes = _v.U32(r + 48);
            int commandBytes = Section(PsdlSectionKind.Commands).Count;
            if (_pageCommandBytes > commandBytes)
            {
                throw Fail(PsdlErrorClass.Malformed, r + 48, $"the page stream of {_pageCommandBytes} bytes runs past the {commandBytes} bytes of COMMANDS");
            }

            _v.Zero(r + 52, 4, "a reserved field of PAGE");
            _pageSize = new SizeF(width, height);
            try
            {
                _info = new PageInfo(kind, index, label, language, sourceElementRef);
            }
            catch (ArgumentException e)
            {
                throw Fail(PsdlErrorClass.Malformed, r, "the page description is invalid: " + e.Message);
            }
        }

        private void ReadSubLists()
        {
            PsdlSection subLists = Section(PsdlSectionKind.SubLists);
            PsdlSection commands = Section(PsdlSectionKind.Commands);
            _subListOffsets = new uint[subLists.Count];
            _subListCounts = new uint[subLists.Count];
            _subListBytes = new uint[subLists.Count];
            long cursor = _pageCommandBytes;
            for (int i = 0; i < subLists.Count; i++)
            {
                long r = subLists.Record(i);
                uint offset = _v.U32(r);
                uint count = _v.U32(r + 4);
                uint bytes = _v.U32(r + 8);
                if (offset != cursor)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"the stream of sub-list {i} starts at byte {offset} of COMMANDS; the streams tile COMMANDS, so it starts at {cursor}");
                }

                if (cursor + bytes > commands.Count)
                {
                    throw Fail(PsdlErrorClass.Malformed, r + 8, $"the stream of sub-list {i} of {bytes} bytes runs past the {commands.Count} bytes of COMMANDS");
                }

                if (count > _limits.MaxDisplayListCommands)
                {
                    throw Fail(PsdlErrorClass.Limit, r + 4, $"sub-list {i} has {count} commands, more than the MaxDisplayListCommands limit of {_limits.MaxDisplayListCommands}");
                }

                _subListOffsets[i] = offset;
                _subListCounts[i] = count;
                _subListBytes[i] = bytes;
                cursor += bytes;
            }

            if (cursor != commands.Count)
            {
                throw Fail(PsdlErrorClass.Malformed, commands.Present ? commands.HeaderOffset : subLists.HeaderOffset, $"the command streams cover {cursor} of the {commands.Count} bytes of COMMANDS");
            }
        }

        // ---------------------------------------------------------------- paths and glyph outlines (sections 5.4 and 5.8)

        private void ReadPaths()
        {
            PsdlSection paths = Section(PsdlSectionKind.Paths);
            PsdlSection outlines = Section(PsdlSectionKind.GlyphOutlines);
            PsdlSection verbs = Section(PsdlSectionKind.PathVerbs);
            PsdlSection points = Section(PsdlSectionKind.PathPoints);
            for (int i = 0; i < points.Count; i++)
            {
                long r = points.Record(i);
                _v.F32(r, "a path point");
                _v.F32(r + 4, "a path point");
            }

            long verbCursor = 0;
            long pointCursor = 0;
            _paths = new Path[paths.Count];
            for (int i = 0; i < paths.Count; i++)
            {
                long r = paths.Record(i);
                uint verbFirst = _v.U32(r);
                uint verbCount = _v.U32(r + 4);
                uint pointFirst = _v.U32(r + 8);
                uint pointCount = _v.U32(r + 12);
                Tile(ref verbCursor, verbFirst, verbCount, verbs, r, "path verb", "PATH_VERBS");
                Tile(ref pointCursor, pointFirst, pointCount, points, r + 8, "path point", "PATH_POINTS");
                int subpaths = CheckVerbs(verbFirst, verbCount, pointCount, r);
                _paths[i] = BuildPath(verbFirst, verbCount, pointFirst, pointCount, subpaths);
            }

            for (int i = 0; i < outlines.Count; i++)
            {
                long r = outlines.Record(i);
                uint flags = _v.U32(r);
                if ((flags & ~1u) != 0)
                {
                    throw Fail(_v.UnknownValueClass, r, $"glyph outline {i} has the flags 0x{flags:x8}; only bit 0, embedded, is defined");
                }

                _v.Zero(r + 20, 4, "a reserved field of GLYPH_OUTLINES");
                if ((flags & 1u) == 0)
                {
                    _v.Zero(r + 4, 16, "the ranges of a glyph outline that is not embedded");
                    continue;
                }

                uint verbFirst = _v.U32(r + 4);
                uint verbCount = _v.U32(r + 8);
                uint pointFirst = _v.U32(r + 12);
                uint pointCount = _v.U32(r + 16);
                Tile(ref verbCursor, verbFirst, verbCount, verbs, r + 4, "glyph outline verb", "PATH_VERBS");
                Tile(ref pointCursor, pointFirst, pointCount, points, r + 12, "glyph outline point", "PATH_POINTS");
                CheckVerbs(verbFirst, verbCount, pointCount, r + 4);
            }

            EndTiling(verbCursor, verbs, "PATH_VERBS");
            EndTiling(pointCursor, points, "PATH_POINTS");
        }

        // Checks that a verb sequence is canonical (FR-DLS-022) and consumes exactly the points of its range; returns its subpath count.
        private readonly int CheckVerbs(uint verbFirst, uint verbCount, uint pointCount, long rangeOffset)
        {
            PsdlSection verbs = Section(PsdlSectionKind.PathVerbs);
            long start = verbs.Record(verbFirst);
            ReadOnlySpan<byte> sequence = _v.Slice(start, verbCount);

            // 0: before the first MoveTo or after a Close (only a MoveTo may come); 1: after a MoveTo; 2: after a segment.
            int state = 0;
            int subpaths = 0;
            long consumed = 0;
            for (int i = 0; i < sequence.Length; i++)
            {
                long at = start + i;
                switch (sequence[i])
                {
                    case (byte)PathVerb.MoveTo:
                        if (state == 1)
                        {
                            throw Fail(PsdlErrorClass.Malformed, at, "a MoveTo follows a MoveTo; the verb sequence is not canonical");
                        }

                        state = 1;
                        subpaths++;
                        consumed += 1;
                        break;
                    case (byte)PathVerb.LineTo:
                    case (byte)PathVerb.QuadTo:
                    case (byte)PathVerb.CubicTo:
                        if (state == 0)
                        {
                            throw Fail(PsdlErrorClass.Malformed, at, "a segment verb does not follow a MoveTo or another segment; the verb sequence is not canonical");
                        }

                        state = 2;
                        consumed += sequence[i];
                        break;
                    case (byte)PathVerb.Close:
                        if (state == 0)
                        {
                            throw Fail(PsdlErrorClass.Malformed, at, "a Close does not follow a MoveTo or a segment; the verb sequence is not canonical");
                        }

                        state = 0;
                        break;
                    default:
                        throw Fail(PsdlErrorClass.Malformed, at, $"the path verb {sequence[i]} is not defined");
                }
            }

            if (state == 1)
            {
                throw Fail(PsdlErrorClass.Malformed, start + sequence.Length - 1, "the path ends with a MoveTo; the verb sequence is not canonical");
            }

            if (consumed != pointCount)
            {
                throw Fail(PsdlErrorClass.Malformed, rangeOffset + 12, $"the verbs consume {consumed} points but the point range has {pointCount}");
            }

            return subpaths;
        }

        private readonly Path BuildPath(uint verbFirst, uint verbCount, uint pointFirst, uint pointCount, int subpaths)
        {
            if (verbCount == 0)
            {
                return Path.Empty;
            }

            ReadOnlySpan<byte> sequence = _v.Slice(Section(PsdlSectionKind.PathVerbs).Record(verbFirst), verbCount);
            var verbs = new PathVerb[verbCount];
            for (int i = 0; i < verbs.Length; i++)
            {
                verbs[i] = (PathVerb)sequence[i];
            }

            PsdlSection pointSection = Section(PsdlSectionKind.PathPoints);
            var points = new Vector2[pointCount];
            for (int i = 0; i < points.Length; i++)
            {
                long r = pointSection.Record(pointFirst + i);
                points[i] = new Vector2(_v.F32(r, "a path point"), _v.F32(r + 4, "a path point"));
            }

            return new Path(verbs, points, subpaths);
        }

        // ---------------------------------------------------------------- strokes (section 5.5)

        private void ReadStrokes()
        {
            PsdlSection strokes = Section(PsdlSectionKind.Strokes);
            PsdlSection dashes = Section(PsdlSectionKind.Dashes);
            _strokes = new StrokeStyle[strokes.Count];
            long cursor = 0;
            for (int i = 0; i < strokes.Count; i++)
            {
                long r = strokes.Record(i);
                float width = _v.NonNegative(r, "the stroke width");
                float miterLimit = _v.F32(r + 4, "the miter limit");
                if (miterLimit < 1f)
                {
                    throw Fail(PsdlErrorClass.Malformed, r + 4, $"the miter limit is {miterLimit}, below 1");
                }

                float dashOffset = _v.F32(r + 8, "the dash offset");
                uint dashFirst = _v.U32(r + 12);
                uint dashCount = _v.U32(r + 16);
                Tile(ref cursor, dashFirst, dashCount, dashes, r + 12, "dash", "DASHES");
                if (dashCount % 2 != 0)
                {
                    throw Fail(PsdlErrorClass.Malformed, r + 16, $"the dash array has {dashCount} entries; the count is even");
                }

                var cap = (StrokeCap)_v.Enum(r + 20, 2, "StrokeCap");
                var join = (StrokeJoin)_v.Enum(r + 21, 2, "StrokeJoin");
                bool capsOnDashes = _v.Bool(r + 22, "caps_on_dashes");
                _v.Zero(r + 23, 1, "a reserved field of STROKES");
                float[] dashArray = new float[dashCount];
                float sum = 0f;
                for (int k = 0; k < dashArray.Length; k++)
                {
                    long d = dashes.Record(dashFirst + k);
                    float dash = _v.F32(d, "a dash entry");
                    if (!(dash > 0f))
                    {
                        throw Fail(PsdlErrorClass.Malformed, d, $"the dash entry is {dash}; every entry is greater than 0");
                    }

                    sum += dash;
                    if (!float.IsFinite(sum))
                    {
                        throw Fail(PsdlErrorClass.Malformed, d, "the sum of the dash entries is not finite");
                    }

                    dashArray[k] = dash;
                }

                try
                {
                    _strokes[i] = new StrokeStyle(width, cap, join, miterLimit, dashArray, dashOffset, capsOnDashes);
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"stroke {i} is invalid: {e.Message}");
                }
            }

            EndTiling(cursor, dashes, "DASHES");
        }

        // ---------------------------------------------------------------- paints (section 5.6)

        private void ReadPaints()
        {
            PsdlSection paints = Section(PsdlSectionKind.Paints);
            PsdlSection stops = Section(PsdlSectionKind.GradientStops);
            _paints = new Paint[paints.Count];
            long cursor = 0;
            for (int i = 0; i < paints.Count; i++)
            {
                long r = paints.Record(i);
                try
                {
                    _paints[i] = ReadPaint(i, r, stops, ref cursor);
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"paint {i} is invalid: {e.Message}");
                }
            }

            EndTiling(cursor, stops, "GRADIENT_STOPS");
        }

        private Paint ReadPaint(int index, long r, PsdlSection stopSection, ref long stopCursor)
        {
            byte kind = _v.U8(r);
            if (kind > (byte)PaintKind.SweepGradient)
            {
                throw Fail(_v.UnknownValueClass, r, $"{kind} is not a PaintKind value of format version 1.{PsdlWriter.MinorVersion}");
            }

            if (kind == (byte)PaintKind.SweepGradient && _v.FileMinor < PsdlWriter.SweepAndCompositeMinorVersion)
            {
                throw Fail(PsdlErrorClass.Malformed, r, $"paint {index} is a sweep gradient (kind 7), which minor version {PsdlWriter.SweepAndCompositeMinorVersion} defines; the file is of minor version {_v.FileMinor}");
            }

            _v.Zero(r + 7, 1, "a reserved field of PAINTS");
            _v.Zero(r + 20, 4, "a reserved field of PAINTS");
            long g = r + 48;
            var paintKind = (PaintKind)kind;
            GradientStops? stops = null;
            if (paintKind is PaintKind.LinearGradient or PaintKind.RadialGradient or PaintKind.RectGradient or PaintKind.ShapeGradient or PaintKind.SweepGradient)
            {
                stops = ReadStops(r, stopSection, ref stopCursor);
            }
            else
            {
                _v.Zero(r + 8, 8, "the stop range of a paint without stops");
            }

            Matrix3x2 transform = default;
            if (paintKind == PaintKind.Solid)
            {
                _v.Zero(r + 24, 24, "the transform of a solid paint");
            }
            else
            {
                transform = _v.Matrix(r + 24, "the paint transform");
            }

            switch (paintKind)
            {
                case PaintKind.Solid:
                    _v.Zero(r + 1, 6, "a field that a solid paint does not use");
                    _v.Zero(r + 16, 4, "the ref of a solid paint");
                    _v.Zero(g + 16, 16, "a geometry field that a solid paint does not use");
                    return new SolidPaint(_v.Color(g, "the color of a solid paint"));

                case PaintKind.LinearGradient:
                    {
                        (ExtendMode extend, GradientSpace space, AlphaInterpolation alpha) = ReadGradientModes(r, true);
                        _v.Zero(r + 16, 4, "the ref of a linear gradient");
                        _v.Zero(g + 16, 16, "a geometry field that a linear gradient does not use");
                        return new LinearGradientPaint(_v.Point(g, "the start of a linear gradient"), _v.Point(g + 8, "the end of a linear gradient"), stops!, extend, space, alpha, transform);
                    }

                case PaintKind.RadialGradient:
                    {
                        (ExtendMode extend, GradientSpace space, AlphaInterpolation alpha) = ReadGradientModes(r, true);
                        _v.Zero(r + 16, 4, "the ref of a radial gradient");
                        _v.Zero(g + 24, 8, "a geometry field that a radial gradient does not use");
                        PointF focalCenter = _v.Point(g, "the focal center");
                        PointF center = _v.Point(g + 8, "the center");
                        float focalRadius = _v.NonNegative(g + 16, "the focal radius");
                        float radius = _v.NonNegative(g + 20, "the radius");
                        return new RadialGradientPaint(focalCenter, focalRadius, center, radius, stops!, extend, space, alpha, transform);
                    }

                case PaintKind.RectGradient:
                    {
                        (_, GradientSpace space, AlphaInterpolation alpha) = ReadGradientModes(r, false);
                        _v.Zero(r + 16, 4, "the ref of a rect gradient");
                        RectangleF focus = _v.SizedRect(g, "the focus rect");
                        RectangleF bounds = _v.SizedRect(g + 16, "the bounds rect");
                        return new RectGradientPaint(focus, bounds, stops!, space, alpha, transform);
                    }

                case PaintKind.ShapeGradient:
                    {
                        (_, GradientSpace space, AlphaInterpolation alpha) = ReadGradientModes(r, false);
                        int boundary = _v.Index(r + 16, Section(PsdlSectionKind.Paths).Count, "PATHS");
                        RectangleF focus = _v.SizedRect(g, "the focus rect");
                        _v.Zero(g + 16, 16, "a geometry field that a shape gradient does not use");
                        return new ShapeGradientPaint(new PathId(boundary), focus, stops!, space, alpha, transform);
                    }

                case PaintKind.Pattern:
                    {
                        _v.Zero(r + 1, 5, "a field that a pattern paint does not use");
                        byte source = _v.Enum(r + 6, 1, "pattern tile source");
                        RectangleF tileRect = _v.Rect(g, "the tile rect");
                        _v.Zero(g + 16, 16, "a geometry field that a pattern paint does not use");
                        if (source == 0)
                        {
                            int tile = _v.Index(r + 16, Section(PsdlSectionKind.SubLists).Count, "SUBLISTS");
                            _edges.Add(new Edge(PaintNode(index), tile, true));
                            return PatternPaint.FromSubList(new SubListId(tile), tileRect, transform);
                        }

                        int image = _v.Index(r + 16, Section(PsdlSectionKind.Images).Count, "IMAGES");
                        _edges.Add(new Edge(PaintNode(index), ImageNode(image), false));
                        return PatternPaint.FromImage(new ImageId(image), tileRect, transform);
                    }

                case PaintKind.SweepGradient:
                    {
                        // Minor version 1: g0, g1 the center; g2 the start angle; g3 the end angle (radians, any finite values).
                        (ExtendMode extend, GradientSpace space, AlphaInterpolation alpha) = ReadGradientModes(r, true);
                        _v.Zero(r + 16, 4, "the ref of a sweep gradient");
                        _v.Zero(g + 16, 16, "a geometry field that a sweep gradient does not use");
                        PointF center = _v.Point(g, "the center of a sweep gradient");
                        float startAngle = _v.F32(g + 8, "the start angle of a sweep gradient");
                        float endAngle = _v.F32(g + 12, "the end angle of a sweep gradient");
                        return new SweepGradientPaint(center, startAngle, endAngle, stops!, extend, space, alpha, transform);
                    }

                default:
                    {
                        _v.Zero(r + 1, 3, "a field that an image paint does not use");
                        var tileMode = (ImageTileMode)_v.Enum(r + 4, 4, "ImageTileMode");
                        var alignment = (ImageAlignment)_v.Enum(r + 5, 8, "ImageAlignment");
                        _v.Zero(r + 6, 1, "the tile source of an image paint");
                        int image = _v.Index(r + 16, Section(PsdlSectionKind.Images).Count, "IMAGES");
                        float scaleX = _v.F32(g, "the scale x of an image paint");
                        float scaleY = _v.F32(g + 4, "the scale y of an image paint");
                        _v.Zero(g + 8, 24, "a geometry field that an image paint does not use");
                        _edges.Add(new Edge(PaintNode(index), ImageNode(image), false));
                        return new ImagePaint(new ImageId(image), tileMode, alignment, scaleX, scaleY, transform);
                    }
            }
        }

        private (ExtendMode Extend, GradientSpace Space, AlphaInterpolation Alpha) ReadGradientModes(long r, bool hasExtend)
        {
            ExtendMode extend = ExtendMode.Pad;
            if (hasExtend)
            {
                extend = (ExtendMode)_v.Enum(r + 1, 2, "ExtendMode");
            }
            else
            {
                _v.Zero(r + 1, 1, "the extend mode of a gradient without one");
            }

            var space = (GradientSpace)_v.Enum(r + 2, 1, "GradientSpace");
            var alpha = (AlphaInterpolation)_v.Enum(r + 3, 1, "AlphaInterpolation");
            _v.Zero(r + 4, 3, "a field that a gradient paint does not use");
            return (extend, space, alpha);
        }

        private readonly GradientStops ReadStops(long r, PsdlSection stopSection, ref long stopCursor)
        {
            uint first = _v.U32(r + 8);
            uint count = _v.U32(r + 12);
            if (count == 0)
            {
                throw Fail(PsdlErrorClass.Malformed, r + 12, "a gradient paint has no stops; it has at least one");
            }

            Tile(ref stopCursor, first, count, stopSection, r + 8, "gradient stop", "GRADIENT_STOPS");
            var stops = new GradientStop[count];
            float previous = 0f;
            for (int k = 0; k < stops.Length; k++)
            {
                long s = stopSection.Record(first + k);
                float offset = _v.Unit(s, "a gradient stop offset");
                if (offset < previous)
                {
                    throw Fail(PsdlErrorClass.Malformed, s, $"the stop offset {offset} is less than the one before it; offsets do not decrease");
                }

                previous = offset;
                stops[k] = new GradientStop(offset, _v.Color(s + 4, "a gradient stop color"));
            }

            return GradientStops.Create(stops);
        }

        // ---------------------------------------------------------------- images and image effects (section 5.7)

        private void ReadImages()
        {
            PsdlSection images = Section(PsdlSectionKind.Images);
            PsdlSection effects = Section(PsdlSectionKind.ImageEffects);
            int subListCount = Section(PsdlSectionKind.SubLists).Count;
            _images = new object[images.Count];
            var handles = new HashSet<uint>();
            long cursor = 0;
            for (int i = 0; i < images.Count; i++)
            {
                long r = images.Record(i);
                byte format = _v.Enum(r, 9, "ImageFormat");
                var colorSpace = (ImageColorSpace)_v.Enum(r + 1, 4, "ImageColorSpace");
                bool isVector = _v.Bool(r + 2, "is_vector");
                bool hasIcc = _v.Bool(r + 3, "has_icc");
                uint handle = _v.U32(r + 4);
                if (!handles.Add(handle))
                {
                    throw Fail(PsdlErrorClass.Malformed, r + 4, $"image {i} has the handle {handle}, which an earlier image has; handles are unique");
                }

                int pixelWidth = _v.Int31(r + 8, "pixel_width");
                int pixelHeight = _v.Int31(r + 12, "pixel_height");
                float dpiX = _v.NonNegative(r + 16, "dpi_x");
                float dpiY = _v.NonNegative(r + 20, "dpi_y");
                RectangleF crop = _v.Rect(r + 24, "the crop rect");
                ImageEffectChain chain = ReadImageEffectChain(_v.U32(r + 40), _v.U32(r + 44), r + 40, ref cursor, 0, ImageNode(i));
                _v.Zero(r + 60, 4, "a reserved field of IMAGES");
                BlobId source = ReadBlob(r + 64, "the source blob ID");
                BlobId? icc = null;
                if (hasIcc)
                {
                    icc = ReadBlob(r + 96, "the ICC profile blob ID");
                }
                else
                {
                    _v.Zero(r + 96, 32, "the ICC profile of an image without one");
                }

                bool vectorFormat = format is (byte)ImageFormat.Emf or (byte)ImageFormat.Wmf or (byte)ImageFormat.Svg;
                if (vectorFormat != isVector)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"image {i} has is_vector {(isVector ? 1 : 0)} and the format {(ImageFormat)format}; Emf, Wmf and Svg are the vector formats");
                }

                try
                {
                    if (!isVector)
                    {
                        if (_v.U32(r + 48) != PsdlSectionWriter.None)
                        {
                            throw Fail(PsdlErrorClass.Malformed, r + 48, "a raster image names a vector sub-list; the field is NONE");
                        }

                        _v.Zero(r + 52, 8, "the vector size of a raster image");
                        if (pixelWidth == 0 || pixelHeight == 0)
                        {
                            throw Fail(PsdlErrorClass.Malformed, r + 8, $"raster image {i} has the pixel size {pixelWidth} x {pixelHeight}; both are greater than 0");
                        }

                        _images[i] = ImageResource.CreateRaster(source, (ImageFormat)format, new Size2I(pixelWidth, pixelHeight), dpiX, dpiY, colorSpace, icc, crop, chain);
                    }
                    else
                    {
                        int content = _v.Index(r + 48, subListCount, "SUBLISTS");
                        float vectorWidth = _v.F32(r + 52, "vector_width");
                        float vectorHeight = _v.F32(r + 56, "vector_height");
                        if (!(vectorWidth > 0f && vectorHeight > 0f))
                        {
                            throw Fail(PsdlErrorClass.Malformed, r + 52, $"vector image {i} has the size {vectorWidth} x {vectorHeight}; both are greater than 0");
                        }

                        // The model of a vector image has no color space, resolution or ICC profile (ImageResource.CreateVector), so these
                        // fields are unused and 0.
                        _v.Zero(r + 1, 1, "the color space of a vector image");
                        _v.Zero(r + 3, 1, "has_icc of a vector image");
                        _v.Zero(r + 16, 8, "the resolution of a vector image");
                        _edges.Add(new Edge(ImageNode(i), content, false));
                        _images[i] = ImageResource.CreateVector(source, (ImageFormat)format, new SubListId(content), new SizeF(vectorWidth, vectorHeight), crop, chain, new Size2I(pixelWidth, pixelHeight));
                    }
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"image {i} is invalid: {e.Message}");
                }
            }

            EndTiling(cursor, effects, "IMAGE_EFFECTS");
        }

        private readonly BlobId ReadBlob(long offset, string field)
        {
            ReadOnlySpan<byte> digest = _v.Slice(offset, BlobId.ByteLength);
            if (!digest.ContainsAnyExcept((byte)0))
            {
                throw Fail(PsdlErrorClass.Malformed, offset, field + " is all zero, which no content has");
            }

            return new BlobId(digest);
        }

        // The chains are laid out depth first (section 5.7): a chain starts at the cursor, which then moves past it, and the nested chains of
        // its AlphaModulate records follow in order.
        private ImageEffectChain ReadImageEffectChain(uint first, uint count, long rangeOffset, ref long cursor, int level, int imageNode)
        {
            PsdlSection effects = Section(PsdlSectionKind.ImageEffects);
            long start = cursor;
            Tile(ref cursor, first, count, effects, rangeOffset, "image effect", "IMAGE_EFFECTS");
            if (count == 0)
            {
                return ImageEffectChain.Empty;
            }

            var chain = new ImageEffect[count];
            for (int k = 0; k < chain.Length; k++)
            {
                long r = effects.Record(start + k);
                try
                {
                    chain[k] = ReadImageEffect(r, ref cursor, level, imageNode);
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, "the image effect is invalid: " + e.Message);
                }
            }

            return ImageEffectChain.Create(chain);
        }

        private ImageEffect ReadImageEffect(long r, ref long cursor, int level, int imageNode)
        {
            const int Flag = 1;
            const int Blend = 3;
            const int Reference = 4;
            const int Nested = 8;
            long p = r + 12;
            byte kind = _v.Enum(r, 16, "ImageEffectKind");
            _v.Zero(r + 2, 1, "a reserved field of IMAGE_EFFECTS");
            _v.Zero(r + 44, 4, "a reserved field of IMAGE_EFFECTS");
            if (kind != 12)
            {
                _v.Zero(r + Blend, 1, "the blend mode of an image effect other than FillOverlayImage");
            }

            if (kind != 4)
            {
                _v.Zero(r + Nested, 4, "nested_count of an image effect other than AlphaModulate");
            }

            if (kind is not (3 or 8 or 9))
            {
                _v.Zero(r + Flag, 1, "the flag of an image effect that has none");
            }

            if (kind is not (4 or 12 or 14 or 16))
            {
                _v.Zero(r + Reference, 4, "the ref of an image effect that has none");
            }

            switch (kind)
            {
                case 0:
                    ZeroParameters(p, 1);
                    return new AlphaBiLevelEffect(_v.Unit(p, "the threshold"));
                case 1:
                    ZeroParameters(p, 0);
                    return new AlphaCeilingEffect();
                case 2:
                    ZeroParameters(p, 0);
                    return new AlphaFloorEffect();
                case 3:
                    if (_v.Bool(r + Flag, "the has-color flag"))
                    {
                        ZeroParameters(p, 4);
                        return new AlphaInverseEffect(_v.Color(p, "the color"));
                    }

                    ZeroParameters(p, 0);
                    return new AlphaInverseEffect();
                case 4:
                    {
                        ZeroParameters(p, 0);
                        if (level >= AlphaModulateEffect.MaxNestingDepth)
                        {
                            throw Fail(PsdlErrorClass.Malformed, r, $"the AlphaModulate chains are nested more than {AlphaModulateEffect.MaxNestingDepth} deep");
                        }

                        ImageEffectChain nested = ReadImageEffectChain(_v.U32(r + Reference), _v.U32(r + Nested), r + Reference, ref cursor, level + 1, imageNode);
                        return new AlphaModulateEffect(nested);
                    }

                case 5:
                    ZeroParameters(p, 1);
                    return new AlphaModulateFixedEffect(_v.NonNegative(p, "the amount"));
                case 6:
                    ZeroParameters(p, 1);
                    return new AlphaReplaceEffect(_v.Unit(p, "the alpha"));
                case 7:
                    ZeroParameters(p, 1);
                    return new BiLevelEffect(_v.Unit(p, "the threshold"));
                case 8:
                    ZeroParameters(p, 1);
                    return new BlurImageEffect(_v.NonNegative(p, "the radius"), _v.Bool(r + Flag, "the grow flag"));
                case 9:
                    return new ColorChangeEffect(_v.Color(p, "the from color"), _v.Color(p + 16, "the to color"), _v.Bool(r + Flag, "the use-alpha flag"));
                case 10:
                    ZeroParameters(p, 4);
                    return new ColorReplaceEffect(_v.Color(p, "the color"));
                case 11:
                    return new DuotoneEffect(_v.Color(p, "the first color"), _v.Color(p + 16, "the second color"));
                case 12:
                    {
                        ZeroParameters(p, 0);
                        var blend = (BlendMode)_v.Enum(r + Blend, 15, "BlendMode");
                        int paint = _v.Index(r + Reference, Section(PsdlSectionKind.Paints).Count, "PAINTS");
                        _edges.Add(new Edge(imageNode, PaintNode(paint), false));
                        return new FillOverlayImageEffect(new PaintId(paint), blend);
                    }

                case 13:
                    ZeroParameters(p, 0);
                    return new GrayscaleEffect();
                case 14:
                    ZeroParameters(p, 2);
                    return new HslEffect(ReadHue(r + Reference), _v.F32(p, "the saturation"), _v.F32(p + 4, "the luminance"));
                case 15:
                    ZeroParameters(p, 2);
                    return new LuminanceEffect(_v.F32(p, "the brightness"), _v.F32(p + 4, "the contrast"));
                default:
                    ZeroParameters(p, 1);
                    return new TintEffect(ReadHue(r + Reference), _v.F32(p, "the amount"));
            }
        }

        private readonly Angle ReadHue(long offset)
        {
            uint units = _v.U32(offset);
            if (units >= HueUnitsPerTurn)
            {
                throw Fail(PsdlErrorClass.Malformed, offset, $"the hue is {units} units; it is less than {HueUnitsPerTurn}");
            }

            return new Angle((int)units);
        }

        // The parameters p_used to p7 of an image effect are unused and 0.
        private readonly void ZeroParameters(long p, int used)
        {
            _v.Zero(p + (4 * used), 4 * (8 - used), "a parameter that the image effect does not use");
        }

        // ---------------------------------------------------------------- glyph runs (sections 5.8 and 5.12)

        private void ReadGlyphGeometry()
        {
            PsdlSection runs = Section(PsdlSectionKind.GlyphRuns);
            PsdlSection glyphs = Section(PsdlSectionKind.Glyphs);
            int outlineCount = Section(PsdlSectionKind.GlyphOutlines).Count;
            _runEmSizes = new float[runs.Count];
            _runOrientations = new GlyphOrientation[runs.Count];
            _runStyles = new SyntheticStyle[runs.Count];
            _runGlyphFirst = new uint[runs.Count];
            _runGlyphCounts = new uint[runs.Count];
            _glyphForms = new VerticalGlyphForm[glyphs.Count];
            long cursor = 0;
            for (int i = 0; i < runs.Count; i++)
            {
                long r = runs.Record(i);
                uint first = _v.U32(r);
                uint count = _v.U32(r + 4);
                Tile(ref cursor, first, count, glyphs, r, "glyph", "GLYPHS");
                float emSize = _v.F32(r + 8, "the em size");
                if (!(emSize > 0f))
                {
                    throw Fail(PsdlErrorClass.Malformed, r + 8, $"the em size is {emSize}; it is greater than 0");
                }

                float boldWidth = _v.NonNegative(r + 12, "the synthetic bold width");
                float obliqueAngle = _v.F32(r + 16, "the synthetic oblique angle");
                if (!(Math.Abs(obliqueAngle) < MathF.PI / 2f))
                {
                    throw Fail(PsdlErrorClass.Malformed, r + 16, $"the oblique angle is {obliqueAngle}; its absolute value is below pi/2");
                }


                var orientation = (GlyphOrientation)_v.Enum(r + 20, 1, "GlyphOrientation");
                _v.Zero(r + 21, 3, "a reserved field of GLYPH_RUNS");
                for (long k = first; k < first + count; k++)
                {
                    long gr = glyphs.Record(k);
                    _v.Index(gr, outlineCount, "GLYPH_OUTLINES");
                    _v.Matrix(gr + 4, "the glyph matrix");
                    var form = (VerticalGlyphForm)_v.Enum(gr + 28, 1, "VerticalGlyphForm");
                    if (form != VerticalGlyphForm.Upright && orientation == GlyphOrientation.Horizontal)
                    {
                        throw Fail(PsdlErrorClass.Malformed, gr + 28, "a glyph of a horizontal run is not Upright");
                    }

                    _v.Zero(gr + 29, 3, "a reserved field of GLYPHS");
                    _glyphForms[k] = form;
                }

                _runEmSizes[i] = emSize;
                _runOrientations[i] = orientation;
                _runStyles[i] = new SyntheticStyle(boldWidth, obliqueAngle);
                _runGlyphFirst[i] = first;
                _runGlyphCounts[i] = count;
            }

            EndTiling(cursor, glyphs, "GLYPHS");
        }

        private void ReadGlyphRunInformation()
        {
            PsdlSection runs = Section(PsdlSectionKind.GlyphRuns);
            PsdlSection glyphs = Section(PsdlSectionKind.Glyphs);
            PsdlSection runInfo = Section(PsdlSectionKind.RunInfo);
            PsdlSection glyphInfo = Section(PsdlSectionKind.GlyphInfo);
            PsdlSection text = Section(PsdlSectionKind.RunText);
            if (runs.Count != 0 && !runInfo.Present)
            {
                throw Fail(PsdlErrorClass.Unsupported, runs.HeaderOffset, "the file has glyph runs but no glyph-run information (RUN_INFO), so it can be drawn but not read back into glyph runs");
            }

            if (runInfo.Count != runs.Count)
            {
                throw Fail(PsdlErrorClass.Malformed, runInfo.HeaderOffset, $"RUN_INFO has {runInfo.Count} records for the {runs.Count} records of GLYPH_RUNS");
            }

            if (glyphInfo.Count != glyphs.Count)
            {
                throw Fail(PsdlErrorClass.Malformed, glyphInfo.Present ? glyphInfo.HeaderOffset : runInfo.HeaderOffset, $"GLYPH_INFO has {glyphInfo.Count} records for the {glyphs.Count} records of GLYPHS");
            }

            _glyphRuns = new object[runs.Count];
            if (runs.Count != 0 && _options.FontFaceResolver is null)
            {
                throw Fail(PsdlErrorClass.Unsupported, runInfo.Record(0), "the file has glyph runs and the read options have no IFontFaceResolver to supply their faces");
            }

            var faces = new Dictionary<FontFaceIdentity, IFontFaceRef>();
            long textCursor = 0;
            for (int i = 0; i < runs.Count; i++)
            {
                long r = runInfo.Record(i);
                string family = RequireString(r, "the font family");
                uint weight = _v.U32(r + 4);
                if (weight is < FontFaceIdentity.MinWeight or > FontFaceIdentity.MaxWeight)
                {
                    throw Fail(PsdlErrorClass.Malformed, r + 4, $"the font weight is {weight}; it is 1 to 1000");
                }

                int faceIndex = _v.Int31(r + 8, "face_index");
                var stretch = (FontFaceStretch)_v.Enum(r + 12, 9, "FontFaceStretch", 1);
                var style = (FontFaceStyle)_v.Enum(r + 13, 2, "FontFaceStyle");
                byte bidiLevel = _v.U8(r + 14);
                if (bidiLevel > GlyphRun.MaxBidiLevel)
                {
                    throw Fail(PsdlErrorClass.Malformed, r + 14, $"the bidi level is {bidiLevel}; it is 0 to {GlyphRun.MaxBidiLevel}");
                }

                _v.Zero(r + 15, 1, "a reserved field of RUN_INFO");
                PointF origin = _v.Point(r + 16, "the run origin");
                string? language = GetString(r + 24, true, "the run language");
                uint textFirst = _v.U32(r + 28);
                uint textLength = _v.U32(r + 32);
                Tile(ref textCursor, textFirst, textLength, text, r + 28, "run text", "RUN_TEXT");
                _v.Zero(r + 36, 4, "a reserved field of RUN_INFO");
                ReadOnlySpan<byte> hash = _v.Slice(r + 40, FontFaceIdentity.ContentHashLength);

                try
                {
                    var identity = FontFaceIdentity.Create(family, (int)weight, stretch, style, faceIndex, hash);
                    if (!faces.TryGetValue(identity, out IFontFaceRef? face))
                    {
                        face = _options.FontFaceResolver!.Resolve(identity)
                            ?? throw Fail(PsdlErrorClass.Unsupported, r, $"the font face resolver does not know the face \"{family}\" of glyph run {i}");
                        faces.Add(identity, face);
                    }

                    string sourceText = ReadRunText(text, textFirst, textLength);
                    uint glyphFirst = _runGlyphFirst[i];
                    uint[] glyphIds = new uint[_runGlyphCounts[i]];
                    float[] advances = new float[glyphIds.Length];
                    var offsets = new PointF[glyphIds.Length];
                    var clusters = new GlyphCluster[glyphIds.Length];
                    for (int k = 0; k < glyphIds.Length; k++)
                    {
                        long g = glyphInfo.Record(glyphFirst + k);
                        glyphIds[k] = _v.U32(g);
                        advances[k] = _v.F32(g + 4, "the glyph advance");
                        offsets[k] = _v.Point(g + 8, "the glyph offset");
                        uint clusterStart = _v.U32(g + 16);
                        uint clusterLength = _v.U32(g + 20);
                        if ((ulong)clusterStart + clusterLength > textLength)
                        {
                            throw Fail(PsdlErrorClass.Malformed, g + 16, $"the cluster of {clusterLength} code units from {clusterStart} runs past the {textLength} code units of the run's text");
                        }

                        clusters[k] = new GlyphCluster((int)clusterStart, (int)clusterLength);
                    }

                    _glyphRuns[i] = GlyphRun.Create(
                        face,
                        _runEmSizes[i],
                        glyphIds,
                        GlyphPositions.Create(advances, offsets),
                        origin,
                        _runOrientations[i],
                        bidiLevel,
                        language,
                        sourceText,
                        clusters,
                        _glyphForms.AsSpan((int)glyphFirst, glyphIds.Length),
                        _runStyles[i]);
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"glyph run {i} is invalid: {e.Message}");
                }
            }

            EndTiling(textCursor, text, "RUN_TEXT");
        }

        private readonly string ReadRunText(PsdlSection text, uint first, uint length)
        {
            if (length == 0)
            {
                return string.Empty;
            }

            ReadOnlySpan<byte> bytes = _v.Slice(text.Record(first), (long)length * 2);
            char[] chars = new char[length];
            for (int k = 0; k < chars.Length; k++)
            {
                chars[k] = (char)(bytes[2 * k] | (bytes[(2 * k) + 1] << 8));
            }

            return new string(chars);
        }

        // ---------------------------------------------------------------- layers (section 5.9)

        private void ReadMasks()
        {
            PsdlSection masks = Section(PsdlSectionKind.Masks);
            int subListCount = Section(PsdlSectionKind.SubLists).Count;
            _masks = new SoftMask[masks.Count];
            _maskSubLists = new int[masks.Count];
            for (int i = 0; i < masks.Count; i++)
            {
                long r = masks.Record(i);
                var kind = (SoftMaskKind)_v.Enum(r, 1, "SoftMaskKind");
                bool hasTable = _v.Bool(r + 1, "has_table");
                _v.Zero(r + 2, 2, "a reserved field of MASKS");
                int subList = _v.Index(r + 4, subListCount, "SUBLISTS");
                _v.Zero(r + 24, 8, "a reserved field of MASKS");
                ReadOnlySpan<byte> table = default;
                if (hasTable)
                {
                    table = _v.Slice(r + 32, SoftMask.TransferTableLength);
                }
                else
                {
                    _v.Zero(r + 32, SoftMask.TransferTableLength, "the transfer table of a mask without one");
                }

                try
                {
                    if (kind == SoftMaskKind.Alpha)
                    {
                        _v.Zero(r + 8, 16, "the backdrop of an alpha mask");
                        _masks[i] = SoftMask.CreateAlpha(new SubListId(subList), table);
                    }
                    else if (!hasTable && !_v.Slice(r + 8, 16).ContainsAnyExcept((byte)0))
                    {
                        // A luminosity mask without a backdrop color stores 0 (docs/formats/psdl.md section 5.9).
                        _masks[i] = SoftMask.CreateLuminosity(new SubListId(subList));
                    }
                    else
                    {
                        _masks[i] = SoftMask.CreateLuminosity(new SubListId(subList), _v.Color(r + 8, "the backdrop color"), table);
                    }
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"mask {i} is invalid: {e.Message}");
                }

                _maskSubLists[i] = subList;
            }
        }

        private void ReadEffects()
        {
            PsdlSection effects = Section(PsdlSectionKind.Effects);
            _effects = new Effect[effects.Count];
            _effectPaints = new int[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                long r = effects.Record(i);
                _effectPaints[i] = -1;
                try
                {
                    _effects[i] = ReadEffect(i, r);
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"layer effect {i} is invalid: {e.Message}");
                }
            }
        }

        private Effect ReadEffect(int index, long r)
        {
            long p = r + 8;
            var kind = (EffectKind)_v.Enum(r, 6, "EffectKind");
            if (kind is not (EffectKind.OuterShadow or EffectKind.Reflection))
            {
                _v.Zero(r + 1, 1, "the alignment of an effect that has none");
            }

            if (kind is not (EffectKind.OuterShadow or EffectKind.Reflection or EffectKind.Blur))
            {
                _v.Zero(r + 2, 1, "the flag of an effect that has none");
            }

            if (kind != EffectKind.FillOverlay)
            {
                _v.Zero(r + 3, 5, "the blend mode and ref of an effect other than FillOverlay");
            }

            switch (kind)
            {
                case EffectKind.OuterShadow:
                    _v.Zero(p + 44, 4, "a parameter that the effect does not use");
                    return new OuterShadowEffect(
                        _v.Color(p, "the shadow color"),
                        _v.F32(p + 16, "the blur radius"),
                        _v.F32(p + 20, "the distance"),
                        _v.F32(p + 24, "the direction"),
                        _v.F32(p + 28, "the scale x"),
                        _v.F32(p + 32, "the scale y"),
                        _v.F32(p + 36, "the skew x"),
                        _v.F32(p + 40, "the skew y"),
                        (EffectAlignment)_v.Enum(r + 1, 8, "EffectAlignment"),
                        _v.Bool(r + 2, "rotate_with_shape"));
                case EffectKind.InnerShadow:
                    _v.Zero(p + 28, 20, "a parameter that the effect does not use");
                    return new InnerShadowEffect(_v.Color(p, "the shadow color"), _v.F32(p + 16, "the blur radius"), _v.F32(p + 20, "the distance"), _v.F32(p + 24, "the direction"));
                case EffectKind.Glow:
                    _v.Zero(p + 20, 28, "a parameter that the effect does not use");
                    return new GlowEffect(_v.Color(p, "the glow color"), _v.F32(p + 16, "the radius"));
                case EffectKind.SoftEdge:
                    _v.Zero(p + 4, 44, "a parameter that the effect does not use");
                    return new SoftEdgeEffect(_v.F32(p, "the radius"));
                case EffectKind.Reflection:
                    return new ReflectionEffect(
                        _v.F32(p, "the blur radius"),
                        _v.F32(p + 4, "the start opacity"),
                        _v.F32(p + 8, "the end opacity"),
                        _v.F32(p + 12, "the start position"),
                        _v.F32(p + 16, "the end position"),
                        _v.F32(p + 20, "the distance"),
                        _v.F32(p + 24, "the direction"),
                        _v.F32(p + 28, "the fade direction"),
                        _v.F32(p + 32, "the scale x"),
                        _v.F32(p + 36, "the scale y"),
                        _v.F32(p + 40, "the skew x"),
                        _v.F32(p + 44, "the skew y"),
                        (EffectAlignment)_v.Enum(r + 1, 8, "EffectAlignment"),
                        _v.Bool(r + 2, "rotate_with_shape"));
                case EffectKind.Blur:
                    _v.Zero(p + 4, 44, "a parameter that the effect does not use");
                    return new BlurEffect(_v.F32(p, "the radius"), _v.Bool(r + 2, "the grow flag"));
                default:
                    {
                        _v.Zero(p, 48, "a parameter that the effect does not use");
                        var blend = (BlendMode)_v.Enum(r + 3, 15, "BlendMode");
                        int paint = _v.Index(r + 4, Section(PsdlSectionKind.Paints).Count, "PAINTS");
                        _effectPaints[index] = paint;
                        return new FillOverlayEffect(new PaintId(paint), blend);
                    }
            }
        }

        private void ReadLayers()
        {
            PsdlSection layers = Section(PsdlSectionKind.Layers);
            PsdlSection effects = Section(PsdlSectionKind.Effects);
            int pathCount = Section(PsdlSectionKind.Paths).Count;
            _layers = new LayerParams[layers.Count];
            _layerMasks = new int[layers.Count];
            _layerEffectFirst = new uint[layers.Count];
            _layerEffectCounts = new uint[layers.Count];
            _layerUsed = new bool[layers.Count];
            long cursor = 0;
            for (int i = 0; i < layers.Count; i++)
            {
                long r = layers.Record(i);
                float opacity = _v.Unit(r, "the layer opacity");
                var blend = (BlendMode)_v.Enum(r + 4, 15, "BlendMode");
                bool isolated = _v.Bool(r + 5, "isolated");
                bool hasBounds = _v.Bool(r + 6, "has_bounds");
                _v.Zero(r + 7, 1, "a reserved field of LAYERS");
                int? clip = _v.OptionalIndex(r + 8, pathCount, "PATHS");
                int? mask = _v.OptionalIndex(r + 12, _masks.Length, "MASKS");
                uint effectFirst = _v.U32(r + 16);
                uint effectCount = _v.U32(r + 20);
                Tile(ref cursor, effectFirst, effectCount, effects, r + 16, "layer effect", "EFFECTS");
                RectangleF? bounds = null;
                if (hasBounds)
                {
                    bounds = _v.SizedRect(r + 24, "the layer bounds");
                }
                else
                {
                    _v.Zero(r + 24, 16, "the bounds of a layer without them");
                }

                CompositeOperator composite = ReadComposite(i, r, layers.Stride);

                try
                {
                    EffectStack? stack = effectCount == 0 ? null : EffectStack.Create(_effects.AsSpan((int)effectFirst, (int)effectCount));
                    _layers[i] = new LayerParams(
                        opacity,
                        blend,
                        isolated,
                        clip is { } c ? new PathId(c) : null,
                        mask is { } m ? _masks[m] : null,
                        stack,
                        bounds,
                        composite);
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"layer {i} is invalid: {e.Message}");
                }

                _layerMasks[i] = mask ?? -1;
                _layerEffectFirst[i] = effectFirst;
                _layerEffectCounts[i] = effectCount;
            }

            EndTiling(cursor, effects, "EFFECTS");
        }

        // The composite operator of a layer (minor version 1): the byte at record offset 40 followed by three reserved bytes. A record of the
        // 40 bytes of minor version 0 has none and means SourceOver; an operator other than SourceOver in a file of minor version 0 is a value
        // that the file's version does not define.
        private readonly CompositeOperator ReadComposite(int index, long r, int stride)
        {
            if (stride < KnownSize(PsdlSectionKind.Layers))
            {
                return CompositeOperator.SourceOver;
            }

            var composite = (CompositeOperator)_v.Enum(r + 40, (int)CompositeOperator.PlusLighter, "CompositeOperator");
            _v.Zero(r + 41, 3, "a reserved field of LAYERS");
            if (composite != CompositeOperator.SourceOver && _v.FileMinor < PsdlWriter.SweepAndCompositeMinorVersion)
            {
                throw Fail(PsdlErrorClass.Malformed, r + 40, $"layer {index} has the composite operator {(int)composite}, which minor version {PsdlWriter.SweepAndCompositeMinorVersion} defines; the file is of minor version {_v.FileMinor}");
            }

            return composite;
        }

        // ---------------------------------------------------------------- links, tags, element annotations and bounds (sections 5.10 and 5.11)

        private void ReadLinks()
        {
            PsdlSection links = Section(PsdlSectionKind.Links);
            _links = new object[links.Count];
            for (int i = 0; i < links.Count; i++)
            {
                long r = links.Record(i);
                var kind = (LinkTargetKind)_v.Enum(r, 3, "LinkKind");
                NamedAction action = default;
                if (kind == LinkTargetKind.NamedAction)
                {
                    action = (NamedAction)_v.Enum(r + 1, 4, "NamedAction");
                    _v.Zero(r + 4, 4, "a field that a named action does not use");
                }
                else
                {
                    _v.Zero(r + 1, 1, "the named action of another link target");
                }

                _v.Zero(r + 2, 2, "a reserved field of LINKS");
                if (kind != LinkTargetKind.Email)
                {
                    _v.Zero(r + 8, 4, "the subject of a link target that is no e-mail");
                }

                _v.Zero(r + 12, 4, "a reserved field of LINKS");
                string? tip = links.Stride >= 20 ? GetScreenTip(r + 16) : null;
                try
                {
                    _links[i] = kind switch
                    {
                        LinkTargetKind.Uri => LinkTarget.ToUri(RequireString(r + 4, "the URI of a link"), tip),
                        LinkTargetKind.Page => LinkTarget.ToPage(_v.I32(r + 4), tip),
                        LinkTargetKind.NamedAction => LinkTarget.ToAction(action, tip),
                        _ => LinkTarget.ToEmail(RequireString(r + 4, "the address of a link"), GetString(r + 8, true, "the subject of a link"), tip),
                    };
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"link target {i} is invalid: {e.Message}");
                }
            }
        }

        // A string index plus 1, or 0 for none.
        private string? GetScreenTip(long offset)
        {
            uint value = _v.U32(offset);
            if (value == 0)
            {
                return null;
            }

            RequireMinorVersion2(offset, "a screen tip");
            int count = Section(PsdlSectionKind.StringIndex).Count;
            return value > (uint)count
                ? throw Fail(PsdlErrorClass.Malformed, offset, $"the screen tip is string {value - 1}, but STRING_INDEX has {count} records")
                : GetStringAt((int)value - 1);
        }

        private readonly void RequireMinorVersion2(long offset, string what)
        {
            if (_v.FileMinor < PsdlWriter.TipAndTableMinorVersion)
            {
                throw Fail(PsdlErrorClass.Malformed, offset, $"the record has {what}, which minor version {PsdlWriter.TipAndTableMinorVersion} defines; the file is of minor version {_v.FileMinor}");
            }
        }

        // The attributes of table cells and lists that minor version 2 appended to a tag; 0 means that one is not given.
        private readonly (TableHeaderScope? Scope, ListNumbering? Numbering, int? Rows, int? Columns) ReadTableAttributes(long offset)
        {
            byte scope = _v.Enum(offset, 3, "TableHeaderScope");
            byte numbering = _v.Enum(offset + 1, 9, "ListNumbering");
            _v.Zero(offset + 2, 2, "a reserved field of TAGS");
            int rows = _v.I32(offset + 4);
            int columns = _v.I32(offset + 8);
            if (scope != 0 || numbering != 0 || rows != 0 || columns != 0)
            {
                RequireMinorVersion2(offset, "an attribute of a table cell or a list");
            }

            return (
                scope == 0 ? null : (TableHeaderScope)(scope - 1),
                numbering == 0 ? null : (ListNumbering)(numbering - 1),
                rows == 0 ? null : rows,
                columns == 0 ? null : columns);
        }

        private void ReadTags()
        {
            PsdlSection tags = Section(PsdlSectionKind.Tags);
            PsdlSection content = Section(PsdlSectionKind.AssociatedContent);
            PsdlSection contentBytes = Section(PsdlSectionKind.ContentBytes);
            _tags = new object[tags.Count];
            long contentCursor = 0;
            long byteCursor = 0;
            for (int i = 0; i < tags.Count; i++)
            {
                long r = tags.Record(i);
                var role = (StructureRole)_v.Enum(r, 24, "StructureRole");
                _v.Zero(r + 1, 1, "a reserved field of TAGS");
                ushort flags = _v.U16(r + 2);
                if ((flags & ~3) != 0)
                {
                    throw Fail(_v.UnknownValueClass, r + 2, $"the tag flags are 0x{flags:x4}; only bits 0 and 1 are defined");
                }

                string? alternateText = GetString(r + 4, true, "the alternate text");
                string? actualText = GetString(r + 8, true, "the actual text");
                string? language = GetString(r + 12, true, "the tag language");
                string? title = GetString(r + 16, true, "the tag title");
                RectangleF? boundingBox = null;
                if ((flags & 1) != 0)
                {
                    boundingBox = _v.SizedRect(r + 20, "the bounding box");
                }
                else
                {
                    _v.Zero(r + 20, 16, "the bounding box of a tag without one");
                }

                int? order = null;
                if ((flags & 2) != 0)
                {
                    order = _v.I32(r + 36);
                }
                else
                {
                    _v.Zero(r + 36, 4, "the reading order of a tag without one");
                }

                (TableHeaderScope? Scope, ListNumbering? Numbering, int? Rows, int? Columns) table = tags.Stride >= 60 ? ReadTableAttributes(r + 48) : default;
                uint contentFirst = _v.U32(r + 40);
                uint contentCount = _v.U32(r + 44);
                Tile(ref contentCursor, contentFirst, contentCount, content, r + 40, "associated content", "ASSOCIATED_CONTENT");
                var items = new AssociatedContent[contentCount];
                long total = 0;
                for (int k = 0; k < items.Length; k++)
                {
                    long c = content.Record(contentFirst + k);
                    string mediaType = RequireString(c, "the media type");
                    string? name = GetString(c + 4, true, "the content name");
                    uint byteFirst = _v.U32(c + 8);
                    uint byteLength = _v.U32(c + 12);
                    Tile(ref byteCursor, byteFirst, byteLength, contentBytes, c + 8, "content byte", "CONTENT_BYTES");
                    total += byteLength;
                    if (byteLength > Building.BuilderLimits.AssociatedContentItemLimit || total > Building.BuilderLimits.AssociatedContentListLimit)
                    {
                        throw Fail(
                            PsdlErrorClass.Limit,
                            c + 12,
                            $"the associated content of tag {i} is above the limit of {Building.BuilderLimits.AssociatedContentItemLimit} bytes per item and {Building.BuilderLimits.AssociatedContentListLimit} bytes per tag");
                    }

                    try
                    {
                        items[k] = AssociatedContent.Create(mediaType, _v.Slice(contentBytes.Record(byteFirst), byteLength), name);
                    }
                    catch (ArgumentException e)
                    {
                        throw Fail(PsdlErrorClass.Malformed, c, $"associated content item {contentFirst + k} is invalid: {e.Message}");
                    }
                }

                try
                {
                    _tags[i] = new StructureTag(role, alternateText, actualText, language, title, boundingBox, items, order, table.Scope, table.Rows, table.Columns, table.Numbering);
                }
                catch (ArgumentException e)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"tag {i} is invalid: {e.Message}");
                }
            }

            EndTiling(contentCursor, content, "ASSOCIATED_CONTENT");
            EndTiling(byteCursor, contentBytes, "CONTENT_BYTES");
        }

        private void ReadElements()
        {
            PsdlSection elements = Section(PsdlSectionKind.Elements);
            _elements = new string[elements.Count];
            for (int i = 0; i < elements.Count; i++)
            {
                long r = elements.Record(i);
                string elementRef = RequireString(r, "the element ref");
                if (elementRef.Length == 0)
                {
                    throw Fail(PsdlErrorClass.Malformed, r, $"element annotation {i} has an empty element ref");
                }

                _elements[i] = elementRef;
            }
        }

        private void ReadBounds()
        {
            PsdlSection bounds = Section(PsdlSectionKind.Bounds);
            if (!bounds.Present)
            {
                return;
            }

            if (bounds.Count != _pageCommandCount)
            {
                throw Fail(PsdlErrorClass.Malformed, bounds.HeaderOffset, $"BOUNDS has {bounds.Count} entries for the {_pageCommandCount} commands of the page");
            }

            _bounds = new RectangleF[bounds.Count];
            for (int i = 0; i < _bounds.Length; i++)
            {
                _bounds[i] = _v.SizedRect(bounds.Record(i), "the command bounds");
            }
        }

        // ---------------------------------------------------------------- command streams (section 6)

        // Decodes one stream of COMMANDS; node is the sub-list whose stream it is, or -1 for the page.
        private (Command[] Commands, CommandPayloads Payloads) ReadStream(uint offset, uint byteLength, uint commandCount, int node, long countField)
        {
            if (commandCount > byteLength)
            {
                throw Fail(PsdlErrorClass.Malformed, countField, $"the stream declares {commandCount} commands in {byteLength} bytes; every command takes at least 1 byte");
            }

            PsdlSection section = Section(PsdlSectionKind.Commands);
            int pathCount = Section(PsdlSectionKind.Paths).Count;
            int paintCount = Section(PsdlSectionKind.Paints).Count;
            var commands = new Command[commandCount];
            var payloads = new CommandPayloadWriter();
            var scopes = new List<(Opcode Opcode, int Index, long Offset)>();
            long position = section.Record(offset);
            long end = position + byteLength;
            int count = 0;
            while (position < end)
            {
                if (count == commands.Length)
                {
                    throw Fail(PsdlErrorClass.Malformed, position, $"bytes remain after the {commandCount} commands that the stream declares");
                }

                byte value = _v.U8(position);
                if (value == 0 || value > (byte)Command.MaxOpcode)
                {
                    throw Fail(value == 0 ? PsdlErrorClass.Malformed : _v.UnknownValueClass, position, $"command {count} has the opcode {value}, which format version 1.{PsdlWriter.MinorVersion} does not define");
                }

                var opcode = (Opcode)value;
                int length = PsdlCommandWriter.PayloadLength(opcode);
                if (position + 1 + length > end)
                {
                    throw Fail(PsdlErrorClass.Malformed, position, $"the payload of command {count} ({opcode}) runs past the end of its stream");
                }

                long p = position + 1;
                Command command;
                switch (opcode)
                {
                    case Opcode.PushTransform:
                        command = payloads.PushTransform(_v.Matrix(p, "the transform"));
                        break;
                    case Opcode.PushClip:
                        command = Command.PushClip(new PathId(_v.Index(p, pathCount, "PATHS")), (FillRule)_v.Enum(p + 4, 1, "FillRule"), _v.Bool(p + 5, "antialias"));
                        break;
                    case Opcode.PushClipGlyphs:
                        command = Command.PushClipGlyphs(new GlyphRunId(_v.Index(p, _glyphRuns.Length, "GLYPH_RUNS")));
                        break;
                    case Opcode.PushLayer:
                        {
                            int layer = _v.Index(p, _layers.Length, "LAYERS");
                            if (_layerUsed[layer])
                            {
                                throw Fail(PsdlErrorClass.Malformed, p, $"LAYERS record {layer} is named by an earlier PushLayer; layer records are not shared");
                            }

                            _layerUsed[layer] = true;
                            if (node >= 0)
                            {
                                AddLayerEdges(node, layer);
                            }

                            command = payloads.PushLayer(_layers[layer]);
                            break;
                        }

                    case Opcode.FillPath:
                        {
                            var path = new PathId(_v.Index(p, pathCount, "PATHS"));
                            int paint = _v.Index(p + 4, paintCount, "PAINTS");
                            AddEdge(node, PaintNode(paint), true);
                            command = Command.FillPath(path, new PaintId(paint), (FillRule)_v.Enum(p + 8, 1, "FillRule"));
                            break;
                        }

                    case Opcode.StrokePath:
                        {
                            var path = new PathId(_v.Index(p, pathCount, "PATHS"));
                            var stroke = new StrokeId(_v.Index(p + 4, _strokes.Length, "STROKES"));
                            int paint = _v.Index(p + 8, paintCount, "PAINTS");
                            AddEdge(node, PaintNode(paint), true);
                            command = Command.StrokePath(path, stroke, new PaintId(paint));
                            break;
                        }

                    case Opcode.DrawImage:
                        {
                            int image = _v.Index(p, _images.Length, "IMAGES");
                            Matrix3x2 transform = _v.Matrix(p + 4, "the image matrix");
                            RectangleF sourceRect = _v.SizedRect(p + 28, "the source rect");
                            float opacity = _v.Unit(p + 44, "the image opacity");
                            var interpolation = (ImageInterpolation)_v.Enum(p + 48, 3, "ImageInterpolation");
                            AddEdge(node, ImageNode(image), false);
                            command = payloads.DrawImage(new ImageId(image), transform, sourceRect, interpolation, opacity);
                            break;
                        }

                    case Opcode.DrawGlyphRun:
                        {
                            var run = new GlyphRunId(_v.Index(p, _glyphRuns.Length, "GLYPH_RUNS"));
                            int? fill = _v.OptionalIndex(p + 4, paintCount, "PAINTS");
                            int? stroke = _v.OptionalIndex(p + 8, _strokes.Length, "STROKES");
                            int? strokePaint = _v.OptionalIndex(p + 12, paintCount, "PAINTS");
                            if (stroke.HasValue != strokePaint.HasValue)
                            {
                                throw Fail(PsdlErrorClass.Malformed, p + 8, "a glyph-run stroke has a stroke style without a paint or a paint without a stroke style");
                            }

                            if (fill is { } f)
                            {
                                AddEdge(node, PaintNode(f), true);
                            }

                            if (strokePaint is { } s)
                            {
                                AddEdge(node, PaintNode(s), true);
                            }

                            command = payloads.DrawGlyphRun(
                                run,
                                fill is { } fillPaint ? new PaintId(fillPaint) : null,
                                stroke is { } strokeStyle ? new StrokeId(strokeStyle) : null,
                                strokePaint is { } outlinePaint ? new PaintId(outlinePaint) : null);
                            break;
                        }

                    case Opcode.DrawList:
                        {
                            int subList = _v.Index(p, _subListOffsets.Length, "SUBLISTS");
                            AddEdge(node, subList, true);
                            command = payloads.DrawList(new SubListId(subList), _v.Matrix(p + 4, "the sub-list matrix"));
                            break;
                        }

                    case Opcode.BeginTag:
                        command = Command.BeginTag(new TagId(_v.Index(p, _tags.Length, "TAGS")));
                        break;
                    case Opcode.BeginArtifact:
                        command = Command.BeginArtifact((ArtifactKind)_v.Enum(p, 2, "ArtifactKind"));
                        break;
                    case Opcode.Link:
                        {
                            var region = new PathId(_v.Index(p, pathCount, "PATHS"));
                            command = Command.Link(region, new LinkId(_v.Index(p + 4, Section(PsdlSectionKind.Links).Count, "LINKS")));
                            break;
                        }

                    case Opcode.BeginElement:
                        command = payloads.BeginElement(_elements[_v.Index(p, _elements.Length, "ELEMENTS")]);
                        break;
                    case Opcode.PopTransform:
                        command = Command.PopTransform();
                        break;
                    case Opcode.PopClip:
                        command = Command.PopClip();
                        break;
                    case Opcode.PopLayer:
                        command = Command.PopLayer();
                        break;
                    case Opcode.EndTag:
                        command = Command.EndTag();
                        break;
                    case Opcode.EndArtifact:
                        command = Command.EndArtifact();
                        break;
                    default:
                        command = Command.EndElement();
                        break;
                }

                if (OpenerOf(opcode) is { } opener)
                {
                    if (scopes.Count == 0)
                    {
                        throw Fail(PsdlErrorClass.Malformed, position, $"command {count} ({opcode}) closes a scope, but no scope is open");
                    }

                    (Opcode innermost, int openedBy, _) = scopes[^1];
                    if (innermost != opener && !(opener == Opcode.PushClip && innermost == Opcode.PushClipGlyphs))
                    {
                        throw Fail(PsdlErrorClass.Malformed, position, $"command {count} ({opcode}) closes the {innermost} scope that command {openedBy} opened");
                    }

                    scopes.RemoveAt(scopes.Count - 1);
                }
                else if (opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement)
                {
                    scopes.Add((opcode, count, position));
                }

                commands[count++] = command;
                position = p + length;
            }

            if (count != commands.Length)
            {
                throw Fail(PsdlErrorClass.Malformed, end, $"the stream ends after {count} commands; it declares {commandCount}");
            }

            if (scopes.Count != 0)
            {
                (Opcode open, int openedBy, long at) = scopes[^1];
                throw Fail(PsdlErrorClass.Malformed, at, $"command {openedBy} ({open}) opens a scope that the stream leaves open");
            }

            return (commands, payloads.Build());
        }

        // The command that opens the scope a closing command closes; PopClip also closes a PushClipGlyphs scope.
        private static Opcode? OpenerOf(Opcode opcode)
        {
            return opcode switch
            {
                Opcode.PopTransform => Opcode.PushTransform,
                Opcode.PopClip => Opcode.PushClip,
                Opcode.PopLayer => Opcode.PushLayer,
                Opcode.EndTag => Opcode.BeginTag,
                Opcode.EndArtifact => Opcode.BeginArtifact,
                Opcode.EndElement => Opcode.BeginElement,
                _ => null,
            };
        }

        // ---------------------------------------------------------------- the sub-list graph (section 9.3)

        private readonly int PaintNode(int paint)
        {
            return _sections[(int)PsdlSectionKind.SubLists].Count + paint;
        }

        private readonly int ImageNode(int image)
        {
            return _sections[(int)PsdlSectionKind.SubLists].Count + _sections[(int)PsdlSectionKind.Paints].Count + image;
        }

        private readonly void AddEdge(int from, int to, bool builder)
        {
            if (from >= 0)
            {
                _edges.Add(new Edge(from, to, builder));
            }
        }

        private readonly void AddLayerEdges(int node, int layer)
        {
            if (_layerMasks[layer] is int mask and >= 0)
            {
                _edges.Add(new Edge(node, _maskSubLists[mask], true));
            }

            uint first = _layerEffectFirst[layer];
            for (uint k = first; k < first + _layerEffectCounts[layer]; k++)
            {
                if (_effectPaints[k] >= 0)
                {
                    _edges.Add(new Edge(node, PaintNode(_effectPaints[k]), true));
                }
            }
        }

        // Checks that the references between sub-lists, paints and images are acyclic and that no sub-list is deeper than MaxSubListDepth
        // (section 9.3), and returns the depth of every sub-list as the display-list builder counts it (SubList.Depth).
        private readonly int[] ComputeSubListDepths()
        {
            int subListCount = _sections[(int)PsdlSectionKind.SubLists].Count;
            int nodeCount = ImageNode(_sections[(int)PsdlSectionKind.Images].Count);
            int[] firstEdge = new int[nodeCount + 1];
            foreach (Edge edge in _edges)
            {
                firstEdge[edge.From + 1]++;
            }

            for (int i = 0; i < nodeCount; i++)
            {
                firstEdge[i + 1] += firstEdge[i];
            }

            int[] targets = new int[_edges.Count];
            bool[] builderEdges = new bool[_edges.Count];
            int[] fill = new int[nodeCount];
            foreach (Edge edge in _edges)
            {
                int at = firstEdge[edge.From] + fill[edge.From]++;
                targets[at] = edge.To;
                builderEdges[at] = edge.Builder;
            }

            // 0: not visited, 1: on the stack, 2: done.
            byte[] state = new byte[nodeCount];
            int[] depth = new int[nodeCount];
            int[] builderDepth = new int[nodeCount];
            int[] stackNodes = new int[nodeCount];
            int[] stackEdges = new int[nodeCount];
            for (int root = 0; root < nodeCount; root++)
            {
                if (state[root] != 0)
                {
                    continue;
                }

                int top = 0;
                stackNodes[0] = root;
                stackEdges[0] = firstEdge[root];
                state[root] = 1;
                while (top >= 0)
                {
                    int node = stackNodes[top];
                    if (stackEdges[top] < firstEdge[node + 1])
                    {
                        int next = targets[stackEdges[top]++];
                        if (state[next] == 1)
                        {
                            throw Fail(PsdlErrorClass.Malformed, NodeOffset(node), $"the references between sub-lists, paints and images form a cycle through {NodeName(node)} and {NodeName(next)}");
                        }

                        if (state[next] == 0)
                        {
                            state[next] = 1;
                            top++;
                            stackNodes[top] = next;
                            stackEdges[top] = firstEdge[next];
                        }

                        continue;
                    }

                    int deepest = 0;
                    int deepestBuilder = 0;
                    for (int e = firstEdge[node]; e < firstEdge[node + 1]; e++)
                    {
                        deepest = Math.Max(deepest, depth[targets[e]]);
                        if (builderEdges[e])
                        {
                            deepestBuilder = Math.Max(deepestBuilder, builderDepth[targets[e]]);
                        }
                    }

                    if (node < subListCount)
                    {
                        depth[node] = deepest + 1;
                        builderDepth[node] = deepestBuilder + 1;
                        if (depth[node] > _limits.MaxSubListDepth)
                        {
                            throw Fail(PsdlErrorClass.Limit, NodeOffset(node), $"sub-list {node} is nested {depth[node]} levels deep, more than the MaxSubListDepth limit of {_limits.MaxSubListDepth}");
                        }
                    }
                    else
                    {
                        depth[node] = deepest;
                        builderDepth[node] = deepestBuilder;
                    }

                    state[node] = 2;
                    top--;
                }
            }

            return builderDepth.AsSpan(0, subListCount).ToArray();
        }

        private readonly long NodeOffset(int node)
        {
            int subLists = _sections[(int)PsdlSectionKind.SubLists].Count;
            int paints = _sections[(int)PsdlSectionKind.Paints].Count;
            return node < subLists ? _sections[(int)PsdlSectionKind.SubLists].Record(node)
                : node < subLists + paints ? _sections[(int)PsdlSectionKind.Paints].Record(node - subLists)
                : _sections[(int)PsdlSectionKind.Images].Record(node - subLists - paints);
        }

        private readonly string NodeName(int node)
        {
            int subLists = _sections[(int)PsdlSectionKind.SubLists].Count;
            int paints = _sections[(int)PsdlSectionKind.Paints].Count;
            return node < subLists ? string.Create(CultureInfo.InvariantCulture, $"sub-list {node}")
                : node < subLists + paints ? string.Create(CultureInfo.InvariantCulture, $"paint {node - subLists}")
                : string.Create(CultureInfo.InvariantCulture, $"image {node - subLists - paints}");
        }
    }
}
