// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>A point in page, form or slide space, in points.</summary>
/// <param name="X">The horizontal coordinate.</param>
/// <param name="Y">The vertical coordinate.</param>
internal readonly record struct PdfPoint(double X, double Y);

/// <summary>
/// An affine transform with <see cref="double"/> coefficients, in the order of the PDF matrix <c>[a b c d e f]</c>: x' = ax + cy + e, y' = bx + dy + f
/// (ISO 32000-2 section 8.3.3).
/// </summary>
internal readonly record struct PdfMatrix(double A, double B, double C, double D, double E, double F)
{
    // Below this the transform maps the plane to a line for every purpose of a page: a unit becomes less than a millionth of a point.
    private const double SingularDeterminant = 1e-12;

    /// <summary>Gets the transform that changes nothing.</summary>
    public static PdfMatrix Identity { get; } = new(1, 0, 0, 1, 0, 0);

    /// <summary>Gets the determinant: the factor by which the transform scales areas, negative when it mirrors.</summary>
    public double Determinant => (A * D) - (B * C);

    /// <summary>Gets a value that tells whether the transform has an inverse and its coefficients are finite.</summary>
    public bool IsInvertible => double.IsFinite(E) && double.IsFinite(F) && Math.Abs(Determinant) is > SingularDeterminant and < double.PositiveInfinity;

    /// <summary>Gets the factor by which the transform scales lengths on average: the square root of the absolute determinant.</summary>
    public double MeanScale => Math.Sqrt(Math.Abs(Determinant));

    /// <summary>Combines two transforms: the first is applied before the second, as in M' = first x second.</summary>
    /// <param name="first">The transform applied first.</param>
    /// <param name="second">The transform applied to its result.</param>
    /// <returns>The product.</returns>
    public static PdfMatrix operator *(in PdfMatrix first, in PdfMatrix second)
    {
        return new PdfMatrix(
            (first.A * second.A) + (first.B * second.C),
            (first.A * second.B) + (first.B * second.D),
            (first.C * second.A) + (first.D * second.C),
            (first.C * second.B) + (first.D * second.D),
            (first.E * second.A) + (first.F * second.C) + second.E,
            (first.E * second.B) + (first.F * second.D) + second.F);
    }

    /// <summary>Reads a matrix.</summary>
    /// <param name="value">The value of a <c>/Matrix</c> entry.</param>
    /// <param name="resolve">Resolves an indirect value.</param>
    /// <returns>The matrix, or <see langword="null"/> when the value is not an array of six numbers.</returns>
    public static PdfMatrix? Read(PdfObject? value, Func<PdfObject?, PdfObject> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        if (resolve(value).AsArray() is not { Count: 6 } array)
        {
            return null;
        }

        Span<double> numbers = stackalloc double[6];
        for (int i = 0; i < numbers.Length; i++)
        {
            if (resolve(array[i]).AsNumber() is not { } number)
            {
                return null;
            }

            numbers[i] = number;
        }

        return new PdfMatrix(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5]);
    }

    /// <summary>Transforms a point.</summary>
    /// <param name="x">The horizontal coordinate.</param>
    /// <param name="y">The vertical coordinate.</param>
    /// <returns>The transformed point.</returns>
    public PdfPoint Transform(double x, double y)
    {
        return new PdfPoint((A * x) + (C * y) + E, (B * x) + (D * y) + F);
    }

    /// <summary>Transforms a point.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The transformed point.</returns>
    public PdfPoint Transform(PdfPoint point)
    {
        return Transform(point.X, point.Y);
    }

    /// <summary>Gets the smallest upright rectangle around a transformed rectangle.</summary>
    /// <param name="rectangle">The rectangle.</param>
    /// <returns>The bounds.</returns>
    public PdfRectangle TransformBounds(in PdfRectangle rectangle)
    {
        return PdfRectangle.Around(
        [
            Transform(rectangle.X0, rectangle.Y0),
            Transform(rectangle.X1, rectangle.Y0),
            Transform(rectangle.X1, rectangle.Y1),
            Transform(rectangle.X0, rectangle.Y1),
        ]);
    }

    /// <summary>Gets the inverse.</summary>
    /// <param name="inverse">The inverse, when there is one.</param>
    /// <returns>The value of <see cref="IsInvertible"/>.</returns>
    public bool TryInvert(out PdfMatrix inverse)
    {
        inverse = Identity;
        if (!IsInvertible)
        {
            return false;
        }

        double scale = 1 / Determinant;
        inverse = new PdfMatrix(
            D * scale,
            -B * scale,
            -C * scale,
            A * scale,
            ((C * F) - (D * E)) * scale,
            ((B * E) - (A * F)) * scale);
        return true;
    }
}

/// <summary>A rectangle by two corners; X0 is at most X1 and Y0 at most Y1 in a normalized one.</summary>
internal readonly record struct PdfRectangle(double X0, double Y0, double X1, double Y1)
{
    // No page is larger: the size that a user unit can give 14,400 units is far below it, and products of two such coordinates stay exact enough.
    private const double MaxCoordinate = 1e9;

    /// <summary>Gets the width.</summary>
    public double Width => X1 - X0;

    /// <summary>Gets the height.</summary>
    public double Height => Y1 - Y0;

    /// <summary>Gets a value that tells whether the rectangle has no area.</summary>
    public bool IsEmpty => !(X1 > X0 && Y1 > Y0);

    /// <summary>Reads a rectangle (ISO 32000-2 section 7.9.5) and normalizes it.</summary>
    /// <param name="value">The value: an array of four numbers, two opposite corners in any order.</param>
    /// <param name="resolve">Resolves an indirect value.</param>
    /// <returns>The rectangle, or <see langword="null"/> when the value is not one or its coordinates are absurd.</returns>
    public static PdfRectangle? Read(PdfObject? value, Func<PdfObject?, PdfObject> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        if (resolve(value).AsArray() is not { Count: >= 4 } array)
        {
            return null;
        }

        Span<double> numbers = stackalloc double[4];
        for (int i = 0; i < numbers.Length; i++)
        {
            if (resolve(array[i]).AsNumber() is not { } number || !(Math.Abs(number) <= MaxCoordinate))
            {
                return null;
            }

            numbers[i] = number;
        }

        return new PdfRectangle(
            Math.Min(numbers[0], numbers[2]), Math.Min(numbers[1], numbers[3]), Math.Max(numbers[0], numbers[2]), Math.Max(numbers[1], numbers[3]));
    }

    /// <summary>Gets the smallest rectangle around points.</summary>
    /// <param name="points">The points; at least one.</param>
    /// <returns>The rectangle.</returns>
    public static PdfRectangle Around(ReadOnlySpan<PdfPoint> points)
    {
        PdfPoint first = points[0];
        var result = new PdfRectangle(first.X, first.Y, first.X, first.Y);
        foreach (PdfPoint point in points[1..])
        {
            result = new PdfRectangle(Math.Min(result.X0, point.X), Math.Min(result.Y0, point.Y), Math.Max(result.X1, point.X), Math.Max(result.Y1, point.Y));
        }

        return result;
    }

    /// <summary>Gets the common part of two rectangles.</summary>
    /// <param name="other">The other rectangle.</param>
    /// <returns>The common part; empty when there is none.</returns>
    public PdfRectangle Intersect(in PdfRectangle other)
    {
        return new PdfRectangle(Math.Max(X0, other.X0), Math.Max(Y0, other.Y0), Math.Min(X1, other.X1), Math.Min(Y1, other.Y1));
    }
}
