// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Reads SVG path data, the value of the <c>d</c> attribute of a <c>path</c> element, into absolute drawing commands (T09.22.01, FR-SHP-165,
/// FR-SHP-306), by the path data grammar of SVG 1.1 section 8.3.9 and the same grammar of SVG 2 section 9.3.9.
/// </summary>
/// <remarks>
/// <para>
/// <b>Grammar.</b> All twenty commands <c>MmZzLlHhVvCcSsQqTtAa</c> are read, absolute and relative. White space is space, tab, line feed,
/// carriage return and (SVG 2) form feed. A command letter is followed by white space and then by one or more sets of arguments that
/// are separated by optional white space and at most one comma; no comma may come before the first set, after the last one or twice in
/// a row. A further set without a letter repeats the command (implicit repetition), except that further sets after <c>M</c> or
/// <c>m</c> are <c>L</c> or <c>l</c>. <c>Z</c> and <c>z</c> take no arguments. A number is read by the grammar, so it may start where the
/// previous one ended (<c>1-2</c>, <c>.5.5</c>, <c>1e2.5</c>), may be written <c>1.</c> and <c>.5</c>, and has an optional exponent
/// (<c>1e3</c>, <c>1E-3</c>); the two flags of an arc are single characters <c>0</c> or <c>1</c> that need no separator
/// (<c>a1,1 0 01.5.5</c>). The radii of an arc may carry a sign, which Appendix F.6.6 drops, and are kept as written. The data may be
/// empty or white space only, which gives an empty path; otherwise it starts with <c>M</c> or <c>m</c>.
/// </para>
/// <para>
/// <b>Errors.</b> This is import: the first error ends the parse and is reported with its offset, what the grammar expected and what was
/// found (<c>PSA0916</c>); unlike a renderer (SVG 1.1 Appendix F.2) the parser does not keep the commands before the error. The errors are
/// a first command that is not a moveto, a character that is not a command letter where a command is due (including a number after
/// <c>Z</c>), a missing or malformed number (<c>-</c>, <c>.</c>, <c>1e</c>), a number beyond the range of <see cref="double"/>, a
/// coordinate that is not finite once a relative one is added to the current point, an arc flag that is not <c>0</c> or <c>1</c>, a set
/// with too few arguments, and a misplaced comma.
/// </para>
/// <para>
/// <b>Output.</b> The commands are absolute: relative ones are added to the current point, <c>H</c> and <c>V</c> become lines, and
/// <c>S</c> and <c>T</c> become cubics and quadratics with their reflected control point (the current point when the command before is
/// not a cubic respectively a quadratic). Arcs stay in endpoint form for the conversion of T09.22.02. Every subpath starts with an
/// explicit move (see <see cref="SvgPath"/>). Each command carries the point it started from and the offset it was read at.
/// </para>
/// <para>
/// <b>Limits (FR-SHP-306).</b> Data longer than <see cref="MaxLength"/> UTF-16 code units (1 MiB) fails before anything is read or
/// allocated, and a path with more than <see cref="MaxCommands"/> commands fails at the first command over the limit, before it is
/// stored, so the commands held never exceed twice the limit (each command at most brings the move that follows a <c>Z</c>). Both fail
/// with <c>PSA0916</c> and <see cref="SvgPathException.IsLimitExceeded"/>. The text is read by position and never beyond its end, nothing recurses, and
/// the time is linear in the length. Numbers are read with the invariant culture.
/// </para>
/// </remarks>
internal static class SvgPathParser
{
    /// <summary>The longest data accepted: 1 MiB, counted in UTF-16 code units (FR-SHP-306).</summary>
    internal const int MaxLength = 1_048_576;

    /// <summary>The most commands accepted (FR-SHP-306).</summary>
    internal const int MaxCommands = 100_000;

    /// <summary>Reads SVG path data.</summary>
    /// <param name="data">The path data.</param>
    /// <param name="reporter">The reporter of the operation, which receives the diagnostic of a failure before the exception is thrown, or <see langword="null"/>.</param>
    /// <returns>The path; empty for empty data.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="SvgPathException">The data is not valid path data, or is over a limit (<c>PSA0916</c>).</exception>
    internal static SvgPath Parse(string data, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!TryParse(data, out SvgPath? path, out SvgPathError error))
        {
            SvgPathException.Throw(reporter, data, error);
        }

        return path;
    }

    /// <summary>Reads SVG path data without throwing for bad data.</summary>
    /// <param name="data">The path data.</param>
    /// <param name="path">The path when the data is valid.</param>
    /// <param name="error">The error when it is not.</param>
    /// <returns><see langword="true"/> when the data is valid and within the limits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string data, [NotNullWhen(true)] out SvgPath? path, out SvgPathError error)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length > MaxLength)
        {
            path = null;
            error = new SvgPathError(
                MaxLength,
                string.Empty,
                string.Empty,
                IsLimitExceeded: true,
                Reason: string.Create(CultureInfo.InvariantCulture, $"the data has {data.Length} characters, more than the limit of {MaxLength} (1 MiB)"));
            return false;
        }

        var walk = new Walk(data);
        if (walk.Run())
        {
            path = new SvgPath(walk.Commands, walk.SourceCommands);
            error = default;
            return true;
        }

        path = null;
        error = walk.Error;
        return false;
    }

    private static bool IsWhiteSpace(char c)
    {
        return c is ' ' or '\t' or '\n' or '\r' or '\f';
    }

    private static bool IsCommandLetter(char c)
    {
        return c is 'M' or 'm' or 'Z' or 'z' or 'L' or 'l' or 'H' or 'h' or 'V' or 'v' or 'C' or 'c' or 'S' or 's' or 'Q' or 'q' or 'T' or 't' or 'A' or 'a';
    }

    private static bool StartsNumber(char c)
    {
        return char.IsAsciiDigit(c) || c is '+' or '-' or '.';
    }

    private static int ArgumentCount(char kind)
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

    private enum ControlKind : byte
    {
        None,
        Cubic,
        Quadratic,
    }

    // One parse: the position, the current point and the commands so far. Returns false with Error set at the first error.
    private sealed class Walk
    {
        private readonly string _text;
        private readonly double[] _args = new double[7];
        private int _position;
        private int _setOffset;
        private double _x;
        private double _y;
        private double _startX;
        private double _startY;
        private double _controlX;
        private double _controlY;
        private ControlKind _control;
        private bool _needsMove;

        internal Walk(string text)
        {
            _text = text;
        }

        internal List<SvgPathCommand> Commands { get; } = [];

        internal int SourceCommands { get; private set; }

        internal SvgPathError Error { get; private set; }

        internal bool Run()
        {
            SkipWhiteSpace();
            bool first = true;
            while (_position < _text.Length)
            {
                int letterOffset = _position;
                char letter = _text[_position];
                if (!IsCommandLetter(letter) || (first && letter is not ('M' or 'm')))
                {
                    return Fail(_position, first ? "'M' or 'm' to start the path data" : "a command letter or the end of the data");
                }

                first = false;
                _position++;
                char kind = char.ToLowerInvariant(letter);
                bool relative = letter == kind;
                if (kind == 'z')
                {
                    if (!Count(letterOffset))
                    {
                        return false;
                    }

                    Close(letterOffset);
                    SkipWhiteSpace();
                    continue;
                }

                SkipWhiteSpace();
                _setOffset = letterOffset;
                while (true)
                {
                    if (!Count(_setOffset) || !ReadSet(kind, relative))
                    {
                        return false;
                    }

                    // Between sets: white space, at most one comma, white space. A comma needs a number after it.
                    SkipWhiteSpace();
                    bool comma = false;
                    if (_position < _text.Length && _text[_position] == ',')
                    {
                        comma = true;
                        _position++;
                        SkipWhiteSpace();
                    }

                    if (_position < _text.Length && StartsNumber(_text[_position]))
                    {
                        // Implicit repetition; the sets after a moveto are linetos with the same relativity.
                        _setOffset = _position;
                        if (kind == 'm')
                        {
                            kind = 'l';
                        }

                        continue;
                    }

                    if (comma)
                    {
                        return Fail(_position, "a number after ','");
                    }

                    break;
                }
            }

            return true;
        }

        private bool Count(int offset)
        {
            if (SourceCommands >= MaxCommands)
            {
                Error = new SvgPathError(
                    offset,
                    string.Empty,
                    string.Empty,
                    IsLimitExceeded: true,
                    Reason: string.Create(CultureInfo.InvariantCulture, $"the data has more than {MaxCommands} commands"));
                return false;
            }

            SourceCommands++;
            return true;
        }

        private bool Fail(int offset, string expected)
        {
            string found = offset >= _text.Length ? "end of data" : "'" + MessageText.Sanitize(_text.AsSpan(offset, 1)) + "'";
            Error = new SvgPathError(offset, expected, found);
            return false;
        }

        private void SkipWhiteSpace()
        {
            while (_position < _text.Length && IsWhiteSpace(_text[_position]))
            {
                _position++;
            }
        }

        // comma-wsp?: white space, at most one comma, white space (between the arguments of one set).
        private void SkipSeparator()
        {
            SkipWhiteSpace();
            if (_position < _text.Length && _text[_position] == ',')
            {
                _position++;
                SkipWhiteSpace();
            }
        }

        private bool ReadSet(char kind, bool relative)
        {
            int count = ArgumentCount(kind);
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    SkipSeparator();
                }

                bool isFlag = kind == 'a' && i is 3 or 4;
                bool ok = isFlag ? ReadFlag(i) : ReadNumber(i);
                if (!ok)
                {
                    return false;
                }
            }

            double ox = relative ? _x : 0.0;
            double oy = relative ? _y : 0.0;
            double[] a = _args;
            switch (kind)
            {
                case 'm':
                    return MoveTo(ox + a[0], oy + a[1]);
                case 'l':
                    return Emit(SvgPathCommandKind.LineTo, 0, 0, 0, 0, ox + a[0], oy + a[1], ControlKind.None);
                case 'h':
                    return Emit(SvgPathCommandKind.LineTo, 0, 0, 0, 0, ox + a[0], _y, ControlKind.None);
                case 'v':
                    return Emit(SvgPathCommandKind.LineTo, 0, 0, 0, 0, _x, oy + a[0], ControlKind.None);
                case 'c':
                    return Emit(SvgPathCommandKind.CubicTo, ox + a[0], oy + a[1], ox + a[2], oy + a[3], ox + a[4], oy + a[5], ControlKind.Cubic);
                case 's':
                    {
                        // The first control point is the reflection of the second control point of a cubic before it, else the current point.
                        (double x1, double y1) = _control == ControlKind.Cubic ? ((2.0 * _x) - _controlX, (2.0 * _y) - _controlY) : (_x, _y);
                        return Emit(SvgPathCommandKind.CubicTo, x1, y1, ox + a[0], oy + a[1], ox + a[2], oy + a[3], ControlKind.Cubic);
                    }

                case 'q':
                    return Emit(SvgPathCommandKind.QuadTo, ox + a[0], oy + a[1], 0, 0, ox + a[2], oy + a[3], ControlKind.Quadratic);
                case 't':
                    {
                        (double x1, double y1) = _control == ControlKind.Quadratic ? ((2.0 * _x) - _controlX, (2.0 * _y) - _controlY) : (_x, _y);
                        return Emit(SvgPathCommandKind.QuadTo, x1, y1, 0, 0, ox + a[0], oy + a[1], ControlKind.Quadratic);
                    }

                default:
                    // rx, ry and the rotation as written; the end point is absolute.
                    return Emit(SvgPathCommandKind.ArcTo, a[0], a[1], a[2], 0, ox + a[5], oy + a[6], ControlKind.None, a[3] != 0.0, a[4] != 0.0);
            }
        }

        private bool MoveTo(double x, double y)
        {
            if (!IsRepresentable(x, y))
            {
                return false;
            }

            Commands.Add(new SvgPathCommand(SvgPathCommandKind.MoveTo, _setOffset, _x, _y, 0, 0, 0, 0, x, y));
            _x = x;
            _y = y;
            _startX = x;
            _startY = y;
            _control = ControlKind.None;
            _needsMove = false;
            return true;
        }

        // Adds a drawing command; the move a Z left implied is written first. The control points of S and T are checked as well as the end.
        private bool Emit(SvgPathCommandKind kind, double x1, double y1, double x2, double y2, double x, double y, ControlKind control, bool largeArc = false, bool sweep = false)
        {
            bool isArc = kind == SvgPathCommandKind.ArcTo;
            if (!IsRepresentable(x, y) || (!isArc && (!IsRepresentable(x1, y1) || !IsRepresentable(x2, y2))))
            {
                return false;
            }

            if (_needsMove)
            {
                Commands.Add(new SvgPathCommand(SvgPathCommandKind.MoveTo, _setOffset, _x, _y, 0, 0, 0, 0, _x, _y));
                _needsMove = false;
            }

            Commands.Add(new SvgPathCommand(kind, _setOffset, _x, _y, x1, y1, x2, y2, x, y, largeArc, sweep));
            _control = control;
            if (control == ControlKind.Cubic)
            {
                _controlX = x2;
                _controlY = y2;
            }
            else if (control == ControlKind.Quadratic)
            {
                _controlX = x1;
                _controlY = y1;
            }

            _x = x;
            _y = y;
            return true;
        }

        private void Close(int offset)
        {
            // A second Z in a row closes nothing more, so it is counted but not written.
            if (Commands.Count > 0 && Commands[^1].Kind != SvgPathCommandKind.Close)
            {
                Commands.Add(new SvgPathCommand(SvgPathCommandKind.Close, offset, _x, _y, 0, 0, 0, 0, _startX, _startY));
            }

            _x = _startX;
            _y = _startY;
            _control = ControlKind.None;
            _needsMove = true;
        }

        // A coordinate that is the sum of relative ones can overflow even when every number is in range.
        private bool IsRepresentable(double x, double y)
        {
            if (double.IsFinite(x) && double.IsFinite(y))
            {
                return true;
            }

            Error = new SvgPathError(_setOffset, "a coordinate within the range of a double", "a value that is not finite");
            return false;
        }

        private bool ReadFlag(int index)
        {
            if (_position >= _text.Length || _text[_position] is not ('0' or '1'))
            {
                return Fail(_position, index == 3 ? "the large-arc flag '0' or '1'" : "the sweep flag '0' or '1'");
            }

            _args[index] = _text[_position] - '0';
            _position++;
            return true;
        }

        // number = sign? (digits ('.' digits?)? | '.' digits) (('e' | 'E') sign? digits)?
        private bool ReadNumber(int index)
        {
            int start = _position;
            int p = start;
            int length = _text.Length;
            if (p < length && _text[p] is '+' or '-')
            {
                p++;
            }

            int integerStart = p;
            while (p < length && char.IsAsciiDigit(_text[p]))
            {
                p++;
            }

            bool hasInteger = p > integerStart;
            if (p < length && _text[p] == '.')
            {
                p++;
                int fractionStart = p;
                while (p < length && char.IsAsciiDigit(_text[p]))
                {
                    p++;
                }

                if (!hasInteger && p == fractionStart)
                {
                    return Fail(p, "a digit after '.'");
                }
            }
            else if (!hasInteger)
            {
                return Fail(p, start == p ? "a number" : "a digit after the sign");
            }

            if (p < length && _text[p] is 'e' or 'E')
            {
                int q = p + 1;
                if (q < length && _text[q] is '+' or '-')
                {
                    q++;
                }

                int exponentStart = q;
                while (q < length && char.IsAsciiDigit(_text[q]))
                {
                    q++;
                }

                if (q == exponentStart)
                {
                    return Fail(q, "a digit of the exponent");
                }

                p = q;
            }

            if (!double.TryParse(_text.AsSpan(start, p - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            {
                Error = new SvgPathError(start, "a number within the range of a double", "'" + MessageText.Sanitize(_text.AsSpan(start, Math.Min(p - start, 24))) + "'");
                return false;
            }

            _args[index] = value;
            _position = p;
            return true;
        }
    }
}
