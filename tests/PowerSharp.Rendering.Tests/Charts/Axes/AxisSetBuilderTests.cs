// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class AxisSetBuilderTests
{
    private static readonly AxisInput s_axis = new(AxisScaleOptions.Automatic, new AxisExtent(200, 12, false, 10));

    [TestMethod]
    public void Columns_and_a_line_on_two_axes_scale_by_their_own_values()
    {
        AxisSet axes = Build(new AxisSetInput([Group(10, 40, 87), Group(1000, 3000, 2200) with { IsSecondary = true }], new CategoryAxisInput(s_axis), s_axis, new CategoryAxisInput(s_axis), s_axis));
        Assert.AreEqual(100, axes.PrimaryValue.Scale!.Maximum);
        Assert.IsGreaterThanOrEqualTo(3000, axes.SecondaryValue!.Scale!.Maximum);
        Assert.AreEqual(AxisRole.SecondaryValue, axes.SecondaryValue.Role);
        Assert.AreEqual(3, axes.PrimaryCategory.Count);
        Assert.AreEqual(3, axes.SecondaryCategory!.Count);
    }

    [TestMethod]
    public void A_deleted_secondary_category_axis_uses_the_primary_categories()
    {
        AxisSet axes = Build(new AxisSetInput([Group(1, 2, 3, 4, 5), Group(7, 8) with { IsSecondary = true }], new CategoryAxisInput(s_axis), s_axis, new CategoryAxisInput(s_axis with { IsDeleted = true }), s_axis));
        Assert.AreEqual(5, axes.SecondaryCategory!.Count);
        Assert.IsTrue(axes.SecondaryCategory.IsDeleted);
        Assert.AreEqual(AxisRole.SecondaryCategory, axes.SecondaryCategory.Role);
        Assert.IsFalse(axes.PrimaryCategory.IsDeleted);
    }

    // Measured in PowerPoint: columns of 4 and 7, and of 40 and 70 on a deleted secondary axis, all stand on one axis from 0 to 80.
    [TestMethod]
    [DataRow(null, 80.0)]
    [DataRow(10.0, 10.0)]
    public void A_deleted_secondary_value_axis_uses_the_primary_scale(double? maximum, double expected)
    {
        AxisInput primary = s_axis with { Options = new AxisScaleOptions { Maximum = maximum } };
        AxisSet axes = Build(new AxisSetInput([Group(4, 7), Group(40, 70) with { IsSecondary = true }], new CategoryAxisInput(s_axis), primary, new CategoryAxisInput(s_axis), s_axis with { IsDeleted = true }));
        Assert.AreEqual(expected, axes.PrimaryValue.Scale!.Maximum);
        Assert.AreEqual(axes.PrimaryValue.Scale, axes.SecondaryValue!.Scale);
        Assert.IsTrue(axes.SecondaryValue.IsDeleted);
        Assert.IsFalse(axes.PrimaryValue.IsDeleted);
    }

    [TestMethod]
    public void Text_X_values_count_as_point_numbers()
    {
        AxisSeriesInput text = new(new double[] { 5, 6, 7, 8 }, new double[] { 1900, double.NaN, 1902, 1903 }, true);
        CollectionAssert.AreEqual(new double[] { 1, 2, 3, 4 }, AxisSetBuilder.EffectiveX(text).ToArray());
        AxisSet axes = Build(new AxisSetInput([new AxisGroupInput([text])], new CategoryAxisInput(s_axis, CategoryScaleKind.Value), s_axis));
        Assert.AreEqual(0, axes.PrimaryCategory.Scale!.Minimum);
        Assert.IsLessThanOrEqualTo(6, axes.PrimaryCategory.Scale.Maximum);
        AxisSeriesInput numbers = text with { X = new double[] { 1, 2, 90 }, HasTextX = false };
        Assert.AreEqual(numbers.X, AxisSetBuilder.EffectiveX(numbers));
    }

    [TestMethod]
    public void Stacked_and_percent_groups_scale_on_their_sums()
    {
        AxisGroupInput stack = new([new AxisSeriesInput(new double[] { 10, 20, 30 }), new AxisSeriesInput(new double[] { 5, 15, 64 })], false, AxisStacking.Stacked);
        Assert.AreEqual(100, Build(new AxisSetInput([stack], new CategoryAxisInput(s_axis), s_axis)).PrimaryValue.Scale!.Maximum);
        AxisScale percent = Build(new AxisSetInput([stack with { Stacking = AxisStacking.Percent }], new CategoryAxisInput(s_axis), s_axis)).PrimaryValue.Scale!;
        Assert.AreEqual(0, percent.Minimum);
        Assert.AreEqual(1, percent.Maximum);
        Assert.IsTrue(percent.MaximumIsAuto);
        AxisGroupInput mixed = new([new AxisSeriesInput(new double[] { 10 }), new AxisSeriesInput(new double[] { -5 })], false, AxisStacking.Percent);
        Assert.AreEqual(-0.4, Build(new AxisSetInput([mixed], new CategoryAxisInput(s_axis), s_axis)).PrimaryValue.Scale!.Minimum);
    }

    [TestMethod]
    public void Scatter_and_radar_charts_extend_less()
    {
        AxisSeriesInput series = new(new double[] { 95, 100 }, new double[] { 2019, 2021 });
        AxisSetInput input = new([new AxisGroupInput([series])], new CategoryAxisInput(s_axis, CategoryScaleKind.Value), s_axis);
        AxisSet scatter = Build(input);
        Assert.AreEqual(2018.5, scatter.PrimaryCategory.Scale!.Minimum);
        Assert.AreEqual(2021.5, scatter.PrimaryCategory.Scale.Maximum);
        AxisScale radar = Build(input with { PrimaryCategory = new CategoryAxisInput(s_axis), IsRadar = true }).PrimaryValue.Scale!;
        Assert.AreEqual(92, radar.Minimum);
        Assert.AreEqual(100, radar.Maximum);
    }

    [TestMethod]
    public void Date_and_series_axes_are_part_of_the_set()
    {
        AxisSet axes = Build(new AxisSetInput([Group(1, 2), Group(3, 4)], new CategoryAxisInput(s_axis, CategoryScaleKind.Date, new double[] { 45_000, 45_004 }), s_axis, SeriesAxis: s_axis));
        Assert.AreEqual(45_004, axes.PrimaryCategory.Scale!.Maximum);
        Assert.AreEqual(2, axes.SeriesAxis!.Count);
        Assert.IsNull(axes.SecondaryValue);
    }

    [TestMethod]
    public void Dropped_values_and_ignored_bounds_are_reported_once()
    {
        AxisInput log = s_axis with { Options = new AxisScaleOptions { LogBase = 10, Minimum = 50, Maximum = 20 } };
        AxisSet axes = Build(new AxisSetInput([Group(-5, 0, 70), Group(0, 700) with { IsSecondary = true }], new CategoryAxisInput(s_axis), log, null, log));
        RecordingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = new(sink);
        AxisDiagnostics.Report(reporter, null, "chart1", axes);
        List<string> messages = [];
        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            messages.Add($"{diagnostic.Code} {diagnostic.Message}");
        }

        Assert.HasCount(3, messages);
        Assert.AreEqual("PS1704 An invalid layout input of the chart was normalized: the fixed bounds of the PrimaryValue axis do not enclose a range and were treated as automatic.", messages[0]);
        Assert.AreEqual("PS1704 An invalid layout input of the chart was normalized: the fixed bounds of the SecondaryValue axis do not enclose a range and were treated as automatic.", messages[1]);
        Assert.AreEqual("PS1702 3 non-positive values on a logarithmic axis were not plotted.", messages[2]);
    }

    private static AxisGroupInput Group(params double[] values)
    {
        return new AxisGroupInput([new AxisSeriesInput(values)]);
    }

    private static AxisSet Build(AxisSetInput input)
    {
        return AxisSetBuilder.Build(input, AxisScalingParameters.Default);
    }
}
