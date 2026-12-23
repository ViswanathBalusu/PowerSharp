// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Security;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>The kinds of cross-reference entry (ISO 32000-2 sections 7.5.4 and 7.5.8.3): free, in use at an offset, or compressed in an object stream.</summary>
internal enum PdfXrefEntryKind : byte
{
    /// <summary>The object is free or not listed (type 0); a reference to it reads as null.</summary>
    Free = 0,

    /// <summary>The object is stored at an offset of the file (type 1).</summary>
    InUse,

    /// <summary>The object is stored in an object stream (type 2, section 7.5.7); its generation is implicitly zero.</summary>
    Compressed,
}

/// <summary>
/// One entry of the cross-reference information of a document, as the cross-reference reader (spec 31 FR-IMP-040 to FR-IMP-045) or the repair scan
/// (FR-IMP-050) supplies it to the <see cref="PdfObjectStore"/>. The default value is a free entry.
/// </summary>
internal readonly record struct PdfXrefEntry
{
    private PdfXrefEntry(PdfXrefEntryKind kind, long offset, int generation, int streamObjectNumber, int index)
    {
        Kind = kind;
        Offset = offset;
        Generation = generation;
        StreamObjectNumber = streamObjectNumber;
        Index = index;
    }

    /// <summary>Gets a free entry.</summary>
    public static PdfXrefEntry Free => default;

    /// <summary>Gets the kind of the entry.</summary>
    public PdfXrefEntryKind Kind { get; }

    /// <summary>Gets the offset in the file of the object header <c>N G obj</c> of an <see cref="PdfXrefEntryKind.InUse"/> entry; zero otherwise.</summary>
    public long Offset { get; }

    /// <summary>Gets the generation of an <see cref="PdfXrefEntryKind.InUse"/> entry; zero otherwise, which is the generation of a compressed object.</summary>
    public int Generation { get; }

    /// <summary>Gets the object number of the object stream that holds a <see cref="PdfXrefEntryKind.Compressed"/> entry; zero otherwise.</summary>
    public int StreamObjectNumber { get; }

    /// <summary>Gets the index of a <see cref="PdfXrefEntryKind.Compressed"/> object within its object stream; zero otherwise.</summary>
    public int Index { get; }

    /// <summary>Makes an entry for an object stored at an offset of the file.</summary>
    /// <param name="offset">The offset of the object header; zero or more.</param>
    /// <param name="generation">The generation number; zero or more.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> or <paramref name="generation"/> is negative.</exception>
    public static PdfXrefEntry InUse(long offset, int generation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        return new PdfXrefEntry(PdfXrefEntryKind.InUse, offset, generation, 0, 0);
    }

    /// <summary>Makes an entry for an object stored in an object stream.</summary>
    /// <param name="streamObjectNumber">The object number of the object stream; zero or more.</param>
    /// <param name="index">The index of the object within the object stream; zero or more.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="streamObjectNumber"/> or <paramref name="index"/> is negative.</exception>
    public static PdfXrefEntry Compressed(int streamObjectNumber, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(streamObjectNumber);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new PdfXrefEntry(PdfXrefEntryKind.Compressed, 0, 0, streamObjectNumber, index);
    }
}

/// <summary>
/// Where the objects of a document are: the merged cross-reference information that the cross-reference reader builds from the tables, streams and
/// incremental updates of a file (spec 31 FR-IMP-040 to FR-IMP-044), or that the repair scan rebuilds (FR-IMP-050). The <see cref="PdfObjectStore"/> asks it
/// for one entry at a time.
/// </summary>
internal interface IPdfObjectLocator
{
    /// <summary>Gets one more than the highest object number of the document (the trailer's <c>/Size</c>); object numbers at or above it are out of range.</summary>
    int Size { get; }

    /// <summary>Gets the entry of an object number.</summary>
    /// <param name="objectNumber">An object number from 1 to <see cref="Size"/> minus 1.</param>
    /// <returns>The entry, or <see cref="PdfXrefEntry.Free"/> when the object is free or not listed.</returns>
    PdfXrefEntry GetEntry(int objectNumber);

    /// <summary>
    /// Finds an object again when the entry pointed to something else: no object header at the offset, or the header of another number or generation
    /// (FR-IMP-046). The cross-reference reader answers from a repair scan (FR-IMP-050); the store asks at most once per load of an object.
    /// </summary>
    /// <param name="reference">The object that was looked for.</param>
    /// <param name="entry">The corrected entry when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when a corrected entry was found; the default implementation finds none.</returns>
    bool TryRelocate(PdfReference reference, out PdfXrefEntry entry)
    {
        entry = default;
        return false;
    }
}

/// <summary>
/// Reads the objects stored in object streams (ISO 32000-2 section 7.5.7, spec 31 FR-IMP-045) for the <see cref="PdfObjectStore"/>: it decodes the object
/// stream, reads the header pairs and parses the object at an index, and caches the decoded object streams within the memory limit.
/// </summary>
internal interface IPdfObjectStreamSource
{
    /// <summary>Reads one object of an object stream.</summary>
    /// <param name="store">
    /// The store that asks, for the encoded data of the object stream (<see cref="PdfObjectStore.GetEncodedData"/>), its name table and its guard; other
    /// objects (an indirect <c>/N</c>, an <c>/Extends</c> chain) are resolved through it, which bounds how deeply such loads nest.
    /// </param>
    /// <param name="container">The object stream, already resolved.</param>
    /// <param name="containerNumber">The object number of the object stream.</param>
    /// <param name="index">The index of the object within the object stream, from the cross-reference entry.</param>
    /// <param name="objectNumber">The object number that the header pair at <paramref name="index"/> should give.</param>
    /// <returns>The object, or <see langword="null"/> when the object stream does not hold it; the store reports PS3103 then.</returns>
    PdfObject? ReadObject(PdfObjectStore store, PdfStream container, int containerNumber, int index, int objectNumber);

    /// <summary>Forgets what was decoded, because the document is decrypted from now on; the default implementation keeps nothing.</summary>
    void Clear()
    {
    }
}

/// <summary>
/// The lazy store of the indirect objects of one PDF document (ISO 32000-2 section 7.3.10, spec 31 FR-IMP-028, FR-IMP-029, FR-IMP-031): objects are parsed
/// on first reference and kept in a bounded cache, and references that lead nowhere resolve to the null object with PS3103.
/// </summary>
/// <remarks>
/// <para>
/// The store reads the file from memory (the resident content of the source blob) with a <see cref="PdfObjectParser"/> at the offsets that an
/// <see cref="IPdfObjectLocator"/> gives, and objects stored in object streams through an <see cref="IPdfObjectStreamSource"/>. Nothing is parsed until it is
/// resolved. Parsed objects are kept in a least-recently-used cache of <see cref="CacheCapacity"/> objects; an object that was evicted is parsed again on its
/// next reference. Every load of an object, including a load after eviction, is charged against <see cref="PdfImportLimits.MaxObjects"/>, which throws. The
/// data of streams is not read: a <see cref="PdfStream"/> keeps the range of its encoded data in the file, and <see cref="GetEncodedData"/> returns that range
/// of the source memory without copying it.
/// </para>
/// <para>
/// A reference resolves to the null object and reports PS3103 once when its object number is 0 or at least <see cref="IPdfObjectLocator.Size"/>, when the
/// entry is free, when the generation differs from the entry's (a compressed object has generation 0), when no object with that number and generation is at
/// the offset (after one <see cref="IPdfObjectLocator.TryRelocate"/>), when an object stream does not hold it or holds a stream there (FR-IMP-045), and when
/// resolving it returns to an object that is already being resolved (FR-IMP-029). Cycles arise in two ways and both are detected: an object whose value is a
/// reference is followed to the object referred to, and a chain of such references that comes back to an object of the chain is a cycle; and loading one
/// object can load another (an indirect <c>/Length</c> of a stream, an object stream for its objects), which can come back to an object whose load has not
/// finished.
/// </para>
/// <para>
/// No input-driven recursion is unbounded: following references is a loop, and a load that starts while other loads are unfinished nests at most
/// <see cref="MaxLoadNesting"/> deep, beyond which the object reads as null with PS3103 (a conforming file needs three levels). A result that depended on a
/// cycle or on that bound is returned but not cached, so the cached value of an object does not depend on which object was resolved first or on the cache
/// size, and the store is deterministic.
/// </para>
/// <para>
/// The strings and streams of an encrypted document are decrypted once <see cref="SetDecryptor"/> was called: strings when an object is loaded, stream data
/// in <see cref="GetEncodedData"/>. The objects of an object stream are not decrypted again, because the object stream is (section 7.5.7).
/// </para>
/// <para>
/// Diagnostics go to the <see cref="LimitGuard.Aggregator"/> of the guard at the time of the call, like those of the parser; without one they are not
/// reported. The store is not thread-safe: one store serves one importing thread, like its guard. The objects it returns are immutable and may be shared.
/// </para>
/// </remarks>
internal sealed class PdfObjectStore
{
    /// <summary>The default number of objects that the cache keeps.</summary>
    public const int DefaultCacheCapacity = 4096;

    /// <summary>The most loads that can be unfinished at once: a load beyond it reads as null (PS3103).</summary>
    public const int MaxLoadNesting = 8;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly IPdfObjectLocator _locator;
    private readonly IPdfObjectStreamSource? _objectStreams;
    private readonly LimitGuard _guard;
    private readonly PdfImportLimits _limits;
    private readonly ImportLimit _maxObjects;
    private readonly Func<PdfReference, PdfObject?> _lengthResolver;
    private readonly Dictionary<long, LinkedListNode<CacheEntry>> _cache = [];
    private readonly LinkedList<CacheEntry> _recency = new();
    private readonly HashSet<int> _loading = [];
    private ObjectDecryptor? _decryptor;
    private int _encryptNumber;
    private int _nesting;
    private long _unstable;

    /// <summary>Initializes a store over the bytes of a file.</summary>
    /// <param name="data">The whole file; it must stay valid and unchanged while the store is used.</param>
    /// <param name="locator">The cross-reference information of the file.</param>
    /// <param name="guard">The guard of the import: it charges <see cref="PdfImportLimits.MaxObjects"/>, checks the limits of the parser and receives diagnostics.</param>
    /// <param name="limits">The limits of the import, or <see langword="null"/> for the defaults.</param>
    /// <param name="names">The name table of the document, or <see langword="null"/> for a new one.</param>
    /// <param name="objectStreams">The reader of object streams, or <see langword="null"/> when compressed objects cannot be read (they resolve to null with PS3103).</param>
    /// <param name="cacheCapacity">The number of objects that the cache keeps; at least 1.</param>
    /// <exception cref="ArgumentNullException"><paramref name="locator"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cacheCapacity"/> is less than 1.</exception>
    public PdfObjectStore(
        ReadOnlyMemory<byte> data,
        IPdfObjectLocator locator,
        LimitGuard guard,
        PdfImportLimits? limits = null,
        PdfNameTable? names = null,
        IPdfObjectStreamSource? objectStreams = null,
        int cacheCapacity = DefaultCacheCapacity)
    {
        ArgumentNullException.ThrowIfNull(locator);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentOutOfRangeException.ThrowIfLessThan(cacheCapacity, 1);
        _data = data;
        _locator = locator;
        _guard = guard;
        _limits = limits ?? PdfImportLimits.Default;
        _maxObjects = _limits[PdfLimitKind.MaxObjects];
        Names = names ?? new PdfNameTable(_limits, guard);
        _objectStreams = objectStreams;
        CacheCapacity = cacheCapacity;
        _lengthResolver = Resolve;
    }

    /// <summary>Gets the bytes of the file.</summary>
    public ReadOnlyMemory<byte> Data => _data;

    /// <summary>Gets the name table of the document.</summary>
    public PdfNameTable Names { get; }

    /// <summary>Gets the guard of the import.</summary>
    public LimitGuard Guard => _guard;

    /// <summary>Gets the limits of the import.</summary>
    public PdfImportLimits Limits => _limits;

    /// <summary>Gets the number of objects that the cache keeps.</summary>
    public int CacheCapacity { get; }

    /// <summary>Gets the number of objects in the cache.</summary>
    public int CachedCount => _cache.Count;

    /// <summary>Gets the number of objects loaded so far, from the file or from object streams, counting a load after eviction again.</summary>
    public long LoadCount { get; private set; }

    /// <summary>Resolves an indirect reference, following an object whose value is itself a reference.</summary>
    /// <param name="reference">The reference.</param>
    /// <returns>The value of the object, never a <see cref="PdfReference"/>; <see cref="PdfNull.Instance"/> when the reference leads nowhere (PS3103).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// Loading an object would exceed <see cref="PdfImportLimits.MaxObjects"/>, or the time budget of the operation is spent.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token of the guard is cancelled.</exception>
    public PdfObject Resolve(PdfReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        PdfObject value = Load(reference.ObjectNumber, reference.Generation);
        if (value is not PdfReference)
        {
            return value;
        }

        // A chain of references is followed in a loop; it is a cycle when it comes back to an object of the chain.
        HashSet<long> chain = [Key(reference.ObjectNumber, reference.Generation)];
        while (value is PdfReference next)
        {
            _guard.Tick();
            if (!chain.Add(Key(next.ObjectNumber, next.Generation)))
            {
                ReportMissing();
                return PdfNull.Instance;
            }

            value = Load(next.ObjectNumber, next.Generation);
        }

        return value;
    }

    /// <summary>Resolves a value that may be an indirect reference, such as an entry of a dictionary or an element of an array.</summary>
    /// <param name="value">The value, or <see langword="null"/> for an absent entry.</param>
    /// <returns>
    /// The value itself when it is not a reference; the resolved value when it is (see <see cref="Resolve(PdfReference)"/>); <see cref="PdfNull.Instance"/> for
    /// <see langword="null"/>.
    /// </returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// Loading an object would exceed <see cref="PdfImportLimits.MaxObjects"/>, or the time budget of the operation is spent.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token of the guard is cancelled.</exception>
    public PdfObject Resolve(PdfObject? value)
    {
        return value switch
        {
            null => PdfNull.Instance,
            PdfReference reference => Resolve(reference),
            _ => value,
        };
    }

    /// <summary>Tells whether an object is in the cache, without loading it.</summary>
    /// <param name="objectNumber">The object number.</param>
    /// <param name="generation">The generation number.</param>
    /// <returns><see langword="true"/> when the cache holds the object.</returns>
    public bool IsCached(int objectNumber, int generation)
    {
        return _cache.ContainsKey(Key(objectNumber, generation));
    }

    /// <summary>Decrypts the document from now on, and forgets the objects that were read before.</summary>
    /// <param name="decryptor">The decryptor. The caller owns it.</param>
    /// <param name="encrypt">The reference to the encryption dictionary, which is not encrypted, or <see langword="null"/> when the trailer holds it directly.</param>
    /// <exception cref="ArgumentNullException"><paramref name="decryptor"/> is <see langword="null"/>.</exception>
    public void SetDecryptor(ObjectDecryptor decryptor, PdfReference? encrypt)
    {
        ArgumentNullException.ThrowIfNull(decryptor);
        _decryptor = decryptor;
        _encryptNumber = encrypt?.ObjectNumber ?? 0;
        _cache.Clear();
        _recency.Clear();
        _objectStreams?.Clear();
    }

    /// <summary>
    /// Gets the encoded data of a stream as a range of the file, without copying it (FR-IMP-031), or decrypted when the document is encrypted (FR-IMP-082).
    /// </summary>
    /// <param name="stream">A stream read from this store's file.</param>
    /// <returns>The range of the file, cut to the end of the file; empty when the range starts beyond it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    public ReadOnlyMemory<byte> GetEncodedData(PdfStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (stream.DataOffset >= _data.Length)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        int start = (int)stream.DataOffset;
        int length = (int)Math.Min(stream.DataLength, _data.Length - start);
        ReadOnlyMemory<byte> data = _data.Slice(start, length);
        return _decryptor is not null && stream.Reference is { } reference && reference.ObjectNumber != _encryptNumber ? _decryptor.DecryptStream(stream.Dictionary, data, reference) : data;
    }

    private static long Key(int objectNumber, int generation)
    {
        return ((long)objectNumber << 32) | (uint)generation;
    }

    private void ReportMissing()
    {
        _guard.Aggregator?.Report(DiagnosticDescriptors.PdfObjectMissing);
    }

    // A null result that depends on the loads in progress, not on the object alone: the results that include it are not cached.
    private PdfNull Unstable()
    {
        _unstable++;
        ReportMissing();
        return PdfNull.Instance;
    }

    // One object, from the cache or loaded; a reference value is returned as it is.
    private PdfObject Load(int objectNumber, int generation)
    {
        long key = Key(objectNumber, generation);
        if (_cache.TryGetValue(key, out LinkedListNode<CacheEntry>? node))
        {
            _recency.Remove(node);
            _recency.AddFirst(node);
            return node.Value.Value;
        }

        if (objectNumber <= 0 || objectNumber >= _locator.Size)
        {
            // Object 0 is the head of the free list (section 7.5.4); the others are out of range.
            ReportMissing();
            return PdfNull.Instance;
        }

        PdfXrefEntry entry = _locator.GetEntry(objectNumber);
        if (entry.Kind == PdfXrefEntryKind.Free
            || (entry.Kind == PdfXrefEntryKind.InUse && entry.Generation != generation)
            || (entry.Kind == PdfXrefEntryKind.Compressed && generation != 0))
        {
            ReportMissing();
            return PdfNull.Instance;
        }

        if (_loading.Contains(objectNumber) || _nesting >= MaxLoadNesting)
        {
            // FR-IMP-029: the load comes back to an object whose load has not finished; or loads nest too deeply.
            return Unstable();
        }

        long unstableBefore = _unstable;
        _ = _loading.Add(objectNumber);
        _nesting++;
        PdfObject? value;
        try
        {
            value = entry.Kind == PdfXrefEntryKind.InUse
                ? ReadAt(entry, objectNumber, generation)
                : ReadCompressed(entry, objectNumber);
        }
        finally
        {
            _nesting--;
            _ = _loading.Remove(objectNumber);
        }

        if (value is null)
        {
            ReportMissing();
            return PdfNull.Instance;
        }

        if (_unstable == unstableBefore)
        {
            AddToCache(key, value);
        }

        return value;
    }

    // An object stored at an offset of the file; null when no object of that number and generation is there, even after one relocation.
    private PdfObject? ReadAt(PdfXrefEntry entry, int objectNumber, int generation)
    {
        if (TryParseAt(entry.Offset, objectNumber, generation, out PdfObject? value))
        {
            return value;
        }

        // FR-IMP-046: the entry points to something else; the locator may know better.
        if (_locator.TryRelocate(new PdfReference(objectNumber, generation), out PdfXrefEntry relocated)
            && relocated.Kind == PdfXrefEntryKind.InUse
            && relocated.Generation == generation
            && relocated.Offset != entry.Offset
            && TryParseAt(relocated.Offset, objectNumber, generation, out value))
        {
            return value;
        }

        return null;
    }

    private bool TryParseAt(long offset, int objectNumber, int generation, out PdfObject? value)
    {
        value = null;
        ReadOnlySpan<byte> data = _data.Span;
        if (offset >= data.Length)
        {
            return false;
        }

        _ = _guard.Charge(_maxObjects, 1);
        LoadCount++;
        var parser = new PdfObjectParser(data, Names, _guard, _limits, 0, _lengthResolver);
        parser.Seek((int)offset);
        if (!parser.TryReadIndirectObject(out PdfIndirectObject indirect)
            || indirect.Reference.ObjectNumber != objectNumber
            || indirect.Reference.Generation != generation)
        {
            return false;
        }

        value = indirect.Value;
        if (_decryptor is not null && objectNumber != _encryptNumber)
        {
            value = _decryptor.DecryptStrings(value, indirect.Reference);
        }

        if (value is PdfStream stream)
        {
            value = new PdfStream(stream.Dictionary, stream.DataOffset, stream.DataLength, indirect.Reference);
        }

        return true;
    }

    // An object stored in an object stream; null when the object stream cannot be loaded or does not hold the object.
    private PdfObject? ReadCompressed(PdfXrefEntry entry, int objectNumber)
    {
        if (_objectStreams is null)
        {
            return null;
        }

        // Section 7.5.7: an object stream is a stream, and streams are never stored in object streams, so the container must be stored in the file.
        int container = entry.StreamObjectNumber;
        if (container <= 0 || container >= _locator.Size || _locator.GetEntry(container).Kind != PdfXrefEntryKind.InUse)
        {
            return null;
        }

        if (Load(container, 0) is not PdfStream stream)
        {
            return null;
        }

        _ = _guard.Charge(_maxObjects, 1);
        LoadCount++;
        PdfObject? value = _objectStreams.ReadObject(this, stream, container, entry.Index, objectNumber);

        // FR-IMP-045: a stream inside an object stream is rejected.
        return value is PdfStream ? null : value;
    }

    private void AddToCache(long key, PdfObject value)
    {
        if (_cache.Count >= CacheCapacity)
        {
            LinkedListNode<CacheEntry> last = _recency.Last!;
            _recency.RemoveLast();
            _ = _cache.Remove(last.Value.Key);
        }

        LinkedListNode<CacheEntry> node = _recency.AddFirst(new CacheEntry(key, value));
        _cache[key] = node;
    }

    private readonly record struct CacheEntry(long Key, PdfObject Value);
}
