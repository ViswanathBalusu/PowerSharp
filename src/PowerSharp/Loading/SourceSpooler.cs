// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp;

/// <summary>
/// Reads the content of a source that must be copied (a non-seekable stream, or any source that is loaded with
/// <see cref="SourceAccess.CopyToTemp"/> or <see cref="SourceAccess.LoadIntoMemory"/>) inside the budget of an operation: the copy
/// honours the checkpoints of the operation and <c>MaxInputBytes</c> (spec 05 section 3.6, FR-DIA-291, T05.05.02).
/// </summary>
/// <remarks>
/// <para>
/// The placement of the copy is decided by <see cref="PackageSource"/>, as spec 05 section 3.6 says: a non-seekable stream goes to a
/// temporary file of the blob store when <see cref="BlobStoreOptions.AllowTemporaryFiles"/> is true (PS0551), otherwise into memory
/// within <see cref="BlobStoreOptions.MaxInMemoryBytes"/> (PS0551), and when it fits neither the call fails with PS0552
/// (<see cref="PowerSharpException"/> with that code). The temporary file is created through the registry of the blob store, so
/// that it is deleted when the source is disposed, when the copy fails and when the store is disposed. This class puts the copy under
/// the operation: every read of the input first looks at the signals of the operation (the caller's token, <c>MaxDuration</c> and the
/// abort flag of the reporter, FR-DIA-045), and no more than <c>MaxInputBytes</c> bytes are accepted, whatever the stream claims its length
/// to be. A seekable stream that is only kept open is not read here, so only its length is checked against <c>MaxInputBytes</c>.
/// </para>
/// <para>
/// An input over <c>MaxInputBytes</c> fails with <see cref="ResourceLimitExceededException"/> (PS0511) after the limit plus one byte
/// was read, never after the whole input; the partial copy is deleted, and the stream of the caller is left open and is not disposed.
/// </para>
/// </remarks>
internal static class SourceSpooler
{
    /// <summary>Opens a stream as a source, with the copy bounded by the checkpoints and the limits of the operation.</summary>
    /// <param name="stream">The readable stream, taken from its current position to its end; it is not disposed.</param>
    /// <param name="access">How to hold the stream; see <see cref="PackageSource.Open(Stream, SourceAccess, BlobStore, System.Threading.CancellationToken)"/>.</param>
    /// <param name="store">The blob store of the presentation; it provides the temporary files and the memory budget.</param>
    /// <param name="scope">The operation that the load belongs to.</param>
    /// <returns>The source; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/>, <paramref name="store"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is not readable.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="access"/> is not a member of <see cref="SourceAccess"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="store"/> was disposed.</exception>
    /// <exception cref="IOException">The stream or the temporary file failed.</exception>
    /// <exception cref="OperationCanceledException">The token of the caller was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The input is larger than <c>MaxInputBytes</c>, or does not fit in memory with <see cref="SourceAccess.LoadIntoMemory"/>, or the time budget is spent.</exception>
    /// <exception cref="DiagnosticAbortedException">The reporter of the operation asked to abort.</exception>
    /// <exception cref="PowerSharpException">PS0552: the stream must be spooled, but the store allows no temporary files and the memory budget is too small.</exception>
    internal static PackageSource Open(Stream stream, SourceAccess access, BlobStore store, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scope);
        ObjectDisposedException.ThrowIf(store.IsDisposed, store);
        if (!Enum.IsDefined(access))
        {
            throw new ArgumentOutOfRangeException(nameof(access), access, "The value is not a source access mode.");
        }

        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream is not readable.", nameof(stream));
        }

        scope.CreateCheckpoint(1).Check();
        if (stream.CanSeek)
        {
            // The length is known: refuse a source that is too large before any byte is copied.
            _ = scope.Budget.Check(LimitIds.MaxInputBytes, Math.Max(0, stream.Length - stream.Position));
            if (access == SourceAccess.KeepOpen)
            {
                return PackageSource.Open(stream, access, store, scope.CallerCancellation);
            }
        }

        // The caller's token goes to the copy; the checkpoints of the reader also see MaxDuration and the abort flag, and report them as
        // the budget does (PS0512), where the bare token would only raise a cancellation.
        using var reader = new BudgetedReadStream(stream, scope);
        return PackageSource.Open(reader, access, store, scope.CallerCancellation);
    }

    /// <summary>Opens a file as a source, with the copy bounded by the checkpoints and the limits of the operation.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="access">How to hold the file.</param>
    /// <param name="store">The blob store of the presentation; it provides the temporary files and the memory budget.</param>
    /// <param name="scope">The operation that the load belongs to.</param>
    /// <returns>The source; the caller disposes it.</returns>
    /// <inheritdoc cref="Open(Stream, SourceAccess, BlobStore, OperationScope)" path="/exception"/>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    internal static PackageSource OpenFile(string path, SourceAccess access, BlobStore store, OperationScope scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scope);
        ObjectDisposedException.ThrowIf(store.IsDisposed, store);
        if (!Enum.IsDefined(access))
        {
            throw new ArgumentOutOfRangeException(nameof(access), access, "The value is not a source access mode.");
        }

        scope.CreateCheckpoint(1).Check();
        if (access == SourceAccess.KeepOpen)
        {
            var package = PackageSource.Open(path, access, store, scope.CallerCancellation);
            try
            {
                _ = scope.Budget.Check(LimitIds.MaxInputBytes, package.Length);
            }
            catch
            {
                package.Dispose();
                throw;
            }

            return package;
        }

        using var file = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.SequentialScan,
            BufferSize = 0,
        });
        return Open(file, access, store, scope);
    }

    /// <summary>
    /// A read-only view of the caller's stream that looks at the checkpoint before each read and fails when more than
    /// <c>MaxInputBytes</c> bytes were delivered. It keeps the seekability of the stream, so that the copy treats a seekable stream as
    /// seekable, and never disposes it.
    /// </summary>
    private sealed class BudgetedReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly OperationScope _scope;
        private readonly CancellationCheckpoint _checkpoint;
        private readonly long _max;
        private long _total;

        public BudgetedReadStream(Stream inner, OperationScope scope)
        {
            _inner = inner;
            _scope = scope;
            _checkpoint = scope.CreateCheckpoint(1);
            _max = scope.Limits.MaxInputBytes;
        }

        public override bool CanRead => true;

        public override bool CanSeek => _inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            _checkpoint.Check();
            if (buffer.IsEmpty)
            {
                return 0;
            }

            // Ask for at most one byte beyond the limit: enough to tell an excess from the end, and never more than that is read.
            long allowed = _max - _total;
            if (allowed < buffer.Length)
            {
                buffer = buffer[..(int)(allowed + 1)];
            }

            int read = _inner.Read(buffer);
            _total += read;
            if (_total > _max)
            {
                _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxInputBytes, _max, _total);
            }

            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
