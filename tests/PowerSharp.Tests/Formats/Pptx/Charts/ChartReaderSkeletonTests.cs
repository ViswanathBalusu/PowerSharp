// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>What all the readers of a chart part share (T16.05.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-410")]
[Requirement("SR-CHM-130")]
public sealed class ChartReaderSkeletonTests
{
    private const string Head = "<c:chartSpace xmlns:c=\"" + ChartDeck.C + "\">";

    [TestMethod]
    public void ChildrenWithoutAMapper_AreKeptInTheirPlaces()
    {
        const string Unmapped = "<c:chart><c:pivotFmts><c:pivotFmt><c:idx val=\"0\"/></c:pivotFmt></c:pivotFmts><c:plotArea><c:pieChart x:a=\"1\"><x:one/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><x:two/></c:ser></c:pieChart></c:plotArea></c:chart>"
            + "<c:printSettings><c:headerFooter/></c:printSettings>";
        var deck = new ChartDeck { Space = Unmapped };
        Chart chart = deck.LoadChart();

        Assert.AreEqual(string.Empty, deck.Codes);
        Assert.AreEqual("printSettings", string.Join(' ', chart.Preserved.Select(static payload => payload.LocalName)));
        Assert.AreEqual("pivotFmts", string.Join(' ', chart.KeptChildren["chart"].Preserved.Select(static payload => payload.LocalName)));
        ChartGroup group = chart.PlotArea.Groups.Single();
        Assert.AreEqual("a one", string.Join(' ', group.Preserved.Select(static payload => payload.LocalName)));
        Assert.AreEqual("two", group.Series.Single().Preserved.Single().LocalName);
    }

    [TestMethod]
    [DataRow("<!DOCTYPE x [<!ENTITY e \"1\">]>")]
    [DataRow("<!DOCTYPE x SYSTEM \"file:///c:/secret.dtd\">")]
    public void Dtd_IsRejected(string dtd)
    {
        var deck = new ChartDeck { Xml = dtd + Head + "<c:chart><c:plotArea><c:pieChart/></c:plotArea></c:chart></c:chartSpace>" };
        Chart chart = deck.LoadChart();
        Assert.AreEqual((false, 0, "PS1601"), (chart.IsReadable, chart.PlotArea.Groups.Count, deck.Codes));
    }

    [TestMethod]
    [DataRow("c14", ChartDeck.C14, "Pie", DisplayName = "known namespace")]
    [DataRow("y", "urn:test:y", "Doughnut", DisplayName = "unknown namespace")]
    public void AlternateContent_GivesOneBranch_AndKeepsBoth(string prefix, string namespaceUri, string expected)
    {
        string block = "<mc:AlternateContent><mc:Choice Requires=\"" + prefix + "\" xmlns:" + prefix + "=\"" + namespaceUri + "\"><c:pieChart>" + ChartDeck.Series + "</c:pieChart></mc:Choice><mc:Fallback><c:doughnutChart>" + ChartDeck.Series + "</c:doughnutChart></mc:Fallback></mc:AlternateContent>";
        Chart chart = new ChartDeck { PlotArea = block }.LoadChart();

        Assert.AreEqual(expected, chart.PlotArea.Groups.Single().Kind.ToString());
        PreservedPayload kept = chart.PlotArea.Preserved.Single();
        Assert.AreEqual(PreservedKind.AlternateContent, kept.Kind);
        Assert.Contains("pieChart", kept.Text!);
        Assert.Contains("doughnutChart", kept.Text!);
    }

    [TestMethod]
    public void Diagnostics_HaveThePartAndThePath()
    {
        var deck = new ChartDeck { PlotArea = "<c:barChart>" + ChartDeck.Series + "<c:gapWidth val=\"900\"/>" + ChartDeck.AxisIds + "</c:barChart>" + ChartDeck.Axes };
        _ = deck.LoadChart();

        DiagnosticLocation location = deck.Diagnostics.Single(static diagnostic => diagnostic.Code.ToString() == "PS1602").Location!;
        Assert.AreEqual("/ppt/charts/chart1.xml", location.PartName);
        Assert.AreEqual("c:chartSpace/c:chart/c:plotArea/c:barChart/c:gapWidth", location.XmlPath);
    }
}
