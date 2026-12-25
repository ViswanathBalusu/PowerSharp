// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Markdown;

/// <summary>T30.20.05: the Markdown that the importer reads back, and the report of what it cannot hold. The way back is tested with the importer.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-065")]
public sealed class MarkdownRoundTripWriterTests
{
    private static readonly MarkdownExportOptions s_roundTrip = new() { Profile = MarkdownProfile.PowerSharpRoundTrip };

    [TestMethod]
    public void TheDocument_HasLayoutsNotesCodeAndFormulas()
    {
        using var deck = Presentation.Create();
        deck.Properties.Core.Title = "A \"plan\"";
        SlideLayout titles = Layout(deck, SlideLayoutType.Title);
        SlideLayout content = Layout(deck, SlideLayoutType.SingleObject);

        Slide first = deck.Slides.Add(titles);
        Placeholder(first, PlaceholderType.CenteredTitle).TextBody!.SetText("Plan #1");
        Placeholder(first, PlaceholderType.Subtitle).TextBody!.SetText("by the team");
        first.EnsureNotes().Text = "One line";

        Slide second = deck.Slides.Add(content);
        Placeholder(second, PlaceholderType.Title).TextBody!.SetText("Code");
        AutoShape body = Placeholder(second, PlaceholderType.Object);
        body.TextBody!.SetText("Look:");
        body.TextBody.Paragraphs[0].Properties.Bullet = new Bullet.None();
        AddCode(body.TextBody, "{");
        AddCode(body.TextBody, "  \"a\": 1 }");
        AddCode(body.TextBody, "return;");
        Paragraph formula = body.TextBody.AddParagraph(string.Empty);
        formula.Properties.Bullet = new Bullet.None();
        formula.InsertItem(formula.Items.Count, MathItem.FromLatex("x^{2}", display: true));
        body.CustomData.Tags.Add("POWERSHARP.CODE", "json:2;csharp:1");
        second.EnsureNotes().Text = "Two\nlines";

        MarkdownExportResult result = deck.SaveAsMarkdown(new MemoryExportOutput(), s_roundTrip);

        Assert.AreEqual(
            $"""
            ---
            title: "A \"plan\""
            size: 16:9
            ---

            # Plan #1

            <!-- layout: {titles.Name} -->

            by the team

            <!-- notes: One line -->

            ## Code

            <!-- layout: {content.Name} -->

            Look:

            ```json
            """.ReplaceLineEndings("\n") + "\n{\n  \"a\": 1 }\n```\n\n```csharp\nreturn;\n```\n\n$$x^{2}$$\n\n<!-- notes:\nTwo\nlines\n-->\n",
            deck.ToMarkdown(s_roundTrip));
        Assert.IsEmpty(result.Summary.Diagnostics);
        Assert.AreEqual(2, result.Summary.PageCount);
        Assert.IsTrue(result.FeaturesUsed.Tables);
        Assert.IsFalse(result.FeaturesUsed.InlineHtml);
    }

    [TestMethod]
    public void WhatTheImporterWouldLose_IsReportedWithItsRef()
    {
        using var deck = Presentation.Create();
        Slide slide = AddTitled(deck, "Losses");
        ShapeCollection shapes = slide.Shapes.Shapes;
        AutoShape text = shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "struck");
        text.TextBody!.Paragraphs[0].Runs.First().Properties.Strike = TextStrike.Single;
        AutoShape other = shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "1. no list");
        AutoShape address = shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "www.example.com");
        AutoShape numbered = shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "first");
        numbered.TextBody!.Paragraphs[0].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 1);
        AutoShape after = shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "after the list");
        ChartFrame chart = shapes.AddChart(ChartType.ClusteredColumn, HtmlDeck.Box(0, 0, 300, 200), new NewChartData(["North"], [new NewChartSeries("2025", [1])]));
        SmartArtFrame smartArt = shapes.AddSmartArt(HtmlDeck.Box(0, 0, 300, 200));
        smartArt.Diagram.SetNodes([new SmartArtNodeSpec("Plan")]);
        AutoShape hidden = shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "secret");
        hidden.IsHidden = true;
        _ = shapes.AddPicture(HtmlDeck.AddImage(deck, HtmlDeck.Png(4, 4)), HtmlDeck.Box(0, 0, 72, 72));
        PictureFrame extra = shapes.AddPicture(HtmlDeck.AddImage(deck, HtmlDeck.Png(5, 5)), HtmlDeck.Box(0, 0, 72, 72));
        AddTitled(deck, "Not shown").Hidden = true;

        MarkdownExportResult result = deck.SaveAsMarkdown(new MemoryExportOutput(), s_roundTrip);

        Assert.AreSequenceEqual(
            new[]
            {
                "hiddenSlide " + ElementRef.Of(deck.Slides[1]),
                "textFormat " + ElementRef.Of(text),
                "secondText " + ElementRef.Of(other),
                "text " + ElementRef.Of(other),
                "secondText " + ElementRef.Of(address),
                "text " + ElementRef.Of(address),
                "secondText " + ElementRef.Of(numbered),
                "numberedList " + ElementRef.Of(numbered),
                "secondText " + ElementRef.Of(after),
                "textAfterList " + ElementRef.Of(after),
                "chart " + ElementRef.Of(chart),
                "smartArt " + ElementRef.Of(smartArt),
                "hiddenShape " + ElementRef.Of(hidden),
                "secondPicture " + ElementRef.Of(extra),
            }.Select(static item => "PS3022 " + item).ToArray(),
            result.Summary.Diagnostics.Select(static item => item.Code + " " + item.Arguments[0].Value + " " + item.ElementRef).ToArray());
        Assert.DoesNotContain("secret", deck.ToMarkdown(s_roundTrip));
    }

    [TestMethod]
    public void AChangedCode_KeepsItsOnlyLanguage_AndReportsTheRest()
    {
        using var deck = Presentation.Create();
        Slide slide = AddTitled(deck, "Code");
        AutoShape box = slide.Shapes.Shapes.AddTextBox(HtmlDeck.Box(0, 0, 100, 20), "a");
        box.TextBody!.Paragraphs[0].Runs.First().Properties.Latin = new TextFont("Consolas");
        AddCode(box.TextBody, "b ``` b");
        box.CustomData.Tags.Add("POWERSHARP.CODE", "json:1");

        Assert.Contains("\n````json\na\nb ``` b\n````\n", deck.ToMarkdown(s_roundTrip));

        _ = box.CustomData.Tags.Remove("POWERSHARP.CODE");
        box.CustomData.Tags.Add("POWERSHARP.CODE", "json:1;csharp:2");
        MarkdownExportResult result = deck.SaveAsMarkdown(new MemoryExportOutput(), s_roundTrip);

        Assert.Contains("\n````\na\nb ``` b\n````\n", deck.ToMarkdown(s_roundTrip));
        Assert.AreEqual("codeLanguage", result.Summary.Diagnostics.Single().Arguments[0].Value);

        // A tag that is no list of languages cannot leave the fence.
        _ = box.CustomData.Tags.Remove("POWERSHARP.CODE");
        box.CustomData.Tags.Add("POWERSHARP.CODE", "x\n# y:2");
        Assert.Contains("\n````\na\nb ``` b\n````\n", deck.ToMarkdown(s_roundTrip));
    }

    [TestMethod]
    public void NotesAndNames_CannotEndTheirComments()
    {
        using var deck = Presentation.Create();
        Slide slide = AddTitled(deck, "T");
        slide.Layout!.Name = "a --> # b";
        slide.EnsureNotes().Text = "a --> # b";

        MarkdownExportResult result = deck.SaveAsMarkdown(new MemoryExportOutput(), s_roundTrip);

        Assert.EndsWith("\n\n## T\n\n<!-- notes: a -- > # b -->\n", deck.ToMarkdown(s_roundTrip));
        Assert.AreEqual("layout notes", string.Join(' ', result.Summary.Diagnostics.Select(static item => item.Arguments[0].Value)));
    }

    [TestMethod]
    public void ATable_ReportsWhatItsCellsLose()
    {
        using var deck = Presentation.Create();
        Slide slide = AddTitled(deck, "T");
        Table table = HtmlDeck.AddTable(slide, [["A|B", string.Empty], [string.Empty, "bold"]]);
        table.Options = table.Options with { FirstRow = true };
        table[1, 1].TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;

        MarkdownExportResult result = deck.SaveAsMarkdown(new MemoryExportOutput(), s_roundTrip);

        Assert.EndsWith("\n\n| A\\|B |  |\n| :--- | :--- |\n|  | bold |\n", deck.ToMarkdown(s_roundTrip));
        Assert.AreEqual("cellFormat", result.Summary.Diagnostics.Single().Arguments[0].Value);
    }

    private static SlideLayout Layout(Presentation deck, SlideLayoutType type)
    {
        return deck.Masters[0].Layouts.First(layout => layout.LayoutType == type);
    }

    private static AutoShape Placeholder(Slide slide, PlaceholderType type)
    {
        return slide.Shapes.Shapes.OfType<AutoShape>().First(shape => shape.Placeholder?.Type == type);
    }

    private static Slide AddTitled(Presentation deck, string title)
    {
        Slide slide = deck.Slides.Add(Layout(deck, SlideLayoutType.TitleOnly));
        Placeholder(slide, PlaceholderType.Title).TextBody!.SetText(title);
        return slide;
    }

    private static void AddCode(TextBody body, string line)
    {
        Paragraph paragraph = body.AddParagraph(line);
        paragraph.Properties.Bullet = new Bullet.None();
        paragraph.Runs.First().Properties.Latin = new TextFont("Consolas");
    }
}
