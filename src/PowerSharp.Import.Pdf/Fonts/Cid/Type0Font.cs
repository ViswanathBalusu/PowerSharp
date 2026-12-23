// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Import.Pdf.Fonts.Cid;

/// <summary>
/// A composite font (ISO 32000-2 section 9.7, T31.12.02, FR-IMP-192, FR-IMP-195, FR-IMP-196): the encoding CMap splits strings into codes and maps them to CIDs, and
/// the CIDFont gives the glyph and the metrics of a CID.
/// </summary>
internal sealed class Type0Font : PdfFont
{
    // More different codes than any real document has in one font; the cache starts again after them.
    private const int MaxCachedGlyphs = 65536;

    private readonly Dictionary<ulong, PdfGlyph> _glyphs = [];
    private readonly CMap _encoding;
    private readonly CidFontMetrics _metrics;
    private readonly UnicodeMapper _mapper;
    private readonly EmbeddedProgram? _program;
    private readonly ReadOnlyMemory<byte> _cidToGid;

    /// <summary>Initializes a new instance of the <see cref="Type0Font"/> class.</summary>
    /// <param name="descriptor">The descriptor of the CIDFont.</param>
    /// <param name="face">The face.</param>
    /// <param name="substitute">The substitute, when the program is not embedded.</param>
    /// <param name="program">The embedded program.</param>
    /// <param name="encoding">The encoding CMap.</param>
    /// <param name="metrics">The metrics of the CIDFont.</param>
    /// <param name="cidToGid">The decoded <c>/CIDToGIDMap</c> stream; empty for <c>Identity</c>.</param>
    /// <param name="toUnicode">The ToUnicode CMap.</param>
    /// <param name="collection">The CMap from the CIDs of the character collection to Unicode.</param>
    /// <param name="guard">Receives PS3109.</param>
    public Type0Font(
        FontDescriptor descriptor,
        IFontFaceRef face,
        SubstituteFont? substitute,
        EmbeddedProgram? program,
        CMap encoding,
        CidFontMetrics metrics,
        ReadOnlyMemory<byte> cidToGid,
        CMap? toUnicode,
        CMap? collection,
        LimitGuard guard)
        : base(descriptor, face, substitute, guard)
    {
        _encoding = encoding;
        _metrics = metrics;
        _program = program;
        _cidToGid = cidToGid;
        _mapper = new UnicodeMapper(toUnicode, collection, program);
    }

    /// <inheritdoc/>
    public override bool IsVertical => _encoding.IsVertical;

    /// <summary>Gets the encoding CMap.</summary>
    public CMap Encoding => _encoding;

    /// <inheritdoc/>
    public override PdfCode ReadCode(ReadOnlySpan<byte> bytes)
    {
        return _encoding.ReadCode(bytes);
    }

    /// <inheritdoc/>
    protected override PdfGlyph Map(in PdfCode code)
    {
        ulong key = CMap.Key(code.Value, code.Length) | (code.IsValid ? 0 : 1UL << 40);
        if (_glyphs.TryGetValue(key, out PdfGlyph glyph))
        {
            return glyph;
        }

        if (_glyphs.Count >= MaxCachedGlyphs)
        {
            _glyphs.Clear();
        }

        glyph = Create(code);
        _glyphs.Add(key, glyph);
        return glyph;
    }

    private PdfGlyph Create(in PdfCode code)
    {
        bool isMapped = _encoding.TryGetCid(code, out int cid);
        if (!isMapped)
        {
            cid = _encoding.GetNotdefCid(code);
        }

        uint glyphId = _program is null ? 0 : FindGlyph(cid);

        // The notdef CID stands for the missing glyph, not for a character of the text.
        string? text = _mapper.MapComposite(code, isMapped ? cid : 0, isMapped ? glyphId : 0);
        if (_program is null && text is not null && Substitute?.Face is { } face
            && Rune.DecodeFromUtf16(text, out Rune character, out int length) == System.Buffers.OperationStatus.Done && length == text.Length
            && face.TryGetGlyph(character.Value, out ushort glyph))
        {
            glyphId = glyph;
        }

        double width = _metrics.GetWidth(cid);
        if (!IsVertical)
        {
            return new PdfGlyph(glyphId, width, text ?? UnknownText, text is not null);
        }

        (double advance, double x, double y) = _metrics.GetVertical(cid);
        return new PdfGlyph(glyphId, width, text ?? UnknownText, text is not null, advance, x, y);
    }

    private uint FindGlyph(int cid)
    {
        if (!_cidToGid.IsEmpty)
        {
            ReadOnlySpan<byte> map = _cidToGid.Span;
            int glyph = (2 * cid) + 1 < map.Length ? (map[2 * cid] << 8) | map[(2 * cid) + 1] : 0;
            return glyph < _program!.Face.GlyphCount ? (uint)glyph : 0;
        }

        return _program!.Face.TryGetGlyphByCid(cid, out ushort found) ? found : 0u;
    }
}
