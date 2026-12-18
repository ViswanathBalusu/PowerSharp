// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx;

/// <summary>Where the bytes of a part lie in the package file: a byte range of the source that the blob store reads on demand.</summary>
/// <param name="Offset">The position of the first byte of the content in the source.</param>
/// <param name="Length">The number of bytes of the content.</param>
internal readonly record struct PartRange(long Offset, long Length);

/// <summary>
/// The parts of a package whose content is stored as it is in the package file, with the position of their bytes (spec 21 section 6.1, FR-PPTX-028): the
/// ranges that <see cref="BinaryPartRegistrar"/> hands to the blob store, so that a media file, an OLE object or a font takes no memory until it is read.
/// </summary>
/// <remarks>
/// <para>
/// A part has a range when its ZIP item is stored without compression and can be read: a compressed item has no bytes of its own in the file, so its
/// content cannot be a range of the source. <see cref="FromZip"/> takes the ranges from the central directory and the local headers, which holds no
/// payload byte. The names are those that the package layer gives to the items (<see cref="PartName.TryFromZipItemName"/>); when two items have one part
/// name the first is used, as the package does.
/// </para>
/// </remarks>
internal sealed class PackagePartRanges
{
    private readonly Dictionary<PartName, PartRange> _ranges;

    private PackagePartRanges(Dictionary<PartName, PartRange> ranges, Func<Stream> openSource)
    {
        _ranges = ranges;
        OpenSource = openSource;
    }

    /// <summary>Gets the factory that opens a new readable, seekable stream over the whole package file; the blob store calls it for every read of a range.</summary>
    public Func<Stream> OpenSource { get; }

    /// <summary>Gets the number of parts that have a range.</summary>
    public int Count => _ranges.Count;

    /// <summary>Lists the parts of a ZIP archive whose items are stored without compression.</summary>
    /// <param name="reader">The reader of the archive, opened on the same bytes as the package; it is only read here.</param>
    /// <param name="openSource">
    /// Opens a new readable, seekable stream over the whole archive, with offset zero at the position that <paramref name="reader"/> was opened at
    /// (<see cref="PackageSource.OpenRead"/> or <c>DocumentSource.OpenRead</c>). It must be safe to call from several threads and must stay valid as long as
    /// the blobs are used.
    /// </param>
    /// <returns>The ranges.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static PackagePartRanges FromZip(ZipPackageReader reader, Func<Stream> openSource)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(openSource);
        var ranges = new Dictionary<PartName, PartRange>();
        foreach (ZipPackageEntry entry in reader.Entries)
        {
            if (entry.IsFolder
                || !entry.IsReadable
                || entry.Method != 0
                || entry.CompressedSize != entry.UncompressedSize
                || entry.DataOffset < 0
                || !PartName.TryFromZipItemName(entry.Name, out PartName name, out _))
            {
                continue;
            }

            ranges.TryAdd(name, new PartRange(entry.DataOffset, entry.UncompressedSize));
        }

        return new PackagePartRanges(ranges, openSource);
    }

    /// <summary>Finds the range of a part.</summary>
    /// <param name="name">The part name.</param>
    /// <param name="range">The range, or <c>default</c> when the part has none.</param>
    /// <returns><see langword="true"/> when the part is stored as it is.</returns>
    public bool TryGetRange(PartName name, out PartRange range)
    {
        return _ranges.TryGetValue(name, out range);
    }
}

/// <summary>
/// A binary part of a package that the loader registered (FR-PPTX-028): a media file, OLE data, an embedded package, a font, a VBA project, printer
/// settings or any other part whose row of the part table is binary. Registering reads none of its bytes; <see cref="BinaryPartRegistrar.GetBlobId"/>
/// puts the content in the blob store when something needs its id.
/// </summary>
internal sealed class RegisteredBinaryPart
{
    private readonly Lock _gate = new();
    private BlobId _blobId;
    private int _resolved;

    internal RegisteredBinaryPart(DispatchedPart dispatched, PartRange? range)
    {
        Dispatched = dispatched;
        Range = range;
    }

    /// <summary>Gets the dispatched part.</summary>
    public DispatchedPart Dispatched { get; }

    /// <summary>Gets the part of the package.</summary>
    public OpcPart Part => Dispatched.Node.Part;

    /// <summary>Gets the name of the part.</summary>
    public PartName Name => Dispatched.Node.Name;

    /// <summary>Gets the kind of the part.</summary>
    public PartKind Kind => Dispatched.Kind;

    /// <summary>Gets the content type of the part as the package declares it.</summary>
    public string ContentType => Part.ContentType;

    /// <summary>Gets the size of the content in bytes as the package declares it, or <see langword="null"/> when the package does not know it.</summary>
    public long? Length => Part.Length;

    /// <summary>
    /// Gets where the bytes of the part lie in the package file, or <see langword="null"/> when they do not lie there as they are (a compressed item) or no
    /// package ranges were given. A part with a range is stored in the blob store as a range of the source and takes no memory.
    /// </summary>
    public PartRange? Range { get; }

    /// <summary>Gets a value indicating whether the content is in the blob store and <see cref="BlobId"/> is its id.</summary>
    public bool IsResolved => Volatile.Read(ref _resolved) != 0;

    /// <summary>Gets the id of the content in the blob store: its SHA-256 digest, or <c>default</c> until <see cref="BinaryPartRegistrar.GetBlobId"/> made it.</summary>
    public BlobId BlobId => IsResolved ? _blobId : default;

    internal Lock Gate => _gate;

    // The id is written before the flag, and the flag is read before the id, so a reader that sees the flag sees the id.
    internal void Complete(BlobId id)
    {
        _blobId = id;
        Volatile.Write(ref _resolved, 1);
    }
}

/// <summary>
/// Registers the binary parts of a package for the blob store without reading them (spec 21 section 6.1 step 4, FR-PPTX-028, NFR-ARC-002): every dispatched
/// part whose row of the part table is binary becomes a <see cref="RegisteredBinaryPart"/>, which knows its name, kind, declared size and, for an item that is
/// stored as it is, the range of the package file that holds its bytes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Registering reads nothing.</b> <see cref="Register"/> looks at the part table and at what the central directory declares; it opens no part and puts
/// nothing in the blob store, so a load that registers its media keeps <see cref="BlobStoreMetrics.TotalBytesRead"/> of the store at zero, reads no byte of
/// any payload from the package, and allocates nothing for it. The parts are listed in the order in which they were given, which is the order of the part
/// graph. Parts that are not binary (the XML parts, and the row "any other part", which the preservation story keeps as read) are not registered.
/// </para>
/// <para>
/// <b>The id is made on first use.</b> A blob id is the SHA-256 digest of the content, and a ZIP archive stores only a CRC-32, so the id of a part cannot be
/// known without reading it. <see cref="GetBlobId"/> makes it on the first request, as the registry of the OpenDocument reader does: it reads the content once
/// through the checked entry stream (CRC-32, size and limits apply), and then registers the part in the blob store. A part with a range becomes a package-range
/// blob, <see cref="BlobBackingKind.PackageRange"/>, that the store reads from the package file when somebody opens it and that takes no memory; a part
/// without one, or whose declared size is not the size of its content, is copied into the store (in memory within the budget, then in a temporary file when that
/// is allowed). Parts with the same content get the same id, whatever their names. The call needs the package to be open and its operation to be running, and
/// is thread-safe: concurrent calls for one part register it once.
/// </para>
/// </remarks>
internal sealed class BinaryPartRegistrar
{
    private const int HashBufferSize = 81_920;

    private readonly BlobStore _blobs;
    private readonly OperationScope _scope;
    private readonly PackagePartRanges? _ranges;
    private readonly Lock _gate = new();
    private readonly Dictionary<PartName, RegisteredBinaryPart> _byName = [];
    private readonly List<RegisteredBinaryPart> _parts = [];
    private int _resolvedCount;

    /// <summary>Initializes a registrar for one load.</summary>
    /// <param name="blobs">The blob store of the presentation.</param>
    /// <param name="scope">The operation of the load.</param>
    /// <param name="ranges">The stored items of the package file, or <see langword="null"/> to copy every part into the store when its id is asked for.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blobs"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public BinaryPartRegistrar(BlobStore blobs, OperationScope scope, PackagePartRanges? ranges = null)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);
        _blobs = blobs;
        _scope = scope;
        _ranges = ranges;
    }

    /// <summary>Gets the registered parts in the order in which they were registered.</summary>
    public ImmutableArray<RegisteredBinaryPart> Parts
    {
        get
        {
            lock (_gate)
            {
                return [.. _parts];
            }
        }
    }

    /// <summary>Gets the number of registered parts whose content is in the blob store.</summary>
    public int ResolvedCount => Volatile.Read(ref _resolvedCount);

    /// <summary>Tells whether a dispatched part is a binary part: its row of the part table says so (<see cref="PartPayload.Binary"/>).</summary>
    /// <param name="part">The dispatched part.</param>
    /// <returns><see langword="true"/> for a binary part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public static bool IsBinary(DispatchedPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return part.Row.Payload == PartPayload.Binary;
    }

    /// <summary>Registers the binary parts of a list without reading them.</summary>
    /// <param name="parts">The dispatched parts, for example the result of <see cref="PartDispatcher.DispatchAll"/>.</param>
    /// <returns>The registered parts of the list, in its order; a part that was registered before gives its first registration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public ImmutableArray<RegisteredBinaryPart> Register(IEnumerable<DispatchedPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        CancellationCheckpoint checkpoint = _scope.CreateCheckpoint();
        ImmutableArray<RegisteredBinaryPart>.Builder registered = ImmutableArray.CreateBuilder<RegisteredBinaryPart>();
        foreach (DispatchedPart part in parts)
        {
            checkpoint.Tick();
            if (IsBinary(part))
            {
                registered.Add(RegisterOne(part));
            }
        }

        return registered.ToImmutable();
    }

    /// <summary>Finds a registered part.</summary>
    /// <param name="name">The part name.</param>
    /// <param name="part">The registration, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the part was registered.</returns>
    public bool TryGet(PartName name, out RegisteredBinaryPart? part)
    {
        lock (_gate)
        {
            return _byName.TryGetValue(name, out part);
        }
    }

    /// <summary>
    /// Gives the id of a part in the blob store, registering its content first when that did not happen yet: this is the only place that reads the content of a
    /// binary part (see the remarks of the type).
    /// </summary>
    /// <param name="part">A part that this registrar registered.</param>
    /// <returns>The SHA-256 id of the content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="part"/> was registered by another registrar.</exception>
    /// <exception cref="ObjectDisposedException">The package, its operation or the blob store was disposed.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The item cannot be decompressed (PS0610).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The content exceeds a limit of the operation or does not fit the store (PS0511).</exception>
    public BlobId GetBlobId(RegisteredBinaryPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        lock (_gate)
        {
            if (!_byName.TryGetValue(part.Name, out RegisteredBinaryPart? own) || !ReferenceEquals(own, part))
            {
                throw new ArgumentException("The part was not registered by this registrar.", nameof(part));
            }
        }

        if (part.IsResolved)
        {
            return part.BlobId;
        }

        lock (part.Gate)
        {
            if (part.IsResolved)
            {
                return part.BlobId;
            }

            _scope.Cancellation.ThrowIfCancellationRequested();
            BlobId id = part.Range is { } range && !part.Part.IsModified ? StoreRange(part.Part, range) : StoreCopy(part.Part);
            part.Complete(id);
            Interlocked.Increment(ref _resolvedCount);
            return id;
        }
    }

    private RegisteredBinaryPart RegisterOne(DispatchedPart dispatched)
    {
        lock (_gate)
        {
            if (_byName.TryGetValue(dispatched.Node.Name, out RegisteredBinaryPart? existing))
            {
                return existing;
            }

            PartRange? range = null;
            if (_ranges is not null && _ranges.TryGetRange(dispatched.Node.Name, out PartRange found))
            {
                range = found;
            }

            var registered = new RegisteredBinaryPart(dispatched, range);
            _byName.Add(dispatched.Node.Name, registered);
            _parts.Add(registered);
            return registered;
        }
    }

    // The content is the bytes of the package file from the offset on. It is hashed through the checked entry stream (CRC-32, size and limits apply), and the
    // blob store then keeps the range and reads it only when somebody asks for it. A part whose content is not as long as the range says is copied instead.
    private BlobId StoreRange(OpcPart part, PartRange range)
    {
        BlobId id;
        long length;
        using (Stream content = part.OpenRead())
        {
            id = Hash(content, _scope.Cancellation, out length);
        }

        if (length != range.Length)
        {
            return StoreCopy(part);
        }

        return _blobs.AddRange(id, _ranges!.OpenSource, range.Offset, range.Length);
    }

    private BlobId StoreCopy(OpcPart part)
    {
        using Stream content = part.OpenRead();
        return _blobs.Add(content, _scope.Cancellation);
    }

    private static BlobId Hash(Stream content, CancellationToken cancellationToken, out long length)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(HashBufferSize);
        try
        {
            length = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int read = content.Read(buffer, 0, buffer.Length);
                if (read <= 0)
                {
                    break;
                }

                hash.AppendData(buffer, 0, read);
                length += read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return new BlobId(hash.GetHashAndReset());
    }
}
