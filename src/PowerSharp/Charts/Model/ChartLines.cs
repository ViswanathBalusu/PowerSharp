// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>Lines that a chart has or has not: gridlines, drop lines, high-low lines, series lines and leader lines (<c>CT_ChartLines</c>). Lines without a declared format have that of the chart style.</summary>
public sealed class ChartLines : ChartElement
{
    private ChartElementFormat? _format;

    internal ChartLines()
    {
    }

    /// <summary>Gets the format.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartLines();
        copy._format = cloner.Child(copy, _format);
        return copy;
    }
}
