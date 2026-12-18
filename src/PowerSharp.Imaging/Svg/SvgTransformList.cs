// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// Transform lists of SVG (spec 14 section 6.9, FR-IMG-506): the <c>transform</c> attribute and the <c>gradientTransform</c> and
/// <c>patternTransform</c> attributes, which share the syntax, and the <c>transform-origin</c> property of SVG 2.
/// </summary>
/// <remarks>
/// <para>
/// A list is <c>matrix(a b c d e f)</c>, <c>translate(tx [ty])</c>, <c>scale(sx [sy])</c>, <c>rotate(angle [cx cy])</c>,
/// <c>skewX(angle)</c> and <c>skewY(angle)</c>, separated by whitespace and/or a comma, or by nothing. Arguments are separated by
/// whitespace and/or a comma; the numbers follow <see cref="SvgNumber"/>. The functions apply from right to left as SVG defines it
/// (the list <c>A B</c> is the matrix product A × B). Function names are matched ignoring ASCII case, as in CSS Transforms. Angles
/// are in degrees or carry a CSS angle unit (<c>deg</c>, <c>grad</c>, <c>rad</c>, <c>turn</c>) and translations may carry an absolute
/// length unit (<c>px</c>, <c>pt</c>, <c>pc</c>, <c>mm</c>, <c>cm</c>, <c>in</c>), as CSS Transforms allows for the SVG 2 attribute.
/// </para>
/// <para>
/// The matrix is computed in double precision with a fixed order of operations and converted to <see cref="float"/> once. Sines and
/// cosines come from <see cref="DeterministicMath"/>, with exact results at multiples of 90°, so that <c>rotate(90)</c> has entries 0, 1
/// and -1 and results do not depend on the platform. Negative zero is stored as zero.
/// </para>
/// <para>
/// A list in error (an unknown function, a wrong number of arguments, a character that does not belong, a result that is not finite,
/// or <c>skewX(90)</c>) is not applied: <see cref="TryParse(ReadOnlySpan{char}, out Matrix3x2)"/> returns <see langword="false"/> with
/// the identity and the caller treats the attribute as absent and may report it. An empty list is the identity. A matrix that cannot
/// be inverted (<c>scale(0)</c>) is a valid result; it is for the stage that draws to disable the element.
/// </para>
/// </remarks>
internal static class SvgTransformList
{
    private const int MaxArguments = 6;

    /// <summary>Parses a transform list.</summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="matrix">The matrix of the list; the identity when the list is in error.</param>
    /// <returns><see langword="true"/> when the list is valid (an empty list is).</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, out Matrix3x2 matrix)
    {
        return TryParse(text, 0.0, 0.0, out matrix);
    }

    /// <summary>Parses a transform list that applies about an origin: the matrix is T(origin) × list × T(−origin) (SVG 2 <c>transform-origin</c>).</summary>
    /// <param name="text">The attribute value.</param>
    /// <param name="originX">The x coordinate of the origin in user units.</param>
    /// <param name="originY">The y coordinate of the origin in user units.</param>
    /// <param name="matrix">The matrix; the identity when the list is in error.</param>
    /// <returns><see langword="true"/> when the list is valid.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, double originX, double originY, out Matrix3x2 matrix)
    {
        matrix = Matrix3x2.Identity;
        if (!TryParseList(text, out Affine2D list))
        {
            return false;
        }

        Affine2D result = list;
        if (originX != 0.0 || originY != 0.0)
        {
            result = Affine2D.Multiply(Affine2D.Multiply(Affine2D.FromTranslation(originX, originY), list), Affine2D.FromTranslation(-originX, -originY));
        }

        Matrix3x2 converted = result.ToMatrix();
        if (!float.IsFinite(converted.M11) || !float.IsFinite(converted.M12) || !float.IsFinite(converted.M21)
            || !float.IsFinite(converted.M22) || !float.IsFinite(converted.M31) || !float.IsFinite(converted.M32))
        {
            return false;
        }

        matrix = converted;
        return true;
    }

    /// <summary>
    /// Gets the transform of an element: its <c>transform</c> attribute applied about its <c>transform-origin</c> (default <c>0 0</c>,
    /// the value of the SVG 2 user-agent style sheet). Percentages of <c>transform-origin</c> refer to the reference box
    /// <c>view-box</c>, the nearest viewport with its origin at (0, 0) and the size of its <c>viewBox</c>
    /// (<see cref="SvgLengthContext.ViewportWidth"/> and <see cref="SvgLengthContext.ViewportHeight"/>), the initial value of
    /// <c>transform-box</c>.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="style">The style of the element.</param>
    /// <param name="context">The length context of the element.</param>
    /// <param name="transform">The transform; the identity when the element has none or it is in error.</param>
    /// <returns><see langword="false"/> when the element has a <c>transform</c> attribute that is in error.</returns>
    internal static bool TryGetElementTransform(SvgElement element, SvgStyle style, in SvgLengthContext context, out Matrix3x2 transform)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        transform = Matrix3x2.Identity;
        if (!element.TryGetAttribute("transform", out string? text))
        {
            return true;
        }

        if (!TryResolveOrigin(style.GetValue(CssProperty.TransformOrigin), context, 0.0, 0.0, context.ViewportWidth, context.ViewportHeight, out double originX, out double originY))
        {
            // An invalid transform-origin is no declaration, and the property takes its initial value.
            originX = 0.0;
            originY = 0.0;
        }

        return TryParse(text, originX, originY, out transform);
    }

    /// <summary>
    /// Resolves a <c>transform-origin</c> value (CSS Transforms 1 section 6): one to three values, each a keyword (<c>left</c>,
    /// <c>center</c>, <c>right</c>, <c>top</c>, <c>bottom</c>), a length or a percentage of the reference box; the third value is the z
    /// offset, which two-dimensional transforms ignore. Keywords may come in either order when both are keywords.
    /// </summary>
    /// <param name="text">The value.</param>
    /// <param name="context">The length context, for <c>em</c> and <c>ex</c>.</param>
    /// <param name="boxX">The left edge of the reference box.</param>
    /// <param name="boxY">The top edge of the reference box.</param>
    /// <param name="boxWidth">The width of the reference box, which percentages of x refer to.</param>
    /// <param name="boxHeight">The height of the reference box, which percentages of y refer to.</param>
    /// <param name="x">The x coordinate of the origin in user units.</param>
    /// <param name="y">The y coordinate of the origin in user units.</param>
    /// <returns><see langword="true"/> when the value is valid.</returns>
    internal static bool TryResolveOrigin(ReadOnlySpan<char> text, in SvgLengthContext context, double boxX, double boxY, double boxWidth, double boxHeight, out double x, out double y)
    {
        x = 0.0;
        y = 0.0;
        int position = 0;
        if (!TryReadOriginValue(text, ref position, out OriginKind first, out SvgLength firstLength))
        {
            return false;
        }

        bool hasSecond = TryReadOriginValue(text, ref position, out OriginKind second, out SvgLength secondLength);
        if (hasSecond && TryReadOriginValue(text, ref position, out OriginKind third, out SvgLength thirdLength)
            && (third != OriginKind.Length || thirdLength.Unit == SvgLengthUnit.Percent))
        {
            // The third value is the z offset: a length that is not a percentage; nothing may follow it.
            return false;
        }

        SvgNumber.SkipWhitespace(text, ref position);
        if (position != text.Length)
        {
            return false;
        }

        OriginKind horizontal = first;
        SvgLength horizontalLength = firstLength;
        OriginKind vertical = second;
        SvgLength verticalLength = secondLength;
        if (!hasSecond)
        {
            // A single value is the horizontal position, unless it is a vertical keyword; the other position is the centre.
            horizontal = first is OriginKind.Top or OriginKind.Bottom ? OriginKind.Center : first;
            horizontalLength = firstLength;
            vertical = first is OriginKind.Top or OriginKind.Bottom ? first : OriginKind.Center;
            verticalLength = default;
        }
        else if (!(first is OriginKind.Left or OriginKind.Right or OriginKind.Center or OriginKind.Length
                   && second is OriginKind.Top or OriginKind.Bottom or OriginKind.Center or OriginKind.Length))
        {
            // 'top left': two keywords in the other order.
            if (first is not (OriginKind.Top or OriginKind.Bottom or OriginKind.Center)
                || second is not (OriginKind.Left or OriginKind.Right or OriginKind.Center))
            {
                return false;
            }

            horizontal = second;
            horizontalLength = secondLength;
            vertical = first;
            verticalLength = firstLength;
        }

        x = ResolveOrigin(horizontal, horizontalLength, SvgLengthAxis.X, boxX, boxWidth, context);
        y = ResolveOrigin(vertical, verticalLength, SvgLengthAxis.Y, boxY, boxHeight, context);
        return double.IsFinite(x) && double.IsFinite(y);
    }

    private static double ResolveOrigin(OriginKind kind, SvgLength length, SvgLengthAxis axis, double boxStart, double boxSize, in SvgLengthContext context)
    {
        switch (kind)
        {
            case OriginKind.Left or OriginKind.Top:
                return boxStart;
            case OriginKind.Right or OriginKind.Bottom:
                return boxStart + boxSize;
            case OriginKind.Center:
                return boxStart + (boxSize / 2.0);
            default:
                return length.Unit == SvgLengthUnit.Percent
                    ? boxStart + (length.Value / 100.0 * boxSize)
                    : boxStart + context.Resolve(length, axis);
        }
    }

    private static bool TryReadOriginValue(ReadOnlySpan<char> text, ref int position, out OriginKind kind, out SvgLength length)
    {
        kind = OriginKind.Center;
        length = default;
        int index = position;
        SvgNumber.SkipWhitespace(text, ref index);
        if (index >= text.Length)
        {
            return false;
        }

        if (char.IsAsciiLetter(text[index]))
        {
            int start = index;
            while (index < text.Length && char.IsAsciiLetter(text[index]))
            {
                index++;
            }

            ReadOnlySpan<char> word = text[start..index];
            if (word.Equals("left", StringComparison.OrdinalIgnoreCase))
            {
                kind = OriginKind.Left;
            }
            else if (word.Equals("right", StringComparison.OrdinalIgnoreCase))
            {
                kind = OriginKind.Right;
            }
            else if (word.Equals("top", StringComparison.OrdinalIgnoreCase))
            {
                kind = OriginKind.Top;
            }
            else if (word.Equals("bottom", StringComparison.OrdinalIgnoreCase))
            {
                kind = OriginKind.Bottom;
            }
            else if (word.Equals("center", StringComparison.OrdinalIgnoreCase))
            {
                kind = OriginKind.Center;
            }
            else
            {
                return false;
            }
        }
        else
        {
            if (!SvgLength.TryRead(text, ref index, out length))
            {
                return false;
            }

            kind = OriginKind.Length;
        }

        // Values are separated by whitespace.
        if (index < text.Length && !SvgNumber.IsWhitespace(text[index]))
        {
            return false;
        }

        position = index;
        return true;
    }

    private static bool TryParseList(ReadOnlySpan<char> text, out Affine2D list)
    {
        list = Affine2D.Identity;
        int position = 0;
        SvgNumber.SkipWhitespace(text, ref position);
        Span<double> arguments = stackalloc double[MaxArguments];
        while (position < text.Length)
        {
            if (!TryReadFunction(text, ref position, arguments, out Affine2D transform))
            {
                list = Affine2D.Identity;
                return false;
            }

            list = Affine2D.Multiply(list, transform);
            bool comma = SvgNumber.SkipSeparator(text, ref position);
            if (comma && position >= text.Length)
            {
                list = Affine2D.Identity;
                return false;
            }
        }

        return true;
    }

    private static bool TryReadFunction(ReadOnlySpan<char> text, ref int position, Span<double> arguments, out Affine2D transform)
    {
        transform = Affine2D.Identity;
        int start = position;
        while (position < text.Length && char.IsAsciiLetter(text[position]))
        {
            position++;
        }

        ReadOnlySpan<char> name = text[start..position];
        FunctionKind function = GetFunction(name);
        if (function == FunctionKind.None)
        {
            return false;
        }

        SvgNumber.SkipWhitespace(text, ref position);
        if (position >= text.Length || text[position] != '(')
        {
            return false;
        }

        position++;
        SvgNumber.SkipWhitespace(text, ref position);
        int count = 0;
        while (true)
        {
            if (count >= MaxArguments || !TryReadArgument(text, ref position, GetArgumentKind(function, count), out double value))
            {
                return false;
            }

            arguments[count++] = value;
            bool comma = SvgNumber.SkipSeparator(text, ref position);
            if (position >= text.Length)
            {
                return false;
            }

            if (text[position] == ')')
            {
                if (comma)
                {
                    return false;
                }

                position++;
                break;
            }
        }

        return TryBuild(function, arguments[..count], out transform);
    }

    private static bool TryBuild(FunctionKind function, ReadOnlySpan<double> a, out Affine2D transform)
    {
        transform = Affine2D.Identity;
        switch (function)
        {
            case FunctionKind.Matrix when a.Length == 6:
                transform = new Affine2D(a[0], a[1], a[2], a[3], a[4], a[5]);
                break;
            case FunctionKind.Translate when a.Length is 1 or 2:
                transform = Affine2D.FromTranslation(a[0], a.Length == 2 ? a[1] : 0.0);
                break;
            case FunctionKind.Scale when a.Length is 1 or 2:
                transform = new Affine2D(a[0], 0.0, 0.0, a.Length == 2 ? a[1] : a[0], 0.0, 0.0);
                break;
            case FunctionKind.Rotate when a.Length is 1 or 3:
                (double sin, double cos) = SinCosDegrees(a[0]);
                transform = new Affine2D(cos, sin, -sin, cos, 0.0, 0.0);
                if (a.Length == 3)
                {
                    transform = Affine2D.Multiply(Affine2D.Multiply(Affine2D.FromTranslation(a[1], a[2]), transform), Affine2D.FromTranslation(-a[1], -a[2]));
                }

                break;
            case FunctionKind.SkewX when a.Length == 1:
                (double sinX, double cosX) = SinCosDegrees(a[0]);
                transform = new Affine2D(1.0, 0.0, sinX / cosX, 1.0, 0.0, 0.0);
                break;
            case FunctionKind.SkewY when a.Length == 1:
                (double sinY, double cosY) = SinCosDegrees(a[0]);
                transform = new Affine2D(1.0, sinY / cosY, 0.0, 1.0, 0.0, 0.0);
                break;
            default:
                return false;
        }

        return transform.IsFinite;
    }

    internal static (double Sin, double Cos) SinCosDegrees(double degrees)
    {
        // The remainder by 360 is exact in IEEE arithmetic, so the reduction does not add error; multiples of 90 are decided exactly.
        double reduced = degrees % 360.0;
        if (reduced % 90.0 == 0.0)
        {
            return (int)(reduced / 90.0) switch
            {
                0 => (0.0, 1.0),
                1 or -3 => (1.0, 0.0),
                2 or -2 => (0.0, -1.0),
                _ => (-1.0, 0.0),
            };
        }

        return DeterministicMath.SinCos(reduced * Math.PI / 180.0);
    }

    private static bool TryReadArgument(ReadOnlySpan<char> text, ref int position, ArgumentKind kind, out double value)
    {
        value = 0.0;
        int index = position;
        if (kind == ArgumentKind.Length)
        {
            if (!SvgLength.TryRead(text, ref index, out SvgLength length) || length.Unit is SvgLengthUnit.Em or SvgLengthUnit.Ex or SvgLengthUnit.Percent)
            {
                return false;
            }

            value = length.Value * SvgUnits.GetAbsoluteFactor(length.Unit);
        }
        else
        {
            if (!SvgNumber.TryRead(text, ref index, out value))
            {
                return false;
            }

            if (kind == ArgumentKind.Angle && !TryApplyAngleUnit(text, ref index, ref value))
            {
                return false;
            }
        }

        if (!double.IsFinite(value))
        {
            return false;
        }

        position = index;
        return true;
    }

    private static bool TryApplyAngleUnit(ReadOnlySpan<char> text, ref int index, ref double value)
    {
        int start = index;
        while (index < text.Length && char.IsAsciiLetter(text[index]))
        {
            index++;
        }

        ReadOnlySpan<char> unit = text[start..index];
        if (unit.Length == 0 || unit.Equals("deg", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (unit.Equals("grad", StringComparison.OrdinalIgnoreCase))
        {
            value *= 0.9;
        }
        else if (unit.Equals("rad", StringComparison.OrdinalIgnoreCase))
        {
            value = value * 180.0 / Math.PI;
        }
        else if (unit.Equals("turn", StringComparison.OrdinalIgnoreCase))
        {
            value *= 360.0;
        }
        else
        {
            return false;
        }

        return true;
    }

    private static FunctionKind GetFunction(ReadOnlySpan<char> name)
    {
        if (name.Equals("matrix", StringComparison.OrdinalIgnoreCase))
        {
            return FunctionKind.Matrix;
        }

        if (name.Equals("translate", StringComparison.OrdinalIgnoreCase))
        {
            return FunctionKind.Translate;
        }

        if (name.Equals("scale", StringComparison.OrdinalIgnoreCase))
        {
            return FunctionKind.Scale;
        }

        if (name.Equals("rotate", StringComparison.OrdinalIgnoreCase))
        {
            return FunctionKind.Rotate;
        }

        if (name.Equals("skewX", StringComparison.OrdinalIgnoreCase))
        {
            return FunctionKind.SkewX;
        }

        return name.Equals("skewY", StringComparison.OrdinalIgnoreCase) ? FunctionKind.SkewY : FunctionKind.None;
    }

    private static ArgumentKind GetArgumentKind(FunctionKind function, int index)
    {
        return function switch
        {
            FunctionKind.Translate => ArgumentKind.Length,
            FunctionKind.Rotate => index == 0 ? ArgumentKind.Angle : ArgumentKind.Length,
            FunctionKind.SkewX or FunctionKind.SkewY => ArgumentKind.Angle,
            _ => ArgumentKind.Number,
        };
    }

    private enum FunctionKind : byte
    {
        None,
        Matrix,
        Translate,
        Scale,
        Rotate,
        SkewX,
        SkewY,
    }

    private enum ArgumentKind : byte
    {
        Number,
        Length,
        Angle,
    }

    private enum OriginKind : byte
    {
        Left,
        Right,
        Top,
        Bottom,
        Center,
        Length,
    }

    /// <summary>An affine transform in the notation of SVG, <c>x' = a x + c y + e</c> and <c>y' = b x + d y + f</c>, in double precision.</summary>
    private readonly record struct Affine2D(double A, double B, double C, double D, double E, double F)
    {
        internal static Affine2D Identity => new(1.0, 0.0, 0.0, 1.0, 0.0, 0.0);

        internal bool IsFinite => double.IsFinite(A) && double.IsFinite(B) && double.IsFinite(C) && double.IsFinite(D) && double.IsFinite(E) && double.IsFinite(F);

        internal static Affine2D FromTranslation(double x, double y)
        {
            return new Affine2D(1.0, 0.0, 0.0, 1.0, x, y);
        }

        /// <summary>Composes two transforms: the result applies <paramref name="right"/> first and <paramref name="left"/> second.</summary>
        internal static Affine2D Multiply(Affine2D left, Affine2D right)
        {
            double a = (left.A * right.A) + (left.C * right.B);
            double b = (left.B * right.A) + (left.D * right.B);
            double c = (left.A * right.C) + (left.C * right.D);
            double d = (left.B * right.C) + (left.D * right.D);
            double e = (left.A * right.E) + (left.C * right.F) + left.E;
            double f = (left.B * right.E) + (left.D * right.F) + left.F;
            return new Affine2D(a, b, c, d, e, f);
        }

        /// <summary>Converts to the matrix of the display list; entries are converted to <see cref="float"/> once and negative zero becomes zero.</summary>
        internal Matrix3x2 ToMatrix()
        {
            return new Matrix3x2(Entry(A), Entry(B), Entry(C), Entry(D), Entry(E), Entry(F));
        }

        private static float Entry(double value)
        {
            return (float)(value + 0.0);
        }
    }
}
