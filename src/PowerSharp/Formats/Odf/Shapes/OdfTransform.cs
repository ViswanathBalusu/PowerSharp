// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>
/// A <c>draw:transform</c> (FR-ODP-112): an affine map of the page, in EMU, with y pointing down: x' = A x + C y + E and y' = B x + D y + F.
/// </summary>
/// <remarks>
/// The operations apply to a point in the order they are listed, and <c>rotate</c> and <c>skewX</c> turn counterclockwise for a positive angle. Both were
/// checked against a document that LibreOffice 26.8 made: a rectangle of 5 cm by 2 cm turned by 30 degrees around its center is written as
/// <c>rotate (0.523598775598299) translate (…)</c>, and the image of the center under this reading is the center the shape has; the same holds for a sheared
/// rectangle with <c>skewX (…) rotate (…) translate (…)</c>. <c>skewY</c> is read with the same sign, which no producer file confirmed.
/// </remarks>
/// <param name="A">The x of the image of the x axis.</param>
/// <param name="B">The y of the image of the x axis.</param>
/// <param name="C">The x of the image of the y axis.</param>
/// <param name="D">The y of the image of the y axis.</param>
/// <param name="E">The horizontal translation in EMU.</param>
/// <param name="F">The vertical translation in EMU.</param>
internal readonly record struct OdfTransform(double A, double B, double C, double D, double E, double F)
{
    private const double SkewTolerance = 1e-4;

    /// <summary>The map that changes nothing.</summary>
    public static readonly OdfTransform Identity = new(1, 0, 0, 1, 0, 0);

    /// <summary>Reads the value of a <c>draw:transform</c> attribute.</summary>
    /// <param name="text">The value: a list of <c>rotate</c>, <c>scale</c>, <c>skewX</c>, <c>skewY</c>, <c>translate</c> and <c>matrix</c> with their arguments in parentheses.</param>
    /// <param name="transform">The composed map.</param>
    /// <returns><see langword="false"/> when the text is not such a list or the map is not finite.</returns>
    public static bool TryRead(ReadOnlySpan<char> text, out OdfTransform transform)
    {
        transform = Identity;
        Span<double> values = stackalloc double[6];
        bool any = false;
        while (true)
        {
            text = text.TrimStart(" \t\r\n,");
            if (text.IsEmpty)
            {
                return any && transform.IsFinite;
            }

            int open = text.IndexOf('(');
            int close = text.IndexOf(')');
            if (open <= 0 || close < open)
            {
                return false;
            }

            ReadOnlySpan<char> name = text[..open].TrimEnd();
            if (!TryReadArguments(name, text[(open + 1)..close], values, out int count) || !TryCreate(name, values[..count], out OdfTransform step))
            {
                return false;
            }

            transform = transform.Then(step);
            any = true;
            text = text[(close + 1)..];
        }
    }

    /// <summary>Applies another map after this one.</summary>
    /// <param name="next">The map that is applied second.</param>
    /// <returns>The composition.</returns>
    public OdfTransform Then(OdfTransform next)
    {
        return new OdfTransform(
            (next.A * A) + (next.C * B),
            (next.B * A) + (next.D * B),
            (next.A * C) + (next.C * D),
            (next.B * C) + (next.D * D),
            (next.A * E) + (next.C * F) + next.E,
            (next.B * E) + (next.D * F) + next.F);
    }

    /// <summary>
    /// Splits the map of a box into what the model holds: the unrotated box around the image of the center, a clockwise rotation and a horizontal flip
    /// (spec 23 section 6.3).
    /// </summary>
    /// <param name="box">The box before the map.</param>
    /// <param name="result">The transform.</param>
    /// <param name="skewed">Whether the axes of the image are not at right angles; that part of the map is dropped.</param>
    /// <returns><see langword="false"/> when the map flattens the box or the result is outside the coordinates of the model.</returns>
    /// <remarks>
    /// The model flips a shape before it turns it, and a horizontal flip turns the x axis around, so with a negative determinant the rotation is the direction
    /// opposite to the image of the x axis.
    /// </remarks>
    public bool TryDecompose(Rect2D box, out DeclaredTransform result, out bool skewed)
    {
        result = null!;
        skewed = false;
        double determinant = (A * D) - (B * C);
        double lengthX = Math.Sqrt((A * A) + (B * B));
        double lengthY = Math.Sqrt((C * C) + (D * D));
        if (!IsFinite || lengthX == 0 || lengthY == 0 || determinant == 0)
        {
            return false;
        }

        skewed = Math.Abs((A * C) + (B * D)) > SkewTolerance * lengthX * lengthY;
        bool flip = determinant < 0;
        double rotation = flip ? DeterministicMath.Atan2(-B, -A) : DeterministicMath.Atan2(B, A);
        double centerX = box.X.Emu + (box.Width.Emu / 2.0);
        double centerY = box.Y.Emu + (box.Height.Emu / 2.0);
        double width = box.Width.Emu * lengthX;
        double height = box.Height.Emu * (Math.Abs(determinant) / lengthX);
        double x = (A * centerX) + (C * centerY) + E - (width / 2);
        double y = (B * centerX) + (D * centerY) + F - (height / 2);
        if (!TryRound(x, out Length left) || !TryRound(y, out Length top) || !TryRound(width, out Length extentX) || !TryRound(height, out Length extentY)
            || extentX < Length.Zero || extentY < Length.Zero)
        {
            return false;
        }

        Angle angle = Angle.FromRadians(rotation).Normalize();
        result = new DeclaredTransform(new Point2D(left, top), new Size2D(extentX, extentY), angle == Angle.Zero ? null : angle, flip ? true : null, null);
        return true;
    }

    /// <summary>Applies the map to a point.</summary>
    /// <param name="x">The x of the point, replaced by that of its image.</param>
    /// <param name="y">The y of the point, replaced by that of its image.</param>
    /// <returns><see langword="false"/> when the image is outside the coordinates of the model; the point is unchanged.</returns>
    public bool TryApply(ref Length x, ref Length y)
    {
        if (!TryRound((A * x.Emu) + (C * y.Emu) + E, out Length mappedX) || !TryRound((B * x.Emu) + (D * y.Emu) + F, out Length mappedY))
        {
            return false;
        }

        x = mappedX;
        y = mappedY;
        return true;
    }

    private bool IsFinite => double.IsFinite(A) && double.IsFinite(B) && double.IsFinite(C) && double.IsFinite(D) && double.IsFinite(E) && double.IsFinite(F);

    /// <summary>Rounds a coordinate in EMU, half away from zero.</summary>
    /// <param name="value">The coordinate.</param>
    /// <param name="length">The rounded length.</param>
    /// <returns><see langword="false"/> when it is not a coordinate of the model.</returns>
    internal static bool TryRound(double value, out Length length)
    {
        length = default;
        if (!(Math.Abs(value) <= Length.MaxCoordinate.Emu))
        {
            return false;
        }

        length = new Length((long)Math.Round(value, MidpointRounding.AwayFromZero));
        return length.IsCoordinate;
    }

    private static bool TryReadArguments(ReadOnlySpan<char> name, ReadOnlySpan<char> text, Span<double> values, out int count)
    {
        count = 0;
        while (true)
        {
            text = text.TrimStart(" \t\r\n,");
            if (text.IsEmpty)
            {
                return true;
            }

            int end = text.IndexOfAny(" \t\r\n,");
            ReadOnlySpan<char> token = end < 0 ? text : text[..end];
            if (count == values.Length || !TryReadArgument(name, token, count, out values[count]))
            {
                return false;
            }

            count++;
            text = text[token.Length..];
        }
    }

    private static bool TryReadArgument(ReadOnlySpan<char> name, ReadOnlySpan<char> token, int position, out double value)
    {
        value = 0;
        if (name is "translate" || (name is "matrix" && position >= 4))
        {
            // A translation without a unit occurs for zero only.
            if (OdfLength.TryParse(token, out Length length))
            {
                value = length.Emu;
                return true;
            }

            return OdfNumber.TryParseDouble(token, out value) && value == 0;
        }

        if (name is "rotate" or "skewX" or "skewY" && !token.IsEmpty && char.IsAsciiLetter(token[^1]))
        {
            if (!OdfAngle.TryParse(token, unitlessIsTenthsOfDegree: false, out Angle angle, out _))
            {
                return false;
            }

            value = angle.Radians;
            return true;
        }

        return OdfNumber.TryParseDouble(token, out value) || double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryCreate(ReadOnlySpan<char> name, ReadOnlySpan<double> values, out OdfTransform step)
    {
        step = Identity;
        switch (name)
        {
            case "rotate" when values.Length == 1:
                (double sin, double cos) = DeterministicMath.SinCos(values[0]);
                step = new OdfTransform(cos, -sin, sin, cos, 0, 0);
                return true;
            case "scale" when values.Length is 1 or 2:
                step = new OdfTransform(values[0], 0, 0, values[^1], 0, 0);
                return true;
            case "skewX" when values.Length == 1:
                step = new OdfTransform(1, 0, -DeterministicMath.Tan(values[0]), 1, 0, 0);
                return true;
            case "skewY" when values.Length == 1:
                step = new OdfTransform(1, -DeterministicMath.Tan(values[0]), 0, 1, 0, 0);
                return true;
            case "translate" when values.Length is 1 or 2:
                step = new OdfTransform(1, 0, 0, 1, values[0], values.Length == 2 ? values[1] : 0);
                return true;
            case "matrix" when values.Length == 6:
                step = new OdfTransform(values[0], values[1], values[2], values[3], values[4], values[5]);
                return true;
            default:
                return false;
        }
    }
}
