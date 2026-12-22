// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes;

namespace PowerSharp.Conversion;

/// <summary>Ready-made queries for shapes, placeholders and text bodies (spec 34 section 4.6, FR-LOW-100 to FR-LOW-106).</summary>
/// <remarks>Every query walks shapes in traversal order: slides in order, shapes in z-order, a group before its children.</remarks>
public static partial class PresentationQueries
{
    /// <summary>Finds the first shape of the slides whose alternative text equals <paramref name="altText"/> ordinally (FR-LOW-100).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="altText">The alternative text. A shape that declares none never matches.</param>
    /// <returns>The shape, or <see langword="null"/> when no shape matches. Layouts, masters and notes are not searched.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static Shape? FindShapeByAltText(this Presentation presentation, string altText)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(altText);
        foreach (SlideItem slide in PresentationTraversal.Slides(presentation))
        {
            if (FindShapeByAltText(slide.Slide, altText) is { } shape)
            {
                return shape;
            }
        }

        return null;
    }

    /// <summary>Finds the first shape of a page whose alternative text equals <paramref name="altText"/> ordinally (FR-LOW-100).</summary>
    /// <param name="page">The page.</param>
    /// <param name="altText">The alternative text. A shape that declares none never matches.</param>
    /// <returns>The shape, or <see langword="null"/> when no shape of the page matches.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static Shape? FindShapeByAltText(this SlideBase page, string altText)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(altText);
        foreach (ShapeItem item in PresentationTraversal.Shapes(page))
        {
            if (string.Equals(item.Shape.AltText, altText, StringComparison.Ordinal))
            {
                return item.Shape;
            }
        }

        return null;
    }

    /// <summary>Gets the placeholders of a page that have the given type, in z-order (FR-LOW-101).</summary>
    /// <param name="page">The page.</param>
    /// <param name="type">The placeholder type, matched exactly: <see cref="PlaceholderType.Title"/> does not match a centered title.</param>
    /// <returns>The placeholders; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<Shape> FindPlaceholders(this SlideBase page, PlaceholderType type)
    {
        ArgumentNullException.ThrowIfNull(page);
        var found = new List<Shape>();
        foreach (ShapeItem item in PresentationTraversal.Shapes(page))
        {
            if (item.Shape.Placeholder is { } placeholder && placeholder.Type == type)
            {
                found.Add(item.Shape);
            }
        }

        return found;
    }
}
