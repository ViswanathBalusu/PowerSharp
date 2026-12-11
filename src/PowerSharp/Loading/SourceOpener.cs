// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>
/// Turns a path or a stream and a <see cref="SourceAccess"/> mode into the <see cref="DocumentSource"/> that the format readers read
/// (spec 05 section 3.6, FR-DIA-290, FR-DIA-292, FR-DIA-294, T05.05.01).
/// </summary>
/// <remarks>
/// <para>
/// The behaviour of each mode, for each kind of source, is the table of spec 05 section 3.6; <see cref="PackageSource"/> carries it
/// out and this class adds the loader's view of it:
/// </para>
/// <list type="table">
/// <listheader><term>Mode</term><description>Path; seekable stream; non-seekable stream</description></listheader>
/// <item>
/// <term><see cref="SourceAccess.KeepOpen"/></term>
/// <description>
/// The file is opened with <see cref="FileShare.Read"/> and kept open, so that other handles can read it but not write or delete it;
/// a seekable stream is read where it is and must stay open and unchanged until the source is disposed; a non-seekable stream is
/// spooled to a temporary file, or into memory when the store allows no temporary files, and reported as PS0551.
/// </description>
/// </item>
/// <item>
/// <term><see cref="SourceAccess.CopyToTemp"/></term>
/// <description>
/// The content is copied to a temporary file of the blob store and reported as PS0550 with its size, and the original is released
/// before the method returns; without <see cref="BlobStoreOptions.AllowTemporaryFiles"/> the call fails with PS0552.
/// </description>
/// </item>
/// <item>
/// <term><see cref="SourceAccess.LoadIntoMemory"/></term>
/// <description>
/// The content is read into memory within <see cref="BlobStoreOptions.MaxInMemoryBytes"/> and the original is released before the
/// method returns; content that does not fit fails with <c>ResourceLimitExceededException</c> (PS0511).
/// </description>
/// </item>
/// </list>
/// <para>
/// A stream of the caller is never disposed, by any mode and on any path, including a failure while it is read; the stream is read
/// from its current position, which is offset zero of the source. When opening fails nothing stays behind: the original is released
/// and a partial copy is deleted. The caller disposes the returned source (the presentation does when it takes it over), and
/// disposes the blob store separately, because the blobs outlive the source.
/// </para>
/// <para>
/// Reading a source is bounded by the budget and the checkpoints of the operation (<c>MaxInputBytes</c>, spooling limits) in
/// T05.05.02 and guarded against changes in T05.05.03; this class stays the one place that decides what is held, and how.
/// </para>
/// </remarks>
internal static class SourceOpener
{
    /// <summary>Opens the file at <paramref name="path"/> as the source of a document.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The load options; <see cref="LoadOptions.SourceAccess"/> selects the mode.</param>
    /// <param name="store">The blob store of the presentation; it provides the budget, the temporary files and the reporter.</param>
    /// <param name="cancellationToken">A token that cancels the copy of the file; a partial copy is deleted.</param>
    /// <returns>The source; the caller disposes it.</returns>
    /// <inheritdoc cref="Open(string, SourceAccess, BlobStore, CancellationToken)" path="/exception"/>
    internal static DocumentSource Open(string path, LoadOptions options, BlobStore store, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Open(path, options.SourceAccess, store, cancellationToken);
    }

    /// <summary>Opens a stream as the source of a document.</summary>
    /// <param name="stream">The readable stream, taken from its current position to its end; it is not disposed.</param>
    /// <param name="options">The load options; <see cref="LoadOptions.SourceAccess"/> selects the mode.</param>
    /// <param name="store">The blob store of the presentation; it provides the budget, the temporary files and the reporter.</param>
    /// <param name="cancellationToken">A token that cancels the copy of the stream; a partial copy is deleted.</param>
    /// <returns>The source; the caller disposes it.</returns>
    /// <inheritdoc cref="Open(Stream, SourceAccess, BlobStore, CancellationToken)" path="/exception"/>
    internal static DocumentSource Open(Stream stream, LoadOptions options, BlobStore store, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Open(stream, options.SourceAccess, store, cancellationToken);
    }

    /// <summary>Opens the file at <paramref name="path"/> as the source of a document.</summary>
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
    /// <exception cref="PowerSharpException">PS0552: <see cref="SourceAccess.CopyToTemp"/> was requested but the store allows no temporary files.</exception>
    internal static DocumentSource Open(string path, SourceAccess access, BlobStore store, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(store);
        ObjectDisposedException.ThrowIf(store.IsDisposed, store);
        cancellationToken.ThrowIfCancellationRequested();
        var package = PackageSource.Open(path, access, store, cancellationToken);
        return new DocumentSource(package, store, access, Path.GetFileName(path));
    }

    /// <summary>Opens a stream as the source of a document.</summary>
    /// <param name="stream">The readable stream, taken from its current position to its end; it is not disposed.</param>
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
    /// PS0552: the stream must be copied or spooled to a temporary file, but the store allows none and the memory budget is too small.
    /// </exception>
    internal static DocumentSource Open(Stream stream, SourceAccess access, BlobStore store, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(store);
        ObjectDisposedException.ThrowIf(store.IsDisposed, store);
        cancellationToken.ThrowIfCancellationRequested();
        var package = PackageSource.Open(stream, access, store, cancellationToken);
        return new DocumentSource(package, store, access, fileName: null);
    }
}
