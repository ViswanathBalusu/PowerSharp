// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the data labels (T16.01.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-140")]
[Requirement("FR-CHM-141")]
[Requirement("FR-CHM-142")]
[Requirement("FR-CHM-143")]
[Requirement("FR-CHM-144")]
public sealed class DataLabelModelTests
{
    [TestMethod]
    public void Flags_AreInheritedUntilTheyAreDeclared()
    {
        ChartSeries series = NewChart().AddGroup(new PieChartGroup(is3D: false)).AddSeries(0);
        Assert.IsNull(series.DataLabels);
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        Assert.AreSame(labels, series.GetOrCreateDataLabels());
        Assert.IsNull(labels.ShowValue ?? labels.ShowPercentage ?? labels.ShowLegendKey ?? labels.ShowValueFromCells ?? labels.ShowLeaderLines);

        labels.ShowValue = false;

        Assert.IsFalse(labels.ShowValue);
        labels.ShowValue = null;
        Assert.IsNull(labels.ShowValue);
        series.RemoveDataLabels();
        Assert.IsNull(series.DataLabels);
    }

    [TestMethod]
    public void DeletedSeriesLevel_KeepsThePointWithALabel()
    {
        ChartSeries series = NewChart().AddGroup(new BarChartGroup(is3D: false)).AddSeries(0, points: 3);
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        labels.IsDeleted = true;
        DataLabel label = series.Points[1].GetOrCreateLabel();

        Assert.AreSame(label, Assert.ContainsSingle(labels.Labels));
        Assert.IsFalse(label.IsDeleted);
        Assert.AreSame(label, series.Points[1].Label);
        Assert.IsNull(series.Points[0].Label);
        labels.ClearLabel(1);
        Assert.IsEmpty(labels.Labels);
    }

    [TestMethod]
    public void Position_IsOneOfTheKind()
    {
        BarChartGroup group = NewChart().AddGroup(new BarChartGroup(is3D: false));
        DataLabelSettings labels = group.AddSeries(0).GetOrCreateDataLabels();
        labels.Position = DataLabelPosition.OutsideEnd;
        Assert.Contains("OutsideEnd", Assert.ThrowsExactly<ArgumentException>(() => labels.Position = DataLabelPosition.Top).Message);
        group.Grouping = BarGrouping.Stacked;
        _ = Assert.ThrowsExactly<ArgumentException>(() => labels.GetOrCreateLabel(0).Position = DataLabelPosition.OutsideEnd);
        Assert.AreEqual(DataLabelPosition.OutsideEnd, labels.Position);
        labels.Position = null;

        DataLabelSettings area = NewChart().AddGroup(new AreaChartGroup(is3D: false)).GetOrCreateDataLabels();
        _ = Assert.ThrowsExactly<ArgumentException>(() => area.Position = DataLabelPosition.Center);
        area.LoadPosition(DataLabelPosition.Center);
        Assert.AreEqual(DataLabelPosition.Center, area.Position);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => area.GetOrCreateLabel(0));
    }

    [TestMethod]
    public void LabelText_ReplacesTheAutomaticOne()
    {
        DataLabel label = NewChart().AddGroup(new PieChartGroup(is3D: false)).AddSeries(0).GetOrCreateDataLabels().GetOrCreateLabel(0);
        var body = new TextBody();
        body.SetText("Best");

        label.SetText(body);

        Assert.AreEqual("Best", label.Text!.PlainText);
        label.ClearText();
        Assert.IsNull(label.Text);
        _ = Assert.ThrowsExactly<ArgumentException>(() => label.Layout = new ManualLayout(LayoutTarget.Inner));
    }
}
