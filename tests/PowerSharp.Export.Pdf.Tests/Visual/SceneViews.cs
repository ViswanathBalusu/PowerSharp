// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Testing.Visual.Pages;

/// <summary>How a conformance scene is compared with a viewer.</summary>
/// <param name="Dpi">The resolution of both sides.</param>
/// <param name="Enlarge">How many pixels each pixel of the pictures becomes in both directions, on both sides.</param>
/// <param name="Reason">Why it is not compared as it is at <see cref="VisualPages.Dpi"/>.</param>
internal readonly record struct SceneView(int Dpi, int Enlarge, string Reason);

/// <summary>
/// The scenes whose pages may differ from viewer to viewer by about one pixel along every edge (RR-PDF-001, RR-XPS-001). A scene is small and made of little but the edges that it is about, so
/// this one pixel is a large part of it at 150 DPI and hides what the test looks for. The width of such a difference is counted in pixels, that of a fault in points: at more pixels per point the
/// first shrinks and the second stays. These scenes are therefore compared at a higher resolution, by the same rules. Every other scene, and every deck, is compared at 150 DPI.
/// </summary>
internal static class SceneViews
{
    private const string Edges = "The standard leaves the coverage of a pixel on an edge to the viewer. Poppler moves edges that are parallel to an axis to whole pixels, draws no stroke or shape thinner than a pixel, and does not smooth the edges of shadings, tiles and hairlines; the rasterizer gives each pixel its exact share (FR-RAS-041, FR-RAS-112).";
    private const string Pictures = "The standard leaves the resampling of pictures to the viewer. Poppler puts the samples of an enlarged picture half a pixel of the picture from where they are, and has one filter for all interpolations.";
    private const string Tiles = "A viewer draws a tile of whole device pixels, as the rasterizer does (FR-RAS-137), but rounds in its own way, so tiles are up to two pixels apart.";

    private static readonly Dictionary<string, SceneView> s_views = Create();

    /// <summary>Gets the names in the table.</summary>
    public static IReadOnlyCollection<string> Names => s_views.Keys;

    /// <summary>Gets how a scene is compared.</summary>
    /// <param name="scene">The name of the scene.</param>
    public static SceneView Of(string scene)
    {
        return s_views.TryGetValue(scene, out SceneView view) ? view : new SceneView(VisualPages.Dpi, 1, string.Empty);
    }

    private static Dictionary<string, SceneView> Create()
    {
        var views = new Dictionary<string, SceneView>(StringComparer.Ordinal);
        Add(views, new SceneView(600, 1, Edges),
            "fill-shared-edges", "fill-slivers", "fill-subpixel-horizontal-edges", "fill-subpixel-vertical-edges", "fill-tiny-shapes",
            "stroke-dash-offsets", "stroke-hairline-rotation", "stroke-hairline-scale", "stroke-join-angles", "stroke-joins-caps-matrix",
            "paint-gradient-hard-stops", "paint-gradient-interpolation", "paint-linear-angled-transform", "paint-linear-extend-modes", "paint-radial-extend-modes", "paint-radial-focal-points",
            "paint-radial-two-circle", "paint-shape-gradient-concave", "paint-shape-gradient-convex", "paint-solid-alpha", "paint-sweep-center-position", "paint-sweep-equal-angles",
            "paint-sweep-extend-modes", "paint-sweep-full-range", "paint-sweep-partial-range", "paint-sweep-transform", "glyph-gradient-fill",
            "composite-operator-copy", "composite-operator-destination", "composite-operator-destination-atop", "composite-operator-destination-out", "composite-operator-destination-over",
            "composite-operator-plus-lighter", "composite-operator-source-atop", "composite-operator-source-out", "composite-operator-source-over", "composite-operator-xor");
        Add(views, new SceneView(600, 16, Pictures),
            "image-crop-transparent-padding", "image-effects-chains", "image-effects-each", "image-effects-extremes", "image-interpolation-quadruple", "image-opacity", "image-rotation-skew");
        Add(views, new SceneView(1200, 16, Pictures), "image-interpolation-identity", "image-interpolation-quarter");
        Add(views, new SceneView(1200, 8, Tiles + " " + Pictures), "paint-image-alignments", "paint-image-scale-transform", "paint-image-tile-modes", "paint-pattern-image");
        Add(views, new SceneView(1200, 1, Tiles + " " + Edges), "paint-pattern-sublist");
        Add(views, new SceneView(100, 1, "The rasterizer draws at most 8191 pixels in a direction, and the page has 56 inches."), "fill-large-page-far-corner");
        return views;
    }

    private static void Add(Dictionary<string, SceneView> views, SceneView view, params ReadOnlySpan<string> scenes)
    {
        foreach (string scene in scenes)
        {
            views.Add(scene, view);
        }
    }
}
