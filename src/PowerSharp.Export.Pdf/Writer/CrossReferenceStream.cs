// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// Writes the cross-reference stream that replaces the classic table and the <c>trailer</c> keyword when the file uses object streams
/// (ISO 32000-2 section 7.5.8, spec 27 FR-PDF-026): a stream object <c>/Type /XRef</c> that holds one entry per object, with the trailer
/// keys in its own dictionary, Flate compression and the PNG Up predictor (<c>/Predictor 12</c>), followed by <c>startxref</c> and
/// <c>%%EOF</c>.
/// </summary>
/// <remarks>
/// <para>
/// Each entry has three fields of the widths given by <c>/W</c>. Type 0 is the free entry of object 0 (next free object 0, generation
/// 65535, as in the classic table of FR-PDF-024); type 1 is an object that is written at a byte offset (field 2) with generation 0 (field 3);
/// type 2 is an object inside an object stream (field 2 is the number of the stream, field 3 the index in it). The widths are the fewest
/// bytes that hold the largest value of each column, with at least one byte for each of them. A single <c>/Index [0 Size]</c> covers every
/// object, including the cross-reference stream itself, which gets the next object number and a type 1 entry at its own offset.
/// </para>
/// <para>
/// The stream is never encrypted (FR-PDF-371), and it is Flate compressed whatever the option for content streams says (FR-PDF-393).
/// The file identifier is computed by the caller from the bytes before this stream, which is where the cross-reference section starts
/// (FR-PDF-029).
/// </para>
/// </remarks>
internal static class CrossReferenceStream
{
    /// <summary>The generation of entry 0, the head of the free list (the same value as in the classic table).</summary>
    public const int FreeEntryGeneration = 65535;

    // The widest row: one byte of type and two fields of eight bytes.
    private const int MaxRowLength = 1 + 8 + 8;

    private static readonly Action<PdfValueWriter, StreamState> s_writeEntries = static (values, state) =>
    {
        values.WriteName("Type"u8);
        values.WriteName("XRef"u8);
        PdfFileStructure.WriteTrailerEntries(values, state.Size, state.FileIdentifier, state.InfoObjectNumber, state.EncryptObjectNumber);
        values.WriteName("W"u8);
        values.BeginArray();
        values.WriteInteger(1);
        values.WriteInteger(state.Width2);
        values.WriteInteger(state.Width3);
        values.EndArray();
        values.WriteName("Index"u8);
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(state.Size);
        values.EndArray();
        values.WriteName("DecodeParms"u8);
        values.BeginDictionary();
        values.WriteName("Columns"u8);
        values.WriteInteger(1 + state.Width2 + state.Width3);
        values.WriteName("Predictor"u8);
        values.WriteInteger(12);
        values.EndDictionary();
    };

    private static readonly Action<PdfValueWriter, UpdateState> s_writeUpdateEntries = static (values, state) =>
    {
        values.WriteName("Type"u8);
        values.WriteName("XRef"u8);
        PdfFileStructure.WriteTrailerEntries(values, state.Size, state.FileIdentifier, state.InfoObjectNumber, state.EncryptObjectNumber, state.RevisionIdentifier);
        values.WriteName("Prev"u8);
        values.WriteInteger(state.Previous);
        values.WriteName("W"u8);
        values.BeginArray();
        values.WriteInteger(1);
        values.WriteInteger(state.Width);
        values.WriteInteger(1);
        values.EndArray();
        values.WriteName("Index"u8);
        values.BeginArray();
        foreach ((int first, int count) in state.Sections)
        {
            values.WriteInteger(first);
            values.WriteInteger(count);
        }

        values.EndArray();
    };

    /// <summary>
    /// Writes the cross-reference stream, <c>startxref</c>, the offset of the stream and <c>%%EOF</c> followed by one line feed, which ends
    /// the file. Every object must be written, either at the top level or inside an object stream that is already written.
    /// </summary>
    /// <param name="objects">The object layer; the catalog and every other allocated object must be written and none may be open.</param>
    /// <param name="streams">The stream writer over the same object layer.</param>
    /// <param name="packer">The packer that holds the places of the packed objects, with its pending group flushed (<see cref="ObjectStreamPacker.Flush"/>).</param>
    /// <param name="fileIdentifier">The 16 bytes of the identifier; both entries of <c>/ID</c> are this value in hexadecimal (FR-PDF-029).</param>
    /// <param name="infoObjectNumber">The number of the information dictionary, or 0 when there is none.</param>
    /// <param name="encryptObjectNumber">The number of the encryption dictionary, or 0 when the file is not encrypted; it must be a top-level object.</param>
    /// <returns>The byte offset of the cross-reference stream, which is the value written after <c>startxref</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/>, <paramref name="streams"/> or <paramref name="packer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="fileIdentifier"/> is not 16 bytes long.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An object number is negative or not allocated.</exception>
    /// <exception cref="InvalidOperationException">
    /// The packer is not enabled or has pending objects, an object is open, allocated but not written, or both packed and written at the top
    /// level, the catalog or a referred object is not written, or the encryption dictionary is packed.
    /// </exception>
    public static long Write(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        ObjectStreamPacker packer,
        ReadOnlySpan<byte> fileIdentifier,
        int infoObjectNumber = 0,
        int encryptObjectNumber = 0)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(packer);
        if (fileIdentifier.Length != PdfFileStructure.FileIdentifierLength)
        {
            throw new ArgumentException("The file identifier must be 16 bytes.", nameof(fileIdentifier));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(infoObjectNumber);
        ArgumentOutOfRangeException.ThrowIfNegative(encryptObjectNumber);
        if (!packer.Enabled)
        {
            throw new InvalidOperationException("A cross-reference stream belongs to files with object streams; this file uses the classic table.");
        }

        if (objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException("Object " + objects.OpenObjectNumber.ToString(CultureInfo.InvariantCulture) + " is still open.");
        }

        if (packer.PendingCount != 0)
        {
            throw new InvalidOperationException("The packer has objects that are not in an object stream yet; flush it first.");
        }

        RequireWritten(objects, packer, PdfObjectWriter.CatalogObjectNumber, "catalog");
        if (infoObjectNumber != 0)
        {
            RequireWritten(objects, packer, infoObjectNumber, "information dictionary");
        }

        if (encryptObjectNumber != 0)
        {
            RequireWritten(objects, packer, encryptObjectNumber, "encryption dictionary");
            if (packer.IsPacked(encryptObjectNumber))
            {
                throw new InvalidOperationException("The encryption dictionary must stay a top-level object.");
            }
        }

        CheckEveryObject(objects, packer);

        int number = objects.AllocateObjectNumber();
        int size = objects.ObjectCount;
        long ownOffset = objects.Output.Position;

        ComputeWidths(objects, packer, number, ownOffset, out int width2, out int width3);
        StreamState state = new(size, width2, width3, fileIdentifier.ToArray(), infoObjectNumber, encryptObjectNumber);

        using PooledBufferWriter rows = new(InitialCapacity(size, 1 + width2 + width3));
        WriteRows(objects, packer, number, ownOffset, state, rows);

        _ = streams.Write(number, rows.WrittenSpan, PdfStreamFilter.Flate, state, s_writeEntries, encrypt: false);

        CountingOutput output = objects.Output;
        PdfValueWriter values = objects.Values;
        output.Write("startxref\n"u8);
        values.WriteInteger(ownOffset);
        values.WriteLineFeed();
        output.Write("%%EOF\n"u8);
        return ownOffset;
    }

    /// <summary>Writes the cross-reference stream of an incremental update, without <c>startxref</c>.</summary>
    /// <param name="objects">The object writer of the update; no object may be open.</param>
    /// <param name="streams">The stream writer over it.</param>
    /// <param name="number">The object number of the stream, which is in <paramref name="sections"/>.</param>
    /// <param name="sections">The runs of object numbers, in order; all of them but the stream are written.</param>
    /// <param name="fileIdentifier">The 16 bytes of the identifier of the file.</param>
    /// <param name="revisionIdentifier">The 16 bytes of the identifier of the revision.</param>
    /// <param name="infoObjectNumber">The number of the information dictionary, or 0.</param>
    /// <param name="encryptObjectNumber">The number of the encryption dictionary, or 0.</param>
    /// <param name="previous">The offset of the cross-reference section before this one.</param>
    public static void WriteUpdate(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        int number,
        IReadOnlyList<(int First, int Count)> sections,
        ReadOnlySpan<byte> fileIdentifier,
        ReadOnlySpan<byte> revisionIdentifier,
        int infoObjectNumber,
        int encryptObjectNumber,
        long previous)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(sections);
        long own = objects.Output.Position;
        int width = BytesFor(own);
        using PooledBufferWriter rows = new(256);
        foreach ((int first, int count) in sections)
        {
            for (int item = first; item < first + count; item++)
            {
                Span<byte> row = rows.GetSpan(width + 2);
                row[0] = 1;
                PutBigEndian(row.Slice(1, width), item == number ? own : objects.GetOffset(item));
                row[width + 1] = 0;
                rows.Advance(width + 2);
            }
        }

        var state = new UpdateState(objects.ObjectCount, width, sections, fileIdentifier.ToArray(), revisionIdentifier.ToArray(), infoObjectNumber, encryptObjectNumber, previous);
        _ = streams.Write(number, rows.WrittenSpan, PdfStreamFilter.Flate, state, s_writeUpdateEntries, encrypt: false);
    }

    /// <summary>The number of bytes that hold a value: 1 for 0 to 255, 2 up to 65,535, and so on; never 0.</summary>
    /// <param name="value">A non-negative value.</param>
    /// <returns>The width in bytes, 1 to 8.</returns>
    internal static int BytesFor(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        int bits = 64 - BitOperations.LeadingZeroCount((ulong)value);
        return Math.Max(1, (bits + 7) / 8);
    }

    private static int InitialCapacity(int size, int columns)
    {
        // The rows of the Up predictor are one byte longer than the entries; start at the full size, up to 1 MiB, then let the buffer grow.
        long wanted = (long)size * (columns + 1);
        return (int)Math.Min(wanted, 1L << 20);
    }

    private static void RequireWritten(PdfObjectWriter objects, ObjectStreamPacker packer, int objectNumber, string what)
    {
        if (!objects.IsWritten(objectNumber) && !packer.IsPacked(objectNumber))
        {
            throw new InvalidOperationException("The " + what + " (object " + objectNumber.ToString(CultureInfo.InvariantCulture) + ") must be written before the cross-reference stream.");
        }
    }

    // Every allocated object has exactly one place: an offset or an object stream. The packer's own bookkeeping cannot see an object that
    // was also opened at the top level afterwards, so the check is made here.
    private static void CheckEveryObject(PdfObjectWriter objects, ObjectStreamPacker packer)
    {
        for (int number = 1; number < objects.ObjectCount; number++)
        {
            bool written = objects.IsWritten(number);
            bool packed = packer.IsPacked(number);
            if (written && packed)
            {
                throw new InvalidOperationException("Object " + number.ToString(CultureInfo.InvariantCulture) + " is both written at the top level and packed into an object stream.");
            }

            if (!written && !packed)
            {
                throw new InvalidOperationException("Object " + number.ToString(CultureInfo.InvariantCulture) + " is allocated but was never written; the cross-reference has no free entries besides object 0.");
            }
        }
    }

    private static void GetEntry(PdfObjectWriter objects, ObjectStreamPacker packer, int number, int ownNumber, long ownOffset, out int type, out long field2, out long field3)
    {
        if (number == 0)
        {
            type = 0;
            field2 = 0;
            field3 = FreeEntryGeneration;
        }
        else if (number == ownNumber)
        {
            type = 1;
            field2 = ownOffset;
            field3 = 0;
        }
        else if (packer.TryGetLocation(number, out int streamNumber, out int index))
        {
            type = 2;
            field2 = streamNumber;
            field3 = index;
        }
        else
        {
            type = 1;
            field2 = objects.GetOffset(number);
            field3 = 0;
        }
    }

    private static void ComputeWidths(PdfObjectWriter objects, ObjectStreamPacker packer, int ownNumber, long ownOffset, out int width2, out int width3)
    {
        long max2 = 0;
        long max3 = 0;
        for (int number = 0; number < objects.ObjectCount; number++)
        {
            GetEntry(objects, packer, number, ownNumber, ownOffset, out _, out long field2, out long field3);
            max2 = Math.Max(max2, field2);
            max3 = Math.Max(max3, field3);
        }

        width2 = BytesFor(max2);
        width3 = BytesFor(max3);
    }

    // Each row is the entry (type, field 2, field 3, big-endian) with the Up predictor of the PNG specification applied: a tag byte 2 and
    // the entry minus the entry above it, byte by byte, modulo 256; the first row is taken against zeros.
    private static void WriteRows(PdfObjectWriter objects, ObjectStreamPacker packer, int ownNumber, long ownOffset, StreamState state, PooledBufferWriter destination)
    {
        int columns = 1 + state.Width2 + state.Width3;
        Span<byte> row = stackalloc byte[MaxRowLength];
        Span<byte> previous = stackalloc byte[MaxRowLength];
        row = row[..columns];
        previous = previous[..columns];
        previous.Clear();

        for (int number = 0; number < state.Size; number++)
        {
            GetEntry(objects, packer, number, ownNumber, ownOffset, out int type, out long field2, out long field3);
            row[0] = (byte)type;
            PutBigEndian(row.Slice(1, state.Width2), field2);
            PutBigEndian(row.Slice(1 + state.Width2, state.Width3), field3);

            Span<byte> encoded = destination.GetSpan(columns + 1);
            encoded[0] = 2;
            for (int index = 0; index < columns; index++)
            {
                encoded[index + 1] = (byte)(row[index] - previous[index]);
            }

            destination.Advance(columns + 1);
            row.CopyTo(previous);
        }
    }

    private static void PutBigEndian(Span<byte> destination, long value)
    {
        for (int index = destination.Length - 1; index >= 0; index--)
        {
            destination[index] = (byte)(value & 0xFF);
            value >>= 8;
        }
    }

    private sealed record UpdateState(
        int Size,
        int Width,
        IReadOnlyList<(int First, int Count)> Sections,
        byte[] FileIdentifier,
        byte[] RevisionIdentifier,
        int InfoObjectNumber,
        int EncryptObjectNumber,
        long Previous);

    private sealed record StreamState(int Size, int Width2, int Width3, byte[] FileIdentifier, int InfoObjectNumber, int EncryptObjectNumber);
}
