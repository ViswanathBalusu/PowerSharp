// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The PostScript table <c>post</c> (OpenType 1.9.1, "post"; chapter 12 section 4.1, FR-LYT-009): the italic angle, the underline
/// position and thickness, the fixed-pitch flag and, for versions 1, 2 and 2.5, glyph names.
/// </summary>
/// <remarks>
/// <para>
/// Version 1.0 names the glyphs by the 258 glyphs of the standard Macintosh ordering. Version 2.0 gives every glyph an index into that
/// ordering or, from 258 on, into the Pascal strings after the index array. Version 2.5 (deprecated) gives every glyph a signed offset
/// from its own ID into the standard ordering. Version 3.0 has no names; any other version is read for its header only (PS1202).
/// </para>
/// <para>
/// A table shorter than 32 bytes is ignored (<see langword="null"/>, PS1202). A glyph-name array that does not fit is cut to what
/// fits, a Pascal string that is cut off ends the list, and an index to a string that does not exist leaves the glyph without a name;
/// each is one PS1202 per table. Names are read on request, so that parsing does not allocate a string per glyph; the reverse lookup
/// builds a dictionary on first use. The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class PostTable
{
    /// <summary>The length of the header in bytes.</summary>
    public const int HeaderLength = 32;

    /// <summary>The version <c>1.0</c>, as the raw 16.16 value.</summary>
    public const uint Version1 = 0x00010000;

    /// <summary>The version <c>2.0</c>, as the raw 16.16 value.</summary>
    public const uint Version2 = 0x00020000;

    /// <summary>The version <c>2.5</c>, as the raw 16.16 value.</summary>
    public const uint Version25 = 0x00025000;

    /// <summary>The version <c>3.0</c>, as the raw 16.16 value.</summary>
    public const uint Version3 = 0x00030000;

    private static readonly string[] s_standardNames =
    [
        ".notdef", ".null", "nonmarkingreturn", "space", "exclam", "quotedbl", "numbersign", "dollar", "percent", "ampersand",
        "quotesingle", "parenleft", "parenright", "asterisk", "plus", "comma", "hyphen", "period", "slash", "zero", "one",
        "two", "three", "four", "five", "six", "seven", "eight", "nine", "colon", "semicolon", "less", "equal", "greater",
        "question", "at", "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T",
        "U", "V", "W", "X", "Y", "Z", "bracketleft", "backslash", "bracketright", "asciicircum", "underscore", "grave", "a",
        "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m", "n", "o", "p", "q", "r", "s", "t", "u", "v", "w", "x", "y",
        "z", "braceleft", "bar", "braceright", "asciitilde", "Adieresis", "Aring", "Ccedilla", "Eacute", "Ntilde", "Odieresis",
        "Udieresis", "aacute", "agrave", "acircumflex", "adieresis", "atilde", "aring", "ccedilla", "eacute", "egrave",
        "ecircumflex", "edieresis", "iacute", "igrave", "icircumflex", "idieresis", "ntilde", "oacute", "ograve",
        "ocircumflex", "odieresis", "otilde", "uacute", "ugrave", "ucircumflex", "udieresis", "dagger", "degree", "cent",
        "sterling", "section", "bullet", "paragraph", "germandbls", "registered", "copyright", "trademark", "acute",
        "dieresis", "notequal", "AE", "Oslash", "infinity", "plusminus", "lessequal", "greaterequal", "yen", "mu",
        "partialdiff", "summation", "product", "pi", "integral", "ordfeminine", "ordmasculine", "Omega", "ae", "oslash",
        "questiondown", "exclamdown", "logicalnot", "radical", "florin", "approxequal", "Delta", "guillemotleft",
        "guillemotright", "ellipsis", "nonbreakingspace", "Agrave", "Atilde", "Otilde", "OE", "oe", "endash", "emdash",
        "quotedblleft", "quotedblright", "quoteleft", "quoteright", "divide", "lozenge", "ydieresis", "Ydieresis", "fraction",
        "currency", "guilsinglleft", "guilsinglright", "fi", "fl", "daggerdbl", "periodcentered", "quotesinglbase",
        "quotedblbase", "perthousand", "Acircumflex", "Ecircumflex", "Aacute", "Edieresis", "Egrave", "Iacute", "Icircumflex",
        "Idieresis", "Igrave", "Oacute", "Ocircumflex", "apple", "Ograve", "Uacute", "Ucircumflex", "Ugrave", "dotlessi",
        "circumflex", "tilde", "macron", "breve", "dotaccent", "ring", "cedilla", "hungarumlaut", "ogonek", "caron", "Lslash",
        "lslash", "Scaron", "scaron", "Zcaron", "zcaron", "brokenbar", "Eth", "eth", "Yacute", "yacute", "Thorn", "thorn",
        "minus", "multiply", "onesuperior", "twosuperior", "threesuperior", "onehalf", "onequarter", "threequarters", "franc",
        "Gbreve", "gbreve", "Idotaccent", "Scedilla", "scedilla", "Cacute", "cacute", "Ccaron", "ccaron", "dcroat",
    ];

    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _glyphNameCount;
    private readonly int[]? _stringOffsets;
    private readonly Lazy<Dictionary<string, ushort>> _reverse;

    private PostTable(ReadOnlyMemory<byte> data, uint version, int glyphNameCount, int[]? stringOffsets)
    {
        _data = data;
        Version = version;
        _glyphNameCount = glyphNameCount;
        _stringOffsets = stringOffsets;
        _reverse = new Lazy<Dictionary<string, ushort>>(BuildReverse);
    }

    /// <summary>Gets the number of glyph names of the standard Macintosh ordering: 258.</summary>
    public static int StandardNameCount => s_standardNames.Length;

    /// <summary>Gets the version as read, as a raw 16.16 value.</summary>
    public uint Version { get; }

    /// <summary>Gets the italic angle as the raw 16.16 value (counter-clockwise degrees from the vertical; negative for slanted-right fonts).</summary>
    public int ItalicAngleFixed { get; private init; }

    /// <summary>Gets the italic angle in degrees: the raw value divided by 65,536.</summary>
    public double ItalicAngle => ItalicAngleFixed / 65536.0;

    /// <summary>Gets <c>underlinePosition</c>: the top of the underline relative to the baseline in font units.</summary>
    public short UnderlinePosition { get; private init; }

    /// <summary>Gets <c>underlineThickness</c> in font units.</summary>
    public short UnderlineThickness { get; private init; }

    /// <summary>Gets a value indicating whether <c>isFixedPitch</c> is not 0.</summary>
    public bool IsFixedPitch { get; private init; }

    /// <summary>Gets a value indicating whether the table supplies glyph names (version 1.0, 2.0 or 2.5).</summary>
    public bool HasGlyphNames => Version is Version1 or Version2 or Version25;

    /// <summary>Gets the number of glyphs that have a name entry: 258 for version 1.0, <c>numberOfGlyphs</c> for versions 2.0 and 2.5, 0 otherwise.</summary>
    public int GlyphNameCount => _glyphNameCount;

    /// <summary>Gets the standard Macintosh glyph name with an index.</summary>
    /// <param name="index">The index, 0 to 257.</param>
    /// <returns>The name, or <see langword="null"/> when the index is outside the standard ordering.</returns>
    public static string? GetStandardName(int index)
    {
        return (uint)index < (uint)s_standardNames.Length ? s_standardNames[index] : null;
    }

    /// <summary>Reads the <c>post</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static PostTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, SfntTag.Post, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them to read glyph names.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it is shorter than <see cref="HeaderLength"/> (PS1202).</returns>
    public static PostTable? Parse(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(0, "The post table is shorter than 32 bytes and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data.Span);
        uint version = reader.ReadUInt32();
        int italicAngle = reader.ReadInt32();
        short underlinePosition = reader.ReadInt16();
        short underlineThickness = reader.ReadInt16();
        uint fixedPitch = reader.ReadUInt32();

        int nameCount = 0;
        int[]? stringOffsets = null;
        switch (version)
        {
            case Version1:
                nameCount = s_standardNames.Length;
                break;
            case Version2:
                nameCount = ReadVersion2(data.Span, diagnostics, out stringOffsets);
                break;
            case Version25:
                nameCount = ReadVersion25(data.Span, diagnostics);
                break;
            case Version3:
                break;
            default:
                diagnostics.Fault(0, "The post version is not 1.0, 2.0, 2.5 or 3.0; the glyph names are ignored.");
                break;
        }

        return new PostTable(data, version, nameCount, stringOffsets)
        {
            ItalicAngleFixed = italicAngle,
            UnderlinePosition = underlinePosition,
            UnderlineThickness = underlineThickness,
            IsFixedPitch = fixedPitch != 0,
        };
    }

    /// <summary>Gets the name of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="name">The name, or <see langword="null"/> when the table has no name for the glyph.</param>
    /// <returns><see langword="true"/> when the glyph has a name.</returns>
    public bool TryGetGlyphName(int glyphId, [NotNullWhen(true)] out string? name)
    {
        name = null;
        if ((uint)glyphId >= (uint)_glyphNameCount)
        {
            return false;
        }

        ReadOnlySpan<byte> bytes = _data.Span;
        switch (Version)
        {
            case Version1:
                name = s_standardNames[glyphId];
                return true;
            case Version25:
                {
                    int index = glyphId + (sbyte)bytes[HeaderLength + 2 + glyphId];
                    name = GetStandardName(index);
                    return name is not null;
                }

            case Version2:
                {
                    int index = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(HeaderLength + 2 + (glyphId * 2)));
                    if (index < s_standardNames.Length)
                    {
                        name = s_standardNames[index];
                        return true;
                    }

                    return TryGetCustomName(bytes, index - s_standardNames.Length, out name);
                }

            default:
                return false;
        }
    }

    /// <summary>Finds the glyph that has a name; when several glyphs have it, the lowest glyph ID.</summary>
    /// <param name="name">The glyph name, compared ordinally.</param>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns><see langword="true"/> when a glyph has the name.</returns>
    public bool TryGetGlyphId(string name, out ushort glyphId)
    {
        ArgumentNullException.ThrowIfNull(name);
        glyphId = 0;
        return HasGlyphNames && _reverse.Value.TryGetValue(name, out glyphId);
    }

    private static int ReadVersion2(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics, out int[]? stringOffsets)
    {
        stringOffsets = null;
        var reader = new FontDataReader(data);
        reader.Seek(HeaderLength);
        int count = reader.ReadUInt16();
        if (reader.IsFaulted)
        {
            diagnostics.Fault(HeaderLength, "The post table of version 2.0 ends before the glyph count; the glyph names are ignored.");
            return 0;
        }

        int fit = reader.Remaining / 2;
        if (count > fit)
        {
            diagnostics.Fault(data.Length, "The glyph name indexes do not fit in the post table; the glyphs that are missing have no name.");
            count = fit;
        }

        // The Pascal strings follow the indexes. At most one new string per glyph is useful, which bounds the array.
        int position = HeaderLength + 2 + (count * 2);
        var offsets = new List<int>();
        bool cutOff = false;
        while (position < data.Length && offsets.Count < count)
        {
            int length = data[position];
            if (position + 1 + length > data.Length)
            {
                cutOff = true;
                break;
            }

            offsets.Add(position);
            position += 1 + length;
        }

        int missing = 0;
        for (int i = 0; i < count; i++)
        {
            int index = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(HeaderLength + 2 + (i * 2)));
            if (index >= s_standardNames.Length && index - s_standardNames.Length >= offsets.Count)
            {
                missing++;
            }
        }

        if (cutOff || missing > 0)
        {
            diagnostics.Fault(position, "Glyph names are cut off or refer to strings that the post table does not have; those glyphs have no name.");
        }

        stringOffsets = [.. offsets];
        return count;
    }

    private static int ReadVersion25(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        var reader = new FontDataReader(data);
        reader.Seek(HeaderLength);
        int count = reader.ReadUInt16();
        if (reader.IsFaulted)
        {
            diagnostics.Fault(HeaderLength, "The post table of version 2.5 ends before the glyph count; the glyph names are ignored.");
            return 0;
        }

        if (count > reader.Remaining)
        {
            diagnostics.Fault(data.Length, "The glyph name offsets do not fit in the post table; the glyphs that are missing have no name.");
            count = reader.Remaining;
        }

        return count;
    }

    private bool TryGetCustomName(ReadOnlySpan<byte> bytes, int stringIndex, [NotNullWhen(true)] out string? name)
    {
        name = null;
        int[]? offsets = _stringOffsets;
        if (offsets is null || (uint)stringIndex >= (uint)offsets.Length)
        {
            return false;
        }

        int start = offsets[stringIndex];
        name = Encoding.Latin1.GetString(bytes.Slice(start + 1, bytes[start]));
        return true;
    }

    private Dictionary<string, ushort> BuildReverse()
    {
        var map = new Dictionary<string, ushort>(StringComparer.Ordinal);
        int count = Math.Min(_glyphNameCount, ushort.MaxValue + 1);
        for (int glyph = 0; glyph < count; glyph++)
        {
            if (TryGetGlyphName(glyph, out string? name))
            {
                map.TryAdd(name, (ushort)glyph);
            }
        }

        return map;
    }
}
