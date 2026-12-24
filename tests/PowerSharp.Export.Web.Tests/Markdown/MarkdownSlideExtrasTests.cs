// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Markdown;

/// <summary>Notes, comments, hidden slides and slide numbers (T30.20.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-242")]
[Requirement("FR-WEB-243")]
[Requirement("FR-WEB-244")]
[Requirement("FR-WEB-245")]
public sealed class MarkdownSlideExtrasTests
{
    private const string Start = "# Presentation\n\n## Slide 1\n\n";

    private static readonly DateTimeOffset s_date = new(2026, 1, 2, 23, 4, 5, TimeSpan.FromHours(9));
    private static readonly MarkdownEscaper s_escaper = new(MarkdownFlavors.Get(MarkdownFlavor.Default));

    [TestMethod]
    [DataRow("Slide {0}", "*Slide 3*")]
    [DataRow("{0} / {1}", "*3 / 12*")]
    [DataRow("{1}{0}", "*123*")]
    [DataRow("{{{0}}}", "*{3}*")]
    [DataRow("{{0}}", "*{0}*")]
    [DataRow("*{0}* <b>", "*\\*3\\* &lt;b>*")]
    [DataRow(" - {0} ", "*- 3*")]
    [DataRow("", null)]
    [DataRow("  ", null)]
    public void TheNumberLine_FollowsTheFormat(string format, string? expected)
    {
        Assert.AreEqual(expected, MarkdownSlideExtras.NumberLine(format, 3, 12, s_escaper));
    }

    [TestMethod]
    public void NumberLines_FollowEveryHeading_AndHiddenSlidesAreMarked()
    {
        using Presentation deck = HtmlDeck.Create(["a"], ["b"], ["c"]);
        deck.Slides[1].Hidden = true;
        var options = new MarkdownExportOptions { ShowSlideNumbers = true, SlideNumberFormat = "{0} of {1}" };

        Assert.AreEqual("# Presentation\n\n## Slide 1\n\n*1 of 3*\n\na\n\n## Slide 3\n\n*3 of 3*\n\nc\n", deck.ToMarkdown(options));
        Assert.AreEqual(
            "# Presentation\n\n## Slide 1\n\n*1 of 3*\n\na\n\n## Slide 2 (hidden)\n\n*2 of 3*\n\nb\n\n## Slide 3\n\n*3 of 3*\n\nc\n",
            deck.ToMarkdown(options with { IncludeHiddenSlides = true }));
    }

    [TestMethod]
    public void Notes_AreQuoted_WithTheirListsAndBreaks()
    {
        using Presentation deck = HtmlDeck.Create(["a"]);
        TextBody notes = deck.Slides[0].EnsureNotes().NotesText!;
        notes.SetText("# Say");
        _ = notes.Paragraphs[0].AppendLineBreak();
        _ = notes.Paragraphs[0].AppendRun("> this");
        for (int i = 0; i < 2; i++)
        {
            notes.AddParagraph("point").Properties.Bullet = new Bullet.Character("-");
        }

        Assert.AreEqual(Start + "a\n\n> **Notes**\n>\n> \\# Say\\\n> \\> this\n>\n> - point\n> - point\n", deck.ToMarkdown());
        Assert.AreEqual(Start + "a\n", deck.ToMarkdown(new MarkdownExportOptions { IncludeNotes = false }));
    }

    [TestMethod]
    public void NotesWithoutText_AreNotWritten()
    {
        using Presentation deck = HtmlDeck.Create(["a"]);
        deck.Slides[0].EnsureNotes().NotesText!.SetText("  ");

        Assert.AreEqual(Start + "a\n", deck.ToMarkdown());
    }

    [TestMethod]
    public void Comments_HaveTheirAuthorDateAndReplies()
    {
        using Presentation deck = HtmlDeck.Create(["a"]);
        CommentAuthor ann = deck.CommentAuthors.Add("Ann", "A");
        CommentAuthor bob = deck.CommentAuthors.Add("Bob *", "B");
        Comment comment = deck.Slides[0].Comments.Add(ann, "Why\r\nthis?", new CommentOptions { Created = s_date });
        _ = comment.AddReply(bob, "Because", s_date.AddDays(1));
        _ = comment.AddReply(ann, "> ok", s_date.AddDays(2));
        _ = deck.Slides[0].Comments.Add(ann, "Next", new CommentOptions { Created = s_date });

        Assert.AreEqual(
            Start + "a\n\n> **Ann** (2026-01-02): Why this?\n>\n> > **Bob \\*** (2026-01-03): Because\n> >\n> > **Ann** (2026-01-04): > ok\n\n> **Ann** (2026-01-02): Next\n",
            deck.ToMarkdown(new MarkdownExportOptions { IncludeComments = true }));
        Assert.AreEqual(Start + "a\n", deck.ToMarkdown());
    }

    [TestMethod]
    public void AThread_StepsBackOut_AndHasALimitedDepth()
    {
        MarkdownComment[] thread = [new(0, "A", null, "a"), new(1, "B", null, "b"), new(2, "", "2026-01-02", "c"), new(1, "", null, "# d")];

        Assert.AreEqual("> **A**: a\n>\n> > **B**: b\n> >\n> > > (2026-01-02): c\n> >\n> > \\# d", MarkdownSlideExtras.Comments(thread, s_escaper));

        // Replies to replies without end must not make a line longer each time.
        MarkdownComment[] deep = [.. Enumerable.Range(0, 5000).Select(static level => new MarkdownComment(level, "A", null, "a"))];
        string text = MarkdownSlideExtras.Comments(deep, s_escaper);
        Assert.IsLessThan(5000 * 150, text.Length);
        Assert.HasCount((5000 * 2) - 1, text.Split('\n'));
    }

    [TestMethod]
    public void HostileNamesAndTexts_StayInTheirQuote()
    {
        using Presentation deck = HtmlDeck.Create(["a"]);
        _ = deck.Slides[0].Comments.Add(
            deck.CommentAuthors.Add("**\n\n# <img src=x onerror=alert(1)>", "A"), "x\n\n<script>alert(1)</script>\n[a](javascript:b)\u2028# c", new CommentOptions { Created = s_date });

        Assert.AreEqual(
            Start + "a\n\n> **\\*\\* # &lt;img src=x onerror=alert(1)>** (2026-01-02): x &lt;script>alert(1)&lt;/script> \\[a\\](javascript:b) # c\n",
            deck.ToMarkdown(new MarkdownExportOptions { IncludeComments = true }));
    }
}
