// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests;

/// <summary>
/// Tests of the three Markdown export types (T30.18.03, FR-WEB-233, FR-WEB-234, FR-WEB-235): what each type keeps of a slide, the order
/// of the content, the picture of the whole slide of <c>Visual</c> and the way a picture is written. Every expected text is written out
/// in full, not computed by the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-233")]
[Requirement("FR-WEB-234")]
[Requirement("FR-WEB-235")]
public sealed class MarkdownExportTypesTests
{
    private static readonly int[] s_firstAndThird = [1, 3];

    private static MarkdownTextShape Text(string text)
    {
        return new MarkdownTextShape([new MarkdownParagraph([text])]);
    }

    private static MarkdownTextShape Bullet(string text)
    {
        return new MarkdownTextShape([new MarkdownParagraph([text], MarkdownListKind.Bulleted)]);
    }

    private static MarkdownPictureShape Picture(string alt, string? link)
    {
        return new MarkdownPictureShape(new MarkdownPicture(alt, link));
    }

    private static MarkdownExportOptions Of(MarkdownExportType type)
    {
        return new MarkdownExportOptions { ExportType = type };
    }

    private static string Render(
        Presentation presentation,
        MarkdownExportType type,
        Func<Slide, IReadOnlyList<MarkdownShape>?>? bodyOf = null,
        Func<Slide, MarkdownPicture?>? imageOf = null,
        Func<Slide, string?>? titleOf = null)
    {
        return MarkdownExport.Render(presentation, Of(type), titleOf, CancellationToken.None, out MarkdownDeck _, bodyOf, imageOf);
    }

    // A slide with text, a picture, a list and another picture, in this reading order.
    private static IReadOnlyList<MarkdownShape>? Mixed(Slide slide)
    {
        return slide.Number == 1
            ? [Text("Intro"), Picture("Chart", "images/a1b2c3.png"), Bullet("point"), Picture("Logo", "images/d4e5f6.svg")]
            : null;
    }

    // ------------------------------------------------------------------ what each type keeps

    [TestMethod]
    [DataRow(MarkdownExportType.TextOnly, false, true)]
    [DataRow(MarkdownExportType.TextOnly, true, false)]
    [DataRow(MarkdownExportType.Sequential, false, true)]
    [DataRow(MarkdownExportType.Sequential, true, true)]
    [DataRow(MarkdownExportType.Visual, false, true)]
    [DataRow(MarkdownExportType.Visual, true, false)]
    public void Includes_FollowsTheTableOfTheTypes(MarkdownExportType type, bool picture, bool expected)
    {
        MarkdownContentKind kind = picture ? MarkdownContentKind.Picture : MarkdownContentKind.Text;

        Assert.AreEqual(expected, MarkdownExportTypes.Includes(type, kind));
    }

    [TestMethod]
    public void HasSlideImage_IsTrueOnlyForVisual()
    {
        Assert.IsFalse(MarkdownExportTypes.HasSlideImage(MarkdownExportType.TextOnly));
        Assert.IsFalse(MarkdownExportTypes.HasSlideImage(MarkdownExportType.Sequential));
        Assert.IsTrue(MarkdownExportTypes.HasSlideImage(MarkdownExportType.Visual));
    }

    [TestMethod]
    public void Select_DropsPicturesOfTextOnlyAndVisual_AndKeepsTheOrderOfTheRest()
    {
        MarkdownShape a = Text("a");
        MarkdownShape p = Picture("p", null);
        MarkdownShape b = Bullet("b");
        MarkdownShape[] shapes = [p, a, p, b, p];

        foreach (MarkdownExportType type in new[] { MarkdownExportType.TextOnly, MarkdownExportType.Visual })
        {
            IReadOnlyList<MarkdownShape>? kept = MarkdownExportTypes.Select(type, shapes);

            Assert.IsNotNull(kept);
            Assert.HasCount(2, kept);
            Assert.AreSame(a, kept[0]);
            Assert.AreSame(b, kept[1]);
        }
    }

    [TestMethod]
    public void Select_OfSequential_KeepsEverything_AndNothingIsCopied()
    {
        MarkdownShape[] shapes = [Text("a"), Picture("p", null)];

        Assert.AreSame(shapes, MarkdownExportTypes.Select(MarkdownExportType.Sequential, shapes));
    }

    [TestMethod]
    public void Select_WithoutPictures_ReturnsTheSameList_AndNullStaysNull()
    {
        MarkdownShape[] shapes = [Text("a"), Bullet("b")];

        Assert.AreSame(shapes, MarkdownExportTypes.Select(MarkdownExportType.TextOnly, shapes));
        Assert.IsNull(MarkdownExportTypes.Select(MarkdownExportType.TextOnly, null));
    }

    // ------------------------------------------------------------------ the documents

    [TestMethod]
    public void Sequential_WritesTextAndPicturesInReadingOrder()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);

        string markdown = Render(presentation, MarkdownExportType.Sequential, Mixed);

        Assert.AreEqual(
            "# Presentation\n\n## Slide 1\n\nIntro\n\n![Chart](images/a1b2c3.png)\n\n- point\n\n![Logo](images/d4e5f6.svg)\n\n## Slide 2\n",
            markdown);
    }

    [TestMethod]
    public void TextOnly_WritesTheSameTextWithoutThePictures()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);

        string markdown = Render(presentation, MarkdownExportType.TextOnly, Mixed);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\nIntro\n\n- point\n\n## Slide 2\n", markdown);
    }

    [TestMethod]
    public void Visual_WritesTheSlideImageAfterTheHeading_ThenTheTextWithoutThePictureShapes()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);
        Func<Slide, MarkdownPicture?> imageOf = slide => new MarkdownPicture("Slide " + slide.Number, "images/slide-" + slide.Number + ".png");

        string markdown = Render(presentation, MarkdownExportType.Visual, Mixed, imageOf);

        Assert.AreEqual(
            "# Presentation\n\n## Slide 1\n\n![Slide 1](images/slide-1.png)\n\nIntro\n\n- point\n\n## Slide 2\n\n![Slide 2](images/slide-2.png)\n",
            markdown);
    }

    [TestMethod]
    public void Visual_WithTitlesAndHiddenSlides_PutsTheImageBetweenTheHeadingAndTheText()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2, hidden: [2]);
        var options = new MarkdownExportOptions { ExportType = MarkdownExportType.Visual, IncludeHiddenSlides = true };
        Func<Slide, MarkdownPicture?> imageOf = slide => new MarkdownPicture("Slide " + slide.Number, "s" + slide.Number + ".svg");
        Func<Slide, IReadOnlyList<MarkdownShape>?> bodyOf = slide => [Text("text " + slide.Number)];
        Func<Slide, string?> titleOf = slide => slide.Number == 1 ? "Welcome" : "Backup";

        string markdown = MarkdownExport.Render(presentation, options, titleOf, CancellationToken.None, out MarkdownDeck _, bodyOf, imageOf);

        Assert.AreEqual(
            "# Welcome\n\n## Welcome\n\n![Slide 1](s1.svg)\n\ntext 1\n\n## Backup (hidden)\n\n![Slide 2](s2.svg)\n\ntext 2\n",
            markdown);
    }

    [TestMethod]
    public void Visual_WithoutAnImageSource_WritesTheTextOnly()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);

        string markdown = Render(presentation, MarkdownExportType.Visual, Mixed);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\nIntro\n\n- point\n\n## Slide 2\n", markdown);
    }

    [TestMethod]
    public void TheSlideImageIsAskedForOnlyByVisual()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);
        int calls = 0;
        Func<Slide, MarkdownPicture?> imageOf = slide =>
        {
            calls++;
            return new MarkdownPicture("x", "x.png");
        };

        _ = Render(presentation, MarkdownExportType.TextOnly, imageOf: imageOf);
        _ = Render(presentation, MarkdownExportType.Sequential, imageOf: imageOf);
        Assert.AreEqual(0, calls);

        _ = Render(presentation, MarkdownExportType.Visual, imageOf: imageOf);
        Assert.AreEqual(2, calls, "One image for each slide that is written.");
    }

    [TestMethod]
    public void Visual_DoesNotAskForTheImageOfAHiddenSlideThatIsLeftOut()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(3, hidden: [2]);
        var asked = new List<int>();
        Func<Slide, MarkdownPicture?> imageOf = slide =>
        {
            asked.Add(slide.Number);
            return null;
        };

        _ = Render(presentation, MarkdownExportType.Visual, imageOf: imageOf);

        CollectionAssert.AreEqual(s_firstAndThird, asked);
    }

    [TestMethod]
    public void EveryType_OfADeckWithoutContent_WritesTheSkeleton()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);

        foreach (MarkdownExportType type in Enum.GetValues<MarkdownExportType>())
        {
            Assert.AreEqual("# Presentation\n\n## Slide 1\n\n## Slide 2\n", presentation.ToMarkdown(Of(type)), type.ToString());
        }
    }

    [TestMethod]
    public void SaveAsMarkdown_WithEachType_WritesTheSameFileAsToMarkdown()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);

        foreach (MarkdownExportType type in Enum.GetValues<MarkdownExportType>())
        {
            var output = new MemoryExportOutput();

            MarkdownExportResult result = MarkdownExport.Save(presentation, output, Of(type), titleOf: null, CancellationToken.None, Mixed);

            string expected = MarkdownExport.Render(presentation, Of(type), titleOf: null, CancellationToken.None, out MarkdownDeck _, Mixed);
            Assert.AreEqual(expected, Encoding.UTF8.GetString(output.Files["presentation.md"].Span), type.ToString());
            Assert.AreEqual(2, result.Summary.PageCount);
        }
    }

    // ------------------------------------------------------------------ a deck read from the model

    private static Presentation RealDeck()
    {
        Presentation deck = HtmlDeck.Create(["A"]);
        Slide slide = deck.Slides[0];
        AutoShape box = HtmlDeck.Shape(deck, 0, 0);
        box.TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;
        Pictures.PresentationImage image = deck.Images.Add(HtmlDeck.Png(4, 4));
        _ = slide.Shapes.Shapes.AddPicture(image.Reference, HtmlDeck.Box(10, 100, 72, 36));
        _ = HtmlDeck.AddTable(slide, [["H1", "H|2"], ["a", "b"]]);
        slide.EnsureNotes().NotesText!.SetText("Say this");
        _ = slide.Comments.Add(deck.CommentAuthors.Add("Ann", "A"), "Why?", new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) });
        return deck;
    }

    private static MarkdownExportOptions Real(MarkdownExportType type)
    {
        return new MarkdownExportOptions { ExportType = type, IncludeComments = true, Rendering = HtmlDeck.Hermetic() };
    }

    [TestMethod]
    public void TextOnly_OfADeck_HasTextTablesNotesAndComments()
    {
        using Presentation deck = RealDeck();

        string markdown = deck.ToMarkdown(Real(MarkdownExportType.TextOnly));

        Assert.AreEqual(
            "# Presentation\n\n## Slide 1\n\n**A**\n\n| H1 | H\\|2 |\n| :--- | :--- |\n| a | b |\n\n> **Notes**\n>\n> Say this\n\n> **Ann** (2026-01-02): Why?\n",
            markdown);
    }

    [TestMethod]
    public void Sequential_OfADeck_SavesThePictures()
    {
        using Presentation deck = RealDeck();
        var output = new MemoryExportOutput();

        MarkdownExportResult result = deck.SaveAsMarkdown(output, Real(MarkdownExportType.Sequential));

        Assert.HasCount(2, result.Files);
        string name = result.Files[1];
        Assert.StartsWith("images/", name);
        Assert.EndsWith(".png", name);
        Assert.Contains("**A**\n\n<img src=\"" + name + "\" alt=\"", Encoding.UTF8.GetString(output.Files["presentation.md"].Span));
    }

    [TestMethod]
    [DataRow(false, ".png")]
    [DataRow(true, ".svg")]
    public void Visual_OfADeck_DrawsEachSlideWithVisualImages(bool isSvg, string extension)
    {
        using Presentation deck = RealDeck();
        var output = new MemoryExportOutput();
        MarkdownExportOptions options = Real(MarkdownExportType.Visual);
        options = isSvg ? options with { VisualImages = Export.Svg.SlideImageFormat.Svg() } : options;

        MarkdownExportResult result = deck.SaveAsMarkdown(output, options);

        Assert.HasCount(2, result.Files);
        Assert.EndsWith(extension, result.Files[1]);
        string markdown = Encoding.UTF8.GetString(output.Files["presentation.md"].Span);
        Assert.Contains("## Slide 1\n\n![Slide 1](" + result.Files[1] + ")\n\n**A**", markdown);
        Assert.DoesNotContain("<img", markdown);
    }

    [TestMethod]
    public void TheImageCallback_GivesTheLink_AndNoFileIsWritten()
    {
        using Presentation deck = RealDeck();
        MarkdownExportOptions options = Real(MarkdownExportType.Sequential) with { ImageSaving = static image => "https://example.org/" + image.MediaType[6..] };

        string markdown = deck.ToMarkdown(options);

        Assert.Contains("<img src=\"https://example.org/png\"", markdown);
    }
    // ------------------------------------------------------------------ the way a picture is written

    [TestMethod]
    public void Picture_WithoutALink_IsWrittenAsItsAlternateTextOnly()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(1);
        Func<Slide, IReadOnlyList<MarkdownShape>?> bodyOf = _ => [Picture("A red car", null), Picture("Empty link", string.Empty)];

        string markdown = Render(presentation, MarkdownExportType.Sequential, bodyOf);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\nA red car\n\nEmpty link\n", markdown);
    }

    [TestMethod]
    public void Picture_WithoutLinkAndAlternateText_IsNotWritten()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(1);
        Func<Slide, IReadOnlyList<MarkdownShape>?> bodyOf = _ => [Picture(" \r\n ", null), Text("after")];

        string markdown = Render(presentation, MarkdownExportType.Sequential, bodyOf);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\nafter\n", markdown);
    }

    [TestMethod]
    public void Picture_AlternateText_HasItsBracketsEscapedAndItsLineBreaksFolded()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(1);
        Func<Slide, IReadOnlyList<MarkdownShape>?> bodyOf = _ => [Picture("Q1 [draft]\r\nsecond line", "a.png")];

        string markdown = Render(presentation, MarkdownExportType.Sequential, bodyOf);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\n![Q1 \\[draft\\] second line](a.png)\n", markdown);
    }

    [TestMethod]
    public void Picture_Link_HasTheCharactersThatEndTheDestinationEncoded()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(1);
        Func<Slide, IReadOnlyList<MarkdownShape>?> bodyOf = _ =>
        [
            Picture("a", "my pic (1).png"),
            Picture("b", "x<y>\\z\t.png"),
            Picture("c", "u\u2028v/\u00FC.png"),
            Picture("d", "https://example.org/a%20b.png?x=1&y=2"),
        ];

        string markdown = Render(presentation, MarkdownExportType.Sequential, bodyOf);

        Assert.AreEqual(
            "# Presentation\n\n## Slide 1\n\n![a](my%20pic%20%281%29.png)\n\n![b](x%3Cy%3E%5Cz%09.png)\n\n![c](u%E2%80%A8v/\u00FC.png)\n\n![d](https://example.org/a%20b.png?x=1&y=2)\n",
            markdown);
    }

    [TestMethod]
    public void Picture_EndsTheListBeforeIt_AndAListAfterItStartsAgain()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(1);
        Func<Slide, IReadOnlyList<MarkdownShape>?> bodyOf = _ => [Bullet("one"), Picture("p", "p.png"), Bullet("two")];

        string markdown = Render(presentation, MarkdownExportType.Sequential, bodyOf);

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\n- one\n\n![p](p.png)\n\n- two\n", markdown);
    }

    [TestMethod]
    public void Export_OfEachType_IsDeterministicAndFreeOfTrailingWhitespace()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(2);
        Func<Slide, MarkdownPicture?> imageOf = slide => new MarkdownPicture("S", "s" + slide.Number + ".png");

        foreach (MarkdownExportType type in Enum.GetValues<MarkdownExportType>())
        {
            string first = Render(presentation, type, Mixed, imageOf);
            string second = Render(presentation, type, Mixed, imageOf);

            Assert.AreEqual(first, second, type.ToString());
            Assert.IsFalse(first.Contains('\r'));
            foreach (string line in first.Split('\n'))
            {
                Assert.AreEqual(line.TrimEnd(' '), line);
            }
        }
    }

    [TestMethod]
    public void Export_WithAnExportTypeThatIsNoMember_IsRefusedWithThePropertyName()
    {
        using Presentation presentation = MarkdownExportTests.DeckBuilder.WithSlides(1);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => presentation.ToMarkdown(Of((MarkdownExportType)3)));

        Assert.AreEqual("ExportType", exception.ParamName);
    }
}
