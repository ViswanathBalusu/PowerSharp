// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Charts;

/// <summary>A part of a data label that a field in its text shows (spec 16 section 3.10).</summary>
public enum DataLabelField
{
    /// <summary>The value.</summary>
    Value = 0,

    /// <summary>The name of the series.</summary>
    SeriesName = 1,

    /// <summary>The name of the category, or the X value.</summary>
    CategoryName = 2,

    /// <summary>The share of the sum of the series.</summary>
    Percentage = 3,

    /// <summary>The size of the bubble.</summary>
    BubbleSize = 4,

    /// <summary>The cell of the point in <see cref="DataLabelSettings.ValueFromCellsRange"/>.</summary>
    CellRange = 5,

    /// <summary>The value of a cell.</summary>
    CellReference = 6,
}

/// <summary>Where a data label is (<c>c:dLblPos</c>). Each kind of chart allows some of them (spec 16 section 6.4).</summary>
public enum DataLabelPosition
{
    /// <summary>Where it fits best.</summary>
    BestFit = 0,

    /// <summary>Below the point.</summary>
    Bottom = 1,

    /// <summary>In the center.</summary>
    Center = 2,

    /// <summary>Inside, at the base.</summary>
    InsideBase = 3,

    /// <summary>Inside, at the end.</summary>
    InsideEnd = 4,

    /// <summary>Left of the point.</summary>
    Left = 5,

    /// <summary>Outside, at the end.</summary>
    OutsideEnd = 6,

    /// <summary>Right of the point.</summary>
    Right = 7,

    /// <summary>Above the point.</summary>
    Top = 8,
}

/// <summary>What data labels of a group, a series or a point can declare. A member that is <see langword="null"/> is inherited: a point from its series, a series from its group (spec 16 section 6.1).</summary>
[ModelHierarchy]
public abstract class DataLabelProperties : ChartElement
{
    private bool _isDeleted;
    private bool? _showLegendKey;
    private bool? _showValue;
    private bool? _showCategoryName;
    private bool? _showSeriesName;
    private bool? _showPercentage;
    private bool? _showBubbleSize;
    private bool? _showValueFromCells;
    private string? _separator;
    private DataLabelPosition? _position;
    private AxisNumberFormat? _numberFormat;
    private PresetShape? _calloutShape;
    private ChartElementFormat? _format;
    private ChartTextFormat? _textFormat;

    private protected DataLabelProperties()
    {
    }

    /// <summary>Gets or sets a value indicating whether the labels are removed (<c>c:delete</c>). A point of a series without labels can still have one of its own (FR-CHM-142).</summary>
    public bool IsDeleted
    {
        get => _isDeleted;
        set => ModelProperty.Set(this, ref _isDeleted, value);
    }

    /// <summary>Gets or sets a value indicating whether the key of the legend shows.</summary>
    public bool? ShowLegendKey
    {
        get => _showLegendKey;
        set => ModelProperty.Set(this, ref _showLegendKey, value);
    }

    /// <summary>Gets or sets a value indicating whether the value shows.</summary>
    public bool? ShowValue
    {
        get => _showValue;
        set => ModelProperty.Set(this, ref _showValue, value);
    }

    /// <summary>Gets or sets a value indicating whether the category shows, or the X value of a scatter or bubble series.</summary>
    public bool? ShowCategoryName
    {
        get => _showCategoryName;
        set => ModelProperty.Set(this, ref _showCategoryName, value);
    }

    /// <summary>Gets or sets a value indicating whether the name of the series shows.</summary>
    public bool? ShowSeriesName
    {
        get => _showSeriesName;
        set => ModelProperty.Set(this, ref _showSeriesName, value);
    }

    /// <summary>Gets or sets a value indicating whether the share of the whole shows.</summary>
    public bool? ShowPercentage
    {
        get => _showPercentage;
        set => ModelProperty.Set(this, ref _showPercentage, value);
    }

    /// <summary>Gets or sets a value indicating whether the size of the bubble shows.</summary>
    public bool? ShowBubbleSize
    {
        get => _showBubbleSize;
        set => ModelProperty.Set(this, ref _showBubbleSize, value);
    }

    /// <summary>Gets or sets a value indicating whether the text of a cell shows (<c>c15:showDataLabelsRange</c>).</summary>
    public bool? ShowValueFromCells
    {
        get => _showValueFromCells;
        set => ModelProperty.Set(this, ref _showValueFromCells, value);
    }

    /// <summary>Gets or sets the text between the parts of a label.</summary>
    public string? Separator
    {
        get => _separator;
        set => ModelProperty.Set(this, ref _separator, value);
    }

    /// <summary>Gets or sets the position.</summary>
    /// <exception cref="ArgumentException">The kind of the group does not have the position; the message lists the ones it has.</exception>
    public DataLabelPosition? Position
    {
        get => _position;
        set
        {
            ChartKindCapabilities.RequireLabelPosition(FindAncestor<ChartGroup>(), value);
            _ = ModelProperty.Set(this, ref _position, value);
        }
    }

    /// <summary>Gets or sets the number format.</summary>
    public AxisNumberFormat? NumberFormat
    {
        get => _numberFormat;
        set
        {
            AxisNumberFormat.Validate(value);
            _ = ModelProperty.Set(this, ref _numberFormat, value);
        }
    }

    /// <summary>Gets or sets the shape of a callout label (<c>c15:spPr</c>).</summary>
    public PresetShape? CalloutShape
    {
        get => _calloutShape;
        set => SetEnum(ref _calloutShape, value);
    }

    /// <summary>Gets the format of the box.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the text format.</summary>
    public ChartTextFormat TextFormat => Part(ref _textFormat, static () => new ChartTextFormat());

    /// <summary>Takes the position of the file, whether or not the kind of the group has it.</summary>
    /// <summary>Gets a value indicating whether a member other than <see cref="IsDeleted"/> is declared.</summary>
    internal bool IsAnyDeclared =>
        _showLegendKey is not null || _showValue is not null || _showCategoryName is not null || _showSeriesName is not null || _showPercentage is not null || _showBubbleSize is not null || _showValueFromCells is not null
        || _separator is not null || _position is not null || _numberFormat is not null || _calloutShape is not null || _format is { IsDeclared: true } || _textFormat is { IsPresent: true };

    internal void LoadPosition(DataLabelPosition? position)
    {
        _position = position;
    }

    private protected void CopyProperties(DataLabelProperties copy, ChartCloner cloner)
    {
        copy._isDeleted = _isDeleted;
        copy._showLegendKey = _showLegendKey;
        copy._showValue = _showValue;
        copy._showCategoryName = _showCategoryName;
        copy._showSeriesName = _showSeriesName;
        copy._showPercentage = _showPercentage;
        copy._showBubbleSize = _showBubbleSize;
        copy._showValueFromCells = _showValueFromCells;
        copy._separator = _separator;
        copy._position = _position;
        copy._numberFormat = _numberFormat;
        copy._calloutShape = _calloutShape;
        copy._format = cloner.Child(copy, _format);
        copy._textFormat = cloner.Child(copy, _textFormat);
    }
}

/// <summary>The data labels of a group or a series (<c>c:dLbls</c>, spec 16 section 3.10).</summary>
public sealed class DataLabelSettings : DataLabelProperties
{
    private bool? _showLeaderLines;
    private ChartLines? _leaderLines;
    private ChartValues? _valueFromCellsRange;

    internal DataLabelSettings()
    {
        LabelList = new SparseChartElements<DataLabel>(this);
    }

    /// <summary>Gets or sets a value indicating whether a line joins a label that was moved to its point.</summary>
    public bool? ShowLeaderLines
    {
        get => _showLeaderLines;
        set => ModelProperty.Set(this, ref _showLeaderLines, value);
    }

    /// <summary>Gets the leader lines, or <see langword="null"/> when they declare no format.</summary>
    public ChartLines? LeaderLines => _leaderLines;

    /// <summary>Gets the cells that the labels show (<c>c15:datalabelsRange</c>), or <see langword="null"/>.</summary>
    public ChartValues? ValueFromCellsRange => _valueFromCellsRange;

    /// <summary>Gets the labels that points declare, in ascending order. Only a series has them.</summary>
    public IReadOnlyList<DataLabel> Labels => LabelList.ToList();

    internal SparseChartElements<DataLabel> LabelList { get; }

    /// <summary>Counts the labels that are on the chart: not deleted, on a point with a value, and with at least one part (FR-CHM-150).</summary>
    /// <returns>The number for the series, or for all series of the group.</returns>
    public int CountVisibleLabels()
    {
        int count = 0;
        switch (Parent)
        {
            case ChartSeries series:
                return DataLabelResolver.CountVisible(series);
            case ChartGroup group:
                foreach (ChartSeries series in group.SeriesList)
                {
                    count += DataLabelResolver.CountVisible(series);
                }

                return count;
            default:
                return count;
        }
    }

    /// <summary>Gets the leader lines, adding their format when they have none.</summary>
    /// <returns>The lines.</returns>
    public ChartLines GetOrCreateLeaderLines()
    {
        if (_leaderLines is null)
        {
            SetPart(ref _leaderLines, new ChartLines());
        }

        return _leaderLines!;
    }

    /// <summary>Gets the label of a point, adding one when the point declares none.</summary>
    /// <param name="pointIndex">The index of the point.</param>
    /// <returns>The label.</returns>
    /// <exception cref="InvalidOperationException">These are the labels of a group.</exception>
    public DataLabel GetOrCreateLabel(int pointIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pointIndex);
        if (Parent is ChartGroup)
        {
            throw new InvalidOperationException("The data labels of a chart group have no labels for points; use those of a series.");
        }

        return LabelList.GetOrAdd(pointIndex, () => new DataLabel(pointIndex));
    }

    /// <summary>Removes what a point declares, so that its label is that of the series.</summary>
    /// <param name="pointIndex">The index of the point.</param>
    public void ClearLabel(int pointIndex)
    {
        LabelList.Remove(pointIndex);
    }

    internal void LoadLeaderLines(ChartLines? lines)
    {
        SetPart(ref _leaderLines, lines);
    }

    /// <summary>Lets the labels of a series show the texts of cells, as part of one edit of the chart data.</summary>
    internal void SetValueFromCellsRange(string formula)
    {
        ChartDataEditor.Run(Chart, _ =>
        {
            ChartValues range = _valueFromCellsRange ?? new ChartValues(ChartDimension.DataLabelRange);
            SetPart(ref _valueFromCellsRange, range);
            range.SetReference(formula);
        });
    }

    internal void LoadValueFromCellsRange(ChartValues? range)
    {
        SetPart(ref _valueFromCellsRange, range);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new DataLabelSettings { _showLeaderLines = _showLeaderLines };
        CopyProperties(copy, cloner);
        copy._leaderLines = cloner.Child(copy, _leaderLines);
        copy._valueFromCellsRange = cloner.Child(copy, _valueFromCellsRange);
        LabelList.CopyTo(copy.LabelList, cloner);
        return copy;
    }
}
