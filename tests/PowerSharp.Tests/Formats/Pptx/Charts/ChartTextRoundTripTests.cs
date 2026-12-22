// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Text formats and rich text of a chart (table 5.8.4, T16.09.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-073")]
[Requirement("FR-CHM-191")]
[Requirement("FR-CHM-192")]
public sealed class ChartTextRoundTripTests
{
    private const string Group = "<c:chart><c:plotArea><c:pieChart/></c:plotArea></c:chart>";

    private static Chart Load(string text)
    {
        return new ChartDeck { Space = Group + text }.LoadChart();
    }

    private static string Title(string body)
    {
        return "<c:title><c:tx><c:rich>" + body + "</c:rich></c:tx><c:overlay val=\"0\"/></c:title>";
    }

    [TestMethod]
    [DataRow("<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr/></a:pPr></a:p></c:txPr>", DisplayName = "minimal")]
    [DataRow("<c:txPr><a:bodyPr rot=\"-60000000\" vert=\"horz\"/><a:lstStyle><a:lvl1pPr algn=\"ctr\"/></a:lstStyle><a:p><a:pPr algn=\"l\"><a:defRPr sz=\"1200\" b=\"1\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill></a:defRPr></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>x</a:t></a:r></a:p></c:txPr>", DisplayName = "everything around the first paragraph")]
    [DataRow("<c:txPr><a:bodyPr/><a:lstStyle/><a:p/></c:txPr>", DisplayName = "an empty paragraph")]
    public void ATextFormat_ComesBack(string text)
    {
        Assert.AreEqual(text, ChartWriting.Element(ChartWriting.Write(Load(text)), "txPr"));
    }

    [TestMethod]
    public void TheRequiredChildren_AreAdded()
    {
        Assert.AreEqual("<c:txPr><a:bodyPr/><a:lstStyle/><a:p/></c:txPr>", ChartWriting.Element(ChartWriting.Write(Load("<c:txPr><a:bodyPr/></c:txPr>")), "txPr"));
    }

    [TestMethod]
    public void TheMembers_AreThoseOfTheFirstParagraph()
    {
        ChartTextFormat format = Load("<c:txPr><a:bodyPr anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr algn=\"r\"><a:defRPr i=\"1\"/></a:pPr></a:p><a:p><a:pPr algn=\"l\"/></a:p></c:txPr>").TextFormat;
        Assert.AreEqual((TextAlignment.Right, true, TextAnchor.Center), (format.Paragraph.Alignment, format.DefaultRun.Italic, format.Body.Anchor));
    }

    [TestMethod]
    public void ATextFormat_IsWrittenOnlyWhenItWasSet()
    {
        Chart chart = Load(string.Empty);
        Assert.IsNull(chart.TextFormat.DefaultRun.Bold);
        Assert.DoesNotContain("txPr", ChartWriting.Write(chart));

        chart.TextFormat.DefaultRun.Bold = true;
        Assert.AreEqual("<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr b=\"1\"/></a:pPr></a:p></c:txPr>", ChartWriting.Element(ChartWriting.Write(chart), "txPr"));
    }

    [TestMethod]
    public void AnEdit_KeepsTheRest()
    {
        Chart chart = Load("<c:txPr><a:bodyPr rot=\"0\"/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"900\"/></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p></c:txPr>");
        chart.TextFormat.DefaultRun.Italic = true;
        Assert.AreEqual("<c:txPr><a:bodyPr rot=\"0\"/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"900\" i=\"1\"/></a:pPr><a:endParaRPr lang=\"en-US\"/></a:p></c:txPr>", ChartWriting.Element(ChartWriting.Write(chart), "txPr"));
    }

    [TestMethod]
    [DataRow("<a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr/></a:pPr><a:r><a:rPr lang=\"en-US\" b=\"1\"/><a:t>One</a:t></a:r></a:p><a:p><a:r><a:t>Two</a:t></a:r><a:endParaRPr lang=\"en-US\"/></a:p>", "One\nTwo", DisplayName = "two paragraphs")]
    [DataRow("<a:bodyPr/><a:lstStyle/><a:p><a:fld id=\"{0D5F2C1A-0000-4000-8000-000000000001}\" type=\"VALUE\"><a:rPr/><a:pPr/><a:t>[VALUE]</a:t></a:fld></a:p>", "[VALUE]", DisplayName = "a field")]
    public void RichText_ComesBack(string body, string plain)
    {
        Chart chart = new ChartDeck { Space = "<c:chart>" + Title(body) + "<c:plotArea><c:pieChart/></c:plotArea></c:chart>" }.LoadChart();
        Assert.AreEqual(ChartTextKind.Rich, chart.Title!.Text!.Kind);
        Assert.AreEqual(plain, chart.Title.Text.PlainText.ReplaceLineEndings("\n"));
        Assert.AreEqual(Title(body), ChartWriting.Element(ChartWriting.Write(chart), "title"));
    }

    [TestMethod]
    public void ACopyOfTheFrame_HasTheSameText()
    {
        const string Text = "<c:txPr><a:bodyPr/><a:lstStyle/><a:p><a:pPr/><a:endParaRPr/></a:p></c:txPr>";
        Presentation presentation = new ChartDeck { Space = Group + Text }.Load();
        ChartFrame original = ChartDeck.FrameOf(presentation);
        _ = original.Chart;
        Chart chart = ((ChartFrame)presentation.Slides[0].Shapes.Shapes.InsertClone(1, original)).Chart;
        Assert.AreEqual(Text, ChartWriting.Element(ChartWriting.Write(chart), "txPr"));
    }
}
