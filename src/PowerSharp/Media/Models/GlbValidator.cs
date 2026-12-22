// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace PowerSharp;

/// <summary>Why data is not a valid glTF 2.0 binary model (spec 15 section 6.12, FR-MED-201).</summary>
internal enum GlbError
{
    /// <summary>The data is valid.</summary>
    None,

    /// <summary>The data ends inside the header, a chunk header or a chunk.</summary>
    Truncated,

    /// <summary>The header does not start with the magic <c>glTF</c>.</summary>
    BadMagic,

    /// <summary>The container version of the header is not 2.</summary>
    UnsupportedVersion,

    /// <summary>The total length of the header is not the length of the data.</summary>
    LengthMismatch,

    /// <summary>A chunk runs past the total length, or bytes are left that are too few for a chunk header.</summary>
    ChunkOutOfRange,

    /// <summary>A chunk length is not a multiple of 4.</summary>
    Misaligned,

    /// <summary>The first chunk is missing or is not the JSON chunk, or the second chunk is another JSON chunk.</summary>
    JsonChunkNotFirst,

    /// <summary>The JSON chunk is larger than the limit.</summary>
    JsonTooLarge,

    /// <summary>The JSON chunk is not one JSON object in UTF-8, or it is nested deeper than 64 levels.</summary>
    InvalidJson,

    /// <summary>The object has no <c>asset.version</c> of <c>"2.0"</c>.</summary>
    BadAssetVersion,
}

/// <summary>The outcome of <see cref="GlbValidator.Validate"/>.</summary>
/// <param name="Error">The first failure, or <see cref="GlbError.None"/>.</param>
/// <param name="Offset">The offset of the faulty field or chunk from the start of the data; 0 for valid data.</param>
/// <param name="Reason">An English sentence that says what is wrong; empty for valid data.</param>
/// <param name="JsonLength">The length of the JSON chunk of valid data.</param>
/// <param name="BinaryOffset">The offset of the data of the BIN chunk of valid data, or -1 when it has none.</param>
/// <param name="BinaryLength">The length of the BIN chunk of valid data.</param>
internal readonly record struct GlbValidationResult(GlbError Error, long Offset, string Reason, long JsonLength, long BinaryOffset, long BinaryLength)
{
    /// <summary>Gets whether the data is a valid model.</summary>
    internal bool IsValid => Error == GlbError.None;
}

/// <summary>
/// Checks the header, the chunks and the asset version of a binary glTF 2.0 model (glTF 2.0 specification, "Binary glTF Layout"; spec 15
/// section 6.12, FR-MED-201). Only the JSON chunk is held in memory: the BIN chunk and later chunks are skipped, by seeking when the stream
/// can seek. Invalid data is a result, never an exception, so that readers can preserve it and operations can reject it.
/// </summary>
internal static class GlbValidator
{
    /// <summary>The default largest JSON chunk: the bytes of a custom XML part, a bound far above the scene descriptions of real models.</summary>
    internal const int DefaultMaxJsonBytes = 16 * 1024 * 1024;

    /// <summary>The largest nesting depth of the JSON.</summary>
    internal const int MaxJsonDepth = 64;

    private const uint Magic = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;
    private const uint BinaryChunk = 0x004E4942;
    private const int HeaderLength = 12;
    private const int ChunkHeaderLength = 8;
    private const int BufferLength = 81_920;

    /// <summary>Validates the model that starts at the position of a stream and ends at its end.</summary>
    /// <param name="stream">A readable stream; it need not seek. It is not disposed and its position afterwards is not defined.</param>
    /// <param name="maxJsonBytes">The largest JSON chunk that is read.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxJsonBytes"/> is negative.</exception>
    internal static GlbValidationResult Validate(Stream stream, int maxJsonBytes = DefaultMaxJsonBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegative(maxJsonBytes);
        cancellationToken.ThrowIfCancellationRequested();

        long? length = stream.CanSeek ? Math.Max(0, stream.Length - stream.Position) : null;
        Span<byte> header = stackalloc byte[HeaderLength];
        int read = stream.ReadAtLeast(header, HeaderLength, throwOnEndOfStream: false);
        if (read >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(header) != Magic)
        {
            return Fail(GlbError.BadMagic, 0, "The data does not start with the magic 'glTF'.");
        }

        if (read < HeaderLength)
        {
            return Fail(GlbError.Truncated, read, "The data ends inside the 12-byte header.");
        }

        uint version = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (version != 2)
        {
            return Fail(GlbError.UnsupportedVersion, 4, string.Create(CultureInfo.InvariantCulture, $"The container version is {version}, not 2."));
        }

        long total = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        if (total < HeaderLength || (length is long actual && total != actual))
        {
            return LengthFailure(total, length);
        }

        long position = HeaderLength;
        long jsonLength = 0;
        long binaryOffset = -1;
        long binaryLength = 0;
        Span<byte> chunk = stackalloc byte[ChunkHeaderLength];
        for (int index = 0; position < total || index == 0; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (total - position < ChunkHeaderLength)
            {
                return index == 0 && total == position
                    ? Fail(GlbError.JsonChunkNotFirst, position, "The model has no JSON chunk.")
                    : Fail(GlbError.ChunkOutOfRange, position, "The bytes left are too few for a chunk header.");
            }

            if (stream.ReadAtLeast(chunk, ChunkHeaderLength, throwOnEndOfStream: false) < ChunkHeaderLength)
            {
                return Fail(GlbError.Truncated, position, "The data ends inside a chunk header.");
            }

            long chunkLength = BinaryPrimitives.ReadUInt32LittleEndian(chunk);
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            if (index == 0 && type != JsonChunk)
            {
                return Fail(GlbError.JsonChunkNotFirst, position, "The first chunk is not the JSON chunk.");
            }

            if (index == 1 && type == JsonChunk)
            {
                return Fail(GlbError.JsonChunkNotFirst, position, "The model has a second JSON chunk.");
            }

            if (chunkLength % 4 != 0)
            {
                return Fail(GlbError.Misaligned, position, "A chunk length is not a multiple of 4.");
            }

            if (chunkLength > total - position - ChunkHeaderLength)
            {
                return Fail(GlbError.ChunkOutOfRange, position, "A chunk runs past the total length.");
            }

            if (index == 0)
            {
                if (chunkLength > maxJsonBytes)
                {
                    return Fail(GlbError.JsonTooLarge, position, "The JSON chunk is larger than the limit.");
                }

                GlbValidationResult json = CheckJson(stream, (int)chunkLength, position + ChunkHeaderLength, cancellationToken);
                if (!json.IsValid)
                {
                    return json;
                }

                jsonLength = chunkLength;
            }
            else
            {
                if (index == 1 && type == BinaryChunk)
                {
                    binaryOffset = position + ChunkHeaderLength;
                    binaryLength = chunkLength;
                }

                // Chunks of unknown types are ignored.
                if (!Skip(stream, chunkLength, cancellationToken))
                {
                    return Fail(GlbError.Truncated, position, "The data ends inside a chunk.");
                }
            }

            position += ChunkHeaderLength + chunkLength;
        }

        // A stream that cannot seek shows only now whether data follows the total length.
        if (length is null && stream.ReadAtLeast(chunk[..1], 1, throwOnEndOfStream: false) != 0)
        {
            return Fail(GlbError.LengthMismatch, 8, "The data is longer than the total length of the header.");
        }

        return new GlbValidationResult(GlbError.None, 0, string.Empty, jsonLength, binaryOffset, binaryLength);
    }

    private static GlbValidationResult CheckJson(Stream stream, int length, long offset, CancellationToken cancellationToken)
    {
        // A stream of unknown length cannot vouch for the chunk length, so the buffer grows with the data that arrives.
        using var json = new MemoryStream(stream.CanSeek ? length : Math.Min(length, BufferLength));
        if (!Copy(stream, json, length, cancellationToken))
        {
            return Fail(GlbError.Truncated, offset, "The data ends inside the JSON chunk.");
        }

        try
        {
            using var document = JsonDocument.Parse(json.GetBuffer().AsMemory(0, length), new JsonDocumentOptions { MaxDepth = MaxJsonDepth });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Fail(GlbError.InvalidJson, offset, "The JSON chunk is not a JSON object.");
            }

            return document.RootElement.TryGetProperty("asset"u8, out JsonElement asset)
                && asset.ValueKind == JsonValueKind.Object
                && asset.TryGetProperty("version"u8, out JsonElement version)
                && version.ValueKind == JsonValueKind.String
                && version.ValueEquals("2.0"u8)
                    ? new GlbValidationResult(GlbError.None, 0, string.Empty, length, -1, 0)
                    : Fail(GlbError.BadAssetVersion, offset, "The JSON has no asset.version of \"2.0\".");
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: a name or value that is compared holds bytes or escapes that are not Unicode text.
            return Fail(GlbError.InvalidJson, offset, "The JSON chunk is not valid JSON of at most 64 levels.");
        }
    }

    private static bool Skip(Stream stream, long count, CancellationToken cancellationToken)
    {
        if (stream.CanSeek)
        {
            stream.Seek(count, SeekOrigin.Current);
            return true;
        }

        return Copy(stream, Stream.Null, count, cancellationToken);
    }

    private static bool Copy(Stream source, Stream target, long count, CancellationToken cancellationToken)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferLength);
        try
        {
            while (count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int read = source.Read(buffer, 0, (int)Math.Min(count, buffer.Length));
                if (read == 0)
                {
                    return false;
                }

                target.Write(buffer, 0, read);
                count -= read;
            }

            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static GlbValidationResult LengthFailure(long total, long? length)
    {
        string reason = length is long actual
            ? string.Create(CultureInfo.InvariantCulture, $"The header gives a total length of {total} bytes but the data has {actual}.")
            : string.Create(CultureInfo.InvariantCulture, $"The total length of {total} bytes is shorter than the header.");
        return Fail(GlbError.LengthMismatch, 8, reason);
    }

    private static GlbValidationResult Fail(GlbError error, long offset, string reason)
    {
        return new GlbValidationResult(error, offset, reason, 0, -1, 0);
    }
}
