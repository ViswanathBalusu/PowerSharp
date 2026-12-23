// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>What programs show that do not know extended charts (T16.04.05, T16.04.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-012")]
[Requirement("SR-CHM-013")]
[Requirement("SR-CHM-014")]
public sealed class ChartExFallbackTests
{
    private static readonly XNamespace s_p = RepairDeck.P;
    private static readonly XNamespace s_a = RepairDeck.A;

    private static (XElement Fallback, string Codes, byte[] Package) Save(Presentation presentation, ExtendedChartFallback policy, IChartSnapshotService? service = null)
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] saved = ChartDeck.Save(presentation, new SaveOptions
        {
            Charts = new ChartSaveOptions { ExtendedFallback = policy },
            Layout = new LayoutServices { ChartSnapshot = service },
            Diagnostics = new DiagnosticsOptions { Sink = sink },
        });
        return (
            ChartDeck.Slide(saved).Descendants(XName.Get("Fallback", ChartDeck.Mc)).Single().Elements().Single(),
            string.Join(' ', sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Where(static code => code.StartsWith("PS16", StringComparison.Ordinal))),
            saved);
    }

    [TestMethod]
    [DataRow(ExtendedChartFallback.Keep, false, "", 0)]
    [DataRow(ExtendedChartFallback.SnapshotWhenChanged, false, "", 0)]
    [DataRow(ExtendedChartFallback.SnapshotWhenChanged, true, "", 1)]
    [DataRow(ExtendedChartFallback.Snapshot, false, "", 1)]
    public void Picture_IsMadeWhenThePolicyAsksForIt(ExtendedChartFallback policy, bool isResized, string codes, int requests)
    {
        Presentation presentation = ChartDeck.Extended().Load();
        if (isResized)
        {
            ChartFrame frame = ChartDeck.FrameOf(presentation);
            frame.DeclaredTransform = frame.DeclaredTransform! with { Extent = new Size2D(new(6000), new(4000)) };
        }

        var service = new SnapshotService();
        (XElement fallback, string reported, _) = Save(presentation, policy, service);

        Assert.AreEqual((codes, requests), (reported, service.Requests.Count));
        Assert.IsTrue(service.Requests.All(static request => request == (7, 192)));
        Assert.AreEqual(s_p + "pic", fallback.Name);
        Assert.AreEqual(requests, fallback.Descendants(s_a + "picLocks").Count());
        Assert.AreEqual(isResized ? "6000" : "3000", fallback.Descendants(s_a + "ext").Single().Attribute("cx")!.Value);
        Assert.AreEqual("7", fallback.Descendants(s_p + "cNvPr").Single().Attribute("id")!.Value);
    }

    [TestMethod]
    [DataRow(ExtendedChartFallback.Keep, 0)]
    [DataRow(ExtendedChartFallback.SnapshotWhenChanged, 1)]
    public void ChangedChart_GetsANewPicture(ExtendedChartFallback policy, int requests)
    {
        Presentation presentation = ChartExText.Deck(ChartExText.Space(ChartExText.Series("waterfall"))).Load();
        ((WaterfallSettings)ChartDeck.FrameOf(presentation).Chart.Series.Single().Extended!).ShowConnectorLines = false;
        var service = new SnapshotService();
        (XElement fallback, string codes, byte[] saved) = Save(presentation, policy, service);

        Assert.AreEqual((string.Empty, requests), (codes, service.Requests.Count));
        Assert.AreEqual(s_p + "pic", fallback.Name);
        Assert.AreEqual(requests, fallback.Descendants(s_a + "picLocks").Count());
        Assert.IsFalse(((WaterfallSettings)ChartDeck.FrameOf(PageRoundTrip.Load(saved)).Chart.Series.Single().Extended!).ShowConnectorLines);
    }

    [TestMethod]
    public void WithoutAPicture_TheFallbackThatWasReadStays_AndIsReportedOnce()
    {
        (XElement fallback, string codes, _) = Save(ChartDeck.Extended().Load(), ExtendedChartFallback.Snapshot);
        Assert.AreEqual((s_p + "pic", "PS1615"), (fallback.Name, codes));

        (fallback, codes, _) = Save(ChartDeck.Extended().Load(), ExtendedChartFallback.Snapshot, new SnapshotService { IsEmpty = true });
        Assert.AreEqual((s_p + "pic", "PS1615"), (fallback.Name, codes));
    }

    [TestMethod]
    public void FrameWithoutABlock_GetsOneWhenThePageIsWritten()
    {
        Presentation presentation = ChartDeck.Extended(shapes: ChartDeck.ExtendedFrame()).Load();
        presentation.Slides[0].Name = "edited";
        (XElement fallback, string codes, byte[] saved) = Save(presentation, ExtendedChartFallback.SnapshotWhenChanged);

        Assert.AreEqual((s_p + "sp", "PS1615"), (fallback.Name, codes));
        XElement choice = ChartDeck.Slide(saved).Descendants(XName.Get("Choice", ChartDeck.Mc)).Single();
        Assert.AreEqual(ChartDeck.Cx1, choice.GetNamespaceOfPrefix(choice.Attribute("Requires")!.Value)!.NamespaceName);
        Assert.AreEqual(ChartType.Waterfall, ChartDeck.FrameOf(PageRoundTrip.Load(saved)).Chart.Type);
    }

    [TestMethod]
    [DataRow("treemap", "", "Treemap chart")]
    [DataRow("sunburst", "", "Sunburst chart")]
    [DataRow("clusteredColumn", "", "Histogram chart")]
    [DataRow("paretoLine", "", "Pareto chart")]
    [DataRow("boxWhisker", "", "Box and Whisker chart")]
    [DataRow("waterfall", "", "Waterfall chart")]
    [DataRow("funnel", "", "Funnel chart")]
    [DataRow("regionMap", "Sales & more", "Map chart: Sales & more")]
    public void Placeholder_NamesTheChart(string layout, string title, string expected)
    {
        string xml = title.Length == 0 ? title : "<cx:title><cx:tx><cx:rich><a:p><a:r><a:t>" + new XText(title) + "</a:t></a:r></a:p></cx:rich></cx:tx></cx:title>";
        (XElement shape, string codes, _) = Save(ChartDeck.Extended(layout, xml).Load(), ExtendedChartFallback.Placeholder);

        Assert.AreEqual((s_p + "sp", string.Empty), (shape.Name, codes));
        Assert.AreEqual(expected, string.Concat(shape.Descendants(s_a + "t").Select(static text => text.Value)));
        XElement identity = shape.Descendants(s_p + "cNvPr").Single();
        Assert.AreEqual(("7", "Chart", "alt"), (identity.Attribute("id")!.Value, identity.Attribute("name")!.Value, identity.Attribute("descr")!.Value));
        Assert.AreEqual("1", shape.Descendants(s_a + "spLocks").Single().Attribute("noTextEdit")!.Value);
        Assert.AreEqual("100 200 3000 4000", string.Join(' ', shape.Descendants(s_a + "xfrm").Single().Elements().Attributes().Select(static attribute => attribute.Value)));
    }

    private sealed class SnapshotService : IChartSnapshotService
    {
        public List<(int Id, int DotsPerInch)> Requests { get; } = [];

        public bool IsEmpty { get; init; }

        public ReadOnlyMemory<byte> RenderPicture(ChartFrame frame, int dotsPerInch, CancellationToken cancellationToken)
        {
            Requests.Add(((int)frame.Id, dotsPerInch));
            return IsEmpty ? default : Objects.ObjectDecks.Png;
        }
    }
}
