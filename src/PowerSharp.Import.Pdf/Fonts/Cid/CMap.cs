// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Fonts.Cid;

/// <summary>A codespace range of a CMap: the codes of <paramref name="Length"/> bytes whose every byte lies between the bytes of the two bounds.</summary>
/// <param name="Length">The number of bytes of a code, 1 to 4.</param>
/// <param name="Low">The lower bound.</param>
/// <param name="High">The upper bound.</param>
internal readonly record struct CodespaceRange(int Length, uint Low, uint High)
{
    /// <summary>Counts the leading bytes of a code that lie in the range.</summary>
    /// <param name="bytes">The bytes at the current position of the string.</param>
    /// <returns>The number of matching bytes; <see cref="Length"/> when the code belongs to the range.</returns>
    public int CountMatches(ReadOnlySpan<byte> bytes)
    {
        int count = Math.Min(Length, bytes.Length);
        for (int i = 0; i < count; i++)
        {
            int shift = (Length - 1 - i) * 8;
            if (bytes[i] < (byte)(Low >> shift) || bytes[i] > (byte)(High >> shift))
            {
                return i;
            }
        }

        return count;
    }
}

/// <summary>A character code taken from a string.</summary>
/// <param name="Value">The code, its first byte in the highest place.</param>
/// <param name="Length">The number of bytes that it takes, at least 1.</param>
/// <param name="IsValid">Whether it lies in the codespace of the font.</param>
internal readonly record struct PdfCode(uint Value, int Length, bool IsValid = true)
{
    /// <summary>Gets a value that tells whether word spacing applies: the single-byte code 32 (ISO 32000-2 section 9.3.3).</summary>
    public bool IsWordSpace => Length == 1 && Value == 32;
}

/// <summary>
/// A CMap (ISO 32000-2 section 9.7.5, Adobe Technical Note #5014; T31.12.01, FR-IMP-193): the codespace, and the mappings from character codes to CIDs or to
/// Unicode text as sorted range tables. A CMap based on another one (<c>usecmap</c>) asks it for what it does not map itself.
/// </summary>
/// <remarks>Instances are immutable and thread-safe.</remarks>
internal sealed class CMap
{
    /// <summary>The most codespace ranges of a CMap; the published ones have at most a few dozen. Every code is compared with each of them.</summary>
    public const int MaxCodespaceRanges = 256;

    /// <summary>The most CMaps in a chain of <c>usecmap</c>; the published ones have at most three.</summary>
    public const int MaxUseDepth = 16;

    private readonly CodespaceRange[] _codespaces;
    private readonly RangeTable<uint> _cids;
    private readonly RangeTable<uint> _notdefs;
    private readonly RangeTable<CMapText> _texts;
    private readonly bool _isIdentity;

    /// <summary>Initializes a new instance of the <see cref="CMap"/> class.</summary>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <param name="isVertical">Whether <c>/WMode</c> is 1.</param>
    /// <param name="parent">The CMap that this one is based on.</param>
    /// <param name="codespaces">The codespace ranges; those of the parent are added.</param>
    /// <param name="cids">The CIDs by <see cref="Key"/>.</param>
    /// <param name="notdefs">The CIDs for codes without a glyph.</param>
    /// <param name="texts">The Unicode text.</param>
    public CMap(
        string? name,
        bool isVertical,
        CMap? parent,
        IReadOnlyCollection<CodespaceRange> codespaces,
        RangeTable<uint> cids,
        RangeTable<uint> notdefs,
        RangeTable<CMapText> texts)
    {
        ArgumentNullException.ThrowIfNull(codespaces);
        Name = name;
        IsVertical = isVertical;
        Parent = parent;
        UseDepth = parent is null ? 1 : parent.UseDepth + 1;
        _cids = cids;
        _notdefs = notdefs;
        _texts = texts;
        var ranges = new List<CodespaceRange>(codespaces);
        if (parent is not null)
        {
            foreach (CodespaceRange range in parent._codespaces)
            {
                if (ranges.Count < MaxCodespaceRanges && !ranges.Contains(range))
                {
                    ranges.Add(range);
                }
            }
        }

        _codespaces = ranges.Count > 0 ? [.. ranges] : InferCodespaces();
    }

    private CMap(string name, bool isVertical)
        : this(name, isVertical, null, [new CodespaceRange(2, 0, 0xFFFF)], RangeTable<uint>.Empty, RangeTable<uint>.Empty, RangeTable<CMapText>.Empty)
    {
        _isIdentity = true;
    }

    /// <summary>Gets <c>Identity-H</c>: two-byte codes that are CIDs.</summary>
    public static CMap IdentityH { get; } = new("Identity-H", isVertical: false);

    /// <summary>Gets <c>Identity-V</c>: <c>Identity-H</c> for vertical writing.</summary>
    public static CMap IdentityV { get; } = new("Identity-V", isVertical: true);

    /// <summary>Gets the name, or <see langword="null"/>.</summary>
    public string? Name { get; }

    /// <summary>Gets a value that tells whether the writing is vertical (<c>/WMode 1</c>).</summary>
    public bool IsVertical { get; }

    /// <summary>Gets the CMap that this one is based on.</summary>
    public CMap? Parent { get; }

    /// <summary>Gets the number of CMaps in the chain that starts here.</summary>
    public int UseDepth { get; }

    /// <summary>Gets the codespace ranges.</summary>
    public ReadOnlySpan<CodespaceRange> Codespaces => _codespaces;

    /// <summary>Gets the number of ranges of the CMap itself, without those of its parent.</summary>
    public int RangeCount => _cids.Count + _notdefs.Count + _texts.Count;

    /// <summary>Gets a value that tells whether the CMap or a parent maps codes to text.</summary>
    public bool HasText => _texts.Count > 0 || Parent is { HasText: true };

    /// <summary>Makes the key of a code in the range tables: codes of different lengths are different codes.</summary>
    /// <param name="value">The code.</param>
    /// <param name="length">Its number of bytes.</param>
    /// <returns>The key.</returns>
    public static ulong Key(uint value, int length)
    {
        return ((ulong)length << 32) | value;
    }

    /// <summary>
    /// Takes the next code from a string (section 9.7.6.2). Bytes outside the codespace take the length of the range that matches most of them, and of the
    /// shortest such range (section 9.7.6.3).
    /// </summary>
    /// <param name="bytes">The rest of the string, not empty.</param>
    /// <returns>The code; it never takes more bytes than there are.</returns>
    public PdfCode ReadCode(ReadOnlySpan<byte> bytes)
    {
        ArgumentOutOfRangeException.ThrowIfZero(bytes.Length, nameof(bytes));
        int bestLength = 0;
        int bestMatches = -1;
        int fullLength = 0;
        foreach (CodespaceRange range in _codespaces)
        {
            int matches = range.CountMatches(bytes);
            if (matches == range.Length)
            {
                fullLength = fullLength == 0 ? matches : Math.Min(fullLength, matches);
            }
            else if (matches > bestMatches || (matches == bestMatches && range.Length < bestLength))
            {
                bestMatches = matches;
                bestLength = range.Length;
            }
        }

        // Without a match of even the first byte the shortest codes count, whatever range they are in.
        if (fullLength == 0 && bestMatches == 0)
        {
            foreach (CodespaceRange range in _codespaces)
            {
                bestLength = Math.Min(bestLength, range.Length);
            }
        }

        int length = Math.Min(fullLength > 0 ? fullLength : bestLength, bytes.Length);
        uint value = 0;
        for (int i = 0; i < length; i++)
        {
            value = (value << 8) | bytes[i];
        }

        return new PdfCode(value, length, fullLength > 0);
    }

    /// <summary>Finds the CID of a code.</summary>
    /// <param name="code">The code.</param>
    /// <param name="cid">The CID.</param>
    /// <returns><see langword="false"/> when neither the CMap nor its parents map the code.</returns>
    public bool TryGetCid(in PdfCode code, out int cid)
    {
        cid = 0;
        for (CMap? map = this; map is not null && code.IsValid; map = map.Parent)
        {
            if (map._isIdentity)
            {
                cid = (int)(code.Value & 0xFFFF);
                return true;
            }

            if (map._cids.TryGet(Key(code.Value, code.Length), out uint first, out ulong offset))
            {
                ulong value = first + offset;
                cid = value <= 0xFFFF ? (int)value : 0;
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the CID that stands for a code without a glyph (section 9.7.6.3).</summary>
    /// <param name="code">The code.</param>
    /// <returns>The CID of the notdef mappings, or 0.</returns>
    public int GetNotdefCid(in PdfCode code)
    {
        for (CMap? map = this; map is not null; map = map.Parent)
        {
            if (map._notdefs.TryGet(Key(code.Value, code.Length), out uint cid, out _))
            {
                return cid <= 0xFFFF ? (int)cid : 0;
            }
        }

        return 0;
    }

    /// <summary>Finds the Unicode text of a code.</summary>
    /// <param name="value">The code.</param>
    /// <param name="length">Its number of bytes.</param>
    /// <returns>The text, which may be unusable (<see cref="UnicodeMapper"/> decides), or <see langword="null"/> when the code is not mapped.</returns>
    public string? GetText(uint value, int length)
    {
        ulong key = Key(value, length);
        for (CMap? map = this; map is not null; map = map.Parent)
        {
            if (map._texts.TryGet(key, out CMapText text, out ulong offset))
            {
                return text.At(offset);
            }
        }

        return null;
    }

    /// <summary>Gets the CID ranges in key order, for tests.</summary>
    /// <param name="index">The position.</param>
    /// <returns>The range.</returns>
    internal (ulong Low, ulong High, ulong Origin, uint Value) GetCidRange(int index)
    {
        return _cids.GetRange(index);
    }

    /// <summary>Gets the number of CID ranges.</summary>
    internal int CidRangeCount => _cids.Count;

    // A CMap without a codespace is broken; the lengths of its mappings are the best guess, and two bytes without any.
    private CodespaceRange[] InferCodespaces()
    {
        bool[] used = new bool[5];
        Mark(_cids, used);
        Mark(_notdefs, used);
        Mark(_texts, used);
        var ranges = new List<CodespaceRange>();
        for (int length = 1; length <= 4; length++)
        {
            if (used[length])
            {
                ranges.Add(new CodespaceRange(length, 0, uint.MaxValue >> (32 - (8 * length))));
            }
        }

        return ranges.Count > 0 ? [.. ranges] : [new CodespaceRange(2, 0, 0xFFFF)];

        static void Mark<T>(RangeTable<T> table, bool[] used)
        {
            for (int length = 1; length <= 4; length++)
            {
                used[length] |= table.HasAny(Key(0, length), Key(uint.MaxValue, length));
            }
        }
    }
}

/// <summary>The Unicode target of a range of codes: the text of its first code. The following codes add their distance to the last UTF-16 unit.</summary>
/// <param name="CodePoint">The code point of the first code, or -1 when <paramref name="Text"/> holds the text.</param>
/// <param name="Text">The text, for anything but one valid code point.</param>
internal readonly record struct CMapText(int CodePoint, string? Text)
{
    /// <summary>Makes the target of a text.</summary>
    /// <param name="text">The text of the first code.</param>
    /// <returns>The target.</returns>
    public static CMapText Create(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 1 && !char.IsSurrogate(text[0]) ? new CMapText(text[0], null)
            : text.Length == 2 && char.IsSurrogatePair(text[0], text[1]) ? new CMapText(char.ConvertToUtf32(text[0], text[1]), null)
            : new CMapText(-1, text);
    }

    /// <summary>Gets the text of a code of the range.</summary>
    /// <param name="offset">The distance of the code from the first one.</param>
    /// <returns>The text, or <see langword="null"/> when the last unit would overflow.</returns>
    public string? At(ulong offset)
    {
        if (Text is null)
        {
            ulong codePoint = (ulong)CodePoint + offset;
            return codePoint > 0x10FFFF ? null : codePoint is >= 0xD800 and <= 0xDFFF ? ((char)codePoint).ToString() : char.ConvertFromUtf32((int)codePoint);
        }

        if (offset == 0 || Text.Length == 0)
        {
            return Text;
        }

        ulong last = Text[^1] + offset;
        return last > 0xFFFF ? null : string.Concat(Text.AsSpan(0, Text.Length - 1), new ReadOnlySpan<char>([(char)last]));
    }
}
