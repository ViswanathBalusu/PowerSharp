// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// The file or stream that a presentation was loaded from, held according to a <see cref="SourceAccess"/> mode (spec 05 section 3.6,
/// FR-ARC-041, FR-DIA-290 to FR-DIA-292, FR-DIA-294). A reader opens it once, registers the media of the package with
/// <see cref="BlobStore.AddRange(Func{Stream}, long, long)"/> using <see cref="OpenRead"/> as the stream factory, and disposes it when the
/// presentation is disposed.
/// </summary>
/// <remarks>
/// <para>
/// With <see cref="SourceAccess.KeepOpen"/> a path is opened with <see cref="FileShare.Read"/> and kept open, and a seekable stream is
/// used where it is and never disposed (FR-DIA-292). With <see cref="SourceAccess.CopyToTemp"/> the content is copied to a temporary file
/// of the blob store and the original is released before <c>Open</c> returns; the copy is deleted on <see cref="Dispose"/>. With
/// <see cref="SourceAccess.LoadIntoMemory"/> the content is read into memory and released likewise; the bytes are counted against
/// <see cref="BlobStoreOptions.MaxInMemoryBytes"/> of the store until <see cref="Dispose"/>, and content that does not fit fails with
/// <see cref="ResourceLimitExceededException"/> (PS0511). A non-seekable stream cannot be read on demand, so with
/// <see cref="SourceAccess.KeepOpen"/> and <see cref="SourceAccess.CopyToTemp"/> it is spooled (PS0551): to a temporary file when the
/// store allows them, otherwise into memory within the budget, and when neither is possible the call fails with PS0552.
/// </para>
/// <para>
/// A stream source is taken from its current position, which is offset zero of the source: the ranges that readers register are
/// relative to it. Only the content from that position to the end counts, and <see cref="Length"/> is its size. The positions of a
/// caller's stream are changed by reads, so the caller must not use the stream while a <see cref="SourceAccess.KeepOpen"/> source
/// reads from it.
/// </para>
/// <para>
/// Reads are thread-safe; the streams of <see cref="OpenRead"/> have their own positions and are not thread-safe themselves. After
/// <see cref="Dispose"/> every read fails with <see cref="ObjectDisposedException"/>. The copy of a source is created in the temporary
/// directory of the store, with names that depend only on a counter, and nothing here uses the network or starts a process.
/// </para>
/// </remarks>
public sealed class PackageSource : IDisposable
{
    private const int CopyBufferSize = 81_920;
    private const string TemporaryFileNamePrefix = "powersharp-source";

    private readonly BlobStore _store;
    private readonly Lock _gate = new();
    private SafeFileHandle? _handle;
    private FileStream? _temporaryFile;
    private Stream? _callerStream;
    private long _origin;
    private byte[]? _memory;
    private long _reservedBytes;
    private int _disposed;

    private PackageSource(BlobStore store, SourceAccess access, long length)
    {
        _store = store;
        Access = access;
        Length = length;
    }

    /// <summary>
    /// Gets the mode that is in effect, which is <see cref="SourceAccess.KeepOpen"/> only while the original file or stream is still in
    /// use. A non-seekable stream that was requested with <see cref="SourceAccess.KeepOpen"/> reports <see cref="SourceAccess.CopyToTemp"/>
    /// or, when it was spooled into memory, <see cref="SourceAccess.LoadIntoMemory"/>.
    /// </summary>
    public SourceAccess Access { get; }

    /// <summary>Gets the size of the source in bytes.</summary>
    public long Length { get; }

    /// <summary>Gets a value that tells whether <see cref="Dispose"/> was called.</summary>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Opens a file as the source of a presentation.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="access">How to hold the file.</param>
    /// <param name="store">The blob store of the presentation; it provides the budget, the temporary files and the reporter.</param>
    /// <returns>The source; the caller disposes it.</returns>
    /// <inheritdoc cref="Open(string, SourceAccess, BlobStore, CancellationToken)" path="/exception"/>
    public static PackageSource Open(string path, SourceAccess access, BlobStore store)
    {
        return Open(path, access, store, CancellationToken.None);
    }

    /// <summary>Opens a file as the source of a presentation.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="access">How to hold the file.</param>
    /// <param name="store">The blob store of the presentation; it provides the budget, the temporary files and the reporter.</param>
    /// <param name="cancellationToken">A token that cancels the copy of the file; a partial copy is deleted.</param>
    /// <returns>The source; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or white space.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="access"/> is not a member of <see cref="SourceAccess"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="store"/> was disposed.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="IOException">The file cannot be opened or read, or the temporary file cannot be written.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="ResourceLimitExceededException">The file does not fit in memory with <see cref="SourceAccess.LoadIntoMemory"/>.</exception>
    /// <exception cref="PowerSharpException">
    /// PS0552: <see cref="SourceAccess.CopyToTemp"/> was requested but the store does not allow temporary files.
    /// </exception>
    public static PackageSource Open(string path, SourceAccess access, BlobStore store, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Validate(access, store);
        if (access == SourceAccess.KeepOpen)
        {
            SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.RandomAccess);
            try
            {
                return new PackageSource(store, SourceAccess.KeepOpen, RandomAccess.GetLength(handle)) { _handle = handle };
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }

        using var file = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.SequentialScan,
            BufferSize = 0,
        });
        return Copy(file, access, store, spooling: false, cancellationToken);
    }

    /// <summary>Opens a stream as the source of a presentation.</summary>
    /// <param name="stream">
    /// A readable stream, taken from its current position to its end. It is not disposed, whatever <paramref name="access"/> is.
    /// </param>
    /// <param name="access">How to hold the stream.</param>
    /// <param name="store">The blob store of the presentation; it provides the budget, the temporary files and the reporter.</param>
    /// <returns>The source; the caller disposes it.</returns>
    /// <inheritdoc cref="Open(Stream, SourceAccess, BlobStore, CancellationToken)" path="/exception"/>
    public static PackageSource Open(Stream stream, SourceAccess access, BlobStore store)
    {
        return Open(stream, access, store, CancellationToken.None);
    }

    /// <summary>Opens a stream as the source of a presentation.</summary>
    /// <param name="stream">
    /// A readable stream, taken from its current position to its end. It is not disposed, whatever <paramref name="access"/> is.
    /// </param>
    /// <param name="access">How to hold the stream.</param>
    /// <param name="store">The blob store of the presentation; it provides the budget, the temporary files and the reporter.</param>
    /// <param name="cancellationToken">A token that cancels the copy of the stream; a partial copy is deleted.</param>
    /// <returns>The source; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is not readable.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="access"/> is not a member of <see cref="SourceAccess"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="store"/> was disposed.</exception>
    /// <exception cref="IOException">The stream or the temporary file failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="ResourceLimitExceededException">The stream does not fit in memory with <see cref="SourceAccess.LoadIntoMemory"/>.</exception>
    /// <exception cref="PowerSharpException">
    /// PS0552: the stream must be spooled or copied to a temporary file, but the store does not allow them and the memory budget is too small.
    /// </exception>
    public static PackageSource Open(Stream stream, SourceAccess access, BlobStore store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Validate(access, store);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream is not readable.", nameof(stream));
        }

        if (access == SourceAccess.KeepOpen && stream.CanSeek)
        {
            long origin = stream.Position;
            long length = Math.Max(0, stream.Length - origin);
            return new PackageSource(store, SourceAccess.KeepOpen, length) { _callerStream = stream, _origin = origin };
        }

        return Copy(stream, access, store, spooling: !stream.CanSeek && access != SourceAccess.LoadIntoMemory, cancellationToken);
    }

    /// <summary>Opens a new stream over the whole source, with its own position at the start.</summary>
    /// <returns>A readable, seekable stream. Disposing it does not dispose the source, so it fits the factory of <see cref="BlobStore.AddRange(Func{Stream}, long, long)"/>.</returns>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    public Stream OpenRead()
    {
        ThrowIfDisposed();
        return new PackageSourceReadStream(this);
    }

    /// <summary>
    /// Releases what the source holds: the open file, the temporary copy (deleted), the memory reservation. A stream of the caller is
    /// not disposed. Calling it again has no effect.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_temporaryFile is { } file)
        {
            // The handle belongs to the file.
            _temporaryFile = null;
            _handle = null;
            _store.DiscardTemporaryFile(file);
        }
        else
        {
            _handle?.Dispose();
            _handle = null;
        }

        _callerStream = null;
        _memory = null;
        if (_reservedBytes > 0)
        {
            _store.ReleaseMemory(_reservedBytes);
            _reservedBytes = 0;
        }
    }

    /// <summary>Reads bytes at a position of the source; returns 0 at its end.</summary>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    internal int ReadAt(long position, Span<byte> buffer)
    {
        ThrowIfDisposed();
        long remaining = Length - position;
        if (remaining <= 0 || buffer.IsEmpty)
        {
            return 0;
        }

        if (buffer.Length > remaining)
        {
            buffer = buffer[..(int)remaining];
        }

        if (_memory is { } memory)
        {
            memory.AsSpan((int)position, buffer.Length).CopyTo(buffer);
            return buffer.Length;
        }

        if (_handle is { } handle)
        {
            int read = RandomAccess.Read(handle, buffer, position);
            if (_temporaryFile is null)
            {
                // The bytes of a copy were counted when the copy was made.
                PowerSharpTelemetry.AddBytesRead(read);
            }

            return read;
        }

        Stream stream = _callerStream ?? throw new ObjectDisposedException(nameof(PackageSource));
        lock (_gate)
        {
            stream.Position = _origin + position;
            int read = stream.Read(buffer);
            PowerSharpTelemetry.AddBytesRead(read);
            return read;
        }
    }

    private static void Validate(SourceAccess access, BlobStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (!Enum.IsDefined(access))
        {
            throw new ArgumentOutOfRangeException(nameof(access), access, "The value is not a source access mode.");
        }
    }

    /// <summary>Copies a stream into a temporary file or into memory and releases the original (the caller disposes it).</summary>
    private static PackageSource Copy(Stream source, SourceAccess access, BlobStore store, bool spooling, CancellationToken cancellationToken)
    {
        if (access == SourceAccess.LoadIntoMemory)
        {
            return ReadIntoMemory(source, store, SourceAccess.LoadIntoMemory, spooling: false, cancellationToken);
        }

        if (!store.Options.AllowTemporaryFiles)
        {
            if (spooling)
            {
                // A non-seekable stream may still fit in memory (FR-DIA-291).
                return ReadIntoMemory(source, store, SourceAccess.LoadIntoMemory, spooling: true, cancellationToken);
            }

            ThrowSpoolingNotPossible(store);
        }

        FileStream file = store.CreateTemporaryFile(TemporaryFileNamePrefix);
        long length = 0;
        try
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int read = source.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                    {
                        break;
                    }

                    RandomAccess.Write(file.SafeFileHandle, buffer.AsSpan(0, read), length);
                    length += read;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        catch
        {
            store.DiscardTemporaryFile(file);
            throw;
        }

        PowerSharpTelemetry.AddBytesRead(length);
        var copy = new PackageSource(store, SourceAccess.CopyToTemp, length) { _temporaryFile = file, _handle = file.SafeFileHandle };
        ReportCopied(store, spooling, length, "a temporary file");
        return copy;
    }

    private static PackageSource ReadIntoMemory(Stream source, BlobStore store, SourceAccess effective, bool spooling, CancellationToken cancellationToken)
    {
        long expected = source.CanSeek ? Math.Max(0, source.Length - source.Position) : -1;
        long reserved = 0;
        try
        {
            byte[] data;
            if (expected >= 0)
            {
                if (expected > Array.MaxLength || !store.TryReserveMemory(expected))
                {
                    FailMemory(store, spooling, expected);
                }

                reserved = expected;
                data = new byte[expected];
                int filled = 0;
                while (filled < data.Length)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int read = source.Read(data, filled, data.Length - filled);
                    if (read <= 0)
                    {
                        break;
                    }

                    filled += read;
                }

                if (filled < data.Length)
                {
                    // The stream ended before its length did.
                    data = data.AsSpan(0, filled).ToArray();
                    store.ReleaseMemory(reserved - filled);
                    reserved = filled;
                }
            }
            else
            {
                List<byte[]> pieces = [];
                byte[] buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
                try
                {
                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int read = source.Read(buffer, 0, buffer.Length);
                        if (read <= 0)
                        {
                            break;
                        }

                        if (!store.TryReserveMemory(read))
                        {
                            FailMemory(store, spooling, reserved + read);
                        }

                        reserved += read;
                        pieces.Add(buffer.AsSpan(0, read).ToArray());
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }

                data = Join(pieces, reserved);
            }

            PowerSharpTelemetry.AddBytesRead(data.Length);
            var loaded = new PackageSource(store, effective, data.Length) { _memory = data, _reservedBytes = reserved };
            reserved = 0;
            if (spooling)
            {
                ReportSpooled(store, "memory");
            }

            return loaded;
        }
        finally
        {
            if (reserved > 0)
            {
                store.ReleaseMemory(reserved);
            }
        }
    }

    private static byte[] Join(List<byte[]> pieces, long total)
    {
        if (pieces.Count == 1)
        {
            return pieces[0];
        }

        byte[] joined = new byte[total];
        int offset = 0;
        foreach (byte[] piece in pieces)
        {
            piece.CopyTo(joined, offset);
            offset += piece.Length;
        }

        return joined;
    }

    private static void ReportCopied(BlobStore store, bool spooling, long length, string destination)
    {
        if (spooling)
        {
            ReportSpooled(store, destination);
        }
        else
        {
            store.Diagnostics.Report(
                DiagnosticDescriptors.SourceCopiedToTemporaryFile,
                arguments: [new KeyValuePair<string, string>("bytes", MessageText.Invariant(length))]);
        }
    }

    private static void ReportSpooled(BlobStore store, string destination)
    {
        store.Diagnostics.Report(
            DiagnosticDescriptors.NonSeekableSourceSpooled,
            arguments: [new KeyValuePair<string, string>("destination", destination)]);
    }

    /// <summary>Fails because content does not fit in memory: PS0552 when it was being spooled, otherwise PS0511.</summary>
    [DoesNotReturn]
    private static void FailMemory(BlobStore store, bool spooling, long bytes)
    {
        if (spooling)
        {
            ThrowSpoolingNotPossible(store);
        }

        long observed = unchecked(store.MemoryBytes + bytes);
        store.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, store.Options.MaxInMemoryBytes, observed < 0 ? long.MaxValue : observed);
    }

    /// <summary>Fails with PS0552: the source must go to a temporary file or into memory, and neither is possible.</summary>
    [DoesNotReturn]
    private static void ThrowSpoolingNotPossible(BlobStore store)
    {
        KeyValuePair<string, string>[] arguments =
        [
            new KeyValuePair<string, string>("maxInMemoryBytes", MessageText.Invariant(store.Options.MaxInMemoryBytes)),
        ];
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.SpoolingNotPossible;
        store.Diagnostics.ReportAndThrow(
            descriptor,
            new PowerSharpException(descriptor.Code, descriptor.MessageTemplate.Format(arguments)),
            arguments: arguments);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
    }
}
