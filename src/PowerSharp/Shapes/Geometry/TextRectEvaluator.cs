// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Evaluates the text rectangle of a geometry definition: step 5 of spec 09 section 6.4 (FR-SHP-136; ECMA-376 Part 1 section
/// 20.1.9.22, <c>a:rect</c>).
/// </summary>
/// <remarks>
/// The four values <c>l</c>, <c>t</c>, <c>r</c> and <c>b</c> are resolved in the final scope and in shape coordinates. A definition
/// without a rectangle has the full shape, from (0, 0) to (width, height). A rectangle whose right is left of its left, or whose
/// bottom is above its top, is normalized by swapping the two sides, so that left &lt;= right and top &lt;= bottom.
/// </remarks>
internal static class TextRectEvaluator
{
    /// <summary>Evaluates the text rectangle of a body.</summary>
    /// <param name="body">The compiled body of the definition.</param>
    /// <param name="slots">The evaluated guides of the definition.</param>
    /// <param name="width">The width of the shape in EMU.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <returns>The normalized text rectangle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    internal static EvaluatedRect Evaluate(GeometryBody body, ReadOnlySpan<double> slots, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body.TextRect is not { } rect)
        {
            return Normalize(0.0, 0.0, width, height);
        }

        return Normalize(
            SiteEvaluator.Read(rect[0], slots),
            SiteEvaluator.Read(rect[1], slots),
            SiteEvaluator.Read(rect[2], slots),
            SiteEvaluator.Read(rect[3], slots));
    }

    /// <summary>Makes a rectangle from two opposite corners so that left &lt;= right and top &lt;= bottom.</summary>
    /// <param name="left">The x of the left side as given.</param>
    /// <param name="top">The y of the top side as given.</param>
    /// <param name="right">The x of the right side as given.</param>
    /// <param name="bottom">The y of the bottom side as given.</param>
    /// <returns>The rectangle.</returns>
    internal static EvaluatedRect Normalize(double left, double top, double right, double bottom)
    {
        return new EvaluatedRect(
            right < left ? right : left,
            bottom < top ? bottom : top,
            right < left ? left : right,
            bottom < top ? top : bottom);
    }
}
