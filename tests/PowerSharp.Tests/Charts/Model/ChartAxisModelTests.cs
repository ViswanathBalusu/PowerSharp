// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the axes (T16.01.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-100")]
[Requirement("FR-CHM-102")]
[Requirement("FR-CHM-103")]
[Requirement("FR-CHM-104")]
[Requirement("FR-CHM-105")]
[Requirement("FR-CHM-106")]
[Requirement("FR-CHM-107")]
[Requirement("FR-CHM-108")]
[Requirement("FR-CHM-109")]
[Requirement("FR-CHM-110")]
[Requirement("FR-CHM-112")]
public sealed class ChartAxisModelTests
{
    [TestMethod]
    public void New_HasTheDefaultsOfTheFormat()
    {
        var axis = new ChartAxis(uint.MaxValue, AxisKind.Category);

        Assert.AreEqual(new AxisScaling(), axis.Scaling);
        Assert.AreEqual((TickMark.Cross, TickMark.Cross, TickLabelPosition.NextTo), (axis.MajorTickMark, axis.MinorTickMark, axis.TickLabelPosition));
        Assert.AreEqual((AxisCrosses.AutoZero, null, null), (axis.Crosses, axis.CrossesAt, axis.CrossBetween));
        Assert.AreEqual((true, LabelAlignment.Center, 100, false, false), (axis.AutoCategoryKind, axis.LabelAlignment, axis.LabelOffset, axis.NoMultiLevelLabels, axis.IsDeleted));
        Assert.IsNull(axis.MajorUnit ?? axis.MinorUnit ?? axis.TickLabelSkip ?? axis.TickMarkSkip ?? axis.CategoryGapWidth);
        Assert.IsNull(axis.BaseTimeUnit ?? axis.MajorTimeUnit ?? axis.MinorTimeUnit);
        Assert.IsNull(axis.TickLabelRotation);
        Assert.IsNull(axis.CrossAxis);
    }

    [TestMethod]
    public void Setters_RefuseInvalidValues()
    {
        var axis = new ChartAxis(1, AxisKind.Value);
        Action[] refused =
        [
            () => axis.Scaling = new AxisScaling(LogBase: 1.9),
            () => axis.Scaling = new AxisScaling(LogBase: 1001),
            () => axis.Scaling = new AxisScaling(Minimum: 5, Maximum: 5),
            () => axis.Scaling = new AxisScaling(Minimum: double.NaN),
            () => axis.MajorUnit = 0,
            () => axis.MinorUnit = double.PositiveInfinity,
            () => axis.LabelOffset = 1001,
            () => axis.LabelOffset = -1,
            () => axis.TickLabelSkip = 0,
            () => axis.TickMarkSkip = 0,
            () => axis.CrossesAt = double.NaN,
            () => axis.TickLabelRotation = Angle.FromDegrees(90.5),
            () => axis.TickLabelRotation = Angle.FromDegrees(-91),
            () => axis.Position = (AxisPosition)9,
            () => _ = new DisplayUnits(0d, showLabel: false),
            () => _ = new DisplayUnits((BuiltInDisplayUnit)99, showLabel: false),
        ];
        foreach (Action set in refused)
        {
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(set);
        }

        axis.Scaling = new AxisScaling(AxisOrientation.MaxMin, -1, 5, 2);
        axis.Scaling = new AxisScaling(LogBase: 1000);
        axis.TickLabelRotation = Angle.FromDegrees(-90);
        Assert.AreEqual(Angle.FromDegrees(-90), axis.TextFormat.Body.Rotation);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => axis.Scaling = null!);
    }

    [TestMethod]
    public void Crossing_IsOneOrTheOther()
    {
        Chart chart = NewChartInDeck(out Presentation presentation);
        ChartAxis axis = chart.AddAxis(1, AxisKind.Value, 2);
        long version = presentation.Version;

        axis.CrossesAt = 12;
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(AxisCrosses.Value, axis.Crosses);

        axis.Crosses = AxisCrosses.Maximum;
        Assert.AreEqual(version + 2, presentation.Version);
        Assert.IsNull(axis.CrossesAt);

        axis.CrossesAt = 3;
        axis.CrossesAt = null;
        Assert.AreEqual(AxisCrosses.AutoZero, axis.Crosses);
    }

    [TestMethod]
    public void CategoryKind_KeepsWhatTheOtherKindUses()
    {
        var axis = new ChartAxis(1, AxisKind.Category) { NoMultiLevelLabels = true, TickLabelSkip = 3, LabelOffset = 50 };

        axis.SetCategoryKind(AxisKind.Date);
        axis.BaseTimeUnit = TimeUnit.Months;
        axis.SetCategoryKind(AxisKind.Category);

        Assert.AreEqual((AxisKind.Category, true, 3, 50, TimeUnit.Months), (axis.Kind, axis.NoMultiLevelLabels, axis.TickLabelSkip, axis.LabelOffset, axis.BaseTimeUnit));
        _ = Assert.ThrowsExactly<ArgumentException>(() => axis.SetCategoryKind(AxisKind.Value));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => new ChartAxis(2, AxisKind.Value).SetCategoryKind(AxisKind.Date));
    }

    [TestMethod]
    public void Gridlines_ComeWithoutAFormat()
    {
        var axis = new ChartAxis(1, AxisKind.Value);

        axis.SetGridlines(major: true, minor: false);
        ChartLines major = axis.MajorGridlines!;
        Assert.IsFalse(major.Format.IsDeclared);
        Assert.IsNull(axis.MinorGridlines);
        axis.SetGridlines(major: true, minor: true);
        Assert.AreSame(major, axis.MajorGridlines);
        axis.SetGridlines(major: false, minor: true);

        Assert.IsNull(axis.MajorGridlines);
        Assert.IsNotNull(axis.MinorGridlines);
    }

    [TestMethod]
    public void DisplayUnits_AreForValueAxes()
    {
        var axis = new ChartAxis(1, AxisKind.Value) { DisplayUnits = new DisplayUnits(2.5, showLabel: true) };
        Assert.AreEqual((null, 2.5, true), (axis.DisplayUnits.BuiltIn, axis.DisplayUnits.Custom, axis.DisplayUnits.ShowLabel));
        axis.DisplayUnits.ShowLabel = false;
        Assert.IsNull(axis.DisplayUnits.Label);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => new ChartAxis(2, AxisKind.Category).DisplayUnits = new DisplayUnits(BuiltInDisplayUnit.Millions, showLabel: true));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => new ChartAxis(3, AxisKind.Value).DisplayUnits = axis.DisplayUnits);
    }

    [TestMethod]
    public void ExtendedMembers_AreForExtendedCharts()
    {
        ChartAxis classic = NewChart().AddAxis(1, AxisKind.Category, 2);
        ChartAxis extended = NewChart(ChartKind.Extended).AddAxis(1, AxisKind.Category, 2);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => classic.IsHidden = true);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => classic.CategoryGapWidth = 10);
        extended.IsHidden = true;
        extended.CategoryGapWidth = 10;

        Assert.AreEqual((true, 10), (extended.IsHidden, extended.CategoryGapWidth));
    }

    [TestMethod]
    public void Title_IsLikeThatOfTheChart()
    {
        ChartAxis axis = NewChart().AddAxis(1, AxisKind.Value, 2);
        ChartTitle title = axis.SetTitle("EUR");
        Assert.AreEqual("EUR", title.GetEffectiveText());
        title.SetAutomatic();
        Assert.AreEqual(string.Empty, title.GetEffectiveText());
        axis.RemoveTitle();
        Assert.IsNull(axis.Title);
    }
}
