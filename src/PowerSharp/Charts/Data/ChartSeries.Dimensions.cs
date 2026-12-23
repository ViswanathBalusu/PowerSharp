// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

// The dimensions that only some kinds have (FR-CHM-253), and new points (FR-CHM-254).
public sealed partial class ChartSeries
{
    /// <summary>Sets the X values. Series that share a range of X values keep theirs: this one gets a line of cells of its own then.</summary>
    /// <param name="values">The values; <see langword="null"/> is a blank.</param>
    /// <exception cref="InvalidOperationException">The series is no scatter or bubble series.</exception>
    /// <exception cref="ArgumentException">A value is not finite, or the worksheet has no room for the values.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetXValues(IReadOnlyList<double?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        RequireDimension(Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble, "X values");
        ChartDataEditor.Run(Chart, editor =>
        {
            if (Categories.Formula is { } formula
                && editor.Chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList).Any(other => !ReferenceEquals(other, this) && string.Equals(other.Categories.Formula, formula, StringComparison.OrdinalIgnoreCase)))
            {
                Categories.SetContent(ChartValueContent.Empty);
            }

            ExtendedChartDataEditor.Place(editor, this, Categories);
            Write(editor, Categories, values);
        });
    }

    /// <summary>Sets the Y values.</summary>
    /// <param name="values">The values; <see langword="null"/> is a blank.</param>
    /// <exception cref="InvalidOperationException">The series is no scatter or bubble series.</exception>
    /// <exception cref="ArgumentException">A value is not finite, or the worksheet has no room for the values.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetYValues(IReadOnlyList<double?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        RequireDimension(Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble, "Y values");
        SetValues(values);
    }

    /// <summary>Sets the sizes of the bubbles.</summary>
    /// <param name="sizes">The sizes; <see langword="null"/> is a blank.</param>
    /// <exception cref="InvalidOperationException">The series is no bubble series.</exception>
    /// <exception cref="ArgumentException">A size is not finite, or the worksheet has no room for the sizes.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetBubbleSizes(IReadOnlyList<double?> sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        RequireDimension(Group.Kind == ChartGroupKind.Bubble, "bubble sizes");
        SetNumbers(ChartDimension.BubbleSizes, sizes);
    }

    /// <summary>Sets the sizes of the leaves of a treemap or sunburst.</summary>
    /// <param name="sizes">The sizes; <see langword="null"/> is a blank.</param>
    /// <exception cref="InvalidOperationException">The series is no treemap or sunburst series.</exception>
    /// <exception cref="ArgumentException">A size is not finite, or the worksheet has no room for the sizes.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void SetSizes(IReadOnlyList<double?> sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        RequireDimension(Group is ExtendedChartGroup { Layout: ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst }, "sizes");
        SetNumbers(ChartDimension.Sizes, sizes);
    }

    /// <summary>Sets the numbers that color a region map on a scale.</summary>
    /// <param name="values">The numbers; <see langword="null"/> is a blank.</param>
    /// <exception cref="InvalidOperationException">The series is no region map.</exception>
    /// <exception cref="ArgumentException">A number is not finite, or the worksheet has no room for the numbers.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void SetColorValues(IReadOnlyList<double?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        RequireMap("color values");
        SetNumbers(ChartDimension.ColorValues, values);
    }

    /// <summary>Sets the groups that color a region map: regions with the same text have the same color.</summary>
    /// <param name="values">The texts; <see langword="null"/> is a blank.</param>
    /// <exception cref="InvalidOperationException">The series is no region map.</exception>
    /// <exception cref="ArgumentException">The worksheet has no room for the texts.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void SetColorValues(IReadOnlyList<string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        RequireMap("color values");
        SetTexts(ChartDimension.ColorValues, values);
    }

    /// <summary>Sets the IDs by which a map service knows the regions of a region map.</summary>
    /// <param name="ids">The IDs; <see langword="null"/> is a blank.</param>
    /// <exception cref="InvalidOperationException">The series is no region map.</exception>
    /// <exception cref="ArgumentException">The worksheet has no room for the IDs.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    public void SetEntityIds(IReadOnlyList<string?> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        RequireMap("entity IDs");
        SetTexts(ChartDimension.EntityIds, ids);
    }

    /// <summary>Adds a point without a category behind the others, for example a value of a histogram.</summary>
    /// <param name="value">The value, or <see langword="null"/> for a blank.</param>
    /// <returns>The point.</returns>
    /// <remarks>
    /// The other series that share the categories get a blank point. In a scatter or bubble series the point has the X value behind the last one only when the series declares X values.
    /// </remarks>
    /// <exception cref="ArgumentException">The value is not finite, or the worksheet has no room for it.</exception>
    /// <exception cref="InvalidOperationException">The data of the series is not in one range of cells for each dimension.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public ChartDataPoint AddPoint(double? value)
    {
        return Append(null, null, value, null);
    }

    /// <summary>Adds a point behind the others. The other series that share the categories get a blank point.</summary>
    /// <param name="category">The category, or <see langword="null"/> for a blank one.</param>
    /// <param name="value">The value, or <see langword="null"/> for a blank.</param>
    /// <returns>The point.</returns>
    /// <exception cref="ArgumentException">The value is not finite, or the worksheet has no room for it.</exception>
    /// <exception cref="InvalidOperationException">The series is a scatter or bubble series, or its data is not in one range of cells for each dimension.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public ChartDataPoint AddPoint(string? category, double? value)
    {
        RequireDimension(Group.Kind is not (ChartGroupKind.Scatter or ChartGroupKind.Bubble), "categories");
        return Append([category], null, value, null);
    }

    /// <summary>Adds a point behind the others of a scatter or bubble series; the size of a new bubble is 1. The other series that share the X values get a blank point.</summary>
    /// <param name="x">The X value.</param>
    /// <param name="y">The Y value.</param>
    /// <returns>The point.</returns>
    /// <exception cref="ArgumentException">A value is not finite, or the worksheet has no room for it.</exception>
    /// <exception cref="InvalidOperationException">The series is no scatter or bubble series, or its data is not in one range of cells for each dimension.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public ChartDataPoint AddPoint(double x, double y)
    {
        RequireDimension(Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble, "X values");
        return Append(null, x, y, Group.Kind == ChartGroupKind.Bubble ? 1 : null);
    }

    /// <summary>Adds a bubble behind the others.</summary>
    /// <param name="x">The X value.</param>
    /// <param name="y">The Y value.</param>
    /// <param name="size">The size.</param>
    /// <returns>The point.</returns>
    /// <exception cref="ArgumentException">A value is not finite, or the worksheet has no room for it.</exception>
    /// <exception cref="InvalidOperationException">The series is no bubble series, or its data is not in one range of cells for each dimension.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public ChartDataPoint AddPoint(double x, double y, double size)
    {
        RequireDimension(Group.Kind == ChartGroupKind.Bubble, "bubble sizes");
        return Append(null, x, y, size);
    }

    /// <summary>Adds a leaf behind the others of a treemap or sunburst, a region of a map, or a point under groups of categories.</summary>
    /// <param name="path">The names from the outermost branch to the leaf. A path that is shorter than the hierarchy is deep ends with a branch. Branches with the names of the last leaf are joined.</param>
    /// <param name="value">The size or value, or <see langword="null"/> for a blank.</param>
    /// <returns>The point.</returns>
    /// <exception cref="ArgumentException">The path is empty or longer than the hierarchy is deep, the value is not finite, or the worksheet has no room for it.</exception>
    /// <exception cref="InvalidOperationException">The series is a scatter or bubble series, or its data is not in one range of cells for each dimension.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public ChartDataPoint AddPoint(IReadOnlyList<string?> path, double? value)
    {
        ArgumentNullException.ThrowIfNull(path);
        RequireDimension(Group.Kind is not (ChartGroupKind.Scatter or ChartGroupKind.Bubble), "categories");
        return Append(ExtendedChartDataEditor.GetLabels(Categories, path), null, value, null);
    }

    private ChartDataPoint Append(IReadOnlyList<string?>? labels, double? x, double? value, double? size)
    {
        foreach (double? number in (ReadOnlySpan<double?>)[x, value, size])
        {
            if (number is { } given && !double.IsFinite(given))
            {
                throw new ArgumentException("The values of a chart must be finite.", nameof(value));
            }
        }

        int index = ChartDataEditor.Run(Chart, editor => ChartPointAppender.Append(editor, this, labels, x, value, size));
        return new ChartDataPoint(this, index);
    }

    private void SetNumbers(ChartDimension dimension, IReadOnlyList<double?> values)
    {
        ChartDataEditor.Run(Chart, editor =>
        {
            ChartValues target = GetOrCreateDimension(dimension);
            ExtendedChartDataEditor.Place(editor, this, target);
            Write(editor, target, values);
        });
    }

    private void SetTexts(ChartDimension dimension, IReadOnlyList<string?> texts)
    {
        ChartDataEditor.Run(Chart, editor =>
        {
            ChartValues target = GetOrCreateDimension(dimension);
            ExtendedChartDataEditor.Place(editor, this, target);
            Write(editor, target, texts);
        });
    }

    private void RequireMap(string dimension)
    {
        RequireDimension(Group is ExtendedChartGroup { Layout: ExtendedChartLayout.RegionMap }, dimension);
    }

    private void RequireDimension(bool hasIt, string dimension)
    {
        if (!hasIt)
        {
            throw new InvalidOperationException("A series of the type " + Type + " has no " + dimension + ".");
        }
    }
}
