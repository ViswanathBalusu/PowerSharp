// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The <c>CFF2</c> table of an OpenType font (OpenType 1.9.1, "CFF2 — Compact Font Format (CFF) version 2"; chapter 12 FR-LYT-015,
/// FR-LYT-332): the header, the Top DICT, the Global Subr INDEX, the CharStrings, the item variation store, the FDArray with the Private
/// DICTs and their local subroutines, and FDSelect. Glyph outlines come from <see cref="Type2Interpreter"/> in its <c>CFF2</c> dialect,
/// with the <c>blend</c> deltas of an instance (<see cref="CharstringVariations"/>).
/// </summary>
/// <remarks>
/// <para>
/// The INDEXes of <c>CFF2</c> have 32-bit counts (<see cref="CffIndex.TryParseCff2"/>) and its DICTs know <c>vsindex</c>, <c>blend</c> and
/// <c>VariationStore</c> (<see cref="CffDict.TryParseCff2"/>). There is no Name or String INDEX, no charset or encoding and no widths: a
/// <c>CFF2</c> font is always keyed by glyph ID, and its advances come from <c>hmtx</c> and <c>HVAR</c>.
/// </para>
/// <para>
/// Faults follow chapter 12 section 6.1.1. A broken header or Top DICT, a broken Global Subr or CharStrings INDEX, no glyph or no usable
/// FDArray make the table unusable: PS1201 and <see cref="CorruptDocumentException"/>. A variation store that lies outside the table or is
/// not of format 1, a Font DICT or Private DICT that is malformed or out of range, a broken local Subr INDEX, a <c>vsindex</c> that names no
/// item variation data, and a broken or missing FDSelect are reported with PS1202 and replaced by defaults (no variations, no local
/// subroutines, <c>vsindex</c> 0, Font DICT 0). A broken charstring gives an empty outline with PS1202 (<see cref="TryDrawGlyph"/>); a glyph
/// that exceeds <c>Font.MaxCharstringOperations</c> makes the face unusable (FR-LYT-430).
/// </para>
/// <para>
/// Every structure is checked when the table is parsed, so the glyph accessors cannot leave the data; the variation store is read only
/// inside the length its header gives, cut at the end of the table. Allocation is bounded by the data. The object is immutable and
/// thread-safe; outlines are built in a buffer per thread.
/// </para>
/// </remarks>
internal sealed class Cff2Table
{
    /// <summary>The operand stack limit of <c>CFF2</c> charstrings and DICTs.</summary>
    public const int MaxStack = Type2Interpreter.Cff2MaxStack;

    private const int HeaderLength = 5;

    // FDSelect format 4 stores Font DICT numbers in 16 bits, so at most 65,536 Font DICTs can be selected.
    private const int MaxFontDicts = 65536;

    [ThreadStatic]
    private static CharstringPath? s_path;

    private readonly TableDiagnostics _diagnostics;
    private readonly CffIndex _globalSubrs;
    private readonly CffIndex _charStrings;
    private readonly CffPrivateDict[] _privateDicts;
    private readonly int[] _variationIndexes;
    private readonly CffFdSelect? _fdSelect;
    private readonly double[] _fontMatrix;
    private readonly CharstringVariations? _defaultVariations;

    private Cff2Table(in TableDiagnostics diagnostics, in Parts parts)
    {
        _diagnostics = diagnostics;
        _globalSubrs = parts.GlobalSubrs;
        _charStrings = parts.CharStrings;
        _privateDicts = parts.PrivateDicts;
        _variationIndexes = parts.VariationIndexes;
        _fdSelect = parts.FdSelect;
        _fontMatrix = parts.FontMatrix;
        MajorVersion = parts.Major;
        MinorVersion = parts.Minor;
        TopDict = parts.TopDict;
        VariationStore = parts.Store;
        _defaultVariations = parts.Store is { } store ? new CharstringVariations(store, default) : null;
    }

    /// <summary>Gets the major version of the header: 2.</summary>
    public int MajorVersion { get; }

    /// <summary>Gets the minor version of the header.</summary>
    public int MinorVersion { get; }

    /// <summary>Gets the Top DICT.</summary>
    public CffDict TopDict { get; }

    /// <summary>Gets the number of glyphs: the count of the CharStrings INDEX.</summary>
    public int GlyphCount => _charStrings.Count;

    /// <summary>Gets the Global Subr INDEX.</summary>
    public CffIndex GlobalSubrs => _globalSubrs;

    /// <summary>Gets the number of Font DICTs of the FDArray that are used (at most 65,536).</summary>
    public int FontDictCount => _privateDicts.Length;

    /// <summary>Gets <c>FontMatrix</c> of the Top DICT: six numbers, by default 0.001 0 0 0.001 0 0.</summary>
    public ReadOnlySpan<double> FontMatrix => _fontMatrix;

    /// <summary>Gets the item variation store of the table, or <see langword="null"/> when it has none or it is unusable (PS1202).</summary>
    public ItemVariationStore? VariationStore { get; }

    /// <summary>Reads the <c>CFF2</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none.</returns>
    /// <exception cref="CorruptDocumentException">The table is unusable (PS1201, reported first).</exception>
    public static Cff2Table? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        if (!TableDiagnostics.TryOpen(directory, SfntTag.Cff2, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics))
        {
            return null;
        }

        return Parse(data, diagnostics);
    }

    /// <summary>Parses the bytes of a <c>CFF2</c> table.</summary>
    /// <param name="data">The table; the object keeps it.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table.</returns>
    /// <exception cref="CorruptDocumentException">The table is unusable (PS1201, reported first).</exception>
    public static Cff2Table Parse(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics)
    {
        ReadOnlySpan<byte> span = data.Span;
        if (span.Length < HeaderLength)
        {
            diagnostics.ThrowUnusable(0, "The CFF2 header is cut off.");
        }

        int major = span[0];
        int minor = span[1];
        int headerSize = span[2];
        int topDictLength = (span[3] << 8) | span[4];
        if (major != 2)
        {
            diagnostics.ThrowUnusable(0, "The CFF2 major version is not 2.");
        }

        if (headerSize < HeaderLength || !FontDataReader.IsRangeValid(span.Length, headerSize, topDictLength))
        {
            diagnostics.ThrowUnusable(2, "The CFF2 header size or Top DICT length is outside the data.");
        }

        if (!CffDict.TryParseCff2(span.Slice(headerSize, topDictLength), null, out CffDict topDict, out string? dictFault, out int dictFaultOffset))
        {
            diagnostics.ThrowUnusable(headerSize + dictFaultOffset, "The Top DICT is malformed: " + dictFault);
        }

        CffIndex globalSubrs = RequireIndex(data, headerSize + topDictLength, "Global Subr", diagnostics);
        int charStringsOffset = topDict.GetInteger(CffDict.CharStrings, -1);
        if (charStringsOffset <= 0)
        {
            diagnostics.ThrowUnusable(headerSize, "The Top DICT has no CharStrings offset.");
        }

        CffIndex charStrings = RequireIndex(data, charStringsOffset, "CharStrings", diagnostics);
        if (charStrings.Count == 0)
        {
            diagnostics.ThrowUnusable(charStringsOffset, "The CharStrings INDEX is empty.");
        }

        var parts = new Parts
        {
            Major = major,
            Minor = minor,
            TopDict = topDict,
            GlobalSubrs = globalSubrs,
            CharStrings = charStrings,
            FontMatrix = CffTable.ReadArray(topDict, CffDict.FontMatrix, [0.001, 0, 0, 0.001, 0, 0], "FontMatrix", headerSize, diagnostics),
            Store = ReadVariationStore(data, topDict, headerSize, diagnostics),
        };

        ReadFontDicts(data, topDict, charStrings.Count, ref parts, diagnostics);
        return new Cff2Table(diagnostics, parts);
    }

    /// <summary>Gets the Font DICT of a glyph: its index in the FDArray.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The index; 0 when the table has no FDSelect or the glyph is outside the font.</returns>
    public int GetFontDictIndex(int glyphId)
    {
        return _fdSelect?.GetFontDict(glyphId) ?? 0;
    }

    /// <summary>Gets the Private DICT of a Font DICT with its local subroutines.</summary>
    /// <param name="fontDictIndex">The Font DICT index, see <see cref="GetFontDictIndex"/>.</param>
    /// <returns>The Private DICT.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontDictIndex"/> is not below <see cref="FontDictCount"/>.</exception>
    public CffPrivateDict GetPrivateDict(int fontDictIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fontDictIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(fontDictIndex, _privateDicts.Length);
        return _privateDicts[fontDictIndex];
    }

    /// <summary>Gets the <c>vsindex</c> of the Private DICT of a Font DICT: the item variation data of the blends of its glyphs by default.</summary>
    /// <param name="fontDictIndex">The Font DICT index, see <see cref="GetFontDictIndex"/>.</param>
    /// <returns>The outer index; 0 when the Private DICT has none or names none the store has.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontDictIndex"/> is not below <see cref="FontDictCount"/>.</exception>
    public int GetVariationIndex(int fontDictIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fontDictIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(fontDictIndex, _variationIndexes.Length);
        return _variationIndexes[fontDictIndex];
    }

    /// <summary>Gets the charstring of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The charstring; empty for a glyph outside the font.</returns>
    public ReadOnlyMemory<byte> GetCharstring(int glyphId)
    {
        return _charStrings.GetItem(glyphId);
    }

    /// <summary>Computes the variations of the charstrings at an instance; the caller keeps them for the glyphs it draws there.</summary>
    /// <param name="coordinates">The normalized coordinates in <c>F2DOT14</c> units, one per <c>fvar</c> axis.</param>
    /// <returns>The variations; <see langword="null"/> when the table has no variation store.</returns>
    public CharstringVariations? CreateVariations(ReadOnlySpan<int> coordinates)
    {
        if (VariationStore is not { } store)
        {
            return null;
        }

        return coordinates.IsEmpty ? _defaultVariations : new CharstringVariations(store, coordinates);
    }

    /// <summary>
    /// Draws the outline of a glyph at an instance (FR-LYT-015, FR-LYT-332). The sink receives the whole outline or nothing: a damaged
    /// charstring is reported with PS1202 and gives an empty outline, as chapter 12 section 6.1.1 requires.
    /// </summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="sink">The sink.</param>
    /// <param name="variations">The variations of the instance (<see cref="CreateVariations"/>), or <see langword="null"/> for the default instance.</param>
    /// <returns><see langword="true"/> when the outline was drawn; <see langword="false"/> for a glyph outside the font or a damaged charstring.</returns>
    /// <exception cref="CorruptDocumentException">The glyph needs more than <c>Font.MaxCharstringOperations</c> operations; the face is unusable (PS1201, FR-LYT-430).</exception>
    public bool TryDrawGlyph(int glyphId, ICharstringPathSink sink, CharstringVariations? variations = null)
    {
        ArgumentNullException.ThrowIfNull(sink);
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            return false;
        }

        CharstringPath path = s_path ?? new CharstringPath();
        s_path = null;
        try
        {
            path.Clear();
            CharstringError error = Interpret(glyphId, path, variations);
            if (error == CharstringError.OperationLimit)
            {
                _diagnostics.ThrowUnusable(_charStrings.GetItemOffset(glyphId), Describe(glyphId, error));
            }

            if (error != CharstringError.None)
            {
                _diagnostics.Fault(_charStrings.GetItemOffset(glyphId), Describe(glyphId, error) + " The glyph is drawn empty.");
                return false;
            }

            path.Replay(sink);
            return true;
        }
        finally
        {
            path.Clear();
            s_path = path;
        }
    }

    /// <summary>Interprets the charstring of a glyph into a path.</summary>
    /// <param name="glyphId">The glyph ID, inside the font.</param>
    /// <param name="path">The path that receives the outline.</param>
    /// <param name="variations">The variations of the instance, or <see langword="null"/> for the default instance.</param>
    /// <returns>The outcome.</returns>
    internal CharstringError Interpret(int glyphId, CharstringPath path, CharstringVariations? variations)
    {
        int fontDict = GetFontDictIndex(glyphId);
        CffPrivateDict privateDict = _privateDicts[fontDict];
        var context = new CharstringContext(_globalSubrs, privateDict.LocalSubrs, 0, 0, 0, IsCff2: true, _variationIndexes[fontDict], variations ?? _defaultVariations);
        Span<int> stack = stackalloc int[Type2Interpreter.Cff2MaxStack];
        var interpreter = new Type2Interpreter(stack, default, context, path);
        return interpreter.Run(_charStrings.GetItem(glyphId), 0, 0, allowSeac: false, out _);
    }

    private static string Describe(int glyphId, CharstringError error)
    {
        string what = error switch
        {
            CharstringError.Truncated => "is cut off",
            CharstringError.ReservedOperator => "uses an operator that CFF2 does not have",
            CharstringError.StackOverflow => "puts more than 513 operands on the stack",
            CharstringError.StackUnderflow => "gives an operator too few operands",
            CharstringError.SubroutineDepth => "nests subroutines deeper than 10",
            CharstringError.SubroutineIndex => "calls a subroutine that does not exist",
            CharstringError.InvalidOperand => "blends with a vsindex, value count or variation store that does not exist",
            _ => "needs more than Font.MaxCharstringOperations (65,536) operations",
        };
        return string.Create(CultureInfo.InvariantCulture, $"The CFF2 charstring of glyph {glyphId} {what}.");
    }

    private static CffIndex RequireIndex(ReadOnlyMemory<byte> data, long offset, string name, in TableDiagnostics diagnostics)
    {
        if (!CffIndex.TryParseCff2(data, offset, out CffIndex index, out string? fault))
        {
            diagnostics.ThrowUnusable(offset, "The " + name + " INDEX is broken: " + fault);
        }

        return index;
    }

    // VariationStore data: a uint16 length, then the item variation store, whose offsets count from its own start.
    private static ItemVariationStore? ReadVariationStore(ReadOnlyMemory<byte> data, CffDict topDict, int topDictOffset, in TableDiagnostics diagnostics)
    {
        if (!topDict.Contains(CffDict.VariationStore))
        {
            return null;
        }

        ReadOnlySpan<byte> span = data.Span;
        int offset = topDict.GetInteger(CffDict.VariationStore, -1);
        if (offset <= 0 || !FontDataReader.IsRangeValid(span.Length, offset, 2))
        {
            diagnostics.Fault(topDictOffset, "The VariationStore lies outside the CFF2 table; the glyphs do not vary and blends fail.");
            return null;
        }

        int length = LayoutData.U16(span, offset);
        int available = span.Length - offset - 2;
        if (length > available)
        {
            diagnostics.Fault(offset, "The VariationStore is longer than the CFF2 table; it is cut at the end of the table.");
            length = available;
        }

        var store = ItemVariationStore.Parse(data.Slice(offset + 2, length), 0);
        if (store is null)
        {
            diagnostics.Fault(offset + 2, "The item variation store is cut off or not of format 1; the glyphs do not vary and blends fail.");
        }

        return store;
    }

    private static void ReadFontDicts(ReadOnlyMemory<byte> data, CffDict topDict, int glyphCount, ref Parts parts, in TableDiagnostics diagnostics)
    {
        int fdArrayOffset = topDict.GetInteger(CffDict.FdArray, -1);
        CffIndex fdArray = CffIndex.Empty;
        if (fdArrayOffset <= 0 || !CffIndex.TryParseCff2(data, fdArrayOffset, out fdArray, out _) || fdArray.Count == 0)
        {
            diagnostics.ThrowUnusable(Math.Max(fdArrayOffset, 0), "The CFF2 table has no usable FDArray.");
        }

        // The INDEX holds at least one offset byte per Font DICT, so the arrays are bounded by the table.
        int used = Math.Min(fdArray.Count, MaxFontDicts);
        var privateDicts = new CffPrivateDict[used];
        int[] variationIndexes = new int[used];
        for (int fd = 0; fd < used; fd++)
        {
            int dictOffset = fdArray.GetItemOffset(fd);
            if (!CffDict.TryParseCff2(fdArray.GetItem(fd).Span, null, out CffDict fontDict, out string? fault, out int faultOffset))
            {
                diagnostics.Fault(dictOffset + faultOffset, "A Font DICT is malformed and its Private DICT is not used: " + fault);
                privateDicts[fd] = CffPrivateDict.Default;
                continue;
            }

            privateDicts[fd] = ReadPrivateDict(data, fontDict, parts.Store, dictOffset, diagnostics, out variationIndexes[fd]);
        }

        parts.PrivateDicts = privateDicts;
        parts.VariationIndexes = variationIndexes;
        if (!topDict.Contains(CffDict.FdSelect))
        {
            if (used > 1)
            {
                diagnostics.Fault(fdArrayOffset, "The FDArray has more than one Font DICT but there is no FDSelect; every glyph uses Font DICT 0.");
            }

            return;
        }

        int fdSelectOffset = topDict.GetInteger(CffDict.FdSelect, -1);
        string? selectFault = null;
        if (fdSelectOffset > 0 && CffFdSelect.TryParseCff2(data.Span, fdSelectOffset, glyphCount, used, out CffFdSelect? select, out selectFault))
        {
            parts.FdSelect = select;
            return;
        }

        diagnostics.Fault(Math.Max(fdSelectOffset, 0), (fdSelectOffset > 0 ? "FDSelect is broken: " + selectFault : "The FDSelect offset is not valid.") + " Every glyph uses Font DICT 0.");
    }

    private static CffPrivateDict ReadPrivateDict(ReadOnlyMemory<byte> data, CffDict fontDict, ItemVariationStore? store, int fontDictOffset, in TableDiagnostics diagnostics, out int variationIndex)
    {
        variationIndex = 0;
        if (!fontDict.TryGet(CffDict.Private, out ReadOnlySpan<double> operands))
        {
            diagnostics.Fault(fontDictOffset, "The Private DICT of a Font DICT is missing; defaults are used.");
            return CffPrivateDict.Default;
        }

        int size = operands.Length == 2 ? CffTable.ToInteger(operands[0]) : -1;
        int offset = operands.Length == 2 ? CffTable.ToInteger(operands[1]) : -1;
        if (size < 0 || offset < 0 || !FontDataReader.IsRangeValid(data.Length, offset, size))
        {
            diagnostics.Fault(fontDictOffset, "The Private DICT of a Font DICT lies outside the CFF2 table; defaults are used.");
            return CffPrivateDict.Default;
        }

        if (!CffDict.TryParseCff2(data.Span.Slice(offset, size), store, out CffDict dict, out string? fault, out int faultOffset))
        {
            diagnostics.Fault(offset + faultOffset, "The Private DICT of a Font DICT is malformed and defaults are used: " + fault);
            return CffPrivateDict.Default;
        }

        if (dict.Contains(CffDict.VsIndex))
        {
            int vsindex = dict.GetInteger(CffDict.VsIndex, -1);
            if (store is not null && (vsindex < 0 || store.GetRegionIndexCount(vsindex) < 0))
            {
                diagnostics.Fault(offset, "The vsindex of a Private DICT names no item variation data; 0 is used.");
            }
            else
            {
                variationIndex = Math.Max(vsindex, 0);
            }
        }

        CffIndex localSubrs = CffIndex.Empty;
        if (dict.Contains(CffDict.Subrs))
        {
            long subrsOffset = (long)offset + dict.GetInteger(CffDict.Subrs, -offset - 1);
            if (!CffIndex.TryParseCff2(data, subrsOffset, out localSubrs, out string? subrsFault))
            {
                diagnostics.Fault(Math.Max(subrsOffset, 0), "The local Subr INDEX of a Private DICT is broken and not used: " + subrsFault);
                localSubrs = CffIndex.Empty;
            }
        }

        return new CffPrivateDict(dict, localSubrs);
    }

    private struct Parts
    {
        public int Major;
        public int Minor;
        public CffDict TopDict;
        public CffIndex GlobalSubrs;
        public CffIndex CharStrings;
        public double[] FontMatrix;
        public ItemVariationStore? Store;
        public CffPrivateDict[] PrivateDicts;
        public int[] VariationIndexes;
        public CffFdSelect? FdSelect;
    }
}
