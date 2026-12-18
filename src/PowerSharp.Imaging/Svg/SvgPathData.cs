// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// Reads the data of a <c>path</c> element, the <c>d</c> attribute, into a <see cref="Path"/> (spec 14 section 6.9, FR-IMG-508): the
/// grammar of SVG 1.1 section 8.3.9 with all commands, relative and absolute, implicit repetition, compact numbers and compact arc flags.
/// </summary>
/// <remarks>
/// <para>
/// <b>Grammar.</b> Path data starts with <c>M</c> or <c>m</c>. A command letter is followed by whitespace and then by one or more sets
/// of arguments, which are separated by optional whitespace and at most one comma; a comma is not allowed before the first set, after
/// the last one or twice in a row. A number may start where the previous one ended (<c>.5.5</c>, <c>1-2</c>, <c>1e2.5</c>), and the
/// two flags of an arc are single characters <c>0</c> or <c>1</c> that need no separator (<c>a1 1 0 00 1 1</c>). Further sets after
/// <c>M</c> or <c>m</c> are <c>L</c> or <c>l</c>; <c>Z</c> and <c>z</c> take no arguments and close the subpath, and the current point
/// returns to its start.
/// </para>
/// <para>
/// <b>Errors (appendix F.2).</b> At the first error the path so far is the result: segments before the erroneous one are rendered,
/// and a set that is incomplete (<c>L 10 10 20</c>) is left out whole. An error is a first command that is not a moveto, an unknown
/// letter, a missing, malformed or out-of-range number (more than <see cref="SvgArc.MaxCoordinate"/> in magnitude, including the
/// sums of relative commands), an arc flag that is not <c>0</c> or <c>1</c>, a misplaced comma, and anything but a command after
/// <c>Z</c>. Empty data is not an error and gives an empty path.
/// </para>
/// <para>
/// <b>Arcs and curves.</b> The arcs become cubic segments of at most 90° (<see cref="SvgArc"/>); smooth curves reflect the previous control
/// point only after a curve of their own kind (<c>S</c> after <c>C</c> or <c>S</c>, <c>T</c> after <c>Q</c> or <c>T</c>) and otherwise
/// start at the current point. Arithmetic is done in <see cref="double"/> and each point is converted to <see cref="float"/> once.
/// </para>
/// <para>
/// <b>Bounds.</b> The text is read by position and never beyond its end, nothing recurses, and the path holds at most one point per
/// character of the data (at most 12 points for the 13 or more characters of an arc), so the memory is proportional to the attribute,
/// which the loader has already bounded by the size of the document.
/// </para>
/// </remarks>
internal static class SvgPathData
{
    private const string Commands = "MmZzLlHhVvCcSsQqTtAa";

    private const int MaxArguments = 7;

    /// <summary>Reads path data (FR-IMG-508).</summary>
    /// <param name="data">The value of <c>d</c>.</param>
    /// <param name="isValid"><see langword="false"/> when the data has an error, so that the result is the path up to it.</param>
    /// <returns>The path; empty when the data is empty or starts with an error.</returns>
    internal static Path Parse(ReadOnlySpan<char> data, out bool isValid)
    {
        return Parse(data, out isValid, null);
    }

    /// <summary>Reads path data (FR-IMG-508) and records its commands for marker placement (FR-IMG-515).</summary>
    /// <param name="data">The value of <c>d</c>.</param>
    /// <param name="isValid"><see langword="false"/> when the data has an error, so that the result is the path up to it.</param>
    /// <param name="segments">Receives one segment per moveto, per set of arguments of a drawing command (an arc is one segment) and per closepath of an open subpath, or <see langword="null"/> to record nothing.</param>
    /// <returns>The path; empty when the data is empty or starts with an error.</returns>
    internal static Path Parse(ReadOnlySpan<char> data, out bool isValid, List<SvgPathSegment>? segments)
    {
        var state = new State(new PathBuilder(), segments);
        isValid = Walk(data, ref state);
        return state.Builder.ToPath();
    }

    private static bool Walk(ReadOnlySpan<char> data, ref State state)
    {
        int position = 0;
        SvgNumber.SkipWhitespace(data, ref position);
        if (position == data.Length)
        {
            return true;
        }

        if (data[position] is not ('M' or 'm'))
        {
            return false;
        }

        Span<double> arguments = stackalloc double[MaxArguments];
        while (position < data.Length)
        {
            char command = data[position++];
            if (!IsCommand(command))
            {
                return false;
            }

            char kind = char.ToLowerInvariant(command);
            if (kind == 'z')
            {
                state.Close();
                SvgNumber.SkipWhitespace(data, ref position);

                // Only a command (or the end) may follow Z: it has no arguments, and a number does not repeat it.
                if (position < data.Length && !IsCommand(data[position]))
                {
                    return false;
                }

                continue;
            }

            bool relative = command == kind;
            while (true)
            {
                SvgNumber.SkipWhitespace(data, ref position);
                if (!TryReadArguments(data, ref position, kind, arguments) || !state.Apply(kind, relative, arguments))
                {
                    return false;
                }

                bool comma = SvgNumber.SkipSeparator(data, ref position);
                if (position == data.Length)
                {
                    return !comma;
                }

                if (IsCommand(data[position]))
                {
                    if (comma)
                    {
                        return false;
                    }

                    break;
                }

                if (!StartsNumber(data[position]))
                {
                    return false;
                }

                // A further set repeats the command; the sets after a moveto are linetos with the same relativity.
                if (kind == 'm')
                {
                    kind = 'l';
                }
            }
        }

        return true;
    }

    private static bool IsCommand(char c)
    {
        return Commands.Contains(c, StringComparison.Ordinal);
    }

    private static bool StartsNumber(char c)
    {
        return char.IsAsciiDigit(c) || c is '+' or '-' or '.';
    }

    private static int GetArgumentCount(char kind)
    {
        return kind switch
        {
            'm' or 'l' or 't' => 2,
            'h' or 'v' => 1,
            's' or 'q' => 4,
            'c' => 6,
            _ => 7,
        };
    }

    // Reads one set of arguments of a command; the arc flags (the fourth and fifth argument) are single characters.
    private static bool TryReadArguments(ReadOnlySpan<char> data, ref int position, char kind, Span<double> arguments)
    {
        int count = GetArgumentCount(kind);
        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                SvgNumber.SkipSeparator(data, ref position);
            }

            if (kind == 'a' && i is 3 or 4)
            {
                if (position >= data.Length || data[position] is not ('0' or '1'))
                {
                    return false;
                }

                arguments[i] = data[position] - '0';
                position++;
            }
            else if (!SvgNumber.TryRead(data, ref position, out arguments[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The current point, the start of the subpath and the last control point of the path being built.</summary>
    private struct State
    {
        private double _x;
        private double _y;
        private double _startX;
        private double _startY;
        private double _controlX;
        private double _controlY;
        private ControlKind _control;
        private bool _open;

        internal State(PathBuilder builder, List<SvgPathSegment>? segments)
        {
            Builder = builder;
            Segments = segments;
        }

        internal PathBuilder Builder { get; }

        internal List<SvgPathSegment>? Segments { get; }

        internal void Close()
        {
            if (_open && Segments is not null)
            {
                var origin = new Vector2((float)_x, (float)_y);
                var to = new Vector2((float)_startX, (float)_startY);
                Vector2 direction = to - origin;
                Segments.Add(new SvgPathSegment(SvgPathSegmentKind.Close, to, direction, direction));
            }

            _open = false;
            Builder.Close();
            _x = _startX;
            _y = _startY;
            _control = ControlKind.None;
        }

        // Applies one set of arguments; false when a point is not representable, which leaves the state unchanged.
        internal bool Apply(char kind, bool relative, ReadOnlySpan<double> a)
        {
            double originX = relative ? _x : 0.0;
            double originY = relative ? _y : 0.0;
            switch (kind)
            {
                case 'm':
                    {
                        if (!SvgArc.TryGetPoint(originX + a[0], originY + a[1], out Vector2 point))
                        {
                            return false;
                        }

                        Builder.MoveTo(point);
                        Segments?.Add(new SvgPathSegment(SvgPathSegmentKind.Move, point, Vector2.Zero, Vector2.Zero));
                        _x = _startX = originX + a[0];
                        _y = _startY = originY + a[1];
                        _control = ControlKind.None;
                        _open = true;
                        return true;
                    }

                case 'l':
                    return LineTo(originX + a[0], originY + a[1]);
                case 'h':
                    return LineTo(originX + a[0], _y);
                case 'v':
                    return LineTo(_x, originY + a[0]);
                case 'c':
                    return CubicTo(originX + a[0], originY + a[1], originX + a[2], originY + a[3], originX + a[4], originY + a[5]);
                case 's':
                    {
                        // The first control point is the reflection of the previous second control point after a cubic.
                        (double x1, double y1) = _control == ControlKind.Cubic ? ((2.0 * _x) - _controlX, (2.0 * _y) - _controlY) : (_x, _y);
                        return CubicTo(x1, y1, originX + a[0], originY + a[1], originX + a[2], originY + a[3]);
                    }

                case 'q':
                    return QuadTo(originX + a[0], originY + a[1], originX + a[2], originY + a[3]);
                case 't':
                    {
                        (double x1, double y1) = _control == ControlKind.Quadratic ? ((2.0 * _x) - _controlX, (2.0 * _y) - _controlY) : (_x, _y);
                        return QuadTo(x1, y1, originX + a[0], originY + a[1]);
                    }

                default:
                    return ArcTo(a, originX + a[5], originY + a[6]);
            }
        }

        private bool LineTo(double x, double y)
        {
            if (!SvgArc.TryGetPoint(x, y, out Vector2 point))
            {
                return false;
            }

            Builder.LineTo(point);
            if (Segments is not null)
            {
                Vector2 direction = point - new Vector2((float)_x, (float)_y);
                Segments.Add(new SvgPathSegment(SvgPathSegmentKind.Draw, point, direction, direction));
            }

            Move(x, y, ControlKind.None, 0.0, 0.0);
            return true;
        }

        private bool CubicTo(double x1, double y1, double x2, double y2, double x, double y)
        {
            if (!SvgArc.TryGetPoint(x1, y1, out Vector2 control1) || !SvgArc.TryGetPoint(x2, y2, out Vector2 control2) || !SvgArc.TryGetPoint(x, y, out Vector2 end))
            {
                return false;
            }

            Builder.CubicTo(control1, control2, end);
            if (Segments is not null)
            {
                var origin = new Vector2((float)_x, (float)_y);
                Segments.Add(new SvgPathSegment(
                    SvgPathSegmentKind.Draw,
                    end,
                    SvgPathSegment.FirstNonZero(control1 - origin, control2 - origin, end - origin),
                    SvgPathSegment.FirstNonZero(end - control2, end - control1, end - origin)));
            }

            Move(x, y, ControlKind.Cubic, x2, y2);
            return true;
        }

        private bool QuadTo(double x1, double y1, double x, double y)
        {
            if (!SvgArc.TryGetPoint(x1, y1, out Vector2 control) || !SvgArc.TryGetPoint(x, y, out Vector2 end))
            {
                return false;
            }

            Builder.QuadTo(control, end);
            if (Segments is not null)
            {
                var origin = new Vector2((float)_x, (float)_y);
                Segments.Add(new SvgPathSegment(
                    SvgPathSegmentKind.Draw,
                    end,
                    SvgPathSegment.FirstNonZero(control - origin, end - origin, Vector2.Zero),
                    SvgPathSegment.FirstNonZero(end - control, end - origin, Vector2.Zero)));
            }

            Move(x, y, ControlKind.Quadratic, x1, y1);
            return true;
        }

        private bool ArcTo(ReadOnlySpan<double> a, double x, double y)
        {
            // The radii and the rotation are checked by the arc itself; the flags are 0 or 1 here.
            if (!SvgArc.TryGetPoint(x, y, out Vector2 end) || !SvgArc.TryAppend(Builder, a[0], a[1], a[2], a[3] != 0.0, a[4] != 0.0, end))
            {
                return false;
            }

            if (Segments is not null)
            {
                // The arc is one segment for markers: its directions are those of its first and last cubic (none when it was left out).
                var origin = new Vector2((float)_x, (float)_y);
                PathBuilder scratch = new PathBuilder().MoveTo(origin);
                SvgMarkerVertices.GetEndDirections(SvgArc.TryAppend(scratch, a[0], a[1], a[2], a[3] != 0.0, a[4] != 0.0, end) ? scratch.ToPath() : Path.Empty, out Vector2 startDirection, out Vector2 endDirection);
                Segments.Add(new SvgPathSegment(SvgPathSegmentKind.Draw, end, startDirection, endDirection));
            }

            Move(x, y, ControlKind.None, 0.0, 0.0);
            return true;
        }

        private void Move(double x, double y, ControlKind control, double controlX, double controlY)
        {
            _x = x;
            _y = y;
            _control = control;
            _controlX = controlX;
            _controlY = controlY;
            _open = true;
        }
    }

    private enum ControlKind : byte
    {
        None,
        Cubic,
        Quadratic,
    }
}
