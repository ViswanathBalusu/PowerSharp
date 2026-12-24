// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>The register of rendering defaults says what the code does (T17.30.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-CHR-038")]
[Requirement("FR-CHR-191")]
public sealed class RenderingDefaultsRegisterTests
{
    private const string Series = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>";
    private static readonly string[] s_evidence = ["measured", "observed", "estimate", "code"];
    private const string AxisIds = "<c:axId val=\"1\"/><c:axId val=\"2\"/>";
    private const string Axes = "<c:catAx><c:axId val=\"1\"/><c:scaling/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/></c:catAx><c:valAx><c:axId val=\"2\"/><c:scaling/><c:axPos val=\"l\"/><c:crossAx val=\"1\"/></c:valAx>";
    private const string Bars = "<c:barChart><c:barDir val=\"col\"/>" + Series + "<c:pictureOptions/><c:dLbls/><c:trendline><c:trendlineType val=\"poly\"/></c:trendline><c:errBars><c:errBarType val=\"both\"/><c:errValType val=\"fixedVal\"/></c:errBars></c:ser>" + AxisIds + "</c:barChart>" + Axes + "<c:dTable/>";

    private static readonly string s_root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
    private static readonly Dictionary<string, string> s_charts = new(StringComparer.Ordinal)
    {
        ["bar"] = "<c:chart><c:title/><c:plotArea><c:layout><c:manualLayout><c:x val=\"0.1\"/></c:manualLayout></c:layout>" + Bars + "</c:plotArea><c:legend/></c:chart>",
        ["bar3D"] = Chart("<c:bar3DChart><c:barDir val=\"col\"/>" + Series + "</c:ser>" + AxisIds + "</c:bar3DChart>" + Axes),
        ["line"] = Chart("<c:lineChart>" + Series + "</c:ser>" + AxisIds + "</c:lineChart>" + Axes),
        ["pie"] = Chart("<c:pieChart>" + Series + "</c:ser></c:pieChart>"),
        ["doughnut"] = Chart("<c:doughnutChart>" + Series + "</c:ser></c:doughnutChart>"),
        ["ofPie"] = Chart("<c:ofPieChart><c:ofPieType val=\"pie\"/>" + Series + "</c:ser></c:ofPieChart>"),
        ["bubble"] = Chart("<c:bubbleChart>" + Series + "</c:ser>" + AxisIds + "</c:bubbleChart>" + Axes.Replace("catAx", "valAx", StringComparison.Ordinal)),
        ["surface"] = Chart("<c:surfaceChart>" + Series + "</c:ser>" + AxisIds + "</c:surfaceChart>" + Axes),
    };

    // Where the model has the value of each element, by owner and element.
    private static readonly Dictionary<string, (string Chart, Func<Chart, object?> Read)> s_values = new(StringComparer.Ordinal)
    {
        ["chart space c:date1904"] = ("bar", static chart => chart.Date1904),
        ["chart space c:roundedCorners"] = ("bar", static chart => chart.RoundedCorners),
        ["chart c:autoTitleDeleted"] = ("pie", static chart => chart.AutoTitleDeleted),
        ["chart c:plotVisOnly"] = ("bar", static chart => chart.PlotVisibleOnly),
        ["chart c:dispBlanksAs"] = ("bar", static chart => chart.DisplayBlanksAs),
        ["chart c:showDLblsOverMax"] = ("bar", static chart => chart.ShowDataLabelsOverMaximum),
        ["group c:varyColors"] = ("bar", static chart => chart.PlotArea.Groups[0].VariesColors),
        ["line group c:marker"] = ("line", static chart => Group<LineChartGroup>(chart).ShowMarkers),
        ["line series c:smooth"] = ("line", static chart => chart.Series[0].Smooth),
        ["bar series c:invertIfNegative"] = ("bar", static chart => chart.Series[0].InvertIfNegative),
        ["bubble series c:invertIfNegative"] = ("bubble", static chart => chart.Series[0].InvertIfNegative),
        ["bubble series c:bubble3D"] = ("bubble", static chart => chart.Series[0].Bubble3D),
        ["bubble group c:bubble3D"] = ("bubble", static chart => Group<BubbleChartGroup>(chart).Bubble3D),
        ["bubble group c:showNegBubbles"] = ("bubble", static chart => Group<BubbleChartGroup>(chart).ShowNegativeBubbles),
        ["bubble group c:bubbleScale"] = ("bubble", static chart => Group<BubbleChartGroup>(chart).BubbleScale),
        ["bubble group c:sizeRepresents"] = ("bubble", static chart => Group<BubbleChartGroup>(chart).SizeRepresents),
        ["surface group c:wireframe"] = ("surface", static chart => Group<SurfaceChartGroup>(chart).Wireframe),
        ["bar group c:grouping"] = ("bar", static chart => Group<BarChartGroup>(chart).Grouping),
        ["line group c:grouping"] = ("line", static chart => Group<LineChartGroup>(chart).Grouping),
        ["bar group c:gapWidth"] = ("bar", static chart => Group<BarChartGroup>(chart).GapWidth),
        ["bar group c:overlap"] = ("bar", static chart => Group<BarChartGroup>(chart).Overlap),
        ["3D bar group c:gapDepth"] = ("bar3D", static chart => Group<BarChartGroup>(chart).GapDepth),
        ["3D bar group c:shape"] = ("bar3D", static chart => Group<BarChartGroup>(chart).Shape),
        ["doughnut group c:holeSize"] = ("doughnut", static chart => Group<DoughnutChartGroup>(chart).HoleSize),
        ["pie group c:firstSliceAng"] = ("pie", static chart => Group<PieChartGroup>(chart).FirstSliceAngle),
        ["of-pie group c:gapWidth"] = ("ofPie", static chart => Group<OfPieChartGroup>(chart).GapWidth),
        ["of-pie group c:secondPieSize"] = ("ofPie", static chart => Group<OfPieChartGroup>(chart).SecondPieSize),
        ["of-pie group c:splitType"] = ("ofPie", static chart => Group<OfPieChartGroup>(chart).SplitType),
        ["axis c:delete"] = ("bar", static chart => Axis(chart).IsDeleted),
        ["category axis c:auto"] = ("bar", static chart => Axis(chart).AutoCategoryKind),
        ["category axis c:noMultiLvlLbl"] = ("bar", static chart => Axis(chart).NoMultiLevelLabels),
        ["category axis c:lblOffset"] = ("bar", static chart => Axis(chart).LabelOffset),
        ["category axis c:lblAlgn"] = ("bar", static chart => Axis(chart).LabelAlignment),
        ["axis c:majorTickMark"] = ("bar", static chart => Axis(chart).MajorTickMark),
        ["axis c:minorTickMark"] = ("bar", static chart => Axis(chart).MinorTickMark),
        ["axis c:tickLblPos"] = ("bar", static chart => Axis(chart).TickLabelPosition),
        ["axis c:crosses"] = ("bar", static chart => Axis(chart).Crosses),
        ["axis c:orientation"] = ("bar", static chart => Axis(chart).Scaling.Orientation),
        ["title c:overlay"] = ("bar", static chart => chart.Title!.Overlay),
        ["legend c:overlay"] = ("bar", static chart => chart.Legend!.Overlay),
        ["legend c:legendPos"] = ("bar", static chart => chart.Legend!.Position),
        ["data labels c:showVal"] = ("bar", static chart => chart.Series[0].DataLabels!.ShowValue),
        ["data labels c:showCatName"] = ("bar", static chart => chart.Series[0].DataLabels!.ShowCategoryName),
        ["data labels c:showSerName"] = ("bar", static chart => chart.Series[0].DataLabels!.ShowSeriesName),
        ["data labels c:showLegendKey"] = ("bar", static chart => chart.Series[0].DataLabels!.ShowLegendKey),
        ["data labels c:showPercent"] = ("bar", static chart => chart.Series[0].DataLabels!.ShowPercentage),
        ["data labels c:showBubbleSize"] = ("bar", static chart => chart.Series[0].DataLabels!.ShowBubbleSize),
        ["data table c:showHorzBorder"] = ("bar", static chart => chart.PlotArea.DataTable!.ShowHorizontalBorder),
        ["data table c:showVertBorder"] = ("bar", static chart => chart.PlotArea.DataTable!.ShowVerticalBorder),
        ["data table c:showOutline"] = ("bar", static chart => chart.PlotArea.DataTable!.ShowOutline),
        ["data table c:showKeys"] = ("bar", static chart => chart.PlotArea.DataTable!.ShowLegendKeys),
        ["trendline c:order"] = ("bar", static chart => chart.Series[0].Trendlines[0].Order),
        ["trendline c:period"] = ("bar", static chart => chart.Series[0].Trendlines[0].Period),
        ["trendline c:dispRSqr"] = ("bar", static chart => chart.Series[0].Trendlines[0].DisplayRSquared),
        ["trendline c:dispEq"] = ("bar", static chart => chart.Series[0].Trendlines[0].DisplayEquation),
        ["error bars c:errDir"] = ("bar", static chart => chart.Series[0].ErrorBars[0].Direction),
        ["error bars c:noEndCap"] = ("bar", static chart => chart.Series[0].ErrorBars[0].NoEndCap),
        ["manual layout c:layoutTarget"] = ("bar", static chart => chart.PlotArea.Layout!.Target),
        ["manual layout c:xMode"] = ("bar", static chart => chart.PlotArea.Layout!.XMode),
        ["manual layout c:wMode"] = ("bar", static chart => chart.PlotArea.Layout!.WidthMode),
        ["picture options c:applyToFront"] = ("bar", static chart => chart.Series[0].PictureOptions!.ApplyToFront),
        ["picture options c:applyToSides"] = ("bar", static chart => chart.Series[0].PictureOptions!.ApplyToSides),
        ["picture options c:applyToEnd"] = ("bar", static chart => chart.Series[0].PictureOptions!.ApplyToEnd),
        ["picture options c:pictureFormat"] = ("bar", static chart => chart.Series[0].PictureOptions!.Format),
    };

    [TestMethod]
    public void EveryParameter_HasTheRegisteredValue()
    {
        ChartRenderParameters parameters = ChartRenderParameters.Default;
        var expected = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach ((string record, object values) in new (string, object)[] { ("AxisScaling", parameters.AxisScaling), ("Layout", parameters.Layout), ("Geometry", parameters.Geometry) })
        {
            foreach (PropertyInfo property in Properties(values))
            {
                expected.Add(record + "." + property.Name, Text(property.GetValue(values)));
            }
        }

        foreach (PropertyInfo property in Properties(parameters.Layout).Where(property => !Equals(property.GetValue(parameters.Layout), property.GetValue(parameters.ExtendedLayout))))
        {
            expected.Add("ExtendedLayout." + property.Name, Text(property.GetValue(parameters.ExtendedLayout)));
        }

        using JsonDocument register = Open();
        var registered = new SortedDictionary<string, string>(register.RootElement.GetProperty("parameters").EnumerateArray().ToDictionary(static entry => entry.GetProperty("record").GetString() + "." + entry.GetProperty("name").GetString(), static entry => Text(entry.GetProperty("value"))), StringComparer.Ordinal);

        Assert.AreEqual(Lines(expected), Lines(registered));
    }

    [TestMethod]
    public void EveryAbsentElement_MeansWhatIsRegistered()
    {
        using JsonDocument register = Open();
        var registered = new SortedDictionary<string, string>(register.RootElement.GetProperty("absentElements").EnumerateArray().ToDictionary(static entry => entry.GetProperty("owner").GetString() + " " + entry.GetProperty("element").GetString(), static entry => entry.GetProperty("absent").GetString()!), StringComparer.Ordinal);
        var read = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (IGrouping<string, KeyValuePair<string, (string Chart, Func<Chart, object?> Read)>> group in s_values.GroupBy(static item => item.Value.Chart))
        {
            using Presentation deck = Load(s_charts[group.Key]);
            Chart chart = deck.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
            Assert.IsTrue(chart.IsReadable, group.Key);
            foreach ((string name, (string _, Func<Chart, object?> get)) in group)
            {
                string text = Convert.ToString(get(chart), CultureInfo.InvariantCulture)!;
                read.Add(name, char.ToLowerInvariant(text[0]) + text[1..]);
            }
        }

        Assert.AreEqual(Lines(registered), Lines(read));
    }

    [TestMethod]
    public void EveryEntry_HasItsSource_AndTheRevisionsAreThoseOfTheIndex()
    {
        using JsonDocument register = Open();
        JsonElement root = register.RootElement;
        string[] index = File.ReadAllLines(Path.Combine(s_root, "docs", "standards", "README.md"));
        foreach (JsonProperty revision in root.GetProperty("revisions").EnumerateObject().Where(static revision => revision.Name.StartsWith('[')))
        {
            Assert.Contains(revision.Value.GetString()!, index.Single(line => line.StartsWith("| `" + revision.Name + "` |", StringComparison.Ordinal)));
        }

        string observations = File.ReadAllText(Path.Combine(s_root, "docs", "notes", "chart-observations.md"));
        foreach (JsonElement entry in root.GetProperty("parameters").EnumerateArray())
        {
            Assert.StartsWith("spec 17 ", entry.GetProperty("clause").GetString()!);
            Assert.Contains(entry.GetProperty("evidence").GetString(), s_evidence);
        }

        foreach (JsonElement entry in root.GetProperty("absentElements").EnumerateArray())
        {
            string standard = entry.GetProperty("standard").GetString()!;
            Assert.IsTrue(root.GetProperty("revisions").EnumerateObject().Any(revision => standard.StartsWith(revision.Name + " ", StringComparison.Ordinal)), standard);
            if (entry.GetProperty("observation").GetString() is { } statement)
            {
                Assert.Contains("| `" + statement + "` |", observations);
            }
        }
    }

    private static string Chart(string plotArea)
    {
        return "<c:chart><c:plotArea>" + plotArea + "</c:plotArea></c:chart>";
    }

    private static T Group<T>(Chart chart)
        where T : ChartGroup
    {
        return (T)chart.PlotArea.Groups[0];
    }

    private static ChartAxis Axis(Chart chart)
    {
        return chart.PlotArea.Axes[0];
    }

    // The chart part of a saved deck is replaced, because the writer writes the defaults.
    private static Presentation Load(string content)
    {
        // The presentation reads from the stream until it is disposed.
        var file = new MemoryStream();
        using (var deck = new ChartTestDeck())
        {
            _ = deck.AddColumns();
            deck.Presentation.Save(file, DocumentFormat.Pptx);
        }

        using (var archive = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry part = archive.Entries.Single(static entry => entry.FullName.StartsWith("ppt/charts/chart", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal));
            string name = part.FullName;
            part.Delete();
            using Stream target = archive.CreateEntry(name).Open();
            target.Write(Encoding.UTF8.GetBytes("<c:chartSpace xmlns:c=\"" + ChartTestDeck.ChartUri + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" + content + "</c:chartSpace>"));
        }

        file.Position = 0;
        return Presentation.Load(file);
    }

    private static JsonDocument Open()
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(s_root, "docs", "standards", "defaults", "chart-rendering-defaults.json")));
    }

    private static IEnumerable<PropertyInfo> Properties(object record)
    {
        return record.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(static property => property.Name != "EqualityContract");
    }

    private static string Text(object? value)
    {
        return value is IEnumerable list ? string.Join(' ', list.Cast<object>().Select(Text)) : Convert.ToDouble(value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture);
    }

    private static string Text(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Array ? string.Join(' ', value.EnumerateArray().Select(Text)) : value.GetDouble().ToString("R", CultureInfo.InvariantCulture);
    }

    private static string Lines(SortedDictionary<string, string> entries)
    {
        return string.Join('\n', entries.Select(static entry => entry.Key + " = " + entry.Value));
    }
}
