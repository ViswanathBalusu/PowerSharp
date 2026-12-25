// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>What <see cref="PdfStreamWriter"/> does to the data of a stream before it is written.</summary>
internal enum PdfStreamFilter
{
    /// <summary>The data is written as given. Use it for unfiltered content and for data that is already encoded, such as JPEG, with the <c>/Filter</c> entry supplied by the caller.</summary>
    None,

    /// <summary>The data is compressed with Flate (zlib, RFC 1950) and the writer adds <c>/Filter /FlateDecode</c>.</summary>
    Flate,
}

/// <summary>
/// Writes stream objects (ISO 32000-2 section 7.3.8) through a <see cref="PdfObjectWriter"/>: the dictionary, <c>stream</c>, the data and
/// <c>endstream</c>, with an exact direct <c>/Length</c> that is computed after filtering and encryption (spec 27 FR-PDF-023, FR-PDF-042).
/// </summary>
/// <remarks>
/// <para>
/// The data is filtered into a pooled scratch buffer first, because a direct <c>/Length</c> must be written before the data and the output
/// cannot be seeked back (FR-PDF-038). The layout is <c>n 0 obj LF &lt;&lt; entries /Filter /Length &gt;&gt; LF stream LF data LF endstream LF endobj LF</c>:
/// <c>stream</c> is followed by one LF and <c>endstream</c> is preceded by one LF that does not belong to the data (FR-PDF-021, FR-PDF-023).
/// </para>
/// <para>
/// The caller supplies the other dictionary entries through a callback, which must not write <c>/Length</c> and, when the filter is
/// <see cref="PdfStreamFilter.Flate"/>, must not write <c>/Filter</c> or <c>/DecodeParms</c>. Scratch buffers are cleared when they go back to
/// the pool. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PdfStreamWriter : IDisposable
{
    private const int InitialScratchCapacity = 4096;

    private readonly PdfObjectWriter _objects;
    private PooledBufferWriter? _filtered;
    private PooledBufferWriter? _encrypted;

    /// <summary>Creates a stream writer.</summary>
    /// <param name="objects">The object layer that frames the stream objects.</param>
    /// <param name="level">The compression level of <see cref="PdfStreamFilter.Flate"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a defined value.</exception>
    public PdfStreamWriter(PdfObjectWriter objects, CompressionLevel level = CompressionLevel.Optimal)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (!Enum.IsDefined(level))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The compression level is not defined.");
        }

        _objects = objects;
        Level = level;
    }

    /// <summary>Gets the compression level of <see cref="PdfStreamFilter.Flate"/>.</summary>
    public CompressionLevel Level { get; }

    /// <summary>Writes a stream object without further dictionary entries.</summary>
    /// <param name="objectNumber">An allocated number that is not written yet.</param>
    /// <param name="data">The data of the stream before the filter.</param>
    /// <param name="filter">What to do to the data.</param>
    /// <param name="encrypt">Whether the encryption hook applies; <see langword="false"/> for streams that are never encrypted, such as the cross-reference stream.</param>
    /// <returns>The value of <c>/Length</c>: the number of bytes between <c>stream</c> and <c>endstream</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is not an allocated number, or <paramref name="filter"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, or the object is written already.</exception>
    public int Write(int objectNumber, ReadOnlySpan<byte> data, PdfStreamFilter filter, bool encrypt = true)
    {
        return Write<object?>(objectNumber, data, filter, null, null, encrypt);
    }

    /// <summary>Writes a stream object with further dictionary entries.</summary>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <param name="objectNumber">An allocated number that is not written yet.</param>
    /// <param name="data">The data of the stream before the filter.</param>
    /// <param name="filter">What to do to the data.</param>
    /// <param name="state">Passed to <paramref name="writeEntries"/>.</param>
    /// <param name="writeEntries">Writes key and value pairs into the open dictionary through the given writer, for example <c>/Type /XObject</c>; <see langword="null"/> for none.</param>
    /// <param name="encrypt">Whether the encryption hook applies; <see langword="false"/> for streams that are never encrypted, such as the cross-reference stream.</param>
    /// <returns>The value of <c>/Length</c>: the number of bytes between <c>stream</c> and <c>endstream</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is not an allocated number, or <paramref name="filter"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, the object is written already, or <paramref name="writeEntries"/> left a key without a value.</exception>
    public int Write<TState>(
        int objectNumber,
        ReadOnlySpan<byte> data,
        PdfStreamFilter filter,
        TState state,
        Action<PdfValueWriter, TState>? writeEntries,
        bool encrypt = true)
    {
        if (filter is not (PdfStreamFilter.None or PdfStreamFilter.Flate))
        {
            throw new ArgumentOutOfRangeException(nameof(filter), filter, "The stream filter is not defined.");
        }

        // Filter and encrypt before the object is opened, so that a failure here leaves the output and the numbering untouched.
        ReadOnlySpan<byte> payload = filter == PdfStreamFilter.Flate ? Compress(data, static (stream, bytes) => stream.Write(bytes)) : data;
        return WriteFiltered(objectNumber, data, payload, filter, state, writeEntries, encrypt);
    }

    /// <summary>Writes a stream object with the filter <see cref="PdfStreamFilter.Flate"/> whose data the caller writes in parts, so that it is never in memory as a whole.</summary>
    /// <typeparam name="TData">The type of the source of the data.</typeparam>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <param name="objectNumber">An allocated number that is not written yet.</param>
    /// <param name="data">Passed to <paramref name="writeData"/>.</param>
    /// <param name="writeData">Writes the data before the filter.</param>
    /// <param name="state">Passed to <paramref name="writeEntries"/>.</param>
    /// <param name="writeEntries">Writes key and value pairs into the open dictionary, as for <see cref="Write{TState}"/>. An observer of the values sees no data, so the stream must not be an ICC profile.</param>
    /// <returns>The value of <c>/Length</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is not an allocated number.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, the object is written already, or <paramref name="writeEntries"/> left a key without a value.</exception>
    public int WriteFlate<TData, TState>(int objectNumber, TData data, StreamDataWriter<TData> writeData, TState state, Action<PdfValueWriter, TState>? writeEntries)
        where TData : allows ref struct
    {
        return WriteFiltered(objectNumber, default, Compress(data, writeData), PdfStreamFilter.Flate, state, writeEntries, encrypt: true);
    }

    private int WriteFiltered<TState>(
        int objectNumber,
        ReadOnlySpan<byte> data,
        ReadOnlySpan<byte> payload,
        PdfStreamFilter filter,
        TState state,
        Action<PdfValueWriter, TState>? writeEntries,
        bool encrypt)
    {
        IPdfEncryptionHook? hook = _objects.EncryptionHook;
        if (encrypt && hook is not null)
        {
            PooledBufferWriter encrypted = _encrypted ??= new PooledBufferWriter(InitialScratchCapacity);
            encrypted.Reset();
            hook.EncryptStreamData(objectNumber, payload, encrypted);
            payload = encrypted.WrittenSpan;
        }

        // The strings of the dictionary follow the stream data: a stream that is never encrypted (the cross-reference stream, whose /ID
        // must stay readable, and the metadata stream with the Identity crypt filter) keeps its strings as written (FR-PDF-371).
        PdfValueWriter values = _objects.BeginObject(objectNumber, encrypt);
        values.BeginDictionary();
        writeEntries?.Invoke(values, state);
        if (filter == PdfStreamFilter.Flate)
        {
            values.WriteName("Filter"u8);
            values.WriteName("FlateDecode"u8);
        }

        values.WriteName("Length"u8);
        values.WriteInteger(payload.Length);
        values.EndDictionary();
        values.Observer?.OnStream(data);
        values.WriteLineFeed();

        CountingOutput output = _objects.Output;
        output.Write("stream\n"u8);
        output.Write(payload);
        output.Write("\nendstream"u8);
        _objects.EndObject();
        return payload.Length;
    }

    /// <summary>Returns the scratch buffers to the pool; disposing twice is allowed.</summary>
    public void Dispose()
    {
        _filtered?.Dispose();
        _filtered = null;
        _encrypted?.Dispose();
        _encrypted = null;
    }

    // The result is valid until the next call.
    private ReadOnlySpan<byte> Compress<TData>(TData data, StreamDataWriter<TData> writeData)
        where TData : allows ref struct
    {
        PooledBufferWriter filtered = _filtered ??= new PooledBufferWriter(InitialScratchCapacity);
        filtered.Reset();
        using BufferWriterStream sink = new(filtered);
        using (ZLibStream zlib = new(sink, Level, leaveOpen: true))
        {
            writeData(zlib, data);
        }

        return filtered.WrittenSpan;
    }

    // A write-only Stream over an IBufferWriter<byte>, the shape that ZLibStream needs for its output.
    private sealed class BufferWriterStream(IBufferWriter<byte> writer) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            buffer.CopyTo(writer.GetSpan(buffer.Length));
            writer.Advance(buffer.Length);
        }
    }
}

/// <summary>Writes the data of a stream before its filter.</summary>
/// <typeparam name="TData">The type of the source of the data.</typeparam>
/// <param name="stream">Receives the data.</param>
/// <param name="data">The source of the data.</param>
internal delegate void StreamDataWriter<in TData>(Stream stream, TData data)
    where TData : allows ref struct;
