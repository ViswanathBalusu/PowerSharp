// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.RichText;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

/// <summary>What the label of a point shows, after its own settings, those of the series and those of the group (FR-CHM-140, FR-CHM-148).</summary>
internal readonly struct DataLabelResolver
{
    private readonly ChartSeries _series;
    private readonly DataLabelProperties? _group;
    private readonly DataLabelProperties? _ofSeries;
    private readonly DataLabel? _own;
    private readonly DataLabelShares? _shares;

    private readonly DataLabelMark? _mark;

    private DataLabelResolver(ChartSeries series, int point, DataLabelShares? shares, DataLabelMark? mark = null)
    {
        _series = series;
        _shares = shares;
        _mark = mark;
        _group = series.GroupOrNull?.DataLabels;
        _ofSeries = series.DataLabels;
        _own = mark is null ? series.DataLabels?.LabelList.Find(point) : mark.Own;
        Point = point;
    }

    /// <summary>Gets the index of the point.</summary>
    public int Point { get; }

    /// <summary>Gets a value indicating whether the label is on the chart: not deleted, on a point with a value, and with a part or a text of its own.</summary>
    public bool IsVisible => (_mark is not null || !_series.Values.GetOrBlank(Point).Equals(ChartValue.Blank)) && IsDeclared;

    /// <summary>Gets a value indicating whether the label is on the chart when the point has a value.</summary>
    internal bool IsDeclared => Nearest is { IsDeleted: false }
        && (_own?.Text is not null || ShowsLegendKey || ShowsCells || ShowsSeriesName || ShowsCategoryName || ShowsValue || ShowsPercentage || ShowsBubbleSize);

    /// <summary>Gets the settings of the point, or <see langword="null"/>.</summary>
    public DataLabel? Own => _own;

    /// <summary>Gets the settings that apply, from the point to the group.</summary>
    public (DataLabelProperties? Own, DataLabelProperties? Series, DataLabelProperties? Group) Levels => (_own, _ofSeries, _group);

    /// <summary>Gets the shape of a callout, or <see langword="null"/> for a plain box.</summary>
    public Shapes.Geometry.PresetShape? CalloutShape
    {
        get
        {
            foreach (DataLabelProperties? level in (ReadOnlySpan<DataLabelProperties?>)[_own, _ofSeries, _group])
            {
                if (level is { IsDeleted: false, CalloutShape: { } shape })
                {
                    return shape;
                }
            }

            return null;
        }
    }

    /// <summary>Gets a value indicating whether the nearest level that has a position has one that the kind does not know.</summary>
    public bool HasInvalidPosition => (_own?.Position ?? _ofSeries?.Position ?? _group?.Position) is { } declared && declared != Position;

    /// <summary>Gets a value indicating whether the legend key is beside the text.</summary>
    public bool ShowsLegendKey => Flag(static labels => labels.ShowLegendKey);

    /// <summary>Gets a value indicating whether the text has the cell of the range for labels.</summary>
    public bool ShowsCells => Flag(static labels => labels.ShowValueFromCells) && _series.DataLabels?.ValueFromCellsRange is not null;

    /// <summary>Gets a value indicating whether the text has the name of the series.</summary>
    public bool ShowsSeriesName => Flag(static labels => labels.ShowSeriesName);

    /// <summary>Gets a value indicating whether the text has the category.</summary>
    public bool ShowsCategoryName => Flag(static labels => labels.ShowCategoryName);

    /// <summary>Gets a value indicating whether the text has the value.</summary>
    public bool ShowsValue => _mark is not { Value: null } && Flag(static labels => labels.ShowValue);

    /// <summary>Gets a value indicating whether the text has the percentage, which only the pie family knows.</summary>
    public bool ShowsPercentage => _series.GroupOrNull is { } group && ChartKindCapabilities.IsPieFamily(group.Kind) && Flag(static labels => labels.ShowPercentage);

    /// <summary>Gets a value indicating whether the text has the size of the bubble.</summary>
    public bool ShowsBubbleSize => _series.GroupOrNull is BubbleChartGroup && Flag(static labels => labels.ShowBubbleSize);

    /// <summary>Gets the text between two parts.</summary>
    public string Separator => First(static labels => labels.Separator) ?? ", ";

    /// <summary>Gets the position that the nearest level gives, or that PowerPoint uses, or <see langword="null"/> for a kind of group whose labels cannot be moved.</summary>
    public DataLabelPosition? Position
    {
        get
        {
            if (_series.GroupOrNull is not { } group || ChartKindCapabilities.GetLabelPositions(group.Kind, ChartKindCapabilities.IsStacked(group)) is not { Length: > 0 } allowed)
            {
                return null;
            }

            foreach (DataLabelProperties? level in (ReadOnlySpan<DataLabelProperties?>)[_own, _ofSeries, _group])
            {
                if (level?.Position is { } position && allowed.Contains(position))
                {
                    return position;
                }
            }

            return ChartKindCapabilities.IsPieFamily(group.Kind) ? DataLabelPosition.BestFit
                : group is not BarChartGroup ? DataLabelPosition.Right
                : allowed.Contains(DataLabelPosition.OutsideEnd) ? DataLabelPosition.OutsideEnd
                : DataLabelPosition.Center;
        }
    }

    private DataLabelProperties? Nearest => (DataLabelProperties?)_own ?? _ofSeries ?? _group;

    private Chart? Chart => _series.ChartOrNull;

    /// <summary>Gets the label of a point.</summary>
    /// <param name="series">The series.</param>
    /// <param name="point">The point.</param>
    /// <param name="shares">The percentages of the series when many labels are read, or <see langword="null"/>.</param>
    public static DataLabelResolver Of(ChartSeries series, int point, DataLabelShares? shares = null)
    {
        return new DataLabelResolver(series, point, shares);
    }

    /// <summary>Gets the label of a mark that is not a point of the file.</summary>
    /// <param name="series">The series.</param>
    /// <param name="mark">The mark.</param>
    public static DataLabelResolver Of(ChartSeries series, DataLabelMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        return new DataLabelResolver(series, -1, null, mark);
    }

    /// <summary>Counts the labels of a series that are on the chart.</summary>
    public static int CountVisible(ChartSeries series)
    {
        int count = 0;
        for (int i = 0; i < series.PointCount; i++)
        {
            count += Of(series, i).IsVisible ? 1 : 0;
        }

        return count;
    }

    /// <summary>Gets the text, or an empty string when no label is on the chart.</summary>
    public string GetText()
    {
        if (!IsVisible)
        {
            return string.Empty;
        }

        if (_own?.Text is { } text)
        {
            return text.Rich is { } rich ? GetRichText(rich) : text.PlainText;
        }

        // Most labels have one part.
        string? first = null;
        List<string>? parts = null;
        DataLabelResolver label = this;
        Add(ShowsCells, DataLabelField.CellRange);
        Add(ShowsSeriesName, DataLabelField.SeriesName);
        Add(ShowsCategoryName, DataLabelField.CategoryName);
        Add(ShowsValue, DataLabelField.Value);
        Add(ShowsPercentage, DataLabelField.Percentage);
        Add(ShowsBubbleSize, DataLabelField.BubbleSize);
        return parts is null ? first ?? string.Empty : string.Join(Separator, parts);

        void Add(bool isShown, DataLabelField field)
        {
            if (isShown)
            {
                string part = label.GetField(field);
                if (first is null)
                {
                    first = part;
                }
                else
                {
                    parts ??= [first];
                    parts.Add(part);
                }
            }
        }
    }

    /// <summary>Gets the text of a field in a text of the label; one that is no part of a label, or shows another cell, keeps the text of the file.</summary>
    public string GetFieldText(TextField field)
    {
        return DataLabel.GetField(field.Type) is { } part and not DataLabelField.CellReference ? GetField(part) : field.CachedText;
    }

    private string GetField(DataLabelField field)
    {
        switch (field)
        {
            case DataLabelField.CategoryName when _mark is not null:
                return _mark.Category;
            case DataLabelField.Value when _mark is not null:
                return _mark.Value is not { } value ? string.Empty : NumberFormatter.Format(value, NumberFormatCode.Parse(OwnFormat ?? _mark.FormatCode ?? "General"), LegendEntryTexts.ContextOf(Chart)).Text;
            case DataLabelField.CellRange:
                return Format(_series.DataLabels?.ValueFromCellsRange, null);
            case DataLabelField.SeriesName:
                return _series.GetEffectiveName();
            case DataLabelField.CategoryName:
                return LegendEntryTexts.GetCategory(Chart, _series, Point);
            case DataLabelField.Value:
                // Beside a percentage the format is that of the percentage alone.
                return Format(_series.Values, ShowsPercentage ? null : OwnFormat);
            case DataLabelField.Percentage:
                string code = OwnFormat ?? "0%";
                DataLabelShares shares = _shares ?? new DataLabelShares(_series);
                return NumberFormatter.Format(shares.Get(Point, code), NumberFormatCode.Parse(code), LegendEntryTexts.ContextOf(Chart)).Text;
            case DataLabelField.BubbleSize:
                return Format(_series.BubbleSizes, OwnFormat);
            default:
                return string.Empty;
        }
    }

    // A format that is linked to the source is that of the cells.
    private string? OwnFormat
    {
        get
        {
            foreach (DataLabelProperties? level in (ReadOnlySpan<DataLabelProperties?>)[_own, _ofSeries, _group])
            {
                if (level is { IsDeleted: false, NumberFormat: { } format })
                {
                    return format.SourceLinked ? null : format.FormatCode;
                }
            }

            return null;
        }
    }

    private string Format(ChartValues? values, string? code)
    {
        if (values is null)
        {
            return string.Empty;
        }

        ChartValue value = values.GetOrBlank(Point);
        return value.Kind == ChartValueKind.Number
            ? NumberFormatter.Format(value.Number, NumberFormatCode.Parse(code ?? value.FormatCode ?? values.FormatCode ?? "General"), LegendEntryTexts.ContextOf(Chart)).Text
            : value.ToString();
    }

    private string GetRichText(TextBody body)
    {
        var text = new StringBuilder();
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append('\n');
            }

            foreach (InlineItem item in body.Paragraphs[i].Items)
            {
                _ = text.Append(item switch
                {
                    Run run => run.Text,
                    TextField field => GetFieldText(field),
                    LineBreak => "\n",
                    _ => string.Empty,
                });
            }
        }

        return text.ToString();
    }

    private bool Flag(Func<DataLabelProperties, bool?> get)
    {
        return First(get) ?? false;
    }

    // Settings that hide the labels of a level say nothing about the parts.
    private T? First<T>(Func<DataLabelProperties, T?> get)
    {
        foreach (DataLabelProperties? level in (ReadOnlySpan<DataLabelProperties?>)[_own, _ofSeries, _group])
        {
            if (level is { IsDeleted: false } && get(level) is { } value)
            {
                return value;
            }
        }

        return default;
    }
}
