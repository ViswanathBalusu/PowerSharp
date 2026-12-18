// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Turns a display-list <see cref="Path"/> into SVG geometry (spec 29 FR-SVG-020, FR-SVG-021, SR-SVG-004): the <c>d</c> attribute of a
/// <c>&lt;path&gt;</c>, a <c>&lt;rect&gt;</c> for a closed axis-aligned rectangle, and the fill rule.
/// </summary>
/// <remarks>
/// <para>
/// <b>Path data.</b> The commands are the absolute <c>M</c>, <c>L</c>, <c>Q</c>, <c>C</c> and <c>Z</c>, one per verb. A command letter is followed
/// directly by its numbers, which are separated by one space (<c>M0 0L10 0Q10 5 5 5C0 5 0 2 0 0Z</c>); no relative or shorthand commands are used,
/// so the data reads the same in every consumer. Coordinates have the number of fractional digits that the caller gives (<c>CoordinateDecimals</c>,
/// FR-SVG-018), in the format of <see cref="SvgNumberFormat"/>. The display list holds finite numbers only, which is a precondition that
/// <see cref="SvgNumberFormat.Format(double, int)"/> enforces.
/// </para>
/// <para>
/// <b>Rectangles.</b> A path of one subpath whose four corners are axis-aligned and which is closed (<c>M L L L Z</c>, or <c>M L L L L Z</c> with the last
/// point at the start) is written as <c>&lt;rect x y width height&gt;</c>, whichever corner it starts at and whichever way it runs, because a fill does not
/// depend on either. A stroke does: a dash pattern starts at the first point of the path, and the <c>&lt;rect&gt;</c> of SVG starts at the top-left
/// corner and runs to the right, then down. A caller that strokes therefore asks for <c>strokeOrder</c>, and only a path that already has the order of
/// <c>&lt;rect&gt;</c> becomes one; without dashes, any order is fine. A rectangle with no width or no height stays a path, because a zero
/// <c>width</c> or <c>height</c> switches the rendering of a <c>&lt;rect&gt;</c> off while a stroked line is drawn, and so does one whose width or
/// height is rounded to zero at the number of decimals.
/// </para>
/// <para>
/// <b>Fill rule.</b> <see cref="FillRule.EvenOdd"/> writes <c>fill-rule="evenodd"</c> (<c>clip-rule</c> for the clip paths of T29.03.02);
/// <see cref="FillRule.NonZero"/> is the default of SVG and is not written. The rule is written on a <c>&lt;rect&gt;</c> too, as FR-SVG-021 says
/// for every EvenOdd fill, although a single rectangle looks the same under both rules.
/// </para>
/// </remarks>
internal static class SvgPathData
{
    /// <summary>The name of the attribute of the fill rule of a fill.</summary>
    public const string FillRuleAttribute = "fill-rule";

    /// <summary>The name of the attribute of the fill rule of a clip path.</summary>
    public const string ClipRuleAttribute = "clip-rule";

    /// <summary>The value that <see cref="FillRule.EvenOdd"/> has in SVG.</summary>
    public const string EvenOddValue = "evenodd";

    /// <summary>Formats a path as the value of a <c>d</c> attribute.</summary>
    /// <param name="path">The path; an empty path gives an empty string.</param>
    /// <param name="coordinateDecimals">The number of fractional digits of coordinates, 0 to 6 (FR-SVG-018).</param>
    /// <returns>The path data: <c>M</c>, <c>L</c>, <c>Q</c>, <c>C</c> and <c>Z</c> commands with absolute coordinates.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="coordinateDecimals"/> is outside 0 to 6, or a coordinate is not finite.</exception>
    public static string Format(Path path, int coordinateDecimals)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (coordinateDecimals is < 0 or > SvgXmlWriter.MaxCoordinateDecimals)
        {
            throw new ArgumentOutOfRangeException(nameof(coordinateDecimals), "The number of coordinate decimals is 0 to 6.");
        }

        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        ReadOnlySpan<Vector2> points = path.Points;
        var text = new StringBuilder(verbs.Length * 12);
        int point = 0;
        foreach (PathVerb verb in verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    _ = text.Append('M');
                    AppendPoints(text, points, ref point, 1, coordinateDecimals);
                    break;
                case PathVerb.LineTo:
                    _ = text.Append('L');
                    AppendPoints(text, points, ref point, 1, coordinateDecimals);
                    break;
                case PathVerb.QuadTo:
                    _ = text.Append('Q');
                    AppendPoints(text, points, ref point, 2, coordinateDecimals);
                    break;
                case PathVerb.CubicTo:
                    _ = text.Append('C');
                    AppendPoints(text, points, ref point, 3, coordinateDecimals);
                    break;
                default:
                    _ = text.Append('Z');
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>Gets the value of the fill-rule attribute of a fill rule.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns><c>evenodd</c> for <see cref="FillRule.EvenOdd"/>; <see langword="null"/> for <see cref="FillRule.NonZero"/>, which is the default and is not written.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/> is not a defined fill rule.</exception>
    public static string? FillRuleValue(FillRule rule)
    {
        return rule switch
        {
            FillRule.NonZero => null,
            FillRule.EvenOdd => EvenOddValue,
            _ => throw new ArgumentOutOfRangeException(nameof(rule), "The fill rule is not defined."),
        };
    }

    /// <summary>Tells whether a path is a closed axis-aligned rectangle, and where.</summary>
    /// <param name="path">The path.</param>
    /// <param name="strokeOrder">
    /// <see langword="true"/> to accept only a rectangle that starts at its top-left corner and runs to the right first (the order of <c>&lt;rect&gt;</c>), which
    /// keeps the start of a dash pattern; <see langword="false"/> to accept any start and direction, as for a fill.
    /// </param>
    /// <param name="rectangle">The rectangle: its smallest x and y, its width and its height; the default value when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the path is one subpath of four axis-aligned corners with a positive width and height, closed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public static bool TryGetRectangle(Path path, bool strokeOrder, out RectangleF rectangle)
    {
        ArgumentNullException.ThrowIfNull(path);
        rectangle = default;
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        bool fifthPoint;
        if (verbs.Length == 5 && verbs[1] == PathVerb.LineTo && verbs[2] == PathVerb.LineTo && verbs[3] == PathVerb.LineTo && verbs[4] == PathVerb.Close)
        {
            fifthPoint = false;
        }
        else if (verbs.Length == 6 && verbs[1] == PathVerb.LineTo && verbs[2] == PathVerb.LineTo && verbs[3] == PathVerb.LineTo
            && verbs[4] == PathVerb.LineTo && verbs[5] == PathVerb.Close)
        {
            fifthPoint = true;
        }
        else
        {
            return false;
        }

        if (verbs[0] != PathVerb.MoveTo)
        {
            return false;
        }

        ReadOnlySpan<Vector2> points = path.Points;
        Vector2 p0 = points[0];
        Vector2 p1 = points[1];
        Vector2 p2 = points[2];
        Vector2 p3 = points[3];
        if (fifthPoint && points[4] != p0)
        {
            return false;
        }

        bool horizontalFirst;
        if (p1.Y == p0.Y && p2.X == p1.X && p3.Y == p2.Y && p3.X == p0.X)
        {
            horizontalFirst = true;
        }
        else if (p1.X == p0.X && p2.Y == p1.Y && p3.X == p2.X && p3.Y == p0.Y)
        {
            horizontalFirst = false;
        }
        else
        {
            return false;
        }

        // p2 is the corner opposite to p0.
        float dx = p2.X - p0.X;
        float dy = p2.Y - p0.Y;
        if (!(MathF.Abs(dx) > 0f) || !(MathF.Abs(dy) > 0f) || !float.IsFinite(dx) || !float.IsFinite(dy))
        {
            return false;
        }

        if (strokeOrder && !(horizontalFirst && dx > 0f && dy > 0f))
        {
            return false;
        }

        rectangle = new RectangleF(MathF.Min(p0.X, p2.X), MathF.Min(p0.Y, p2.Y), MathF.Abs(dx), MathF.Abs(dy));
        return true;
    }

    /// <summary>
    /// Starts the element that draws a path: a <c>&lt;rect&gt;</c> for a closed axis-aligned rectangle, otherwise a <c>&lt;path&gt;</c>, with its geometry and,
    /// for <see cref="FillRule.EvenOdd"/>, the fill rule. The start tag stays open, so that the caller adds the paint attributes and ends the element.
    /// </summary>
    /// <param name="buffer">The buffer that records the page; it is open.</param>
    /// <param name="path">The path to draw.</param>
    /// <param name="rule">The fill rule; <see cref="FillRule.NonZero"/> for a stroke.</param>
    /// <param name="strokeOrder"><see langword="true"/> for a path that is stroked with a dash pattern, which keeps a rectangle that does not have the order of <c>&lt;rect&gt;</c> a <c>&lt;path&gt;</c>.</param>
    /// <param name="ruleAttribute">The attribute that holds the rule: <see cref="FillRuleAttribute"/> (the default) or <see cref="ClipRuleAttribute"/>.</param>
    /// <returns><see langword="true"/> when an element was started; <see langword="false"/> when the path is empty and draws nothing, in which case nothing was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/> is not defined, or a coordinate is not finite.</exception>
    public static bool StartShape(SvgPageBuffer buffer, Path path, FillRule rule, bool strokeOrder = false, string ruleAttribute = FillRuleAttribute)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(ruleAttribute);
        string? ruleValue = FillRuleValue(rule);
        if (path.IsEmpty)
        {
            return false;
        }

        int decimals = buffer.CoordinateDecimals;
        if (TryGetRectangle(path, strokeOrder, out RectangleF rectangle)
            && SvgNumberFormat.Format(rectangle.Width, decimals) != "0"
            && SvgNumberFormat.Format(rectangle.Height, decimals) != "0")
        {
            _ = buffer.StartElement("rect")
                .Attribute("x", rectangle.X)
                .Attribute("y", rectangle.Y)
                .Attribute("width", rectangle.Width)
                .Attribute("height", rectangle.Height);
        }
        else
        {
            _ = buffer.StartElement("path").Attribute("d", Format(path, decimals));
        }

        if (ruleValue is not null)
        {
            _ = buffer.Attribute(ruleAttribute, ruleValue);
        }

        return true;
    }

    private static void AppendPoints(StringBuilder text, ReadOnlySpan<Vector2> points, ref int index, int count, int decimals)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 p = points[index++];
            if (i != 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(SvgNumberFormat.Format(p.X, decimals)).Append(' ').Append(SvgNumberFormat.Format(p.Y, decimals));
        }
    }
}
