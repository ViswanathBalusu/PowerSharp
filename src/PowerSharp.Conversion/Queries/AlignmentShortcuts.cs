// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;

namespace PowerSharp.Conversion;

// FR-LOW-106: forwards to the alignment API of spec 09 section 6.13 and adds no logic.
public static partial class PresentationQueries
{
    /// <summary>Aligns shapes of a page: <see cref="ShapeTree.Align"/> of the page's shape tree (FR-LOW-106).</summary>
    /// <param name="page">The page.</param>
    /// <param name="shapes">The shapes.</param>
    /// <param name="alignment">The alignment.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static void AlignShapes(this SlideBase page, IReadOnlyList<Shape> shapes, ShapeAlignment alignment, AlignOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        page.Shapes.Align(shapes, alignment, options);
    }

    /// <summary>Distributes shapes of a page: <see cref="ShapeTree.Distribute"/> of the page's shape tree (FR-LOW-106).</summary>
    /// <param name="page">The page.</param>
    /// <param name="shapes">The shapes.</param>
    /// <param name="direction">The direction.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public static void DistributeShapes(this SlideBase page, IReadOnlyList<Shape> shapes, DistributeDirection direction, DistributeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        page.Shapes.Distribute(shapes, direction, options);
    }
}
