// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Text;

/// <summary>
/// Gets the rectangle of a shape that text is laid out in, before the insets (chapter 12 section 6.12, FR-LYT-240): the text rectangle of the
/// geometry (<c>a:rect</c>), or the whole shape without one. It is in points from the top left corner of the unrotated shape.
/// </summary>
internal static class TextRectangleProvider
{
    private const double EmuPerPoint = 12700;

    /// <summary>Gets the text rectangle of a geometry for one size of the shape.</summary>
    /// <param name="geometry">The geometry, or <see langword="null"/> for a plain rectangle such as a table cell.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="diagnostics">Receives what is wrong with the geometry.</param>
    /// <param name="cancellationToken">Cancels the evaluation.</param>
    internal static RectangleF Get(ShapeGeometry? geometry, Length width, Length height, DiagnosticsReporter? diagnostics = null, CancellationToken cancellationToken = default)
    {
        return geometry is null
            ? Whole(width.Emu, height.Emu)
            : Get(GeometryEvaluator.Evaluate(geometry, width, height, diagnostics, cancellationToken: cancellationToken), width, height);
    }

    /// <summary>Gets the text rectangle of an evaluated geometry.</summary>
    /// <param name="geometry">The geometry, evaluated for the size of the shape.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    internal static RectangleF Get(EvaluatedGeometry geometry, Length width, Length height)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        EvaluatedRect rect = geometry.TextRect;
        var result = new RectangleF(Points(rect.Left), Points(rect.Top), Points(rect.Width), Points(rect.Height));

        // Formulas can divide by zero or leave the range of the format.
        return result.IsFinite ? result : Whole(width.Emu, height.Emu);
    }

    private static RectangleF Whole(long width, long height)
    {
        return new RectangleF(0, 0, Points(Math.Abs((double)width)), Points(Math.Abs((double)height)));
    }

    private static float Points(double emu)
    {
        return (float)(emu / EmuPerPoint);
    }
}
