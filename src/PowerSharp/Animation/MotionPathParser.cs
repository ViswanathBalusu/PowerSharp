// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Animation;

/// <summary>
/// Why a motion path text was rejected (spec 20 section 6.8, FR-ANI-450): where, and in words. The reader of a file reports it as
/// PS2005 and keeps the raw text.
/// </summary>
/// <param name="Position">The zero-based UTF-16 offset in the text where the problem was detected.</param>
/// <param name="Message">What is wrong, in a sentence without the position.</param>
/// <param name="IsLimitExceeded"><see langword="true"/> when the text is well formed but has more points than the limit allows.</param>
public readonly record struct MotionPathParseError(int Position, string Message, bool IsLimitExceeded);

/// <summary>
/// The parser of the path string grammar of spec 20 section 6.8: <c>path = segment *( segment )</c>, <c>segment = command *( number
/// number )</c> with the commands <c>M L C Z E</c> in either case. It reads the text once from left to right without backtracking, so
/// its time and memory are linear in the length of the text, and it stops at the first problem or when a limit is exceeded.
/// </summary>
/// <remarks>
/// <para>
/// Coordinates repeat the command: <c>L 1 1 2 2</c> is two lines and <c>C</c> takes groups of three points, so that every repetition
/// becomes a segment of its own (FR-ANI-450). Numbers are separated by white space (space, tab, carriage return and line feed), or by
/// one comma with white space around it; a command letter needs no separator. A number is an optional sign, digits with an optional
/// point or a point with digits, and an optional exponent; a number that is directly followed by another character, as in
/// <c>1.2.3</c> or <c>1-2</c>, is rejected. Close and end commands take no coordinates.
/// </para>
/// </remarks>
internal static class MotionPathParser
{
    /// <summary>Parses a path.</summary>
    /// <param name="text">The path text.</param>
    /// <param name="maxPoints">The largest number of points that the path may have.</param>
    /// <param name="path">The path, or <see langword="null"/> on failure.</param>
    /// <param name="error">The failure, or the default value on success.</param>
    /// <returns><see langword="true"/> on success.</returns>
    internal static bool TryParse(string text, int maxPoints, [NotNullWhen(true)] out MotionPath? path, out MotionPathParseError error)
    {
        var reader = new Reader(text, maxPoints);
        if (reader.Run())
        {
            path = MotionPath.FromParsed([.. reader.Segments], text);
            error = default;
            return true;
        }

        path = null;
        error = reader.Error;
        return false;
    }

    private static bool IsWhitespace(char c)
    {
        return c is ' ' or '\t' or '\r' or '\n';
    }

    private static bool IsDigit(char c)
    {
        return c is >= '0' and <= '9';
    }

    private static bool IsCommandLetter(char c)
    {
        return c is 'M' or 'm' or 'L' or 'l' or 'C' or 'c' or 'Z' or 'z' or 'E' or 'e';
    }

    private static MotionPathCommand CommandOf(char letter)
    {
        return char.ToUpperInvariant(letter) switch
        {
            'M' => MotionPathCommand.MoveTo,
            'L' => MotionPathCommand.LineTo,
            'C' => MotionPathCommand.CurveTo,
            'Z' => MotionPathCommand.Close,
            _ => MotionPathCommand.End,
        };
    }

    // A character for a message: printable ASCII as itself, anything else as its code point.
    private static string Describe(char c)
    {
        return c is >= ' ' and <= '~'
            ? "'" + c + "'"
            : string.Create(CultureInfo.InvariantCulture, $"U+{(int)c:X4}");
    }

    private sealed class Reader
    {
        private readonly string _text;
        private readonly int _maxPoints;
        private int _position;
        private int _points;

        internal Reader(string text, int maxPoints)
        {
            _text = text;
            _maxPoints = maxPoints;
            Segments = [];
        }

        internal List<MotionPathSegment> Segments { get; }

        internal MotionPathParseError Error { get; private set; }

        internal bool Run()
        {
            SkipWhitespace();
            if (_position >= _text.Length)
            {
                return Fail(0, "The path is empty; it needs at least one command (M, L, C, Z or E).");
            }

            var numbers = new List<double>();
            var offsets = new List<int>();
            while (_position < _text.Length)
            {
                char letter = _text[_position];
                if (!IsCommandLetter(letter))
                {
                    return Fail(_position, "Expected a command (M, L, C, Z or E, in either case) but found " + Describe(letter) + ".");
                }

                int commandPosition = _position;
                _position++;
                numbers.Clear();
                offsets.Clear();
                if (!ReadNumbers(numbers, offsets, CommandOf(letter)) || !AddSegments(letter, commandPosition, numbers, offsets))
                {
                    return false;
                }

                SkipWhitespace();
            }

            return true;
        }

        // Reads the numbers that follow a command, up to the next command letter or the end of the text.
        private bool ReadNumbers(List<double> numbers, List<int> offsets, MotionPathCommand command)
        {
            bool needsNumber = true;
            while (true)
            {
                SkipWhitespace();
                if (_position >= _text.Length || IsCommandLetter(_text[_position]))
                {
                    return true;
                }

                char c = _text[_position];
                if (c == ',')
                {
                    // One comma is allowed between two numbers, never first and never twice.
                    if (numbers.Count == 0 || needsNumber)
                    {
                        return Fail(_position, "Unexpected ','; a comma may only separate two numbers.");
                    }

                    _position++;
                    SkipWhitespace();
                    needsNumber = true;
                    if (_position >= _text.Length || IsCommandLetter(_text[_position]) || _text[_position] == ',')
                    {
                        return Fail(_position, "Expected a number after ','.");
                    }

                    continue;
                }

                if (MotionPathSegment.PointCountOf(command) == 0)
                {
                    return Fail(_position, "The command '" + MotionPathSegment.LetterOf(command, false) + "' takes no coordinates but " + Describe(c) + " follows it.");
                }

                // Every pair is a point, whatever the command, so the limit is checked as the pairs arrive: a huge run of numbers never grows the list.
                if (numbers.Count % 2 == 0 && _points + (numbers.Count / 2) + 1 > _maxPoints)
                {
                    return FailLimit(_position, "The path has more than " + _maxPoints.ToString(CultureInfo.InvariantCulture) + " points.");
                }

                int start = _position;
                if (!ReadNumber(out double value))
                {
                    return false;
                }

                numbers.Add(value);
                offsets.Add(start);
                needsNumber = false;
            }
        }

        // Turns the numbers of one command into segments: one per point group.
        private bool AddSegments(char letter, int commandPosition, List<double> numbers, List<int> offsets)
        {
            MotionPathCommand command = CommandOf(letter);
            bool relative = char.IsLower(letter);
            int perSegment = MotionPathSegment.PointCountOf(command);
            if (perSegment == 0)
            {
                // No coordinates were accepted, so this is the single segment of the letter.
                return AddOne(MotionPathSegment.FromParsed(command, relative, []), commandPosition);
            }

            if (numbers.Count == 0)
            {
                return Fail(commandPosition, "The command '" + letter + "' needs coordinates.");
            }

            if (numbers.Count % 2 != 0)
            {
                return Fail(offsets[^1], "The coordinate is missing its y value; coordinates come in pairs.");
            }

            int pairs = numbers.Count / 2;
            if (pairs % perSegment != 0)
            {
                return Fail(
                    offsets[(pairs / perSegment * perSegment * 2)],
                    "The command '" + letter + "' takes groups of " + perSegment.ToString(CultureInfo.InvariantCulture) + " points (" + (perSegment * 2).ToString(CultureInfo.InvariantCulture) + " numbers) but the coordinates end after " + pairs.ToString(CultureInfo.InvariantCulture) + ".");
            }

            for (int pair = 0; pair < pairs; pair += perSegment)
            {
                var points = new SlidePoint[perSegment];
                for (int i = 0; i < perSegment; i++)
                {
                    points[i] = new SlidePoint(numbers[(pair + i) * 2], numbers[((pair + i) * 2) + 1]);
                }

                if (!AddOne(MotionPathSegment.FromParsed(command, relative, points), offsets[pair * 2]))
                {
                    return false;
                }
            }

            return true;
        }

        private bool AddOne(MotionPathSegment segment, int position)
        {
            _points += segment.Points.Count;
            if (_points > _maxPoints)
            {
                return FailLimit(position, "The path has more than " + _maxPoints.ToString(CultureInfo.InvariantCulture) + " points.");
            }

            Segments.Add(segment);
            return true;
        }

        // number = [ "+" / "-" ] ( 1*DIGIT [ "." *DIGIT ] / "." 1*DIGIT ) [ ( "e" / "E" ) [ "+" / "-" ] 1*DIGIT ]
        // The exponent is only taken when digits follow, because a lone e or E is the end command.
        private bool ReadNumber(out double value)
        {
            value = 0;
            int start = _position;
            int i = _position;
            if (i < _text.Length && _text[i] is '+' or '-')
            {
                i++;
            }

            int digitsBefore = 0;
            while (i < _text.Length && IsDigit(_text[i]))
            {
                i++;
                digitsBefore++;
            }

            int digitsAfter = 0;
            if (i < _text.Length && _text[i] == '.')
            {
                i++;
                while (i < _text.Length && IsDigit(_text[i]))
                {
                    i++;
                    digitsAfter++;
                }
            }

            if (digitsBefore + digitsAfter == 0)
            {
                return Fail(start, i < _text.Length ? "Expected a number but found " + Describe(_text[i]) + "." : "Expected a number but the text ends.");
            }

            if (i < _text.Length && _text[i] is 'e' or 'E')
            {
                int j = i + 1;
                if (j < _text.Length && _text[j] is '+' or '-')
                {
                    j++;
                }

                if (j < _text.Length && IsDigit(_text[j]))
                {
                    while (j < _text.Length && IsDigit(_text[j]))
                    {
                        j++;
                    }

                    i = j;
                }
            }

            // A number is followed by a separator, a command letter or the end; "1.2.3" and "1-2" are not two numbers.
            if (i < _text.Length && !IsWhitespace(_text[i]) && _text[i] != ',' && !IsCommandLetter(_text[i]))
            {
                return Fail(i, "Expected a space, a comma or a command after the number but found " + Describe(_text[i]) + ".");
            }

            ValueParseResult<double> parsed = OoxmlValues.ParseDouble(_text.AsSpan(start, i - start));
            if (!parsed.HasValue || !double.IsFinite(parsed.Value))
            {
                return Fail(start, "The number is too long or outside the range of a double.");
            }

            value = parsed.Value;
            _position = i;
            return true;
        }

        private void SkipWhitespace()
        {
            while (_position < _text.Length && IsWhitespace(_text[_position]))
            {
                _position++;
            }
        }

        private bool Fail(int position, string message)
        {
            Error = new MotionPathParseError(position, message, false);
            return false;
        }

        private bool FailLimit(int position, string message)
        {
            Error = new MotionPathParseError(position, message, true);
            return false;
        }
    }
}
