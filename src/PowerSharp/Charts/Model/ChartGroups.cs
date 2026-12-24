// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace PowerSharp.Charts;

/// <summary>Bars or columns (<c>c:barChart</c>, <c>c:bar3DChart</c>).</summary>
public sealed class BarChartGroup : ChartGroup
{
    private BarDirection _direction;
    private BarGrouping _grouping;
    private int _gapWidth = 150;
    private int _overlap;
    private int _gapDepth = 150;
    private BarShape _shape;
    private ChartLines? _seriesLines;

    internal BarChartGroup(bool is3D)
        : base(is3D ? ChartGroupKind.Bar3D : ChartGroupKind.Bar)
    {
    }

    /// <summary>Gets a value indicating whether the group is 3D.</summary>
    public bool Is3D => Kind == ChartGroupKind.Bar3D;

    /// <summary>Gets or sets the direction.</summary>
    public BarDirection Direction
    {
        get => _direction;
        set => SetEnum(ref _direction, value);
    }

    /// <summary>Gets or sets how series share a category.</summary>
    /// <exception cref="InvalidOperationException"><see cref="BarGrouping.Standard"/> for a 2D group.</exception>
    public BarGrouping Grouping
    {
        get => _grouping;
        set
        {
            Require(Is3D || value != BarGrouping.Standard, "the grouping Standard");
            SetEnum(ref _grouping, value);
        }
    }

    /// <summary>Gets or sets the gap between categories in percent of the bar width, from 0 to 500.</summary>
    public int GapWidth
    {
        get => _gapWidth;
        set => SetInRange(ref _gapWidth, value, 0, 500);
    }

    /// <summary>Gets or sets how far the bars of a category overlap in percent of the bar width, from -100 to 100. 2D only.</summary>
    /// <exception cref="InvalidOperationException">The group is 3D.</exception>
    public int Overlap
    {
        get => _overlap;
        set
        {
            Require(!Is3D, nameof(Overlap));
            SetInRange(ref _overlap, value, -100, 100);
        }
    }

    /// <summary>Gets or sets the gap in depth in percent of the bar depth, from 0 to 500. 3D only.</summary>
    /// <exception cref="InvalidOperationException">The group is 2D.</exception>
    public int GapDepth
    {
        get => _gapDepth;
        set
        {
            Require(Is3D, nameof(GapDepth));
            SetInRange(ref _gapDepth, value, 0, 500);
        }
    }

    /// <summary>Gets or sets the shape of the bars. 3D only.</summary>
    /// <exception cref="InvalidOperationException">The group is 2D.</exception>
    public BarShape Shape
    {
        get => _shape;
        set
        {
            Require(Is3D, nameof(Shape));
            SetEnum(ref _shape, value);
        }
    }

    /// <summary>Gets the lines that join the series of stacked bars, or <see langword="null"/>.</summary>
    public ChartLines? SeriesLines => _seriesLines;

    /// <inheritdoc/>
    public override ChartGroupDescriptor Descriptor => new(Kind, _grouping, null, _direction, Is3D ? _shape : null);

    /// <summary>Shows the lines that join the series.</summary>
    /// <returns>The lines.</returns>
    /// <exception cref="InvalidOperationException">The group is 3D or not stacked.</exception>
    public ChartLines ShowSeriesLines()
    {
        Require(!Is3D && _grouping is BarGrouping.Stacked or BarGrouping.PercentStacked, "series lines unless it is 2D and stacked");
        return ShowLines(ref _seriesLines);
    }

    /// <summary>Removes the lines that join the series.</summary>
    public void HideSeriesLines()
    {
        SetPart(ref _seriesLines, null);
    }

    internal void LoadSeriesLines(ChartLines lines)
    {
        SetPart(ref _seriesLines, lines);
    }

    // A 2D group of a file can say standard, which it draws as clustered.
    internal void LoadGrouping(BarGrouping grouping)
    {
        _grouping = grouping;
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        var copy = new BarChartGroup(Is3D) { _direction = _direction, _grouping = _grouping, _gapWidth = _gapWidth, _overlap = _overlap, _gapDepth = _gapDepth, _shape = _shape };
        copy._seriesLines = cloner.Child(copy, _seriesLines);
        return copy;
    }
}

/// <summary>Lines (<c>c:lineChart</c>, <c>c:line3DChart</c>).</summary>
public sealed class LineChartGroup : ChartGroup
{
    private LineGrouping _grouping;
    private bool _showMarkers = true;
    private int _gapDepth = 150;
    private ChartLines? _dropLines;
    private ChartLines? _highLowLines;
    private UpDownBars? _upDownBars;

    internal LineChartGroup(bool is3D)
        : base(is3D ? ChartGroupKind.Line3D : ChartGroupKind.Line)
    {
    }

    /// <summary>Gets a value indicating whether the group is 3D.</summary>
    public bool Is3D => Kind == ChartGroupKind.Line3D;

    /// <summary>Gets or sets how series share a category.</summary>
    public LineGrouping Grouping
    {
        get => _grouping;
        set => SetEnum(ref _grouping, value);
    }

    /// <summary>Gets or sets a value indicating whether a series that declares no marker has one (<c>c:marker</c>). 2D only.</summary>
    /// <exception cref="InvalidOperationException">The group is 3D.</exception>
    public bool ShowMarkers
    {
        get => _showMarkers && !Is3D;
        set
        {
            Require(!Is3D, nameof(ShowMarkers));
            _ = ModelProperty.Set(this, ref _showMarkers, value);
        }
    }

    /// <summary>Gets or sets the gap in depth in percent, from 0 to 500. 3D only.</summary>
    /// <exception cref="InvalidOperationException">The group is 2D.</exception>
    public int GapDepth
    {
        get => _gapDepth;
        set
        {
            Require(Is3D, nameof(GapDepth));
            SetInRange(ref _gapDepth, value, 0, 500);
        }
    }

    /// <summary>Gets the lines from the points to the axis, or <see langword="null"/>.</summary>
    public ChartLines? DropLines => _dropLines;

    /// <summary>Gets the lines from the highest to the lowest point of a category, or <see langword="null"/>. 2D only.</summary>
    public ChartLines? HighLowLines => _highLowLines;

    /// <summary>Gets the bars between the first and the last series, or <see langword="null"/>. 2D only.</summary>
    public UpDownBars? UpDownBars => _upDownBars;

    /// <inheritdoc/>
    public override ChartGroupDescriptor Descriptor => new(Kind, null, _grouping, null, null);

    /// <summary>Shows the drop lines.</summary>
    /// <returns>The lines.</returns>
    public ChartLines ShowDropLines()
    {
        return ShowLines(ref _dropLines);
    }

    /// <summary>Removes the drop lines.</summary>
    public void HideDropLines()
    {
        SetPart(ref _dropLines, null);
    }

    /// <summary>Shows the high-low lines.</summary>
    /// <returns>The lines.</returns>
    /// <exception cref="InvalidOperationException">The group is 3D.</exception>
    public ChartLines ShowHighLowLines()
    {
        Require(!Is3D, "high-low lines");
        return ShowLines(ref _highLowLines);
    }

    /// <summary>Removes the high-low lines.</summary>
    public void HideHighLowLines()
    {
        SetPart(ref _highLowLines, null);
    }

    /// <summary>Shows the up and down bars.</summary>
    /// <returns>The bars.</returns>
    /// <exception cref="InvalidOperationException">The group is 3D.</exception>
    public UpDownBars ShowUpDownBars()
    {
        Require(!Is3D, "up and down bars");
        if (_upDownBars is null)
        {
            SetPart(ref _upDownBars, new UpDownBars());
        }

        return _upDownBars!;
    }

    /// <summary>Removes the up and down bars.</summary>
    public void HideUpDownBars()
    {
        SetPart(ref _upDownBars, null);
    }

    internal void LoadDropLines(ChartLines lines)
    {
        SetPart(ref _dropLines, lines);
    }

    internal void LoadHighLowLines(ChartLines lines)
    {
        SetPart(ref _highLowLines, lines);
    }

    internal void LoadUpDownBars(UpDownBars bars)
    {
        SetPart(ref _upDownBars, bars);
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        var copy = new LineChartGroup(Is3D) { _grouping = _grouping, _showMarkers = _showMarkers, _gapDepth = _gapDepth };
        copy._dropLines = cloner.Child(copy, _dropLines);
        copy._highLowLines = cloner.Child(copy, _highLowLines);
        copy._upDownBars = cloner.Child(copy, _upDownBars);
        return copy;
    }
}

/// <summary>Areas (<c>c:areaChart</c>, <c>c:area3DChart</c>).</summary>
public sealed class AreaChartGroup : ChartGroup
{
    private LineGrouping _grouping;
    private int _gapDepth = 150;
    private ChartLines? _dropLines;

    internal AreaChartGroup(bool is3D)
        : base(is3D ? ChartGroupKind.Area3D : ChartGroupKind.Area)
    {
    }

    /// <summary>Gets a value indicating whether the group is 3D.</summary>
    public bool Is3D => Kind == ChartGroupKind.Area3D;

    /// <summary>Gets or sets how series share a category.</summary>
    public LineGrouping Grouping
    {
        get => _grouping;
        set => SetEnum(ref _grouping, value);
    }

    /// <summary>Gets or sets the gap in depth in percent, from 0 to 500. 3D only.</summary>
    /// <exception cref="InvalidOperationException">The group is 2D.</exception>
    public int GapDepth
    {
        get => _gapDepth;
        set
        {
            Require(Is3D, nameof(GapDepth));
            SetInRange(ref _gapDepth, value, 0, 500);
        }
    }

    /// <summary>Gets the lines from the points to the axis, or <see langword="null"/>.</summary>
    public ChartLines? DropLines => _dropLines;

    /// <inheritdoc/>
    public override ChartGroupDescriptor Descriptor => new(Kind, null, _grouping, null, null);

    /// <summary>Shows the drop lines.</summary>
    /// <returns>The lines.</returns>
    public ChartLines ShowDropLines()
    {
        return ShowLines(ref _dropLines);
    }

    /// <summary>Removes the drop lines.</summary>
    public void HideDropLines()
    {
        SetPart(ref _dropLines, null);
    }

    internal void LoadDropLines(ChartLines lines)
    {
        SetPart(ref _dropLines, lines);
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        var copy = new AreaChartGroup(Is3D) { _grouping = _grouping, _gapDepth = _gapDepth };
        copy._dropLines = cloner.Child(copy, _dropLines);
        return copy;
    }
}

/// <summary>A pie (<c>c:pieChart</c>, <c>c:pie3DChart</c>).</summary>
public sealed class PieChartGroup : ChartGroup
{
    private int _firstSliceAngle;

    internal PieChartGroup(bool is3D)
        : base(is3D ? ChartGroupKind.Pie3D : ChartGroupKind.Pie)
    {
    }

    /// <summary>Gets a value indicating whether the group is 3D. The view of the chart turns a 3D pie.</summary>
    public bool Is3D => Kind == ChartGroupKind.Pie3D;

    /// <summary>Gets or sets where the first slice begins, in degrees clockwise from the top, from 0 to 360. 2D only.</summary>
    /// <exception cref="InvalidOperationException">The group is 3D.</exception>
    public int FirstSliceAngle
    {
        get => _firstSliceAngle;
        set
        {
            Require(!Is3D, nameof(FirstSliceAngle));
            SetInRange(ref _firstSliceAngle, value, 0, 360);
        }
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        return new PieChartGroup(Is3D) { _firstSliceAngle = _firstSliceAngle };
    }
}

/// <summary>A doughnut (<c>c:doughnutChart</c>).</summary>
public sealed class DoughnutChartGroup : ChartGroup
{
    private int _firstSliceAngle;
    private int _holeSize = 10;

    internal DoughnutChartGroup()
        : base(ChartGroupKind.Doughnut)
    {
    }

    /// <summary>Gets or sets where the first slice begins, in degrees clockwise from the top, from 0 to 360.</summary>
    public int FirstSliceAngle
    {
        get => _firstSliceAngle;
        set => SetInRange(ref _firstSliceAngle, value, 0, 360);
    }

    /// <summary>Gets or sets the size of the hole in percent of the diameter, from 1 to 90. It is 0, no hole, when the file has no size.</summary>
    public int HoleSize
    {
        get => _holeSize;
        set => SetInRange(ref _holeSize, value, 1, 90);
    }

    /// <summary>Makes the hole that a file without a size has.</summary>
    internal void LoadWithoutHole()
    {
        _holeSize = 0;
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        return new DoughnutChartGroup { _firstSliceAngle = _firstSliceAngle, _holeSize = _holeSize };
    }
}

/// <summary>A pie whose small slices are in a second plot (<c>c:ofPieChart</c>).</summary>
public sealed class OfPieChartGroup : ChartGroup
{
    private OfPieType _ofPieType;
    private OfPieSplitType _splitType;
    private double? _splitPosition;
    private ImmutableArray<int> _customSplitPoints = [];
    private int _secondPieSize = 75;
    private int _gapWidth = 150;
    private ChartLines? _seriesLines;

    internal OfPieChartGroup()
        : base(ChartGroupKind.OfPie)
    {
    }

    /// <summary>Gets or sets what the second plot is.</summary>
    public OfPieType OfPieType
    {
        get => _ofPieType;
        set => SetEnum(ref _ofPieType, value);
    }

    /// <summary>Gets or sets what decides which points go to the second plot.</summary>
    public OfPieSplitType SplitType
    {
        get => _splitType;
        set => SetEnum(ref _splitType, value);
    }

    /// <summary>Gets or sets the limit for the split types Percent, Position and Value, or <see langword="null"/>.</summary>
    public double? SplitPosition
    {
        get => _splitPosition;
        set
        {
            ThrowIfNotFinite(value);
            _ = ModelProperty.Set(this, ref _splitPosition, value);
        }
    }

    /// <summary>Gets the points of the second plot for the split type Custom, in ascending order.</summary>
    public IReadOnlyList<int> CustomSplitPoints => _customSplitPoints;

    /// <summary>Gets or sets the size of the second plot in percent of the first, from 5 to 200.</summary>
    public int SecondPieSize
    {
        get => _secondPieSize;
        set => SetInRange(ref _secondPieSize, value, 5, 200);
    }

    /// <summary>Gets or sets the gap between the plots in percent, from 0 to 500.</summary>
    public int GapWidth
    {
        get => _gapWidth;
        set => SetInRange(ref _gapWidth, value, 0, 500);
    }

    /// <summary>Gets the lines between the plots, or <see langword="null"/>.</summary>
    public ChartLines? SeriesLines => _seriesLines;

    /// <summary>Puts a point into the second plot.</summary>
    /// <param name="pointIndex">The index of the point.</param>
    public void AddCustomSplitPoint(int pointIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pointIndex);
        int position = _customSplitPoints.BinarySearch(pointIndex);
        if (position < 0)
        {
            SetPoints(_customSplitPoints.Insert(~position, pointIndex));
        }
    }

    /// <summary>Takes a point out of the second plot.</summary>
    /// <param name="pointIndex">The index of the point.</param>
    public void RemoveCustomSplitPoint(int pointIndex)
    {
        int position = _customSplitPoints.BinarySearch(pointIndex);
        if (position >= 0)
        {
            SetPoints(_customSplitPoints.RemoveAt(position));
        }
    }

    /// <summary>Shows the lines between the plots.</summary>
    /// <returns>The lines.</returns>
    public ChartLines ShowSeriesLines()
    {
        return ShowLines(ref _seriesLines);
    }

    /// <summary>Removes the lines between the plots.</summary>
    public void HideSeriesLines()
    {
        SetPart(ref _seriesLines, null);
    }

    internal void LoadSeriesLines(ChartLines lines)
    {
        SetPart(ref _seriesLines, lines);
    }

    internal void LoadCustomSplitPoints(IEnumerable<int> points)
    {
        _customSplitPoints = [.. new SortedSet<int>(points)];
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        var copy = new OfPieChartGroup
        {
            _ofPieType = _ofPieType,
            _splitType = _splitType,
            _splitPosition = _splitPosition,
            _customSplitPoints = _customSplitPoints,
            _secondPieSize = _secondPieSize,
            _gapWidth = _gapWidth,
        };
        copy._seriesLines = cloner.Child(copy, _seriesLines);
        return copy;
    }

    private void SetPoints(ImmutableArray<int> points)
    {
        ModelProperty.WillSet(this, ref _customSplitPoints);
        _customSplitPoints = points;
        OnChanged(ChangeKind.Property);
    }
}

/// <summary>A radar (<c>c:radarChart</c>).</summary>
public sealed class RadarChartGroup : ChartGroup
{
    private RadarStyle _style;

    internal RadarChartGroup()
        : base(ChartGroupKind.Radar)
    {
    }

    /// <summary>Gets or sets the style.</summary>
    public RadarStyle Style
    {
        get => _style;
        set => SetEnum(ref _style, value);
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        return new RadarChartGroup { _style = _style };
    }
}

/// <summary>Points on two value axes (<c>c:scatterChart</c>).</summary>
public sealed class ScatterChartGroup : ChartGroup
{
    private ScatterStyle _style = ScatterStyle.Marker;

    internal ScatterChartGroup()
        : base(ChartGroupKind.Scatter)
    {
    }

    /// <summary>Gets or sets the style.</summary>
    public ScatterStyle Style
    {
        get => _style;
        set => SetEnum(ref _style, value);
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        return new ScatterChartGroup { _style = _style };
    }
}

/// <summary>Stock prices (<c>c:stockChart</c>): high, low and close, or open, high, low and close.</summary>
public sealed class StockChartGroup : ChartGroup
{
    private ChartLines? _dropLines;
    private ChartLines? _highLowLines;
    private UpDownBars? _upDownBars;

    internal StockChartGroup()
        : base(ChartGroupKind.Stock)
    {
    }

    /// <summary>Gets the lines from the points to the axis, or <see langword="null"/>.</summary>
    public ChartLines? DropLines => _dropLines;

    /// <summary>Gets the lines from the high to the low, or <see langword="null"/>.</summary>
    public ChartLines? HighLowLines => _highLowLines;

    /// <summary>Gets the bars from the open to the close, or <see langword="null"/>.</summary>
    public UpDownBars? UpDownBars => _upDownBars;

    /// <summary>Shows the drop lines.</summary>
    /// <returns>The lines.</returns>
    public ChartLines ShowDropLines()
    {
        return ShowLines(ref _dropLines);
    }

    /// <summary>Removes the drop lines.</summary>
    public void HideDropLines()
    {
        SetPart(ref _dropLines, null);
    }

    /// <summary>Shows the high-low lines.</summary>
    /// <returns>The lines.</returns>
    public ChartLines ShowHighLowLines()
    {
        return ShowLines(ref _highLowLines);
    }

    /// <summary>Removes the high-low lines.</summary>
    public void HideHighLowLines()
    {
        SetPart(ref _highLowLines, null);
    }

    /// <summary>Shows the up and down bars.</summary>
    /// <returns>The bars.</returns>
    public UpDownBars ShowUpDownBars()
    {
        if (_upDownBars is null)
        {
            SetPart(ref _upDownBars, new UpDownBars());
        }

        return _upDownBars!;
    }

    /// <summary>Removes the up and down bars.</summary>
    public void HideUpDownBars()
    {
        SetPart(ref _upDownBars, null);
    }

    internal void LoadDropLines(ChartLines lines)
    {
        SetPart(ref _dropLines, lines);
    }

    internal void LoadHighLowLines(ChartLines lines)
    {
        SetPart(ref _highLowLines, lines);
    }

    internal void LoadUpDownBars(UpDownBars bars)
    {
        SetPart(ref _upDownBars, bars);
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        var copy = new StockChartGroup();
        copy._dropLines = cloner.Child(copy, _dropLines);
        copy._highLowLines = cloner.Child(copy, _highLowLines);
        copy._upDownBars = cloner.Child(copy, _upDownBars);
        return copy;
    }
}

/// <summary>A surface (<c>c:surfaceChart</c>, which is a contour seen from above, and <c>c:surface3DChart</c>).</summary>
public sealed class SurfaceChartGroup : ChartGroup
{
    private readonly SparseChartElements<BandFormat> _bands;
    private bool _wireframe;

    internal SurfaceChartGroup(bool is3D)
        : base(is3D ? ChartGroupKind.Surface3D : ChartGroupKind.Surface)
    {
        _bands = new SparseChartElements<BandFormat>(this);
    }

    /// <summary>Gets a value indicating whether the group is <c>c:surface3DChart</c>.</summary>
    public bool Is3D => Kind == ChartGroupKind.Surface3D;

    /// <summary>Gets or sets a value indicating whether only the lines are drawn.</summary>
    public bool Wireframe
    {
        get => _wireframe;
        set => ModelProperty.Set(this, ref _wireframe, value);
    }

    /// <summary>Gets the formats of the value bands that declare one, by band.</summary>
    public IReadOnlyList<BandFormat> BandFormats => _bands.ToList();

    internal SparseChartElements<BandFormat> Bands => _bands;

    /// <summary>Gets the format of a value band, adding one when it has none.</summary>
    /// <param name="bandIndex">The index of the band from the lowest value.</param>
    /// <returns>The format.</returns>
    public BandFormat GetOrCreateBandFormat(int bandIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bandIndex);
        return _bands.GetOrAdd(bandIndex, () => new BandFormat(bandIndex));
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        var copy = new SurfaceChartGroup(Is3D) { _wireframe = _wireframe };
        _bands.CopyTo(copy._bands, cloner);
        return copy;
    }
}

/// <summary>Bubbles on two value axes (<c>c:bubbleChart</c>).</summary>
public sealed class BubbleChartGroup : ChartGroup
{
    private bool _bubble3D;
    private int _bubbleScale = 100;
    private bool _showNegativeBubbles;
    private BubbleSizeRepresents _sizeRepresents;

    internal BubbleChartGroup()
        : base(ChartGroupKind.Bubble)
    {
    }

    /// <summary>Gets or sets a value indicating whether the bubbles are drawn as spheres.</summary>
    public bool Bubble3D
    {
        get => _bubble3D;
        set => ModelProperty.Set(this, ref _bubble3D, value);
    }

    /// <summary>Gets or sets the scale of the bubbles in percent, from 0 to 300.</summary>
    public int BubbleScale
    {
        get => _bubbleScale;
        set => SetInRange(ref _bubbleScale, value, 0, 300);
    }

    /// <summary>Gets or sets a value indicating whether bubbles with a negative size are drawn.</summary>
    public bool ShowNegativeBubbles
    {
        get => _showNegativeBubbles;
        set => ModelProperty.Set(this, ref _showNegativeBubbles, value);
    }

    /// <summary>Gets or sets what the size stands for.</summary>
    public BubbleSizeRepresents SizeRepresents
    {
        get => _sizeRepresents;
        set => SetEnum(ref _sizeRepresents, value);
    }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        return new BubbleChartGroup { _bubble3D = _bubble3D, _bubbleScale = _bubbleScale, _showNegativeBubbles = _showNegativeBubbles, _sizeRepresents = _sizeRepresents };
    }
}

/// <summary>The series of an extended chart (<c>cx:plotAreaRegion</c>).</summary>
public sealed class ExtendedChartGroup : ChartGroup
{
    internal ExtendedChartGroup(ExtendedChartLayout layout)
        : base(ChartGroupKind.Extended)
    {
        Layout = layout;
        OtherLines = new ChartElementList<ParetoLine>(this);
    }

    /// <summary>Gets the layout.</summary>
    public ExtendedChartLayout Layout { get; }

    /// <summary>Gets or sets the positions, among all series of the file, of those that are kept as they are.</summary>
    internal ImmutableArray<int> OtherSeries { get; set; } = [];

    /// <summary>Gets the Pareto lines of the file that name no column series of the model.</summary>
    internal ChartElementList<ParetoLine> OtherLines { get; }

    private protected override ChartGroup CopyGroup(ChartCloner cloner)
    {
        var copy = new ExtendedChartGroup(Layout) { OtherSeries = OtherSeries };
        cloner.Copy(OtherLines, copy.OtherLines);
        return copy;
    }
}

/// <summary>The format of a value band of a surface (<c>c:bandFmt</c>).</summary>
public sealed class BandFormat : ChartElement, ISparseChartElement
{
    private ChartElementFormat? _format;

    internal BandFormat(int index)
    {
        Index = index;
    }

    /// <summary>Gets the index of the band from the lowest value.</summary>
    public int Index { get; private set; }

    /// <summary>Gets the format.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    long ISparseChartElement.Key => Index;

    /// <summary>Sets the index while the band is read, before it is in its group.</summary>
    /// <param name="index">The index.</param>
    internal void LoadIndex(int index)
    {
        Index = index;
    }

    bool ISparseChartElement.IsDeclared => HasPreserved || _format is { IsDeclared: true };

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new BandFormat(Index);
        copy._format = cloner.Child(copy, _format);
        return copy;
    }
}
