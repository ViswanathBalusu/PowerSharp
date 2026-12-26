// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Diffing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diff;

/// <summary>The changes of two matched charts (T40.40.01, FR-ENH-001, FR-ENH-010): each test edits a copy of one deck and expects the property paths of the edit, and no others.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-001")]
[Requirement("FR-ENH-010")]
public sealed class ChartDetectorTests
{
    private static readonly Rect2D s_box = new(new Length(100), new Length(200), new Length(3_000_000), new Length(2_000_000));
    private static readonly double?[] s_two = [1, 2, 3, 4];

    private static readonly NewChartData s_data = new(["Q1", "Q2", "Q3", "Q4"], [new NewChartSeries("North", [10, 20, 30, 40]), new NewChartSeries("South", s_two)]);

    [TestMethod]
    public void SameChart_HasNoChange()
    {
        foreach (ChartType type in (ChartType[])[ChartType.ClusteredColumn, ChartType.ScatterWithMarkers, ChartType.Bubble, ChartType.Pie, ChartType.Treemap, ChartType.VolumeHighLowClose])
        {
            Assert.AreEqual(string.Empty, Paths(Compare(type, null, static _ => { })), type.ToString());
        }
    }

    [TestMethod]
    public void ChangedValue_IsNamedByItsPoint()
    {
        List<DiffChange> changes = Compare(static chart => chart.Series[1].SetValues([1, 2.5, 3, 4]));

        DiffChange change = changes.Single();
        Assert.AreEqual("chart/series:1/point:1", change.PropertyPath);
        Assert.AreEqual((DiffChangeKind.Changed, DiffElementKind.Chart), (change.Kind, change.ElementKind));
        Assert.AreEqual((2d, 2.5), (change.BeforeValue!.Value.GetDouble(), change.AfterValue!.Value.GetDouble()));
    }

    [TestMethod]
    public void Path_BehindTheRefOfTheFrame_LeadsToThePoint()
    {
        using Presentation before = Deck(ChartType.ClusteredColumn, s_data);
        using Presentation after = Copy(before);
        ChartOf(after).Series[1].SetValues([1, 2, 3, 9]);

        DiffChange change = Presentation.Diff(before, after).Changes.Single();

        var reference = ElementRef.Parse(change.AfterRef + "/" + change.PropertyPath);
        Assert.IsTrue(RefResolver.Default.TryResolve(after, reference, out object? node, out _));
        var point = (ChartDataPoint)node!;
        Assert.AreEqual(("South", 9d), (point.Series.GetEffectiveName(), point.Value.Number));
    }

    [TestMethod]
    public void ClearedValue_IsNull()
    {
        DiffChange change = Compare(static chart => chart.Series[0].SetValues([10, null, 30, 40])).Single();

        Assert.AreEqual("chart/series:0/point:1", change.PropertyPath);
        Assert.AreEqual("null", change.AfterValue!.Value.GetRawText());
    }

    [TestMethod]
    public void ManyChangedValues_AreOneChange()
    {
        double?[] values = [.. Enumerable.Range(0, 40).Select(static value => (double?)value)];
        var data = new NewChartData([.. values.Select(static value => value!.Value.ToString(CultureInfo.InvariantCulture))], [new NewChartSeries("North", values)]);

        List<DiffChange> few = Compare(ChartType.Line, data, chart => chart.Series[0].SetValues([.. values.Select(static (value, index) => index < ChartDetector.MaxPointChanges ? value + 1 : value)]));
        List<DiffChange> many = Compare(ChartType.Line, data, chart => chart.Series[0].SetValues([.. values.Select(static value => value + 1)]));

        Assert.HasCount(ChartDetector.MaxPointChanges, few);
        Assert.AreEqual("chart/series:0/values", Paths(many));
        Assert.AreEqual(40, many[0].AfterValue!.Value.GetArrayLength());
    }

    [TestMethod]
    public void AddedSeries_IsNamed_AndTheOthersStayAsTheyAre()
    {
        DiffChange added = Compare(static chart => _ = chart.Data.InsertSeries(1, "East", [5, 6, 7, 8])).Single();
        List<DiffChange> removal = Compare(static chart => chart.Data.RemoveSeries(chart.Series[0]));

        // A chart with one series has its name as the title.
        Assert.AreEqual("chart/title chart/series:0", Paths(removal));
        Assert.AreEqual("South", removal[0].AfterValue!.Value.GetString());
        DiffChange removed = removal[1];

        Assert.AreEqual("chart/series:1", added.PropertyPath);
        Assert.AreEqual("null", added.BeforeValue!.Value.GetRawText());
        Assert.AreEqual("{\"name\":\"East\",\"type\":\"ClusteredColumn\",\"values\":[5,6,7,8]}", added.AfterValue!.Value.GetRawText());
        Assert.AreEqual("chart/series:0", removed.PropertyPath);
        Assert.AreEqual("North", removed.BeforeValue!.Value.GetProperty("name").GetString());
        Assert.AreEqual("null", removed.AfterValue!.Value.GetRawText());
    }

    [TestMethod]
    public void RenamedSeries_IsNotAnotherOne()
    {
        List<DiffChange> changes = Compare(static chart => chart.Series[1].SetName("West"));

        Assert.AreEqual("chart/series:1/name", Paths(changes));
        Assert.AreEqual(("South", "West"), (changes[0].BeforeValue!.Value.GetString(), changes[0].AfterValue!.Value.GetString()));
        Assert.AreEqual(string.Empty, Paths(Compare(ChartType.ClusteredColumn, s_data, static chart => chart.Series[1].SetName("SOUTH"), DiffOptions.Default with { CaseSensitive = false })));
        Assert.AreEqual("chart/series:1/name chart/series:1/point:0", Paths(Compare(static chart =>
        {
            chart.Series[1].SetName("West");
            chart.Series[1].SetValues([9, 2, 3, 4]);
        })));
    }

    [TestMethod]
    public void RenamedCategory_IsReportedOnce()
    {
        List<DiffChange> changes = Compare(static chart => chart.Data.Categories.Set(["Q1", "Q2", "Third", "Q4"]));

        Assert.AreEqual("chart/categories", Paths(changes));
        Assert.AreEqual("[\"Q1\",\"Q2\",\"Third\",\"Q4\"]", changes[0].AfterValue!.Value.GetRawText());
    }

    [TestMethod]
    public void ChangedType_SaysTypeAndFamily_AndNotTheTypeOfEachSeries()
    {
        DiffOptions plain = DiffOptions.Default with { IncludeFormatting = false };

        List<DiffChange> line = Compare(ChartType.ClusteredColumn, s_data, static chart => _ = chart.SetType(ChartType.Line), plain);
        List<DiffChange> stacked = Compare(ChartType.ClusteredColumn, s_data, static chart => _ = chart.SetType(ChartType.StackedColumn), plain);
        List<DiffChange> combined = Compare(ChartType.ClusteredColumn, s_data, static chart => chart.Series[1].SetType(ChartType.Line, AxisGroup.Secondary), plain);

        Assert.AreEqual("chart/type chart/family", Paths(line));
        Assert.AreEqual(("ClusteredColumn", "Line"), (line[0].BeforeValue!.Value.GetString(), line[0].AfterValue!.Value.GetString()));
        Assert.AreEqual("chart/type", Paths(stacked));
        Assert.AreEqual("chart/type chart/family chart/axis:secondaryValue/visible chart/series:1/type chart/series:1/axisGroup", Paths(combined).Replace("chart/series:0/type ", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    public void TitleLegendAndAxes_HaveTheirSteps()
    {
        List<DiffChange> changes = Compare(static chart =>
        {
            chart.SetTitle("Sales");
            chart.HideLegend();
            ChartAxis value = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
            _ = value.SetTitle("Units");
            value.Scaling = value.Scaling with { Maximum = 100, Orientation = AxisOrientation.MaxMin };
            value.MajorUnit = 25;
            chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)!.IsDeleted = true;
        });

        Assert.AreEqual(
            "chart/title chart/legend chart/axis:category/visible chart/axis:value/title chart/axis:value/max chart/axis:value/reversed chart/axis:value/majorUnit", Paths(changes));
        Assert.AreEqual(100, changes[4].AfterValue!.Value.GetDouble());
        Assert.AreEqual("null", changes[4].BeforeValue!.Value.GetRawText());
    }

    [TestMethod]
    public void ScatterAndBubbles_NameTheDimension()
    {
        List<DiffChange> x = Compare(ChartType.ScatterWithMarkers, null, static chart => chart.Series[0].SetXValues(With(chart.Series[0].XValues, 2, 99)));
        List<DiffChange> size = Compare(ChartType.Bubble, null, static chart => chart.Series[0].SetBubbleSizes(With(chart.Series[0].BubbleSizes!, 1, 99)));

        Assert.Contains("chart/series:0/point:2/x", Paths(x));
        Assert.Contains("chart/series:0/point:1/bubbleSize", Paths(size));
    }

    [TestMethod]
    public void FormattingOnly_FollowsTheOption()
    {
        static void Edit(Chart chart)
        {
            chart.Series[0].Format.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
            chart.Series[1].GetOrCreatePointFormat(2).Format.Fill = new SolidFill(ColorSpec.FromSrgb(0, 255, 0));
            chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.MajorTickMark = TickMark.Outside;
            chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.NumberFormat = new AxisNumberFormat("0.0", SourceLinked: false);
            chart.TextFormat.DefaultRun.Bold = true;
            chart.Series[1].GetOrCreateDataLabels().ShowValue = true;
        }

        List<DiffChange> changes = Compare(Edit);

        Assert.AreEqual(
            "chart/axis:value/numberFormat chart/axis:value/majorTickMark chart/text chart/series:0/fill chart/series:1/dataLabels chart/series:1/point:2/fill", Paths(changes));
        Assert.AreEqual("value", changes[4].AfterValue!.Value.GetString());
        Assert.AreEqual(string.Empty, Paths(Compare(ChartType.ClusteredColumn, s_data, Edit, DiffOptions.Default with { IncludeFormatting = false })));
    }

    private static List<DiffChange> Compare(Action<Chart> edit)
    {
        return Compare(ChartType.ClusteredColumn, s_data, edit);
    }

    private static List<DiffChange> Compare(ChartType type, NewChartData? data, Action<Chart> edit, DiffOptions? options = null)
    {
        using Presentation before = Deck(type, data);
        using Presentation after = Copy(before);
        edit(ChartOf(after));
        var changes = new List<DiffChange>();
        new ChartDetector().Detect((ChartFrame)before.Slides[0].Shapes.Shapes[0], (ChartFrame)after.Slides[0].Shapes.Shapes[0], options ?? DiffOptions.Default, changes);
        return changes;
    }

    private static double?[] With(ChartValues values, int point, double number)
    {
        return [.. Enumerable.Range(0, values.PointCount).Select(index => (double?)(index == point ? number : values[index].Number))];
    }

    private static string Paths(List<DiffChange> changes)
    {
        return string.Join(' ', changes.Select(static change => change.PropertyPath));
    }

    private static Chart ChartOf(Presentation presentation)
    {
        return ((ChartFrame)presentation.Slides[0].Shapes.Shapes[0]).Chart;
    }

    private static Presentation Deck(ChartType type, NewChartData? data)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[6]).Shapes.Shapes.AddChart(type, s_box, data);

        // Both decks of a pair were read from a file.
        return Copy(presentation);
    }

    private static Presentation Copy(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return Presentation.Load(stream.ToArray());
    }
}
