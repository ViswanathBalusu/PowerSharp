// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// Writes the files of an export as the entries of one ZIP archive (spec 27 section 3.3, FR-PDF-008). The archive comes from the
/// deterministic ZIP writer of <c>PowerSharp.Packaging</c>: entries are written in the order they are created, each with the fixed
/// modification time 1980-01-01 00:00:00, so equal exports give equal bytes.
/// </summary>
/// <remarks>
/// <para>
/// The entry name is the validated relative path, with forward slashes. An entry whose content type names an already-compressed format
/// (PNG, JPEG, WOFF2 and the like) is stored; the others are deflated at the default level. The archive is complete only when the output is
/// disposed: <see cref="Dispose"/> ends the entry that is still open, writes the central directory and flushes the target. The target is
/// closed too, unless the output was constructed with <c>leaveOpen: true</c>.
/// </para>
/// <para>
/// One file is open at a time: <see cref="CreateFile"/> throws <see cref="InvalidOperationException"/> until the stream of the previous file
/// is disposed. A path that was created before fails with <see cref="IOException"/>; a path that differs from an earlier one only in the case
/// of ASCII letters fails with <see cref="ArgumentException"/>, because such names collide on a case-insensitive file system.
/// </para>
/// </remarks>
public sealed class ZipExportOutput : IExportOutput, IDisposable
{
    private readonly Stream _zip;
    private readonly bool _leaveOpen;
    private readonly OperationScope _scope;
    private readonly DeterministicZipWriter _writer;
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private Stream? _open;
    private bool _disposed;

    /// <summary>Initializes an output that writes a ZIP archive to a stream.</summary>
    /// <param name="zip">The writable stream that receives the archive, from its current position. It need not be seekable.</param>
    /// <param name="leaveOpen"><see langword="true"/> to leave <paramref name="zip"/> open when the output is disposed; the default closes it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="zip"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="zip"/> is not writable.</exception>
    public ZipExportOutput(Stream zip, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(zip);
        if (!zip.CanWrite)
        {
            throw new ArgumentException("The stream must be writable.", nameof(zip));
        }

        _zip = zip;
        _leaveOpen = leaveOpen;
        _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        try
        {
            _writer = new DeterministicZipWriter(zip, ZipWriteOptions.Default, _scope);
        }
        catch
        {
            _scope.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The output was disposed.</exception>
    /// <exception cref="InvalidOperationException">The stream of the previous file is still open.</exception>
    public Stream CreateFile(string relativePath, string contentType)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ExportPathValidator.Validate(relativePath);
        ArgumentNullException.ThrowIfNull(contentType);
        if (_names.Contains(relativePath))
        {
            throw new IOException("A file with that path was already written to the archive.");
        }

        Stream entry = _writer.CreateEntry(relativePath, EntryCompression.Default, contentType.Length == 0 ? null : contentType);
        _ = _names.Add(relativePath);
        _open = entry;
        return entry;
    }

    /// <inheritdoc/>
    /// <remarks>The path is compared exactly, as written; the archive itself also refuses a path that differs only in the case of ASCII letters.</remarks>
    public bool Exists(string relativePath)
    {
        ExportPathValidator.Validate(relativePath);
        return _names.Contains(relativePath);
    }

    /// <summary>
    /// Ends the file that is still open, writes the central directory of the archive and flushes the target, then closes the target unless the
    /// output was constructed with <c>leaveOpen: true</c>. Calling it again does nothing.
    /// </summary>
    /// <exception cref="OperationCanceledException">The operation was cancelled while the archive was finished.</exception>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _open?.Dispose();
            if (!_writer.IsFinished)
            {
                _writer.Finish();
            }
        }
        catch (InvalidOperationException)
        {
            // The writer is faulted: an earlier write failed and was reported to the caller then, and what is in the target is not a valid archive.
        }
        finally
        {
            _writer.Dispose();
            _scope.Dispose();
            if (!_leaveOpen)
            {
                _zip.Dispose();
            }
        }
    }
}
