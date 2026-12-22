// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The shape that programs without extended charts show in place of one (T16.04.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-014")]
public sealed class ChartExPlaceholderTests
{
    [TestMethod]
    [DataRow("treemap", "Treemap chart")]
    [DataRow("sunburst", "Sunburst chart")]
    [DataRow("clusteredColumn", "Histogram chart")]
    [DataRow("paretoLine", "Pareto chart")]
    [DataRow("boxWhisker", "Box and Whisker chart")]
    [DataRow("waterfall", "Waterfall chart")]
    [DataRow("funnel", "Funnel chart")]
    [DataRow("regionMap", "Map chart")]
    public void Shape_HasTheIdentityAndBoundsOfTheFrame_AndNamesTheChart(string layout, string expected)
    {
        AssertShape(layout, string.Empty, expected);
        AssertShape(layout, "<cx:title><cx:tx><cx:txData><cx:v>Sales &amp; more</cx:v></cx:txData></cx:tx></cx:title>", expected + ": Sales &amp; more");
    }

    private static void AssertShape(string layout, string title, string text)
    {
        byte[] saved = ChartDeck.Save(ChartDeck.Extended(layout, title).Load(), new SaveOptions { Charts = new ChartSaveOptions { ExtendedFallback = ExtendedChartFallback.Placeholder } });
        XElement block = ChartDeck.Slide(saved).Descendants(XName.Get("AlternateContent", ChartDeck.Mc)).Single();
        XElement shape = block.Element(XName.Get("Fallback", ChartDeck.Mc))!.Elements().Single();
        var expected = XElement.Parse("<p:sp xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\"><p:nvSpPr><p:cNvPr id=\"7\" name=\"Chart\" descr=\"alt\"/><p:cNvSpPr><a:spLocks noTextEdit=\"1\"/></p:cNvSpPr><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
            + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></p:txBody></p:sp>");

        Assert.AreEqual(Normal(expected), Normal(shape));
        Assert.AreEqual("7 7", string.Join(' ', block.Descendants(XName.Get("cNvPr", RepairDeck.P)).Attributes("id").Select(static id => id.Value)));
    }

    // Without declarations, whose place does not matter.
    private static string Normal(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return copy.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }
}
