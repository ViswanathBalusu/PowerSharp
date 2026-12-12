// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>
/// Detects that a source that is still being read lazily has changed, and fails the read with PS0553 and
/// <see cref="CorruptDocumentException"/> instead of delivering mixed content (spec 05 section 3.6, FR-DIA-293, FR-DIA-296, T05.05.03).
/// </summary>
/// <remarks>
/// <para>
/// A guard is made when a source is opened with <see cref="PowerSharp.Primitives.Blobs.SourceAccess.KeepOpen"/> (a file kept open, a seekable
/// stream of the caller) or when media is added from a seekable stream with <c>StreamAccess.KeepOpen</c>. It records what identifies
/// the content at that moment: the length, and for a file also the last-write time. <see cref="Verify"/> looks at the source again and
/// fails when either differs, so a file that was appended to, truncated or rewritten (the last-write time catches a rewrite of the
/// same length) never produces a blob that is half old content and half new. A file that disappeared, or a stream that was disposed
/// or lost its ability to seek, counts as changed: it no longer holds the content the guard recorded.
/// </para>
/// <para>
/// <see cref="Guard"/> wraps the factory that opens the source for the blob store, so that the check runs before every lazy read, and
/// the document source calls <see cref="Verify"/> before it hands out a stream to a reader. The failure is reported through the
/// operation's reporter before it is thrown (FR-DIA-112). Its message names the source by the file name or the label that the
/// opener gave (never the directory, which can hold information that must not reach diagnostics).
/// </para>
/// <para>
/// A guard keeps no mutable state, so it is safe to call from several threads. Checking costs one file-system lookup for a file and
/// a property read for a stream; a file that other processes can write is protected by the guard only, whereas on Windows the
/// <see cref="FileShare.Read"/> open of the source already keeps writers out.
/// </para>
/// </remarks>
internal sealed class SourceGuard
{
    private readonly string? _path;
    private readonly Stream? _stream;
    private readonly string _label;
    private readonly long _length;
    private readonly long _lastWriteTicks;
    private readonly DiagnosticsReporter? _diagnostics;

    private SourceGuard(string? path, Stream? stream, string label, long length, long lastWriteTicks, DiagnosticsReporter? diagnostics)
    {
        _path = path;
        _stream = stream;
        _label = label;
        _length = length;
        _lastWriteTicks = lastWriteTicks;
        _diagnostics = diagnostics;
    }

    /// <summary>Gets the length that was recorded when the guard was made.</summary>
    internal long Length => _length;

    /// <summary>Makes the guard of a file that is kept open.</summary>
    /// <param name="path">The path of the file. It is looked at again at every check and never appears in a diagnostic.</param>
    /// <param name="length">The length of the file as the open handle saw it, which the later checks compare with.</param>
    /// <param name="diagnostics">The reporter that receives PS0553, or <see langword="null"/> for one that discards diagnostics (the exception is thrown either way).</param>
    /// <returns>The guard.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or white space.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    internal static SourceGuard ForFile(string path, long length, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        string fullPath = Path.GetFullPath(path);
        long ticks = new FileInfo(fullPath).LastWriteTimeUtc.Ticks;
        return new SourceGuard(fullPath, null, Path.GetFileName(fullPath), length, ticks, diagnostics);
    }

    /// <summary>Makes the guard of a seekable stream of the caller that is read lazily.</summary>
    /// <param name="stream">The stream; its length at this moment is what the later checks compare with.</param>
    /// <param name="label">How a failure names the source, for example <c>stream</c> or <c>media stream</c>; the failure sanitizes it.</param>
    /// <param name="diagnostics">The reporter that receives PS0553, or <see langword="null"/> for one that discards diagnostics (the exception is thrown either way).</param>
    /// <returns>The guard.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="label"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot seek, so it has no length to record.</exception>
    internal static SourceGuard ForStream(Stream stream, string label, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(label);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("A stream that cannot seek has no length to guard.", nameof(stream));
        }

        return new SourceGuard(null, stream, label, stream.Length, 0, diagnostics);
    }

    /// <summary>Checks that the source still has the length (and last-write time) that was recorded.</summary>
    /// <exception cref="CorruptDocumentException">The source changed, disappeared or can no longer be examined; PS0553 was reported first.</exception>
    internal void Verify()
    {
        if (HasChanged())
        {
            ThrowModified();
        }
    }

    /// <summary>
    /// Checks that the source still has the length (and last-write time) that was recorded, and reports a change to the reporter of the operation
    /// that reads it now, which can be a later operation than the one that made the guard (an inspection and the reads of its result).
    /// </summary>
    /// <param name="diagnostics">The reporter that receives PS0553; <see langword="null"/> means the reporter the guard was made with.</param>
    /// <exception cref="CorruptDocumentException">The source changed, disappeared or can no longer be examined; PS0553 was reported first.</exception>
    internal void VerifyFor(DiagnosticsReporter? diagnostics)
    {
        if (HasChanged())
        {
            (diagnostics ?? _diagnostics ?? DiagnosticsOptions.Default.CreateReporter()).ThrowSourceModified(_label);
        }
    }

    /// <summary>Wraps the factory that opens a source so that every call checks the source first.</summary>
    /// <param name="open">The factory that opens a new stream over the source.</param>
    /// <returns>A factory that calls <see cref="Verify"/> and then <paramref name="open"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is <see langword="null"/>.</exception>
    internal Func<Stream> Guard(Func<Stream> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        return () =>
        {
            Verify();
            return open();
        };
    }

    private bool HasChanged()
    {
        if (_path is not null)
        {
            try
            {
                var info = new FileInfo(_path);
                return !info.Exists || info.Length != _length || info.LastWriteTimeUtc.Ticks != _lastWriteTicks;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }

        try
        {
            return _stream is not { CanSeek: true } || _stream.Length != _length;
        }
        catch (Exception exception) when (exception is ObjectDisposedException or NotSupportedException or IOException)
        {
            return true;
        }
    }

    private void ThrowModified()
    {
        (_diagnostics ?? DiagnosticsOptions.Default.CreateReporter()).ThrowSourceModified(_label);
    }
}
