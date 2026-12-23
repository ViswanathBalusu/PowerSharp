// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>Where a treemap shows the labels of the branches (<c>cx:parentLabelLayout</c>).</summary>
public enum ParentLabelLayout
{
    /// <summary>Nowhere.</summary>
    None = 0,

    /// <summary>In a banner above the leaves.</summary>
    Banner = 1,

    /// <summary>Over the leaves.</summary>
    Overlapping = 2,
}

/// <summary>The settings of a treemap series.</summary>
public sealed class TreemapSettings : ExtendedSeriesSettings
{
    private ParentLabelLayout _parentLabelLayout = ParentLabelLayout.Overlapping;

    internal TreemapSettings()
    {
    }

    /// <inheritdoc/>
    public override ExtendedSeriesLayout Layout => ExtendedSeriesLayout.Treemap;

    /// <summary>Gets or sets where the labels of the branches are.</summary>
    /// <exception cref="System.ArgumentOutOfRangeException">The value is not a member of <see cref="Charts.ParentLabelLayout"/>.</exception>
    public ParentLabelLayout ParentLabelLayout
    {
        get => _parentLabelLayout;
        set => SetEnum(ref _parentLabelLayout, value);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new TreemapSettings { _parentLabelLayout = _parentLabelLayout };
    }
}

/// <summary>The settings of a sunburst series, which has none of its own.</summary>
public sealed class SunburstSettings : ExtendedSeriesSettings
{
    internal SunburstSettings()
    {
    }

    /// <inheritdoc/>
    public override ExtendedSeriesLayout Layout => ExtendedSeriesLayout.Sunburst;

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new SunburstSettings();
    }
}
