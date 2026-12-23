// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Views;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The text fields of the Outline and Content levels (T11.17.01, spec 11 section 12.1), written by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-400")]
[Requirement("FR-TXT-401")]
public sealed class TextContentViewTests
{
    [TestMethod]
    public void Content_ListsBulletsLinksFieldsAndMathWithTheirRanges()
    {
        using Presentation presentation = TextViewDeck.New();
        long version = presentation.Version;

        // "Revenue grew " has 13 characters and "$E=mc^{2}$", the canonical LaTeX of chapter 19, 10. The numbers go on after the level below; the field shows 1, its stored text is 9.
        Assert.AreEqual(
            """
            {"ref":"slide:256/shape:2/text","role":"shape","paragraphs":[
            {"ref":"slide:256/shape:2/text/para:0","level":0,"text":"Revenue grew $E=mc^{2}$ fast","math":[{"ref":"slide:256/shape:2/text/para:0/math:0","range":[13,23],"latex":"E=mc^{2}","display":false}]},
            {"ref":"slide:256/shape:2/text/para:1","level":0,"bullet":"3.","text":"Plan"},
            {"ref":"slide:256/shape:2/text/para:2","level":1,"bullet":"-","text":"See the report","links":[{"range":[8,14],"action":"url","target":"https://example.com/report"}]},
            {"ref":"slide:256/shape:2/text/para:3","level":0,"bullet":"4.","text":"Page 9","fields":[{"range":[5,6],"type":"slidenum","value":"1"}]}]}
            """.ReplaceLineEndings(string.Empty),
            TextViewDeck.Json(presentation, DetailLevel.Content, 256));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Content_ShowsTheDateOfTheClockOfThePresentation()
    {
        using Presentation presentation = TextViewDeck.New();
        Paragraph last = ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.AddParagraph();
        last.AppendField(FieldType.DateTimeFormat(1)).CachedText = "1/1/2000";

        string json = TextViewDeck.Json(presentation, DetailLevel.Content, 256, 4);
        Assert.Contains("\"text\":\"1/1/2000\"", json);
        Assert.Contains("\"value\":\"3/5/2026\"", json);
    }

    [TestMethod]
    public void Content_ShowsTheStoredTextOfAnUnknownField()
    {
        using Presentation presentation = TextViewDeck.New();
        Paragraph last = ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.AddParagraph();
        last.AppendField(new FieldType("contoso")).CachedText = "kept";

        Assert.Contains("\"value\":\"kept\"", TextViewDeck.Json(presentation, DetailLevel.Content, 256, 4));
    }

    [TestMethod]
    public void Content_ShowsNoBulletOnAnEmptyParagraph()
    {
        using Presentation presentation = TextViewDeck.New();
        Paragraph last = ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.AddParagraph();
        last.Properties.Bullet = new Bullet.Character("-");

        Assert.DoesNotContain("\"bullet\"", TextViewDeck.Json(presentation, DetailLevel.Content, 256, 4));
    }

    [TestMethod]
    public void Outline_GivesATitleOnOneLine()
    {
        using Presentation presentation = TextViewDeck.New();
        TextBody title = TitleOf(presentation);
        Paragraph paragraph = title.Paragraphs[0];
        _ = paragraph.AppendRun("Results");
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("of the year");
        _ = title.AddParagraph("2026");

        Assert.Contains("\"title\":\"Results of the year 2026\"", presentation.Describe(new DescribeOptions(DetailLevel.Outline)).Deck.ToString());
    }

    [TestMethod]
    [DataRow(200, 200)]
    [DataRow(201, 200)]
    public void Outline_CutsATitleAt200Characters(int length, int expected)
    {
        using Presentation presentation = TextViewDeck.New();
        _ = TitleOf(presentation).Paragraphs[0].AppendRun(new string('a', length));

        Assert.Contains("\"title\":\"" + new string('a', expected) + "\"", presentation.Describe(new DescribeOptions(DetailLevel.Outline)).Deck.ToString());
    }

    [TestMethod]
    public void Outline_NeverCutsATitleInsideASurrogatePair()
    {
        using Presentation presentation = TextViewDeck.New();
        _ = TitleOf(presentation).Paragraphs[0].AppendRun(new string('a', 199) + "\U0001F600");

        Assert.Contains("\"title\":\"" + new string('a', 199) + "\"", presentation.Describe(new DescribeOptions(DetailLevel.Outline)).Deck.ToString());
    }

    [TestMethod]
    [Requirement("FR-TXT-405")]
    public void Content_UnderABudgetIsCutBetweenParagraphs()
    {
        using Presentation presentation = TextViewDeck.New();
        int whole = HeuristicTokenEstimator.Default.Count(presentation.Describe().ToJson());

        string cut = presentation.Describe(new DescribeOptions { MaxTokens = whole - 60 }).ToJson();

        // The first paragraph is there as a whole, the last one is not, and the text body says that it is cut.
        Assert.IsLessThanOrEqualTo(whole - 60, HeuristicTokenEstimator.Default.Count(cut));
        Assert.Contains("\"text\":\"Revenue grew $E=mc^{2}$ fast\"", cut);
        Assert.DoesNotContain("slide:256/shape:2/text/para:3", cut);
        Assert.Contains("\"truncated\":true", cut);
    }

    private static TextBody TitleOf(Presentation presentation)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[1]);
        return ((AutoShape)slide.Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderType.Title)).EnsureTextBody();
    }
}
