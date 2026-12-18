// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;
using CharacterMapping = PowerSharp.Text.Embedding.TrueTypeSubsetWriter.CharacterMapping;
using GlyphBox = PowerSharp.Text.Embedding.TrueTypeSubsetWriter.GlyphBox;
using SubsetBounds = PowerSharp.Text.Embedding.TrueTypeSubsetWriter.SubsetBounds;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Writes the subset of a face with CFF outlines (chapter 12 section 6.18.3, FR-LYT-360, FR-LYT-361; Adobe Technical Notes #5176 and
/// #5177): the glyph collection, the tables without outlines and the read-back are those of <see cref="TrueTypeSubsetWriter"/>; this
/// class adds the glyphs that accented characters (<c>seac</c>) compose and writes the <c>CFF </c> and <c>VORG</c> tables.
/// </summary>
/// <remarks>
/// <para>
/// Every kept glyph is run once through the Type 2 interpreter with a tracer, which records the global and local subroutines the glyph
/// calls, with the subroutine numbers the interpreter computes. By default the subroutines keep their numbers, so that no charstring
/// changes: a subroutine no kept glyph reaches becomes a one-byte <c>return</c>, and the unreached subroutines at the end of an INDEX
/// are left out as long as the bias (TN5177 section 4.7) stays the same. With <see cref="SubsetRequest.Desubroutinize"/> every
/// charstring is written as the tokens it executes, with each call replaced by the subroutine it runs (the number before the call
/// left out, or <c>drop</c> when it was computed) and no subroutines at all; when a glyph would then exceed the 65,535 bytes a
/// charstring may have (TN5177, Appendix B) or the charstrings together would exceed <c>Font.MaxFileSize</c>, the subset keeps its
/// subroutines instead.
/// </para>
/// <para>
/// The charset, encoding, FDSelect and offsets are rebuilt: the charset keeps the SID or CID of every subset glyph (a placeholder of
/// <see cref="SubsetRequest.RetainGlyphIds"/> keeps that of its glyph ID), the String INDEX keeps only the strings the DICTs and the
/// charset use, a predefined encoding stays predefined and a custom one becomes supplements that map its codes to the names of the kept
/// glyphs, and a CID-keyed font keeps only the Font DICTs its kept glyphs select, renumbered in their order. DICT values are written
/// again from the values the reader parsed (integers in their shortest form, reals as the shortest decimal text that gives the same
/// number); <c>UniqueID</c>, <c>XUID</c> and <c>UIDBase</c> are left out, because they name the whole font. A glyph the face draws empty
/// (a broken charstring, PS1202 when the face draws it, or an accented character whose parts are missing or broken) and a
/// placeholder are written as a lone <c>endchar</c>. <c>FontBBox</c> is kept: it still encloses the subset.
/// </para>
/// <para>
/// With <see cref="SubsetRequest.IdentityCidKeyed"/> the table is written CID-keyed for PDF (spec 27 FR-PDF-182): the <c>ROS</c>
/// Adobe-Identity-0 leads the Top DICT, <c>CIDCount</c> is the glyph count of the subset and the charset maps every glyph to the CID equal
/// to its glyph ID. A name-keyed font gets one Font DICT with its <c>FontMatrix</c> (taken out of the Top DICT) and its Private DICT, an
/// FDSelect that selects it for every glyph and no encoding; its accented characters are written as the outlines they draw, because
/// a CID-keyed font has no standard encoding for <c>seac</c> to name its parts with.
/// </para>
/// </remarks>
internal static class CffSubsetWriter
{
    /// <summary>The longest charstring (TN5177, Appendix B).</summary>
    public const int MaxCharstringLength = 65535;

    private const int StandardStringCount = CffStandardStrings.Count;
    private const byte EndCharOperator = 14;
    private const byte ReturnOperator = 11;
    private const byte RLineToOperator = 5;
    private const byte RRCurveToOperator = 8;
    private const byte RMoveToOperator = 21;
    private const int FixedIntegerLength = 5;

    private static readonly byte[] s_endChar = [EndCharOperator];
    private static readonly byte[] s_return = [ReturnOperator];
    private static readonly byte[] s_drop = [12, 18];

    /// <summary>Makes the subset of a face.</summary>
    /// <param name="face">The face, with CFF outlines.</param>
    /// <param name="request">What to keep.</param>
    /// <returns>The subset.</returns>
    /// <exception cref="InvalidOperationException">The CFF table of the face is unusable (PS1201 was reported when it was read), or the subset could not be read back.</exception>
    public static FontSubset Write(FontFace face, SubsetRequest request)
    {
        CffTable cff = face.Cff ?? throw new InvalidOperationException("The CFF table of the face is unusable, so the face cannot be subset; PS1201 says why.");

        // Step 1: collect the glyphs, with the parts of accented characters.
        bool[] keep = TrueTypeSubsetWriter.CollectGlyphs(face, request, out CharacterMapping characters);
        var charstrings = new Charstrings(cff, keep.Length, request.Desubroutinize, outlineSeac: request.IdentityCidKeyed && !cff.IsCidKeyed);
        charstrings.Collect(keep);

        // Step 2: map old to new glyph IDs.
        var map = new SubsetGlyphMap(keep, request.RetainGlyphIds);

        // Step 3: rebuild the tables.
        var tables = new List<KeyValuePair<uint, ReadOnlyMemory<byte>>>
        {
            new(SfntTag.Cff, new CffBuilder(cff, map, charstrings, request.IdentityCidKeyed).Build()),
        };
        TrueTypeSubsetWriter.AddSharedTables(face, request, map, characters, Bounds(cff, map, charstrings), longLoca: false, tables);
        if (Vorg(face, map) is { } vorg)
        {
            tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(VorgTable.Tag, vorg));
        }

        // Step 4: write the tables and read the result back, the CFF table included.
        FontSubset subset = TrueTypeSubsetWriter.Finish(face, request, SfntDirectory.OpenTypeCffVersion, tables, map, characters);
        if (subset.Face.Cff is null)
        {
            throw new InvalidOperationException("The CFF table of the subset could not be read back; PS1201 says why.");
        }

        return subset;
    }

    private static SubsetBounds Bounds(CffTable cff, SubsetGlyphMap map, Charstrings charstrings)
    {
        var boxes = new GlyphBox[map.SubsetGlyphCount];
        var sink = new ControlBoxSink();
        for (int glyph = 0; glyph < boxes.Length; glyph++)
        {
            int original = map.OriginalIdBySubset[glyph];
            if (!charstrings.IsDrawn(original))
            {
                continue;
            }

            sink.Reset();
            bool drawn;
            try
            {
                drawn = cff.TryDrawGlyph(original, sink, out _);
            }
            catch (CorruptDocumentException)
            {
                // PS1201 was reported: an accented character needs more than Font.MaxCharstringOperations; the face draws it empty.
                drawn = false;
            }

            if (drawn && sink.HasPoints)
            {
                boxes[glyph] = new GlyphBox(true, Floor(sink.MinX), Floor(sink.MinY), Ceiling(sink.MaxX), Ceiling(sink.MaxY));
            }
        }

        return SubsetBounds.Of(boxes);
    }

    private static short Floor(float value)
    {
        return (short)Math.Clamp(MathF.Floor(value), short.MinValue, short.MaxValue);
    }

    private static short Ceiling(float value)
    {
        return (short)Math.Clamp(MathF.Ceiling(value), short.MinValue, short.MaxValue);
    }

    /// <summary>Writes <c>VORG</c> with the records of the kept glyphs, or <see langword="null"/> when the face has no usable one.</summary>
    private static byte[]? Vorg(FontFace face, SubsetGlyphMap map)
    {
        var vorg = VorgTable.Load(face.Directory, new DiagnosticsReporter(DiagnosticsSinks.Null));
        if (vorg is null)
        {
            return null;
        }

        var records = new List<(int Glyph, short Y)>();
        for (int glyph = 0; glyph < map.SubsetGlyphCount; glyph++)
        {
            int original = map.OriginalIdBySubset[glyph];
            if (original >= 0 && vorg.TryGetVertOriginY(original, out short y))
            {
                records.Add((glyph, y));
            }
        }

        byte[] table = new byte[VorgTable.HeaderLength + (4 * records.Count)];
        BinaryPrimitives.WriteUInt16BigEndian(table, 1);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2), (ushort)vorg.MinorVersion);
        BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(4), vorg.DefaultVertOriginY);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(6), (ushort)records.Count);
        for (int i = 0; i < records.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(VorgTable.HeaderLength + (4 * i)), (ushort)records[i].Glyph);
            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(VorgTable.HeaderLength + (4 * i) + 2), records[i].Y);
        }

        return table;
    }

    /// <summary>
    /// The charstrings of a subset: which glyphs draw, which subroutines they reach and, when desubroutinizing, the flat charstring of
    /// each glyph. It is the tracer of the interpreter while <see cref="Collect"/> runs the kept glyphs.
    /// </summary>
    private sealed class Charstrings : ICharstringTracer
    {
        private readonly CffTable _cff;
        private readonly bool _flatten;
        private readonly bool _outlineSeac;
        private readonly bool[] _globalUsed;
        private readonly bool[][] _localUsed;
        private readonly bool[] _broken;
        private readonly byte[]?[] _flat;
        private bool[] _accented = [];
        private bool[] _currentLocal = [];
        private byte[] _buffer = new byte[256];
        private int _length;
        private int _lastNumber = -1;
        private bool _overflow;

        public Charstrings(CffTable cff, int glyphCount, bool flatten, bool outlineSeac)
        {
            _cff = cff;
            _flatten = flatten;
            _outlineSeac = outlineSeac;
            _globalUsed = new bool[cff.GlobalSubrCount];
            _localUsed = new bool[cff.FontDictCount][];
            for (int fd = 0; fd < _localUsed.Length; fd++)
            {
                _localUsed[fd] = new bool[cff.GetPrivateDict(fd).LocalSubrs.Count];
            }

            _broken = new bool[glyphCount];
            _flat = flatten ? new byte[glyphCount][] : [];
        }

        /// <summary>Gets a value indicating whether the charstrings are flat and the subset has no subroutines.</summary>
        public bool IsFlattened { get; private set; }

        /// <summary>Runs every kept glyph, adds the base and accent glyphs of accented characters, and finds the glyphs that draw nothing.</summary>
        /// <param name="keep">For each glyph of the face, whether it is kept; glyphs are added.</param>
        public void Collect(bool[] keep)
        {
            var pending = new Stack<int>();
            for (int glyph = keep.Length - 1; glyph >= 0; glyph--)
            {
                if (keep[glyph])
                {
                    pending.Push(glyph);
                }
            }

            bool[] accented = new bool[keep.Length];
            var parts = new List<(int Glyph, int Base, int Accent)>();
            bool flattenFailed = false;
            long flatTotal = 0;
            while (pending.Count > 0)
            {
                int glyph = pending.Pop();
                if (glyph >= _cff.GlyphCount)
                {
                    _broken[glyph] = true;
                    continue;
                }

                _currentLocal = _localUsed[_cff.GetFontDictIndex(glyph)];
                _length = 0;
                _lastNumber = -1;
                _overflow = false;
                if (_cff.Trace(glyph, this, out SeacComponents? seac) != CharstringError.None)
                {
                    _broken[glyph] = true;
                    continue;
                }

                if (_flatten)
                {
                    flatTotal += _length;
                    flattenFailed |= _overflow || flatTotal > TableSource.MaxFileSize / 2;
                    _flat[glyph] = flattenFailed ? null : _buffer.AsSpan(0, _length).ToArray();
                }

                if (seac is SeacComponents components)
                {
                    accented[glyph] = true;
                    if (!_cff.TryGetSeacGlyphs(components, out int baseGlyph, out int accentGlyph) || baseGlyph >= keep.Length || accentGlyph >= keep.Length)
                    {
                        _broken[glyph] = true;
                        continue;
                    }

                    parts.Add((glyph, baseGlyph, accentGlyph));
                    foreach (int part in (ReadOnlySpan<int>)[baseGlyph, accentGlyph])
                    {
                        if (!keep[part])
                        {
                            keep[part] = true;
                            pending.Push(part);
                        }
                    }
                }
            }

            // The face draws an accented character empty when a part is broken or is itself accented.
            foreach ((int glyph, int baseGlyph, int accentGlyph) in parts)
            {
                if (_broken[baseGlyph] || _broken[accentGlyph] || accented[baseGlyph] || accented[accentGlyph])
                {
                    _broken[glyph] = true;
                }
            }

            IsFlattened = _flatten && !flattenFailed;
            _accented = accented;
        }

        /// <summary>Tells whether a glyph of the face draws an outline in the subset.</summary>
        /// <param name="original">The original glyph ID, or -1 for a placeholder.</param>
        /// <returns><see langword="false"/> for a placeholder and a glyph written as a lone <c>endchar</c>.</returns>
        public bool IsDrawn(int original)
        {
            return original >= 0 && !_broken[original];
        }

        /// <summary>Gets the charstring of a subset glyph.</summary>
        /// <param name="original">The original glyph ID, or -1 for a placeholder.</param>
        /// <returns>The charstring.</returns>
        public ReadOnlyMemory<byte> Get(int original)
        {
            if (!IsDrawn(original))
            {
                return s_endChar;
            }

            if (_outlineSeac && _accented[original])
            {
                return OutlineCharstring(original);
            }

            return IsFlattened ? _flat[original] : _cff.GetCharstring(original);
        }

        /// <summary>
        /// Writes the outline that an accented character draws, base and shifted accent, as a charstring without hints and subroutines:
        /// the declared width, then <c>rmoveto</c>, <c>rlineto</c> and <c>rrcurveto</c> with the exact 16.16 differences of the points,
        /// and <c>endchar</c>. The interpreter reads it back to the same points, because each difference is the one it adds.
        /// </summary>
        private byte[] OutlineCharstring(int original)
        {
            var path = new CharstringPath();
            if (_cff.Interpret(original, path, out int width) != CharstringError.None)
            {
                return s_endChar;
            }

            CffPrivateDict privateDict = _cff.GetPrivateDict(_cff.GetFontDictIndex(original));
            var output = new List<byte>(16 + (path.Coordinates.Length * 3));
            bool widthPending = width != privateDict.DefaultWidth;
            ReadOnlySpan<int> coordinates = path.Coordinates;
            long x = 0;
            long y = 0;
            int c = 0;
            foreach (byte verb in path.Verbs)
            {
                if (verb == CharstringPath.CloseVerb)
                {
                    // Type 2 closes every contour at the next rmoveto and at endchar.
                    continue;
                }

                if (widthPending)
                {
                    // The interpreter starts every contour with a move, so the width leads the first rmoveto, a stack-clearing operator.
                    AddFixed(output, (long)width - privateDict.NominalWidth);
                    widthPending = false;
                }

                int count = verb == CharstringPath.CubicVerb ? 6 : 2;
                for (int k = 0; k < count; k += 2)
                {
                    AddFixed(output, coordinates[c + k] - x);
                    AddFixed(output, coordinates[c + k + 1] - y);
                    x = coordinates[c + k];
                    y = coordinates[c + k + 1];
                }

                c += count;
                output.Add(verb switch
                {
                    CharstringPath.MoveVerb => RMoveToOperator,
                    CharstringPath.LineVerb => RLineToOperator,
                    _ => RRCurveToOperator,
                });
            }

            if (widthPending)
            {
                AddFixed(output, (long)width - privateDict.NominalWidth);
            }

            output.Add(EndCharOperator);
            if (output.Count > MaxCharstringLength)
            {
                throw new InvalidOperationException("An accented character of the face draws an outline longer than a charstring can hold, so the font cannot be written CID-keyed.");
            }

            return [.. output];
        }

        /// <summary>Writes a Type 2 number (TN5177, section 3.2): an integer in its shortest form, else 16.16 fixed point after 255.</summary>
        private static void AddFixed(List<byte> output, long value)
        {
            if (value is < int.MinValue or > int.MaxValue)
            {
                throw new InvalidOperationException("A coordinate difference of an accented character does not fit a charstring number, so the font cannot be written CID-keyed.");
            }

            if ((value & 0xFFFF) == 0 && (value >> 16) is >= short.MinValue and <= short.MaxValue)
            {
                int integer = (int)(value >> 16);
                if (integer is >= -107 and <= 107)
                {
                    output.Add((byte)(integer + 139));
                }
                else if (integer is >= 108 and <= 1131)
                {
                    int v = integer - 108;
                    output.Add((byte)((v >> 8) + 247));
                    output.Add((byte)v);
                }
                else if (integer is >= -1131 and <= -108)
                {
                    int v = -integer - 108;
                    output.Add((byte)((v >> 8) + 251));
                    output.Add((byte)v);
                }
                else
                {
                    output.Add(28);
                    output.Add((byte)(integer >> 8));
                    output.Add((byte)integer);
                }

                return;
            }

            int fixedValue = (int)value;
            output.Add(255);
            output.Add((byte)(fixedValue >> 24));
            output.Add((byte)(fixedValue >> 16));
            output.Add((byte)(fixedValue >> 8));
            output.Add((byte)fixedValue);
        }

        /// <summary>Gets which global subroutines the kept glyphs reach.</summary>
        public bool[] GlobalUsed => _globalUsed;

        /// <summary>Gets which local subroutines of a Font DICT the kept glyphs reach.</summary>
        /// <param name="fontDict">The Font DICT index of the face.</param>
        /// <returns>One flag per subroutine.</returns>
        public bool[] LocalUsed(int fontDict)
        {
            return _localUsed[fontDict];
        }

        /// <inheritdoc />
        public void Token(ReadOnlySpan<byte> bytes, bool isNumber)
        {
            if (!_flatten)
            {
                return;
            }

            _lastNumber = isNumber ? _length : -1;
            Append(bytes);
        }

        /// <inheritdoc />
        public void Call(bool global, int index)
        {
            (global ? _globalUsed : _currentLocal)[index] = true;
            if (!_flatten)
            {
                return;
            }

            // The number the call pops: left out when the charstring pushed it as it is, else popped by drop.
            if (_lastNumber >= 0)
            {
                _length = _lastNumber;
            }
            else
            {
                Append(s_drop);
            }

            _lastNumber = -1;
        }

        private void Append(ReadOnlySpan<byte> bytes)
        {
            if (_overflow || _length + bytes.Length > MaxCharstringLength)
            {
                _overflow = true;
                return;
            }

            if (_length + bytes.Length > _buffer.Length)
            {
                Array.Resize(ref _buffer, Math.Min(MaxCharstringLength, Math.Max(_buffer.Length * 2, _length + bytes.Length)));
            }

            bytes.CopyTo(_buffer.AsSpan(_length));
            _length += bytes.Length;
        }
    }

    /// <summary>Writes the <c>CFF </c> table of a subset.</summary>
    private sealed class CffBuilder
    {
        private readonly CffTable _cff;
        private readonly SubsetGlyphMap _map;
        private readonly Charstrings _charstrings;
        private readonly bool _cid;
        private readonly bool _identity;
        private readonly int _count;
        private readonly int[] _ids;
        private readonly List<int> _fontDicts = [];
        private readonly int[] _newFontDict;
        private readonly Dictionary<int, int> _sids = [];
        private readonly List<byte[]> _strings = [];
        private int _adobeSid;
        private int _identitySid;

        /// <summary>Prepares the table.</summary>
        /// <param name="cff">The table of the face.</param>
        /// <param name="map">The glyphs of the subset.</param>
        /// <param name="charstrings">The charstrings of the subset.</param>
        /// <param name="identity">Whether the table is written CID-keyed with the ROS Adobe-Identity-0 and CID equal to glyph ID (<see cref="SubsetRequest.IdentityCidKeyed"/>).</param>
        public CffBuilder(CffTable cff, SubsetGlyphMap map, Charstrings charstrings, bool identity)
        {
            _cff = cff;
            _map = map;
            _charstrings = charstrings;
            _identity = identity;
            _cid = cff.IsCidKeyed || identity;
            _count = map.SubsetGlyphCount;

            // The Font DICTs of the kept glyphs, in their order in the FDArray; a placeholder uses the first.
            bool[] usedFontDicts = new bool[cff.FontDictCount];
            foreach (ushort glyph in map.KeptGlyphs)
            {
                usedFontDicts[cff.GetFontDictIndex(glyph)] = true;
            }

            _newFontDict = new int[cff.FontDictCount];
            for (int fd = 0; fd < usedFontDicts.Length; fd++)
            {
                _newFontDict[fd] = usedFontDicts[fd] ? _fontDicts.Count : -1;
                if (usedFontDicts[fd])
                {
                    _fontDicts.Add(fd);
                }
            }

            // The SID or CID of each subset glyph: a placeholder (retained IDs) keeps that of its glyph ID.
            int[] originalIds = new int[_count];
            for (int glyph = 0; glyph < _count; glyph++)
            {
                int original = map.OriginalIdBySubset[glyph];
                originalIds[glyph] = Math.Max(cff.Charset.GetId(original >= 0 ? original : glyph), 0);
            }

            CollectStrings(originalIds);
            _ids = new int[_count];
            for (int glyph = 1; glyph < _count; glyph++)
            {
                _ids[glyph] = _identity ? glyph : _cid ? originalIds[glyph] : Math.Max(MapSid(originalIds[glyph]), 0);
            }
        }

        public byte[] Build()
        {
            byte[] header = [1, 0, 4, 4];
            byte[] names = IndexOfArrays([System.Text.Encoding.Latin1.GetBytes(_cff.FontName)]);
            byte[] strings = IndexOfArrays(_strings);
            bool flat = _charstrings.IsFlattened;
            byte[] globals = Index(flat ? [] : KeptSubrs(_cff.GlobalSubrs, _charstrings.GlobalUsed));
            byte[] charset = Charset();
            (byte[]? customEncoding, int predefinedEncoding) = Encoding();
            byte[] fdSelect = _cid ? FdSelect() : [];
            var glyphs = new ReadOnlyMemory<byte>[_count];
            for (int glyph = 0; glyph < _count; glyph++)
            {
                glyphs[glyph] = _charstrings.Get(_map.OriginalIdBySubset[glyph]);
            }

            byte[] charStrings = Index(glyphs);

            // Each kept Font DICT (the one Private DICT of a name-keyed font) with its Private DICT and local subroutines.
            var privates = new List<(byte[] Dict, byte[] Subrs)>();
            foreach (int fd in _cid ? _fontDicts : [0])
            {
                List<ReadOnlyMemory<byte>> subrs = flat ? [] : KeptSubrs(_cff.GetPrivateDict(fd).LocalSubrs, _charstrings.LocalUsed(fd));
                privates.Add((PrivateDict(_cff.GetPrivateDict(fd).Dict, subrs.Count > 0), subrs.Count > 0 ? Index(subrs) : []));
            }

            // DICT offsets have a fixed length, so the layout follows from the lengths of a first pass.
            var offsets = default(Offsets);
            int topLength = TopDict(offsets, predefinedEncoding, customEncoding is not null, privates[0].Dict.Length).Length;
            int position = header.Length + names.Length + IndexLength(topLength) + strings.Length + globals.Length;
            offsets.Charset = position;
            position += charset.Length;
            offsets.Encoding = position;
            position += customEncoding?.Length ?? 0;
            offsets.FdSelect = position;
            position += fdSelect.Length;
            offsets.CharStrings = position;
            position += charStrings.Length;
            byte[] fdArray = [];
            if (_cid)
            {
                int fdArrayLength = IndexOfArrays(FontDicts(new int[privates.Count], privates)).Length;
                offsets.FdArray = position;
                position += fdArrayLength;
            }

            int[] privateOffsets = new int[privates.Count];
            for (int i = 0; i < privates.Count; i++)
            {
                privateOffsets[i] = position;
                position += privates[i].Dict.Length + privates[i].Subrs.Length;
            }

            offsets.Private = privateOffsets[0];
            if (_cid)
            {
                fdArray = IndexOfArrays(FontDicts(privateOffsets, privates));
            }

            byte[] top = IndexOfArrays([TopDict(offsets, predefinedEncoding, customEncoding is not null, privates[0].Dict.Length)]);
            var output = new List<byte>(position);
            output.AddRange(header);
            output.AddRange(names);
            output.AddRange(top);
            output.AddRange(strings);
            output.AddRange(globals);
            output.AddRange(charset);
            output.AddRange(customEncoding ?? []);
            output.AddRange(fdSelect);
            output.AddRange(charStrings);
            output.AddRange(fdArray);
            foreach ((byte[] dict, byte[] subrs) in privates)
            {
                output.AddRange(dict);
                output.AddRange(subrs);
            }

            return [.. output];
        }

        private static bool IsSidOperator(int op)
        {
            return op is CffDict.Version or CffDict.Notice or CffDict.FullName or CffDict.FamilyName or CffDict.Weight
                or CffDict.Copyright or CffDict.PostScript or CffDict.BaseFontName or CffDict.FontName;
        }

        /// <summary>Keeps the reached subroutines in their places; the others become <c>return</c>, and those at the end go while the bias stays.</summary>
        private static List<ReadOnlyMemory<byte>> KeptSubrs(CffIndex subrs, bool[] used)
        {
            int last = Array.LastIndexOf(used, true);
            if (last < 0)
            {
                return [];
            }

            int original = subrs.Count;
            int minimum = original < 1240 ? 0 : original < 33900 ? 1240 : 33900;
            int count = Math.Max(last + 1, minimum);
            var kept = new List<ReadOnlyMemory<byte>>(count);
            for (int i = 0; i < count; i++)
            {
                kept.Add(used[i] ? subrs.GetItem(i) : s_return);
            }

            return kept;
        }

        private static int IndexLength(int itemLength)
        {
            int offSize = OffsetSize(itemLength + 1);
            return 3 + (2 * offSize) + itemLength;
        }

        private static int OffsetSize(long lastOffset)
        {
            return lastOffset <= 0xFF ? 1 : lastOffset <= 0xFFFF ? 2 : lastOffset <= 0xFFFFFF ? 3 : 4;
        }

        private static byte[] Index(IReadOnlyList<ReadOnlyMemory<byte>> items)
        {
            if (items.Count == 0)
            {
                return [0, 0];
            }

            long total = 0;
            foreach (ReadOnlyMemory<byte> item in items)
            {
                total += item.Length;
            }

            if (total + 1 > int.MaxValue - 16 - ((long)(items.Count + 1) * 4))
            {
                throw new InvalidOperationException("The CFF table of the subset would be larger than a CFF INDEX can hold.");
            }

            int offSize = OffsetSize(total + 1);
            int dataStart = 3 + ((items.Count + 1) * offSize);
            byte[] index = new byte[dataStart + (int)total];
            BinaryPrimitives.WriteUInt16BigEndian(index, (ushort)items.Count);
            index[2] = (byte)offSize;
            int offset = 1;
            int position = dataStart;
            for (int i = 0; i <= items.Count; i++)
            {
                for (int b = 0; b < offSize; b++)
                {
                    index[3 + (i * offSize) + b] = (byte)(offset >> (8 * (offSize - 1 - b)));
                }

                if (i < items.Count)
                {
                    items[i].Span.CopyTo(index.AsSpan(position));
                    position += items[i].Length;
                    offset += items[i].Length;
                }
            }

            return index;
        }

        private static byte[] IndexOfArrays(List<byte[]> items)
        {
            var memories = new ReadOnlyMemory<byte>[items.Count];
            for (int i = 0; i < memories.Length; i++)
            {
                memories[i] = items[i];
            }

            return Index(memories);
        }

        private void CollectStrings(int[] originalIds)
        {
            var used = new SortedSet<int>();
            void Use(double operand)
            {
                if (operand >= StandardStringCount && operand <= ushort.MaxValue && operand == Math.Floor(operand))
                {
                    used.Add((int)operand);
                }
            }

            CffDict top = _cff.TopDict;
            for (int i = 0; i < top.EntryCount; i++)
            {
                int op = top.GetOperator(i);
                ReadOnlySpan<double> operands = top.GetOperands(i);
                if (!top.IsLastOfOperator(i))
                {
                    continue;
                }

                if (IsSidOperator(op) && operands.Length == 1)
                {
                    Use(operands[0]);
                }
                else if (op == CffDict.Ros && operands.Length == 3 && !_identity)
                {
                    Use(operands[0]);
                    Use(operands[1]);
                }
            }

            foreach (int fd in _fontDicts)
            {
                CffDict fontDict = _cff.GetFontDict(fd);
                if (fontDict.TryGet(CffDict.FontName, out ReadOnlySpan<double> name) && name.Length == 1)
                {
                    Use(name[0]);
                }
            }

            if (!_cid)
            {
                for (int glyph = 1; glyph < originalIds.Length; glyph++)
                {
                    Use(originalIds[glyph]);
                }
            }

            foreach (int sid in used)
            {
                if (_cff.GetString(sid) is { } text)
                {
                    _sids.Add(sid, StandardStringCount + _strings.Count);
                    _strings.Add(System.Text.Encoding.Latin1.GetBytes(text));
                }
            }

            if (_identity)
            {
                // Neither registry nor ordering is a standard string (TN5176, Appendix A).
                _adobeSid = StandardStringCount + _strings.Count;
                _strings.Add("Adobe"u8.ToArray());
                _identitySid = StandardStringCount + _strings.Count;
                _strings.Add("Identity"u8.ToArray());
            }
        }

        /// <summary>Maps a SID of the face to the subset; -1 when it names no string.</summary>
        private int MapSid(double sid)
        {
            if (sid < 0 || sid > ushort.MaxValue || sid != Math.Floor(sid))
            {
                return -1;
            }

            int value = (int)sid;
            return value < StandardStringCount ? value : _sids.TryGetValue(value, out int mapped) ? mapped : -1;
        }

        /// <summary>Writes the charset in the shortest of formats 0, 1 and 2.</summary>
        private byte[] Charset()
        {
            var ranges = new List<(int First, int Left)>();
            for (int glyph = 1; glyph < _count; glyph++)
            {
                int id = _ids[glyph];
                if (ranges.Count > 0 && ranges[^1].First + ranges[^1].Left + 1 == id)
                {
                    ranges[^1] = (ranges[^1].First, ranges[^1].Left + 1);
                }
                else
                {
                    ranges.Add((id, 0));
                }
            }

            int format1Ranges = 0;
            foreach ((int _, int left) in ranges)
            {
                format1Ranges += (left / 256) + 1;
            }

            long format0 = 1 + (2L * (_count - 1));
            long format1 = 1 + (3L * format1Ranges);
            long format2 = 1 + (4L * ranges.Count);
            var output = new List<byte>();
            if (format0 <= format1 && format0 <= format2)
            {
                output.Add(0);
                for (int glyph = 1; glyph < _count; glyph++)
                {
                    AddU16(output, _ids[glyph]);
                }
            }
            else if (format1 <= format2)
            {
                output.Add(1);
                foreach ((int first, int left) in ranges)
                {
                    for (int done = 0; done <= left; done += 256)
                    {
                        AddU16(output, first + done);
                        output.Add((byte)Math.Min(255, left - done));
                    }
                }
            }
            else
            {
                output.Add(2);
                foreach ((int first, int left) in ranges)
                {
                    AddU16(output, first);
                    AddU16(output, left);
                }
            }

            return [.. output];
        }

        /// <summary>The encoding of a name-keyed font: the ID of a predefined one, or a custom one made of supplements.</summary>
        private (byte[]? Custom, int Predefined) Encoding()
        {
            if (_cid)
            {
                return (null, 0);
            }

            CffEncoding? encoding = _cff.Encoding;
            if (encoding is { IsPredefined: true })
            {
                return (null, encoding.Format);
            }

            // Format 0 without codes; each code of a kept glyph is a supplement naming the glyph by its SID. A broken encoding maps nothing.
            var supplements = new List<(int Code, int Sid)>();
            for (int code = 0; code < 256 && encoding is not null && supplements.Count < 255; code++)
            {
                int glyph = encoding.GetGlyph((byte)code);
                if (glyph != 0 && _map.TryMap(glyph, out ushort mapped) && mapped < _count)
                {
                    supplements.Add((code, _ids[mapped]));
                }
            }

            var output = new List<byte> { (byte)(supplements.Count > 0 ? 0x80 : 0), 0 };
            if (supplements.Count > 0)
            {
                output.Add((byte)supplements.Count);
                foreach ((int code, int sid) in supplements)
                {
                    output.Add((byte)code);
                    AddU16(output, sid);
                }
            }

            return ([.. output], 0);
        }

        /// <summary>Writes FDSelect in the shorter of formats 0 and 3.</summary>
        private byte[] FdSelect()
        {
            byte[] selected = new byte[_count];
            for (int glyph = 0; glyph < _count; glyph++)
            {
                int original = _map.OriginalIdBySubset[glyph];
                selected[glyph] = original >= 0 ? (byte)_newFontDict[_cff.GetFontDictIndex(original)] : (byte)0;
            }

            var ranges = new List<(int First, byte FontDict)>();
            for (int glyph = 0; glyph < _count; glyph++)
            {
                if (ranges.Count == 0 || ranges[^1].FontDict != selected[glyph])
                {
                    ranges.Add((glyph, selected[glyph]));
                }
            }

            if (1 + _count <= 5 + (3 * ranges.Count))
            {
                return [0, .. selected];
            }

            var output = new List<byte> { 3 };
            AddU16(output, ranges.Count);
            foreach ((int first, byte fd) in ranges)
            {
                AddU16(output, first);
                output.Add(fd);
            }

            AddU16(output, _count);
            return [.. output];
        }

        private byte[] TopDict(in Offsets offsets, int predefinedEncoding, bool customEncoding, int privateLength)
        {
            var dict = new DictWriter();
            CffDict top = _cff.TopDict;

            // ROS and SyntheticBase come first (TN5176, section 9 and Table 10).
            if (_identity)
            {
                // Adobe-Identity-0 (TN5176, section 19). The FontMatrix of a name-keyed font moves to its Font DICT, as in CID-keyed fonts.
                dict.Number(_adobeSid).Number(_identitySid).Number(0).Operator(CffDict.Ros);
                CopyEntries(dict, top, static op => op is CffDict.SyntheticBase, sortRosFirst: false);
            }
            else
            {
                CopyEntries(dict, top, static op => op is CffDict.Ros or CffDict.SyntheticBase, sortRosFirst: true);
            }

            bool moveMatrix = _identity && !_cff.IsCidKeyed;
            CopyEntries(dict, top, op => op is not (CffDict.Ros or CffDict.SyntheticBase or CffDict.Charset or CffDict.Encoding or CffDict.CharStrings
                or CffDict.Private or CffDict.FdArray or CffDict.FdSelect or CffDict.UniqueId or CffDict.Xuid or CffDict.UidBase)
                && !(_identity && op == CffDict.CidCount) && !(moveMatrix && op == CffDict.FontMatrix), sortRosFirst: false);
            if (_identity)
            {
                // Every CID from 0 to the last glyph ID names a glyph.
                dict.Number(_count).Operator(CffDict.CidCount);
            }
            dict.Fixed(offsets.Charset).Operator(CffDict.Charset);
            if (customEncoding)
            {
                dict.Fixed(offsets.Encoding).Operator(CffDict.Encoding);
            }
            else if (predefinedEncoding != 0)
            {
                dict.Number(predefinedEncoding).Operator(CffDict.Encoding);
            }

            dict.Fixed(offsets.CharStrings).Operator(CffDict.CharStrings);
            if (_cid)
            {
                dict.Fixed(offsets.FdArray).Operator(CffDict.FdArray);
                dict.Fixed(offsets.FdSelect).Operator(CffDict.FdSelect);
            }
            else
            {
                dict.Fixed(privateLength).Fixed(offsets.Private).Operator(CffDict.Private);
            }

            return dict.ToArray();
        }

        private List<byte[]> FontDicts(int[] privateOffsets, List<(byte[] Dict, byte[] Subrs)> privates)
        {
            var dicts = new List<byte[]>(_fontDicts.Count);
            for (int i = 0; i < _fontDicts.Count; i++)
            {
                var dict = new DictWriter();
                CopyEntries(dict, _cff.GetFontDict(_fontDicts[i]), static op => op != CffDict.Private, sortRosFirst: false);
                if (!_cff.IsCidKeyed)
                {
                    // A converted name-keyed font: the one Font DICT carries the FontMatrix of the Top DICT, the default included.
                    foreach (double value in _cff.FontMatrix)
                    {
                        dict.Number(value);
                    }

                    dict.Operator(CffDict.FontMatrix);
                }

                dict.Fixed(privates[i].Dict.Length).Fixed(privateOffsets[i]).Operator(CffDict.Private);
                dicts.Add(dict.ToArray());
            }

            return dicts;
        }

        private byte[] PrivateDict(CffDict source, bool hasSubrs)
        {
            var dict = new DictWriter();
            CopyEntries(dict, source, static op => op != CffDict.Subrs, sortRosFirst: false);
            if (hasSubrs)
            {
                // The local subroutines follow the Private DICT; the offset counts from its start and includes this entry.
                dict.Fixed(dict.Length + FixedIntegerLength + 1).Operator(CffDict.Subrs);
            }

            return dict.ToArray();
        }

        /// <summary>Copies the entries of a DICT that count (the last of each operator) and that the filter accepts, with SIDs mapped.</summary>
        private void CopyEntries(DictWriter dict, CffDict source, Func<int, bool> include, bool sortRosFirst)
        {
            for (int pass = 0; pass < (sortRosFirst ? 2 : 1); pass++)
            {
                for (int i = 0; i < source.EntryCount; i++)
                {
                    int op = source.GetOperator(i);
                    if (!source.IsLastOfOperator(i) || !include(op) || (sortRosFirst && (op == CffDict.Ros) != (pass == 0)))
                    {
                        continue;
                    }

                    ReadOnlySpan<double> operands = source.GetOperands(i);
                    if (IsSidOperator(op))
                    {
                        int sid = operands.Length == 1 ? MapSid(operands[0]) : -1;
                        if (sid >= 0)
                        {
                            dict.Number(sid).Operator(op);
                        }

                        continue;
                    }

                    for (int k = 0; k < operands.Length; k++)
                    {
                        dict.Number(op == CffDict.Ros && k < 2 && operands.Length == 3 ? Math.Max(MapSid(operands[k]), 0) : operands[k]);
                    }

                    dict.Operator(op);
                }
            }
        }

        private static void AddU16(List<byte> output, int value)
        {
            output.Add((byte)(value >> 8));
            output.Add((byte)value);
        }

        private struct Offsets
        {
            public int Charset;
            public int Encoding;
            public int FdSelect;
            public int CharStrings;
            public int FdArray;
            public int Private;
        }
    }

    /// <summary>Writes DICT data (TN5176, section 4): numbers in their shortest form, offsets in the fixed five-byte form.</summary>
    internal sealed class DictWriter
    {
        private readonly List<byte> _bytes = [];

        public int Length => _bytes.Count;

        public DictWriter Number(double value)
        {
            if (value == Math.Floor(value) && value is >= int.MinValue and <= int.MaxValue)
            {
                Integer((int)value);
            }
            else
            {
                Real(value);
            }

            return this;
        }

        public DictWriter Fixed(int value)
        {
            _bytes.Add(29);
            _bytes.Add((byte)(value >> 24));
            _bytes.Add((byte)(value >> 16));
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
            return this;
        }

        public DictWriter Operator(int op)
        {
            if (op >= CffDict.Escape)
            {
                _bytes.Add(12);
                _bytes.Add((byte)(op - CffDict.Escape));
            }
            else
            {
                _bytes.Add((byte)op);
            }

            return this;
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }

        private void Integer(int value)
        {
            if (value is >= -107 and <= 107)
            {
                _bytes.Add((byte)(value + 139));
            }
            else if (value is >= 108 and <= 1131)
            {
                int v = value - 108;
                _bytes.Add((byte)((v >> 8) + 247));
                _bytes.Add((byte)v);
            }
            else if (value is >= -1131 and <= -108)
            {
                int v = -value - 108;
                _bytes.Add((byte)((v >> 8) + 251));
                _bytes.Add((byte)v);
            }
            else if (value is >= short.MinValue and <= short.MaxValue)
            {
                _bytes.Add(28);
                _bytes.Add((byte)(value >> 8));
                _bytes.Add((byte)value);
            }
            else
            {
                Fixed(value);
            }
        }

        /// <summary>Writes a real as the shortest decimal text that reads back as the same <see cref="double"/>, in BCD nibbles.</summary>
        private void Real(double value)
        {
            string text = value.ToString("R", CultureInfo.InvariantCulture);
            var nibbles = new List<int>(text.Length + 2);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c is >= '0' and <= '9')
                {
                    nibbles.Add(c - '0');
                }
                else if (c == '.')
                {
                    nibbles.Add(0x0A);
                }
                else if (c == '-')
                {
                    nibbles.Add(0x0E);
                }
                else if (c is 'E' or 'e')
                {
                    bool negative = i + 1 < text.Length && text[i + 1] == '-';
                    nibbles.Add(negative ? 0x0C : 0x0B);
                    i += i + 1 < text.Length && text[i + 1] is '-' or '+' ? 1 : 0;
                }
            }

            nibbles.Add(0x0F);
            if ((nibbles.Count & 1) != 0)
            {
                nibbles.Add(0x0F);
            }

            _bytes.Add(30);
            for (int i = 0; i < nibbles.Count; i += 2)
            {
                _bytes.Add((byte)((nibbles[i] << 4) | nibbles[i + 1]));
            }
        }
    }

    /// <summary>Collects the smallest rectangle around every point a charstring draws, control points included.</summary>
    private sealed class ControlBoxSink : ICharstringPathSink
    {
        public float MinX { get; private set; } = float.MaxValue;

        public float MinY { get; private set; } = float.MaxValue;

        public float MaxX { get; private set; } = float.MinValue;

        public float MaxY { get; private set; } = float.MinValue;

        public bool HasPoints => MinX <= MaxX;

        public void Reset()
        {
            MinX = float.MaxValue;
            MinY = float.MaxValue;
            MaxX = float.MinValue;
            MaxY = float.MinValue;
        }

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

        private void Add(float x, float y)
        {
            MinX = Math.Min(MinX, x);
            MinY = Math.Min(MinY, y);
            MaxX = Math.Max(MaxX, x);
            MaxY = Math.Max(MaxY, y);
        }
    }
}
