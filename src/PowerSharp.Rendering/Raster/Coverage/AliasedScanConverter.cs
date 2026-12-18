// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Raster.Execution;

namespace PowerSharp.Rendering.Raster.Coverage;

/// <summary>
/// The non-antialiased coverage of a path: a pixel is covered (255) or not (0) by the winding number of the path at the pixel centre
/// (spec 25 section 6.3 and FR-RAS-043, RR-RAS-011, RR-RAS-001, T25.01.05).
/// </summary>
/// <remarks>
/// <para>
/// <b>When it is used.</b> <see cref="IsAliased"/> is true when <c>RenderContext.Antialias</c> is false (set from
/// <c>RasterOptions.Antialias</c>) or the clip being rendered has its antialias flag off. The converter takes the fixed-point edges that
/// <see cref="EdgeClipper"/> leaves, the same input as <see cref="CellAccumulator"/>, and fills a <see cref="CellBuffer"/> that
/// <see cref="SweepRow"/> turns into <see cref="SpanList"/> spans, so a caller can switch between the two without changing anything else;
/// every span has coverage 255, so a non-antialiased clip leaves only 0 or 255.
/// </para>
/// <para>
/// <b>Sample points.</b> Pixel (i, j) covers [i, i + 1) × [j, j + 1) and its sample point is the centre (i + 0.5, j + 0.5), which is
/// (256 i + 128, 256 j + 128) in 24.8 fixed point (RR-RAS-001, RR-RAS-011). The winding number at a centre is the signed count of the edges
/// that cross the horizontal line of its row at or left of the centre. An edge crosses the row centre y_c when min(y0, y1) ≤ y_c &lt;
/// max(y0, y1): a centre exactly on the top end of an edge is crossed, one on the bottom end is not, which is the top rule. The edge
/// crosses it at x = x0 + (y_c − y0) × dx ÷ dy, and the pixels whose centre is at or right of that x, the first of which is
/// ceil((x − 128) ÷ 256), see its winding number change by ±1 (+1 for an edge that runs downward, as in <see cref="CellAccumulator"/>).
/// A centre exactly on a vertical or slanted edge therefore has the edge on its left or on its right: it counts the edge when the centre
/// is at or right of it. For a shape to the right of its left edge the centre is inside, and for a shape to the left of its right edge
/// the centre is outside, which is the left rule. Two shapes that share an edge never share a pixel and never miss one.
/// </para>
/// <para>
/// <b>Exactness.</b> The crossing is an exact rational number of the integer end points, and the first pixel is found with an exact
/// integer ceiling division in 64 bits, or in 128 bits for an edge that is more than 2^28 units (1,048,576 pixels) long or far from the
/// origin, so no rounding decides a pixel and every RID computes the same bits (RR-RAS-011). The crossings are stored as cells of a
/// <see cref="CellBuffer"/> with a cover of ±1 and an area of 0 at the column of the first pixel: the buffer sorts them by column,
/// sums those at the same column, moves the crossings left of its box to its first column and drops those at or right of its last, so
/// the work per edge is bounded by the rows of the box. The winding number of a pixel is the running sum of the covers of its row.
/// </para>
/// <para>
/// <b>Fill rules.</b> The winding number is mapped to the numerator of a fully covered or empty pixel and resolved by
/// <see cref="FillRuleResolver"/> like the antialiased sweep: <c>NonZero</c> covers a pixel whose winding number is not 0, <c>EvenOdd</c>
/// one whose winding number is odd. The parity of a sum does not depend on its magnitude, so an arbitrarily large winding number is
/// handled correctly, as is the sign of a winding number. A path of zero area has no row centre crossed by two edges that do not
/// cancel, so it draws nothing (FR-RAS-045).
/// </para>
/// <para>The converter has no state; the buffers belong to the caller and to one render on one thread.</para>
/// </remarks>
internal static class AliasedScanConverter
{
    // The sample point of a pixel inside the pixel: half a pixel in 1/256 units.
    private const int Centre = FixedPoint.One / 2;

    // Edges within these magnitudes use 64-bit products: (x − 128) × dy and t × dx are below 2^57.
    private const long NarrowLimit = 1L << 28;

    /// <summary>
    /// Tells whether coverage is decided at pixel centres: the output option <c>Antialias</c> of the render is off or the clip has its
    /// antialias flag off (FR-RAS-043, RR-RAS-011).
    /// </summary>
    /// <param name="context">The context of the render; its <c>Antialias</c> is the option of the render.</param>
    /// <param name="clipAntialias">The antialias flag of the clip, or <see langword="true"/> when no clip is involved.</param>
    /// <returns><see langword="true"/> when coverage is 0 or 255 by pixel-centre sampling.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal static bool IsAliased(RenderContext context, bool clipAntialias)
    {
        ArgumentNullException.ThrowIfNull(context);
        return !context.Antialias || !clipAntialias;
    }

    /// <summary>
    /// Resets <paramref name="crossings"/> to the rows of the edges inside <paramref name="clip"/> and adds the row-centre crossings of
    /// every edge to it.
    /// </summary>
    /// <param name="edges">The fixed-point edges of the path, as the edge clipper leaves them.</param>
    /// <param name="clip">The pixels the path may change; column <c>Right</c> and row <c>Bottom</c> are outside.</param>
    /// <param name="crossings">Receives the crossings; it is reset first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="crossings"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The crossings do not fit in the memory budget.</exception>
    internal static void Accumulate(ReadOnlySpan<FixedEdge> edges, in HandlerGuards.PixelBox clip, CellBuffer crossings)
    {
        ArgumentNullException.ThrowIfNull(crossings);
        long minY = long.MaxValue;
        long maxY = long.MinValue;
        foreach (FixedEdge edge in edges)
        {
            if (edge.Y0 == edge.Y1)
            {
                continue;
            }

            minY = Math.Min(minY, Math.Min(edge.Y0, edge.Y1));
            maxY = Math.Max(maxY, Math.Max(edge.Y0, edge.Y1));
        }

        int left = clip.Left;
        int right = Math.Max(clip.Left, clip.Right);
        if (minY > maxY || clip.Bottom <= clip.Top)
        {
            crossings.Reset(left, clip.Top, right, clip.Top);
            return;
        }

        // The rows whose centre lies in [minY, maxY): from the first row centre at or below minY to the last one above maxY.
        long firstRow = Math.Max(CeilDiv(minY - Centre, FixedPoint.One), clip.Top);
        long endRow = Math.Min(CeilDiv(maxY - Centre, FixedPoint.One), clip.Bottom);
        if (firstRow >= endRow)
        {
            crossings.Reset(left, clip.Top, right, clip.Top);
            return;
        }

        crossings.Reset(left, (int)firstRow, right, (int)endRow);
        if (left == right)
        {
            return;
        }

        foreach (FixedEdge edge in edges)
        {
            AddEdge(edge, crossings);
        }
    }

    /// <summary>Adds the crossings of one edge with the row centres of the buffer's box; the buffer is not reset.</summary>
    /// <param name="edge">The edge.</param>
    /// <param name="crossings">The crossings.</param>
    /// <exception cref="ArgumentNullException"><paramref name="crossings"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The crossings do not fit in the memory budget.</exception>
    internal static void AddEdge(FixedEdge edge, CellBuffer crossings)
    {
        ArgumentNullException.ThrowIfNull(crossings);
        if (edge.Y0 == edge.Y1 || crossings.Left >= crossings.Right)
        {
            return;
        }

        // Orient the edge to run downward; the winding change is +1 for an edge that was given downward and −1 for one given upward.
        bool downward = edge.Y1 > edge.Y0;
        long xa = downward ? edge.X0 : edge.X1;
        long ya = downward ? edge.Y0 : edge.Y1;
        long xb = downward ? edge.X1 : edge.X0;
        long yb = downward ? edge.Y1 : edge.Y0;
        int change = downward ? 1 : -1;

        // The rows whose centre y_c satisfies ya <= y_c < yb, within the box.
        long first = Math.Max(CeilDiv(ya - Centre, FixedPoint.One), crossings.Top);
        long last = Math.Min(CeilDiv(yb - Centre, FixedPoint.One) - 1, (long)crossings.Bottom - 1);
        if (first > last)
        {
            return;
        }

        long dx = xb - xa;
        long dy = yb - ya;
        bool wide = dy > NarrowLimit || Math.Abs(dx) > NarrowLimit || Math.Abs(xa) > NarrowLimit;
        for (long row = first; row <= last; row++)
        {
            long t = (row * FixedPoint.One) + Centre - ya;
            long column = wide ? FirstPixelWide(xa, dx, dy, t) : FirstPixel(xa, dx, dy, t);
            crossings.Add((int)Math.Clamp(column, int.MinValue, int.MaxValue), (int)row, change, 0);
        }
    }

    /// <summary>
    /// Replaces the contents of <paramref name="spans"/> with the covered spans of one row of <paramref name="crossings"/>; every span has
    /// coverage 255. A row outside the box of the buffer yields no spans.
    /// </summary>
    /// <param name="crossings">The crossings of the path, from <see cref="Accumulate"/>.</param>
    /// <param name="row">The row, from <see cref="CellBuffer.Top"/> up to but excluding <see cref="CellBuffer.Bottom"/>.</param>
    /// <param name="rule">The fill rule.</param>
    /// <param name="spans">Receives the spans; it is cleared first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="crossings"/> or <paramref name="spans"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/> is not <see cref="FillRule.NonZero"/> or <see cref="FillRule.EvenOdd"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The spans do not fit in the memory budget.</exception>
    internal static void SweepRow(CellBuffer crossings, int row, FillRule rule, SpanList spans)
    {
        ArgumentNullException.ThrowIfNull(crossings);
        ArgumentNullException.ThrowIfNull(spans);
        if (rule is not (FillRule.NonZero or FillRule.EvenOdd))
        {
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "The fill rule is not NonZero or EvenOdd.");
        }

        spans.Clear();
        int winding = 0;
        int start = crossings.Left;
        foreach (Cell crossing in crossings.GetRow(row))
        {
            // The pixels from the previous crossing up to this one have the winding number so far.
            if (crossing.Column > start && winding != 0)
            {
                spans.Add(start, crossing.Column - start, Coverage(rule, winding));
            }

            winding = unchecked(winding + crossing.Cover);
            start = crossing.Column;
        }

        // The pixels after the last crossing keep its winding number: 0 for a closed path inside the box, not 0 when parts of the path
        // right of the box were dropped.
        if (start < crossings.Right && winding != 0)
        {
            spans.Add(start, crossings.Right - start, Coverage(rule, winding));
        }
    }

    // 255 for a pixel that is inside under the rule, 0 for one outside; resolved like the antialiased sweep with the numerator of a
    // fully covered pixel. The even-odd parity and the non-zero test do not depend on the size of the winding number.
    private static byte Coverage(FillRule rule, int winding)
    {
        bool inside = rule == FillRule.EvenOdd ? (winding & 1) != 0 : winding != 0;
        return FillRuleResolver.Resolve(rule, inside ? FillRuleResolver.FullCoverage : 0);
    }

    // The first pixel whose centre is at or right of the crossing x = xa + t × dx ÷ dy: ceil((x − 128) ÷ 256), exact in 64 bits.
    private static long FirstPixel(long xa, long dx, long dy, long t)
    {
        long numerator = ((xa - Centre) * dy) + (t * dx);
        return CeilDiv(numerator, FixedPoint.One * dy);
    }

    // The same in 128 bits for edges whose products could overflow 64 bits.
    private static long FirstPixelWide(long xa, long dx, long dy, long t)
    {
        Int128 numerator = ((Int128)(xa - Centre) * dy) + ((Int128)t * dx);
        Int128 denominator = (Int128)FixedPoint.One * dy;
        Int128 quotient = numerator / denominator;
        if (numerator % denominator > 0)
        {
            quotient++;
        }

        return (long)Int128.Clamp(quotient, long.MinValue, long.MaxValue);
    }

    // ceil(a ÷ b) for b > 0, also for negative a.
    private static long CeilDiv(long a, long b)
    {
        long quotient = a / b;
        return a % b > 0 ? quotient + 1 : quotient;
    }
}
