// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// Writes the <c>/CIDSet</c> of a CIDFont subset (spec 27 FR-PDF-209; ISO 32000-1 section 9.8.3, Table 124): a stream with one bit per CID,
/// the most significant bit of the first byte for CID 0, set for every CID that the embedded font program holds. PDF/A-1 (ISO 19005-1,
/// 6.3.5) asks that a present <c>CIDSet</c> identifies all the CIDs of the font program, so the stream lists exactly the glyphs of the
/// subset; the other profiles write none.
/// </summary>
/// <remarks>
/// With <c>CIDToGIDMap /Identity</c> and the CID-keyed programs of <see cref="CffEmbedder"/>, CIDs are glyph IDs, so the CIDs are the glyphs
/// that the subsetter kept: the glyphs that the pages show, glyph 0, and the parts of composite and accented glyphs. A glyph that only holds
/// a place in the retained numbering is not present, whatever its ID.
/// </remarks>
internal static class CidSetWriter
{
    private const int BitsPerByte = 8;
    private const int MostSignificantBit = 0x80;

    /// <summary>Tells whether a font carries a <c>CIDSet</c>: the profile is PDF/A-1 and the program is a subset (a full program has no subset to describe).</summary>
    /// <param name="pdfAPart">The PDF/A part of the profile, 1 to 4, or 0 for none.</param>
    /// <param name="isSubset">Whether the program holds only some of the glyphs of the face.</param>
    /// <returns><see langword="true"/> for a subset under PDF/A-1.</returns>
    public static bool IsRequired(int pdfAPart, bool isSubset)
    {
        return pdfAPart == 1 && isSubset;
    }

    /// <summary>Makes the bits of a <c>CIDSet</c>.</summary>
    /// <param name="cids">The CIDs that the font program holds, in any order; each may repeat.</param>
    /// <returns>
    /// The bytes: bit <c>0x80 &gt;&gt; (cid % 8)</c> of byte <c>cid / 8</c> is set for each CID, and the stream ends at the byte of the highest CID
    /// (CIDs beyond it are absent). Empty when there is no CID.
    /// </returns>
    public static byte[] Build(ReadOnlySpan<ushort> cids)
    {
        if (cids.IsEmpty)
        {
            return [];
        }

        int highest = 0;
        foreach (ushort cid in cids)
        {
            highest = Math.Max(highest, cid);
        }

        byte[] bits = new byte[(highest / BitsPerByte) + 1];
        foreach (ushort cid in cids)
        {
            bits[cid / BitsPerByte] |= (byte)(MostSignificantBit >> (cid % BitsPerByte));
        }

        return bits;
    }

    /// <summary>Writes the <c>CIDSet</c> stream object.</summary>
    /// <param name="objects">The object layer; no object is open.</param>
    /// <param name="objectNumber">An allocated number that is not written yet.</param>
    /// <param name="cids">The CIDs that the font program holds.</param>
    /// <param name="filter">What to do to the stream data; the filter of the font program.</param>
    /// <param name="level">The compression level of <see cref="PdfStreamFilter.Flate"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    public static void WriteStream(PdfObjectWriter objects, int objectNumber, ReadOnlySpan<ushort> cids, PdfStreamFilter filter, CompressionLevel level)
    {
        ArgumentNullException.ThrowIfNull(objects);
        using PdfStreamWriter streams = new(objects, level);
        _ = streams.Write(objectNumber, Build(cids), filter);
    }

    /// <summary>Writes the <c>/CIDSet</c> entry of a font descriptor.</summary>
    /// <param name="values">The writer of the open descriptor dictionary.</param>
    /// <param name="objectNumber">The object number of the stream.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    public static void WriteEntry(PdfValueWriter values, int objectNumber)
    {
        ArgumentNullException.ThrowIfNull(values);
        values.WriteName("CIDSet"u8);
        values.WriteReference(objectNumber);
    }
}
