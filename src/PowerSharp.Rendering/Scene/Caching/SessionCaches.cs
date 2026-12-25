// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// What the pages of one session share to save work (spec 24 section 4.10). Every member is thread-safe and bounded, and never changes a result.
/// </summary>
internal sealed class SessionCaches
{
    private const int MaxOutlines = 4096;
    private const int MaxHandouts = 4;
    private const int ExportEntries = 128;

    private OutputPages? _allPages;

    internal SessionCaches(CacheSwitch caches = CacheSwitch.Enabled)
    {
        Work = new SceneWorkCounters(this);
        bool isEnabled = caches != CacheSwitch.Disabled;
        bool isExport = caches == CacheSwitch.Export;
        TextLayouts = new TextLayoutCache(isExport ? ExportEntries : isEnabled ? TextLayoutCache.DefaultMaxEntries : 0);
        Outlines = new BoundedCache<(ShapeGeometry Geometry, SizeF Size), ShapeOutline>(isExport ? ExportEntries : isEnabled ? MaxOutlines : 0);
        SharedSubLists = new SharedSubListCache(caches);
        HandoutComments = new BoundedCache<HandoutSlides, IReadOnlyList<IReadOnlyList<HandoutCommentBlock>>>(isEnabled ? MaxHandouts : 0);
    }

    /// <summary>Gets what counts the work of the pages.</summary>
    internal SceneWorkCounters Work { get; }

    /// <summary>Gets how often the caches of whole results were asked for one.</summary>
    internal long Lookups => TextLayouts.Hits + TextLayouts.Misses + Outlines.Lookups + SharedSubLists.Lookups + HandoutComments.Lookups;

    /// <summary>Gets what looks for pages in the store of the options, or <see langword="null"/> without one.</summary>
    internal RenderCacheStage? Store { get; init; }

    /// <summary>Gets the layouts of equations.</summary>
    internal MathLayoutCache MathLayouts { get; } = new();

    /// <summary>Gets the layouts of text bodies (FR-LYT-413).</summary>
    internal TextLayoutCache TextLayouts { get; }

    /// <summary>Gets the evaluated geometries of shapes, by geometry with its adjust values and by size.</summary>
    internal BoundedCache<(ShapeGeometry Geometry, SizeF Size), ShapeOutline> Outlines { get; }

    /// <summary>Gets the drawn content of masters and layouts.</summary>
    internal SharedSubListCache SharedSubLists { get; }

    /// <summary>Gets the pages with the comments of the slides of a handout.</summary>
    internal BoundedCache<HandoutSlides, IReadOnlyList<IReadOnlyList<HandoutCommentBlock>>> HandoutComments { get; }

    /// <summary>Gets the linked pictures that were asked for.</summary>
    internal LinkedImages LinkedImages { get; } = new();

    /// <summary>Gets the interpreted SVG pictures.</summary>
    internal VectorImageCache VectorImages { get; } = new();

    /// <summary>Gets the color glyphs of the text.</summary>
    internal ColorGlyphCache ColorGlyphs { get; } = new();

    /// <summary>Gets the most bytes of pixels of pictures that a session keeps.</summary>
    internal const long ImageBytes = 256L * 1024 * 1024;

    /// <summary>Gets all pages that the session lists, which are the output for a page that is built alone.</summary>
    internal OutputPages GetAllPages(SessionSnapshot snapshot)
    {
        if (Volatile.Read(ref _allPages) is { } known)
        {
            return known;
        }

        var pages = new OutputPages(() => PageEnumerator.GetPages(snapshot, this, PageSelection.AllSlides, CancellationToken.None), page => HandoutPageBuilder.FindSlides(snapshot, page));
        return Interlocked.CompareExchange(ref _allPages, pages, null) ?? pages;
    }

    /// <summary>Drops everything that is cached. Builds that still run stay correct.</summary>
    internal void Clear()
    {
        MathLayouts.Clear();
        TextLayouts.Clear();
        Outlines.Clear();
        SharedSubLists.Clear();
        HandoutComments.Clear();
        LinkedImages.Clear();
        VectorImages.Clear();
        ColorGlyphs.Clear();
    }
}
