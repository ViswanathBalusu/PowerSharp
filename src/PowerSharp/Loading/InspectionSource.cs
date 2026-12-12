// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp;

/// <summary>
/// The file or stream that a <see cref="PresentationInfo"/> was inspected from, which its later operations read again (spec 07 FR-DOM-305,
/// FR-DOM-306; spec 21 FR-PPTX-260: the properties are read only when they are asked for).
/// </summary>
/// <remarks>
/// <para>
/// What the source holds, by kind:
/// </para>
/// <list type="bullet">
/// <item><description>
/// A path: nothing while no operation runs. Each operation opens the file with <see cref="FileShare.Read"/> and closes it before it returns, so
/// <c>Inspect(path)</c> leaves no handle behind.
/// </description></item>
/// <item><description>
/// A seekable stream positioned at its start: the stream of the caller, which must stay open and unchanged while the
/// <see cref="PresentationInfo"/> is used. It is never disposed, and each operation leaves it at position 0.
/// </description></item>
/// <item><description>
/// A stream that cannot seek, or one positioned after its start: an in-memory copy of the rest of the stream, made by the first operation
/// within <c>MaxInputBytes</c> and the cancellation of that operation; the stream of the caller is released when <c>Inspect</c> returns.
/// </description></item>
/// </list>
/// <para>
/// A file or a kept stream is guarded (<see cref="SourceGuard"/>): when it changed between the inspection and a later operation, the operation fails
/// with PS0553 and <c>CorruptDocumentException</c> instead of reading content that does not match the facts. Operations on one source run one at a
/// time.
/// </para>
/// </remarks>
internal sealed class InspectionSource
{
    private const int CopyChunkBytes = 81_920;
    private const string StreamLabel = "stream";

    private readonly Lock _gate = new();
    private readonly string? _path;
    private readonly Stream? _stream;
    private SourceGuard? _guard;
    private byte[]? _copy;
    private int _copyLength;

    private InspectionSource(string? path, Stream? stream, string? fileName)
    {
        _path = path;
        _stream = stream;
        FileName = fileName;
    }

    /// <summary>Gets the file name without its directory, or <see langword="null"/> for a stream.</summary>
    internal string? FileName { get; }

    /// <summary>Gets a value indicating whether the source keeps the stream of the caller (a seekable stream positioned at its start).</summary>
    internal bool KeepsCallerStream => _stream is not null && _copy is null && _guard is not null;

    /// <summary>Makes the source of a file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The source. The file is not opened yet.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or white space, or is not a valid path.</exception>
    internal static InspectionSource ForFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = Path.GetFullPath(path);
        return new InspectionSource(fullPath, null, Path.GetFileName(fullPath));
    }

    /// <summary>Makes the source of a stream of the caller.</summary>
    /// <param name="stream">The readable stream, taken from its current position to its end.</param>
    /// <returns>The source. Nothing is read yet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read.</exception>
    internal static InspectionSource ForStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream must be readable.", nameof(stream));
        }

        return new InspectionSource(null, stream, null);
    }

    /// <summary>
    /// Runs one operation on the document: opens or positions the source, hands a readable, seekable stream whose first byte is at position 0 to
    /// <paramref name="read"/>, and closes what it opened.
    /// </summary>
    /// <typeparam name="T">The result of the operation.</typeparam>
    /// <param name="scope">The operation: its limits bound a copy, and its reporter receives PS0553 and PS0511.</param>
    /// <param name="read">The operation; it does not dispose the stream.</param>
    /// <returns>The result of <paramref name="read"/>.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist when it is first opened.</exception>
    /// <exception cref="IOException">The file or the stream cannot be read.</exception>
    /// <exception cref="Primitives.Diagnostics.CorruptDocumentException">The file or the kept stream changed since the inspection (PS0553).</exception>
    /// <exception cref="Primitives.Diagnostics.ResourceLimitExceededException">A copy of the stream is larger than <c>MaxInputBytes</c> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled while the stream was copied.</exception>
    internal T Use<T>(OperationScope scope, Func<Stream, T> read)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(read);
        lock (_gate)
        {
            if (_path is not null)
            {
                return UseFile(_path, scope, read);
            }

            Stream stream = _stream!;
            if (_copy is null && _guard is null)
            {
                if (stream.CanSeek && stream.Position == 0)
                {
                    _guard = SourceGuard.ForStream(stream, StreamLabel, scope.Diagnostics);
                }
                else
                {
                    (_copy, _copyLength) = Copy(stream, scope);
                }
            }

            if (_copy is not null)
            {
                using var memory = new MemoryStream(_copy, 0, _copyLength, writable: false);
                return read(memory);
            }

            _guard!.VerifyFor(scope.Diagnostics);
            stream.Position = 0;
            try
            {
                return read(stream);
            }
            finally
            {
                Rewind(stream);
            }
        }
    }

    private T UseFile<T>(string path, OperationScope scope, Func<Stream, T> read)
    {
        _guard?.VerifyFor(scope.Diagnostics);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        _guard ??= SourceGuard.ForFile(path, file.Length, scope.Diagnostics);
        return read(file);
    }

    // Copies the rest of a stream into memory, failing with PS0511 as soon as it is larger than MaxInputBytes (or than an array can hold); a
    // seekable stream is checked against the limit before anything is read.
    private static (byte[] Buffer, int Length) Copy(Stream stream, OperationScope scope)
    {
        if (stream.CanSeek)
        {
            long remaining = Math.Max(0, stream.Length - stream.Position);
            _ = scope.Budget.Check(LimitIds.MaxInputBytes, remaining);
            CheckArrayLength(remaining, scope);
        }

        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        using var copy = new MemoryStream();
        byte[] chunk = ArrayPool<byte>.Shared.Rent(CopyChunkBytes);
        try
        {
            long total = 0;
            while (true)
            {
                checkpoint.Tick();
                int read = stream.Read(chunk, 0, CopyChunkBytes);
                if (read <= 0)
                {
                    break;
                }

                total += read;
                _ = scope.Budget.Check(LimitIds.MaxInputBytes, total);
                CheckArrayLength(total, scope);
                copy.Write(chunk, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }

        return (copy.GetBuffer(), (int)copy.Length);
    }

    private static void CheckArrayLength(long length, OperationScope scope)
    {
        if (length > Array.MaxLength)
        {
            scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxInputBytes, Array.MaxLength, length);
        }
    }

    private static void Rewind(Stream stream)
    {
        try
        {
            stream.Position = 0;
        }
        catch (Exception exception) when (exception is ObjectDisposedException or NotSupportedException or IOException)
        {
            // The caller's stream was closed or broken by the operation's failure; that failure is the one that matters.
        }
    }
}
