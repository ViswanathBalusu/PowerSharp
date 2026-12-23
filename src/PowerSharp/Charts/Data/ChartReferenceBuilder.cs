// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Charts;

/// <summary>The cells of one series.</summary>
/// <param name="Name">The name, or <see langword="null"/>.</param>
/// <param name="Categories">The categories or X values, or <see langword="null"/>.</param>
/// <param name="Main">The values; the sizes of a hierarchy and the color values of a map.</param>
/// <param name="Sizes">The sizes of bubbles, or <see langword="null"/>.</param>
internal readonly record struct ChartSeriesReferences(DataBlock? Name, DataBlock? Categories, DataBlock Main, DataBlock? Sizes);

/// <summary>Divides a data range among the series by the layouts of spec 16 section 6.8.</summary>
internal static class ChartReferenceBuilder
{
    /// <summary>Gives the cells of each series.</summary>
    /// <param name="range">The range.</param>
    /// <param name="shape">The shape of the data.</param>
    /// <param name="series">The series in the order of their lines.</param>
    /// <returns><see langword="false"/> when the range has no room for a series, or half a bubble series.</returns>
    public static bool TryBuild(ChartDataRectangle range, ChartLayoutShape shape, [NotNullWhen(true)] out IReadOnlyList<ChartSeriesReferences>? series)
    {
        series = null;
        (DataBlock block, PlotBy by, int headers, int levels) = range;
        int width = shape == ChartLayoutShape.Bubble ? 2 : 1;
        int first = block.First(by) + headers;
        int firstLine = block.FirstLine(by) + levels;
        int count = (block.LastLine(by) - firstLine + 1) / width;
        if (first > block.Last(by) || count < 1 || firstLine + (count * width) != block.LastLine(by) + 1 || (shape == ChartLayoutShape.ValuesOnly && levels > 0))
        {
            return false;
        }

        DataBlock? categories = levels == 0 ? null : DataBlock.Of(block.Sheet, by, block.FirstLine(by), firstLine - 1, first, block.Last(by));
        var result = new List<ChartSeriesReferences>(count);
        for (int index = 0; index < count; index++)
        {
            int line = firstLine + (index * width);
            result.Add(new ChartSeriesReferences(
                headers == 0 ? null : DataBlock.Of(block.Sheet, by, line, line, block.First(by), first - 1),
                categories,
                DataBlock.Of(block.Sheet, by, line, line, first, block.Last(by)),
                width == 1 ? null : DataBlock.Of(block.Sheet, by, line + 1, line + 1, first, block.Last(by))));
        }

        series = result;
        return true;
    }
}
