// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The charset of a CFF font (Adobe Technical Note #5176, section 13 "Charsets"): the SID of every glyph of a name-keyed font, or the
/// CID of every glyph of a CID-keyed font (chapter 12 FR-LYT-013, FR-LYT-032). Glyph 0 is always <c>.notdef</c> (SID and CID 0).
/// </summary>
/// <remarks>
/// <para>
/// The predefined charsets ISOAdobe (0), Expert (1) and Expert Subset (2) and the formats 0, 1 and 2 are read. The ranges of formats
/// 1 and 2 are expanded into one entry per glyph, which is bounded by the glyph count of the CharStrings INDEX (at most 65,535); ranges
/// that cover more glyphs than the font has are cut. The reverse maps (SID or CID to glyph) are built on first use; the first glyph
/// with an ID wins. The object is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class CffCharset
{
    private readonly ushort[] _ids;
    private Dictionary<int, int>? _reverse;

    private CffCharset(ushort[] ids, int format, bool isPredefined)
    {
        _ids = ids;
        Format = format;
        IsPredefined = isPredefined;
    }

    /// <summary>Gets the format: 0, 1 or 2 for a charset in the font; the charset ID 0, 1 or 2 when <see cref="IsPredefined"/>; -1 for the identity fallback.</summary>
    public int Format { get; }

    /// <summary>Gets a value indicating whether the charset is one of the predefined charsets.</summary>
    public bool IsPredefined { get; }

    /// <summary>Gets the number of glyphs.</summary>
    public int GlyphCount => _ids.Length;

    /// <summary>Makes the charset that maps every glyph to the ID equal to its glyph ID, used when the charset is broken or absent.</summary>
    /// <param name="glyphCount">The glyph count.</param>
    /// <returns>The charset.</returns>
    public static CffCharset Identity(int glyphCount)
    {
        ushort[] ids = new ushort[glyphCount];
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = (ushort)i;
        }

        return new CffCharset(ids, -1, isPredefined: false);
    }

    /// <summary>Makes a predefined charset.</summary>
    /// <param name="charsetId">0 (ISOAdobe), 1 (Expert) or 2 (Expert Subset).</param>
    /// <param name="glyphCount">The glyph count of the font.</param>
    /// <returns>The charset; glyphs beyond the predefined list get SID 0.</returns>
    public static CffCharset Predefined(int charsetId, int glyphCount)
    {
        ushort[] ids = new ushort[glyphCount];
        ReadOnlySpan<ushort> list = charsetId switch
        {
            1 => CffStandardStrings.ExpertCharset,
            2 => CffStandardStrings.ExpertSubsetCharset,
            _ => default,
        };
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = charsetId == 0 ? (i <= 228 ? (ushort)i : (ushort)0) : (i < list.Length ? list[i] : (ushort)0);
        }

        return new CffCharset(ids, charsetId, isPredefined: true);
    }

    /// <summary>Reads a charset of format 0, 1 or 2.</summary>
    /// <param name="data">The CFF data.</param>
    /// <param name="offset">The offset of the charset in the CFF data.</param>
    /// <param name="glyphCount">The glyph count of the CharStrings INDEX; at least 1.</param>
    /// <param name="charset">The charset, or <see langword="null"/> when it is broken.</param>
    /// <param name="fault">What is wrong, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the charset is sound.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, long offset, int glyphCount, out CffCharset? charset, out string? fault)
    {
        charset = null;
        if (offset < 0 || offset >= data.Length)
        {
            fault = "The charset lies outside the CFF data.";
            return false;
        }

        var reader = new FontDataReader(data);
        reader.Seek(offset);
        int format = reader.ReadByte();
        ushort[] ids = new ushort[glyphCount];
        switch (format)
        {
            case 0:
                if (!reader.CheckCount(glyphCount - 1, 2))
                {
                    fault = "The format 0 charset is shorter than the glyph count.";
                    return false;
                }

                for (int gid = 1; gid < glyphCount; gid++)
                {
                    ids[gid] = reader.ReadUInt16();
                }

                break;
            case 1:
            case 2:
                int next = 1;
                while (next < glyphCount)
                {
                    int first = reader.ReadUInt16();
                    int left = format == 1 ? reader.ReadByte() : reader.ReadUInt16();
                    if (reader.IsFaulted)
                    {
                        fault = "The ranges of the charset end before every glyph is covered.";
                        return false;
                    }

                    for (int i = 0; i <= left && next < glyphCount; i++)
                    {
                        ids[next++] = unchecked((ushort)(first + i));
                    }
                }

                break;
            default:
                fault = "The charset has an unknown format.";
                return false;
        }

        charset = new CffCharset(ids, format, isPredefined: false);
        fault = null;
        return true;
    }

    /// <summary>Gets the SID (name-keyed font) or CID (CID-keyed font) of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The ID, or -1 when the glyph ID is outside the font.</returns>
    public int GetId(int glyphId)
    {
        return (uint)glyphId < (uint)_ids.Length ? _ids[glyphId] : -1;
    }

    /// <summary>Finds the glyph of a SID or CID.</summary>
    /// <param name="id">The SID or CID.</param>
    /// <param name="glyphId">The first glyph with that ID.</param>
    /// <returns><see langword="true"/> when a glyph has the ID.</returns>
    public bool TryGetGlyph(int id, out int glyphId)
    {
        Dictionary<int, int> reverse = LazyInitializer.EnsureInitialized(ref _reverse, BuildReverse);
        return reverse.TryGetValue(id, out glyphId);
    }

    private Dictionary<int, int> BuildReverse()
    {
        var reverse = new Dictionary<int, int>(_ids.Length);
        for (int gid = 0; gid < _ids.Length; gid++)
        {
            reverse.TryAdd(_ids[gid], gid);
        }

        return reverse;
    }
}
