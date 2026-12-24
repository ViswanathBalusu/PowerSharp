// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Builder;
using PowerSharp.Import.Markdown.Mapping;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Mapping;

/// <summary>Tests of the directives in comments (T40.11.05, FR-ENH-064).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-064")]
public sealed class DirectiveMapperTests
{
    [TestMethod]
    public async Task Notes_OverSeveralLinesBecomeTheSpeakerNotes()
    {
        OutlineResult result = await OutlineMapper.MapAsync("## A\n\ntext\n\n<!-- notes:\n  First line.\n\n  Second: line.\n-->\n\n## B\n\nmore\n");

        Assert.AreEqual("First line.\n\nSecond: line.", result.Outline.Slides[0].Notes);
        Assert.AreEqual("text", result.Outline.Slides[0].Body);
        Assert.IsNull(result.Outline.Slides[1].Notes);
        Assert.IsEmpty(result.Notes);
    }

    [TestMethod]
    [DataRow("## A\n\n<!-- layout: Two Content -->\n")]
    [DataRow("## A\n\n<!--LAYOUT:Two Content-->\n")]
    [DataRow("## A\n\ntext <!-- layout: Two Content --> more\n")]
    [DataRow("## A\n\n- item\n\n  <!-- layout: Two Content -->\n")]
    [DataRow("## A\n\n> said\n>\n> <!-- layout: Two Content -->\n")]
    [DataRow("## A\n\n<!-- other --><!-- layout: Two Content -->\n")]
    public async Task Layout_IsFoundWhereverTheCommentIs(string markdown)
    {
        OutlineResult result = await OutlineMapper.MapAsync(markdown);

        Assert.AreEqual("Two Content", result.Outline.Slides.Single().Layout);
        Assert.IsEmpty(result.Notes);
    }

    [TestMethod]
    public async Task SeveralDirectives_JoinTheNotesAndKeepTheFirstLayout()
    {
        OutlineResult result = await OutlineMapper.MapAsync("---\ntitle: X\n---\n## A\n\n<!-- notes: one -->\n\n<!-- layout: L1 -->\n\n<!-- notes: two -->\n\n<!-- layout: L2 -->\n\n<!-- layout: -->\n");
        OutlineSlide slide = result.Outline.Slides.Single();

        Assert.AreEqual("one\ntwo", slide.Notes);
        Assert.AreEqual("L1", slide.Layout);
        Assert.AreEqual("12,14", string.Join(',', result.Notes.Select(static note => note.Line)));
        Assert.Contains("'L2'", result.Notes[0].Message);
    }

    [TestMethod]
    public async Task OtherComments_AreIgnored()
    {
        OutlineResult result = await OutlineMapper.MapAsync("<!-- a remark -->\n\n# Deck\n\n<!-- TODO: check -->\n\n## A\n\ntext\n\n<!-- see http://example.org -->\n");

        Assert.AreEqual(2, result.Outline.Slides.Count);
        Assert.AreEqual(SlideKind.Title, result.Outline.Slides[0].Kind);
        Assert.AreEqual("Deck", result.Outline.Title);
        Assert.IsTrue(result.Outline.Slides.All(static slide => slide.Notes is null && slide.Layout is null));
        Assert.IsEmpty(result.Notes);
        Assert.IsEmpty((await OutlineMapper.MapAsync("<!-- only a remark -->\n")).Outline.Slides);
    }

    [TestMethod]
    public async Task OtherHtml_IsStillReported()
    {
        OutlineResult result = await OutlineMapper.MapAsync("## A\n\n<div>x</div>\n\n<!-- notes: n --> tail\n\n<!-- notes: never closed\n");

        Assert.AreEqual("n", result.Outline.Slides.Single().Notes);
        Assert.AreEqual(3, result.Notes.Count);
    }

    [TestMethod]
    [DataRow(MarkdownSplitOn.Auto, "Title")]
    [DataRow(MarkdownSplitOn.Heading1, null)]
    [DataRow(MarkdownSplitOn.ThematicBreak, "Title")]
    public async Task DirectivesBeforeTheFirstHeading_BelongToTheFirstSlide(MarkdownSplitOn splitOn, string? kind)
    {
        OutlineResult result = await OutlineMapper.MapAsync("<!-- layout: Cover -->\n\n<!-- notes: hello -->\n\n# Deck\n\nby me\n", new MarkdownImportOptions { SplitOn = splitOn });
        OutlineSlide slide = result.Outline.Slides.Single();

        Assert.AreEqual("Deck", slide.Title);
        Assert.AreEqual("Cover", slide.Layout);
        Assert.AreEqual("hello", slide.Notes);
        Assert.AreEqual(kind, slide.Kind?.ToString());
    }

    [TestMethod]
    public async Task ASlideOfDirectivesOnly_StaysBetweenItsBreaks()
    {
        DeckOutline outline = (await OutlineMapper.MapAsync("# A\n\n---\n\n<!-- layout: Blank -->\n\n---\n\n# B\n")).Outline;

        Assert.AreEqual("A,,B", string.Join(',', outline.Slides.Select(static slide => slide.Title)));
        Assert.AreEqual("Blank", outline.Slides[1].Layout);
    }

    [TestMethod]
    [Requirement("FR-AIX-014")]
    public async Task TextOfTheSource_IsEscapedInMessages()
    {
        string reversed = "x" + (char)0x202E + "y";
        OutlineResult result = await OutlineMapper.MapAsync("## A\n\n<!-- layout: L1 -->\n\n<!-- layout: " + reversed + " -->\n\n![a](" + reversed + ".png)\n");

        Assert.AreEqual(2, result.Notes.Count);
        Assert.IsTrue(result.Notes.All(static note => note.Message.Contains(@"x\u202Ey", StringComparison.Ordinal)));
    }
}
