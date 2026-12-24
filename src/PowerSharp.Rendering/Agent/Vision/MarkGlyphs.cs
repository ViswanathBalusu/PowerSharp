// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Rendering.Vision;

/// <summary>
/// The characters of badges, labels and legends, drawn as lines. They need no font, so that a badge looks the same on every computer. A digit is 12 units high; the
/// base line is at 13. Letters are small ones; a capital is drawn as its small letter.
/// </summary>
internal static class MarkGlyphs
{
    private const float CapHeight = 12;
    private const float Top = 1;
    private const float BadgeCapShare = 0.58f;

    /// <summary>Gets the width of the badge of a number.</summary>
    internal static int GetBadgeWidth(int number, int height)
    {
        string text = number.ToString(CultureInfo.InvariantCulture);
        return Math.Max(height, (int)Math.Ceiling(Measure(text, height * BadgeCapShare) + (height * 0.5f)));
    }

    /// <summary>Gets the height of the digits of a badge.</summary>
    internal static float GetBadgeCapHeight(int height)
    {
        return height * BadgeCapShare;
    }

    /// <summary>Gets the width of a text.</summary>
    /// <param name="text">Digits, Latin letters and the signs of refs; other characters are left out.</param>
    /// <param name="capHeight">The height of a digit.</param>
    internal static float Measure(string text, float capHeight)
    {
        float width = 0;
        foreach (char c in text)
        {
            width += GetAdvance(c);
        }

        return Math.Max(width - 2, 0) * capHeight / CapHeight;
    }

    /// <summary>Draws a text on one line.</summary>
    /// <param name="builder">Takes the lines.</param>
    /// <param name="text">The text.</param>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge of the digits.</param>
    /// <param name="capHeight">The height of a digit.</param>
    /// <param name="weight">The width of the lines in units; a digit is 12 high.</param>
    /// <param name="paint">The color.</param>
    internal static void Draw(DisplayListBuilder builder, string text, float x, float y, float capHeight, float weight, PaintId paint)
    {
        float scale = capHeight / CapHeight;
        StrokeId stroke = builder.AddStroke(new StrokeStyle(weight, StrokeCap.Round, StrokeJoin.Round));
        foreach (char c in text)
        {
            var path = new PathBuilder();
            Build(path, c);
            var outline = path.ToPath();
            if (!outline.IsEmpty)
            {
                using BuilderScope place = builder.Transform(Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(x, y - (Top * scale)));
                builder.StrokePath(builder.AddPath(outline), stroke, paint);
            }

            x += GetAdvance(c) * scale;
        }
    }

    // The width of a character with 2 units of space after it.
    private static float GetAdvance(char c)
    {
        return c switch
        {
            >= '0' and <= '9' => 11,
            'm' or 'w' => 12,
            >= 'A' and <= 'Z' => GetAdvance((char)(c | 0x20)),
            'l' or 'i' or 'j' or ':' or '.' or ',' => 5,
            '[' or ']' => 5.5f,
            ' ' => 6,
            'f' or 'r' or 't' or '/' => 6.5f,
            '-' => 7.5f,
            (>= 'a' and <= 'z') or '+' or '_' => 9.5f,
            _ => 0,
        };
    }

    private static void Build(PathBuilder path, char c)
    {
        switch (c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c)
        {
            case '0':
                Ellipse(path, 4.5f, 7, 3.6f, 6);
                break;
            case '1':
                Line(path, new(1.8f, 3.6f), new(5, 1), new(5, 13));
                break;
            case '2':
                _ = path.MoveTo(new(1.1f, 4.4f)).CubicTo(new(1.3f, -0.1f), new(8, 0), new(7.9f, 4.4f)).CubicTo(new(7.8f, 7.2f), new(3.6f, 9.6f), new(1, 13)).LineTo(new(8.1f, 13));
                break;
            case '3':
                _ = path.MoveTo(new(1.4f, 1)).LineTo(new(7.6f, 1)).LineTo(new(4.4f, 5.6f)).CubicTo(new(9.2f, 5.4f), new(9.4f, 13), new(4.2f, 13)).CubicTo(new(2.6f, 13), new(1.4f, 12.4f), new(0.8f, 11.2f));
                break;
            case '4':
                Line(path, new(6.3f, 13), new(6.3f, 1), new(0.6f, 9.6f), new(8.6f, 9.6f));
                break;
            case '5':
                _ = path.MoveTo(new(7.6f, 1)).LineTo(new(2, 1)).LineTo(new(1.6f, 6.3f)).CubicTo(new(4.2f, 4.7f), new(8.3f, 5.4f), new(8.2f, 9)).CubicTo(new(8.1f, 13.6f), new(2.6f, 14), new(0.9f, 11.4f));
                break;
            case '6':
                _ = path.MoveTo(new(6.6f, 1)).CubicTo(new(3.4f, 2.6f), new(1, 5.8f), new(0.9f, 9.2f));
                Ellipse(path, 4.5f, 9.2f, 3.6f, 3.8f);
                break;
            case '7':
                Line(path, new(1, 1), new(8.1f, 1), new(3.6f, 13));
                break;
            case '8':
                Ellipse(path, 4.5f, 3.8f, 2.9f, 2.8f);
                Ellipse(path, 4.5f, 9.8f, 3.6f, 3.2f);
                break;
            case '9':
                _ = path.MoveTo(new(2.4f, 13)).CubicTo(new(5.6f, 11.4f), new(8, 8.2f), new(8.1f, 4.8f));
                Ellipse(path, 4.5f, 4.8f, 3.6f, 3.8f);
                break;
            case 's':
                _ = path.MoveTo(new(6.4f, 6.5f)).CubicTo(new(5.4f, 4.6f), new(1.3f, 4.6f), new(1.3f, 7)).CubicTo(new(1.3f, 9.7f), new(6.6f, 8.3f), new(6.6f, 10.9f)).CubicTo(new(6.6f, 13.5f), new(2, 13.6f), new(0.9f, 11.5f));
                break;
            case 'l':
                Line(path, new(1.5f, 1), new(1.5f, 13));
                break;
            case 'i':
                Line(path, new(1.5f, 5.4f), new(1.5f, 13));
                Dot(path, 1.5f, 1.8f);
                break;
            case 'd':
                Ellipse(path, 3.7f, 9.2f, 2.9f, 3.8f);
                Line(path, new(6.6f, 1), new(6.6f, 13));
                break;
            case 'e':
                _ = path.MoveTo(new(0.9f, 9)).LineTo(new(6.8f, 9)).CubicTo(new(6.8f, 4.1f), new(0.8f, 4.1f), new(0.8f, 9.2f)).CubicTo(new(0.8f, 13.8f), new(5.2f, 13.8f), new(6.5f, 11.7f));
                break;
            case ':':
                Dot(path, 1.5f, 6.6f);
                Dot(path, 1.5f, 12.4f);
                break;
            case 'a':
                Ellipse(path, 3.7f, 9.2f, 2.9f, 3.8f);
                Line(path, new(6.6f, 5.4f), new(6.6f, 13));
                break;
            case 'b':
                Ellipse(path, 3.9f, 9.2f, 2.9f, 3.8f);
                Line(path, new(1, 1), new(1, 13));
                break;
            case 'c':
                _ = path.MoveTo(new(6.5f, 6.7f)).CubicTo(new(4.6f, 4.6f), new(0.8f, 5), new(0.8f, 9.2f)).CubicTo(new(0.8f, 13.4f), new(4.6f, 13.8f), new(6.5f, 11.7f));
                break;
            case 'f':
                _ = path.MoveTo(new(5, 1.3f)).CubicTo(new(3, 0.6f), new(2.2f, 1.6f), new(2.2f, 3.6f)).LineTo(new(2.2f, 13));
                Line(path, new(0.4f, 5.6f), new(4.6f, 5.6f));
                break;
            case 'g':
                Ellipse(path, 3.7f, 9.2f, 2.9f, 3.8f);
                _ = path.MoveTo(new(6.6f, 5.4f)).LineTo(new(6.6f, 13.4f)).CubicTo(new(6.6f, 16.8f), new(2.4f, 16.9f), new(1.2f, 15.2f));
                break;
            case 'h':
                Line(path, new(1, 1), new(1, 13));
                Arch(path, 1, 6.6f);
                break;
            case 'j':
                _ = path.MoveTo(new(2, 5.4f)).LineTo(new(2, 14.4f)).CubicTo(new(2, 16), new(1, 16.6f), new(0, 16.2f));
                Dot(path, 2, 1.8f);
                break;
            case 'k':
                Line(path, new(1, 1), new(1, 13));
                Line(path, new(6.2f, 5.4f), new(1, 9.8f));
                Line(path, new(2.8f, 8.4f), new(6.6f, 13));
                break;
            case 'm':
                Line(path, new(1, 5.4f), new(1, 13));
                Arch(path, 1, 5);
                Arch(path, 5, 9);
                break;
            case 'n':
                Line(path, new(1, 5.4f), new(1, 13));
                Arch(path, 1, 6.6f);
                break;
            case 'o':
                Ellipse(path, 3.8f, 9.2f, 3, 3.8f);
                break;
            case 'p':
                Ellipse(path, 3.9f, 9.2f, 2.9f, 3.8f);
                Line(path, new(1, 5.4f), new(1, 16.4f));
                break;
            case 'q':
                Ellipse(path, 3.7f, 9.2f, 2.9f, 3.8f);
                Line(path, new(6.6f, 5.4f), new(6.6f, 16.4f));
                break;
            case 'r':
                Line(path, new(1, 5.4f), new(1, 13));
                _ = path.MoveTo(new(1, 8)).CubicTo(new(1.8f, 5.8f), new(3.2f, 5.1f), new(4.8f, 5.6f));
                break;
            case 't':
                _ = path.MoveTo(new(2.2f, 2.2f)).LineTo(new(2.2f, 10.8f)).CubicTo(new(2.2f, 13), new(3.4f, 13.4f), new(5, 12.8f));
                Line(path, new(0.4f, 5.6f), new(4.8f, 5.6f));
                break;
            case 'u':
                _ = path.MoveTo(new(1, 5.4f)).LineTo(new(1, 10)).CubicTo(new(1, 14), new(5.6f, 13.8f), new(6.6f, 10.4f));
                Line(path, new(6.6f, 5.4f), new(6.6f, 13));
                break;
            case 'v':
                Line(path, new(0.6f, 5.4f), new(3.7f, 13), new(6.8f, 5.4f));
                break;
            case 'w':
                Line(path, new(0.6f, 5.4f), new(2.8f, 13), new(5.2f, 6.6f), new(7.6f, 13), new(9.8f, 5.4f));
                break;
            case 'x':
                Line(path, new(0.8f, 5.4f), new(6.6f, 13));
                Line(path, new(6.6f, 5.4f), new(0.8f, 13));
                break;
            case 'y':
                Line(path, new(0.6f, 5.4f), new(3.8f, 13));
                Line(path, new(7, 5.4f), new(2.6f, 16.4f));
                break;
            case 'z':
                Line(path, new(0.8f, 5.4f), new(6.4f, 5.4f), new(0.8f, 13), new(6.6f, 13));
                break;
            case '/':
                Line(path, new(4.6f, 1), new(0.6f, 14));
                break;
            case '.':
                Dot(path, 1.5f, 12.4f);
                break;
            case ',':
                Line(path, new(1.7f, 12.2f), new(1, 15));
                break;
            case '-':
                Line(path, new(1, 9), new(5, 9));
                break;
            case '+':
                Line(path, new(1, 9), new(6.6f, 9));
                Line(path, new(3.8f, 6.2f), new(3.8f, 11.8f));
                break;
            case '_':
                Line(path, new(0.5f, 14.5f), new(7, 14.5f));
                break;
            case '[':
                Line(path, new(3.6f, 0.6f), new(1.2f, 0.6f), new(1.2f, 15), new(3.6f, 15));
                break;
            case ']':
                Line(path, new(0.6f, 0.6f), new(3, 0.6f), new(3, 15), new(0.6f, 15));
                break;
            default:
                break;
        }
    }

    private static void Line(PathBuilder path, params ReadOnlySpan<Vector2> points)
    {
        _ = path.MoveTo(points[0]);
        foreach (Vector2 point in points[1..])
        {
            _ = path.LineTo(point);
        }
    }

    // The bow of n from one stem to the next.
    private static void Arch(PathBuilder path, float from, float to)
    {
        float width = to - from;
        _ = path.MoveTo(new(from, 7.9f)).CubicTo(new(from + (0.18f * width), 5), new(to, 4.4f), new(to, 8.2f)).LineTo(new(to, 13));
    }

    private static void Dot(PathBuilder path, float x, float y)
    {
        Line(path, new(x, y), new(x, y + 0.05f));
    }

    private static void Ellipse(PathBuilder path, float x, float y, float rx, float ry)
    {
        _ = path.MoveTo(new(x + rx, y)).ArcTo(new Vector2(x, y), new Vector2(rx, ry), 0, 0, MathF.Tau).Close();
    }
}
