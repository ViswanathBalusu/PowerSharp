// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

public sealed partial class ChartCategories
{
    /// <summary>Sets the categories of every series of the axis group that shares them (FR-CHM-082). For a scatter or bubble chart they are the X values.</summary>
    /// <param name="labels">The labels; <see langword="null"/> is a blank.</param>
    /// <exception cref="InvalidOperationException">The chart has no series, or the categories are not in one range.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void Set(IReadOnlyList<string?> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        Write(1, labels.Count, (cell, _, index) => cell.SetValue(labels[index]), () => ChartValueContent.OfTexts(null, labels.Count, [.. labels]), hasDates: false);
    }

    /// <summary>Sets categories with several levels (FR-CHM-083).</summary>
    /// <param name="levels">The levels; the first one has the labels next to the axis. A label of a further level stands at the first category of its group, the others are <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">There is no level, or a level is longer than the first one.</exception>
    /// <exception cref="InvalidOperationException">The chart has no series, or the categories are not in one range.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void Set(IReadOnlyList<IReadOnlyList<string?>> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        if (levels.Count == 0 || levels.Any(level => level is null || level.Count > levels[0].Count))
        {
            throw new ArgumentException("There must be at least one level, and none longer than the first one.", nameof(levels));
        }

        ChartLimits.CheckLevels(Chart, levels.Count);
        Write(
            levels.Count,
            levels[0].Count,
            (cell, level, index) => cell.SetValue(index < levels[level].Count ? levels[level][index] : null),
            () => ChartValueContent.OfTexts(null, levels[0].Count, [.. levels.Select(static level => level.ToArray())]),
            hasDates: false);
    }

    /// <summary>Sets dates as categories; the category axis becomes a date axis (FR-CHM-084).</summary>
    /// <param name="dates">The dates.</param>
    /// <param name="formatCode">Their number format.</param>
    /// <exception cref="ArgumentException"><paramref name="formatCode"/> is not valid.</exception>
    /// <exception cref="InvalidOperationException">The chart has no series, or the categories are not in one range.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void SetDates(IReadOnlyList<DateOnly> dates, string formatCode = "m/d/yyyy")
    {
        ArgumentNullException.ThrowIfNull(dates);
        ArgumentException.ThrowIfNullOrEmpty(formatCode);
        Write(
            1,
            dates.Count,
            (cell, _, index) =>
            {
                cell.SetValue(DateSerial.FromDateOnly(dates[index], cell.Worksheet.Workbook.DateSystem));
                cell.SetNumberFormat(formatCode);
            },
            () =>
            {
                DateSystem system = Chart.Date1904 ? DateSystem.Excel1904 : DateSystem.Excel1900;
                return ChartValues.ToNumbers([.. dates.Select(date => ChartValue.FromNumber(DateSerial.FromDateOnly(date, system)))], formatCode);
            },
            hasDates: true);
    }

    /// <summary>Sets numbers as categories or X values.</summary>
    /// <param name="values">The numbers.</param>
    /// <param name="formatCode">Their number format, or <see langword="null"/> for the general one.</param>
    /// <exception cref="ArgumentException"><paramref name="formatCode"/> is not valid.</exception>
    /// <exception cref="InvalidOperationException">The chart has no series, or the categories are not in one range.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read, or a number is not finite.</exception>
    public void SetNumbers(IReadOnlyList<double> values, string? formatCode = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        string code = formatCode ?? "General";
        Write(
            1,
            values.Count,
            (cell, _, index) =>
            {
                cell.SetValue(values[index]);
                cell.SetNumberFormat(code);
            },
            () => ChartValues.ToNumbers([.. values.Select(static value => ChartValue.FromNumber(value))], code),
            NumberFormatCode.Parse(code).IsDateTime);
    }

    /// <summary>Inserts a category with blank values in every series (FR-CHM-085). The formats of the points behind it move with them.</summary>
    /// <param name="index">The index of the new category, up to <see cref="Count"/>.</param>
    /// <param name="label">Its label.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    /// <exception cref="InvalidOperationException">The categories are not in one range.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void Insert(int index, string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Count);
        ChartDataEditor.Run(Chart, editor =>
        {
            ChartValues values = Require();
            if (values.Source != ChartValueSource.Reference)
            {
                ShiftLiterals(editor.Chart, index, isInsert: true);
                values = Require();
                SetLiteralText(values, index, 0, label);
                ShareLiteral(values);
            }
            else
            {
                DataBlock block = RequireBlock(values);
                _ = editor.Workbook;
                PlotBy by = editor.By;
                int position = block.First(by) + index;
                List<(ChartValues Values, DataBlock Block)> before = GetBlocks(editor.Chart, block);
                editor.InsertPositions(block, position, 1);
                foreach ((ChartValues shifted, DataBlock old) in before)
                {
                    // A range grows also at its ends, unlike in a worksheet.
                    if (position >= old.First(by) && position <= old.Last(by) + 1)
                    {
                        editor.Refer(shifted, old.WithPositions(by, old.First(by), old.Last(by) + 1));
                    }
                }

                editor.GetCell(block, block.LastLine(by), position).SetValue(label);
            }

            ShiftPoints(editor.Chart, point => point >= index ? point + 1 : point);
        });
    }

    /// <summary>Removes a category with its values in every series (FR-CHM-085). Its row or column of the worksheet is deleted. The last category is only cleared.</summary>
    /// <param name="index">The index of the category.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    /// <exception cref="InvalidOperationException">The categories are not in one range.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        ChartDataEditor.Run(Chart, editor =>
        {
            ChartValues values = Require();
            if (values.Source != ChartValueSource.Reference)
            {
                ShiftLiterals(editor.Chart, index, isInsert: false);
            }
            else
            {
                DataBlock block = RequireBlock(values);
                _ = editor.Workbook;
                PlotBy by = editor.By;
                int position = block.First(by) + index;
                List<(ChartValues Values, DataBlock Block)> before = GetBlocks(editor.Chart, block);
                KeepGroupLabels(editor, block, position);
                KeepLevelFormats(editor.Chart, index);
                if (before.Any(item => item.Block.Positions(by) == 1 && item.Block.First(by) == position))
                {
                    // A range cannot be empty.
                    foreach ((ChartValues cleared, DataBlock old) in before)
                    {
                        if (position >= old.First(by) && position <= old.Last(by))
                        {
                            editor.Clear(old.WithPositions(by, position, position), position);
                            editor.Touch(cleared);
                        }
                    }

                    return;
                }

                editor.DeletePositions(block, position, 1);
                foreach ((ChartValues shifted, DataBlock old) in before)
                {
                    if (position >= old.First(by) && position <= old.Last(by))
                    {
                        editor.Refer(shifted, old.WithPositions(by, old.First(by), old.Last(by) - 1));
                    }
                }
            }

            ShiftPoints(editor.Chart, point => point == index ? null : point > index ? point - 1 : point);
        });
    }

    /// <summary>Sets the label of a group of categories.</summary>
    /// <param name="level">The level; 0 is the one of the categories themselves.</param>
    /// <param name="index">The index of the first category of the group.</param>
    /// <param name="label">The label, or <see langword="null"/> to join the group with the one before it.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> or <paramref name="index"/> is out of range.</exception>
    /// <exception cref="InvalidOperationException">The categories are not in one range.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void SetGroupLabel(int level, int index, string? label)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, LevelCount);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        ChartDataEditor.Run(Chart, editor =>
        {
            ChartValues values = Require();
            if (values.Source != ChartValueSource.Reference)
            {
                SetLiteralText(values, index, level, label);
                ShareLiteral(values);
                return;
            }

            DataBlock block = RequireBlock(values);
            _ = editor.Workbook;
            editor.GetCell(block, block.LastLine(editor.By) - level, block.First(editor.By) + index).SetValue(label);
            foreach (ChartSeries series in GetSharing(values))
            {
                editor.Touch(series.Categories);
            }
        });
    }

    private void Write(int levels, int count, Action<Cell, int, int> write, Func<ChartValueContent> literal, bool hasDates)
    {
        ChartDataEditor.Run(Chart, editor =>
        {
            ChartValues? found = FindValues();
            ChartSeries owner = GetSeries().FirstOrDefault(series => found is null || ReferenceEquals(series.Categories, found))
                ?? throw new InvalidOperationException("The chart has no series, whose categories could be set.");
            ChartValues values = owner.Categories;
            List<ChartSeries> sharing = GetSharing(values);
            if (values.Source is ChartValueSource.NumberLiterals or ChartValueSource.StringLiterals || (values.Source == ChartValueSource.None && ChartDataLayout.GetOrCreateMain(owner).Source != ChartValueSource.Reference))
            {
                ChartValueContent content = literal();
                foreach (ChartSeries series in sharing)
                {
                    series.Categories.SetContent(content);
                }
            }
            else
            {
                _ = editor.Workbook;
                DataBlock block = editor.Resize(values.Source == ChartValueSource.None ? Place(editor, owner, levels) : SetLevels(editor, RequireBlock(values), levels), Math.Max(count, 1));
                PlotBy by = editor.By;
                Worksheet sheet = editor.GetSheet(block);
                int leaf = block.LastLine(by);
                for (int level = 0; level < levels; level++)
                {
                    for (int index = 0; index < count; index++)
                    {
                        write(ChartDataEditor.GetCell(sheet, by, leaf - level, block.First(by) + index), level, index);
                    }
                }

                if (count == 0)
                {
                    editor.Clear(block, block.First(by));
                }

                foreach (ChartSeries series in sharing)
                {
                    editor.Refer(series.Categories, block);
                }
            }

            foreach (ChartAxis axis in owner.Group.Axes)
            {
                if (axis is { Kind: AxisKind.Category or AxisKind.Date, AutoCategoryKind: true })
                {
                    axis.SetCategoryKind(hasDates ? AxisKind.Date : AxisKind.Category);
                }
            }
        });
    }

    // The outer levels lie before the leaves, so lines come and go at the front.
    private static DataBlock SetLevels(ChartDataEditor editor, DataBlock block, int levels)
    {
        PlotBy by = editor.By;
        int first = block.FirstLine(by);
        int added = levels - block.Lines(by);
        if (added > 0)
        {
            editor.InsertLines(block, first, added);
        }
        else if (added < 0)
        {
            editor.DeleteLines(block, first, -added);
        }

        return block.WithLines(by, first, block.LastLine(by) + added);
    }

    // New categories lie before the values.
    private static DataBlock Place(ChartDataEditor editor, ChartSeries series, int levels)
    {
        PlotBy by = editor.By;
        DataBlock values = ChartDataLayout.FindMainBlock(series) ?? throw NotOneRange();
        int line = (ChartDataLayout.GetBounds(editor.Chart) is { } bounds && bounds.IsOnSheetOf(values) ? bounds : values).FirstLine(by);
        int free = 0;
        while (free < levels && line - free > 0 && IsFree(line - free - 1))
        {
            free++;
        }

        if (free < levels)
        {
            editor.InsertLines(values, line, levels - free);
        }

        return values.WithLines(by, line - free, line - free + levels - 1);

        bool IsFree(int candidate)
        {
            for (int position = values.First(by); position <= values.Last(by); position++)
            {
                if (!editor.GetCell(values, candidate, position).Value.IsEmpty)
                {
                    return false;
                }
            }

            return true;
        }
    }

    private static void KeepGroupLabels(ChartDataEditor editor, DataBlock block, int position)
    {
        if (position == block.Last(editor.By))
        {
            return;
        }

        for (int line = block.FirstLine(editor.By); line < block.LastLine(editor.By); line++)
        {
            Cell label = editor.GetCell(block, line, position);
            Cell next = editor.GetCell(block, line, position + 1);
            if (label.Value.Kind == CellValueKind.Text && next.Value.IsEmpty)
            {
                next.SetValue(label.Value.Text);
            }
        }
    }

    private static List<(ChartValues Values, DataBlock Block)> GetBlocks(Chart chart, DataBlock categories)
    {
        List<(ChartValues Values, DataBlock Block)> blocks = [];
        foreach (ChartElement holder in ChartReferences.GetAll(chart))
        {
            if (holder is ChartValues values && DataBlock.Parse(values.Formula) is { } block && block.IsOnSheetOf(categories))
            {
                blocks.Add((values, block));
            }
        }

        return blocks;
    }

    // The format of a branch goes to the next point of the branch when its first one is removed.
    private static void KeepLevelFormats(Chart chart, int index)
    {
        foreach (ChartSeries series in chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList))
        {
            HierarchyNodes nodes = series.Categories.Content.Nodes;
            ShiftLevels(series, (point, level) => point == index && nodes.GetStart(index, level) is { } start && start == nodes.GetStart(index + 1, level) ? index + 1 : point);
        }
    }

    private static void ShiftLevels(ChartSeries series, Func<int, int, int?> move)
    {
        series.HierarchyFormats.Rekey(
            key => move((int)(key >> 32), (int)(uint)key) is { } point ? HierarchyLevelFormat.GetKey(point, (int)(uint)key) : null,
            static (format, key) => format.LoadIndex((int)(key >> 32)));
    }

    private static void ShiftPoints(Chart chart, Func<int, int?> move)
    {
        var legend = LegendOverrideMap.Capture(chart);
        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            foreach (ChartSeries series in group.SeriesList)
            {
                series.PointFormatList.Rekey(key => move((int)key), static (format, key) => format.LoadIndex((int)key));
                series.DataLabels?.LabelList.Rekey(key => move((int)key), static (label, key) => label.LoadIndex((int)key));
                ShiftLevels(series, (point, _) => move(point));
                if (!series.Subtotals.IsEmpty)
                {
                    series.Subtotals = [.. series.Subtotals.Select(move).OfType<int>()];
                }
            }
        }

        legend.Apply(move);
    }

    private static void ShiftLiterals(Chart chart, int index, bool isInsert)
    {
        foreach (ChartElement holder in ChartReferences.GetAll(chart))
        {
            if (holder is not ChartValues { Source: ChartValueSource.NumberLiterals or ChartValueSource.StringLiterals } values || index >= values.PointCount + (isInsert ? 1 : 0))
            {
                continue;
            }

            if (values.IsNumeric)
            {
                List<ChartValue> points = [];
                foreach (ChartValue value in values)
                {
                    points.Add(value);
                }

                Shift(points, ChartValue.Blank);
                values.SetContent(ChartValues.ToNumbers(points, values.FormatCode));
                continue;
            }

            string?[][] levels = new string?[values.LevelCount][];
            for (int level = 0; level < levels.Length; level++)
            {
                List<string?> texts = [.. Enumerable.Range(0, values.PointCount).Select(point => values.Content.GetText(point, level))];
                if (!isInsert && level > 0 && index + 1 < texts.Count)
                {
                    texts[index + 1] ??= texts[index];
                }

                Shift(texts, null);
                levels[level] = [.. texts];
            }

            values.SetContent(ChartValueContent.OfTexts(null, values.PointCount + (isInsert ? 1 : -1), levels));
        }

        void Shift<T>(List<T> items, T blank)
        {
            if (isInsert)
            {
                items.Insert(index, blank);
            }
            else
            {
                items.RemoveAt(index);
            }
        }
    }

    // A label among numbers makes all of them texts.
    private static void SetLiteralText(ChartValues values, int index, int level, string? label)
    {
        string?[][] levels = new string?[Math.Max(values.LevelCount, 1)][];
        for (int current = 0; current < levels.Length; current++)
        {
            levels[current] = [.. Enumerable.Range(0, values.PointCount).Select(point => values.GetValue(point, current) is { Kind: not ChartValueKind.Blank } value ? value.ToString() : null)];
        }

        levels[level][index] = label;
        values.SetContent(ChartValueContent.OfTexts(null, values.PointCount, levels));
    }

    private static InvalidOperationException NotOneRange()
    {
        return new InvalidOperationException("The categories are not in one range of cells. Set a range with SetReference first.");
    }

    private static DataBlock RequireBlock(ChartValues values)
    {
        return DataBlock.Parse(values.Formula) ?? throw NotOneRange();
    }

    private ChartValues Require()
    {
        return FindValues() ?? throw new InvalidOperationException("The chart has no categories.");
    }

    private IEnumerable<ChartSeries> GetSeries()
    {
        return Chart.Series.Where(series => _axisGroup is null || series.Group.AxisGroup == _axisGroup);
    }

    // The series of the axis group with the same range, or with literals of their own, and those without categories.
    private List<ChartSeries> GetSharing(ChartValues values)
    {
        ChartGroup group = ((ChartSeries)values.Parent!).Group;
        return
        [
            .. Chart.PlotArea.GroupList.Where(other => other.AxisGroup == group.AxisGroup).SelectMany(static other => other.SeriesList).Where(series =>
                ReferenceEquals(series.Categories, values)
                || series.Categories.Source == ChartValueSource.None
                || (values.Source == ChartValueSource.Reference
                    ? string.Equals(series.Categories.Formula, values.Formula, StringComparison.OrdinalIgnoreCase)
                    : series.Categories.Source != ChartValueSource.Reference)),
        ];
    }

    private void ShareLiteral(ChartValues values)
    {
        foreach (ChartSeries series in GetSharing(values))
        {
            series.Categories.SetContent(values.Content);
        }
    }
}
