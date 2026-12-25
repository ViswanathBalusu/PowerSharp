// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Rendering.Export;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Markdown;

/// <summary>Repeated spaces, empty lines and line endings (T30.20.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-246")]
[Requirement("FR-WEB-247")]
[Requirement("FR-WEB-248")]
public sealed class MarkdownTextPostProcessorTests
{
    [TestMethod]
    [DataRow(1, "a.b", "a.b")]
    [DataRow(2, "a._b", "a._b")]
    [DataRow(3, "a._.b", "a.__b")]
    [DataRow(4, "a._._b", "a.___b")]
    [DataRow(5, "a._._.b", "a.____b")]
    public void Spaces_BecomeNoBreakSpaces(int count, string alternate, string allButFirst)
    {
        // A point is a space and a low line a no-break space.
        static string Of(string text)
        {
            return text.Replace('.', ' ').Replace('_', '\u00A0');
        }

        string text = "a" + new string(' ', count) + "b";

        Assert.AreEqual(text, MarkdownTextPostProcessor.HandleSpaces(text, RepeatedSpaceHandling.None));
        Assert.AreEqual(Of(alternate), MarkdownTextPostProcessor.HandleSpaces(text, RepeatedSpaceHandling.AlternateToNbsp));
        Assert.AreEqual(Of(allButFirst), MarkdownTextPostProcessor.HandleSpaces(text, RepeatedSpaceHandling.AllButFirstToNbsp));
    }

    [TestMethod]
    [DataRow(MarkdownFlavor.Default, "x &nbsp;y")]
    [DataRow(MarkdownFlavor.Gruber, "x &nbsp;y")]
    [DataRow(MarkdownFlavor.Trello, "x \u00A0y")]
    public void NoBreakSpaces_AreEntitiesWhereTheFlavorHasThem_InEveryPartOfTheDocument(MarkdownFlavor flavor, string expected)
    {
        using Presentation deck = HtmlDeck.Create(["x  y", "x  y"]);
        Slide slide = deck.Slides[0];
        HtmlDeck.Shape(deck, 0, 1).TextBody!.Paragraphs[0].Properties.Bullet = new Bullet.Character("-");
        deck.Properties.Core.Title = "x  y";
        slide.EnsureNotes().NotesText!.SetText("x  y");
        _ = slide.Comments.Add(deck.CommentAuthors.Add("x  y", "A"), "x  y", new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) });
        if (MarkdownFlavors.Get(flavor).Tables)
        {
            _ = HtmlDeck.AddTable(slide, [["x  y"]]);
        }

        string markdown = deck.ToMarkdown(new MarkdownExportOptions
        {
            Flavor = flavor,
            RepeatedSpaces = RepeatedSpaceHandling.AlternateToNbsp,
            IncludeComments = true,
            ShowSlideNumbers = true,
            SlideNumberFormat = "x  y",
        });

        Assert.DoesNotContain("x  y", markdown);
        Assert.HasCount(flavor == MarkdownFlavor.Default ? 9 : 8, markdown.Split(expected), markdown);
    }

    [TestMethod]
    public void EmptyParagraphs_AreEmptyLines_UnlessTheyAreRemoved()
    {
        using Presentation deck = HtmlDeck.Create(["a"]);
        TextBody body = HtmlDeck.Shape(deck, 0, 0).TextBody!;
        _ = body.AddParagraph(string.Empty);
        _ = body.AddParagraph("  ");
        _ = body.AddParagraph("b");

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\na\n\n\n\n\n\nb\n", deck.ToMarkdown());
        Assert.AreEqual("# Presentation\n\n## Slide 1\n\na\n\nb\n", deck.ToMarkdown(new MarkdownExportOptions { RemoveEmptyLines = true }));
    }

    [TestMethod]
    public void EmptyLines_AreCollapsedInEveryBlock_AndNoneEndTheDocument()
    {
        string[] blocks = ["a", "", "```\nx\n\n\n\ny\n```", "", ""];

        Assert.AreEqual("a\n\n```\nx\n\ny\n```\n", MarkdownTextPostProcessor.Finish(blocks, removeEmptyLines: true, MarkdownNewLine.Lf));
        Assert.AreEqual("a\n\n\n\n```\nx\n\n\n\ny\n```\n", MarkdownTextPostProcessor.Finish(blocks, removeEmptyLines: false, MarkdownNewLine.Lf));
        Assert.AreEqual(string.Empty, MarkdownTextPostProcessor.Finish(["", ""], removeEmptyLines: false, MarkdownNewLine.CrLf));
    }

    [TestMethod]
    [DataRow(MarkdownNewLine.CrLf, "\r\n")]
    [DataRow(MarkdownNewLine.Cr, "\r")]
    [DataRow(MarkdownNewLine.Lf, "\n")]
    public void EveryLine_HasTheLineEnding(MarkdownNewLine newLine, string expected)
    {
        using Presentation deck = HtmlDeck.Create(["first"]);
        Paragraph paragraph = HtmlDeck.Shape(deck, 0, 0).TextBody!.Paragraphs[0];
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun("second");
        _ = HtmlDeck.AddTable(deck.Slides[0], [["h"], ["c"]]);
        deck.Slides[0].EnsureNotes().NotesText!.SetText("n");
        var output = new MemoryExportOutput();

        string lf = deck.ToMarkdown();
        string markdown = deck.ToMarkdown(new MarkdownExportOptions { NewLine = newLine });
        _ = deck.SaveAsMarkdown(output, new MarkdownExportOptions { NewLine = newLine });

        Assert.Contains("| h |\n| :--- |\n| c |\n\n> **Notes**\n>\n> n\n", lf);
        Assert.AreEqual(lf.Replace("\n", expected, StringComparison.Ordinal), markdown);
        Assert.AreEqual(markdown, Encoding.UTF8.GetString(output.Files["presentation.md"].Span));
    }
}
