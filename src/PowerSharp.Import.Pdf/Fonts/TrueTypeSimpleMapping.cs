// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// Maps the codes of a simple TrueType font to glyphs (ISO 32000-2 section 9.6.5.4, T31.11.04, FR-IMP-186). A font with names goes through the Unicode
/// subtable (3, 1), the Macintosh subtable (1, 0) or the names of <c>post</c>; a symbolic font through the symbol subtable (3, 0) or the codes of (1, 0). What
/// one way does not find is tried the other way, because the flags of many files are wrong; without any subtable the code is the glyph index.
/// </summary>
internal sealed class TrueTypeSimpleMapping
{
    // The symbol subtable has its codes at U+F000 as a rule; the section allows 0xF100, 0xF200 and none, too.
    private static readonly uint[] s_symbolOffsets = [0xF000, 0, 0xF100, 0xF200];

    private readonly EmbeddedProgram _program;
    private readonly SimpleEncoding? _names;
    private readonly CmapSubtable? _unicode;
    private readonly CmapSubtable? _symbol;
    private readonly CmapSubtable? _macintosh;

    /// <summary>Initializes a new instance of the <see cref="TrueTypeSimpleMapping"/> class.</summary>
    /// <param name="program">The font program.</param>
    /// <param name="names">The glyph names of the codes, or <see langword="null"/> for a symbolic font without <c>/Encoding</c>.</param>
    public TrueTypeSimpleMapping(EmbeddedProgram program, SimpleEncoding? names)
    {
        ArgumentNullException.ThrowIfNull(program);
        _program = program;
        _names = names;
        _unicode = Find(3, 10) ?? Find(3, 1) ?? FindUnicodePlatform();
        _symbol = Find(3, 0);
        _macintosh = Find(1, 0);
    }

    /// <summary>Gets the glyph of a code.</summary>
    /// <param name="code">The code, 0 to 255.</param>
    /// <returns>The glyph, or 0.</returns>
    public uint GetGlyph(int code)
    {
        if (_names?[code] is { } name && FindByName(name) is not 0 and var named)
        {
            return named;
        }

        if (FindByCode((uint)code) is not 0 and var direct)
        {
            return direct;
        }

        bool hasNoMap = _unicode is null && _symbol is null && _macintosh is null;
        return hasNoMap && code < _program.Face.GlyphCount ? (uint)code : 0;
    }

    private uint FindByName(string name)
    {
        ushort glyph;
        if (GlyphNames.ToUnicode(name) is { } text && Rune.DecodeFromUtf16(text, out Rune character, out int length) == System.Buffers.OperationStatus.Done && length == text.Length)
        {
            if (_unicode is not null && _unicode.TryGetGlyph((uint)character.Value, out glyph) && glyph != 0)
            {
                return glyph;
            }

            // The Mac OS Roman encoding is MacRomanEncoding with the additions of the table in the section.
            if (_macintosh is not null && MacRomanEncoding.TryGetByte(character.Value, out byte code) && _macintosh.TryGetGlyph(code, out glyph) && glyph != 0)
            {
                return glyph;
            }
        }

        return _program.Face.TryGetGlyphByName(name, out glyph) ? glyph : 0u;
    }

    private uint FindByCode(uint code)
    {
        if (_symbol is not null)
        {
            foreach (uint offset in s_symbolOffsets)
            {
                if (_symbol.TryGetGlyph(offset + code, out ushort glyph) && glyph != 0)
                {
                    return glyph;
                }
            }
        }

        // For a code with a name, the same code in the other two subtables would be a different character.
        if (_names?[(int)code] is not null)
        {
            return 0;
        }

        return _macintosh is not null && _macintosh.TryGetGlyph(code, out ushort found) && found != 0 ? found
            : _unicode is null ? 0u
            : _unicode.TryGetGlyph(code, out found) && found != 0 ? found
            : _unicode.TryGetGlyph(0xF000 + code, out found) ? found : 0u;
    }

    private CmapSubtable? Find(int platform, int encoding)
    {
        foreach (CmapEncodingRecord record in _program.CmapRecords)
        {
            if (record.PlatformId == platform && record.EncodingId == encoding)
            {
                return _program.ReadCmapSubtable(record);
            }
        }

        return null;
    }

    // Platform 0 is Unicode in every encoding but 5, the variation sequences.
    private CmapSubtable? FindUnicodePlatform()
    {
        foreach (CmapEncodingRecord record in _program.CmapRecords)
        {
            if (record.PlatformId == 0 && record.EncodingId != 5 && _program.ReadCmapSubtable(record) is { } subtable)
            {
                return subtable;
            }
        }

        return null;
    }
}
