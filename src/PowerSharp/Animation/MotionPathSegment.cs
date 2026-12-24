// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Animation;

/// <summary>
/// The command of a <see cref="MotionPathSegment"/> (spec 20 section 6.8, FR-ANI-230): the letter of the path string grammar, which
/// is written in upper case for a position on the slide and in lower case for a position relative to the current point.
/// </summary>
public enum MotionPathCommand
{
    /// <summary>Moves the current point without drawing (<c>M</c>); one point.</summary>
    MoveTo,

    /// <summary>Draws a straight line to a point (<c>L</c>); one point.</summary>
    LineTo,

    /// <summary>Draws a cubic Bézier curve with two control points and an end point (<c>C</c>); three points.</summary>
    CurveTo,

    /// <summary>Closes the path by a line back to its start (<c>Z</c>); no points.</summary>
    Close,

    /// <summary>Ends the path (<c>E</c>); no points.</summary>
    End,
}

/// <summary>
/// One command of a <see cref="MotionPath"/> with its points (spec 20 section 6.8, FR-ANI-230): a move, a line, a cubic Bézier
/// curve, a close or the end. The coordinates are <see cref="SlidePoint"/> values, fractions of the slide width and height. A
/// relative segment is measured from the current point, an absolute one from the origin of the path.
/// </summary>
/// <remarks>
/// A segment is immutable and compares by value: the command, the relative flag and the points. The path string grammar lets a
/// command carry more points than one segment has, and repeats the command for them; every repetition is a segment of its own, so a
/// <see cref="MoveTo(SlidePoint, bool)"/>, a <see cref="LineTo(SlidePoint, bool)"/> and a <see cref="Close(bool)"/> or
/// <see cref="End(bool)"/> have one, one and no point and a <see cref="CurveTo(SlidePoint, SlidePoint, SlidePoint, bool)"/> three.
/// </remarks>
public sealed class MotionPathSegment : IEquatable<MotionPathSegment>
{
    private readonly SlidePoint[] _points;

    private MotionPathSegment(MotionPathCommand command, bool isRelative, SlidePoint[] points)
    {
        Command = command;
        IsRelative = isRelative;
        _points = points;
        Points = new ReadOnlyCollection<SlidePoint>(points);
    }

    /// <summary>Gets the command.</summary>
    public MotionPathCommand Command { get; }

    /// <summary>Gets a value indicating whether the points are relative to the current point (the lower-case command letter).</summary>
    public bool IsRelative { get; }

    /// <summary>Gets the points of the segment: one for a move or a line, three for a curve (two control points and the end point) and none for a close or the end.</summary>
    public IReadOnlyList<SlidePoint> Points { get; }

    /// <summary>Creates a segment that moves the current point.</summary>
    /// <param name="point">The new position.</param>
    /// <param name="relative"><see langword="true"/> when <paramref name="point"/> is an offset from the current point.</param>
    /// <returns>The segment.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public static MotionPathSegment MoveTo(SlidePoint point, bool relative = false)
    {
        return Create(MotionPathCommand.MoveTo, relative, point);
    }

    /// <summary>Creates a segment that draws a straight line.</summary>
    /// <param name="point">The end of the line.</param>
    /// <param name="relative"><see langword="true"/> when <paramref name="point"/> is an offset from the current point.</param>
    /// <returns>The segment.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public static MotionPathSegment LineTo(SlidePoint point, bool relative = false)
    {
        return Create(MotionPathCommand.LineTo, relative, point);
    }

    /// <summary>Creates a segment that draws a cubic Bézier curve.</summary>
    /// <param name="control1">The first control point.</param>
    /// <param name="control2">The second control point.</param>
    /// <param name="end">The end of the curve.</param>
    /// <param name="relative"><see langword="true"/> when the points are offsets from the current point.</param>
    /// <returns>The segment.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public static MotionPathSegment CurveTo(SlidePoint control1, SlidePoint control2, SlidePoint end, bool relative = false)
    {
        return Create(MotionPathCommand.CurveTo, relative, control1, control2, end);
    }

    /// <summary>Creates a segment that closes the path.</summary>
    /// <param name="relative"><see langword="true"/> for the lower-case letter <c>z</c>, which has the same meaning.</param>
    /// <returns>The segment.</returns>
    public static MotionPathSegment Close(bool relative = false)
    {
        return Create(MotionPathCommand.Close, relative);
    }

    /// <summary>Creates a segment that ends the path.</summary>
    /// <param name="relative"><see langword="true"/> for the lower-case letter <c>e</c>, which has the same meaning.</param>
    /// <returns>The segment.</returns>
    public static MotionPathSegment End(bool relative = false)
    {
        return Create(MotionPathCommand.End, relative);
    }

    /// <summary>Returns whether another segment has the same command, relative flag and points.</summary>
    /// <param name="other">The other segment.</param>
    /// <returns><see langword="true"/> when the segments are equal.</returns>
    public bool Equals(MotionPathSegment? other)
    {
        return other is not null
            && Command == other.Command
            && IsRelative == other.IsRelative
            && _points.AsSpan().SequenceEqual(other._points);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as MotionPathSegment);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Command);
        hash.Add(IsRelative);
        foreach (SlidePoint point in _points)
        {
            hash.Add(point);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns the segment in the canonical form of the path string: the command letter and the coordinates separated by single spaces, for example <c>L 0.25 0</c>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        AppendCanonical(builder);
        return builder.ToString();
    }

    /// <summary>Makes the segment of a mirrored path.</summary>
    /// <param name="axis">The axis.</param>
    /// <returns>The mirrored segment.</returns>
    internal MotionPathSegment Mirror(MirrorAxis axis)
    {
        return _points.Length == 0 ? this : new MotionPathSegment(Command, IsRelative, Array.ConvertAll(_points, point => MotionPath.Flip(point, axis)));
    }

    /// <summary>Gets the number of points that a command has in one segment.</summary>
    /// <param name="command">The command.</param>
    /// <returns>1 for a move or a line, 3 for a curve and 0 for a close or the end.</returns>
    internal static int PointCountOf(MotionPathCommand command)
    {
        return command switch
        {
            MotionPathCommand.MoveTo or MotionPathCommand.LineTo => 1,
            MotionPathCommand.CurveTo => 3,
            _ => 0,
        };
    }

    /// <summary>Gets the letter of a command in the path string.</summary>
    /// <param name="command">The command.</param>
    /// <param name="relative">Whether the letter is the lower-case, relative one.</param>
    /// <returns>The letter.</returns>
    internal static char LetterOf(MotionPathCommand command, bool relative)
    {
        char upper = command switch
        {
            MotionPathCommand.MoveTo => 'M',
            MotionPathCommand.LineTo => 'L',
            MotionPathCommand.CurveTo => 'C',
            MotionPathCommand.Close => 'Z',
            _ => 'E',
        };

        return relative ? char.ToLowerInvariant(upper) : upper;
    }

    /// <summary>Creates a segment from points that the path parser has checked: the right count of finite values.</summary>
    /// <param name="command">The command.</param>
    /// <param name="relative">Whether the command is relative.</param>
    /// <param name="points">The points, which the segment keeps.</param>
    /// <returns>The segment.</returns>
    internal static MotionPathSegment FromParsed(MotionPathCommand command, bool relative, SlidePoint[] points)
    {
        return new MotionPathSegment(command, relative, points);
    }

    /// <summary>Appends the canonical text of the segment: the letter and the coordinates, separated by single spaces.</summary>
    /// <param name="builder">The builder that receives the text.</param>
    internal void AppendCanonical(StringBuilder builder)
    {
        builder.Append(LetterOf(Command, IsRelative));
        foreach (SlidePoint point in _points)
        {
            builder.Append(' ');
            AppendNumber(builder, point.X);
            builder.Append(' ');
            AppendNumber(builder, point.Y);
        }
    }

    private static void AppendNumber(StringBuilder builder, double value)
    {
        Span<char> buffer = stackalloc char[40];
        if (!InvariantFormat.TryFormat(value, DoubleField.XsdDouble, buffer, out int written))
        {
            throw new InvalidOperationException("A double does not fit into 40 characters.");
        }

        builder.Append(buffer[..written]);
    }

    private static MotionPathSegment Create(MotionPathCommand command, bool relative, params SlidePoint[] points)
    {
        foreach (SlidePoint point in points)
        {
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
            {
                throw new ArgumentOutOfRangeException(nameof(points), point, "A path coordinate must be a finite number.");
            }
        }

        return new MotionPathSegment(command, relative, points);
    }
}
