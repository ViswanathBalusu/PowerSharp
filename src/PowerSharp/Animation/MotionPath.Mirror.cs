// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Animation;

// The mirror image of a path (T20.13.07, FR-ANI-237).
public sealed partial class MotionPath
{
    // The path that this one is the mirror image of, so that a second mirroring gives back the path itself with its text.
    private MotionPath? _original;
    private MirrorAxis _axis;

    /// <summary>
    /// Makes the path that an object takes on a mirrored slide. The points are distances from the place of the object, so that only their sign changes. Mirroring the result again gives this path.
    /// </summary>
    /// <param name="axis">The axis.</param>
    /// <returns>The mirrored path.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="axis"/> is not a member of the enumeration.</exception>
    public MotionPath Mirror(MirrorAxis axis)
    {
        ModelProperty.ThrowIfUndefined(axis, nameof(axis));
        if (_original is { } original && _axis == axis)
        {
            return original;
        }

        MotionPathSegment[] segments = Array.ConvertAll(_segments, segment => segment.Mirror(axis));

        // The text of the file with other signs, when that is the same path.
        MotionPath mirrored = RawText is { } text && TryParse(FlipSigns(text, axis), out MotionPath? parsed) && parsed._segments.AsSpan().SequenceEqual(segments) ? parsed : new MotionPath(segments, null);
        mirrored._original = this;
        mirrored._axis = axis;
        return mirrored;
    }

    /// <summary>Gives a distance on one axis its place on the mirrored slide, without making a negative zero.</summary>
    /// <param name="point">The distance from the place of the object.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The mirrored distance.</returns>
    internal static SlidePoint Flip(SlidePoint point, MirrorAxis axis)
    {
        return axis == MirrorAxis.Horizontal ? point with { X = 0 - point.X } : point with { Y = 0 - point.Y };
    }

    // All numbers of a path are the X and the Y of points by turns.
    private static string FlipSigns(string text, MirrorAxis axis)
    {
        var builder = new StringBuilder(text.Length + 16);
        int number = 0;
        int position = 0;
        while (position < text.Length)
        {
            int end = EndOfNumber(text, position);
            if (end == position)
            {
                builder.Append(text[position++]);
                continue;
            }

            ReadOnlySpan<char> token = text.AsSpan(position, end - position);
            if (number++ % 2 == (int)axis && token.IndexOfAnyInRange('1', '9') >= 0)
            {
                if (token[0] is '-' or '+')
                {
                    builder.Append(token[0] == '-' ? string.Empty : "-").Append(token[1..]);
                }
                else
                {
                    builder.Append('-').Append(token);
                }
            }
            else
            {
                builder.Append(token);
            }

            position = end;
        }

        return builder.ToString();
    }

    private static int EndOfNumber(string text, int start)
    {
        int position = start;
        if (text[position] is '-' or '+')
        {
            position++;
        }

        int digits = 0;
        for (bool hasPoint = false; position < text.Length && (char.IsAsciiDigit(text[position]) || (text[position] == '.' && !hasPoint)); position++)
        {
            hasPoint |= text[position] == '.';
            digits += text[position] == '.' ? 0 : 1;
        }

        if (digits == 0)
        {
            return start;
        }

        // An E with digits behind it is an exponent; alone it is the end of the path.
        int exponent = position + 1;
        if (position < text.Length && text[position] is 'e' or 'E')
        {
            exponent += exponent < text.Length && text[exponent] is '-' or '+' ? 1 : 0;
            if (exponent < text.Length && char.IsAsciiDigit(text[exponent]))
            {
                for (position = exponent; position < text.Length && char.IsAsciiDigit(text[position]); position++)
                {
                }
            }
        }

        return position;
    }
}
