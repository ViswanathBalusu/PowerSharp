// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The text fields of the Style level (T11.17.02, spec 11 section 12.1), written by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-403")]
public sealed class TextStyleViewTests
{
    [TestMethod]
    public void Style_GivesTheParagraphTheDominantStyleAndOnlyWhatDiffers()
    {
        using Presentation presentation = TextViewDeck.New();

        Assert.AreEqual(
            """
            {"ref":"slide:257/shape:2/text/para:0","level":0,"bullet":"•","text":"Mostly plain bold red",
            "format":{"alignment":"justify","lineSpacing":{"percent":90},"spaceBefore":{"points":6},"marginLeft":"27pt","indent":"-13.5pt"},
            "bulletFormat":{"kind":"character","char":"•","font":"Contoso Symbols","color":{"hex":"#008000"},"size":{"percent":80}},
            "style":{"font":"Contoso Sans","size":24,"color":{"hex":"#000000"},"language":"en-US"},
            "runs":[{"range":[13,17],"bold":true},{"range":[17,21],"color":{"hex":"#FF0000"},"highlight":{"hex":"#FFFF00"}}]}
            """.ReplaceLineEndings(string.Empty),
            TextViewDeck.Json(presentation, DetailLevel.Style, 257, 0));
    }

    [TestMethod]
    public void Style_CountsCharactersNotRuns()
    {
        using Presentation presentation = TextViewDeck.New();
        Paragraph paragraph = AddParagraph(presentation);
        paragraph.AppendRun("ab").Properties.Bold = true;
        _ = paragraph.AppendRun("cdefg");
        paragraph.AppendRun("hij").Properties.Bold = true;
        paragraph.AppendRun("k").Properties.Bold = true;

        // Six bold characters in three runs, five that are not.
        string json = TextViewDeck.Json(presentation, DetailLevel.Style, 257, 2);
        Assert.Contains("\"bold\":true", json);
        Assert.Contains("\"runs\":[{\"range\":[2,7],\"bold\":false}]", json);
    }

    [TestMethod]
    public void Style_TakesTheFirstOfEqualCounts()
    {
        using Presentation presentation = TextViewDeck.New();
        Paragraph paragraph = AddParagraph(presentation);
        paragraph.AppendRun("ab").Properties.Italic = true;
        paragraph.AppendRun("cd").Properties.Italic = false;

        Assert.Contains("\"runs\":[{\"range\":[2,4],\"italic\":false}]", TextViewDeck.Json(presentation, DetailLevel.Style, 257, 2));
    }

    [TestMethod]
    public void Style_NamesTheEastAsianFontOnlyForSuchText()
    {
        using Presentation presentation = TextViewDeck.New();

        Assert.Contains(
            "\"style\":{\"font\":\"Contoso Sans\",\"eastAsianFont\":\"Contoso Mincho\",\"size\":24,\"color\":{\"hex\":\"#000000\"},\"language\":\"ja-JP\"}",
            TextViewDeck.Json(presentation, DetailLevel.Style, 257, 1));
        Assert.DoesNotContain("eastAsianFont", TextViewDeck.Json(presentation, DetailLevel.Style, 257, 0));
    }

    [TestMethod]
    public void Style_GivesTheSchemeOfNumbers()
    {
        using Presentation presentation = TextViewDeck.New();

        Assert.Contains("\"bulletFormat\":{\"kind\":\"number\",\"scheme\":\"arabicPeriod\",\"startAt\":3}", TextViewDeck.Json(presentation, DetailLevel.Style, 256, 1));
    }

    [TestMethod]
    public void Style_OfAnEmptyParagraphHasNoRunStyle()
    {
        using Presentation presentation = TextViewDeck.New();
        _ = AddParagraph(presentation);

        Assert.DoesNotContain("\"style\"", TextViewDeck.Json(presentation, DetailLevel.Style, 257, 2));
    }

    [TestMethod]
    [Requirement("FR-TXT-422")]
    public void Style_IsWrittenAsTheOperationsReadIt()
    {
        using Presentation presentation = TextViewDeck.New();
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(presentation, """
            { "ops": [ { "op": "setParagraphFormat", "targets": [ "slide:257/shape:2/text/para:1" ], "format": { "alignment": "justify", "lineSpacing": { "percent": 90 },
              "spaceBefore": { "points": 6 }, "marginLeft": "27pt", "indent": "-13.5pt" } } ] }
            """);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.Contains(
            "\"format\":{\"alignment\":\"justify\",\"lineSpacing\":{\"percent\":90},\"spaceBefore\":{\"points\":6},\"marginLeft\":\"27pt\",\"indent\":\"-13.5pt\"}",
            TextViewDeck.Json(presentation, DetailLevel.Style, 257, 1));
    }

    private static Paragraph AddParagraph(Presentation presentation)
    {
        Paragraph paragraph = ((AutoShape)presentation.Slides[1].Shapes.Shapes[0]).TextBody!.AddParagraph();
        paragraph.EndProperties.Size = Length.FromPoints(12);
        return paragraph;
    }
}
