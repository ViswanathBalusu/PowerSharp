// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Counts the work of the pages of a session, so that tests can check that it grows with the content and not faster (FR-SCN-514) without measuring time.
/// </summary>
internal sealed class SceneWorkCounters
{
    private readonly SessionCaches _caches;
    private long _emitterCalls;
    private long _metricInsertions;
    private long _glyphRunEmissions;

    internal SceneWorkCounters(SessionCaches caches)
    {
        _caches = caches;
    }

    /// <summary>Gets how often a part of an element was drawn: a fill, a line, a text, the content of a frame, the links; and once for each group.</summary>
    internal long EmitterCalls => Interlocked.Read(ref _emitterCalls);

    /// <summary>Gets how often the caches of outlines, text layouts, shared content, slides and handout comments were asked.</summary>
    internal long CacheLookups => _caches.Lookups;

    /// <summary>Gets how many metrics of elements and parts were recorded, those of shared content once for each page.</summary>
    internal long MetricInsertions => Interlocked.Read(ref _metricInsertions);

    /// <summary>Gets how many glyph runs of texts were drawn, without those of warped text.</summary>
    internal long GlyphRunEmissions => Interlocked.Read(ref _glyphRunEmissions);

    internal void CountEmitterCall()
    {
        _ = Interlocked.Increment(ref _emitterCalls);
    }

    internal void CountMetrics(int count)
    {
        _ = Interlocked.Add(ref _metricInsertions, count);
    }

    internal void CountGlyphRun()
    {
        _ = Interlocked.Increment(ref _glyphRunEmissions);
    }
}
