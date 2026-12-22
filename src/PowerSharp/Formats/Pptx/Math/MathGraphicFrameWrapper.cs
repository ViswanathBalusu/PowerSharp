// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// What differs for math in tables and on notes pages (spec 19 section 6.2, SR-MTH-004, SR-MTH-005, T19.04.05). Both get the same block as a shape, a table around its <c>p:graphicFrame</c>, but a fallback
/// with linear text.
/// </summary>
/// <remarks>
/// A table has no fill that could hold a picture of the whole of it, and as text the other cells stay readable. For notes PowerPoint 16.0 (build 20625) writes linear text itself. The same build reads a table
/// with math in a block and keeps the block, and writes an edited table that had no fallback without a block.
/// </remarks>
internal static class MathGraphicFrameWrapper
{
    /// <summary>Tells whether the fallback of a shape can be a picture.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for a shape with text on a slide, layout or master.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    internal static bool CanBePicture(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape is AutoShape && shape.Tree?.Parent is not NotesSlide;
    }
}
