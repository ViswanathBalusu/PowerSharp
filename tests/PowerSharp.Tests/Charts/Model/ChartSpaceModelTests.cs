// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the chart space, the frame and the change flag (T16.01.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-001")]
[Requirement("FR-CHM-003")]
[Requirement("FR-CHM-004")]
[Requirement("FR-CHM-005")]
[Requirement("FR-CHM-006")]
[Requirement("FR-CHM-007")]
[Requirement("IR-CHM-001")]
public sealed class ChartSpaceModelTests
{
    [TestMethod]
    public void New_HasTheReaderDefaults()
    {
        Chart chart = NewChart();

        Assert.IsTrue(chart.RoundedCorners);
        Assert.IsTrue(chart.PlotVisibleOnly);
        Assert.AreEqual(BlanksDisplay.Gap, chart.DisplayBlanksAs);
        Assert.AreEqual(2, chart.Style.Number);
        Assert.IsFalse(chart.Date1904);
        Assert.IsFalse(chart.AutoTitleDeleted);
        Assert.IsFalse(chart.ShowDataLabelsOverMaximum);
        Assert.IsNull(chart.DisplayNotAvailableAsBlank);
        Assert.IsNull(chart.EditingLanguage);
        Assert.IsNull(chart.Protection);
        Assert.IsNull(chart.Title);
        Assert.IsNull(chart.Legend);
        Assert.IsNull(chart.ColorMapOverride);
        Assert.IsFalse(chart.Format.IsDeclared);
        Assert.AreEqual(ChartType.Unknown, chart.Type);
        Assert.AreEqual(ShapeKind.Chart, chart.Frame.Kind);
        Assert.AreSame(chart, chart.Frame.Chart);
        Assert.AreSame(chart, chart.PlotArea.Chart);
    }

    [TestMethod]
    public void Frame_ReadsItsChartOnceAndWithoutAChange()
    {
        int reads = 0;
        var frame = new ChartFrame("u", ChartKind.Classic, () =>
        {
            reads++;
            return new Chart();
        });
        Assert.IsNull(frame.ChartIfRead);
        _ = NewChartInDeck(out Presentation presentation);
        presentation.Slides[0].Shapes.Shapes.Add(frame);
        long version = presentation.Version;

        Chart chart = frame.Chart;
        Assert.AreSame(chart, frame.Chart);

        Assert.AreEqual(1, reads);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(frame.Chart.IsChanged);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(48)]
    public void Style_AcceptsItsRange(int number)
    {
        Assert.AreEqual(number, new ChartStyle(number).Number);
        Assert.IsTrue(ChartStyle.TryFromFile(number + 100, isOffice2010: true, out ChartStyle style));
        Assert.AreEqual(number, style.Number);
        Assert.IsTrue(ChartStyle.TryFromFile(number, isOffice2010: false, out style));
        Assert.AreEqual(number, style.Number);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(49)]
    public void Style_OutOfRange_IsRefusedAndReadsAsTwo(int number)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ChartStyle(number));
        Assert.IsFalse(ChartStyle.TryFromFile(number, isOffice2010: false, out ChartStyle style));
        Assert.AreEqual(2, style.Number);
        Assert.IsFalse(ChartStyle.TryFromFile(int.MinValue, isOffice2010: true, out style));
        Assert.AreEqual(2, style.Number);
    }

    [TestMethod]
    public void Style_KeepsTheTokenOfTheFileUntilItIsSet()
    {
        Chart chart = NewChart();
        chart.LoadStyleToken("150");
        Assert.AreEqual(ChartStyle.Default, chart.Style);
        Assert.AreEqual("150", chart.StyleToken);

        chart.Style = ChartStyle.Default;

        Assert.IsNull(chart.StyleToken);
    }

    [TestMethod]
    public void EditingLanguage_IsCheckedOnlyWhenItIsSet()
    {
        Chart chart = NewChart();
        chart.LoadEditingLanguage("not a language");
        Assert.AreEqual("not a language", chart.EditingLanguage);

        _ = Assert.ThrowsExactly<ArgumentException>(() => chart.EditingLanguage = "not a language");
        chart.EditingLanguage = "de-AT";

        Assert.AreEqual("de-AT", chart.EditingLanguage);
    }

    [TestMethod]
    public void Setters_AreOneChangeEach()
    {
        Chart chart = NewChartInDeck(out Presentation presentation);
        ChartTitle title = chart.SetTitle("Sales");
        Action[] changes =
        [
            () => chart.Date1904 = true,
            () => chart.RoundedCorners = false,
            () => chart.Style = new ChartStyle(10),
            () => chart.Protection = new ChartProtection(Data: true),
            () => chart.ColorMapOverride = new ColorMap(),
            () => chart.SetTitle("Revenue"),
            () => title.Text!.Rich!.Paragraphs[0].AppendRun("!"),
            () => chart.ShowLegend(),
            () => chart.Legend!.HideEntry(2),
            () => chart.Format.Fill = Fill.None,
            () => chart.TextFormat.DefaultRun.Bold = true,
            chart.RemoveTitle,
        ];
        foreach (Action change in changes)
        {
            long version = presentation.Version;
            chart.MarkLoaded();
            change();
            Assert.AreEqual(version + 1, presentation.Version);
            Assert.IsTrue(chart.IsChanged);
        }

        long last = presentation.Version;
        chart.MarkLoaded();
        chart.Date1904 = true;
        _ = chart.ShowLegend();
        Assert.AreEqual(last, presentation.Version);
        Assert.IsFalse(chart.IsChanged);
    }

    [TestMethod]
    public void Protection_IsNotEnforced()
    {
        Chart chart = NewChart();
        chart.Protection = new ChartProtection(true, true, true, true, true);

        chart.Date1904 = true;

        Assert.IsTrue(chart.Date1904);
    }

    [TestMethod]
    public void Rollback_PutsValueAndChangeFlagBack()
    {
        Chart chart = NewChartInDeck(out Presentation presentation);
        BarChartGroup group = chart.AddGroup(new BarChartGroup(is3D: false));
        ChartSeries series = group.AddSeries(0);
        chart.MarkLoaded();

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            chart.Date1904 = true;
            series.GetOrCreatePointFormat(3).Format.Fill = Fill.None;
            _ = group.SeriesList.DetachItem(series);
            Assert.IsTrue(chart.IsChanged);
            transaction.Rollback();
        }

        Assert.IsFalse(chart.Date1904);
        Assert.IsFalse(chart.IsChanged);
        Assert.AreSame(series, Assert.ContainsSingle(group.Series));
        Assert.IsEmpty(series.PointFormats);
    }

    [TestMethod]
    public void ThemeOverrideAndPivot_AreHeld()
    {
        Chart chart = NewChart();
        chart.LoadThemeOverride(new ThemeOverride { Colors = new ColorScheme() });
        chart.IsPivotChart = true;

        Assert.IsNotNull(chart.ThemeOverride!.Colors);
        Assert.IsTrue(chart.IsPivotChart);
    }

    [TestMethod]
    public void DetachedElement_HasNoChart()
    {
        Chart chart = NewChart();
        Legend legend = chart.ShowLegend();
        chart.HideLegend();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => legend.Chart);
        Assert.IsEmpty(legend.GetEntries());
    }

    [TestMethod]
    public void Clone_IsEqualAndIndependent()
    {
        Chart chart = NewChart();
        chart.Style = new ChartStyle(7);
        _ = chart.SetTitle("Sales");
        chart.ShowLegend(LegendPosition.Top).HideEntry(1);
        chart.ColorMapOverride = new ColorMap();
        chart.LoadThemeOverride(new ThemeOverride { Colors = new ColorScheme() });
        chart.View3D.RotationX = 15;
        chart.Floor.Thickness = 3;
        chart.TextFormat.DefaultRun.Bold = true;
        LineChartGroup group = chart.AddGroup(new LineChartGroup(is3D: false), 1, 2);
        _ = chart.AddAxis(1, AxisKind.Category, 2);
        ChartAxis axis = chart.AddAxis(2, AxisKind.Value, 1, AxisPosition.Left);
        axis.SetGridlines(true, false);
        axis.DisplayUnits = new DisplayUnits(BuiltInDisplayUnit.Millions, showLabel: true);
        _ = axis.SetTitle("EUR");
        _ = group.ShowUpDownBars();
        ChartSeries series = group.AddSeries(0, name: "North", points: 3);
        _ = series.AddTrendline(TrendlineType.Linear).GetOrCreateLabel();
        series.SetErrorBars(ErrorBarDirection.Y, ErrorBarValueType.Custom, 0).SetCustomValues([1, null], null);
        series.GetOrCreateMarker().Symbol = MarkerSymbol.Star;
        series.GetOrCreatePointFormat(1).Format.Fill = Fill.None;
        series.GetOrCreateDataLabels().GetOrCreateLabel(2).ShowValue = true;

        Chart copy = new ChartCloner().Clone(chart);

        Assert.AreEqual(7, copy.Style.Number);
        Assert.AreEqual("Sales", copy.Title!.Text!.PlainText);
        Assert.AreEqual(LegendPosition.Top, copy.Legend!.Position);
        Assert.AreEqual(1, Assert.ContainsSingle(copy.Legend.Overrides).Index);
        Assert.AreEqual(15, copy.View3D.RotationX);
        Assert.AreEqual(3, copy.Floor.Thickness);
        Assert.IsTrue(copy.TextFormat.DefaultRun.Bold);
        Assert.IsNotNull(copy.ColorMapOverride);
        Assert.IsNotNull(copy.ThemeOverride!.Colors);
        ChartAxis copiedAxis = copy.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
        Assert.IsNotNull(copiedAxis.MajorGridlines);
        Assert.AreEqual(BuiltInDisplayUnit.Millions, copiedAxis.DisplayUnits!.BuiltIn);
        Assert.IsNotNull(copiedAxis.DisplayUnits.Label);
        Assert.AreEqual("EUR", copiedAxis.Title!.GetEffectiveText());
        ChartSeries copied = Assert.ContainsSingle(copy.Series);
        Assert.AreEqual("North", copied.GetEffectiveName());
        Assert.AreEqual(3, copied.PointCount);
        Assert.IsNotNull(Assert.ContainsSingle(copied.Trendlines).Label);
        Assert.AreEqual(1, copied.Points[0].ErrorPlus(ErrorBarDirection.Y)!.Value.Number);
        Assert.AreEqual(MarkerSymbol.Star, copied.Marker!.Symbol);
        Assert.AreEqual(1, Assert.ContainsSingle(copied.PointFormats).Index);
        Assert.AreEqual(true, Assert.ContainsSingle(copied.DataLabels!.Labels).ShowValue);
        Assert.IsNotNull(((LineChartGroup)copied.Group).UpDownBars);

        copied.Marker.Symbol = MarkerSymbol.Dot;
        Assert.AreEqual(MarkerSymbol.Star, series.Marker!.Symbol);
    }
}
