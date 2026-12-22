// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Which positions of data labels each kind of chart allows (SR-CHM-053, T16.10.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-053")]
[Requirement("FR-CHM-143")]
public sealed class LabelPositionTests
{
    // Spec 16 section 6.4, as PowerPoint 16.0 accepts them: b, ctr, l, r and t for points; ctr, inBase, inEnd and outEnd for bars, the last not for stacked ones; bestFit, ctr, inEnd and outEnd for pies, also in 3D.
    private static readonly string[] s_tokens = ["b", "bestFit", "ctr", "inBase", "inEnd", "l", "outEnd", "r", "t"];

    [TestMethod]
    [DataRow("barChart", "clustered", "ctr inBase inEnd outEnd")]
    [DataRow("barChart", "stacked", "ctr inBase inEnd")]
    [DataRow("barChart", "percentStacked", "ctr inBase inEnd")]
    [DataRow("lineChart", "standard", "b ctr l r t")]
    [DataRow("lineChart", "stacked", "b ctr l r t")]
    [DataRow("scatterChart", "", "b ctr l r t")]
    [DataRow("bubbleChart", "", "b ctr l r t")]
    [DataRow("stockChart", "", "b ctr l r t")]
    [DataRow("pieChart", "", "bestFit ctr inEnd outEnd")]
    [DataRow("ofPieChart", "", "bestFit ctr inEnd outEnd")]
    [DataRow("pie3DChart", "", "bestFit ctr inEnd outEnd")]
    [DataRow("doughnutChart", "", "")]
    [DataRow("bar3DChart", "clustered", "")]
    [DataRow("line3DChart", "standard", "")]
    [DataRow("areaChart", "standard", "")]
    [DataRow("area3DChart", "standard", "")]
    [DataRow("radarChart", "", "")]
    public void Positions(string group, string grouping, string allowed)
    {
        string own = grouping.Length == 0 ? string.Empty : "<c:grouping val=\"" + grouping + "\"/>";
        foreach (string token in s_tokens)
        {
            ChartDeck deck = ChartDetails.Deck(group, "<c:dLbls><c:dLblPos val=\"" + token + "\"/>" + ChartDetails.Flags + "</c:dLbls>", own);
            Chart chart = deck.LoadChart();
            DataLabelSettings labels = chart.Series[0].DataLabels!;
            bool isAllowed = allowed.Split(' ').Contains(token);
            Assert.IsNotNull(labels.Position, token);
            Assert.AreEqual(isAllowed ? labels.Position : null, LabelPositionRules.GetEffective(labels), token);
            Assert.AreEqual(isAllowed, ChartDetails.Write(chart, "dLbls").Contains("dLblPos", System.StringComparison.Ordinal), token);
            Assert.AreEqual(isAllowed ? 0 : 1, deck.Codes.Split(' ').Count(static code => code == "PS1617"), token);
        }
    }

    [TestMethod]
    public void AnInvalidPosition_GivesWayToThatOfTheParent()
    {
        ChartDeck deck = ChartDetails.Deck("lineChart", "<c:dLbls><c:dLbl><c:idx val=\"0\"/><c:dLblPos val=\"outEnd\"/></c:dLbl><c:dLblPos val=\"inEnd\"/></c:dLbls>", after: "<c:dLbls><c:dLblPos val=\"t\"/></c:dLbls>");
        DataLabelSettings labels = deck.LoadChart().Series[0].DataLabels!;
        Assert.AreEqual(DataLabelPosition.OutsideEnd, labels.Labels[0].Position);
        Assert.AreEqual(DataLabelPosition.Top, LabelPositionRules.GetEffective(labels.Labels[0]));
        Assert.AreEqual("PS1617", deck.Codes);
    }
}
