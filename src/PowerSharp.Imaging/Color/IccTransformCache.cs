// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Imaging;

/// <summary>
/// The transforms that were built last, by the SHA-256 of the profile and the rendering intent (spec 14 FR-IMG-614). The profile ID of
/// the header is not a key: nothing checks it, so that a file could give its own transform to the profile of another file. Thread-safe;
/// a transform is built once, however many threads ask for it.
/// </summary>
/// <param name="capacity">The most transforms to keep; the one used least recently goes first.</param>
internal sealed class IccTransformCache(int capacity)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Hash, IccRenderingIntent Intent), Entry> _entries = [];
    private long _clock;

    /// <summary>Gets the cache of the process: at most 32 transforms of about 60 KiB, or 16 KiB a curve and the bytes of the profile for one with lookup tables.</summary>
    internal static IccTransformCache Shared { get; } = new(32);

    /// <summary>Gets the number of transforms that the cache holds.</summary>
    internal int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Returns the transform of a profile for an intent, building it on the first call; <see langword="null"/> when the profile cannot be converted.</summary>
    internal IccTransform? GetOrCreate(IccProfile profile, IccRenderingIntent intent, Func<IccProfile, IccRenderingIntent, IccTransform?> create)
    {
        (string, IccRenderingIntent) key = (profile.ContentHash, intent);
        Entry? entry;
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out entry))
            {
                if (_entries.Count >= capacity)
                {
                    RemoveOldest();
                }

                entry = new Entry(new Lazy<IccTransform?>(() => create(profile, intent)));
                _entries.Add(key, entry);
            }

            entry.LastUse = ++_clock;
        }

        return entry.Transform.Value;
    }

    private void RemoveOldest()
    {
        (string, IccRenderingIntent) oldest = default;
        long use = long.MaxValue;
        foreach (((string, IccRenderingIntent) key, Entry entry) in _entries)
        {
            if (entry.LastUse < use)
            {
                (oldest, use) = (key, entry.LastUse);
            }
        }

        _ = _entries.Remove(oldest);
    }

    private sealed class Entry(Lazy<IccTransform?> transform)
    {
        internal Lazy<IccTransform?> Transform { get; } = transform;

        internal long LastUse { get; set; }
    }
}
