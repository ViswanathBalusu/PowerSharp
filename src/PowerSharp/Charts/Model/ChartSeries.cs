// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>A series of a chart: its name, its data and its formatting (<c>c:ser</c>, spec 16 section 3.5).</summary>
/// <remarks>
/// A member that the kind of the group does not have throws <see cref="InvalidOperationException"/> when it is set, and keeps what a file says. The members that write data (names, values, types and axis groups) come with
/// the data API (S16.17, S16.18).
/// </remarks>
public sealed partial class ChartSeries : ChartElement
{
    private readonly ChartElementList<Trendline> _trendlines;
    private readonly ChartElementList<ErrorBars> _errorBars;
    private int _index;
    private int _order;
    private bool _isFiltered;
    private string? _uniqueId;
    private ChartValues? _bubbleSizes;
    private ChartValues? _sizes;
    private ChartValues? _colorValues;
    private ChartValues? _entityIds;
    private ChartElementFormat? _format;
    private Marker? _marker;
    private bool _smooth;
    private bool _invertIfNegative;
    private ColorSpec? _invertedFillColor;
    private int _explosion;
    private BarShape? _shape;
    private bool _bubble3D;
    private PictureOptions? _pictureOptions;
    private DataLabelSettings? _dataLabels;
    private ImmutableSortedSet<int> _subtotals = [];

    /// <summary>Initializes a detached series.</summary>
    /// <param name="index">The index (<c>c:idx</c>).</param>
    /// <param name="order">The place in the plot order (<c>c:order</c>).</param>
    /// <param name="hasXyValues">Whether the two dimensions are X and Y values, as in scatter and bubble groups.</param>
    internal ChartSeries(int index, int order, bool hasXyValues = false)
        : this(
            index,
            order,
            new ChartText(),
            new ChartValues(hasXyValues ? ChartDimension.XValues : ChartDimension.Categories),
            new ChartValues(hasXyValues ? ChartDimension.YValues : ChartDimension.Values))
    {
    }

    private ChartSeries(int index, int order, ChartText name, ChartValues categories, ChartValues values)
    {
        _index = index;
        _order = order;
        Name = Adopt(name);
        Categories = Adopt(categories);
        Values = Adopt(values);
        PointFormatList = new SparseChartElements<DataPointFormat>(this);
        HierarchyFormats = new SparseChartElements<HierarchyLevelFormat>(this);
        _trendlines = new ChartElementList<Trendline>(this);
        _errorBars = new ChartElementList<ErrorBars>(this);
        RepeatedErrorBarList = new ChartElementList<ErrorBars>(this);
    }

    /// <summary>Gets the group that draws the series.</summary>
    /// <exception cref="InvalidOperationException">The series was removed from its group.</exception>
    public ChartGroup Group => GroupOrNull ?? throw new InvalidOperationException("The series is not part of a chart group.");

    /// <summary>Gets the index, which is unique in the chart, stays when series move, and chooses the automatic color.</summary>
    public int Index => _index;

    /// <summary>Gets or sets the place in the plot order. Series with the same place follow the order of the file.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int Order
    {
        get => _order;
        set => SetInRange(ref _order, value, 0, int.MaxValue);
    }

    /// <summary>Gets the type (spec 16 section 6.4), or <see cref="ChartType.Unknown"/>.</summary>
    public ChartType Type => ChartTypeDeriver.GetType(this);

    /// <summary>Gets the name; see <see cref="GetEffectiveName"/> for the text that shows.</summary>
    public ChartText Name { get; }

    /// <summary>Gets the categories, or the X values of a scatter or bubble series.</summary>
    public ChartValues Categories { get; }

    /// <summary>Gets the values, or the Y values of a scatter or bubble series.</summary>
    public ChartValues Values { get; }

    /// <summary>Gets <see cref="Categories"/>.</summary>
    public ChartValues XValues => Categories;

    /// <summary>Gets <see cref="Values"/>.</summary>
    public ChartValues YValues => Values;

    /// <summary>Gets the sizes of a bubble series, or <see langword="null"/>.</summary>
    public ChartValues? BubbleSizes => _bubbleSizes;

    /// <summary>Gets the sizes of a treemap or sunburst, or <see langword="null"/>.</summary>
    public ChartValues? Sizes => _sizes;

    /// <summary>Gets the colors of a region map, or <see langword="null"/>.</summary>
    public ChartValues? ColorValues => _colorValues;

    /// <summary>Gets the entities of a region map, or <see langword="null"/>.</summary>
    public ChartValues? EntityIds => _entityIds;

    /// <summary>Gets the number of points: the largest one of the dimensions.</summary>
    public int PointCount
    {
        get
        {
            int count = Math.Max(Categories.PointCount, Values.PointCount);
            count = Math.Max(count, _bubbleSizes?.PointCount ?? 0);
            count = Math.Max(count, _sizes?.PointCount ?? 0);
            return Math.Max(count, _colorValues?.PointCount ?? 0);
        }
    }

    /// <summary>Gets the format.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the marker of a line, radar, scatter or stock series, or <see langword="null"/> when the series declares none.</summary>
    public Marker? Marker => _marker;

    /// <summary>Gets or sets a value indicating whether the line is smooth. For line, stock and scatter series.</summary>
    public bool Smooth
    {
        get => _smooth;
        set
        {
            Require(ChartSeriesFeatures.Smooth, nameof(Smooth));
            _ = ModelProperty.Set(this, ref _smooth, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether negative points have the inverted fill. For bar and bubble series.</summary>
    public bool InvertIfNegative
    {
        get => _invertIfNegative;
        set
        {
            Require(ChartSeriesFeatures.InvertIfNegative, nameof(InvertIfNegative));
            _ = ModelProperty.Set(this, ref _invertIfNegative, value);
        }
    }

    /// <summary>Gets or sets the fill color of negative points (<c>c14:invertSolidFillFmt</c>), or <see langword="null"/>. For bar and bubble series.</summary>
    public ColorSpec? InvertedFillColor
    {
        get => _invertedFillColor;
        set
        {
            Require(ChartSeriesFeatures.InvertIfNegative, nameof(InvertedFillColor));
            _ = ModelProperty.Set(this, ref _invertedFillColor, value);
        }
    }

    /// <summary>Gets or sets how far the slices are from the center in percent of the radius. For the pie family.</summary>
    public int Explosion
    {
        get => _explosion;
        set
        {
            Require(ChartSeriesFeatures.Explosion, nameof(Explosion));
            SetInRange(ref _explosion, value, 0, int.MaxValue);
        }
    }

    /// <summary>Gets or sets the shape of the bars, or <see langword="null"/> for that of the group. For 3D bar series.</summary>
    public BarShape? Shape
    {
        get => _shape;
        set
        {
            Require(ChartSeriesFeatures.Shape, nameof(Shape));
            SetEnum(ref _shape, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the bubbles are drawn as spheres. For bubble series.</summary>
    public bool Bubble3D
    {
        get => _bubble3D;
        set
        {
            Require(ChartSeriesFeatures.Bubble3D, nameof(Bubble3D));
            _ = ModelProperty.Set(this, ref _bubble3D, value);
        }
    }

    /// <summary>Gets or sets how a picture fills the shapes, or <see langword="null"/>. For bar, area and bubble series.</summary>
    public PictureOptions? PictureOptions
    {
        get => _pictureOptions;
        set
        {
            Require(ChartSeriesFeatures.PictureOptions, nameof(PictureOptions));
            _ = ModelProperty.Set(this, ref _pictureOptions, value);
        }
    }

    /// <summary>Gets a view of each point. The views are made on demand and hold nothing.</summary>
    public IReadOnlyList<ChartDataPoint> Points => new PointList(this);

    /// <summary>Gets the points that declare formatting of their own, in ascending order.</summary>
    public IReadOnlyList<DataPointFormat> PointFormats => PointFormatList.ToList();

    /// <summary>Gets the data labels, or <see langword="null"/> when the series declares none and those of the group apply.</summary>
    public DataLabelSettings? DataLabels => _dataLabels;

    /// <summary>Gets the trendlines.</summary>
    public IReadOnlyList<Trendline> Trendlines => _trendlines;

    /// <summary>Gets the error bars, at most one for each direction.</summary>
    public IReadOnlyList<ErrorBars> ErrorBars => _errorBars;

    /// <summary>Gets the ID that the file gives the series (<c>c16:uniqueId</c>), or <see langword="null"/>.</summary>
    public string? UniqueId => _uniqueId;

    /// <summary>Gets a value indicating whether a chart filter hides the series. It is kept and not plotted.</summary>
    public bool IsFiltered => _isFiltered;

    internal ChartGroup? GroupOrNull => Parent as ChartGroup;

    internal SparseChartElements<DataPointFormat> PointFormatList { get; }

    internal SparseChartElements<HierarchyLevelFormat> HierarchyFormats { get; }

    internal ChartElementList<Trendline> TrendlineList => _trendlines;

    internal ChartElementList<ErrorBars> ErrorBarList => _errorBars;

    /// <summary>Gets the error bars of the file in a direction that has some already. Nothing uses them, but a save writes them (SR-CHM-056).</summary>
    internal ChartElementList<ErrorBars> RepeatedErrorBarList { get; }

    /// <summary>Gets or sets the subtotals of a waterfall (<c>cx:subtotals</c>).</summary>
    internal ImmutableSortedSet<int> Subtotals
    {
        get => _subtotals;
        set
        {
            ModelProperty.WillSet(this, ref _subtotals);
            _subtotals = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Takes the formatting of another series of the same group, as copies: format, marker, data labels and what only some kinds have. Data, names, points and trendlines stay.</summary>
    /// <param name="source">The series.</param>
    internal void CopyLookFrom(ChartSeries source)
    {
        MarkChanged();
        var cloner = new ChartCloner();
        SetPart(ref _format, source._format is { } format ? cloner.Clone(format) : null);
        SetPart(ref _marker, source._marker is { } marker ? cloner.Clone(marker) : null);
        SetPart(ref _dataLabels, source._dataLabels is { } labels ? cloner.Clone(labels) : null);
        _ = ModelProperty.Set(this, ref _smooth, source._smooth);
        _ = ModelProperty.Set(this, ref _invertIfNegative, source._invertIfNegative);
        _ = ModelProperty.Set(this, ref _invertedFillColor, source._invertedFillColor);
        _ = ModelProperty.Set(this, ref _explosion, source._explosion);
        _ = ModelProperty.Set(this, ref _shape, source._shape);
        _ = ModelProperty.Set(this, ref _bubble3D, source._bubble3D);
        _ = ModelProperty.Set(this, ref _pictureOptions, source._pictureOptions);
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "Series " + _index.ToString(CultureInfo.InvariantCulture);

    /// <summary>Gets the name that shows: that of the series, or "SeriesN" with N = <see cref="Index"/> + 1 (FR-CHM-043).</summary>
    /// <returns>The name.</returns>
    public string GetEffectiveName()
    {
        return Name.Kind == ChartTextKind.None || (Name.Kind == ChartTextKind.Reference && !Name.HasCache)
            ? "Series" + (_index + 1L).ToString(CultureInfo.InvariantCulture)
            : Name.PlainText;
    }

    /// <summary>Gets the marker, adding one when the series declares none.</summary>
    /// <returns>The marker.</returns>
    /// <exception cref="InvalidOperationException">The kind of the group has no markers.</exception>
    public Marker GetOrCreateMarker()
    {
        if (_marker is null)
        {
            Require(ChartSeriesFeatures.Marker, "markers");
            SetPart(ref _marker, new Marker());
        }

        return _marker!;
    }

    /// <summary>Gets the format of a point, adding one when it has none.</summary>
    /// <param name="pointIndex">The index of the point.</param>
    /// <returns>The format. It is written only while it declares something.</returns>
    public DataPointFormat GetOrCreatePointFormat(int pointIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pointIndex);
        return PointFormatList.GetOrAdd(pointIndex, () => new DataPointFormat(pointIndex));
    }

    /// <summary>Removes the format of a point, which then looks like the series.</summary>
    /// <param name="pointIndex">The index of the point.</param>
    public void ClearPointFormat(int pointIndex)
    {
        PointFormatList.Remove(pointIndex);
    }

    /// <summary>Gets the data labels of the series, adding them when it declares none.</summary>
    /// <returns>The data labels.</returns>
    public DataLabelSettings GetOrCreateDataLabels()
    {
        if (_dataLabels is null)
        {
            SetPart(ref _dataLabels, new DataLabelSettings());
        }

        return _dataLabels!;
    }

    /// <summary>Removes the data labels that the series declares, those of its points included. The ones of the group apply then.</summary>
    public void RemoveDataLabels()
    {
        SetPart(ref _dataLabels, null);
    }

    /// <summary>Adds a trendline. A series can have several.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The trendline.</returns>
    /// <exception cref="InvalidOperationException">The kind of the group has no trendlines.</exception>
    public Trendline AddTrendline(TrendlineType type)
    {
        ModelProperty.ThrowIfUndefined(type, nameof(type));
        Require(ChartSeriesFeatures.Trendlines, "trendlines");
        var trendline = new Trendline(type);
        _trendlines.AttachLast(trendline);
        return trendline;
    }

    /// <summary>Removes a trendline.</summary>
    /// <param name="trendline">The trendline.</param>
    /// <exception cref="ArgumentException">It is not one of this series.</exception>
    public void RemoveTrendline(Trendline trendline)
    {
        ArgumentNullException.ThrowIfNull(trendline);
        if (!_trendlines.DetachItem(trendline))
        {
            throw new ArgumentException("The trendline does not belong to this series.", nameof(trendline));
        }
    }

    /// <summary>Gives the series error bars of a direction, or changes the ones that it has.</summary>
    /// <param name="direction">The direction. Only scatter and bubble series have <see cref="ErrorBarDirection.X"/>; for the other kinds <see cref="ErrorBarDirection.Y"/> is the direction of the values.</param>
    /// <param name="valueType">How the amount is computed.</param>
    /// <param name="value">The amount. It is ignored for <see cref="ErrorBarValueType.Custom"/>, whose amounts <see cref="Charts.ErrorBars.SetCustomValues"/> sets.</param>
    /// <returns>The error bars.</returns>
    /// <exception cref="InvalidOperationException">The kind of the group has no error bars in the direction.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative or not finite.</exception>
    public ErrorBars SetErrorBars(ErrorBarDirection direction, ErrorBarValueType valueType, double value)
    {
        ModelProperty.ThrowIfUndefined(direction, nameof(direction));
        ModelProperty.ThrowIfUndefined(valueType, nameof(valueType));
        Charts.ErrorBars.ThrowIfInvalid(value);
        bool isX = direction == ErrorBarDirection.X;
        Require(isX ? ChartSeriesFeatures.ErrorBarsX : ChartSeriesFeatures.ErrorBarsY, isX ? "error bars in the X direction" : "error bars");
        using var batch = ChangeBatch.Begin(this);
        ErrorBars? bars = FindErrorBars(direction);
        if (bars is null)
        {
            bars = new ErrorBars(direction);
            _errorBars.AttachLast(bars);
        }

        bars.ValueType = valueType;
        if (valueType != ErrorBarValueType.Custom)
        {
            bars.Value = value;
        }

        return bars;
    }

    /// <summary>Removes the error bars of a direction.</summary>
    /// <param name="direction">The direction.</param>
    public void RemoveErrorBars(ErrorBarDirection direction)
    {
        if (FindErrorBars(direction) is { } bars)
        {
            _ = _errorBars.DetachItem(bars);
        }
    }

    internal ErrorBars? FindErrorBars(ErrorBarDirection direction)
    {
        foreach (ErrorBars bars in _errorBars)
        {
            if (bars.Direction == direction)
            {
                return bars;
            }
        }

        return null;
    }

    internal void SetIndex(int index)
    {
        SetInRange(ref _index, index, 0, int.MaxValue);
    }

    internal void SetIsFiltered(bool isFiltered)
    {
        _ = ModelProperty.Set(this, ref _isFiltered, isFiltered);
    }

    internal void SetUniqueId(string? uniqueId)
    {
        _ = ModelProperty.Set(this, ref _uniqueId, uniqueId);
    }

    internal void LoadMarker(Marker? marker)
    {
        SetPart(ref _marker, marker);
    }

    internal void LoadDataLabels(DataLabelSettings? labels)
    {
        SetPart(ref _dataLabels, labels);
    }

    /// <summary>Takes what the file declares, whatever the kind of the group.</summary>
    internal void LoadProperties(bool smooth, bool invertIfNegative, int explosion, BarShape? shape, bool bubble3D)
    {
        _smooth = smooth;
        _invertIfNegative = invertIfNegative;
        _explosion = explosion;
        _shape = shape;
        _bubble3D = bubble3D;
    }

    /// <summary>Gives one of the dimensions that only some kinds have, adding it when the series has none.</summary>
    /// <param name="dimension">BubbleSizes, Sizes, ColorValues or EntityIds, or one that every series has.</param>
    /// <returns>The dimension.</returns>
    internal ChartValues GetOrCreateDimension(ChartDimension dimension)
    {
        switch (dimension)
        {
            case ChartDimension.Categories or ChartDimension.XValues:
                return Categories;
            case ChartDimension.Values or ChartDimension.YValues:
                return Values;
            case ChartDimension.BubbleSizes:
                return Create(ref _bubbleSizes);
            case ChartDimension.Sizes:
                return Create(ref _sizes);
            case ChartDimension.ColorValues:
                return Create(ref _colorValues);
            case ChartDimension.EntityIds:
                return Create(ref _entityIds);
            default:
                throw new ArgumentOutOfRangeException(nameof(dimension), dimension, "A series does not hold this dimension.");
        }

        ChartValues Create(ref ChartValues? slot)
        {
            if (slot is null)
            {
                SetPart(ref slot, new ChartValues(dimension));
            }

            return slot!;
        }
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartSeries(_index, _order, cloner.Clone(Name), cloner.Clone(Categories), cloner.Clone(Values))
        {
            _isFiltered = _isFiltered,
            _uniqueId = _uniqueId,
            _smooth = _smooth,
            _invertIfNegative = _invertIfNegative,
            _invertedFillColor = _invertedFillColor,
            _explosion = _explosion,
            _shape = _shape,
            _bubble3D = _bubble3D,
            _pictureOptions = _pictureOptions,
            _subtotals = _subtotals,
        };
        copy._bubbleSizes = cloner.Child(copy, _bubbleSizes);
        copy._sizes = cloner.Child(copy, _sizes);
        copy._colorValues = cloner.Child(copy, _colorValues);
        copy._entityIds = cloner.Child(copy, _entityIds);
        copy._format = cloner.Child(copy, _format);
        copy._marker = cloner.Child(copy, _marker);
        copy._dataLabels = cloner.Child(copy, _dataLabels);
        PointFormatList.CopyTo(copy.PointFormatList, cloner);
        HierarchyFormats.CopyTo(copy.HierarchyFormats, cloner);
        cloner.Copy(_trendlines, copy._trendlines);
        cloner.Copy(_errorBars, copy._errorBars);
        cloner.Copy(RepeatedErrorBarList, copy.RepeatedErrorBarList);
        CopyExtended(copy, cloner);
        return copy;
    }

    private void Require(ChartSeriesFeatures feature, string member)
    {
        ChartKindCapabilities.Require(GroupOrNull, feature, member);
    }

    private sealed class PointList(ChartSeries series) : IReadOnlyList<ChartDataPoint>
    {
        public int Count => series.PointCount;

        public ChartDataPoint this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                return new ChartDataPoint(series, index);
            }
        }

        public IEnumerator<ChartDataPoint> GetEnumerator()
        {
            int count = Count;
            for (int index = 0; index < count; index++)
            {
                yield return new ChartDataPoint(series, index);
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
