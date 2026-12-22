// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>A link region in default user space: y up, corners in the order of the region it came from.</summary>
internal readonly record struct PdfQuad(Vector2 TopLeft, Vector2 TopRight, Vector2 BottomRight, Vector2 BottomLeft);

/// <summary>The rectangle and the quadrilateral of a link region (spec 27 FR-PDF-230, FR-PDF-235).</summary>
internal static class QuadPointsBuilder
{
    private const float Tolerance = 0.01f;

    /// <summary>Gets the bounding box of a region as the lower left and upper right corner.</summary>
    public static (Vector2 Minimum, Vector2 Maximum) Bounds(in PdfQuad quad)
    {
        return (
            Vector2.Min(Vector2.Min(quad.TopLeft, quad.TopRight), Vector2.Min(quad.BottomRight, quad.BottomLeft)),
            Vector2.Max(Vector2.Max(quad.TopLeft, quad.TopRight), Vector2.Max(quad.BottomRight, quad.BottomLeft)));
    }

    /// <summary>Tells whether a region is an axis-aligned rectangle, which <c>/Rect</c> alone describes.</summary>
    public static bool IsAxisAligned(in PdfQuad quad)
    {
        return IsAlongAxis(quad.TopRight - quad.TopLeft) && IsAlongAxis(quad.BottomRight - quad.TopRight)
            && IsAlongAxis(quad.BottomLeft - quad.BottomRight) && IsAlongAxis(quad.TopLeft - quad.BottomLeft);
    }

    /// <summary>Gets the area of a region, 0 for a line or a point.</summary>
    public static double Area(in PdfQuad quad)
    {
        Vector2 across = quad.TopRight - quad.TopLeft;
        Vector2 down = quad.BottomLeft - quad.TopLeft;
        return Math.Abs(((double)across.X * down.Y) - ((double)across.Y * down.X));
    }

    /// <summary>Gets the eight numbers of <c>/QuadPoints</c>: counterclockwise from the lower left corner of the region (ISO 32000-2 Table 176).</summary>
    public static float[] Build(in PdfQuad quad)
    {
        return
        [
            quad.BottomLeft.X, quad.BottomLeft.Y, quad.BottomRight.X, quad.BottomRight.Y,
            quad.TopRight.X, quad.TopRight.Y, quad.TopLeft.X, quad.TopLeft.Y,
        ];
    }

    private static bool IsAlongAxis(Vector2 edge)
    {
        return Math.Abs(edge.X) <= Tolerance || Math.Abs(edge.Y) <= Tolerance;
    }
}
