// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Vision;

/// <summary>Renders a slide, or a part of it, for a vision model (FR-AIX-060): a scene, marks as its overlay, pixels and an encoded image.</summary>
internal static class VisionRenderer
{
    /// <summary>Renders a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    internal static VisionImage Render(Slide slide, VisionRenderOptions options, IFontProvider? fonts, CancellationToken ct)
    {
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        options.Validate();
        ISceneOverlay? below = options.DebugMarks ? new ShapeDebugMarks(slide, options.Render.Overlay) : options.Render.Overlay;
        MarkOverlay? overlay = options.Marks ? new MarkOverlay(below) : null;
        RenderOptions scene = options.Render with { Overlay = overlay ?? below };
        if (options.AnimationPosition is { } position)
        {
            scene = scene with { AnimationState = SlideTimeline.Compile(slide).Evaluate(position) };
        }

        IRenderCacheStore? store = scene.Cache;
        SlideSceneMemo? memo = null;
        SlideMemoKey? memoKey = null;
        SlideStamp stamp = default;
        ClockProbe? clock = null;
        if (store is not null)
        {
            memo = SlideSceneMemo.For(presentation);
            stamp = memo.StampOf(slide);
            memoKey = CachingRenderer.MemoKey(slide, options with { Render = (RenderOptions)CachingRenderer.ContentRequest(options.Render) }, options.Render, fonts);
            if (memoKey is { } known && memo.TryGet(known, out CachedVision? remembered)
                && CachingRenderer.ReadEncoded(store, remembered!.Key, remembered.Width, remembered.Height, ct) is { } data)
            {
                return Finish(new VisionImage(data, remembered.Width, remembered.Height, options.Format), slide, presentation.Version, options, remembered);
            }

            clock = new ClockProbe(scene.Time);
            scene = CachingRenderer.SceneOptions(scene) with { Time = clock };
        }

        using var dispatch = new RasterDispatch(presentation, RasterOf(options.Format, options.JpegQuality, options.Simulation), scene, fonts);
        (ScenePage built, VisionView view, IReadOnlyList<MarkMapEntry> entries) = BuildPage(dispatch.Session, slide, page, options, overlay, ct);
        var marks = new MarkMap(options.MarkScope, view.Width, view.Height, entries);
        if (store is not null && CachingRenderer.TryHash(built.DisplayList) is { } hash)
        {
            RenderCacheKey key = KeyOf(hash, view, options, dispatch);
            var computed = new CachedVision(key, view.Width, view.Height, view.ScaleX, view.Region, marks);
            if (memoKey is { } remember && !clock!.WasRead)
            {
                memo!.Set(remember, stamp, computed);
            }

            if (CachingRenderer.ReadEncoded(store, key, view.Width, view.Height, ct) is { } data)
            {
                return Finish(new VisionImage(data, view.Width, view.Height, options.Format), slide, dispatch.Session.PresentationVersion, options, computed);
            }

            using RenderedImage drawn = dispatch.Render(built, view.Region, view.Width, view.Height, ct);
            VisionImage fresh = new(drawn, options.Format, view.ScaleX, view.Region, ElementRef.Of(slide), marks)
            {
                Fingerprints = options.Marks ? null : SlideFingerprint.Of(slide),
            };
            CachingRenderer.WriteEncoded(store, key, view.Width, view.Height, fresh.Data, ct);
            return fresh;
        }

        using RenderedImage image = dispatch.Render(built, view.Region, view.Width, view.Height, ct);
        return new VisionImage(image, options.Format, view.ScaleX, view.Region, ElementRef.Of(slide), marks)
        {
            Fingerprints = options.Marks ? null : SlideFingerprint.Of(slide),
        };
    }

    /// <summary>Builds the page of an image. The marks are drawn by the overlay of the session only; without one, the entries have no badges.</summary>
    /// <param name="session">The session, whose options have the overlay.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="page">Its page.</param>
    /// <param name="options">The options of the image.</param>
    /// <param name="overlay">The overlay that gets the marks, or <see langword="null"/>.</param>
    /// <param name="ct">A token that cancels the building.</param>
    internal static (ScenePage Page, VisionView View, IReadOnlyList<MarkMapEntry> Entries) BuildPage(
        RenderSession session, Slide slide, PageRef page, VisionRenderOptions options, MarkOverlay? overlay, CancellationToken ct)
    {
        ScenePage built = session.BuildPage(page, ct);

        // Only a layout says where the parts of a chart are.
        RectangleF? part = options.Crop is { } crop ? ChartCropResolver.Find(slide, crop, built.Metrics, session, ct) : null;
        var view = VisionView.Create(built, options, part);
        IReadOnlyList<MarkMapEntry> entries = options.MarkScope == MarkScope.ChartElements
            ? MarkSelector.SelectParts(ChartMarkProvider.Find(slide, built.Metrics, session, options.MaxPointMarks, ct), view, options.MaxSummaryLength)
            : MarkSelector.Select(slide, built.Metrics, options.MarkScope, view, options.MaxSummaryLength, session.Options.AnimationState, options.MarkOnly);
        if (overlay is not null && entries.Count > 0)
        {
            List<PixelBounds> text = TextAreas.Find(built.DisplayList, view);
            entries = MarkPlacer.Place(entries, text, view.Width, view.Height);
            overlay.SetMarks(entries, view, options.MarkOutlines ? text : null);

            // The session kept the layout of the text and the shared content of the first build.
            built = session.BuildPage(page, ct);
        }

        return (built, view, entries);
    }

    private static VisionImage Finish(VisionImage data, Slide slide, long version, VisionRenderOptions options, CachedVision cached)
    {
        return new VisionImage(data.Data, data.Width, data.Height, data.Format)
        {
            Scale = cached.Scale,
            Region = cached.Region,
            DeckVersion = version,
            Slide = ElementRef.Of(slide),
            Marks = cached.Marks,
            Fingerprints = options.Marks ? null : SlideFingerprint.Of(slide),
        };
    }

    // The display list holds the marks too.
    private static RenderCacheKey KeyOf(UInt128 hash, VisionView view, VisionRenderOptions options, RasterDispatch dispatch)
    {
        RasterOptions raster = dispatch.Raster with { Width = view.Width, Height = view.Height, PreserveAspectRatio = false, Region = view.Region };
        return RenderCacheKey.ForImage(hash, raster, dispatch.BackendOptions.Limits, dispatch.EngineKind, options.Render.ApplyImageOrientation);
    }

    /// <summary>Gets the options of the pixels.</summary>
    internal static RasterOptions RasterOf(VisionImageFormat format, int jpegQuality, VisionSimulation simulation)
    {
        return new RasterOptions { Format = format == VisionImageFormat.Jpeg ? RasterFormat.Jpeg : RasterFormat.Png, JpegQuality = jpegQuality, Simulation = simulation };
    }
}

/// <summary>What is remembered of the picture of an unchanged slide: the key of its bytes and what goes with them.</summary>
internal sealed record CachedVision(RenderCacheKey Key, int Width, int Height, float Scale, RectangleF Region, MarkMap Marks);
