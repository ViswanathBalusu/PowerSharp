// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives;

namespace PowerSharp.Charts;

/// <summary>An axis (<c>c:catAx</c>, <c>c:valAx</c>, <c>c:dateAx</c>, <c>c:serAx</c>, <c>cx:axis</c>; spec 16 section 3.8). A member that is <see langword="null"/> is automatic.</summary>
public sealed partial class ChartAxis : ChartElement
{
    private AxisKind _kind;
    private uint? _crossAxisId;
    private AxisPosition _position;
    private bool _isDeleted;
    private AxisScaling _scaling = new();
    private ChartLines? _majorGridlines;
    private ChartLines? _minorGridlines;
    private ChartTitle? _title;
    private AxisNumberFormat? _numberFormat;
    private TickMark _majorTickMark;
    private TickMark _minorTickMark;
    private TickLabelPosition _tickLabelPosition = TickLabelPosition.NextTo;
    private ChartElementFormat? _format;
    private ChartTextFormat? _textFormat;
    private AxisCrosses _crosses;
    private double? _crossesAt;
    private CrossBetween? _crossBetween;
    private double? _majorUnit;
    private double? _minorUnit;
    private DisplayUnits? _displayUnits;
    private bool _autoCategoryKind = true;
    private LabelAlignment _labelAlignment;
    private int _labelOffset = 100;
    private int? _tickLabelSkip;
    private int? _tickMarkSkip;
    private bool _noMultiLevelLabels;
    private TimeUnit? _baseTimeUnit;
    private TimeUnit? _majorTimeUnit;
    private TimeUnit? _minorTimeUnit;
    private bool _isHidden;
    private int? _categoryGapWidth;

    internal ChartAxis(uint id, AxisKind kind)
    {
        Id = id;
        _kind = kind;
    }

    /// <summary>Gets the ID, which is unique in the chart (<c>c:axId</c>).</summary>
    public uint Id { get; private set; }

    /// <summary>Gets the kind; <see cref="SetCategoryKind"/> changes it between categories and dates.</summary>
    public AxisKind Kind => _kind;

    /// <summary>Gets the role in the plot area (spec 16 section 6.5). An axis that no group uses has a primary role by its kind, but that of the line of a Pareto chart is the secondary one of values.</summary>
    public AxisRole Role
    {
        get
        {
            if (_kind == AxisKind.Series)
            {
                return AxisRole.Series;
            }

            ChartGroup? group = FindGroup();
            bool isCategory = _kind != AxisKind.Value || (group is { Kind: ChartGroupKind.Scatter or ChartGroupKind.Bubble } && IsXAxis(group));
            return group is { AxisGroup: AxisGroup.Secondary } || (!isCategory && IsOfParetoLine(group))
                ? isCategory ? AxisRole.SecondaryCategory : AxisRole.SecondaryValue
                : isCategory ? AxisRole.PrimaryCategory : AxisRole.PrimaryValue;
        }
    }

    /// <summary>Gets the axis that this one crosses, or <see langword="null"/> for a chart without it.</summary>
    public ChartAxis? CrossAxis => _crossAxisId is { } id ? (Parent as PlotArea)?.FindAxis(id) : null;

    /// <summary>Gets or sets the side of the plot area.</summary>
    public AxisPosition Position
    {
        get => _position;
        set => SetEnum(ref _position, value);
    }

    /// <summary>Gets or sets a value indicating whether the axis is not drawn. It still scales its series.</summary>
    public bool IsDeleted
    {
        get => _isDeleted;
        set => ModelProperty.Set(this, ref _isDeleted, value);
    }

    /// <summary>Gets or sets the scale.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The base is not from 2 to 1000, or the minimum is not below the maximum.</exception>
    public AxisScaling Scaling
    {
        get => _scaling;
        set
        {
            AxisScaling.Validate(value);
            _ = ModelProperty.Set(this, ref _scaling, value);
        }
    }

    /// <summary>Gets the major gridlines, or <see langword="null"/>.</summary>
    public ChartLines? MajorGridlines => _majorGridlines;

    /// <summary>Gets the minor gridlines, or <see langword="null"/>.</summary>
    public ChartLines? MinorGridlines => _minorGridlines;

    /// <summary>Gets the title, or <see langword="null"/>.</summary>
    public ChartTitle? Title => _title;

    /// <summary>Gets or sets the number format of the labels, or <see langword="null"/>.</summary>
    public AxisNumberFormat? NumberFormat
    {
        get => _numberFormat;
        set
        {
            AxisNumberFormat.Validate(value);
            _ = ModelProperty.Set(this, ref _numberFormat, value);
        }
    }

    /// <summary>Gets or sets how major tick marks are drawn.</summary>
    public TickMark MajorTickMark
    {
        get => _majorTickMark;
        set => SetEnum(ref _majorTickMark, value);
    }

    /// <summary>Gets or sets how minor tick marks are drawn.</summary>
    public TickMark MinorTickMark
    {
        get => _minorTickMark;
        set => SetEnum(ref _minorTickMark, value);
    }

    /// <summary>Gets or sets where the labels are.</summary>
    public TickLabelPosition TickLabelPosition
    {
        get => _tickLabelPosition;
        set => SetEnum(ref _tickLabelPosition, value);
    }

    /// <summary>Gets the format of the line.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the text format of the labels.</summary>
    public ChartTextFormat TextFormat => Part(ref _textFormat, ChartTextFormat.ForAxis);

    /// <summary>Gets or sets the rotation of the labels, from -90 to 90 degrees, or <see langword="null"/> when it is automatic.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The angle is out of range.</exception>
    public Angle? TickLabelRotation
    {
        get => TextFormat.Body.Rotation is { } rotation && rotation != ChartTextFormat.AutomaticRotation ? rotation : null;
        set
        {
            if (value is { } angle && (angle < Angle.FromDegrees(-90) || angle > Angle.FromDegrees(90)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The rotation of tick labels must be from -90 to 90 degrees.");
            }

            // An automatic rotation keeps the form that it has: none, or the value that Office writes for it.
            if (value != TickLabelRotation)
            {
                TextFormat.Body.Rotation = value ?? ChartTextFormat.AutomaticRotation;
            }
        }
    }

    /// <summary>Gets or sets where the axis crosses the other one. Another value than <see cref="AxisCrosses.Value"/> clears <see cref="CrossesAt"/>.</summary>
    public AxisCrosses Crosses
    {
        get => _crosses;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            SetCrossing(value, value == AxisCrosses.Value ? _crossesAt : null);
        }
    }

    /// <summary>Gets or sets the value of the other axis that the axis crosses at. A value sets <see cref="Crosses"/> to <see cref="AxisCrosses.Value"/>, and <see langword="null"/> sets it back to <see cref="AxisCrosses.AutoZero"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
    public double? CrossesAt
    {
        get => _crossesAt;
        set
        {
            ThrowIfNotFinite(value);
            SetCrossing(value is not null ? AxisCrosses.Value : _crosses == AxisCrosses.Value ? AxisCrosses.AutoZero : _crosses, value);
        }
    }

    /// <summary>Gets or sets where a value axis crosses the categories, or <see langword="null"/> when the type of the chart decides.</summary>
    public CrossBetween? CrossBetween
    {
        get => _crossBetween;
        set => SetEnum(ref _crossBetween, value);
    }

    /// <summary>Gets or sets the distance of the major tick marks, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number greater than zero.</exception>
    public double? MajorUnit
    {
        get => _majorUnit;
        set
        {
            ThrowIfNotPositive(value);
            _ = ModelProperty.Set(this, ref _majorUnit, value);
        }
    }

    /// <summary>Gets or sets the distance of the minor tick marks, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number greater than zero.</exception>
    public double? MinorUnit
    {
        get => _minorUnit;
        set
        {
            ThrowIfNotPositive(value);
            _ = ModelProperty.Set(this, ref _minorUnit, value);
        }
    }

    /// <summary>Gets or sets the display unit of a value axis, or <see langword="null"/>.</summary>
    /// <exception cref="InvalidOperationException">The axis has no values, or the unit belongs to another axis.</exception>
    public DisplayUnits? DisplayUnits
    {
        get => _displayUnits;
        set
        {
            if (value is not null && _kind != AxisKind.Value)
            {
                throw new InvalidOperationException("Only a value axis has display units; this is a " + _kind + " axis.");
            }

            SetPart(ref _displayUnits, value);
        }
    }

    /// <summary>Gets or sets a value indicating whether the axis becomes a date axis when its categories are dates (<c>c:auto</c>).</summary>
    public bool AutoCategoryKind
    {
        get => _autoCategoryKind;
        set => ModelProperty.Set(this, ref _autoCategoryKind, value);
    }

    /// <summary>Gets or sets the alignment of the labels of a category axis.</summary>
    public LabelAlignment LabelAlignment
    {
        get => _labelAlignment;
        set => SetEnum(ref _labelAlignment, value);
    }

    /// <summary>Gets or sets the distance of the labels from the axis in percent of the default, from 0 to 1000.</summary>
    public int LabelOffset
    {
        get => _labelOffset;
        set => SetInRange(ref _labelOffset, value, 0, 1000);
    }

    /// <summary>Gets or sets which labels are drawn: every n-th, or <see langword="null"/> when it is automatic.</summary>
    public int? TickLabelSkip
    {
        get => _tickLabelSkip;
        set => SetInRange(ref _tickLabelSkip, value, 1, int.MaxValue);
    }

    /// <summary>Gets or sets which tick marks are drawn: every n-th, or <see langword="null"/> when it is automatic.</summary>
    public int? TickMarkSkip
    {
        get => _tickMarkSkip;
        set => SetInRange(ref _tickMarkSkip, value, 1, int.MaxValue);
    }

    /// <summary>Gets or sets a value indicating whether the levels of the categories are drawn as one label.</summary>
    public bool NoMultiLevelLabels
    {
        get => _noMultiLevelLabels;
        set => ModelProperty.Set(this, ref _noMultiLevelLabels, value);
    }

    /// <summary>Gets or sets the smallest unit of a date axis, or <see langword="null"/>.</summary>
    public TimeUnit? BaseTimeUnit
    {
        get => _baseTimeUnit;
        set => SetEnum(ref _baseTimeUnit, value);
    }

    /// <summary>Gets or sets the unit of <see cref="MajorUnit"/> of a date axis, or <see langword="null"/>.</summary>
    public TimeUnit? MajorTimeUnit
    {
        get => _majorTimeUnit;
        set => SetEnum(ref _majorTimeUnit, value);
    }

    /// <summary>Gets or sets the unit of <see cref="MinorUnit"/> of a date axis, or <see langword="null"/>.</summary>
    public TimeUnit? MinorTimeUnit
    {
        get => _minorTimeUnit;
        set => SetEnum(ref _minorTimeUnit, value);
    }

    /// <summary>Gets or sets a value indicating whether an axis of an extended chart is hidden (<c>cx:axis@hidden</c>).</summary>
    /// <exception cref="InvalidOperationException">The chart is a classic one; use <see cref="IsDeleted"/>.</exception>
    public bool IsHidden
    {
        get => _isHidden;
        set
        {
            RequireExtended(nameof(IsHidden));
            _ = ModelProperty.Set(this, ref _isHidden, value);
        }
    }

    /// <summary>Gets or sets the gap between the categories of an extended chart in percent (<c>cx:catScaling@gapWidth</c>), or <see langword="null"/> when it is automatic.</summary>
    /// <exception cref="InvalidOperationException">The chart is a classic one, whose bar group has the gap.</exception>
    public int? CategoryGapWidth
    {
        get => _categoryGapWidth;
        set
        {
            RequireExtended(nameof(CategoryGapWidth));
            SetInRange(ref _categoryGapWidth, value, 0, int.MaxValue);
        }
    }

    /// <summary>Gets or sets the ID of the axis that this one crosses.</summary>
    internal uint? CrossAxisId
    {
        get => _crossAxisId;
        set => ModelProperty.Set(this, ref _crossAxisId, value);
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => _kind + " axis " + Id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Adds or removes gridlines. New ones have no format, so the chart style formats them; those that stay keep theirs.</summary>
    /// <param name="major">Whether the axis has major gridlines.</param>
    /// <param name="minor">Whether the axis has minor gridlines.</param>
    public void SetGridlines(bool major, bool minor)
    {
        using var batch = ChangeBatch.Begin(this);
        if (major != _majorGridlines is not null)
        {
            SetPart(ref _majorGridlines, major ? new ChartLines() : null);
        }

        if (minor != _minorGridlines is not null)
        {
            SetPart(ref _minorGridlines, minor ? new ChartLines() : null);
        }
    }

    /// <summary>Gives the axis a title.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The title.</returns>
    public ChartTitle SetTitle(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var batch = ChangeBatch.Begin(this);
        if (_title is null)
        {
            SetPart(ref _title, new ChartTitle());
        }

        _title!.SetText(text);
        return _title;
    }

    /// <summary>Removes the title.</summary>
    public void RemoveTitle()
    {
        SetPart(ref _title, null);
    }

    /// <summary>Makes the axis one of categories or of dates (FR-CHM-107). What only one of the kinds uses stays for a later change back.</summary>
    /// <param name="kind"><see cref="AxisKind.Category"/> or <see cref="AxisKind.Date"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is another kind.</exception>
    /// <exception cref="InvalidOperationException">The axis is a value or series axis.</exception>
    public void SetCategoryKind(AxisKind kind)
    {
        if (kind is not (AxisKind.Category or AxisKind.Date))
        {
            throw new ArgumentException("The kind must be Category or Date.", nameof(kind));
        }

        if (_kind is not (AxisKind.Category or AxisKind.Date))
        {
            throw new InvalidOperationException("The kind of a " + _kind + " axis cannot change.");
        }

        _ = ModelProperty.Set(this, ref _kind, kind);
    }

    /// <summary>Sets the kind while the axis is read.</summary>
    /// <param name="kind">The kind.</param>
    internal void LoadKind(AxisKind kind)
    {
        _kind = kind;
    }

    /// <summary>Sets the ID while the axis is read.</summary>
    /// <param name="id">The ID.</param>
    internal void LoadId(uint id)
    {
        Id = id;
    }

    internal void LoadGridlines(ChartLines? major, ChartLines? minor)
    {
        SetPart(ref _majorGridlines, major);
        SetPart(ref _minorGridlines, minor);
    }

    internal void LoadTitle(ChartTitle? title)
    {
        SetPart(ref _title, title);
    }

    /// <summary>Takes the scale of the file. Its invalid values were reported and left out.</summary>
    internal void LoadScaling(AxisScaling scaling)
    {
        _scaling = scaling;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartAxis(Id, _kind)
        {
            _crossAxisId = _crossAxisId,
            _position = _position,
            _isDeleted = _isDeleted,
            _scaling = _scaling,
            _numberFormat = _numberFormat,
            _majorTickMark = _majorTickMark,
            _minorTickMark = _minorTickMark,
            _tickLabelPosition = _tickLabelPosition,
            _crosses = _crosses,
            _crossesAt = _crossesAt,
            _crossBetween = _crossBetween,
            _majorUnit = _majorUnit,
            _minorUnit = _minorUnit,
            _autoCategoryKind = _autoCategoryKind,
            _labelAlignment = _labelAlignment,
            _labelOffset = _labelOffset,
            _tickLabelSkip = _tickLabelSkip,
            _tickMarkSkip = _tickMarkSkip,
            _noMultiLevelLabels = _noMultiLevelLabels,
            _baseTimeUnit = _baseTimeUnit,
            _majorTimeUnit = _majorTimeUnit,
            _minorTimeUnit = _minorTimeUnit,
            _isHidden = _isHidden,
            _categoryGapWidth = _categoryGapWidth,
        };
        copy._majorGridlines = cloner.Child(copy, _majorGridlines);
        copy._minorGridlines = cloner.Child(copy, _minorGridlines);
        copy._title = cloner.Child(copy, _title);
        copy._format = cloner.Child(copy, _format);
        copy._textFormat = cloner.Child(copy, _textFormat);
        copy._displayUnits = cloner.Child(copy, _displayUnits);
        return copy;
    }

    private void SetCrossing(AxisCrosses crosses, double? crossesAt)
    {
        if (crosses == _crosses && Nullable.Equals(crossesAt, _crossesAt))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _crosses);
        _crosses = crosses;
        ModelProperty.WillSet(this, ref _crossesAt);
        _crossesAt = crossesAt;
        OnChanged(ChangeKind.Property);
    }

    // The columns of a Pareto chart have the first value axis that its group names, and the line has the other one.
    private bool IsOfParetoLine(ChartGroup? group)
    {
        if (Parent is not PlotArea plotArea || (group ?? (plotArea.GroupList.Count > 0 ? plotArea.GroupList[0] : null)) is not ExtendedChartGroup { Layout: ExtendedChartLayout.Pareto } pareto)
        {
            return false;
        }

        ChartAxis? columns = pareto.AxisIds.Select(plotArea.FindAxis).Concat(plotArea.AxisList).FirstOrDefault(static axis => axis is { Kind: AxisKind.Value });
        return !ReferenceEquals(columns, this);
    }

    private ChartGroup? FindGroup()
    {
        if (Parent is PlotArea plotArea)
        {
            foreach (ChartGroup group in plotArea.GroupList)
            {
                if (group.AxisIds.Contains(Id))
                {
                    return group;
                }
            }
        }

        return null;
    }

    // The X axis is the one at the bottom or the top; when both or none are, the first one that the group names.
    private bool IsXAxis(ChartGroup group)
    {
        bool isHorizontal = _position is AxisPosition.Bottom or AxisPosition.Top;
        foreach (ChartAxis other in group.Axes)
        {
            if (!ReferenceEquals(other, this) && other.Kind == AxisKind.Value)
            {
                return isHorizontal != other._position is AxisPosition.Bottom or AxisPosition.Top ? isHorizontal : group.AxisIds[0] == Id;
            }
        }

        return isHorizontal;
    }

    private void RequireExtended(string member)
    {
        if (ChartOrNull is { Kind: ChartKind.Classic })
        {
            throw new InvalidOperationException("Only an axis of an extended chart has " + member + ".");
        }
    }
}
