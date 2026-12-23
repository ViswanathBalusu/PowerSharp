// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Imaging;

/// <summary>How far a word may differ from its reference. Every limit must hold for the word to match.</summary>
public sealed record TextInkLimits
{
    /// <summary>Gets the offset around which <see cref="Offset"/> holds: not zero where the reference is known to fit glyphs to whole pixels.</summary>
    public (double X, double Y) ExpectedOffset { get; init; }

    /// <summary>Gets the spread around which <see cref="Spread"/> holds: not one where the reference is known to round the size to whole pixels.</summary>
    public double ExpectedSpread { get; init; } = 1;

    /// <summary>Gets the largest distance between the centers of the ink, in pixels, in either direction.</summary>
    public required double Offset { get; init; }

    /// <summary>Gets the largest relative difference of the spread of the ink, in either direction: the size and the width of the letters.</summary>
    public required double Spread { get; init; }

    /// <summary>Gets the largest relative difference of the amount of ink: the weight of the strokes and the contrast of the color.</summary>
    public required double Amount { get; init; }

    /// <summary>Gets the largest distance between the directions of the colors, from 0 to 2.</summary>
    public required double Color { get; init; }

    /// <summary>Gets the smallest correlation of the shapes, both smoothed so that the rendering of glyph edges counts little.</summary>
    public required double Shape { get; init; }
}

/// <summary>One word of two pictures and how it differs.</summary>
/// <param name="X">The left column of the word in either picture.</param>
/// <param name="Y">The top row.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="OffsetX">The distance of the centers of the ink, positive when the picture is to the right of the reference.</param>
/// <param name="OffsetY">The same downwards.</param>
/// <param name="SpreadX">The horizontal spread of the ink divided by that of the reference.</param>
/// <param name="SpreadY">The vertical spread divided by that of the reference.</param>
/// <param name="Amount">The amount of ink divided by that of the reference.</param>
/// <param name="Color">The distance between the directions of the colors, from 0 to 2.</param>
/// <param name="Shape">The correlation of the smoothed shapes, 1 for equal shapes.</param>
public sealed record TextInkWord(int X, int Y, int Width, int Height, double OffsetX, double OffsetY, double SpreadX, double SpreadY, double Amount, double Color, double Shape)
{
    /// <summary>Tests the word.</summary>
    /// <param name="limits">The limits.</param>
    /// <returns><see langword="true"/> when no limit is exceeded.</returns>
    public bool IsWithin(TextInkLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);

        // Written so that a value that is not a number fails.
        return Math.Abs(OffsetX - limits.ExpectedOffset.X) <= limits.Offset && Math.Abs(OffsetY - limits.ExpectedOffset.Y) <= limits.Offset
            && Math.Abs(SpreadX - limits.ExpectedSpread) <= limits.Spread && Math.Abs(SpreadY - limits.ExpectedSpread) <= limits.Spread
            && Math.Abs(Amount - 1) <= limits.Amount && Color <= limits.Color && Shape >= limits.Shape;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"word at {X},{Y} ({Width} x {Height}): offset {OffsetX:F2},{OffsetY:F2} spread {SpreadX:F3},{SpreadY:F3} amount {Amount:F3} color {Color:F3} shape {Shape:F3}");
    }
}

/// <summary>
/// Compares text word by word in what a reader sees: where the ink is, how large and how heavy it is, its color and its shape. SSIM (FR-TST-141) weighs the smoothing of glyph edges,
/// which differs between any two rasterizers, as much as a wrong letter; these measures do not.
/// </summary>
/// <remarks>
/// The ink of a picture is the picture minus the same picture without its text, so fills and borders drop out. Words are the connected parts of the ink of both pictures together: a
/// word that is missing in one of them has no ink there and fails.
/// </remarks>
public static class TextInk
{
    private const int GapX = 4;
    private const int GapY = 2;
    private const int Margin = 4;

    // A channel difference that counts as ink when the words are looked for, and the ink of the smallest part: a period has more.
    private const double Threshold = 24;
    private const double SmallestInk = 2 * 255;

    /// <summary>Compares the text of two pictures.</summary>
    /// <param name="expected">The reference with its text.</param>
    /// <param name="expectedWithoutText">The reference without text; <see langword="null"/> for white paper.</param>
    /// <param name="actual">The picture with its text.</param>
    /// <param name="actualWithoutText">The picture without text; <see langword="null"/> for white paper.</param>
    /// <returns>The words from top to bottom.</returns>
    /// <exception cref="ArgumentException">The sizes differ.</exception>
    public static IReadOnlyList<TextInkWord> Compare(RgbaImage expected, RgbaImage? expectedWithoutText, RgbaImage actual, RgbaImage? actualWithoutText)
    {
        ImageComparer.RequireSameSize(expected, actual);
        (int width, int height) = (expected.Width, expected.Height);
        double[] first = Ink(expected, expectedWithoutText);
        double[] second = Ink(actual, actualWithoutText);
        List<TextInkWord> words = [];
        foreach ((int left, int top, int right, int bottom) in Parts(first, second, width, height))
        {
            Moments a = Measure(first, width, left, top, right, bottom);
            Moments b = Measure(second, width, left, top, right, bottom);
            if (Math.Max(a.Amount, b.Amount) < SmallestInk)
            {
                continue;
            }

            words.Add(new TextInkWord(
                left,
                top,
                right - left,
                bottom - top,
                b.X - a.X,
                b.Y - a.Y,
                b.SpreadX / a.SpreadX,
                b.SpreadY / a.SpreadY,
                b.Amount / a.Amount,
                Distance(a.Color, b.Color),
                Correlation(first, second, width, height, left, top, right, bottom)));
        }

        return words;
    }

    /// <summary>
    /// Takes the median of each measure. The place and the width of one word differ by the fitting of its glyphs to whole pixels, which goes either way; a fault of the font, the size,
    /// the weight, the color or the place moves all words the same way and shows in the median long before it shows in a word.
    /// </summary>
    /// <param name="words">The words, at least one.</param>
    /// <returns>The medians, with the box that holds all words.</returns>
    /// <exception cref="ArgumentException">There are no words.</exception>
    public static TextInkWord Median(IReadOnlyList<TextInkWord> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (words.Count == 0)
        {
            throw new ArgumentException("There are no words.", nameof(words));
        }

        double Of(Func<TextInkWord, double> measure)
        {
            double[] values = [.. words.Select(measure).Order()];
            return (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
        }

        (int left, int top) = (words.Min(static word => word.X), words.Min(static word => word.Y));
        return new TextInkWord(
            left,
            top,
            words.Max(static word => word.X + word.Width) - left,
            words.Max(static word => word.Y + word.Height) - top,
            Of(static word => word.OffsetX),
            Of(static word => word.OffsetY),
            Of(static word => word.SpreadX),
            Of(static word => word.SpreadY),
            Of(static word => word.Amount),
            Of(static word => word.Color),
            Of(static word => word.Shape));
    }

    // Three signed values per pixel: what the text changed.
    private static double[] Ink(RgbaImage image, RgbaImage? without)
    {
        if (without is not null)
        {
            ImageComparer.RequireSameSize(image, without);
        }

        byte[] pixels = image.Over(255).Pixels;
        byte[]? paper = without?.Over(255).Pixels;
        double[] ink = new double[image.Width * image.Height * 3];
        for (int i = 0, p = 0; i < ink.Length; i += 3, p += 4)
        {
            for (int c = 0; c < 3; c++)
            {
                ink[i + c] = pixels[p + c] - (paper is null ? 255 : paper[p + c]);
            }
        }

        return ink;
    }

    private static double Strength(double[] ink, int index)
    {
        return Math.Max(Math.Abs(ink[index]), Math.Max(Math.Abs(ink[index + 1]), Math.Abs(ink[index + 2])));
    }

    private static List<(int Left, int Top, int Right, int Bottom)> Parts(double[] first, double[] second, int width, int height)
    {
        bool[] open = new bool[width * height];
        for (int i = 0; i < open.Length; i++)
        {
            open[i] = Strength(first, 3 * i) >= Threshold || Strength(second, 3 * i) >= Threshold;
        }

        List<(int, int, int, int)> parts = [];
        Stack<int> pending = new();
        for (int start = 0; start < open.Length; start++)
        {
            if (!open[start])
            {
                continue;
            }

            (int left, int top, int right, int bottom) = (width, height, 0, 0);
            open[start] = false;
            pending.Push(start);
            while (pending.TryPop(out int index))
            {
                (int x, int y) = (index % width, index / width);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                for (int j = Math.Max(0, y - GapY); j <= Math.Min(height - 1, y + GapY); j++)
                {
                    for (int i = Math.Max(0, x - GapX); i <= Math.Min(width - 1, x + GapX); i++)
                    {
                        int next = (j * width) + i;
                        if (open[next])
                        {
                            open[next] = false;
                            pending.Push(next);
                        }
                    }
                }
            }

            parts.Add((left, top, right, bottom));
        }

        return parts;
    }

    private static Moments Measure(double[] ink, int width, int left, int top, int right, int bottom)
    {
        double amount = 0, x = 0, y = 0, xx = 0, yy = 0;
        double[] color = new double[3];
        for (int j = top; j < bottom; j++)
        {
            for (int i = left; i < right; i++)
            {
                int index = 3 * ((j * width) + i);
                double strength = Strength(ink, index);
                amount += strength;
                x += strength * i;
                y += strength * j;
                xx += strength * i * i;
                yy += strength * j * j;
                for (int c = 0; c < 3; c++)
                {
                    color[c] += ink[index + c];
                }
            }
        }

        double length = Math.Sqrt((color[0] * color[0]) + (color[1] * color[1]) + (color[2] * color[2]));
        for (int c = 0; c < 3; c++)
        {
            color[c] /= length;
        }

        (x, y) = (x / amount, y / amount);

        // A twelfth of a pixel is the spread within a pixel, so that a line of one pixel has a spread too.
        return new Moments(amount, x, y, Math.Sqrt(Math.Max(0, (xx / amount) - (x * x)) + (1.0 / 12)), Math.Sqrt(Math.Max(0, (yy / amount) - (y * y)) + (1.0 / 12)), color);
    }

    private static double Distance(double[] first, double[] second)
    {
        double sum = 0;
        for (int c = 0; c < 3; c++)
        {
            sum += (first[c] - second[c]) * (first[c] - second[c]);
        }

        return Math.Sqrt(sum);
    }

    private static double Correlation(double[] first, double[] second, int width, int height, int left, int top, int right, int bottom)
    {
        (left, top, right, bottom) = (Math.Max(0, left - Margin), Math.Max(0, top - Margin), Math.Min(width, right + Margin), Math.Min(height, bottom + Margin));
        double[] a = Smooth(first, width, left, top, right - left, bottom - top);
        double[] b = Smooth(second, width, left, top, right - left, bottom - top);
        (double meanA, double meanB) = (a.Average(), b.Average());
        double ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Length; i++)
        {
            ab += (a[i] - meanA) * (b[i] - meanB);
            aa += (a[i] - meanA) * (a[i] - meanA);
            bb += (b[i] - meanB) * (b[i] - meanB);
        }

        return ab / Math.Sqrt(aa * bb);
    }

    // The binomial 1 4 6 4 1 in both directions: a standard deviation of one pixel.
    private static double[] Smooth(double[] ink, int width, int left, int top, int columns, int rows)
    {
        ReadOnlySpan<double> weights = [0.0625, 0.25, 0.375, 0.25, 0.0625];
        double[] plane = new double[columns * rows], across = new double[columns * rows], result = new double[columns * rows];
        for (int i = 0; i < plane.Length; i++)
        {
            plane[i] = Strength(ink, 3 * (((top + (i / columns)) * width) + left + (i % columns)));
        }

        for (int i = 0; i < plane.Length; i++)
        {
            for (int k = -2; k <= 2; k++)
            {
                int x = (i % columns) + k;
                across[i] += x >= 0 && x < columns ? weights[k + 2] * plane[i + k] : 0;
            }
        }

        for (int i = 0; i < plane.Length; i++)
        {
            for (int k = -2; k <= 2; k++)
            {
                int y = (i / columns) + k;
                result[i] += y >= 0 && y < rows ? weights[k + 2] * across[i + (k * columns)] : 0;
            }
        }

        return result;
    }

    private sealed record Moments(double Amount, double X, double Y, double SpreadX, double SpreadY, double[] Color);
}
