// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Primitives.Resources;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>T16.15.04: links to workbooks outside of the presentation. The packages are built here, and a resolver fails the test when somebody opens a link.</summary>
[TestClass]
[Requirement("SR-CHM-112")]
public sealed class ExternalDataTests
{
    private const string Pie = "<c:chart><c:plotArea><c:layout/><c:pieChart>" + ChartDeck.Series + "</c:pieChart></c:plotArea></c:chart>";

    private sealed class FailingResolver : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            throw new AssertFailedException("Somebody opened a link.");
        }
    }

    private static ChartDeck Deck(string type, string target)
    {
        return new ChartDeck
        {
            Space = Pie + "<c:externalData r:id=\"rId1\"><c:autoUpdate val=\"1\"/></c:externalData>",
            More = (_, _, chart) => chart.AddRelationship(RepairDeck.R + "/" + type, target, OpcTargetMode.External, "rId1"),
        };
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file), new LoadOptions { Resources = new FailingResolver() });
    }

    // The link of the chart part in a saved file.
    private static string Link(byte[] file, string part)
    {
        string relationships = ChartDeck.Text(file, "ppt/charts/_rels/" + part + ".rels");
        return string.Join(' ', System.Xml.Linq.XElement.Parse(relationships).Elements().Where(static one => (string?)one.Attribute("TargetMode") == "External")
            .Select(static one => ((string)one.Attribute("Type")!).Split('/')[^1] + "=" + (string?)one.Attribute("Target")));
    }

    [TestMethod]
    [DataRow("oleObject", "file:///C:/data/sales.xlsx", WorkbookFormat.Xlsx)]
    [DataRow("oleObject", "../books/Sales%20of%20May.XLSB", WorkbookFormat.Xlsb)]
    [DataRow("package", "https://example.com/book.xlsm", WorkbookFormat.Xlsm)]
    [DataRow("oleObject", "file:///C:/data/old.xls", WorkbookFormat.LegacyBiff)]
    [DataRow("oleObject", "file:///C:/data/numbers", WorkbookFormat.Unknown)]
    public void ALink_IsKeptAsItIs_AndNeverOpened(string type, string target, WorkbookFormat format)
    {
        using Presentation presentation = Load(Deck(type, target).Build());
        Chart chart = ChartDeck.FrameOf(presentation).Chart;

        Assert.AreEqual((ChartDataSourceKind.ExternalWorkbook, target, format, true, false), (chart.Data.SourceKind, chart.Data.ExternalWorkbook?.OriginalString, chart.Data.WorkbookFormat, chart.Data.AutoUpdate, chart.Data.HasWorkbook));

        // A chart that is written again keeps the link too.
        chart.PlotVisibleOnly = !chart.PlotVisibleOnly;
        byte[] saved = ChartDeck.Save(presentation);
        Assert.AreEqual(type + "=" + target, Link(saved, "chart1.xml"));
        Assert.Contains("externalData", ChartDeck.Text(saved, "ppt/charts/chart1.xml"));
        using Presentation again = Load(saved);
        Assert.AreEqual((target, format, true), (ChartDeck.FrameOf(again).Chart.Data.ExternalWorkbook?.OriginalString, ChartDeck.FrameOf(again).Chart.Data.WorkbookFormat, ChartDeck.FrameOf(again).Chart.Data.AutoUpdate));
    }

    [TestMethod]
    public void ATargetThatIsNoUri_HasNoAddress_AndIsKept()
    {
        const string Target = "http://[not a host/book.xlsx";
        ChartDeck deck = Deck("oleObject", Target);
        using Presentation presentation = deck.Load(new LoadOptions { Resources = new FailingResolver() });
        Chart chart = ChartDeck.FrameOf(presentation).Chart;

        Assert.AreEqual("PS1602", deck.Codes);
        Assert.AreEqual((ChartDataSourceKind.ExternalWorkbook, null, WorkbookFormat.Unknown), (chart.Data.SourceKind, chart.Data.ExternalWorkbook, chart.Data.WorkbookFormat));

        chart.PlotVisibleOnly = !chart.PlotVisibleOnly;
        Assert.AreEqual("oleObject=" + Target, Link(ChartDeck.Save(presentation), "chart1.xml"));
    }

    [TestMethod]
    public void AnEmbeddedOleObject_IsALegacyWorkbook()
    {
        var deck = new ChartDeck
        {
            Space = Pie + "<c:externalData r:id=\"rId1\"/>",
            More = static (builder, slide, chart) =>
            {
                _ = builder.AddPart("/ppt/embeddings/oleObject1.bin", "application/vnd.openxmlformats-officedocument.oleObject", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]);
                _ = chart.AddRelationship(RepairDeck.R + "/oleObject", "../embeddings/oleObject1.bin", id: "rId1");
            },
        };

        ChartData data = deck.LoadChart().Data;
        Assert.AreEqual((ChartDataSourceKind.EmbeddedWorkbook, true, WorkbookFormat.LegacyBiff), (data.SourceKind, data.HasWorkbook, data.WorkbookFormat));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void AMissingRelationship_IsNoWorkbook()
    {
        using Presentation presentation = Load(new ChartDeck { Space = Pie + "<c:externalData r:id=\"rId1\"/>" }.Build());

        ChartData data = ChartDeck.FrameOf(presentation).Chart.Data;
        Assert.AreEqual((ChartDataSourceKind.None, false, null, null), (data.SourceKind, data.HasWorkbook, data.WorkbookFormat, data.ExternalWorkbook));
    }

    [TestMethod]
    public void AnExtendedChart_HasItsLinkAndFlag()
    {
        ChartDeck deck = ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall")).Replace("<cx:chartData>", "<cx:chartData><cx:externalData r:id=\"rId9\" cx:autoUpdate=\"1\"/>", StringComparison.Ordinal));
        Action<OpcBuilder, OpcPart, OpcPart>? more = deck.More;
        deck.More = (builder, slide, chart) =>
        {
            more?.Invoke(builder, slide, chart);
            _ = chart.AddRelationship(RepairDeck.R + "/oleObject", "file:///C:/data/sales.xlsx", OpcTargetMode.External, "rId9");
        };
        using Presentation presentation = Load(deck.Build());
        Chart chart = ChartDeck.FrameOf(presentation).Chart;

        Assert.AreEqual((ChartDataSourceKind.ExternalWorkbook, "file:///C:/data/sales.xlsx", WorkbookFormat.Xlsx, true), (chart.Data.SourceKind, chart.Data.ExternalWorkbook?.OriginalString, chart.Data.WorkbookFormat, chart.Data.AutoUpdate));

        ((WaterfallSettings)chart.Series.Single().Extended!).ShowConnectorLines ^= true;
        byte[] saved = ChartDeck.Save(presentation);
        Assert.AreEqual("oleObject=file:///C:/data/sales.xlsx", Link(saved, "chartEx1.xml"));
        Assert.Contains("cx:autoUpdate=\"1\"", ChartDeck.Text(saved, "ppt/charts/chartEx1.xml"));
    }
}
