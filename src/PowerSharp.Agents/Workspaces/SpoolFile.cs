// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Agents.Stores.FileSystem;

namespace PowerSharp.Agents;

/// <summary>A copy of a stream of a client in a temporary file, which can be read more than once. Only the owner of the process can read the file, and it is gone when it is closed.</summary>
internal sealed class SpoolFile : IAsyncDisposable
{
    private const int BufferSize = 64 * 1024;

    private readonly FileStream _file;

    /// <summary>Says from the first bytes of a stream how long it may be.</summary>
    internal delegate long HeadLimit(ReadOnlySpan<byte> head);

    private SpoolFile(FileStream file)
    {
        _file = file;
    }

    /// <summary>Copies a stream up to a number of bytes.</summary>
    /// <returns>The copy, or <see langword="null"/> when the stream has more bytes.</returns>
    internal static ValueTask<SpoolFile?> CreateAsync(Stream source, long maxBytes, CancellationToken cancellationToken)
    {
        return CreateAsync(source, _ => maxBytes, 0, cancellationToken);
    }

    /// <summary>Copies a stream whose first bytes say how long it may be.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="limitFor">Gives the most bytes, from the first ones.</param>
    /// <param name="headBytes">How many of the first bytes it needs. It gets fewer when the stream is shorter.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The file, or <see langword="null"/> when the stream is longer.</returns>
    internal static async ValueTask<SpoolFile?> CreateAsync(Stream source, HeadLimit limitFor, int headBytes, CancellationToken cancellationToken)
    {
        SpoolFile? spool = Create();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        bool isComplete = false;
        try
        {
            int count = await source.ReadAtLeastAsync(buffer, Math.Max(headBytes, 1), throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            long maxBytes = limitFor(buffer.AsSpan(0, count));
            for (; count > 0; count = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false))
            {
                if (count > maxBytes - spool._file.Position)
                {
                    return null;
                }

                await WriteAsync(spool._file, buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            }

            isComplete = true;
            return spool;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            if (!isComplete)
            {
                await spool.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Gets the size in bytes.</summary>
    internal long Length => _file.Length;

    /// <summary>Gives the file from its start. There is one reader at a time, who does not close it.</summary>
    internal Stream Rewind()
    {
        _file.Position = 0;
        return _file;
    }

    internal async ValueTask CopyToAsync(Stream target, CancellationToken cancellationToken)
    {
        await Rewind().CopyToAsync(target, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        return _file.DisposeAsync();
    }

    /// <summary>Makes an empty file.</summary>
    /// <exception cref="AgentHostException">It cannot be written (<c>PSA4114</c>).</exception>
    internal static SpoolFile Create()
    {
        string path = Path.Combine(Path.GetTempPath(), string.Create(CultureInfo.InvariantCulture, $"powersharp-{RandomNumberGenerator.GetHexString(32, lowercase: true)}.tmp"));
        FileStreamOptions options = StoreFiles.OwnerOnly(FileMode.CreateNew, FileAccess.ReadWrite);
        options.Options |= FileOptions.DeleteOnClose;
        try
        {
            return new SpoolFile(new FileStream(path, options));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw HostErrors.Store("A temporary file cannot be written.", exception);
        }
    }

    // Apart from the read, whose failures are those of the client.
    private static async ValueTask WriteAsync(FileStream file, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        try
        {
            await file.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            throw HostErrors.Store("A temporary file cannot be written.", exception);
        }
    }
}
