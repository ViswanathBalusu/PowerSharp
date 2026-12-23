// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>How the quartiles of a box are computed (<c>cx:statistics@quartileMethod</c>).</summary>
public enum QuartileMethod
{
    /// <summary>The median is left out of both halves.</summary>
    Exclusive = 0,

    /// <summary>The median is part of both halves.</summary>
    Inclusive = 1,
}

/// <summary>The settings of a box-and-whisker series.</summary>
public sealed class BoxWhiskerSettings : ExtendedSeriesSettings
{
    private QuartileMethod _quartileMethod;
    private bool _showMeanLine;
    private bool _showMeanMarkers = true;
    private bool _showInnerPoints;
    private bool _showOutliers = true;

    internal BoxWhiskerSettings()
    {
    }

    /// <inheritdoc/>
    public override ExtendedSeriesLayout Layout => ExtendedSeriesLayout.BoxWhisker;

    /// <summary>Gets or sets how the quartiles are computed.</summary>
    /// <exception cref="System.ArgumentOutOfRangeException">The value is not a member of <see cref="Charts.QuartileMethod"/>.</exception>
    public QuartileMethod QuartileMethod
    {
        get => _quartileMethod;
        set => SetEnum(ref _quartileMethod, value);
    }

    /// <summary>Gets or sets a value indicating whether a line connects the means of the boxes.</summary>
    public bool ShowMeanLine
    {
        get => _showMeanLine;
        set => ModelProperty.Set(this, ref _showMeanLine, value);
    }

    /// <summary>Gets or sets a value indicating whether each box has a marker at its mean.</summary>
    public bool ShowMeanMarkers
    {
        get => _showMeanMarkers;
        set => ModelProperty.Set(this, ref _showMeanMarkers, value);
    }

    /// <summary>Gets or sets a value indicating whether the points between the whiskers are drawn.</summary>
    public bool ShowInnerPoints
    {
        get => _showInnerPoints;
        set => ModelProperty.Set(this, ref _showInnerPoints, value);
    }

    /// <summary>Gets or sets a value indicating whether the points beyond the whiskers are drawn.</summary>
    public bool ShowOutliers
    {
        get => _showOutliers;
        set => ModelProperty.Set(this, ref _showOutliers, value);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new BoxWhiskerSettings
        {
            _quartileMethod = _quartileMethod,
            _showMeanLine = _showMeanLine,
            _showMeanMarkers = _showMeanMarkers,
            _showInnerPoints = _showInnerPoints,
            _showOutliers = _showOutliers,
        };
    }
}
