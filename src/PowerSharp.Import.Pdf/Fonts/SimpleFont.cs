// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// A Type 1, multiple master or TrueType font of a PDF file (ISO 32000-2 section 9.6, T31.11.01 to T31.11.04): 256 codes of one byte. Each code is mapped when
/// it is first used.
/// </summary>
internal sealed class SimpleFont : PdfFont
{
    private readonly PdfGlyph?[] _glyphs = new PdfGlyph?[256];
    private readonly SimpleEncoding _encoding;
    private readonly FontMetrics _metrics;
    private readonly UnicodeMapper _mapper;
    private readonly EmbeddedProgram? _program;
    private readonly TrueTypeSimpleMapping? _trueType;
    private readonly StandardFont? _standard;
    private readonly string? _symbolFamily;

    /// <summary>Initializes a new instance of the <see cref="SimpleFont"/> class.</summary>
    /// <param name="descriptor">The font descriptor.</param>
    /// <param name="face">The face.</param>
    /// <param name="substitute">The substitute, when the program is not embedded.</param>
    /// <param name="program">The embedded program.</param>
    /// <param name="encoding">The glyph names of the codes.</param>
    /// <param name="hasNames">Whether the glyphs of a TrueType program are chosen by these names; <see langword="false"/> for a symbolic one.</param>
    /// <param name="metrics">The widths.</param>
    /// <param name="toUnicode">The ToUnicode CMap.</param>
    /// <param name="standard">The standard font that this is, if any.</param>
    /// <param name="guard">Receives PS3109.</param>
    public SimpleFont(
        FontDescriptor descriptor,
        IFontFaceRef face,
        SubstituteFont? substitute,
        EmbeddedProgram? program,
        SimpleEncoding encoding,
        bool hasNames,
        FontMetrics metrics,
        CMap? toUnicode,
        StandardFont? standard,
        LimitGuard guard)
        : base(descriptor, face, substitute, guard)
    {
        _encoding = encoding;
        _metrics = metrics;
        _program = program;
        _standard = standard;
        _mapper = new UnicodeMapper(toUnicode, null, program, standard is { IsZapfDingbats: true });
        _trueType = program is { HasNamedOutlines: false } ? new TrueTypeSimpleMapping(program, hasNames ? encoding : null) : null;

        // The characters of Symbol, Wingdings and their like come from their codes, unless the file names them.
        _symbolFamily = program is null && SymbolFontRemapping.IsRemapped(descriptor.Names.FullFamily) ? descriptor.Names.FullFamily : null;
    }

    /// <summary>Gets the glyph names of the codes.</summary>
    public SimpleEncoding Encoding => _encoding;

    /// <inheritdoc/>
    protected override PdfGlyph Map(in PdfCode code)
    {
        int value = (int)(code.Value & 0xFF);
        return _glyphs[value] ??= Create(value);
    }

    private static int GetSingleCharacter(string? text)
    {
        return text is not null && Rune.DecodeFromUtf16(text, out Rune character, out int length) == System.Buffers.OperationStatus.Done && length == text.Length
            ? character.Value
            : -1;
    }

    private PdfGlyph Create(int code)
    {
        string? name = _encoding[code];
        string? remapped = _symbolFamily is not null && !_encoding.IsDifference(code) && SymbolFontRemapping.TryMap(_symbolFamily, code, out int character)
            ? char.ConvertFromUtf32(character)
            : null;
        uint glyphId = _program is not null ? FindProgramGlyph(code, name) : 0;
        string? text = _mapper.MapSimple(code, remapped is null ? name : null, glyphId);
        if (_program is null)
        {
            text ??= remapped;
            glyphId = FindSubstituteGlyph(code, remapped ?? GlyphNames.ToUnicode(name, _standard is { IsZapfDingbats: true }) ?? text);
        }

        return new PdfGlyph(glyphId, _metrics.GetWidth(code, glyphId), text ?? UnknownText, text is not null);
    }

    private uint FindProgramGlyph(int code, string? name)
    {
        if (_trueType is not null)
        {
            return _trueType.GetGlyph(code);
        }

        FontFace face = _program!.Face;
        if (name is not null)
        {
            if (face.TryGetGlyphByName(name, out ushort glyph))
            {
                return glyph;
            }

            // An OpenType program has a cmap besides its names.
            return GetSingleCharacter(GlyphNames.ToUnicode(name)) is >= 0 and var character && face.TryGetGlyph(character, out glyph) ? glyph : 0u;
        }

        return 0;
    }

    private uint FindSubstituteGlyph(int code, string? text)
    {
        if (Substitute?.Face is not { } face)
        {
            return 0;
        }

        if (GetSingleCharacter(text) is >= 0 and var character && face.TryGetGlyph(character, out ushort glyph) && glyph != 0)
        {
            return glyph;
        }

        // The Symbol font of a machine has the codes of the PDF font in the private area.
        return face.IsSymbolFont && (Substitute.IsSameFamily || _standard is { IsSymbol: true }) && face.TryGetGlyph(0xF000 + code, out glyph) ? glyph : 0u;
    }
}
