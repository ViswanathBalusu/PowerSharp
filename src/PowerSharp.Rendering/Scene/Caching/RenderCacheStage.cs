// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Caching;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Looks for the pages of slides and for the shared content of masters and layouts in the store of <see cref="RenderOptions.Cache"/> before they are built, and stores what was built
/// (T24.22.02, FR-SCN-263). PowerSharp has a store in memory (<see cref="MemoryRenderCacheStore"/>); any other is the caller's, so this does no I/O of its own (FR-SCN-513).
/// </summary>
internal sealed class RenderCacheStage
{
    private readonly SessionSnapshot _snapshot;
    private readonly PersistentCacheKey _keys;
    private readonly IRenderCacheStore _store;
    private long _hits;
    private long _builds;

    private RenderCacheStage(SessionSnapshot snapshot, IRenderCacheStore store, string? version)
    {
        _snapshot = snapshot;
        _store = store;
        _keys = new PersistentCacheKey(snapshot, version);
    }

    /// <summary>Gets how many pages and lists came from the store.</summary>
    internal long Hits => Interlocked.Read(ref _hits);

    /// <summary>Gets how many pages of slides were built, those that cannot be kept included.</summary>
    internal long Builds => Interlocked.Read(ref _builds);

    /// <summary>Creates the stage of a session, or <see langword="null"/> when its options have no store or something that no key describes.</summary>
    /// <param name="snapshot">The session.</param>
    /// <param name="version">The version of PowerSharp; <see langword="null"/> for the one that runs.</param>
    internal static RenderCacheStage? Create(SessionSnapshot snapshot, string? version = null)
    {
        return PersistentCacheKey.Allows(snapshot.Options) ? new RenderCacheStage(snapshot, snapshot.Options.Cache!, version) : null;
    }

    /// <summary>Gets the page of a request from the store, or builds it.</summary>
    internal ScenePage GetPage(PageBuildRequest request, ISceneBuilder builder, CancellationToken ct)
    {
        if (request is not { Page: { Kind: ScenePageKind.Slide, Step: null, SubPage: 0 }, Source: Slide slide, Shape: null, Part: null, Animation: null, ZoomPath.Count: 0, OmitBackground: false })
        {
            return builder.Build(request, ct);
        }

        RenderCacheKey? key = GetKey(() => _keys.ForSlide(slide));
        string[] sources = key is null ? [] : GetSources(slide);
        if (key is { } known && Find(known, sources, PageGeometry.GetInfo(request), ct) is { } found)
        {
            return new ScenePage(request.Page, found.List, new SceneMetrics(found.Elements, found.List.PageSize));
        }

        _ = Interlocked.Increment(ref _builds);
        ScenePage page = builder.Build(request, ct);
        if (key is { } missing && page.DroppedLinks.Count == 0 && page.ZoomDepth == 0)
        {
            CachingRenderer.Write(_store, missing, PersistentPageCodec.Write(missing, new PersistentContent(page.DisplayList, page.Metrics.Elements, 0), sources), ct);
        }

        return page;
    }

    /// <summary>Gets a list of the shapes of a master or layout from the store, or builds it.</summary>
    internal SharedSubList GetList(SceneCacheKey? key, SlideBase source, int part, PageBuildState page, Func<SharedSubList> build)
    {
        if (key is not { } inSession || !ReferenceEquals(page.Snapshot, _snapshot) || page.Request.Source is not Slide slide || GetKey(() => _keys.ForList(source, inSession, part)) is not { } known)
        {
            return build();
        }

        string[] sources = GetSources(slide);
        if (Find(known, sources, default, page.CancellationToken) is { } found)
        {
            return new SharedSubList(found.List, found.Shapes, [], [], found.Elements, [], []);
        }

        SharedSubList list = build();
        if (list is { Commands: { } commands, SubElements.Count: 0, Reports.Count: 0, DroppedLinks.Count: 0 })
        {
            CachingRenderer.Write(_store, known, PersistentPageCodec.Write(known, new PersistentContent(commands, list.Elements, list.Shapes), sources), page.CancellationToken);
        }

        return list;
    }

    private PersistentContent? Find(RenderCacheKey key, string[] sources, PageInfo info, CancellationToken ct)
    {
        if (CachingRenderer.Read(_store, key, ct) is not { } value || PersistentPageCodec.Read(key, value, sources, info, _snapshot) is not { } content)
        {
            return null;
        }

        _ = Interlocked.Increment(ref _hits);
        return content;
    }

    // Content that cannot be saved has no key; building it reports what is wrong with it.
    private RenderCacheKey? GetKey(Func<RenderCacheKey?> create)
    {
        try
        {
            return create();
        }
        catch (Exception exception) when (exception is not OperationCanceledException && !_snapshot.IsStale)
        {
            return null;
        }
    }

    private static string[] GetSources(Slide slide)
    {
        return [.. new SlideBase?[] { slide, slide.Layout, slide.Layout?.Master }.Select(static page => page is null ? string.Empty : ElementRef.Of(page).ToString())];
    }
}
