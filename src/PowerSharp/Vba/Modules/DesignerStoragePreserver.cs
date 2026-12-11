// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba.Modules;

/// <summary>
/// One entry of a preserved designer storage: a storage with its children, or a stream with its bytes, together with the metadata
/// that the compound file keeps for it (the class identifier, the state bits and the two times; [MS-CFB] 2.6.1).
/// </summary>
/// <remarks>
/// The entry is a copy that owns its bytes, so it stays valid after the compound file it was read from is disposed. It is immutable
/// once <see cref="DesignerStoragePreserver.Preserve"/> has built it; the bytes of a stream must not be changed.
/// </remarks>
internal sealed class VbaDesignerEntry
{
    private static readonly IReadOnlyList<VbaDesignerEntry> s_noChildren = [];

    private readonly List<VbaDesignerEntry>? _children;

    private VbaDesignerEntry(CfbEntry source, byte[]? content, List<VbaDesignerEntry>? children)
    {
        Name = source.Name;
        ClassId = source.ClassId;
        StateBits = source.StateBits;
        CreationTimeUtc = source.CreationTimeUtc;
        ModifiedTimeUtc = source.ModifiedTimeUtc;
        Content = content;
        _children = children;
    }

    /// <summary>Gets the name of the entry exactly as stored, including a leading control character such as the U+0003 of <c>\u0003VBFrame</c>.</summary>
    internal string Name { get; }

    /// <summary>Gets the class identifier of the entry; <see cref="Guid.Empty"/> when it has none.</summary>
    internal Guid ClassId { get; }

    /// <summary>Gets the user-defined state bits of the entry.</summary>
    internal uint StateBits { get; }

    /// <summary>Gets the creation time in UTC, or <see langword="null"/> when it is not set.</summary>
    internal DateTime? CreationTimeUtc { get; }

    /// <summary>Gets the modification time in UTC, or <see langword="null"/> when it is not set.</summary>
    internal DateTime? ModifiedTimeUtc { get; }

    /// <summary>Gets a value indicating whether the entry is a storage; otherwise it is a stream.</summary>
    internal bool IsStorage => _children is not null;

    /// <summary>Gets the bytes of a stream, or <see langword="null"/> for a storage. The bytes must not be modified.</summary>
    internal byte[]? Content { get; }

    /// <summary>Gets the entries of a storage in the name order of the compound file; empty for a stream.</summary>
    internal IReadOnlyList<VbaDesignerEntry> Children => _children ?? s_noChildren;

    /// <summary>Copies a storage without its children, which the caller adds.</summary>
    internal static VbaDesignerEntry ForStorage(CfbStorage source)
    {
        return new VbaDesignerEntry(source, null, []);
    }

    /// <summary>Copies a stream with its bytes.</summary>
    internal static VbaDesignerEntry ForStream(CfbStreamEntry source, byte[] content)
    {
        return new VbaDesignerEntry(source, content, null);
    }

    /// <summary>Adds a child to a storage.</summary>
    internal void AddChild(VbaDesignerEntry child)
    {
        _children!.Add(child);
    }
}

/// <summary>
/// The storage of a <c>UserForm</c> that belongs to a designer module: the whole subtree of the compound file below the form's
/// storage, with its <c>\u0003VBFrame</c>, <c>f</c> and <c>o</c> streams, the streams of the embedded controls and the nested
/// storages, kept as it was read so that it can be re-emitted unchanged (FR-VBA-044, SR-VBA-009).
/// </summary>
/// <remarks>
/// <para>
/// Nothing in the subtree is parsed. The storage is a copy that owns its bytes, so it survives the disposal of the compound file it
/// came from. <see cref="DesignerStoragePreserver.Emit"/> adds it to a compound file again.
/// </para>
/// <para>
/// The storage sits at the root of the project's compound file, so the project storage also lists it among its preserved entries
/// (FR-VBA-005). The writer emits it once, through the designer module, and leaves the entry of the same name in
/// <see cref="VbaProjectStorage.PreservedEntries"/> out.
/// </para>
/// </remarks>
internal sealed class VbaDesignerStorage
{
    internal VbaDesignerStorage(VbaDesignerEntry root, long contentBytes, int entryCount)
    {
        Root = root;
        ContentBytes = contentBytes;
        EntryCount = entryCount;
    }

    /// <summary>Gets the storage entry, whose children are the streams and storages of the form.</summary>
    internal VbaDesignerEntry Root { get; }

    /// <summary>Gets the name of the storage in the project's compound file (the form's name).</summary>
    internal string Name => Root.Name;

    /// <summary>Gets the total length of all streams in the subtree, in bytes.</summary>
    internal long ContentBytes { get; }

    /// <summary>Gets the number of entries in the subtree, the storage itself included.</summary>
    internal int EntryCount { get; }
}

/// <summary>
/// Preserves the designer storage of a <c>UserForm</c> module and re-emits it unchanged (FR-VBA-044, FR-VBA-005, SR-VBA-009;
/// [MS-OVBA] 2.2.10 and [MS-CFB]).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Preserve"/> walks the subtree below a storage of the compound file and copies it: every storage with its class
/// identifier, state bits and times, and every stream with its bytes. <see cref="Emit"/> builds the same subtree below a storage of
/// another compound file. The compound file writer lays the sectors out deterministically from the tree, so the entries come out with the
/// same names, metadata and content, and re-reading the written file gives back the same subtree.
/// </para>
/// <para>
/// The sum of the stream lengths is bounded by <see cref="MaxDesignerStorageBytes"/> (FR-VBA-180); each stream's length is checked
/// against what is left of that budget before its bytes are allocated (FR-VBA-181). The depth of the subtree does not use the call stack.
/// A project that has more entries than <c>MaxCfbDirectoryEntries</c> never opens, so the entry count needs no bound of its own.
/// </para>
/// <para>
/// Metadata that <see cref="DateTime"/> cannot represent (a time after the year 30827) reads as not set through the public members of
/// the compound file types and is re-emitted as zero; no producer writes such a time.
/// </para>
/// </remarks>
internal static class DesignerStoragePreserver
{
    /// <summary>The most bytes the streams of one designer storage may have (FR-VBA-180: 64 MiB). T33.10.01 moves the bound into the VBA limits.</summary>
    internal const long MaxDesignerStorageBytes = 64L * 1024 * 1024;

    /// <summary>The name of the limit of <see cref="MaxDesignerStorageBytes"/> in a limit failure.</summary>
    internal const string DesignerStorageLimitName = "MaxVbaDesignerStorageBytes";

    /// <summary>
    /// Copies the subtree below <paramref name="source"/>, the storage of a form, so that it can be re-emitted unchanged.
    /// </summary>
    /// <param name="source">The designer storage of the opened project.</param>
    /// <param name="scope">The operation scope, for the limit, the diagnostics and the cancellation.</param>
    /// <param name="partName">The name of the storage for diagnostics, such as <c>UserForm1</c>.</param>
    /// <param name="maxBytes">The most stream bytes accepted, <see cref="MaxDesignerStorageBytes"/> by default.</param>
    /// <returns>The preserved storage.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="scope"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is not positive or is above <see cref="MaxDesignerStorageBytes"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The streams have more bytes than <paramref name="maxBytes"/> (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">The sector chain of a stream is not valid (PS0671).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static VbaDesignerStorage Preserve(
        CfbStorage source,
        OperationScope scope,
        string partName,
        long maxBytes = MaxDesignerStorageBytes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxBytes, MaxDesignerStorageBytes);

        var root = VbaDesignerEntry.ForStorage(source);
        var pending = new Stack<(CfbStorage Source, VbaDesignerEntry Target)>();
        pending.Push((source, root));
        long total = 0;
        int entryCount = 1;
        while (pending.Count > 0)
        {
            (CfbStorage parent, VbaDesignerEntry target) = pending.Pop();
            foreach (CfbEntry entry in parent.Entries)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                entryCount++;
                if (entry is CfbStorage storage)
                {
                    var copy = VbaDesignerEntry.ForStorage(storage);
                    target.AddChild(copy);
                    pending.Push((storage, copy));
                    continue;
                }

                var stream = (CfbStreamEntry)entry;
                byte[] content = ReadStream(stream, total, maxBytes, scope, partName);
                total += content.Length;
                target.AddChild(VbaDesignerEntry.ForStream(stream, content));
            }
        }

        return new VbaDesignerStorage(root, total, entryCount);
    }

    /// <summary>
    /// Adds the preserved storage, with everything below it, to <paramref name="parent"/> under its own name, with the metadata and bytes
    /// it was read with.
    /// </summary>
    /// <param name="designer">The preserved storage.</param>
    /// <param name="parent">The storage of the compound file that receives it, normally the root of the project.</param>
    /// <returns>The storage that was added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="designer"/> or <paramref name="parent"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="parent"/> already has an entry of that name, or an entry has a name that a compound file cannot hold (the name of an entry that was read from a damaged file).</exception>
    /// <exception cref="ObjectDisposedException">The compound file of <paramref name="parent"/> was disposed.</exception>
    internal static CfbStorage Emit(VbaDesignerStorage designer, CfbStorage parent)
    {
        ArgumentNullException.ThrowIfNull(designer);
        ArgumentNullException.ThrowIfNull(parent);

        CfbStorage added = AddStorage(parent, designer.Root);
        var pending = new Stack<(VbaDesignerEntry Source, CfbStorage Target)>();
        pending.Push((designer.Root, added));
        while (pending.Count > 0)
        {
            (VbaDesignerEntry source, CfbStorage target) = pending.Pop();
            foreach (VbaDesignerEntry child in source.Children)
            {
                if (child.IsStorage)
                {
                    pending.Push((child, AddStorage(target, child)));
                }
                else
                {
                    RequireFree(target, child.Name);
                    CfbStreamEntry stream;
                    try
                    {
                        stream = target.AddStream(child.Name);
                    }
                    catch (ArgumentException exception)
                    {
                        throw Unwritable(child.Name, exception);
                    }

                    Copy(child, stream);
                    stream.SetContent(new BytesSource(child.Content!));
                }
            }
        }

        return added;
    }

    private static byte[] ReadStream(CfbStreamEntry stream, long total, long maxBytes, OperationScope scope, string partName)
    {
        long length = stream.Length;
        if (length > maxBytes - total)
        {
            scope.Diagnostics.ThrowLimitExceeded(
                new LimitId(DesignerStorageLimitName),
                maxBytes,
                total + length,
                new DiagnosticLocation(PartName: partName, RecordPath: stream.Name));
        }

        // length is at most maxBytes, which is at most 64 MiB, so the array is sized from a checked value (FR-VBA-181).
        byte[] content = new byte[(int)length];
        using Stream input = stream.OpenRead();
        input.ReadExactly(content);
        return content;
    }

    private static CfbStorage AddStorage(CfbStorage parent, VbaDesignerEntry entry)
    {
        RequireFree(parent, entry.Name);
        CfbStorage storage;
        try
        {
            storage = parent.AddStorage(entry.Name);
        }
        catch (ArgumentException exception)
        {
            throw Unwritable(entry.Name, exception);
        }

        Copy(entry, storage);
        return storage;
    }

    private static void RequireFree(CfbStorage parent, string name)
    {
        if (parent.GetStorage(name) is not null || parent.GetStream(name) is not null)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The storage already has an entry named '{name}', so the designer storage cannot be added."));
        }
    }

    private static InvalidOperationException Unwritable(string name, ArgumentException inner)
    {
        return new InvalidOperationException(
            string.Create(CultureInfo.InvariantCulture, $"The designer storage has an entry whose name '{name}' a compound file cannot hold."),
            inner);
    }

    private static void Copy(VbaDesignerEntry source, CfbEntry target)
    {
        target.ClassId = source.ClassId;
        target.StateBits = source.StateBits;
        target.CreationTimeUtc = source.CreationTimeUtc;
        target.ModifiedTimeUtc = source.ModifiedTimeUtc;
    }

    // The bytes of a preserved stream as a blob source, so that adding the stream to a compound file does not copy them again.
    private sealed class BytesSource : IBlobSource
    {
        private readonly byte[] _bytes;

        internal BytesSource(byte[] bytes)
        {
            _bytes = bytes;
        }

        public long Length => _bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(_bytes, writable: false);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = _bytes;
            return true;
        }
    }
}
