// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Scene;

/// <summary>Neighboring shapes of a master or layout that look the same on every page with the same colors, drawn once.</summary>
/// <param name="Commands">What they draw, or <see langword="null"/> when they are more than a page may have; the page then draws them itself.</param>
/// <param name="Shapes">The number of shapes that count for the page.</param>
/// <param name="Texts">Their texts.</param>
/// <param name="SubElements">The parts of them that contributors reported.</param>
/// <param name="Elements">Their metrics.</param>
/// <param name="Reports">The diagnostics that every page with them gets.</param>
/// <param name="DroppedLinks">The hyperlinks that are no links.</param>
internal sealed record SharedSubList(DisplayList? Commands, int Shapes, IReadOnlyList<SceneText> Texts, IReadOnlyList<SubElementMetrics> SubElements, IReadOnlyList<ElementMetrics> Elements, IReadOnlyList<PageReport> Reports, IReadOnlyList<DroppedLink> DroppedLinks);

/// <summary>The drawn content of masters and layouts that the pages of a session share (FR-SCN-260, FR-SCN-261, RR-SCN-008).</summary>
internal sealed class SharedSubListCache
{
    private const int MaxEntries = 256;

    // The slides of several handout pages.
    private const int MaxSlides = 64;

    private static readonly object s_hashesOfPage = new();

    private readonly BoundedCache<(SceneCacheKey Key, OutputPages Output, int Part), SharedSubList> _lists;
    private readonly BoundedCache<(SlideBase Source, SlideBase? Layout, object? Override), UInt128> _hashes;
    private readonly BoundedCache<(Slide Slide, OutputPages Output), ScenePage> _slides;

    internal SharedSubListCache(CacheSwitch caches)
    {
        IsEnabled = caches != CacheSwitch.Disabled;
        _lists = new(IsEnabled ? MaxEntries : 0);
        _hashes = new(IsEnabled ? MaxEntries : 0);
        _slides = new(IsEnabled ? MaxSlides : 0);
    }

    internal bool IsEnabled { get; }

    /// <summary>Gets how often a page used a list that was there.</summary>
    internal long Hits => _lists.Hits;

    /// <summary>Gets how many lists were built.</summary>
    internal long Builds => _lists.Builds;

    internal int Count => _lists.Count;

    /// <summary>Gets how often a list, a hash or the page of a slide was asked for.</summary>
    internal long Lookups => _lists.Lookups + _hashes.Lookups + _slides.Lookups;

    /// <summary>Gets how many slides were built whose pages are kept.</summary>
    internal long SlideBuilds => _slides.Builds;

    /// <summary>Gets how often the page of a slide was there.</summary>
    internal long SlideHits => _slides.Hits;

    /// <summary>
    /// Gets the page of a slide, or builds it. Its own page, notes pages and handouts of a session show the same commands (FR-SCN-326), so they share one page.
    /// </summary>
    internal ScenePage GetSlide(Slide slide, OutputPages output, Func<ScenePage> build)
    {
        return _slides.GetOrAdd((slide, output), build);
    }

    /// <summary>Gets the key of a master or layout on a page, or <see langword="null"/> without caching or when the content cannot be hashed.</summary>
    internal SceneCacheKey? GetKey(SlideBase source, PageBuildState page)
    {
        if (!IsEnabled)
        {
            return null;
        }

        try
        {
            SlideBase drawn = page.Request.Source;
            SlideBase? layout = drawn is Slide slide ? slide.Layout : drawn as SlideLayout;
            UInt128 content = _hashes.GetOrAdd(
                (source, layout, (drawn as Slide)?.ThemeOverride),
                () => HashContent(source, drawn, layout as SlideLayout, page));
            return SceneCacheKey.Create(page.Snapshot, source, content, page.Colors, PageGeometry.GetSize(page.Request), page.Options.Structure != StructureMode.None);
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            return null;
        }
    }

    /// <summary>
    /// Gets the hash of a master or layout. A session of one slide asks for it once, and saving the shapes and the theme for it cost more than drawing the slide, so the
    /// presentation remembers it until something that is not inside one slide changes (NFR-DLS-001). A slide with a theme of its own is left out: its colors and fonts change with it.
    /// </summary>
    private static UInt128 HashContent(SlideBase source, SlideBase drawn, SlideLayout? layout, PageBuildState page)
    {
        IFontProvider fonts = page.Snapshot.Fonts;
        if (layout is null || drawn is Slide { ThemeOverride: not null })
        {
            return ContentHasher.Hash(source, drawn, page.Colors.Theme, fonts);
        }

        ConcurrentDictionary<(SlideLayout Layout, IFontProvider Fonts, long FontVersion), UInt128> known = PageMemo.For(source.HomePresentation).Get(
            source, s_hashesOfPage, static _ => new ConcurrentDictionary<(SlideLayout Layout, IFontProvider Fonts, long FontVersion), UInt128>());
        (SlideLayout, IFontProvider, long) key = (layout, fonts, fonts.Version);
        if (!known.TryGetValue(key, out UInt128 hash))
        {
            hash = ContentHasher.Hash(source, drawn, page.Colors.Theme, fonts);
            if (known.Count >= MaxEntries)
            {
                known.Clear();
            }

            known[key] = hash;
        }

        return hash;
    }

    /// <summary>Gets a list, or builds it.</summary>
    /// <param name="key">The key of the master or layout; without one the list is built and not kept.</param>
    /// <param name="output">The pages that the links of the list lead to.</param>
    /// <param name="part">The number of the list in it.</param>
    /// <param name="build">Builds the list.</param>
    internal SharedSubList Get(SceneCacheKey? key, OutputPages output, int part, Func<SharedSubList> build)
    {
        return key is { } known ? _lists.GetOrAdd((known, output, part), build) : build();
    }

    internal void Clear()
    {
        _lists.Clear();
        _hashes.Clear();
        _slides.Clear();
    }

    /// <summary>
    /// Tells whether a shape looks the same on every page. Fields can show something else on each, and what contributors draw for charts,
    /// diagrams and other content is not known (FR-SCN-260).
    /// </summary>
    internal static bool IsShareable(Shape shape)
    {
        switch (shape)
        {
            case GroupShape group:
                foreach (Shape child in group.Shapes)
                {
                    if (!IsShareable(child))
                    {
                        return false;
                    }
                }

                return true;
            case AutoShape auto:
                return !HasFields(auto.TextBody);
            case Table table:
                foreach (TableRow row in table.Rows)
                {
                    foreach (TableCell cell in row.Cells)
                    {
                        if (HasFields(cell.TextBody))
                        {
                            return false;
                        }
                    }
                }

                return true;
            default:
                return shape.Kind is ShapeKind.Picture or ShapeKind.Connector;
        }
    }

    private static bool HasFields(TextBody? body)
    {
        foreach (Paragraph paragraph in body?.Paragraphs ?? [])
        {
            foreach (object item in paragraph.Items)
            {
                if (item is TextField)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
