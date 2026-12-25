// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.SmartArt;

// Spec 18 section 3.2 fixes both overloads with an optional parameter; their first parameters are unrelated types, so no call is ambiguous.
#pragma warning disable RS0026

/// <summary>Creating diagrams (spec 18 section 6.11, FR-SMA-007).</summary>
public static class SmartArtShapeCollectionExtensions
{
    /// <summary>Adds a diagram with a layout of the library.</summary>
    /// <param name="shapes">The collection, which belongs to a presentation.</param>
    /// <param name="bounds">The place and size of the frame.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="options">The styles and nodes; <see langword="null"/> for the defaults.</param>
    /// <returns>The new frame; its drawing is absent.</returns>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for the layout or a style; nothing is added.</exception>
    public static SmartArtFrame AddSmartArt(
        this ShapeCollection shapes,
        Rect2D bounds,
        SmartArtLayout layout = SmartArtLayout.BasicBlockList,
        SmartArtCreateOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        options ??= new SmartArtCreateOptions();
        SmartArtLibrary library = options.Library ?? SmartArtLibrary.BuiltIn;
        return Create(shapes, bounds, SmartArtLibraryEntries.Layout(library, layout), library, options);
    }

    /// <summary>Adds a diagram with a layout definition of the caller.</summary>
    /// <param name="shapes">The collection, which belongs to a presentation.</param>
    /// <param name="bounds">The place and size of the frame.</param>
    /// <param name="layout">The layout definition.</param>
    /// <param name="options">The styles and nodes; <see langword="null"/> for the defaults.</param>
    /// <returns>The new frame; its drawing is absent.</returns>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for a style; nothing is added.</exception>
    public static SmartArtFrame AddSmartArt(this ShapeCollection shapes, Rect2D bounds, LayoutDefinition layout, SmartArtCreateOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(layout);
        options ??= new SmartArtCreateOptions();
        return Create(shapes, bounds, layout, options.Library ?? SmartArtLibrary.BuiltIn, options);
    }

    /// <summary>Adds a diagram of nodes with the layout that <see cref="SmartArtLibrary.RecommendLayouts"/> ranks first for them (FR-SMA-262).</summary>
    /// <param name="shapes">The collection, which belongs to a presentation.</param>
    /// <param name="bounds">The place and size of the frame.</param>
    /// <param name="nodes">The nodes.</param>
    /// <param name="auto">How the layout is chosen.</param>
    /// <param name="options">The styles; its nodes are not used. <see langword="null"/> for the defaults.</param>
    /// <returns>The new frame and the recommendation that gave its layout.</returns>
    /// <exception cref="FeatureNotSupportedException">The library has no layout of the category, or no definition for a style; nothing is added.</exception>
    public static (SmartArtFrame Frame, LayoutRecommendation Recommendation) AddSmartArt(
        this ShapeCollection shapes,
        Rect2D bounds,
        IReadOnlyList<SmartArtNodeSpec> nodes,
        LayoutRecommendationOptions auto,
        SmartArtCreateOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(auto);
        options ??= new SmartArtCreateOptions();
        SmartArtLibrary library = options.Library ?? SmartArtLibrary.BuiltIn;
        LayoutRecommendation chosen = LayoutRecommender.First(library.RecommendLayouts(nodes, auto), auto);
        SmartArtFrame frame = Create(shapes, bounds, SmartArtLibraryEntries.Layout(library, chosen.Layout), library, options with { Nodes = nodes });
        return (frame, chosen);
    }

    private static SmartArtFrame Create(ShapeCollection shapes, Rect2D bounds, LayoutDefinition layout, SmartArtLibrary library, SmartArtCreateOptions options)
    {
        ColorsDefinition colors = SmartArtLibraryEntries.Colors(library, options.ColorStyle);
        QuickStyleDefinition quickStyle = SmartArtLibraryEntries.QuickStyle(library, options.QuickStyle);
        return SmartArtBuilder.Create(shapes, bounds, layout, quickStyle, colors, library, options);
    }
}
