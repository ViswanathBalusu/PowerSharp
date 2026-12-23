// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>An area on the reference grid or in the samples of a component; the right and bottom edges are outside.</summary>
/// <param name="X0">The first column.</param>
/// <param name="Y0">The first row.</param>
/// <param name="X1">The column behind the last one.</param>
/// <param name="Y1">The row behind the last one.</param>
internal readonly record struct JpxRectangle(long X0, long Y0, long X1, long Y1)
{
    /// <summary>Gets the number of columns.</summary>
    public long Width => X1 - X0;

    /// <summary>Gets the number of rows.</summary>
    public long Height => Y1 - Y0;

    /// <summary>Gets a value that tells whether there is nothing in the area.</summary>
    public bool IsEmpty => X1 <= X0 || Y1 <= Y0;

    /// <summary>Divides and rounds up.</summary>
    /// <param name="value">The dividend.</param>
    /// <param name="divisor">The divisor, above zero.</param>
    /// <returns>The quotient.</returns>
    public static long Divide(long value, long divisor)
    {
        return Math.DivRem(value, divisor, out long rest) + (rest > 0 ? 1 : 0);
    }

    /// <summary>Divides the coordinates and rounds them up, which gives the samples of a sub-sampled component (equation B-12).</summary>
    /// <param name="stepX">The horizontal divisor.</param>
    /// <param name="stepY">The vertical divisor.</param>
    /// <returns>The area.</returns>
    public JpxRectangle Divide(int stepX, int stepY)
    {
        return new JpxRectangle(Divide(X0, stepX), Divide(Y0, stepY), Divide(X1, stepX), Divide(Y1, stepY));
    }

    /// <summary>Gets the area of a sub-band or, without offsets, of a resolution level (equations B-14 and B-15).</summary>
    /// <param name="level">The number of decomposition levels.</param>
    /// <param name="offsetX">1 for a horizontal high-pass band.</param>
    /// <param name="offsetY">1 for a vertical high-pass band.</param>
    /// <returns>The area.</returns>
    public JpxRectangle Reduce(int level, int offsetX = 0, int offsetY = 0)
    {
        if (level == 0)
        {
            return this;
        }

        long half = 1L << (level - 1);
        long round = (1L << level) - 1;
        return new JpxRectangle(
            (X0 - (half * offsetX) + round) >> level,
            (Y0 - (half * offsetY) + round) >> level,
            (X1 - (half * offsetX) + round) >> level,
            (Y1 - (half * offsetY) + round) >> level);
    }

    /// <summary>Gets the common part of two areas.</summary>
    /// <param name="other">The other area.</param>
    /// <returns>The common part, which may be empty.</returns>
    public JpxRectangle Intersect(JpxRectangle other)
    {
        return new JpxRectangle(Math.Max(X0, other.X0), Math.Max(Y0, other.Y0), Math.Min(X1, other.X1), Math.Min(Y1, other.Y1));
    }
}
