// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Cfb;

/// <summary>The version of a compound file ([MS-CFB] section 2.2): 3 has 512-byte sectors, 4 has 4,096-byte sectors.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum CfbVersion
{
    /// <summary>Major version 3, 512-byte sectors; the default for new files.</summary>
    V3 = 3,

    /// <summary>Major version 4, 4,096-byte sectors.</summary>
    V4 = 4,
}

/// <summary>
/// A compound file (Compound File Binary, [MS-CFB]): the container of PowerPoint 97 to 2003 presentations, encrypted OOXML packages,
/// OLE objects and VBA projects. It is a tree of storages and streams below <see cref="Root"/> that is read from a seekable stream
/// or built from nothing (spec 06 sections 3.5 and 6.10, FR-PKG-330 to FR-PKG-342, FR-PKG-364 and FR-PKG-367).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Open"/> reads the header, the FAT and the directory (the first of which bounds every sector chain, FR-PKG-332), builds
/// the tree of entries and returns. The content of the streams is read later and lazily, sector by sector, when a stream is asked for
/// (<see cref="CfbStreamEntry.OpenRead"/>): opening a file with a large stream reads none of it. The tolerated damage of
/// FR-PKG-330 to FR-PKG-342 is reported to the scope's diagnostics with PS0670 to PS0675; what cannot be read fails with
/// <c>CorruptDocumentException</c> and PS0671, and the limits <c>MaxCfbDirectoryEntries</c> and <c>MaxCfbStreamBytes</c> apply.
/// </para>
/// <para>
/// The file does not own the stream it was opened from: it never closes it, and the stream must stay open, unchanged and used by
/// nobody else for as long as the file or a stream read from it is used. The compound file starts at position 0 of the stream. The
/// scope is kept for the limits, cancellation and diagnostics of the lazy reads, so it must outlive them. <see cref="Dispose"/> ends
/// the use of the file: afterwards the members that read or change it throw <see cref="ObjectDisposedException"/>. The tree can be
/// changed freely (<see cref="CfbStorage.AddStream"/>, <see cref="CfbStorage.Remove"/>, <see cref="CfbStreamEntry.SetContent(ReadOnlyMemory{byte})"/>);
/// the changes live in memory until the writer saves them.
/// </para>
/// </remarks>
public sealed class CompoundFile : IDisposable
{
    internal const string RootName = "Root Entry";

    private readonly CfbStreamReader? _reader;
    private readonly Stream? _source;
    private readonly CfbStorage _root;
    private volatile bool _disposed;

    private CompoundFile(CfbVersion version, CfbStreamReader? reader, Stream? source, string rootName)
    {
        Version = version;
        _reader = reader;
        _source = source;
        _root = new CfbStorage(this, rootName);
    }

    /// <summary>Gets the version of the file: that of the opened file, or the one that <see cref="Create"/> was given.</summary>
    public CfbVersion Version { get; }

    /// <summary>Gets the root storage; its name is the stored name of the root entry, <c>Root Entry</c> in a file that PowerSharp creates.</summary>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    public CfbStorage Root
    {
        get
        {
            ThrowIfDisposed();
            return _root;
        }
    }

    /// <summary>Reads a compound file: its header, FAT, directory and tree. The streams are not read.</summary>
    /// <param name="seekableSource">A readable, seekable stream that holds the file from position 0. The file does not dispose it.</param>
    /// <param name="scope">The operation scope: diagnostics, limits and cancellation, here and for the later reads of streams.</param>
    /// <returns>The file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The file is not a compound file that can be read (PS0671).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The directory has more entries than <c>MaxCfbDirectoryEntries</c> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static CompoundFile Open(Stream seekableSource, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();

        var sectors = CfbSectorReader.Open(seekableSource, scope.Diagnostics);
        var fat = CfbFat.Read(sectors, scope.Diagnostics);
        CfbDirectoryEntry rootEntry = CfbDirectoryReader.Read(sectors, fat, scope);
        var reader = new CfbStreamReader(sectors, fat, rootEntry, scope);
        var file = new CompoundFile(sectors.Header.IsVersion4 ? CfbVersion.V4 : CfbVersion.V3, reader, seekableSource, rootEntry.Name);
        file._root.CopyMetadata(rootEntry);
        file.BuildTree(rootEntry, scope);
        return file;
    }

    /// <summary>Creates an empty compound file in memory: a root storage without entries.</summary>
    /// <param name="version">The version the file is written in unless the writer's options say otherwise.</param>
    /// <returns>The file.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not a defined version.</exception>
    public static CompoundFile Create(CfbVersion version = CfbVersion.V3)
    {
        if (version is not (CfbVersion.V3 or CfbVersion.V4))
        {
            throw new ArgumentOutOfRangeException(nameof(version), version, "The version of a compound file is 3 or 4.");
        }

        return new CompoundFile(version, null, null, RootName);
    }

    /// <summary>
    /// Writes the file: its tree, the metadata of its entries and the content of its streams, as a deterministic compound file
    /// (spec 06 sections 3.5 and 4.15, FR-PKG-360 to FR-PKG-366).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Equal trees with equal content give byte-identical files: the directory is numbered breadth first in name order, the siblings
    /// of each storage form a balanced red-black tree, and the sectors follow in a fixed order (header, FAT, DIFAT, directory, mini FAT,
    /// mini stream, then the streams of 4,096 bytes or more in directory order) with zeros in every byte that carries nothing. Class
    /// identifiers, state bits and times are written as the entries hold them: zero unless they were set or read from a file, so a file
    /// that is opened and saved keeps them (FR-PKG-367). The sector layout of an opened file is not kept.
    /// </para>
    /// <para>
    /// The output is written from its current position to the end of the file and is never sought. The content of the streams is
    /// copied from their sources, the opened file or blob stores, through a small buffer, so it must still be readable; the file cannot
    /// be saved to the stream it was opened from. Names, <c>MaxCfbDirectoryEntries</c> and <c>MaxCfbStreamBytes</c> (for each stream
    /// and for the mini stream) are checked before anything is written. A file that does not fit version 3 (2 GB) is written as
    /// version 4 and PS0676 is reported. If writing fails part of the way, the output holds a partial file.
    /// </para>
    /// </remarks>
    /// <param name="output">A writable stream; the file does not dispose it.</param>
    /// <param name="options">The options: the version to write.</param>
    /// <param name="scope">The operation scope: diagnostics, limits and cancellation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> cannot be written or is the stream the file was opened from, or the options name a version that is
    /// not defined.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    /// <exception cref="InvalidOperationException">An entry read from a file has a name that a compound file cannot hold (FR-PKG-364).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The file has more entries than <c>MaxCfbDirectoryEntries</c>, or a stream or the mini stream is larger than <c>MaxCfbStreamBytes</c> (PS0511).
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">
    /// A stream of the opened file cannot be read (PS0671), or the content of a stream changed its length while it was written (PS0553).
    /// </exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public void Save(Stream output, CfbWriteOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ThrowIfDisposed();
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream cannot be written.", nameof(output));
        }

        if (ReferenceEquals(output, _source))
        {
            throw new ArgumentException("A compound file cannot be saved to the stream it was opened from, which it still reads.", nameof(output));
        }

        if (options.Version is { } version && version is not (CfbVersion.V3 or CfbVersion.V4))
        {
            throw new ArgumentException("The version of a compound file is 3 or 4.", nameof(options));
        }

        scope.Cancellation.ThrowIfCancellationRequested();
        CfbWriter.Write(this, output, options, scope);
    }

    /// <summary>Ends the use of the file. The stream it was opened from stays open and belongs to its owner.</summary>
    public void Dispose()
    {
        _disposed = true;
    }

    internal void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    // The content of a stream of the opened file, found lazily.
    internal IBlobSource OpenFileStream(CfbDirectoryEntry entry)
    {
        ThrowIfDisposed();
        CfbStreamReader reader = _reader ?? throw new InvalidOperationException("A file that was created has no source to read streams from.");
        return reader.Open(entry);
    }

    // The tree is built in order of discovery with an explicit stack, so that a file with a deeply nested directory cannot exhaust the call
    // stack; every directory entry becomes one object, and the directory reader bounded their number by MaxCfbDirectoryEntries.
    private void BuildTree(CfbDirectoryEntry rootEntry, OperationScope scope)
    {
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint();
        var pending = new Stack<(CfbDirectoryEntry Source, CfbStorage Target)>();
        pending.Push((rootEntry, _root));
        while (pending.Count > 0)
        {
            (CfbDirectoryEntry source, CfbStorage target) = pending.Pop();
            ImmutableArray<CfbDirectoryEntry> children = source.Children;
            var entries = new CfbEntry[children.Length];
            for (int index = 0; index < entries.Length; index++)
            {
                checkpoint.Tick();
                CfbDirectoryEntry child = children[index];
                if (child.IsStorage)
                {
                    var storage = new CfbStorage(this, child.Name);
                    storage.CopyMetadata(child);
                    entries[index] = storage;
                    pending.Push((child, storage));
                }
                else
                {
                    entries[index] = new CfbStreamEntry(this, child);
                }
            }

            target.SetLoadedEntries(ImmutableCollectionsMarshal.AsImmutableArray(entries));
        }
    }
}
