// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The <c>CFF </c> table of an OpenType font, or a bare CFF font program (Adobe Technical Note #5176; chapter 12 FR-LYT-013,
/// FR-LYT-014): the header, the Name, Top DICT, String and Global Subr INDEXes, the CharStrings, the Private DICT with its local
/// subroutines, the charset and encoding of a name-keyed font and the ROS, FDArray and FDSelect of a CID-keyed font. Glyph outlines
/// come from the Type 2 interpreter (<see cref="Type2Interpreter"/>).
/// </summary>
/// <remarks>
/// <para>
/// Faults follow chapter 12 section 6.1.1. A broken header, Name, Top DICT, String or Global Subr INDEX, a missing or broken CharStrings
/// INDEX, charstrings of a type other than 2, or a CID-keyed font without a usable FDArray make the face unusable: PS1201 and
/// <see cref="CorruptDocumentException"/>. A broken Private DICT, local Subr INDEX, charset, encoding or FDSelect is reported with
/// PS1202 and replaced by defaults (no local subroutines, identity charset, no encoding, Font DICT 0). A broken charstring gives an
/// empty outline with PS1202 (<see cref="TryDrawGlyph"/>); a glyph that exceeds <c>Font.MaxCharstringOperations</c> makes the face
/// unusable (FR-LYT-430).
/// </para>
/// <para>
/// Only the first font of the FontSet is read; an OpenType <c>CFF </c> table holds exactly one. Every structure is checked once when the
/// table is parsed, so the glyph accessors cannot leave the data. Allocation is bounded by the data: the per-glyph arrays have the glyph
/// count of the CharStrings INDEX, which the INDEX itself has to hold. The object is immutable and thread-safe; outlines are built in a
/// buffer per thread.
/// </para>
/// </remarks>
internal sealed class CffTable
{
    [ThreadStatic]
    private static CharstringPath? s_path;

    private readonly TableDiagnostics _diagnostics;
    private readonly CffIndex _strings;
    private readonly CffIndex _globalSubrs;
    private readonly CffIndex _charStrings;
    private readonly CffPrivateDict[] _privateDicts;
    private readonly CffFdSelect? _fdSelect;
    private readonly double[] _fontMatrix;
    private readonly double[] _fontBBox;
    private readonly double[]?[] _fontDictMatrices;
    private readonly CffDict[] _fontDicts;
    private Dictionary<string, int>? _glyphsByName;

    private CffTable(in TableDiagnostics diagnostics, in Parts parts)
    {
        _diagnostics = diagnostics;
        _strings = parts.Strings;
        _globalSubrs = parts.GlobalSubrs;
        _charStrings = parts.CharStrings;
        _privateDicts = parts.PrivateDicts;
        _fdSelect = parts.FdSelect;
        _fontMatrix = parts.FontMatrix;
        _fontBBox = parts.FontBBox;
        _fontDictMatrices = parts.FontDictMatrices ?? [];
        _fontDicts = parts.FontDicts ?? [];
        MajorVersion = parts.Major;
        MinorVersion = parts.Minor;
        FontName = parts.FontName;
        TopDict = parts.TopDict;
        Charset = parts.Charset;
        Encoding = parts.Encoding;
    }

    /// <summary>Gets the major version of the header: 1.</summary>
    public int MajorVersion { get; }

    /// <summary>Gets the minor version of the header.</summary>
    public int MinorVersion { get; }

    /// <summary>Gets the PostScript name of the font from the Name INDEX; empty when the INDEX has no name.</summary>
    public string FontName { get; }

    /// <summary>Gets the Top DICT.</summary>
    public CffDict TopDict { get; }

    /// <summary>Gets a value indicating whether the font is CID-keyed: its Top DICT starts with <c>ROS</c>.</summary>
    public bool IsCidKeyed => _fdSelect is not null;

    /// <summary>Gets the number of glyphs: the count of the CharStrings INDEX.</summary>
    public int GlyphCount => _charStrings.Count;

    /// <summary>Gets the number of global subroutines.</summary>
    public int GlobalSubrCount => _globalSubrs.Count;

    /// <summary>Gets the Global Subr INDEX.</summary>
    public CffIndex GlobalSubrs => _globalSubrs;

    /// <summary>Gets the charset: SIDs of a name-keyed font, CIDs of a CID-keyed font.</summary>
    public CffCharset Charset { get; }

    /// <summary>Gets the encoding of a name-keyed font; <see langword="null"/> for a CID-keyed font or when the encoding is broken.</summary>
    public CffEncoding? Encoding { get; }

    /// <summary>Gets the number of Font DICTs: the count of the FDArray (at most 256 are used), 1 for a name-keyed font.</summary>
    public int FontDictCount => _privateDicts.Length;

    /// <summary>Gets <c>FontMatrix</c> of the Top DICT: six numbers, by default 0.001 0 0 0.001 0 0.</summary>
    public ReadOnlySpan<double> FontMatrix => _fontMatrix;

    /// <summary>Gets <c>FontBBox</c> of the Top DICT: x min, y min, x max and y max in font units, by default 0 0 0 0.</summary>
    public ReadOnlySpan<double> FontBBox => _fontBBox;

    /// <summary>Gets <c>FontMatrix</c> of a Font DICT of a CID-keyed font (Adobe Technical Note #5176, section 9), which concatenates with that of the Top DICT.</summary>
    /// <param name="fontDictIndex">The Font DICT index, see <see cref="GetFontDictIndex"/>.</param>
    /// <returns>The six numbers; empty when the Font DICT has none (always for a name-keyed font) or the index is outside the FDArray.</returns>
    public ReadOnlySpan<double> GetFontDictMatrix(int fontDictIndex)
    {
        return (uint)fontDictIndex < (uint)_fontDictMatrices.Length ? _fontDictMatrices[fontDictIndex] : default;
    }

    /// <summary>Gets <c>isFixedPitch</c> of the Top DICT.</summary>
    public bool IsFixedPitch => TopDict.GetNumber(CffDict.IsFixedPitch, 0) != 0;

    /// <summary>Gets <c>ItalicAngle</c> of the Top DICT in degrees.</summary>
    public double ItalicAngle => TopDict.GetNumber(CffDict.ItalicAngle, 0);

    /// <summary>Gets <c>UnderlinePosition</c> of the Top DICT in font units, by default -100.</summary>
    public double UnderlinePosition => TopDict.GetNumber(CffDict.UnderlinePosition, -100);

    /// <summary>Gets <c>UnderlineThickness</c> of the Top DICT in font units, by default 50.</summary>
    public double UnderlineThickness => TopDict.GetNumber(CffDict.UnderlineThickness, 50);

    /// <summary>Gets the registry of the <c>ROS</c> of a CID-keyed font, such as <c>Adobe</c>; <see langword="null"/> for a name-keyed font.</summary>
    public string? Registry => TopDict.TryGet(CffDict.Ros, out ReadOnlySpan<double> ros) && ros.Length == 3 ? GetString(ToInteger(ros[0])) : null;

    /// <summary>Gets the ordering of the <c>ROS</c> of a CID-keyed font, such as <c>Identity</c>; <see langword="null"/> for a name-keyed font.</summary>
    public string? Ordering => TopDict.TryGet(CffDict.Ros, out ReadOnlySpan<double> ros) && ros.Length == 3 ? GetString(ToInteger(ros[1])) : null;

    /// <summary>Gets the supplement of the <c>ROS</c> of a CID-keyed font; 0 for a name-keyed font.</summary>
    public int Supplement => TopDict.TryGet(CffDict.Ros, out ReadOnlySpan<double> ros) && ros.Length == 3 ? ToInteger(ros[2]) : 0;

    /// <summary>Gets <c>CIDCount</c> of a CID-keyed font, by default 8720; 0 for a name-keyed font.</summary>
    public int CidCount => IsCidKeyed ? TopDict.GetInteger(CffDict.CidCount, 8720) : 0;

    /// <summary>Gets the string of a Top DICT operator whose operand is a SID, such as <see cref="CffDict.FullName"/> or <see cref="CffDict.Notice"/>.</summary>
    /// <param name="op">The operator.</param>
    /// <returns>The string, or <see langword="null"/> when the operator is absent or its SID is not a string of the font.</returns>
    public string? GetTopDictString(int op)
    {
        return TopDict.Contains(op) ? GetString(TopDict.GetInteger(op, -1)) : null;
    }

    /// <summary>Reads the <c>CFF </c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none.</returns>
    /// <exception cref="CorruptDocumentException">The table is unusable (PS1201, reported first).</exception>
    public static CffTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        if (!TableDiagnostics.TryOpen(directory, SfntTag.Cff, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics))
        {
            return null;
        }

        return Parse(data, diagnostics);
    }

    /// <summary>Parses CFF data: a <c>CFF </c> table or a bare CFF font program.</summary>
    /// <param name="data">The CFF data; the table keeps it.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table.</returns>
    /// <exception cref="CorruptDocumentException">The data is unusable (PS1201, reported first).</exception>
    public static CffTable Parse(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics)
    {
        ReadOnlySpan<byte> span = data.Span;
        if (span.Length < 4)
        {
            diagnostics.ThrowUnusable(0, "The CFF header is cut off.");
        }

        int major = span[0];
        int minor = span[1];
        int headerSize = span[2];
        if (major != 1)
        {
            diagnostics.ThrowUnusable(0, "The CFF major version is not 1.");
        }

        if (headerSize < 4 || headerSize > span.Length)
        {
            diagnostics.ThrowUnusable(2, "The CFF header size is outside the data.");
        }

        CffIndex names = RequireIndex(data, headerSize, "Name", diagnostics);
        CffIndex topDicts = RequireIndex(data, names.End, "Top DICT", diagnostics);
        CffIndex strings = RequireIndex(data, topDicts.End, "String", diagnostics);
        CffIndex globalSubrs = RequireIndex(data, strings.End, "Global Subr", diagnostics);
        if (topDicts.Count == 0)
        {
            diagnostics.ThrowUnusable(topDicts.Start, "The Top DICT INDEX is empty.");
        }

        if (names.Count != 1 || topDicts.Count != 1)
        {
            diagnostics.Fault(names.Start, "The CFF data holds more than one font or its Name and Top DICT INDEXes differ in count; the first font is used.");
        }

        string fontName = names.Count > 0 ? DecodeString(names.GetItem(0).Span) : string.Empty;
        if (!CffDict.TryParse(topDicts.GetItem(0).Span, out CffDict topDict, out string? dictFault, out int dictFaultOffset))
        {
            diagnostics.ThrowUnusable(topDicts.GetItemOffset(0) + dictFaultOffset, "The Top DICT is malformed: " + dictFault);
        }

        if (topDict.GetNumber(CffDict.CharstringType, 2) != 2)
        {
            diagnostics.ThrowUnusable(topDicts.GetItemOffset(0), "The charstrings are not of Type 2.");
        }

        int charStringsOffset = topDict.GetInteger(CffDict.CharStrings, -1);
        if (charStringsOffset <= 0)
        {
            diagnostics.ThrowUnusable(topDicts.GetItemOffset(0), "The Top DICT has no CharStrings offset.");
        }

        CffIndex charStrings = RequireIndex(data, charStringsOffset, "CharStrings", diagnostics);
        int glyphCount = charStrings.Count;
        if (glyphCount == 0)
        {
            diagnostics.ThrowUnusable(charStringsOffset, "The CharStrings INDEX is empty.");
        }

        var parts = new Parts
        {
            Major = major,
            Minor = minor,
            FontName = fontName,
            TopDict = topDict,
            Strings = strings,
            GlobalSubrs = globalSubrs,
            CharStrings = charStrings,
            FontMatrix = ReadArray(topDict, CffDict.FontMatrix, [0.001, 0, 0, 0.001, 0, 0], "FontMatrix", topDicts.GetItemOffset(0), diagnostics),
            FontBBox = ReadArray(topDict, CffDict.FontBBox, [0, 0, 0, 0], "FontBBox", topDicts.GetItemOffset(0), diagnostics),
        };

        bool cidKeyed = topDict.Contains(CffDict.Ros);
        if (cidKeyed)
        {
            ReadCidStructures(data, topDict, glyphCount, ref parts, diagnostics);
        }
        else
        {
            parts.PrivateDicts = [ReadPrivateDict(data, topDict, "Private DICT", topDicts.GetItemOffset(0), diagnostics)];
        }

        parts.Charset = ReadCharset(span, topDict, glyphCount, cidKeyed, diagnostics);
        parts.Encoding = cidKeyed ? null : ReadEncoding(span, topDict, glyphCount, parts.Charset, diagnostics);
        return new CffTable(diagnostics, parts);
    }

    /// <summary>Gets a string by its SID: a standard string or an entry of the String INDEX.</summary>
    /// <param name="sid">The SID.</param>
    /// <returns>The string, or <see langword="null"/> when the SID names no string.</returns>
    public string? GetString(int sid)
    {
        if (sid < 0)
        {
            return null;
        }

        if (sid < CffStandardStrings.Count)
        {
            return CffStandardStrings.Get(sid);
        }

        int index = sid - CffStandardStrings.Count;
        return index < _strings.Count ? DecodeString(_strings.GetItem(index).Span) : null;
    }

    /// <summary>Gets the name of a glyph of a name-keyed font.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The name, or <see langword="null"/> for a CID-keyed font, a glyph outside the font or a SID without a string.</returns>
    public string? GetGlyphName(int glyphId)
    {
        if (IsCidKeyed || (uint)glyphId >= (uint)GlyphCount)
        {
            return null;
        }

        return GetString(Charset.GetId(glyphId));
    }

    /// <summary>Finds a glyph of a name-keyed font by its name.</summary>
    /// <param name="name">The glyph name.</param>
    /// <param name="glyphId">The first glyph with that name.</param>
    /// <returns><see langword="true"/> when the font has a glyph of that name.</returns>
    public bool TryGetGlyphByName(string name, out int glyphId)
    {
        ArgumentNullException.ThrowIfNull(name);
        glyphId = 0;
        if (IsCidKeyed)
        {
            return false;
        }

        Dictionary<string, int> names = LazyInitializer.EnsureInitialized(ref _glyphsByName, BuildNameMap);
        return names.TryGetValue(name, out glyphId);
    }

    /// <summary>Finds a glyph of a CID-keyed font by its CID.</summary>
    /// <param name="cid">The CID.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <returns><see langword="true"/> when the font is CID-keyed and has a glyph for the CID.</returns>
    public bool TryGetGlyphByCid(int cid, out int glyphId)
    {
        glyphId = 0;
        return IsCidKeyed && Charset.TryGetGlyph(cid, out glyphId);
    }

    /// <summary>Finds a glyph of a name-keyed font by a code of its encoding.</summary>
    /// <param name="code">The one-byte code.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <returns><see langword="true"/> when the encoding maps the code to a glyph other than <c>.notdef</c>.</returns>
    public bool TryGetGlyphByCode(byte code, out int glyphId)
    {
        glyphId = Encoding?.GetGlyph(code) ?? 0;
        return glyphId != 0;
    }

    /// <summary>Gets the Font DICT of a glyph: the index in the FDArray of a CID-keyed font, 0 for a name-keyed font.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The index.</returns>
    public int GetFontDictIndex(int glyphId)
    {
        return _fdSelect?.GetFontDict(glyphId) ?? 0;
    }

    /// <summary>Gets a Private DICT with its local subroutines.</summary>
    /// <param name="fontDictIndex">The Font DICT index, see <see cref="GetFontDictIndex"/>.</param>
    /// <returns>The Private DICT.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontDictIndex"/> is not below <see cref="FontDictCount"/>.</exception>
    public CffPrivateDict GetPrivateDict(int fontDictIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fontDictIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(fontDictIndex, _privateDicts.Length);
        return _privateDicts[fontDictIndex];
    }

    /// <summary>Gets a Font DICT of a CID-keyed font, as the FDArray stores it (its <c>Private</c> entry included).</summary>
    /// <param name="fontDictIndex">The Font DICT index, see <see cref="GetFontDictIndex"/>.</param>
    /// <returns>The DICT; <see cref="CffDict.Empty"/> for a name-keyed font, a malformed Font DICT or an index outside the FDArray.</returns>
    public CffDict GetFontDict(int fontDictIndex)
    {
        return (uint)fontDictIndex < (uint)_fontDicts.Length ? _fontDicts[fontDictIndex] : CffDict.Empty;
    }

    /// <summary>Finds the base and accent glyphs of an accented character (<c>endchar</c> with four arguments; TN5177, Appendix C).</summary>
    /// <param name="seac">The components.</param>
    /// <param name="baseGlyph">The glyph of the base character.</param>
    /// <param name="accentGlyph">The glyph of the accent.</param>
    /// <returns><see langword="true"/> when the font has both characters.</returns>
    public bool TryGetSeacGlyphs(SeacComponents seac, out int baseGlyph, out int accentGlyph)
    {
        accentGlyph = 0;
        return TryGetStandardGlyph(seac.BaseCode, out baseGlyph) & TryGetStandardGlyph(seac.AccentCode, out accentGlyph);
    }

    /// <summary>
    /// Runs the charstring of a glyph, without the base and accent of an accented character, and reports its tokens and subroutine calls
    /// to a tracer (the CFF subsetter of chapter 12 section 6.18.3). Nothing is reported to the diagnostics.
    /// </summary>
    /// <param name="glyphId">The glyph ID, inside the font.</param>
    /// <param name="tracer">The tracer.</param>
    /// <param name="seac">The components of an accented character, when the charstring ends with one.</param>
    /// <returns>The outcome; the tracer has seen the tokens up to the fault.</returns>
    internal CharstringError Trace(int glyphId, ICharstringTracer tracer, out SeacComponents? seac)
    {
        CffPrivateDict privateDict = _privateDicts[GetFontDictIndex(glyphId)];
        var context = new CharstringContext(_globalSubrs, privateDict.LocalSubrs, privateDict.DefaultWidth, privateDict.NominalWidth, privateDict.InitialRandomSeed);
        Span<int> stack = stackalloc int[Type2Interpreter.MaxStack];
        Span<int> transient = stackalloc int[Type2Interpreter.TransientArraySize];
        CharstringPath path = s_path ?? new CharstringPath();
        s_path = null;
        try
        {
            path.Clear();
            var interpreter = new Type2Interpreter(stack, transient, context, path) { Tracer = tracer };
            return interpreter.Run(_charStrings.GetItem(glyphId), 0, 0, allowSeac: !IsCidKeyed, out seac);
        }
        finally
        {
            path.Clear();
            s_path = path;
        }
    }

    /// <summary>Gets the charstring of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The charstring; empty for a glyph outside the font.</returns>
    public ReadOnlyMemory<byte> GetCharstring(int glyphId)
    {
        return _charStrings.GetItem(glyphId);
    }

    /// <summary>
    /// Draws the outline of a glyph (FR-LYT-014, FR-LYT-023). The sink receives the whole outline or nothing: a damaged charstring is
    /// reported with PS1202 and gives an empty outline, as chapter 12 section 6.1.1 requires.
    /// </summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="sink">The sink.</param>
    /// <param name="width">The advance width the charstring declares, in font units: <c>nominalWidthX</c> plus the width operand, or <c>defaultWidthX</c>. Layout takes widths from <c>hmtx</c>; this value serves bare CFF programs (FR-LYT-030).</param>
    /// <returns><see langword="true"/> when the outline was drawn; <see langword="false"/> for a glyph outside the font or a damaged charstring.</returns>
    /// <exception cref="CorruptDocumentException">The glyph needs more than <c>Font.MaxCharstringOperations</c> operations; the face is unusable (PS1201, FR-LYT-430).</exception>
    public bool TryDrawGlyph(int glyphId, ICharstringPathSink sink, out float width)
    {
        ArgumentNullException.ThrowIfNull(sink);
        width = 0;
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            return false;
        }

        CharstringPath path = s_path ?? new CharstringPath();
        s_path = null;
        try
        {
            path.Clear();
            CharstringError error = Interpret(glyphId, path, out int fixedWidth);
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
            width = CharstringPath.ToFloat(fixedWidth);
            return true;
        }
        finally
        {
            path.Clear();
            s_path = path;
        }
    }

    /// <summary>Interprets the charstring of a glyph, with the base and accent of an accented character, into a path.</summary>
    /// <param name="glyphId">The glyph ID, inside the font.</param>
    /// <param name="path">The path that receives the outline.</param>
    /// <param name="width">The declared width, 16.16 fixed point.</param>
    /// <returns>The outcome.</returns>
    internal CharstringError Interpret(int glyphId, CharstringPath path, out int width)
    {
        CffPrivateDict privateDict = _privateDicts[GetFontDictIndex(glyphId)];
        var context = new CharstringContext(_globalSubrs, privateDict.LocalSubrs, privateDict.DefaultWidth, privateDict.NominalWidth, privateDict.InitialRandomSeed);
        Span<int> stack = stackalloc int[Type2Interpreter.MaxStack];
        Span<int> transient = stackalloc int[Type2Interpreter.TransientArraySize];
        var interpreter = new Type2Interpreter(stack, transient, context, path);
        CharstringError error = interpreter.Run(_charStrings.GetItem(glyphId), 0, 0, allowSeac: !IsCidKeyed, out SeacComponents? seac);
        width = interpreter.Width;
        if (error != CharstringError.None || seac is not SeacComponents components)
        {
            return error;
        }

        if (!TryGetStandardGlyph(components.BaseCode, out int baseGlyph) || !TryGetStandardGlyph(components.AccentCode, out int accentGlyph))
        {
            return CharstringError.InvalidSeac;
        }

        error = interpreter.Run(_charStrings.GetItem(baseGlyph), 0, 0, allowSeac: false, out _);
        if (error == CharstringError.None)
        {
            error = interpreter.Run(_charStrings.GetItem(accentGlyph), components.AccentX, components.AccentY, allowSeac: false, out _);
        }

        return error;
    }

    private static string Describe(int glyphId, CharstringError error)
    {
        string what = error switch
        {
            CharstringError.Truncated => "is cut off",
            CharstringError.ReservedOperator => "uses a reserved operator",
            CharstringError.StackOverflow => "puts more than 48 operands on the stack",
            CharstringError.StackUnderflow => "gives an operator too few operands",
            CharstringError.SubroutineDepth => "nests subroutines deeper than 10",
            CharstringError.SubroutineIndex => "calls a subroutine that does not exist",
            CharstringError.InvalidOperand => "has an operand out of range",
            CharstringError.InvalidSeac => "composes an accented character that is not allowed or not in the font",
            _ => "needs more than Font.MaxCharstringOperations (65,536) operations",
        };
        return string.Create(CultureInfo.InvariantCulture, $"The charstring of glyph {glyphId} {what}.");
    }

    private static CffIndex RequireIndex(ReadOnlyMemory<byte> data, long offset, string name, in TableDiagnostics diagnostics)
    {
        if (!CffIndex.TryParse(data, offset, out CffIndex index, out string? fault))
        {
            diagnostics.ThrowUnusable(offset, "The " + name + " INDEX is broken: " + fault);
        }

        return index;
    }

    internal static double[] ReadArray(CffDict dict, int op, double[] defaults, string name, int dictOffset, in TableDiagnostics diagnostics)
    {
        if (!dict.Contains(op))
        {
            return defaults;
        }

        if (dict.TryGetArray(op, defaults.Length, out double[]? values) && Array.TrueForAll(values!, double.IsFinite))
        {
            return values!;
        }

        diagnostics.Fault(dictOffset, name + " of the Top DICT does not have " + defaults.Length.ToString(CultureInfo.InvariantCulture) + " numbers; the default is used.");
        return defaults;
    }

    private static double[]? ReadOptionalArray(CffDict dict, int op, int count, string name, int dictOffset, in TableDiagnostics diagnostics)
    {
        if (!dict.Contains(op))
        {
            return null;
        }

        if (dict.TryGetArray(op, count, out double[]? values) && Array.TrueForAll(values!, double.IsFinite))
        {
            return values;
        }

        diagnostics.Fault(dictOffset, name + " does not have " + count.ToString(CultureInfo.InvariantCulture) + " numbers and is ignored.");
        return null;
    }

    private static void ReadCidStructures(ReadOnlyMemory<byte> data, CffDict topDict, int glyphCount, ref Parts parts, in TableDiagnostics diagnostics)
    {
        int fdArrayOffset = topDict.GetInteger(CffDict.FdArray, -1);
        CffIndex fdArray = CffIndex.Empty;
        if (fdArrayOffset <= 0 || !CffIndex.TryParse(data, fdArrayOffset, out fdArray, out _) || fdArray.Count == 0)
        {
            diagnostics.ThrowUnusable(Math.Max(fdArrayOffset, 0), "The CID-keyed font has no usable FDArray.");
        }

        // FDSelect stores Font DICT numbers in one byte, so at most 256 Font DICTs can be selected.
        int used = Math.Min(fdArray.Count, 256);
        var privateDicts = new CffPrivateDict[used];
        double[]?[] matrices = new double[used][];
        var fontDicts = new CffDict[used];
        for (int fd = 0; fd < used; fd++)
        {
            int dictOffset = fdArray.GetItemOffset(fd);
            if (!CffDict.TryParse(fdArray.GetItem(fd).Span, out CffDict fontDict, out string? fault, out int faultOffset))
            {
                diagnostics.Fault(dictOffset + faultOffset, "A Font DICT is malformed and its Private DICT is not used: " + fault);
                privateDicts[fd] = CffPrivateDict.Default;
                fontDicts[fd] = CffDict.Empty;
                continue;
            }

            fontDicts[fd] = fontDict;
            privateDicts[fd] = ReadPrivateDict(data, fontDict, "Private DICT of a Font DICT", dictOffset, diagnostics);
            matrices[fd] = ReadOptionalArray(fontDict, CffDict.FontMatrix, 6, "FontMatrix of a Font DICT", dictOffset, diagnostics);
        }

        parts.PrivateDicts = privateDicts;
        parts.FontDictMatrices = matrices;
        parts.FontDicts = fontDicts;
        int fdSelectOffset = topDict.GetInteger(CffDict.FdSelect, -1);
        string? selectFault = null;
        if (fdSelectOffset > 0 && CffFdSelect.TryParse(data.Span, fdSelectOffset, glyphCount, used, out CffFdSelect? select, out selectFault))
        {
            parts.FdSelect = select;
            return;
        }

        diagnostics.Fault(Math.Max(fdSelectOffset, 0), (fdSelectOffset > 0 ? "FDSelect is broken: " + selectFault : "The CID-keyed font has no FDSelect.") + " Every glyph uses Font DICT 0.");
        parts.FdSelect = CffFdSelect.AllZero(glyphCount);
    }

    private static CffPrivateDict ReadPrivateDict(ReadOnlyMemory<byte> data, CffDict owner, string name, int ownerOffset, in TableDiagnostics diagnostics)
    {
        if (!owner.TryGet(CffDict.Private, out ReadOnlySpan<double> operands))
        {
            diagnostics.Fault(ownerOffset, "The " + name + " is missing; defaults are used.");
            return CffPrivateDict.Default;
        }

        int size = operands.Length == 2 ? ToInteger(operands[0]) : -1;
        int offset = operands.Length == 2 ? ToInteger(operands[1]) : -1;
        if (size < 0 || offset < 0 || !FontDataReader.IsRangeValid(data.Length, offset, size))
        {
            diagnostics.Fault(ownerOffset, "The " + name + " lies outside the CFF data; defaults are used.");
            return CffPrivateDict.Default;
        }

        if (!CffDict.TryParse(data.Span.Slice(offset, size), out CffDict dict, out string? fault, out int faultOffset))
        {
            diagnostics.Fault(offset + faultOffset, "The " + name + " is malformed and defaults are used: " + fault);
            return CffPrivateDict.Default;
        }

        CffIndex localSubrs = CffIndex.Empty;
        if (dict.Contains(CffDict.Subrs))
        {
            long subrsOffset = (long)offset + dict.GetInteger(CffDict.Subrs, -offset - 1);
            if (!CffIndex.TryParse(data, subrsOffset, out localSubrs, out string? subrsFault))
            {
                diagnostics.Fault(Math.Max(subrsOffset, 0), "The local Subr INDEX of the " + name + " is broken and not used: " + subrsFault);
                localSubrs = CffIndex.Empty;
            }
        }

        return new CffPrivateDict(dict, localSubrs);
    }

    private static CffCharset ReadCharset(ReadOnlySpan<byte> data, CffDict topDict, int glyphCount, bool cidKeyed, in TableDiagnostics diagnostics)
    {
        int offset = topDict.GetInteger(CffDict.Charset, 0);
        if (offset is >= 0 and <= 2)
        {
            if (!cidKeyed)
            {
                return CffCharset.Predefined(offset, glyphCount);
            }

            diagnostics.Fault(0, "The CID-keyed font has no charset; every glyph's CID is its glyph ID.");
            return CffCharset.Identity(glyphCount);
        }

        if (CffCharset.TryParse(data, offset, glyphCount, out CffCharset? charset, out string? fault))
        {
            return charset!;
        }

        diagnostics.Fault(offset, "The charset is broken and every glyph's " + (cidKeyed ? "CID" : "SID") + " is its glyph ID: " + fault);
        return CffCharset.Identity(glyphCount);
    }

    private static CffEncoding? ReadEncoding(ReadOnlySpan<byte> data, CffDict topDict, int glyphCount, CffCharset charset, in TableDiagnostics diagnostics)
    {
        int offset = topDict.GetInteger(CffDict.Encoding, 0);
        if (offset is 0 or 1)
        {
            return CffEncoding.Predefined(offset, charset);
        }

        if (CffEncoding.TryParse(data, offset, glyphCount, charset, out CffEncoding? encoding, out string? fault))
        {
            return encoding;
        }

        diagnostics.Fault(Math.Max(offset, 0), "The encoding is broken and not used: " + fault);
        return null;
    }

    internal static int ToInteger(double value)
    {
        return value is >= int.MinValue and <= int.MaxValue && value == Math.Floor(value) ? (int)value : -1;
    }

    private static string DecodeString(ReadOnlySpan<byte> bytes)
    {
        return System.Text.Encoding.Latin1.GetString(bytes);
    }

    private bool TryGetStandardGlyph(int code, out int glyphId)
    {
        int sid = CffStandardStrings.StandardEncoding[code];
        glyphId = 0;
        return sid != 0 && Charset.TryGetGlyph(sid, out glyphId);
    }

    private Dictionary<string, int> BuildNameMap()
    {
        var map = new Dictionary<string, int>(GlyphCount, StringComparer.Ordinal);
        for (int gid = 0; gid < GlyphCount; gid++)
        {
            string? name = GetGlyphName(gid);
            if (name is not null)
            {
                map.TryAdd(name, gid);
            }
        }

        return map;
    }

    private struct Parts
    {
        public int Major;
        public int Minor;
        public string FontName;
        public CffDict TopDict;
        public CffIndex Strings;
        public CffIndex GlobalSubrs;
        public CffIndex CharStrings;
        public double[] FontMatrix;
        public double[] FontBBox;
        public CffPrivateDict[] PrivateDicts;
        public double[]?[]? FontDictMatrices;
        public CffDict[]? FontDicts;
        public CffFdSelect? FdSelect;
        public CffCharset Charset;
        public CffEncoding? Encoding;
    }
}

/// <summary>
/// A Private DICT of a CFF font with its local subroutines (Adobe Technical Note #5176, section 15 "Private DICT Data"): the hinting
/// values, which outlines do not use, and the width values and subroutines, which they do.
/// </summary>
internal sealed class CffPrivateDict
{
    /// <summary>Initializes a Private DICT.</summary>
    /// <param name="dict">The parsed DICT.</param>
    /// <param name="localSubrs">The local Subr INDEX, or <see cref="CffIndex.Empty"/>.</param>
    public CffPrivateDict(CffDict dict, CffIndex localSubrs)
    {
        ArgumentNullException.ThrowIfNull(dict);
        Dict = dict;
        LocalSubrs = localSubrs;
        DefaultWidthX = dict.GetNumber(CffDict.DefaultWidthX, 0);
        NominalWidthX = dict.GetNumber(CffDict.NominalWidthX, 0);
        DefaultWidth = ToFixed(DefaultWidthX);
        NominalWidth = ToFixed(NominalWidthX);
        double seed = dict.GetNumber(CffDict.InitialRandomSeed, 0);
        InitialRandomSeed = seed is >= int.MinValue and <= int.MaxValue ? (int)seed : 0;
    }

    /// <summary>Gets a Private DICT in which every value takes its default and there are no local subroutines.</summary>
    public static CffPrivateDict Default { get; } = new(CffDict.Empty, CffIndex.Empty);

    /// <summary>Gets the DICT, for the hinting values (<c>BlueValues</c>, <c>StdHW</c> and so on).</summary>
    public CffDict Dict { get; }

    /// <summary>Gets the local Subr INDEX.</summary>
    public CffIndex LocalSubrs { get; }

    /// <summary>Gets <c>defaultWidthX</c> in font units.</summary>
    public double DefaultWidthX { get; }

    /// <summary>Gets <c>nominalWidthX</c> in font units.</summary>
    public double NominalWidthX { get; }

    /// <summary>Gets <c>defaultWidthX</c> in 16.16 fixed point.</summary>
    public int DefaultWidth { get; }

    /// <summary>Gets <c>nominalWidthX</c> in 16.16 fixed point.</summary>
    public int NominalWidth { get; }

    /// <summary>Gets <c>initialRandomSeed</c>.</summary>
    public int InitialRandomSeed { get; }

    private static int ToFixed(double value)
    {
        double scaled = Math.Round(value * 65536.0, MidpointRounding.ToEven);
        return scaled >= int.MaxValue ? int.MaxValue : scaled <= int.MinValue ? int.MinValue : (int)scaled;
    }
}
