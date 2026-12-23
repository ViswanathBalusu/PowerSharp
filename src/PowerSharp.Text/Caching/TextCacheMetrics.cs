// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Caching;

/// <summary>
/// The hits and misses of one cache of the text stack (FR-LYT-414): its own counts, and the counters of <c>Meter("PowerSharp")</c> tagged with the name of
/// the cache. A count allocates nothing; without a listener the counters of the meter do nothing.
/// </summary>
internal sealed class TextCacheMetrics
{
    /// <summary>The cache of the faces that a provider opened.</summary>
    internal const string Faces = "face";

    /// <summary>The cache of glyph outlines.</summary>
    internal const string Outlines = "outline";

    /// <summary>The cache of shaped words.</summary>
    internal const string Shaping = "shaping";

    /// <summary>The cache of text layouts of a render session.</summary>
    internal const string Layouts = "layout";

    private readonly string _name;
    private long _hits;
    private long _misses;

    internal TextCacheMetrics(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        _name = name;
    }

    internal long Hits => Interlocked.Read(ref _hits);

    internal long Misses => Interlocked.Read(ref _misses);

    internal void AddHit()
    {
        _ = Interlocked.Increment(ref _hits);
        PowerSharpTelemetry.AddCacheHits(_name);
    }

    internal void AddMiss()
    {
        _ = Interlocked.Increment(ref _misses);
        PowerSharpTelemetry.AddCacheMisses(_name);
    }
}
