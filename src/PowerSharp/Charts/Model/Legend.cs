// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>Where the legend is (<c>c:legendPos</c>).</summary>
public enum LegendPosition
{
    /// <summary>The bottom.</summary>
    Bottom = 0,

    /// <summary>The top right corner.</summary>
    TopRight = 1,

    /// <summary>The left.</summary>
    Left = 2,

    /// <summary>The right.</summary>
    Right = 3,

    /// <summary>The top.</summary>
    Top = 4,
}

/// <summary>What an entry of a legend stands for (spec 16 section 6.6).</summary>
public enum LegendItemSource
{
    /// <summary>A series.</summary>
    Series = 0,

    /// <summary>A point.</summary>
    Point = 1,

    /// <summary>A trendline.</summary>
    Trendline = 2,

    /// <summary>A value band of a surface.</summary>
    SurfaceBand = 3,

    /// <summary>The increases of a waterfall.</summary>
    WaterfallIncrease = 4,

    /// <summary>The decreases of a waterfall.</summary>
    WaterfallDecrease = 5,

    /// <summary>The totals of a waterfall.</summary>
    WaterfallTotal = 6,

    /// <summary>A top-level branch of a treemap or sunburst.</summary>
    Branch = 7,

    /// <summary>The color scale of a region map.</summary>
    ColorScale = 8,
}

/// <summary>An entry of a legend.</summary>
/// <param name="EntryIndex">The position among all entries, the deleted ones included.</param>
/// <param name="Source">What the entry stands for.</param>
/// <param name="SeriesIndex">The <see cref="ChartSeries.Index"/> of the series, or <see langword="null"/>.</param>
/// <param name="PointIndex">The index of the point, or of the first point of the branch, or <see langword="null"/>.</param>
/// <param name="TrendlineIndex">The position of the trendline in its series, or <see langword="null"/>.</param>
/// <param name="Text">The text.</param>
/// <param name="IsDeleted">Whether the entry is not drawn.</param>
public readonly record struct LegendItem(int EntryIndex, LegendItemSource Source, int? SeriesIndex, int? PointIndex, int? TrendlineIndex, string Text, bool IsDeleted);

/// <summary>The legend (<c>c:legend</c>, spec 16 section 3.9).</summary>
public sealed class Legend : ChartElement
{
    private readonly SparseChartElements<LegendEntry> _overrides;
    private LegendPosition _position;
    private bool _overlay;
    private ManualLayout? _layout;
    private ChartElementFormat? _format;
    private ChartTextFormat? _textFormat;
    private ChartSideAlignment? _sideAlignment;

    internal Legend(LegendPosition position = LegendPosition.Right)
    {
        _position = position;
        _overrides = new SparseChartElements<LegendEntry>(this);
    }

    /// <summary>Gets or sets where the legend is.</summary>
    public LegendPosition Position
    {
        get => _position;
        set => SetEnum(ref _position, value);
    }

    /// <summary>Gets or sets a value indicating whether the legend lies over the plot area, which then does not make room for it.</summary>
    public bool Overlay
    {
        get => _overlay;
        set => ModelProperty.Set(this, ref _overlay, value);
    }

    /// <summary>Gets or sets the position and size, or <see langword="null"/> for an automatic layout.</summary>
    /// <exception cref="ArgumentException">The layout has the target <see cref="LayoutTarget.Inner"/>, or is not valid.</exception>
    public ManualLayout? Layout
    {
        get => _layout;
        set
        {
            ManualLayout.Validate(value);
            _ = ModelProperty.Set(this, ref _layout, value);
        }
    }

    /// <summary>Gets the format of the box.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the text format of the entries.</summary>
    public ChartTextFormat TextFormat => Part(ref _textFormat, static () => new ChartTextFormat());

    /// <summary>Gets the entries that are deleted or have a text format of their own (<c>c:legendEntry</c>), in ascending order.</summary>
    public IReadOnlyList<LegendEntry> Overrides => _overrides.ToList();

    /// <summary>Gets or sets the place along the side of an extended chart, or <see langword="null"/>.</summary>
    public ChartSideAlignment? SideAlignment
    {
        get => _sideAlignment;
        set => SetEnum(ref _sideAlignment, value);
    }

    internal SparseChartElements<LegendEntry> OverrideList => _overrides;

    /// <summary>Gets the entries in the order of the legend, the deleted ones included (spec 16 section 6.6).</summary>
    /// <returns>The entries. Those of the bands of a surface are there only when the value axis declares its bounds and its major unit: an automatic scale depends on the size of the chart, so the rendering computes it.</returns>
    public IReadOnlyList<LegendItem> GetEntries()
    {
        return ChartOrNull is { } chart ? LegendEntryEnumerator.GetEntries(chart, this) : [];
    }

    /// <summary>Gets the override of an entry, adding one when it has none.</summary>
    /// <param name="entryIndex">The position of the entry in <see cref="GetEntries"/>.</param>
    /// <returns>The override. It is written only while it declares something.</returns>
    public LegendEntry GetOrCreateEntry(int entryIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entryIndex);
        return _overrides.GetOrAdd(entryIndex, () => new LegendEntry(entryIndex));
    }

    /// <summary>Removes an entry from the legend.</summary>
    /// <param name="entryIndex">The position of the entry in <see cref="GetEntries"/>.</param>
    public void HideEntry(int entryIndex)
    {
        using var batch = ChangeBatch.Begin(this);
        GetOrCreateEntry(entryIndex).IsDeleted = true;
    }

    /// <summary>Puts an entry back into the legend.</summary>
    /// <param name="entryIndex">The position of the entry in <see cref="GetEntries"/>.</param>
    public void ShowEntry(int entryIndex)
    {
        if (_overrides.Find(entryIndex) is { } entry)
        {
            entry.IsDeleted = false;
        }
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new Legend(_position) { _overlay = _overlay, _layout = _layout, _sideAlignment = _sideAlignment };
        copy._format = cloner.Child(copy, _format);
        copy._textFormat = cloner.Child(copy, _textFormat);
        _overrides.CopyTo(copy._overrides, cloner);
        return copy;
    }
}

/// <summary>What one entry of a legend declares (<c>c:legendEntry</c>).</summary>
public sealed class LegendEntry : ChartElement, ISparseChartElement
{
    private bool _isDeleted;
    private ChartTextFormat? _textFormat;

    internal LegendEntry(int index)
    {
        Index = index;
    }

    /// <summary>Gets the position of the entry in <see cref="Legend.GetEntries"/>.</summary>
    public int Index { get; private set; }

    /// <summary>Gets or sets a value indicating whether the entry is not drawn.</summary>
    public bool IsDeleted
    {
        get => _isDeleted;
        set => ModelProperty.Set(this, ref _isDeleted, value);
    }

    /// <summary>Gets the text format, or <see langword="null"/> when that of the legend applies.</summary>
    public ChartTextFormat? TextFormat => _textFormat;

    /// <summary>Takes the position of the file.</summary>
    /// <param name="index">The position.</param>
    internal void LoadIndex(int index)
    {
        Index = index;
    }

    long ISparseChartElement.Key => Index;

    bool ISparseChartElement.IsDeclared => _isDeleted || HasPreserved || _textFormat is not null;

    /// <summary>Gets the text format, adding one when the entry has none.</summary>
    /// <returns>The text format.</returns>
    public ChartTextFormat GetOrCreateTextFormat()
    {
        if (_textFormat is null)
        {
            SetPart(ref _textFormat, new ChartTextFormat());
        }

        return _textFormat!;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new LegendEntry(Index) { _isDeleted = _isDeleted };
        copy._textFormat = cloner.Child(copy, _textFormat);
        return copy;
    }
}
