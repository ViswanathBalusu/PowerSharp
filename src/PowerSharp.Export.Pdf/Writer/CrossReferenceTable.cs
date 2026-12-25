// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// Writes the classic cross-reference table (ISO 32000-2 section 7.5.4, spec 27 FR-PDF-024): the keyword <c>xref</c>, one subsection
/// <c>0 N</c> that covers every object, and N entries of exactly 20 bytes. Entry 0 is the head of the free list,
/// <c>0000000000 65535 f</c>; every other entry is an in-use entry, <c>oooooooooo 00000 n</c>, because the writer never frees objects
/// and never writes incremental updates (FR-PDF-039).
/// </summary>
/// <remarks>
/// An entry is ten digits of offset, a space, five digits of generation, a space, the type letter, a space and a line feed, which is the
/// two-byte end-of-line marker of the standard (space plus LF) and keeps every entry at 20 bytes. A table cannot hold an offset of ten
/// billion or more; such a file needs a cross-reference stream (T27.01.04).
/// </remarks>
internal static class CrossReferenceTable
{
    /// <summary>The length of one entry in bytes, including the two-byte end-of-line marker.</summary>
    public const int EntryLength = 20;

    /// <summary>The number of digits of an offset in an entry.</summary>
    public const int OffsetDigits = 10;

    /// <summary>The largest offset that an entry can hold: ten nines.</summary>
    public const long MaxOffset = 9_999_999_999;

    // Entries are formatted in batches so that the output is asked for a few kilobytes at a time, not once per entry.
    private const int BatchEntries = 256;

    /// <summary>Formats the free entry of object 0.</summary>
    /// <param name="destination">Receives <see cref="EntryLength"/> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="EntryLength"/>.</exception>
    public static void FormatFreeEntry(Span<byte> destination)
    {
        if (destination.Length < EntryLength)
        {
            throw new ArgumentException("An entry needs 20 bytes.", nameof(destination));
        }

        "0000000000 65535 f \n"u8.CopyTo(destination);
    }

    /// <summary>Formats an in-use entry for an object of generation 0.</summary>
    /// <param name="offset">The byte offset of the object from the first byte of the file, 0 to <see cref="MaxOffset"/>.</param>
    /// <param name="destination">Receives <see cref="EntryLength"/> bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative or has more than ten digits.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="EntryLength"/>.</exception>
    public static void FormatInUseEntry(long offset, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, MaxOffset);
        if (destination.Length < EntryLength)
        {
            throw new ArgumentException("An entry needs 20 bytes.", nameof(destination));
        }

        long rest = offset;
        for (int index = OffsetDigits - 1; index >= 0; index--)
        {
            destination[index] = (byte)('0' + (int)(rest % 10));
            rest /= 10;
        }

        " 00000 n \n"u8.CopyTo(destination[OffsetDigits..]);
    }

    /// <summary>
    /// Writes the table for every object the writer has allocated, and returns the offset at which it starts, which is the value of
    /// <c>startxref</c>.
    /// </summary>
    /// <param name="objects">The object writer; no object may be open and every allocated object must be written.</param>
    /// <returns>The byte offset of the keyword <c>xref</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">An object is open or allocated but not written (it would need a free entry, FR-PDF-039), or an offset does not fit an entry.</exception>
    public static long Write(PdfObjectWriter objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (objects.OpenObjectNumber != 0)
        {
            throw new InvalidOperationException("Object " + objects.OpenObjectNumber.ToString(CultureInfo.InvariantCulture) + " is still open.");
        }

        int unwritten = objects.FirstUnwrittenObject();
        if (unwritten != 0)
        {
            throw new InvalidOperationException("Object " + unwritten.ToString(CultureInfo.InvariantCulture) + " is allocated but was never written; the table has no free entries besides object 0.");
        }

        CountingOutput output = objects.Output;
        long start = output.Position;
        int count = objects.ObjectCount;

        Span<byte> heading = stackalloc byte[32];
        "xref\n0 "u8.CopyTo(heading);
        int length = 7;
        _ = count.TryFormat(heading[length..], out int digits, default, CultureInfo.InvariantCulture);
        length += digits;
        heading[length++] = (byte)'\n';
        output.Write(heading[..length]);

        int number = 0;
        while (number < count)
        {
            int batch = Math.Min(BatchEntries, count - number);
            Span<byte> span = output.GetSpan(batch * EntryLength);
            for (int index = 0; index < batch; index++, number++)
            {
                Span<byte> entry = span.Slice(index * EntryLength, EntryLength);
                if (number == 0)
                {
                    FormatFreeEntry(entry);
                    continue;
                }

                long offset = objects.GetOffset(number);
                if (offset > MaxOffset)
                {
                    throw new InvalidOperationException("The offset of object " + number.ToString(CultureInfo.InvariantCulture) + " has more than ten digits; use a cross-reference stream.");
                }

                FormatInUseEntry(offset, entry);
            }

            output.Advance(batch * EntryLength);
        }

        return start;
    }

    /// <summary>Writes the table of an incremental update: the entry 0 and the given objects.</summary>
    /// <param name="objects">The object writer of the update; no object may be open.</param>
    /// <param name="sections">The runs of object numbers, in order; all of them are written.</param>
    public static void WriteUpdate(PdfObjectWriter objects, IReadOnlyList<(int First, int Count)> sections)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(sections);
        CountingOutput output = objects.Output;
        Span<byte> entry = stackalloc byte[EntryLength];
        FormatFreeEntry(entry);
        output.Write("xref\n0 1\n"u8);
        output.Write(entry);
        foreach ((int first, int count) in sections)
        {
            output.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{first} {count}\n")));
            for (int number = first; number < first + count; number++)
            {
                FormatInUseEntry(objects.GetOffset(number), entry);
                output.Write(entry);
            }
        }
    }
}
