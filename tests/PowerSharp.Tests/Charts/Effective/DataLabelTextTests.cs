// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Charts.Effective;

/// <summary>TR-CHM-011, T16.16.05: the text of data labels. The order, the separator and the percentages are those of PowerPoint 16.0 build 20625.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-140")]
[Requirement("FR-CHM-148")]
[Requirement("FR-CHM-149")]
[Requirement("FR-CHM-150")]
public sealed class DataLabelTextTests
{
    private const string Series = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:v>S</c:v></c:tx>{0}<c:cat><c:strLit><c:ptCount val=\"4\"/><c:pt idx=\"0\"><c:v>A</c:v></c:pt><c:pt idx=\"1\"><c:v>B</c:v></c:pt><c:pt idx=\"2\"><c:v>C</c:v></c:pt></c:strLit></c:cat>"
        + "<c:val><c:numLit><c:formatCode>0.0</c:formatCode><c:ptCount val=\"5\"/><c:pt idx=\"0\"><c:v>4</c:v></c:pt><c:pt idx=\"1\"><c:v>-2</c:v></c:pt><c:pt idx=\"2\"><c:v>3</c:v></c:pt><c:pt idx=\"3\"><c:v>1</c:v></c:pt></c:numLit></c:val></c:ser>";

    private static ChartSeries Load(string group = "pieChart", string labels = "")
    {
        bool hasAxes = group != "pieChart";
        string content = "<c:" + group + ">" + Series.Replace("{0}", labels, StringComparison.Ordinal) + (hasAxes ? ChartDeck.AxisIds : string.Empty) + "</c:" + group + ">" + (hasAxes ? ChartDeck.Axes : string.Empty);
        return ChartStyleDeck.Load(string.Empty, content).Series[0];
    }

    private static string Texts(ChartSeries series)
    {
        return string.Join('|', Enumerable.Range(0, series.PointCount).Select(index => DataLabelResolver.Of(series, index).GetText()));
    }

    private static void Hide(DataLabelProperties labels)
    {
        labels.ShowLegendKey = labels.ShowSeriesName = labels.ShowCategoryName = labels.ShowValue = labels.ShowPercentage = labels.ShowBubbleSize = false;
    }

    [TestMethod]
    public void EveryCombination_HasItsPartsInOrder()
    {
        ChartSeries series = Load();
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        DataLabel label = labels.GetOrCreateLabel(1);
        for (int flags = 0; flags < 16; flags++)
        {
            Hide(labels);
            labels.ShowSeriesName = (flags & 1) != 0;
            labels.ShowCategoryName = (flags & 2) != 0;
            labels.ShowValue = (flags & 4) != 0;
            labels.ShowPercentage = (flags & 8) != 0;
            List<string> parts = [];
            foreach ((int flag, string text) in new[] { (1, "S"), (2, "B"), (4, "-2.0"), (8, "-20%") })
            {
                if ((flags & flag) != 0)
                {
                    parts.Add(text);
                }
            }

            Assert.AreEqual(string.Join(", ", parts), label.GetText());
        }
    }

    [TestMethod]
    public void Percentages_AreSharesOfTheAbsoluteSum()
    {
        ChartSeries series = Load();
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        labels.ShowPercentage = true;
        Assert.AreEqual("40%|-20%|30%|10%|", Texts(series));
        labels.NumberFormat = new AxisNumberFormat("0.00%", false);
        Assert.AreEqual("40.00%|-20.00%|30.00%|10.00%|", Texts(series));

        ChartSeries bars = Load("barChart");
        bars.GetOrCreateDataLabels().ShowPercentage = true;
        Assert.AreEqual("||||", Texts(bars));
    }

    [TestMethod]
    public void TheNearestLevel_Wins()
    {
        ChartSeries series = Load("barChart");
        DataLabelSettings group = series.Group.GetOrCreateDataLabels();
        group.ShowValue = true;
        group.Separator = "\n";
        Assert.AreEqual("4.0|-2.0|3.0|1.0|", Texts(series));

        DataLabelSettings labels = series.GetOrCreateDataLabels();
        labels.ShowCategoryName = true;
        DataLabel label = labels.GetOrCreateLabel(0);
        Assert.AreEqual("A\n4.0", label.GetText());
        label.Separator = "; ";
        label.NumberFormat = new AxisNumberFormat("$#,##0.00", false);
        Assert.AreEqual("A; $4.00", label.GetText());
        label.NumberFormat = new AxisNumberFormat("$#,##0.00", true);
        Assert.AreEqual("A; 4.0", label.GetText());
        label.ShowCategoryName = false;
        Assert.AreEqual("4.0", label.GetText());
    }

    [TestMethod]
    public void SourceLinkedDates_AreDates()
    {
        ChartSeries series = Load("barChart");
        var numbers = new NumericValueStore(2);
        _ = numbers.TryAdd(0, 45000) && numbers.TryAdd(1, 45000.5, "h:mm");
        series.Values.SetContent(ChartValueContent.OfNumbers(null, "yyyy-mm-dd", 2, numbers));
        series.GetOrCreateDataLabels().ShowValue = true;
        Assert.AreEqual("2023-03-15|12:00||", Texts(series));
        ((Chart)series.Group.Parent!.Parent!).Date1904 = true;
        Assert.AreEqual("2027-03-16|12:00||", Texts(series));
    }

    [TestMethod]
    public void VisibleLabels_AreNotDeletedAndHaveAPart()
    {
        ChartSeries series = Load("barChart");
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        Assert.AreEqual(0, labels.CountVisibleLabels());
        labels.ShowValue = true;
        Assert.AreEqual(4, labels.CountVisibleLabels());
        labels.GetOrCreateLabel(1).IsDeleted = true;
        Assert.AreEqual((3, string.Empty), (labels.CountVisibleLabels(), labels.GetOrCreateLabel(1).GetText()));

        // A series that hides its labels still shows those of points with settings of their own (FR-CHM-142).
        labels.IsDeleted = true;
        labels.GetOrCreateLabel(2).ShowCategoryName = true;
        Assert.AreEqual((1, "C"), (labels.CountVisibleLabels(), labels.GetOrCreateLabel(2).GetText()));
        series.RemoveDataLabels();
        series.Group.GetOrCreateDataLabels().ShowValue = true;
        Assert.AreEqual(4, series.Group.DataLabels!.CountVisibleLabels());
    }

    [TestMethod]
    public void AbsentFlagsOfAFile_ShowTheirPart()
    {
        Assert.AreEqual("S, A, 4.0, 40%|S, B, -2.0, -20%|S, C, 3.0, 30%|S, , 1.0, 10%|", Texts(Load(labels: "<c:dLbls/>")));
        Assert.AreEqual("S|S|S|S|", Texts(Load(labels: "<c:dLbls><c:showLegendKey val=\"0\"/><c:showVal val=\"0\"/><c:showCatName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/></c:dLbls>")));
    }

    [TestMethod]
    [Requirement("FR-CHM-146")]
    public void ItsOwnText_HasTheValuesOfItsFields()
    {
        ChartSeries series = Load();
        DataLabel label = series.GetOrCreateDataLabels().GetOrCreateLabel(0);
        var body = new TextBody();
        Paragraph paragraph = body.Paragraphs.Count > 0 ? body.Paragraphs[0] : body.AddParagraph((string?)null);
        _ = paragraph.AppendRun("Up to ");
        _ = paragraph.AppendField(DataLabel.GetFieldType(DataLabelField.Value));
        _ = paragraph.AppendRun(" of ");
        _ = paragraph.AppendField(DataLabel.GetFieldType(DataLabelField.CategoryName));
        label.SetText(body);
        Assert.AreEqual("Up to 4.0 of A", label.GetText());
        label.ClearText();
        Assert.AreEqual(string.Empty, label.GetText());
    }

    [TestMethod]
    [Requirement("FR-CHM-143")]
    public void Positions_AreThoseOfPowerPoint()
    {
        ChartSeries bars = Load("barChart");
        Assert.AreEqual(DataLabelPosition.OutsideEnd, DataLabelResolver.Of(bars, 0).Position);
        ((BarChartGroup)bars.Group).Grouping = BarGrouping.Stacked;
        bars.Group.GetOrCreateDataLabels().LoadPosition(DataLabelPosition.OutsideEnd);
        Assert.AreEqual(DataLabelPosition.Center, DataLabelResolver.Of(bars, 0).Position);
        bars.GetOrCreateDataLabels().Position = DataLabelPosition.InsideBase;
        Assert.AreEqual(DataLabelPosition.InsideBase, DataLabelResolver.Of(bars, 0).Position);
        Assert.AreEqual(DataLabelPosition.BestFit, DataLabelResolver.Of(Load(), 0).Position);
        Assert.AreEqual(DataLabelPosition.Right, DataLabelResolver.Of(Load("lineChart"), 0).Position);
        Assert.IsNull(DataLabelResolver.Of(Load("areaChart"), 0).Position);
    }
}
