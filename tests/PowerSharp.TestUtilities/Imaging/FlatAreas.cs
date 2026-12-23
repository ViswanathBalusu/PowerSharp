// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Imaging;

/// <summary>How two pictures of fills and lines differ when the smoothing of edges does not count.</summary>
/// <param name="FlatDifference">The largest difference of a channel in the areas that have one color in both pictures.</param>
/// <param name="FlatShare">The share of the pixels that lie in such areas.</param>
/// <param name="EdgeDifference">The largest difference of a channel between a pixel of either picture and the most similar pixel beside or at its place in the other.</param>
public sealed record FlatAreaComparison(int FlatDifference, double FlatShare, int EdgeDifference);

/// <summary>
/// Compares fills and lines. Two rasterizers give a fill the same color to the last bit, but draw a line of 1.33 pixels either as one pixel or as two that are partly covered, which
/// SSIM (FR-TST-141) counts like a line of another color.
/// </summary>
public static class FlatAreas
{
    private const int Radius = 2;
    private const int SameColor = 2;

    /// <summary>Compares two pictures.</summary>
    /// <param name="expected">The reference.</param>
    /// <param name="actual">The picture, of the same size.</param>
    /// <returns>The differences.</returns>
    /// <exception cref="ArgumentException">The sizes differ.</exception>
    public static FlatAreaComparison Compare(RgbaImage expected, RgbaImage actual)
    {
        ImageComparer.RequireSameSize(expected, actual);
        (RgbaImage first, RgbaImage second) = (expected.Over(255), actual.Over(255));
        int flat = 0, count = 0, edge = 0;
        for (int y = 0; y < first.Height; y++)
        {
            for (int x = 0; x < first.Width; x++)
            {
                if (IsFlat(first, x, y) && IsFlat(second, x, y))
                {
                    count++;
                    flat = Math.Max(flat, Difference(first, x, y, second, x, y));
                }

                edge = Math.Max(edge, Math.Max(Nearest(first, second, x, y), Nearest(second, first, x, y)));
            }
        }

        return new FlatAreaComparison(flat, (double)count / ((long)first.Width * first.Height), edge);
    }

    private static bool IsFlat(RgbaImage image, int x, int y)
    {
        for (int j = Math.Max(0, y - Radius); j <= Math.Min(image.Height - 1, y + Radius); j++)
        {
            for (int i = Math.Max(0, x - Radius); i <= Math.Min(image.Width - 1, x + Radius); i++)
            {
                if (Difference(image, x, y, image, i, j) > SameColor)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static int Nearest(RgbaImage from, RgbaImage to, int x, int y)
    {
        int nearest = Difference(from, x, y, to, x, y);
        for (int j = Math.Max(0, y - 1); j <= Math.Min(to.Height - 1, y + 1) && nearest > 0; j++)
        {
            for (int i = Math.Max(0, x - 1); i <= Math.Min(to.Width - 1, x + 1); i++)
            {
                nearest = Math.Min(nearest, Difference(from, x, y, to, i, j));
            }
        }

        return nearest;
    }

    private static int Difference(RgbaImage first, int x, int y, RgbaImage second, int i, int j)
    {
        ReadOnlySpan<byte> a = first.Pixels.AsSpan(4 * ((y * first.Width) + x), 3);
        ReadOnlySpan<byte> b = second.Pixels.AsSpan(4 * ((j * second.Width) + i), 3);
        return Math.Max(Math.Abs(a[0] - b[0]), Math.Max(Math.Abs(a[1] - b[1]), Math.Abs(a[2] - b[2])));
    }
}
