// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// The fixed parts of a PDF file around the objects (ISO 32000-2 section 7.5, spec 27 FR-PDF-020, FR-PDF-021, FR-PDF-025): the header
/// with the binary comment, and the tail made of the classic cross-reference table, the trailer, <c>startxref</c> and <c>%%EOF</c>.
/// </summary>
/// <remarks>
/// Every byte goes through the <see cref="CountingOutput"/> of the object writer, so nothing is read from or sought in the output stream
/// (FR-PDF-038). The tail is written once, as the last thing in the file, and no incremental update follows it (FR-PDF-039).
/// </remarks>
internal static class PdfFileStructure
{
    /// <summary>The length of the file identifier that <see cref="WriteTrailer"/> takes, in bytes (FR-PDF-029).</summary>
    public const int FileIdentifierLength = 16;

    /// <summary>
    /// Writes <c>%PDF-M.m</c> and a line feed, then the comment line of a percent sign and the bytes 0xE2 0xE3 0xCF 0xD3 and a line feed,
    /// which marks the file as binary for transfer tools. The header must be the first thing in the file.
    /// </summary>
    /// <param name="output">The output; nothing may have been written to it.</param>
    /// <param name="major">The major version: 1 or 2.</param>
    /// <param name="minor">The minor version: 4 to 7 for PDF 1.x, 0 for PDF 2.0.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The version is none of 1.4, 1.5, 1.6, 1.7 and 2.0.</exception>
    /// <exception cref="InvalidOperationException">Bytes were written before the header.</exception>
    public static void WriteHeader(CountingOutput output, int major, int minor)
    {
        ArgumentNullException.ThrowIfNull(output);
        bool valid = (major == 1 && minor is >= 4 and <= 7) || (major == 2 && minor == 0);
        if (!valid)
        {
            throw new ArgumentOutOfRangeException(nameof(minor), major.ToString(CultureInfo.InvariantCulture) + "." + minor.ToString(CultureInfo.InvariantCulture), "The PDF version must be 1.4 to 1.7 or 2.0.");
        }

        if (output.Position != 0)
        {
            throw new InvalidOperationException("The header must be the first thing in the file.");
        }

        Span<byte> header = stackalloc byte[16];
        "%PDF-"u8.CopyTo(header);
        header[5] = (byte)('0' + major);
        header[6] = (byte)'.';
        header[7] = (byte)('0' + minor);
        header[8] = (byte)'\n';
        header[9] = (byte)'%';
        header[10] = 0xE2;
        header[11] = 0xE3;
        header[12] = 0xCF;
        header[13] = 0xD3;
        header[14] = (byte)'\n';
        output.Write(header[..15]);
    }

    /// <summary>
    /// Writes the cross-reference table, the trailer, <c>startxref</c>, the offset of the table and <c>%%EOF</c> followed by exactly one line
    /// feed, which ends the file. The trailer holds <c>/Size</c>, <c>/Root</c> (object 1), <c>/ID</c> and, when given, <c>/Info</c> and
    /// <c>/Encrypt</c>.
    /// </summary>
    /// <param name="objects">The object writer; the catalog and every other allocated object must be written and none may be open.</param>
    /// <param name="fileIdentifier">The 16 bytes of the identifier; both entries of <c>/ID</c> are this value in hexadecimal (FR-PDF-029).</param>
    /// <param name="infoObjectNumber">The number of the information dictionary, or 0 when there is none.</param>
    /// <param name="encryptObjectNumber">The number of the encryption dictionary, or 0 when the file is not encrypted.</param>
    /// <returns>The byte offset of the cross-reference table, which is the value written after <c>startxref</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="fileIdentifier"/> is not 16 bytes long.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An object number is negative or not allocated.</exception>
    /// <exception cref="InvalidOperationException">An object is open, the catalog or a referred object is not written, or an object is allocated but not written.</exception>
    public static long WriteTrailer(PdfObjectWriter objects, ReadOnlySpan<byte> fileIdentifier, int infoObjectNumber = 0, int encryptObjectNumber = 0)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (fileIdentifier.Length != FileIdentifierLength)
        {
            throw new ArgumentException("The file identifier must be 16 bytes.", nameof(fileIdentifier));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(infoObjectNumber);
        ArgumentOutOfRangeException.ThrowIfNegative(encryptObjectNumber);
        RequireWritten(objects, PdfObjectWriter.CatalogObjectNumber, "catalog");
        if (infoObjectNumber != 0)
        {
            RequireWritten(objects, infoObjectNumber, "information dictionary");
        }

        if (encryptObjectNumber != 0)
        {
            RequireWritten(objects, encryptObjectNumber, "encryption dictionary");
        }

        // The table checks that no object is open and that none is missing before it writes a byte.
        long tableOffset = CrossReferenceTable.Write(objects);

        PdfValueWriter values = objects.Values;
        objects.Output.Write("trailer\n"u8);
        values.BeginDictionary();
        WriteTrailerEntries(values, objects.ObjectCount, fileIdentifier, infoObjectNumber, encryptObjectNumber);
        values.EndDictionary();
        values.WriteLineFeed();

        objects.Output.Write("startxref\n"u8);
        values.WriteInteger(tableOffset);
        values.WriteLineFeed();
        objects.Output.Write("%%EOF\n"u8);
        return tableOffset;
    }

    /// <summary>
    /// Writes the entries of the trailer dictionary into the dictionary that is open: <c>/Size</c>, <c>/Root</c>, <c>/ID</c>, <c>/Info</c>
    /// and <c>/Encrypt</c>, the last two only when their number is not 0. A cross-reference stream puts the same entries in its own
    /// dictionary (FR-PDF-026).
    /// </summary>
    /// <param name="values">The value writer, with a dictionary open.</param>
    /// <param name="size">The number of cross-reference entries: the highest object number plus one.</param>
    /// <param name="fileIdentifier">The 16 bytes of the identifier.</param>
    /// <param name="infoObjectNumber">The number of the information dictionary, or 0.</param>
    /// <param name="encryptObjectNumber">The number of the encryption dictionary, or 0.</param>
    /// <param name="revisionIdentifier">The second string of <c>/ID</c> in an incremental update, or empty when it is the first one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="fileIdentifier"/> is not 16 bytes long.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is below 3.</exception>
    public static void WriteTrailerEntries(PdfValueWriter values, int size, ReadOnlySpan<byte> fileIdentifier, int infoObjectNumber, int encryptObjectNumber, ReadOnlySpan<byte> revisionIdentifier = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 3);
        if (fileIdentifier.Length != FileIdentifierLength)
        {
            throw new ArgumentException("The file identifier must be 16 bytes.", nameof(fileIdentifier));
        }

        values.WriteName("Size"u8);
        values.WriteInteger(size);
        values.WriteName("Root"u8);
        values.WriteReference(PdfObjectWriter.CatalogObjectNumber);
        values.WriteName("ID"u8);
        values.BeginArray();
        values.WriteHexString(fileIdentifier);
        values.WriteHexString(revisionIdentifier.IsEmpty ? fileIdentifier : revisionIdentifier);
        values.EndArray();
        if (infoObjectNumber != 0)
        {
            values.WriteName("Info"u8);
            values.WriteReference(infoObjectNumber);
        }

        if (encryptObjectNumber != 0)
        {
            values.WriteName("Encrypt"u8);
            values.WriteReference(encryptObjectNumber);
        }
    }

    private static void RequireWritten(PdfObjectWriter objects, int objectNumber, string what)
    {
        if (!objects.IsWritten(objectNumber))
        {
            throw new InvalidOperationException("The " + what + " (object " + objectNumber.ToString(CultureInfo.InvariantCulture) + ") must be written before the trailer.");
        }
    }
}
