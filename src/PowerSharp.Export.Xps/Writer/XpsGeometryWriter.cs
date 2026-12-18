// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// Writes a display-list <see cref="Path"/> as the abbreviated path geometry of XPS (spec 28 FR-XPS-022, FR-XPS-023, SR-XPS-011, SR-XPS-013;
/// ECMA-388, the abbreviated geometry syntax): the value of the <c>Data</c> attribute of a <c>Path</c> and of the <c>Clip</c> attribute of a
/// <c>Canvas</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Syntax.</b> The text starts with the fill rule command, <c>F0</c> for <see cref="FillRule.EvenOdd"/> and <c>F1</c> for
/// <see cref="FillRule.NonZero"/>, then holds one command per verb, each followed by its points: <c>M x,y</c> (move), <c>L x,y</c> (line),
/// <c>Q x1,y1 x2,y2</c> (quadratic curve: control point, end point), <c>C x1,y1 x2,y2 x3,y3</c> (cubic curve: two control points, end point) and
/// <c>Z</c> (close). Commands and points are separated by one space; the two numbers of a point by a comma. Only the upper-case, absolute
/// forms are written, and every segment keeps the verb it has in the path: a quadratic is not raised to a cubic, because XPS has <c>Q</c>.
/// </para>
/// <para>
/// <b>Numbers.</b> Every coordinate is written by <see cref="XpsNumberFormat.Coordinate(double)"/>: rounded to 1/10,000 (the tie away from
/// zero), with no exponent, no trailing zeros and no negative zero. The values are rounded one by one, so two points that differ by less
/// than 1/10,000 can become one point; the segments are not merged, because that changes how a stroke is capped and joined.
/// </para>
/// <para>
/// <b>Subpaths.</b> The canonical form of a <see cref="Path"/> gives each subpath one <c>M</c>, and a <c>Z</c> is followed by an <c>M</c> or ends
/// the text, as the XPS grammar wants. A subpath that is not closed is written without <c>Z</c>; filling it closes it implicitly, as the display
/// list does. The empty path has no geometry; <see cref="Write(Path, FillRule)"/> gives the empty string and it is up to the caller to leave the
/// element out (an empty fill draws nothing) or to hide the content (an empty clip shows nothing).
/// </para>
/// <para>
/// <b>Bytes.</b> The text depends on the path and the rule only: no culture, clock or random source.
/// </para>
/// </remarks>
internal static class XpsGeometryWriter
{
    /// <summary>The command that selects the even-odd fill rule.</summary>
    public const string EvenOddPrefix = "F0";

    /// <summary>The command that selects the non-zero winding fill rule.</summary>
    public const string NonZeroPrefix = "F1";

    // The text of a segment with its numbers is about 12 characters per coordinate pair; this avoids most regrowth.
    private const int CharactersPerPoint = 14;

    /// <summary>Gets the fill-rule command of the abbreviated syntax: <c>F0</c> for even-odd and <c>F1</c> for non-zero (FR-XPS-022).</summary>
    /// <param name="fillRule">The fill rule.</param>
    /// <returns><see cref="EvenOddPrefix"/> or <see cref="NonZeroPrefix"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fillRule"/> is not a defined value.</exception>
    public static string FillRuleCommand(FillRule fillRule)
    {
        return fillRule switch
        {
            FillRule.NonZero => NonZeroPrefix,
            FillRule.EvenOdd => EvenOddPrefix,
            _ => throw new ArgumentOutOfRangeException(nameof(fillRule), fillRule, "The fill rule is NonZero or EvenOdd."),
        };
    }

    /// <summary>Writes a path as abbreviated geometry, with the fill-rule command in front (FR-XPS-022, FR-XPS-023).</summary>
    /// <param name="path">The path, in the units of the canvas that holds the element (points, inside the root canvas).</param>
    /// <param name="fillRule">The rule that decides which points are inside; it is written for every path, also for one that is only stroked.</param>
    /// <returns>For example <c>F1 M 0,0 L 10,0 L 10,5 Z</c>; the empty string for the empty path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fillRule"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">A coordinate is larger than 1e9 in magnitude (<see cref="XpsNumberFormat.MaxMagnitude"/>); nothing is returned then.</exception>
    public static string Write(Path path, FillRule fillRule)
    {
        ArgumentNullException.ThrowIfNull(path);
        string command = FillRuleCommand(fillRule);
        if (path.IsEmpty)
        {
            return string.Empty;
        }

        var text = new StringBuilder(command.Length + (path.PointCount * CharactersPerPoint) + path.VerbCount);
        _ = text.Append(command);
        Append(text, path);
        return text.ToString();
    }

    /// <summary>Appends the commands of a path, without the fill-rule command, to a builder; each command is preceded by one space.</summary>
    /// <param name="text">The builder that receives the commands.</param>
    /// <param name="path">The path.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A coordinate is larger than 1e9 in magnitude; the builder may hold the commands before it.</exception>
    public static void Append(StringBuilder text, Path path)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(path);
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        ReadOnlySpan<Vector2> points = path.Points;
        int point = 0;
        foreach (PathVerb verb in verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    _ = text.Append(" M ");
                    AppendPoint(text, points[point]);
                    point += 1;
                    break;
                case PathVerb.LineTo:
                    _ = text.Append(" L ");
                    AppendPoint(text, points[point]);
                    point += 1;
                    break;
                case PathVerb.QuadTo:
                    _ = text.Append(" Q ");
                    AppendPoint(text, points[point]);
                    _ = text.Append(' ');
                    AppendPoint(text, points[point + 1]);
                    point += 2;
                    break;
                case PathVerb.CubicTo:
                    _ = text.Append(" C ");
                    AppendPoint(text, points[point]);
                    _ = text.Append(' ');
                    AppendPoint(text, points[point + 1]);
                    _ = text.Append(' ');
                    AppendPoint(text, points[point + 2]);
                    point += 3;
                    break;
                case PathVerb.Close:
                    _ = text.Append(" Z");
                    break;
                default:
                    throw new ArgumentException("The path has a verb that this writer does not know.", nameof(path));
            }
        }
    }

    // The float is widened to double and the text of that is rounded to 15 digits by the number format, so 0.1f is 0.1 and not 0.10000000149.
    private static void AppendPoint(StringBuilder text, Vector2 point)
    {
        _ = text.Append(XpsNumberFormat.Coordinate(point.X)).Append(',').Append(XpsNumberFormat.Coordinate(point.Y));
    }
}
