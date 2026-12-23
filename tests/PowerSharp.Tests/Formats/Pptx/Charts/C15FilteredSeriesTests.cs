// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Model;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The series that a filter hides (T16.11.06). The form is that of a file saved by PowerPoint 16.0 build 20625.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-037")]
[Requirement("FR-CHM-045")]
public sealed class C15FilteredSeriesTests
{
    private const string Head = "<c:ext uri=\"" + ChartExtensionUris.Filtering + "\">";
    private const string Cache = "<c:formatCode>General</c:formatCode><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>7</c:v></c:pt>";
    private const string FormulaExtension = "<c:extLst>" + Head + "<c15:formulaRef><c15:sqref>Sheet1!$C$2</c15:sqref></c15:formulaRef></c:ext></c:extLst>";
    private const string Plotted = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/></c:ser>";
    private const string Unknown = "<c:ext uri=\"{1}\"><x:one/></c:ext>";

    [TestMethod]
    [DataRow("barChart", "Bar")]
    [DataRow("bar3DChart", "Bar")]
    [DataRow("lineChart", "Line")]
    [DataRow("line3DChart", "Line")]
    [DataRow("stockChart", "Line")]
    [DataRow("areaChart", "Area")]
    [DataRow("area3DChart", "Area")]
    [DataRow("pieChart", "Pie")]
    [DataRow("pie3DChart", "Pie")]
    [DataRow("doughnutChart", "Pie")]
    [DataRow("ofPieChart", "Pie")]
    [DataRow("radarChart", "Radar")]
    [DataRow("scatterChart", "Scatter")]
    [DataRow("bubbleChart", "Bubble")]
    [DataRow("surfaceChart", "Surface")]
    [DataRow("surface3DChart", "Surface")]
    public void EachKindOfGroup_ReadsAndWritesItsHiddenSeries(string group, string name)
    {
        string rest = group switch
        {
            "barChart" or "bar3DChart" => "<c:invertIfNegative val=\"0\"/>",
            "lineChart" or "stockChart" or "scatterChart" => "<c:smooth val=\"0\"/>",
            "bubbleChart" => "<c:invertIfNegative val=\"0\"/><c:bubble3D val=\"0\"/>",
            _ => string.Empty,
        };
        string extensions = Unknown + Extension(name, 1, "<c:spPr><a:ln w=\"12700\"/></c:spPr>" + rest) + Extension(name, 2, rest);
        Chart chart = Load(group, extensions);
        ChartGroup model = chart.PlotArea.Groups.Single();

        Assert.AreEqual("0", Indices(chart.Series));
        Assert.AreEqual("0", Indices(model.Series));
        Assert.AreEqual("1 2", Indices(model.FilteredSeries));
        Assert.IsTrue(model.FilteredSeries.All(static series => series.IsFiltered));
        Assert.AreEqual("<c:extLst>" + extensions + "</c:extLst>", ChartWriting.Element(ChartWriting.Write(chart), "extLst"));
    }

    [TestMethod]
    public void TheFormula_ComesFromTheExtensionOfTheReference()
    {
        // PowerPoint writes the list before the cache; the schema has it after.
        Chart chart = Load("barChart", Extension("Bar", 1, "<c:val><c:numRef>" + FormulaExtension + "<c:numCache>" + Cache + "</c:numCache></c:numRef></c:val>"));
        ChartSeries series = chart.PlotArea.Groups[0].FilteredSeries.Single();
        Assert.AreEqual(("Sheet1!$C$2", 1), (series.Values.Formula, series.Values.PointCount));

        string expected = "<c:val><c:numRef><c:numCache>" + Cache + "</c:numCache>" + FormulaExtension + "</c:numRef></c:val>";
        Assert.AreEqual(expected, ChartWriting.Element(ChartWriting.Write(chart), "val"));

        series.SetFiltered(false);
        Assert.AreEqual("0 1", Indices(chart.Series));
        string xml = ChartWriting.Write(chart);
        Assert.AreEqual("<c:val><c:numRef><c:f>Sheet1!$C$2</c:f><c:numCache>" + Cache + "</c:numCache></c:numRef></c:val>", ChartWriting.Element(xml, "val"));
        Assert.IsFalse(xml.Contains("filteredBarSeries", System.StringComparison.Ordinal));
        Assert.IsFalse(xml.Contains("formulaRef", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public void ASeriesThatIsHidden_MovesIntoAnExtension()
    {
        Chart chart = new ChartDeck
        {
            PlotArea = "<c:lineChart>" + Plotted + "<c:ser><c:idx val=\"1\"/><c:order val=\"1\"/><c:val><c:numRef><c:f>Sheet1!$C$2</c:f><c:numCache>" + Cache + "</c:numCache></c:numRef></c:val></c:ser></c:lineChart>",
        }.LoadChart();
        chart.Series[1].SetFiltered(true);

        Assert.AreEqual("0", Indices(chart.Series));
        string xml = ChartWriting.Write(chart);
        Assert.AreEqual(1, xml.Split("<c:ser>").Length - 1);
        Assert.AreEqual("<c15:ser><c:idx val=\"1\"/><c:order val=\"1\"/><c:val><c:numRef><c:numCache>" + Cache + "</c:numCache>" + FormulaExtension + "</c:numRef></c:val><c:smooth val=\"1\"/></c15:ser>", ChartWriting.Element(xml, "filteredLineSeries")["<c15:filteredLineSeries>".Length..^"</c15:filteredLineSeries>".Length]);
    }

    [TestMethod]
    public void ANewHiddenSeries_HasItsFormulaInTheExtension()
    {
        Chart chart = ChartFixtures.NewChart();
        ChartGroup group = chart.AddGroup(new BarChartGroup(false));
        _ = group.AddSeries(0, points: 1);
        group.AddSeries(1, points: 1).SetFiltered(true);

        string hidden = ChartWriting.Element(ChartWriting.Write(chart), "filteredBarSeries");
        StringAssert.Contains(hidden, "<c15:formulaRef><c15:sqref>Sheet1!$B$2:$B$9</c15:sqref></c15:formulaRef>", System.StringComparison.Ordinal);
        Assert.IsFalse(hidden.Contains("<c:f>", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public void SetFiltered_KeepsThePlace_AndCountsAsOneChange()
    {
        Chart chart = ChartFixtures.NewChartInDeck(out Presentation presentation);
        ChartGroup group = chart.AddGroup(new BarChartGroup(false));
        ChartSeries first = group.AddSeries(0);
        _ = group.AddSeries(1);
        long version = presentation.Version;
        first.SetFiltered(true);
        Assert.AreEqual("1", Indices(chart.Series));
        Assert.IsTrue(presentation.Version > version);
        version = presentation.Version;
        first.SetFiltered(true);
        Assert.AreEqual(version, presentation.Version);
        first.SetFiltered(false);
        Assert.AreEqual("0 1", Indices(chart.Series));
    }

    private static string Extension(string name, int index, string content)
    {
        return Head + "<c15:filtered" + name + "Series><c15:ser><c:idx val=\"" + index + "\"/><c:order val=\"" + index + "\"/>" + content + "</c15:ser></c15:filtered" + name + "Series></c:ext>";
    }

    private static Chart Load(string group, string extensions)
    {
        return new ChartDeck { PlotArea = "<c:" + group + " xmlns:c15=\"" + ChartExNamespaces.C15 + "\">" + Plotted + "<c:extLst>" + extensions + "</c:extLst></c:" + group + ">" }.LoadChart();
    }

    private static string Indices(System.Collections.Generic.IEnumerable<ChartSeries> series)
    {
        return string.Join(' ', series.Select(static item => item.Index));
    }
}
