// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>The bars between the first and the last series of a line or stock group (<c>c:upDownBars</c>).</summary>
public sealed class UpDownBars : ChartElement
{
    private int _gapWidth = 150;
    private ChartElementFormat? _upBars;
    private ChartElementFormat? _downBars;

    internal UpDownBars()
    {
    }

    /// <summary>Gets or sets the gap between the bars in percent of their width, from 0 to 500.</summary>
    public int GapWidth
    {
        get => _gapWidth;
        set => SetInRange(ref _gapWidth, value, 0, 500);
    }

    /// <summary>Gets the format of the bars whose last value is higher than the first.</summary>
    public ChartElementFormat UpBars => Part(ref _upBars, static () => new ChartElementFormat());

    /// <summary>Gets the format of the bars whose last value is lower than the first.</summary>
    public ChartElementFormat DownBars => Part(ref _downBars, static () => new ChartElementFormat());

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new UpDownBars { _gapWidth = _gapWidth };
        copy._upBars = cloner.Child(copy, _upBars);
        copy._downBars = cloner.Child(copy, _downBars);
        return copy;
    }
}
