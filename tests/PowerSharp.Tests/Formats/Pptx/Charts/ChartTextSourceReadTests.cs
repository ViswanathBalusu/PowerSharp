// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The names of series, and texts that refer to cells (T16.07.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-040")]
[Requirement("FR-CHM-060")]
public sealed class ChartTextSourceReadTests
{
    [TestMethod]
    [DataRow("", ChartTextKind.None, null, "")]
    [DataRow("<c:tx><c:strRef><c:f>'My sheet'!$B$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>Sales</c:v></c:pt></c:strCache></c:strRef></c:tx>", ChartTextKind.Reference, "'My sheet'!$B$1", "Sales")]
    [DataRow("<c:tx><c:strRef><c:f>A1:B1</c:f><c:strCache><c:ptCount val=\"3\"/><c:pt idx=\"0\"><c:v>North</c:v></c:pt><c:pt idx=\"2\"><c:v>2026</c:v></c:pt></c:strCache></c:strRef></c:tx>", ChartTextKind.Reference, "A1:B1", "North 2026")]
    [DataRow("<c:tx><c:strRef><c:f>A1</c:f></c:strRef></c:tx>", ChartTextKind.Reference, "A1", "")]
    [DataRow("<c:tx><c:v> A_x0009_B </c:v></c:tx>", ChartTextKind.Literal, null, " A\tB ")]
    public void SeriesName(string xml, ChartTextKind kind, string? formula, string text)
    {
        var deck = new ChartDeck { PlotArea = "<c:pieChart><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + xml + "</c:ser></c:pieChart>" };
        ChartText name = deck.LoadChart().Series.Single().Name;

        Assert.AreEqual((kind, formula, text), (name.Kind, name.Formula, name.PlainText));
        Assert.AreEqual(string.Empty, deck.Codes);
    }

    [TestMethod]
    public void WhatTheModelDoesNotHave_IsKept_AndGoesWithTheTextThatWasRead()
    {
        var deck = new ChartDeck
        {
            PlotArea = "<c:pieChart><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:strRef><c:f>A1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>S</c:v></c:pt></c:strCache><c:extLst><c:ext uri=\"{1}\"><x:e/></c:ext></c:extLst></c:strRef><c:v>second</c:v></c:tx></c:ser></c:pieChart>",
        };
        ChartText name = deck.LoadChart().Series.Single().Name;

        Assert.AreEqual("strRef", string.Join(' ', name.ReadChildren));
        Assert.HasCount(1, name.Preserved);
        Assert.IsTrue(name.KeptChildren["strRef"].HasPreserved);
        Assert.AreEqual(ChartSourceElement.StringReference, name.ReadContent!.Element);
        name.SetReference("A1", "S");
        Assert.IsNull(name.ReadContent);
    }
}
