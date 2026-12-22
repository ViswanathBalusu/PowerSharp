// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The extension of Office 2013 for data labels (T16.11.05). The forms are those of a file saved by PowerPoint 16.0 build 20625.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-083")]
public sealed class C15LabelExtensionTests
{
    private const string Head = "<c:ext uri=\"" + ChartExtensionUris.DataLabels + "\">";
    private const string Callout = "<c15:spPr><a:prstGeom prst=\"wedgeRectCallout\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 1\"/></a:avLst></a:prstGeom><a:noFill/></c15:spPr>";
    private const string Size = "<c15:layout><c:manualLayout><c:w val=\"0.25\"/><c:h val=\"0.125\"/></c:manualLayout></c15:layout>";
    private const string Lines = "<c15:showLeaderLines val=\"1\"/><c15:leaderLines><c:spPr><a:ln w=\"12700\"/></c:spPr></c15:leaderLines>";
    private const string Flags = "<c:showLegendKey val=\"0\"/><c:showVal val=\"1\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/>";
    private const string FieldId = "{0B0C0D0E-0000-4000-8000-000000000001}";

    [TestMethod]
    public void TheExtensionOfASeries_IsReadAndWritten()
    {
        string extension = "<c:extLst>" + Head + Callout + "<c15:showDataLabelsRange val=\"1\"/>" + Lines + "</c:ext></c:extLst>";
        Chart chart = Load("barChart", Flags + extension);
        DataLabelSettings labels = chart.Series[0].DataLabels!;
        Assert.AreEqual((PresetShape.WedgeRectangleCallout, true, true, 12700L), (labels.CalloutShape!.Value, labels.ShowValueFromCells!.Value, labels.ShowLeaderLines!.Value, labels.LeaderLines!.Format.Line!.Width!.Value.Emu));
        Assert.AreEqual(extension, Write(chart, "extLst"));

        labels.CalloutShape = PresetShape.Ellipse;
        StringAssert.Contains(Write(chart, "extLst"), "<c15:spPr><a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom><a:noFill/></c15:spPr>", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TheSizeOfALabel_IsInTheExtension_AndItsPlaceIsNot()
    {
        const string Place = "<c:layout><c:manualLayout><c:x val=\"0.5\"/><c:y val=\"-0.5\"/></c:manualLayout></c:layout>";
        string label = "<c:dLbl><c:idx val=\"1\"/>" + Place + Flags + "<c:extLst>" + Head + Size + "</c:ext></c:extLst></c:dLbl>";
        Chart chart = Load("barChart", label + Flags);
        DataLabel model = chart.Series[0].DataLabels!.Labels.Single();
        Assert.AreEqual((0.5, -0.5, 0.25, 0.125), (model.Layout!.X!.Value, model.Layout.Y!.Value, model.Layout.Width!.Value, model.Layout.Height!.Value));
        Assert.AreEqual(label, Write(chart, "dLbl"));

        model.Layout = model.Layout with { X = null, Y = null, Width = 0.75, Height = null };
        Assert.AreEqual("<c15:layout><c:manualLayout><c:w val=\"0.75\"/></c:manualLayout></c15:layout>", Write(chart, "extLst")[("<c:extLst>" + Head).Length..^"</c:ext></c:extLst>".Length]);
        model.Layout = null;
        Assert.IsFalse(ChartWriting.Write(chart).Contains("c15:layout", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheCellsOfFields_AreReadAndWritten_AndGoWithTheField()
    {
        string table = "<c15:dlblFieldTable><c15:dlblFTEntry><c15:txfldGUID>" + FieldId + "</c15:txfldGUID><c15:f>Sheet1!$D$2</c15:f><c15:dlblFieldTableCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>9</c:v></c:pt></c15:dlblFieldTableCache></c15:dlblFTEntry></c15:dlblFieldTable>";
        string text = "<c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:fld id=\"" + FieldId + "\" type=\"CELLREF\"><a:rPr/><a:pPr/><a:t>[CELLREF]</a:t></a:fld></a:p></c:rich></c:tx>";
        string extension = "<c:extLst>" + Head + table + "<c15:xForSave val=\"1\"/><c15:showDataLabelsRange val=\"0\"/></c:ext></c:extLst>";
        Chart chart = Load("barChart", "<c:dLbl><c:idx val=\"0\"/>" + text + Flags + extension + "</c:dLbl>" + Flags);
        DataLabel label = chart.Series[0].DataLabels!.Labels.Single();
        DataLabelCellField cell = label.CellFieldList.Single();
        Assert.AreEqual((FieldId, "Sheet1!$D$2", "9"), (cell.FieldId, cell.Formula, cell.Cache!.Levels[0][0]));
        Assert.AreEqual(extension, Write(chart, "extLst"));

        label.ClearText();
        Assert.IsFalse(ChartWriting.Write(chart).Contains("dlblFTEntry", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("pieChart", "c:")]
    [DataRow("doughnutChart", "c:")]
    [DataRow("lineChart", "c15:")]
    public void NewLeaderLines_AreWhereTheKindHasThem(string group, string prefix)
    {
        Chart chart = Load(group, Flags);
        DataLabelSettings labels = chart.Series[0].DataLabels!;
        labels.ShowLeaderLines = true;
        _ = labels.GetOrCreateLeaderLines();
        string xml = ChartWriting.Write(chart);
        StringAssert.Contains(ChartWriting.Element(xml, "dLbls"), "<" + prefix + "showLeaderLines val=\"1\"/><" + prefix + "leaderLines/>", StringComparison.Ordinal);
        Assert.AreEqual(2, xml.Split("showLeaderLines").Length);
    }

    [TestMethod]
    public void NewSettings_AreWrittenInTheOrderOfPowerPoint()
    {
        Chart chart = Load("barChart", Flags);
        DataLabelSettings labels = chart.Series[0].DataLabels!;
        labels.ShowLeaderLines = false;
        labels.ShowValueFromCells = true;
        labels.CalloutShape = PresetShape.WedgeRectangleCallout;
        Assert.AreEqual(
            "<c:extLst>" + Head + "<c15:spPr><a:prstGeom prst=\"wedgeRectCallout\"><a:avLst/></a:prstGeom></c15:spPr><c15:showDataLabelsRange val=\"1\"/><c15:showLeaderLines val=\"0\"/></c:ext></c:extLst>",
            Write(chart, "extLst"));
    }

    private static Chart Load(string group, string labels)
    {
        return new ChartDeck { PlotArea = "<c:" + group + " xmlns:c15=\"" + ChartExNamespaces.C15 + "\"><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:dLbls>" + labels + "</c:dLbls></c:ser></c:" + group + ">" }.LoadChart();
    }

    private static string Write(Chart chart, string name)
    {
        return ChartWriting.Element(ChartWriting.Write(chart), name);
    }
}
