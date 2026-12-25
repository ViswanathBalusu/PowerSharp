// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// The hook through which the security handler (spec 27 section 6.14, story S27.18) encrypts what the object layer writes. While
/// <see cref="PdfObjectWriter.EncryptionHook"/> is <see langword="null"/>, which is the case until that story lands, nothing is encrypted.
/// </summary>
internal interface IPdfEncryptionHook
{
    /// <summary>
    /// Encrypts the (already filtered) data of a stream. The result is what is written between <c>stream</c> and <c>endstream</c> and its
    /// size is the stream's <c>/Length</c> (FR-PDF-023).
    /// </summary>
    /// <param name="objectNumber">The number of the stream object; the generation is 0.</param>
    /// <param name="plain">The bytes to encrypt.</param>
    /// <param name="destination">Receives the encrypted bytes, including any initialization vector and padding.</param>
    void EncryptStreamData(int objectNumber, ReadOnlySpan<byte> plain, IBufferWriter<byte> destination);

    /// <summary>
    /// Encrypts the bytes of one string of an object that is not an object stream's content. Strings and streams of one object share the
    /// per-object key (the crypt filters <c>/StrF</c> and <c>/StmF</c> are the same, spec 27 FR-PDF-360), so the default is the stream
    /// encryption. <see cref="PdfValueWriter"/> writes the result as a hexadecimal string (FR-PDF-033).
    /// </summary>
    /// <param name="objectNumber">The number of the object that holds the string; the generation is 0.</param>
    /// <param name="plain">The bytes of the string.</param>
    /// <param name="destination">Receives the encrypted bytes, including any initialization vector and padding.</param>
    void EncryptString(int objectNumber, ReadOnlySpan<byte> plain, IBufferWriter<byte> destination)
    {
        EncryptStreamData(objectNumber, plain, destination);
    }
}

/// <summary>
/// The object layer of the PDF writer (spec 27 section 3.5, FR-PDF-021 to FR-PDF-023): it hands out object numbers, frames indirect objects
/// as <c>n 0 obj</c> and <c>endobj</c> with LF as the only line ending, records the byte offset of every object it writes for the
/// cross-reference section, and knows nothing about display lists. Streams are written by <see cref="PdfStreamWriter"/> on top of it.
/// </summary>
/// <remarks>
/// <para>
/// Object numbers are allocated in the order in which the caller first refers to an object, with 1 (the catalog) and 2 (the root of the
/// page tree) reserved before anything else, so the first <see cref="AllocateObjectNumber"/> returns 3. An object may be written
/// later than it was numbered, and in any order, but each exactly once, and at the end <see cref="FirstUnwrittenObject"/> must be 0 so that the
/// numbering is dense (FR-PDF-022).
/// </para>
/// <para>
/// All output goes through one <see cref="CountingOutput"/>, so offsets come from its byte counter and the output stream is only ever
/// written forward (FR-PDF-038). An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PdfObjectWriter
{
    /// <summary>The object number of the document catalog.</summary>
    public const int CatalogObjectNumber = 1;

    /// <summary>The object number of the root of the page tree.</summary>
    public const int PageTreeRootObjectNumber = 2;

    /// <summary>The largest object number that <see cref="AllocateObjectNumber"/> hands out; the cross-reference size is one more.</summary>
    public const int MaxObjectNumber = int.MaxValue - 1;

    /// <summary>The offset that <see cref="GetOffset"/> reports for a number that is allocated but not written yet.</summary>
    public const long NotWritten = -1;

    // Index = object number; entry 0 is the head of the free list and never has an offset.
    private readonly List<long> _offsets = [0, NotWritten, NotWritten];
    private int _openObject;

    /// <summary>Creates an object writer.</summary>
    /// <param name="output">The destination of every byte; the writer neither flushes nor disposes it.</param>
    /// <param name="existingObjects">For an incremental update: the number of object numbers that the file has, 0 included.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    public PdfObjectWriter(CountingOutput output, int existingObjects = 0)
    {
        ArgumentNullException.ThrowIfNull(output);
        Output = output;
        while (_offsets.Count < existingObjects)
        {
            _offsets.Add(NotWritten);
        }

        Values = new PdfValueWriter(output);
    }

    /// <summary>Gets the forward-only output that counts bytes.</summary>
    public CountingOutput Output { get; }

    /// <summary>Gets the value serializer over <see cref="Output"/>; between <see cref="BeginObject"/> and <see cref="EndObject"/> it writes the body of the open object.</summary>
    public PdfValueWriter Values { get; }

    /// <summary>Gets or sets the encryption hook; <see langword="null"/> means no encryption.</summary>
    public IPdfEncryptionHook? EncryptionHook { get; set; }

    /// <summary>Gets the number of entries the cross-reference section has, which is the trailer's <c>/Size</c>: the highest object number allocated plus one.</summary>
    public int ObjectCount => _offsets.Count;

    /// <summary>Gets the number of the object that is open, or 0 when none is.</summary>
    public int OpenObjectNumber => _openObject;

    /// <summary>Allocates the next object number, at the first reference to an object that is not written yet.</summary>
    /// <returns>The number; the first one returned is 3, then 4, 5 and so on without gaps.</returns>
    /// <exception cref="InvalidOperationException">All numbers up to <see cref="MaxObjectNumber"/> are in use.</exception>
    public int AllocateObjectNumber()
    {
        if (_offsets.Count > MaxObjectNumber)
        {
            throw new InvalidOperationException("A PDF file cannot have more objects than the object numbers allow.");
        }

        int number = _offsets.Count;
        _offsets.Add(NotWritten);
        return number;
    }

    /// <summary>Tells whether an object has been written (it is open or finished).</summary>
    /// <param name="objectNumber">An allocated object number.</param>
    /// <returns><see langword="true"/> when the object has an offset.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is not an allocated number.</exception>
    public bool IsWritten(int objectNumber)
    {
        return GetOffset(objectNumber) != NotWritten;
    }

    /// <summary>Gets the byte offset at which the object starts, that is, of the first digit of <c>n 0 obj</c>.</summary>
    /// <param name="objectNumber">An allocated object number from 1.</param>
    /// <returns>The offset, or <see cref="NotWritten"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is not an allocated number.</exception>
    public long GetOffset(int objectNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(objectNumber, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(objectNumber, _offsets.Count);
        return _offsets[objectNumber];
    }

    /// <summary>Finds the lowest allocated object that was never written, which would leave a hole in the cross-reference section.</summary>
    /// <returns>The object number, or 0 when every allocated object is written.</returns>
    public int FirstUnwrittenObject()
    {
        for (int number = 1; number < _offsets.Count; number++)
        {
            if (_offsets[number] == NotWritten)
            {
                return number;
            }
        }

        return 0;
    }

    /// <summary>Starts an indirect object: writes <c>n 0 obj</c> and a line feed, records the offset, and leaves <see cref="Values"/> ready for the body.</summary>
    /// <param name="objectNumber">An allocated number that is not written yet.</param>
    /// <param name="encryptStrings">
    /// Whether the strings of the body are encrypted when an <see cref="EncryptionHook"/> is set; <see langword="false"/> for the objects whose
    /// strings are never encrypted: the encryption dictionary and the cross-reference stream, which holds the <c>/ID</c> (FR-PDF-371).
    /// </param>
    /// <returns><see cref="Values"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is not an allocated number.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, or this object is written already.</exception>
    public PdfValueWriter BeginObject(int objectNumber, bool encryptStrings = true)
    {
        if (_openObject != 0)
        {
            throw new InvalidOperationException("Object " + _openObject.ToString(CultureInfo.InvariantCulture) + " is still open.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(objectNumber, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(objectNumber, _offsets.Count);
        if (_offsets[objectNumber] != NotWritten)
        {
            throw new InvalidOperationException("Object " + objectNumber.ToString(CultureInfo.InvariantCulture) + " is written already.");
        }

        _offsets[objectNumber] = Output.Position;
        _openObject = objectNumber;

        Span<byte> span = Output.GetSpan(16);
        _ = objectNumber.TryFormat(span, out int digits, default, CultureInfo.InvariantCulture);
        " 0 obj"u8.CopyTo(span[digits..]);
        Output.Advance(digits + 6);
        Values.WriteLineFeed();

        // FR-PDF-370: the strings of the body are encrypted with the key of this object (the stream data is handled by the stream writer).
        Values.SetStringEncryption(encryptStrings ? EncryptionHook : null, objectNumber);
        return Values;
    }

    /// <summary>Ends the open object: a line feed, <c>endobj</c> and a line feed.</summary>
    /// <exception cref="InvalidOperationException">No object is open, or an array or dictionary of the body is still open.</exception>
    public void EndObject()
    {
        if (_openObject == 0)
        {
            throw new InvalidOperationException("No object is open.");
        }

        Values.WriteLineFeed();
        Values.SetStringEncryption(null, 0);
        Output.Write("endobj\n"u8);
        _openObject = 0;
    }

    /// <summary>Writes a whole object whose body the caller produces with the given delegate; a static delegate and a state value avoid allocations.</summary>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <param name="objectNumber">An allocated number that is not written yet.</param>
    /// <param name="state">Passed to <paramref name="writeBody"/>.</param>
    /// <param name="writeBody">Writes the body, normally one dictionary or array.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writeBody"/> is <see langword="null"/>.</exception>
    public void WriteObject<TState>(int objectNumber, TState state, Action<PdfValueWriter, TState> writeBody)
    {
        ArgumentNullException.ThrowIfNull(writeBody);
        PdfValueWriter values = BeginObject(objectNumber);
        writeBody(values, state);
        EndObject();
    }
}
