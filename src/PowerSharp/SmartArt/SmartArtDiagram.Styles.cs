// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.SmartArt;

// Spec 18 section 3.2 fixes both overloads with an optional parameter; their first parameters are unrelated types, so no call is ambiguous.
#pragma warning disable RS0026

/// <summary>Changing the layout, colors and quick style (spec 18 section 6.2, FR-SMA-054 to FR-SMA-056).</summary>
public sealed partial class SmartArtDiagram
{
    /// <summary>Changes the layout to one of the library. No node is deleted; nodes that the layout cannot show are hidden.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for the layout; the diagram is unchanged.</exception>
    public void SetLayout(SmartArtLayout layout, LayoutChangeOptions? options = null)
    {
        ChangeLayout(SmartArtLibraryEntries.Layout(options?.Library ?? SmartArtLibrary.BuiltIn, layout), options);
    }

    /// <summary>Changes the layout to a definition of the caller.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    public void SetLayout(LayoutDefinition definition, LayoutChangeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ChangeLayout(definition, options);
    }

    /// <summary>Changes the layout to the one of the built-in library that is ranked first for the nodes of the diagram (FR-SMA-262).</summary>
    /// <param name="options">How the layout is chosen; <see langword="null"/> for the defaults.</param>
    /// <returns>The recommendation that was applied.</returns>
    /// <exception cref="FeatureNotSupportedException">The library has no layout of the category; the diagram is unchanged.</exception>
    public LayoutRecommendation SetLayoutAutomatically(LayoutRecommendationOptions? options = null)
    {
        options ??= new LayoutRecommendationOptions();
        LayoutRecommendation chosen = LayoutRecommender.First(LayoutRecommender.Recommend(SmartArtLibrary.BuiltIn, LayoutRecommender.FeaturesOf(this), options), options);
        SetLayout(chosen.Layout);
        return chosen;
    }

    /// <summary>Changes the color style to one of the library.</summary>
    /// <param name="style">The color style.</param>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for the style; the diagram is unchanged.</exception>
    public void SetColorStyle(SmartArtColorStyle style)
    {
        SetColors(SmartArtLibraryEntries.Colors(SmartArtLibrary.BuiltIn, style));
    }

    /// <summary>Changes the colors to a definition of the caller.</summary>
    /// <param name="definition">The definition.</param>
    public void SetColors(ColorsDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ChangeDefinitions(
            (Definitions ?? SmartArtDefinitions.None).WithColors(definition),
            SmartArtStaleReason.DiagramFormatting,
            set => (set.ColorsTypeId, set.ColorsCategoryId) = (definition.UniqueId, SmartArtBuilder.CategoryOf(definition.Categories)));
    }

    /// <summary>Changes the quick style to one of the library.</summary>
    /// <param name="style">The quick style.</param>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for the style; the diagram is unchanged.</exception>
    public void SetQuickStyle(SmartArtQuickStyle style)
    {
        SetQuickStyle(SmartArtLibraryEntries.QuickStyle(SmartArtLibrary.BuiltIn, style));
    }

    /// <summary>Changes the quick style to a definition of the caller.</summary>
    /// <param name="definition">The definition.</param>
    public void SetQuickStyle(QuickStyleDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ChangeDefinitions(
            (Definitions ?? SmartArtDefinitions.None).WithQuickStyle(definition),
            SmartArtStaleReason.DiagramFormatting,
            set => (set.QuickStyleTypeId, set.QuickStyleCategoryId) = (definition.UniqueId, SmartArtBuilder.CategoryOf(definition.Categories)));
    }

    private void ChangeLayout(LayoutDefinition definition, LayoutChangeOptions? options)
    {
        using var batch = ChangeBatch.Begin(this);
        ChangeDefinitions(
            (Definitions ?? SmartArtDefinitions.None).WithLayout(definition),
            SmartArtStaleReason.Definition,
            set => (set.LayoutTypeId, set.LayoutCategoryId) = (definition.UniqueId, SmartArtBuilder.CategoryOf(definition.Categories)));
        if (options is { KeepNodeFormatting: false })
        {
            foreach (SmartArtPoint point in Data.Points.Where(static point => point.Type == PointType.Presentation).ToList())
            {
                SmartArtShapeFormat.Clear(point);
            }
        }

        _ = RebuildPresentation();
    }

    private void ChangeDefinitions(SmartArtDefinitions definitions, SmartArtStaleReason reason, Action<PointPropertySet> name)
    {
        SmartArtPoint document = Data.Points.FirstOrDefault(static point => point.Type == PointType.Document)
            ?? throw new InvalidOperationException("The data model of the diagram has no document point.");
        using var batch = ChangeBatch.Begin(this);

        // A rollback restores the member without its setter; the index forgets which nodes the layout shows either way.
        Data.OnIndexedChanging();
        _ = ModelProperty.Set(this, ref _definitions, definitions);
        name(document.PropertySet ??= new PointPropertySet());
        MarkStale(reason);
    }
}
