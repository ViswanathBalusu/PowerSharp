// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Comments;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Handouts;

/// <summary>The pages with comments after a handout (T24.11.05, FR-SCN-325).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HandoutCommentPagesTests
{
    private static readonly RenderOptions s_options = new() { PageLayout = new HandoutPageLayout { IncludeCommentPages = true } };

    /// <summary>An entry of two lines of 9 points is about 27 points high with its gap, and a page of 720 points has 626.4 for them.</summary>
    [TestMethod]
    [Requirement("FR-SCN-325")]
    [DataRow(0, 0)]
    [DataRow(3, 1)]
    [DataRow(60, 3)]
    public void Pages_FollowTheSlides(int comments, int expected)
    {
        using TestSceneEnvironment scene = CreateDeck(comments);
        using RenderSession session = scene.NewSession(s_options);

        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];

        Assert.HasCount(1 + expected, pages);
        CollectionAssert.AreEqual(Enumerable.Range(0, pages.Length).ToArray(), pages.Select(static page => page.Index).ToArray());
        ScenePage[] built = [.. pages.Select(page => session.BuildPage(page))];
        Assert.IsNotEmpty(built[0].Commands(Opcode.DrawList));
        Assert.IsTrue(built.Skip(1).All(static page => page.Commands(Opcode.DrawList).Length == 0));

        // Every comment is on one of the pages once, in the order of the collector: by its place on the slide.
        Assert.AreEqual(
            string.Join(' ', Enumerable.Range(1, comments).Select(static i => i.ToString("00", CultureInfo.InvariantCulture))),
            string.Join(' ', built.Skip(1).SelectMany(Words).Where(static word => word.StartsWith('n')).Select(static word => word[1..])));
        foreach (ScenePage page in built.Skip(1))
        {
            RectangleF bounds = BoundsOf(page);
            Assert.IsGreaterThan(44f, bounds.Y);
            Assert.IsLessThan(676f, bounds.Bottom);
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => session.BuildPage(pages[0] with { Index = pages.Length }));
    }

    [TestMethod]
    [Requirement("FR-SCN-325")]
    public void SlidesWithComments_HaveAHeadingInTheOrderOfTheSelection()
    {
        using var scene = new TestSceneEnvironment(slides: 3) { Fonts = TestFonts.Provider };
        CommentAuthor ada = scene.Presentation.CommentAuthors.Add("Ada", "A");
        Comment first = Add(scene.Presentation.Slides[0], ada, "one", 1);
        _ = first.AddReply(ada, "reply", CommentsAreaTests.Created);
        _ = Add(scene.Presentation.Slides[2], ada, "three", 1);
        using RenderSession session = scene.NewSession(s_options with { Time = scene.Clock });

        PageRef[] pages = [.. session.GetPages(PageSelection.Slides(2, 1, 0))];

        Assert.HasCount(2, pages);
        string text = string.Join(' ', Words(session.BuildPage(pages[1])).Where(static word => char.IsAsciiLetter(word[0]) || word.Length == 1));
        Assert.AreEqual("Slide 3 1 Ada AM three Slide 1 1 Ada AM one Ada AM reply", text);
        Assert.AreNotEqual(pages[1], session.GetPages(PageSelection.AllSlides)[1]);
    }

    /// <summary>A comment that is higher than a page is divided between lines.</summary>
    [TestMethod]
    [Requirement("FR-SCN-325")]
    public void ALongComment_ContinuesOnTheNextPage()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        _ = Add(scene.Presentation.Slides[0], scene.Presentation.CommentAuthors.Add("Ada", "A"), string.Join('\n', Enumerable.Range(1, 100).Select(static i => $"n{i}")), 1);
        using RenderSession session = scene.NewSession(s_options);

        PageRef[] pages = [.. session.GetPages(PageSelection.AllSlides)];

        Assert.HasCount(3, pages);
        string[][] words = [.. pages.Skip(1).Select(page => Words(session.BuildPage(page)).Where(static word => word.StartsWith('n')).ToArray())];
        Assert.IsGreaterThan(40, words[0].Length);
        CollectionAssert.AreEqual(Enumerable.Range(1, 100).Select(static i => $"n{i}").ToArray(), words.SelectMany(static page => page).ToArray());
    }

    [TestMethod]
    public void WithoutTheOption_ThereAreNone()
    {
        using TestSceneEnvironment scene = CreateDeck(3);
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout() });

        Assert.HasCount(1, session.GetPages(PageSelection.AllSlides));
    }

    private static TestSceneEnvironment CreateDeck(int comments)
    {
        var scene = new TestSceneEnvironment(slides: 2) { Fonts = TestFonts.Provider };
        CommentAuthor ada = scene.Presentation.CommentAuthors.Add("Ada", "A");

        // The last one of the list is the highest on the slide.
        for (int i = comments; i > 0; i--)
        {
            _ = Add(scene.Presentation.Slides[1], ada, "n" + i.ToString("00", CultureInfo.InvariantCulture), i);
        }

        return scene;
    }

    private static Comment Add(Slide slide, CommentAuthor author, string text, double y)
    {
        return slide.Comments.Add(author, text, new CommentOptions { Created = CommentsAreaTests.Created, Position = new Point2D(Length.Zero, Length.FromPoints(y)) });
    }

    private static IEnumerable<string> Words(ScenePage page)
    {
        return page.Commands(Opcode.DrawGlyphRun)
            .SelectMany(command => ((GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun]).SourceText.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static RectangleF BoundsOf(ScenePage page)
    {
        Command[] commands = page.DisplayList.Commands.ToArray();
        return Enumerable.Range(0, commands.Length).Where(i => commands[i].Opcode == Opcode.DrawGlyphRun).Select(i => page.DisplayList.CommandBounds[i]).Aggregate(static (all, next) => RectangleF.Union(all, next));
    }
}
