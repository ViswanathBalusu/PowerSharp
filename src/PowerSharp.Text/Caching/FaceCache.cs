// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Caching;

/// <summary>
/// The parsed faces of a provider, bounded by <c>Font.FaceCacheBytes</c> (FR-LYT-410). A face is charged the size of its font file or
/// data, the most that it can retain, and at most the whole capacity, so that a face larger than the cache is still kept alone rather
/// than read again for every run. An evicted face stays usable by whoever holds it.
/// </summary>
internal sealed class FaceCache
{
    /// <summary>The default of <c>Font.FaceCacheBytes</c>: 64 MiB.</summary>
    internal const long DefaultCapacityBytes = 64L * 1024 * 1024;

    // What an entry that could not be opened is charged, so that failures are remembered without filling the cache.
    private const long FailureBytes = 64;

    private readonly ByteBoundedLru<FontIndexEntry, FontFace?> _faces;
    private readonly ConcurrentDictionary<FontIndexEntry, Lazy<FontFace?>> _opening = new();

    internal FaceCache(long capacityBytes = DefaultCapacityBytes)
    {
        _faces = new ByteBoundedLru<FontIndexEntry, FontFace?>(TextCacheMetrics.Faces, capacityBytes);
    }

    internal long SizeInBytes => _faces.SizeInBytes;

    internal int Count => _faces.Count;

    internal long Hits => _faces.Hits;

    internal long Misses => _faces.Misses;

    /// <summary>Gets the face of an entry, opening it once however many threads ask.</summary>
    internal FontFace? GetOrOpen(FontIndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_faces.TryGet(entry, out FontFace? face))
        {
            return face;
        }

        Lazy<FontFace?> opening = _opening.GetOrAdd(
            entry,
            static (e, cache) => new Lazy<FontFace?>(() => cache.Open(e), LazyThreadSafetyMode.ExecutionAndPublication),
            this);
        try
        {
            return opening.Value;
        }
        finally
        {
            _ = _opening.TryRemove(new KeyValuePair<FontIndexEntry, Lazy<FontFace?>>(entry, opening));
        }
    }

    internal void Clear()
    {
        _faces.Clear();
    }

    private FontFace? Open(FontIndexEntry entry)
    {
        // Another thread may have opened it between the lookup and the creation of this load.
        if (_faces.TryPeek(entry, out FontFace? known))
        {
            return known;
        }

        FontFace? face = entry.OpenFace();
        long bytes = face is null ? FailureBytes : Math.Clamp(entry.FileSize, 1, Math.Max(_faces.CapacityBytes, 1));
        return _faces.Add(entry, face, bytes);
    }
}
