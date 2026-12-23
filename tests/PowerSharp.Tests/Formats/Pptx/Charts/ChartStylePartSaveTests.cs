// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

[TestClass]
public sealed class ChartStylePartSaveTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UnchangedPartsAreCopiedByteForByte(bool writeStyleParts)
    {
        Presentation presentation = StyleDecks.With(StyleDecks.Style, StyleDecks.Colors).Load();
        ChartDeck.FrameOf(presentation).Chart.RoundedCorners = false;

        byte[] saved = ChartDeck.Save(presentation, new SaveOptions { Charts = new ChartSaveOptions { WriteStyleParts = writeStyleParts } });

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(StyleDecks.Style), ChartDeck.Bytes(saved, "ppt/charts/style1.xml"));
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(StyleDecks.Colors), ChartDeck.Bytes(saved, "ppt/charts/colors1.xml"));
    }

    [TestMethod]
    public void AChartThatWasReadWithoutPartsGetsNone()
    {
        Presentation presentation = new ChartDeck().Load();
        ChartDeck.FrameOf(presentation).Chart.RoundedCorners = false;

        byte[] saved = ChartDeck.Save(presentation);

        Assert.AreEqual("chart1.xml", ChartDeck.Parts(saved, "ppt/charts/"));
    }

    [TestMethod]
    public void APartThatCannotBeReadStaysAndIsReported()
    {
        ChartDeck deck = StyleDecks.With("<cs:chartStyle", "<other/>");
        Presentation presentation = deck.Load();
        Chart chart = ChartDeck.FrameOf(presentation).Chart;
        chart.RoundedCorners = false;

        byte[] saved = ChartDeck.Save(presentation);

        Assert.IsNull(chart.StylePart);
        Assert.IsNull(chart.ColorStylePart);
        Assert.AreEqual("PS1602 PS1602", deck.Codes);
        Assert.AreEqual("<cs:chartStyle", ChartDeck.Text(saved, "ppt/charts/style1.xml"));
    }
}
