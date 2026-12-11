// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The encoding of a name-keyed CFF font (Adobe Technical Note #5176, section 12 "Encodings"): the glyph of each one-byte code, used
/// when a PDF importer maps character codes without a <c>cmap</c> (chapter 12 FR-LYT-013, FR-LYT-032). CID-keyed fonts have none.
/// </summary>
/// <remarks>
/// The predefined Standard (0) and Expert (1) encodings map codes to SIDs, which the charset maps to glyphs. Formats 0 and 1 map codes
/// to glyphs 1, 2 and so on in order, and the supplements that follow when bit 7 of the format is set map further codes to SIDs. The
/// result is a table of 256 glyph IDs, 0 for an unmapped code. The object is immutable and thread-safe.
/// </remarks>
internal sealed class CffEncoding
{
    private readonly ushort[] _glyphs;

    private CffEncoding(ushort[] glyphs, int format, bool isPredefined)
    {
        _glyphs = glyphs;
        Format = format;
        IsPredefined = isPredefined;
    }

    /// <summary>Gets the format (0 or 1, without the supplement bit), or the encoding ID 0 or 1 when <see cref="IsPredefined"/>.</summary>
    public int Format { get; }

    /// <summary>Gets a value indicating whether this is the Standard or the Expert encoding.</summary>
    public bool IsPredefined { get; }

    /// <summary>Makes a predefined encoding.</summary>
    /// <param name="encodingId">0 (Standard) or 1 (Expert).</param>
    /// <param name="charset">The charset of the font.</param>
    /// <returns>The encoding.</returns>
    public static CffEncoding Predefined(int encodingId, CffCharset charset)
    {
        ArgumentNullException.ThrowIfNull(charset);
        ReadOnlySpan<ushort> sids = encodingId == 1 ? CffStandardStrings.ExpertEncoding : CffStandardStrings.StandardEncoding;
        ushort[] glyphs = new ushort[256];
        for (int code = 0; code < 256; code++)
        {
            if (sids[code] != 0 && charset.TryGetGlyph(sids[code], out int glyphId))
            {
                glyphs[code] = (ushort)glyphId;
            }
        }

        return new CffEncoding(glyphs, encodingId, isPredefined: true);
    }

    /// <summary>Reads an encoding of format 0 or 1, with its supplements.</summary>
    /// <param name="data">The CFF data.</param>
    /// <param name="offset">The offset of the encoding in the CFF data.</param>
    /// <param name="glyphCount">The glyph count of the font.</param>
    /// <param name="charset">The charset of the font, for the supplements.</param>
    /// <param name="encoding">The encoding, or <see langword="null"/> when it is broken.</param>
    /// <param name="fault">What is wrong, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the encoding is sound.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, long offset, int glyphCount, CffCharset charset, out CffEncoding? encoding, out string? fault)
    {
        ArgumentNullException.ThrowIfNull(charset);
        encoding = null;
        if (offset < 0 || offset >= data.Length)
        {
            fault = "The encoding lies outside the CFF data.";
            return false;
        }

        var reader = new FontDataReader(data);
        reader.Seek(offset);
        int formatByte = reader.ReadByte();
        int format = formatByte & 0x7F;
        ushort[] glyphs = new ushort[256];
        int glyphId = 1;
        switch (format)
        {
            case 0:
                int codeCount = reader.ReadByte();
                ReadOnlySpan<byte> codes = reader.ReadBytes(codeCount);
                foreach (byte code in codes)
                {
                    if (glyphId < glyphCount)
                    {
                        glyphs[code] = (ushort)glyphId;
                    }

                    glyphId++;
                }

                break;
            case 1:
                int rangeCount = reader.ReadByte();
                for (int r = 0; r < rangeCount && !reader.IsFaulted; r++)
                {
                    int first = reader.ReadByte();
                    int left = reader.ReadByte();
                    for (int code = first; code <= first + left && code < 256; code++)
                    {
                        if (glyphId < glyphCount)
                        {
                            glyphs[code] = (ushort)glyphId;
                        }

                        glyphId++;
                    }
                }

                break;
            default:
                fault = "The encoding has an unknown format.";
                return false;
        }

        if ((formatByte & 0x80) != 0)
        {
            int supplementCount = reader.ReadByte();
            for (int s = 0; s < supplementCount && !reader.IsFaulted; s++)
            {
                int code = reader.ReadByte();
                int sid = reader.ReadUInt16();
                if (!reader.IsFaulted && charset.TryGetGlyph(sid, out int supplementGlyph))
                {
                    glyphs[code] = (ushort)supplementGlyph;
                }
            }
        }

        if (reader.IsFaulted)
        {
            fault = "The encoding extends past the end of the CFF data.";
            return false;
        }

        encoding = new CffEncoding(glyphs, format, isPredefined: false);
        fault = null;
        return true;
    }

    /// <summary>Gets the glyph of a code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The glyph ID; 0 when the code is not encoded.</returns>
    public int GetGlyph(byte code)
    {
        return _glyphs[code];
    }
}
