// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Visual;

/// <summary>
/// Where two images of a page differ, small enough to compare pages with each other (T36.26.03, FR-TST-151): the share of each cell of a grid that the heatmap would show, and the elements under it.
/// </summary>
/// <param name="Grid">
/// One digit for each cell, row by row: 0 for a cell without a difference above 2/255, 1 for less than an eighth of its pixels, 2 for less than a half and 3 for more.
/// </param>
/// <param name="Elements">
/// The refs of the elements on top of the differing pixels, the one with the most of them first. Elements with less than <see cref="LeastShare"/> of them are left out.
/// </param>
public sealed record DifferenceSignature(string Grid, IReadOnlyList<string> Elements)
{
    /// <summary>The number of columns of the grid.</summary>
    public const int Columns = 16;

    /// <summary>The number of rows of the grid.</summary>
    public const int Rows = 9;

    /// <summary>The smallest share of the differing pixels that an element needs to be named.</summary>
    public const double LeastShare = 0.1;

    /// <summary>The largest difference that does not count, as in the regression threshold of FR-TST-144.</summary>
    private const int Tolerance = 2;

    /// <summary>Computes the signature.</summary>
    /// <param name="expected">The baseline.</param>
    /// <param name="actual">The image, of the same size.</param>
    /// <param name="elements">The elements back to front.</param>
    /// <param name="mask">Regions that count as equal, or <see langword="null"/>.</param>
    /// <returns>The signature.</returns>
    /// <exception cref="ArgumentException">The sizes differ.</exception>
    public static DifferenceSignature Create(RgbaImage expected, RgbaImage actual, IReadOnlyList<PageElement> elements, ImageMask? mask = null)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ImageComparer.RequireSameSize(expected, actual);
        RgbaImage masked = mask is null ? actual : mask.Apply(expected, actual);
        int[] differing = new int[Columns * Rows];
        int[] pixels = new int[Columns * Rows];
        int[] above = new int[elements.Count];
        int total = 0;
        for (int y = 0; y < expected.Height; y++)
        {
            int row = (int)((long)y * Rows / expected.Height);
            for (int x = 0; x < expected.Width; x++)
            {
                int cell = (row * Columns) + (int)((long)x * Columns / expected.Width);
                pixels[cell]++;
                if (!Differs(expected.Pixels, masked.Pixels, ((y * expected.Width) + x) * 4))
                {
                    continue;
                }

                differing[cell]++;
                total++;
                int top = FindTop(elements, x, y);
                if (top >= 0)
                {
                    above[top]++;
                }
            }
        }

        string grid = string.Concat(differing.Select((count, cell) => count == 0 ? '0' : count * 8L < pixels[cell] ? '1' : count * 2L < pixels[cell] ? '2' : '3'));
        string[] named = [.. Enumerable.Range(0, elements.Count)
            .Where(element => above[element] > 0 && above[element] >= total * LeastShare)
            .OrderByDescending(element => above[element])
            .Select(element => elements[element].Ref)
            .Distinct(StringComparer.Ordinal)];
        return new DifferenceSignature(grid, named);
    }

    /// <summary>Tells how much two grids agree: the sum of the smaller digits of all cells over the sum of the larger ones, 1 for equal grids.</summary>
    /// <param name="other">The other signature.</param>
    /// <returns>A number from 0 to 1; 0 when both grids are empty, because pages without a place have none in common.</returns>
    public double SimilarityTo(DifferenceSignature other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (Grid.Length != other.Grid.Length)
        {
            return 0;
        }

        int shared = 0;
        int all = 0;
        for (int i = 0; i < Grid.Length; i++)
        {
            shared += Math.Min(Grid[i], other.Grid[i]) - '0';
            all += Math.Max(Grid[i], other.Grid[i]) - '0';
        }

        return all == 0 ? 0 : (double)shared / all;
    }

    private static bool Differs(byte[] expected, byte[] actual, int pixel)
    {
        for (int channel = pixel; channel < pixel + 4; channel++)
        {
            if (Math.Abs(expected[channel] - actual[channel]) > Tolerance)
            {
                return true;
            }
        }

        return false;
    }

    private static int FindTop(IReadOnlyList<PageElement> elements, int x, int y)
    {
        for (int i = elements.Count - 1; i >= 0; i--)
        {
            PageElement element = elements[i];
            if (x >= element.X && y >= element.Y && x - (long)element.X < element.Width && y - (long)element.Y < element.Height)
            {
                return i;
            }
        }

        return -1;
    }
}
