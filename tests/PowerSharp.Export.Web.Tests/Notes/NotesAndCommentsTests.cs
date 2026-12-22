// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Notes;

/// <summary>Speaker notes and comments of a page (S30.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class NotesAndCommentsTests
{
    public required TestContext TestContext { get; set; }

    private static readonly DateTimeOffset s_time = new(2026, 3, 4, 7, 8, 9, TimeSpan.FromHours(2));

    private static Presentation CreateDeck()
    {
        Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        deck.Slides[0].EnsureNotes().Text = "First <note>\rSecond";
        CommentAuthor ann = deck.CommentAuthors.Add("Ann <A>", "AA");
        CommentAuthor nobody = deck.CommentAuthors.Add(string.Empty, string.Empty);
        SlideSize size = deck.SlideSize;
        Comment first = deck.Slides[0].Comments.Add(ann, "Is <this> right?\nReally?", new CommentOptions
        {
            Created = s_time,
            Position = new Point2D(size.Width / 2, size.Height / 4),
            Storage = CommentStorage.Modern,
        });
        _ = first.AddReply(ann, "Yes", s_time.AddMinutes(1));
        _ = deck.Slides[0].Comments.Add(nobody, "Anonymous", new CommentOptions { Created = s_time.AddDays(1), Position = new Point2D(size.Width / 2, size.Height / 2), Storage = CommentStorage.Modern });
        return deck;
    }

    private static HtmlExportOptions With(HtmlSidePlacement notes, HtmlSidePlacement comments = HtmlSidePlacement.None, bool withoutAuthor = true)
    {
        return new HtmlExportOptions { Notes = new HtmlNotesOptions(notes, comments, withoutAuthor) };
    }

    [TestMethod]
    [Requirement("FR-WEB-080")]
    public void Notes_FollowTheSlideThatHasSome()
    {
        using Presentation deck = CreateDeck();

        string page = HtmlDeck.Markup(HtmlDeck.Export(deck, With(HtmlSidePlacement.Below)));
        string without = HtmlDeck.Markup(HtmlDeck.Export(deck));

        Assert.HasCount(1, AsidePattern().Matches(page));
        string notes = ReferencePattern().Replace(AsidePattern().Match(page).Value, string.Empty);
        Assert.AreEqual(
            "<aside class=\"ps-notes\" aria-label=\"Speaker notes\">\n<p class=\"ps-panel-title\" aria-hidden=\"true\">Speaker notes</p>\n<p>First &lt;note&gt;</p>\n<p>Second</p>\n</aside>",
            notes);
        Assert.IsLessThan(page.IndexOf("id=\"slide-2\"", StringComparison.Ordinal), page.IndexOf("<aside", StringComparison.Ordinal));
        Assert.DoesNotContain("ps-beside", page);
        Assert.DoesNotContain("<aside", without);
        Assert.DoesNotContain("First", without);
    }

    [TestMethod]
    [Requirement("FR-WEB-080")]
    public void Aside_IsAColumnOfItsOwn()
    {
        using Presentation deck = CreateDeck();

        string page = HtmlDeck.Export(deck, With(HtmlSidePlacement.Aside, HtmlSidePlacement.Below));
        string markup = HtmlDeck.Markup(page);

        Assert.HasCount(1, Regex.Matches(markup, "class=\"ps-beside\""));
        Assert.Contains(".ps-beside{display:grid", page);
        int comments = markup.IndexOf("class=\"ps-comments\"", StringComparison.Ordinal);
        int notes = markup.IndexOf("class=\"ps-notes\"", StringComparison.Ordinal);
        Assert.IsLessThan(notes, comments);
        Assert.Contains("</section>\n</div>\n<div>\n<aside", markup);
        Assert.AreEqual(Regex.Count(markup, "<div"), Regex.Count(markup, "</div>"));
    }

    [TestMethod]
    [Requirement("FR-WEB-080")]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(320, true)]
    [DataRow(600, true)]
    [DataRow(1280, false)]
    public void NotesBesideTheSlide_AreBelowItOnANarrowPage(int width, bool isBelow)
    {
        using Presentation deck = CreateDeck();

        string page = HtmlDeck.Export(deck, With(HtmlSidePlacement.Aside));
        string[] places = HtmlDeck.MeasureAtWidth(
            page,
            width,
            "(()=>{const s=d.querySelector('.ps-slide-box').getBoundingClientRect(),n=d.querySelector('.ps-notes').getBoundingClientRect();return [s.bottom,s.right,n.top,n.left].map(Math.round).join(';')})()",
            TestContext.CancellationToken).Split(';');
        int[] edges = [.. places.Select(static place => int.Parse(place, System.Globalization.CultureInfo.InvariantCulture))];

        Assert.AreEqual(isBelow, edges[2] >= edges[0], "notes under the slide");
        Assert.AreEqual(!isBelow, edges[3] >= edges[1], "notes beside the slide");
    }

    [TestMethod]
    [Requirement("FR-WEB-081")]
    [Requirement("SR-WEB-006")]
    public void Comments_HaveAuthorTimeTextAndReplies()
    {
        using Presentation deck = CreateDeck();

        string page = HtmlDeck.Markup(HtmlDeck.Export(deck, With(HtmlSidePlacement.None, HtmlSidePlacement.Below)));
        string comments = ReferencePattern().Replace(CommentsPattern().Match(page).Value, string.Empty);

        Assert.AreEqual(
            "<section class=\"ps-comments\" aria-label=\"Comments\">\n<p class=\"ps-panel-title\" aria-hidden=\"true\">Comments</p>\n"
            + "<article id=\"slide-1-comment-1\">\n<p class=\"ps-comment-head\"><span class=\"ps-number\">1</span> <strong>Ann &lt;A&gt;</strong> <time datetime=\"2026-03-04T05:08:09Z\">2026-03-04 05:08 UTC</time></p>\n"
            + "<p>Is &lt;this&gt; right?</p>\n<p>Really?</p>\n"
            + "<article>\n<p class=\"ps-comment-head\"><strong>Ann &lt;A&gt;</strong> <time datetime=\"2026-03-04T05:09:09Z\">2026-03-04 05:09 UTC</time></p>\n<p>Yes</p>\n</article>\n</article>\n"
            + "<article id=\"slide-1-comment-2\">\n<p class=\"ps-comment-head\"><span class=\"ps-number\">2</span> <time datetime=\"2026-03-05T05:08:09Z\">2026-03-05 05:08 UTC</time></p>\n<p>Anonymous</p>\n</article>\n</section>",
            comments);
    }

    [TestMethod]
    [Requirement("FR-WEB-081")]
    public void CommentsWithoutAuthor_CanBeLeftOut()
    {
        using Presentation deck = CreateDeck();

        string page = HtmlDeck.Export(deck, With(HtmlSidePlacement.None, HtmlSidePlacement.Below, withoutAuthor: false));

        Assert.DoesNotContain("Anonymous", page);
        Assert.DoesNotContain("slide-1-comment-2", page);
    }

    [TestMethod]
    [Requirement("FR-WEB-082")]
    public void Markers_AreOnTheSlideAndLeadToTheComments()
    {
        using Presentation deck = CreateDeck();

        string page = HtmlDeck.Export(deck, With(HtmlSidePlacement.None, HtmlSidePlacement.Below), out WebExportResult result);
        MatchCollection markers = MarkerPattern().Matches(HtmlDeck.Markup(page));

        Assert.HasCount(2, markers);
        Assert.Contains("href=\"#slide-1-comment-1\"", markers[0].Value);
        Assert.Contains("aria-label=\"Comment 1\"", markers[0].Value);
        Assert.Contains("left:min(50%,100% - 1.75rem);top:min(25%,100% - 1.75rem)", markers[0].Value);
        Assert.EndsWith(">1</a>", markers[0].Value);
        Assert.Contains("href=\"#slide-1-comment-2\"", markers[1].Value);
        HtmlDeck.AssertAllowed(page, result.ContentSecurityPolicy);
        Assert.IsEmpty(MarkerPattern().Matches(HtmlDeck.Export(deck)));
    }

    [TestMethod]
    [Requirement("FR-WEB-084")]
    public void PageLayouts_MapToPlaces()
    {
        var notes = new NotesPageLayout { Notes = NotesPlacement.BelowTruncated, Comments = CommentsPlacement.Right, CommentsArea = new CommentsAreaOptions { ShowCommentsWithoutAuthor = false } };
        var slide = new SlidePageLayout { Comments = CommentsPlacement.Bottom, CommentsArea = new CommentsAreaOptions { ShowCommentsWithoutAuthor = true } };

        Assert.AreEqual(new HtmlNotesOptions(HtmlSidePlacement.Below, HtmlSidePlacement.Aside, false), HtmlNotesOptions.FromPageLayout(notes));
        Assert.AreEqual(new HtmlNotesOptions(HtmlSidePlacement.None, HtmlSidePlacement.Below, true), HtmlNotesOptions.FromPageLayout(slide));
        Assert.AreEqual(new HtmlNotesOptions(), HtmlNotesOptions.FromPageLayout(new HandoutPageLayout()));
    }

    [GeneratedRegex("<aside.*?</aside>", RegexOptions.Singleline)]
    private static partial Regex AsidePattern();

    [GeneratedRegex("<section class=\"ps-comments\".*?</section>", RegexOptions.Singleline)]
    private static partial Regex CommentsPattern();

    [GeneratedRegex(" data-ref=\"[^\"]*\"")]
    private static partial Regex ReferencePattern();

    [GeneratedRegex("<a [^>]*class=\"ps-marker\"[^>]*>[^<]*</a>")]
    private static partial Regex MarkerPattern();
}
