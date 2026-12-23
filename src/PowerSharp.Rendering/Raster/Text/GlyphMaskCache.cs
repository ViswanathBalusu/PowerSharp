// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Raster.Text;

/// <summary>
/// The key of an entry of the glyph mask cache (spec 25 section 4.5, FR-RAS-093, T25.10.05): the <see cref="GlyphMaskKey"/> of
/// T25.10.03 (face identity, glyph ID, device em size in steps of 1/64 pixel, the normalized 2 × 2 matrix in steps of 1/4096, the subpixel
/// phase in quarters of a pixel and the synthetic bold width), and whether coverage was sampled at pixel centres.
/// </summary>
/// <remarks>
/// <para>
/// The whole pixel of the origin is not part of the key, because a mask is rasterized in the local frame of its whole pixel and is moved to
/// it afterwards. Two glyphs have equal keys exactly when their placements have the same quantized em size, matrix and phase.
/// </para>
/// <para>
/// <see cref="Aliased"/> is the one member that the spec does not list: a render with <c>Antialias</c> off samples coverage at pixel centres
/// (FR-RAS-043), which gives another mask for the same glyph, so the two kinds of mask must not share an entry.
/// </para>
/// <para>
/// The hash is made of the numbers and of the hash code of the face identity that the caller computes once for a run (the identity hashes
/// its family name and content hash, which is too slow to repeat for every glyph); it does not change while the process runs.
/// </para>
/// </remarks>
internal readonly struct GlyphCacheKey : IEquatable<GlyphCacheKey>
{
    private GlyphCacheKey(in GlyphMaskKey glyph, bool aliased, int hash)
    {
        Glyph = glyph;
        Aliased = aliased;
        Hash = hash;
    }

    /// <summary>Gets the key of the glyph and its synthetic style.</summary>
    internal GlyphMaskKey Glyph { get; }

    /// <summary>Gets a value that tells whether the mask was sampled at pixel centres (<c>Antialias</c> off).</summary>
    internal bool Aliased { get; }

    /// <summary>Gets the hash code.</summary>
    internal int Hash { get; }

    /// <summary>Creates the key of a placed glyph.</summary>
    /// <param name="glyph">The key of the glyph, from <see cref="SyntheticGlyphs.MaskKey"/>.</param>
    /// <param name="faceHash">The hash code of <c>glyph.Face</c>, which the caller computes once for a run.</param>
    /// <param name="aliased"><see langword="true"/> when coverage is sampled at pixel centres.</param>
    /// <returns>The key.</returns>
    internal static GlyphCacheKey Create(in GlyphMaskKey glyph, int faceHash, bool aliased)
    {
        var hash = default(HashCode);
        hash.Add(faceHash);
        hash.Add(glyph.GlyphId);
        hash.Add(glyph.EmSize);
        hash.Add(glyph.M11);
        hash.Add(glyph.M12);
        hash.Add(glyph.M21);
        hash.Add(glyph.M22);
        hash.Add((glyph.PhaseX * GlyphPlacement.PhaseSteps) + glyph.PhaseY);
        hash.Add(glyph.BoldWidth);
        hash.Add(aliased);
        return new GlyphCacheKey(in glyph, aliased, hash.ToHashCode());
    }

    /// <summary>Tells whether another key names the same mask.</summary>
    /// <param name="other">The key to compare with.</param>
    /// <returns><see langword="true"/> when the keys are equal.</returns>
    public bool Equals(GlyphCacheKey other)
    {
        return Hash == other.Hash && Aliased == other.Aliased && Glyph.Equals(other.Glyph);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is GlyphCacheKey other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return Hash;
    }
}
/// <summary>
/// An 8-bit coverage mask of one glyph with the position of its first pixel relative to the whole pixel of the glyph origin (T25.10.05). A
/// mask is immutable once it is published; only its recency tick changes.
/// </summary>
/// <remarks>
/// A mask with no pixels (<see cref="Width"/> and <see cref="Height"/> are 0) records a glyph whose outline collapses on the 24.8 grid, so
/// that the next lookup skips the flattening too.
/// </remarks>
internal sealed class GlyphMask
{
    /// <summary>The bytes charged to an entry besides its coverage: the object headers, the key, the node and the array header.</summary>
    internal const int OverheadBytes = 160;

    private readonly byte[] _coverage;
    private long _tick;

    /// <summary>Initializes a mask.</summary>
    /// <param name="key">The key the mask is stored under.</param>
    /// <param name="left">The column of the first pixel relative to the whole pixel of the origin.</param>
    /// <param name="top">The row of the first pixel relative to the whole pixel of the origin.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="coverage">The coverage bytes, row after row, <paramref name="width"/> × <paramref name="height"/> of them; the mask keeps the array.</param>
    /// <exception cref="ArgumentNullException"><paramref name="coverage"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is negative or the array does not hold exactly width × height bytes.</exception>
    internal GlyphMask(in GlyphCacheKey key, int left, int top, int width, int height, byte[] coverage)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        if ((long)width * height != coverage.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(coverage), coverage.Length, "The array must hold width × height bytes.");
        }

        Key = key;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        _coverage = coverage;
    }

    /// <summary>Gets the key.</summary>
    internal GlyphCacheKey Key { get; }

    /// <summary>Gets the column of the first pixel, relative to the whole pixel of the glyph origin.</summary>
    internal int Left { get; }

    /// <summary>Gets the row of the first pixel, relative to the whole pixel of the glyph origin.</summary>
    internal int Top { get; }

    /// <summary>Gets the width in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    internal int Height { get; }

    /// <summary>Gets a value that tells whether the mask has no pixels.</summary>
    internal bool IsEmpty => Width == 0 || Height == 0;

    /// <summary>Gets the bytes that the cache charges for the mask: its coverage plus <see cref="OverheadBytes"/>.</summary>
    internal long Bytes => _coverage.Length + (long)OverheadBytes;

    /// <summary>Gets the coverage of every pixel, row after row.</summary>
    internal ReadOnlySpan<byte> Coverage => _coverage;

    /// <summary>Gets the coverage of one row.</summary>
    /// <param name="row">The row, 0 to <see cref="Height"/> - 1.</param>
    /// <returns>The <see cref="Width"/> bytes of the row.</returns>
    internal ReadOnlySpan<byte> Row(int row)
    {
        return _coverage.AsSpan(row * Width, Width);
    }

    /// <summary>Gets or sets the tick of the last use, which orders the entries for eviction.</summary>
    internal long Tick
    {
        get => Volatile.Read(ref _tick);
        set => Volatile.Write(ref _tick, value);
    }

    /// <summary>Gets or sets a flag that the cache sets, under its lock, on an entry that it is removing.</summary>
    internal bool Evicted { get; set; }
}

/// <summary>
/// The glyph coverage masks that the renders of one backend instance share, so that a glyph that a page or a later page repeats at the same
/// quantized size, matrix and phase is rasterized once (spec 25 section 4.5, FR-RAS-093, NFR-RAS-011, T25.10.05).
/// </summary>
/// <remarks>
/// <para>
/// <b>Key and entries.</b> A mask is stored under a <see cref="GlyphCacheKey"/> as a <see cref="GlyphMask"/>: 8-bit coverage, row after row,
/// with its offset from the whole pixel of the origin. An entry is immutable once it is published, so a reader that holds one never sees it
/// change, and a hit gives the same bytes as rasterizing the glyph again (the renderer rasterizes every glyph in the local frame of its whole
/// pixel and puts the vertices on the 24.8 grid, so the mask does not depend on where the glyph lands). The renderer caches only masks that
/// were not cut by the clip box of the draw, and uses a cached mask only where the whole mask lies inside that box.
/// </para>
/// <para>
/// <b>Concurrency.</b> Lookups take no lock: the table is an array of buckets, each the head of an immutable chain of nodes, and an entry is
/// published by <see cref="Interlocked.CompareExchange{T}(ref T, T, T)"/> of a new head. Adding an entry and evicting take one lock, which
/// keeps the byte count exact and makes two renders that rasterize the same glyph at the same time store one entry (the second finds the
/// first and drops its own); a lookup that races with an eviction finds either the old chain or the new one, and both are complete. The
/// renders that share a cache may run on any number of threads.
/// </para>
/// <para>
/// <b>Size and eviction.</b> An entry is charged its coverage bytes plus <see cref="GlyphMask.OverheadBytes"/>. The cache holds entries up to
/// the capacity (<see cref="RasterBackendOptions.GlyphCacheBytes"/>, 16 MiB by default) and never more: when a new entry does not fit, it
/// evicts the least recently used entries, in the order of their ticks, until the entries and the new one take at most 7/8 of the capacity,
/// so that a cache that is too small for its working set does not evict on every insertion. A hit stamps the entry with the next value of
/// a clock, so the order is that of the last use. An entry larger than a quarter of the capacity is not kept. A capacity of 0 disables the
/// cache: it keeps nothing and counts nothing.
/// </para>
/// <para>
/// <b>Memory.</b> The entries are ordinary managed arrays, bounded by the capacity and not part of the memory budget of a render (they
/// outlive every render, so no render could own them); the buffers a render rents while it rasterizes are still charged to its budget.
/// </para>
/// <para>
/// <b>Counters.</b> Every lookup of an enabled cache counts a hit or a miss, and every evicted entry an eviction, on the shared
/// <c>Meter("PowerSharp")</c> (<see cref="PowerSharpTelemetry.InstrumentNames.CacheHits"/> and
/// <see cref="PowerSharpTelemetry.InstrumentNames.CacheMisses"/> tagged <see cref="PowerSharpTelemetry.TagNames.CacheName"/> = <c>glyph</c>,
/// and <see cref="EvictionsInstrumentName"/> with the same tag), and in the counters of the instance for tests.
/// </para>
/// </remarks>
internal sealed class GlyphMaskCache
{
    /// <summary>The name of the glyph cache in the <see cref="PowerSharpTelemetry.TagNames.CacheName"/> tag.</summary>
    internal const string CacheName = "glyph";

    /// <summary>The name of the counter of evicted entries on <see cref="PowerSharpTelemetry.Meter"/>: <c>powersharp.cache.evictions</c>.</summary>
    internal const string EvictionsInstrumentName = "powersharp.cache.evictions";

    // An entry above this fraction of the capacity is not kept, so one large glyph cannot flush the cache.
    private const long MaxEntryDivisor = 4;

    // After a trim, the entries and the new one take at most capacity × 7 / 8.
    private const long TrimNumerator = 7;
    private const long TrimDenominator = 8;

    // The buckets are about one for each 256 bytes of capacity, a power of two between 16 and 65,536.
    private const int MinBuckets = 16;
    private const int MaxBuckets = 1 << 16;
    private const long BytesPerBucket = 256;

    private static readonly Counter<long> s_evictions = PowerSharpTelemetry.Meter.CreateCounter<long>(
        EvictionsInstrumentName,
        unit: "{eviction}",
        description: "Cache entries dropped to make room, tagged with the cache name (for example the glyph cache).");

    private static readonly Comparison<(long Tick, GlyphMask Mask)> s_byTick = static (a, b) => a.Tick.CompareTo(b.Tick);

    private readonly long _capacityBytes;
    private readonly int _bucketMask;
    private readonly object _gate = new();
    private readonly List<(long Tick, GlyphMask Mask)> _scratch = [];
    private Node?[]? _buckets;
    private long _bytes;
    private int _count;
    private long _clock;
    private long _hits;
    private long _misses;
    private long _evictions;

    /// <summary>Initializes an empty cache.</summary>
    /// <param name="capacityBytes">The most bytes of masks to keep; 0 disables the cache.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacityBytes"/> is negative.</exception>
    internal GlyphMaskCache(long capacityBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacityBytes);
        _capacityBytes = capacityBytes;
        long wanted = Math.Clamp(capacityBytes / BytesPerBucket, MinBuckets, MaxBuckets);
        int buckets = MinBuckets;
        while (buckets < wanted)
        {
            buckets <<= 1;
        }

        _bucketMask = buckets - 1;
    }

    /// <summary>Gets the capacity in bytes.</summary>
    internal long CapacityBytes => _capacityBytes;

    /// <summary>Gets a value that tells whether the cache keeps anything: its capacity is above 0.</summary>
    internal bool IsEnabled => _capacityBytes > 0;

    /// <summary>Gets the bytes of the entries, which never exceed the capacity.</summary>
    internal long Bytes => Volatile.Read(ref _bytes);

    /// <summary>Gets the number of entries.</summary>
    internal int Count => Volatile.Read(ref _count);

    /// <summary>Gets the number of lookups that found an entry since the cache was created.</summary>
    internal long Hits => Volatile.Read(ref _hits);

    /// <summary>Gets the number of lookups that found nothing since the cache was created.</summary>
    internal long Misses => Volatile.Read(ref _misses);

    /// <summary>Gets the number of entries that were dropped to make room since the cache was created.</summary>
    internal long Evictions => Volatile.Read(ref _evictions);

    /// <summary>
    /// Tells whether an entry of a given coverage size would be kept: the cache is enabled and the entry, with its overhead, is at most a
    /// quarter of the capacity.
    /// </summary>
    /// <param name="coverageBytes">The size of the coverage array.</param>
    /// <returns><see langword="true"/> when <see cref="Add"/> would keep a mask of that size.</returns>
    internal bool Accepts(long coverageBytes)
    {
        return _capacityBytes > 0 && coverageBytes >= 0 && coverageBytes + GlyphMask.OverheadBytes <= _capacityBytes / MaxEntryDivisor;
    }

    /// <summary>
    /// Looks up a mask, counts a hit or a miss and, for a hit, makes the entry the most recently used. Takes no lock. A disabled cache finds
    /// nothing and counts nothing.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="mask">The entry when the result is <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the mask is cached.</returns>
    internal bool TryGet(in GlyphCacheKey key, out GlyphMask? mask)
    {
        mask = null;
        if (_capacityBytes == 0)
        {
            return false;
        }

        Node?[]? buckets = Volatile.Read(ref _buckets);
        if (buckets is not null)
        {
            for (Node? node = Volatile.Read(ref buckets[key.Hash & _bucketMask]); node is not null; node = node.Next)
            {
                if (node.Mask.Key.Equals(key))
                {
                    mask = node.Mask;
                    mask.Tick = Interlocked.Increment(ref _clock);
                    _ = Interlocked.Increment(ref _hits);
                    PowerSharpTelemetry.AddCacheHits(CacheName);
                    return true;
                }
            }
        }

        _ = Interlocked.Increment(ref _misses);
        PowerSharpTelemetry.AddCacheMisses(CacheName);
        return false;
    }

    /// <summary>
    /// Publishes a mask, evicting the least recently used entries to make room. When an entry with the same key exists (another render
    /// stored it first), that entry is kept and returned. A disabled cache and a mask that <see cref="Accepts"/> refuses are not stored.
    /// </summary>
    /// <param name="mask">The mask to store.</param>
    /// <returns>The entry for the key, which is <paramref name="mask"/> unless an equal key was already stored.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mask"/> is <see langword="null"/>.</exception>
    internal GlyphMask Add(GlyphMask mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        long cost = mask.Bytes;
        if (_capacityBytes == 0 || cost > _capacityBytes / MaxEntryDivisor)
        {
            return mask;
        }

        lock (_gate)
        {
            Node?[] buckets = Volatile.Read(ref _buckets) ?? CreateBuckets();
            int index = mask.Key.Hash & _bucketMask;
            for (Node? node = Volatile.Read(ref buckets[index]); node is not null; node = node.Next)
            {
                if (node.Mask.Key.Equals(mask.Key))
                {
                    return node.Mask;
                }
            }

            if (_bytes + cost > _capacityBytes)
            {
                Trim(buckets, cost);
            }

            mask.Tick = Interlocked.Increment(ref _clock);
            while (true)
            {
                Node? head = Volatile.Read(ref buckets[index]);
                if (ReferenceEquals(Interlocked.CompareExchange(ref buckets[index], new Node(mask, head), head), head))
                {
                    break;
                }
            }

            Volatile.Write(ref _bytes, _bytes + cost);
            Volatile.Write(ref _count, _count + 1);
            return mask;
        }
    }

    // Allocates the table on the first insertion; called under the lock.
    private Node?[] CreateBuckets()
    {
        var buckets = new Node?[_bucketMask + 1];
        Volatile.Write(ref _buckets, buckets);
        return buckets;
    }

    // Evicts the least recently used entries until the entries and an incoming one of the given cost take at most 7/8 of the capacity;
    // called under the lock. The chains of the buckets that lose an entry are rebuilt without it and published with a compare-and-swap, so a
    // reader that is walking the old chain still sees a complete one.
    private void Trim(Node?[] buckets, long incoming)
    {
        _scratch.Clear();
        for (int i = 0; i < buckets.Length; i++)
        {
            for (Node? node = buckets[i]; node is not null; node = node.Next)
            {
                // Readers move the tick of a mask on without the lock, and a sort needs keys that stand still.
                _scratch.Add((node.Mask.Tick, node.Mask));
            }
        }

        _scratch.Sort(s_byTick);
        long target = (_capacityBytes / TrimDenominator * TrimNumerator) - incoming;
        long bytes = _bytes;
        int evicted = 0;
        while (evicted < _scratch.Count && bytes > target)
        {
            GlyphMask victim = _scratch[evicted].Mask;
            victim.Evicted = true;
            bytes -= victim.Bytes;
            evicted++;
        }

        for (int i = 0; i < evicted; i++)
        {
            int index = _scratch[i].Mask.Key.Hash & _bucketMask;
            while (true)
            {
                Node? head = Volatile.Read(ref buckets[index]);
                if (ReferenceEquals(Interlocked.CompareExchange(ref buckets[index], Without(head), head), head))
                {
                    break;
                }
            }
        }

        Volatile.Write(ref _bytes, bytes);
        Volatile.Write(ref _count, _count - evicted);
        _scratch.Clear();
        if (evicted > 0)
        {
            _ = Interlocked.Add(ref _evictions, evicted);
            s_evictions.Add(evicted, new KeyValuePair<string, object?>(PowerSharpTelemetry.TagNames.CacheName, CacheName));
        }
    }

    // A copy of a chain without the entries that are flagged as evicted; the chain itself when it has none.
    private static Node? Without(Node? head)
    {
        if (head is null)
        {
            return null;
        }

        Node? rest = Without(head.Next);
        if (head.Mask.Evicted)
        {
            return rest;
        }

        return ReferenceEquals(rest, head.Next) ? head : new Node(head.Mask, rest);
    }

    private sealed class Node
    {
        internal Node(GlyphMask mask, Node? next)
        {
            Mask = mask;
            Next = next;
        }

        internal GlyphMask Mask { get; }

        internal Node? Next { get; }
    }
}
