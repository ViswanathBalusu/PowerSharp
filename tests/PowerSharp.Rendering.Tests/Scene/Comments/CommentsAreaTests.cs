// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Comments;

/// <summary>The area with the comments of a slide (T24.10.02, FR-SCN-300, FR-SCN-303, FR-SCN-305).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CommentsAreaTests
{
    internal static DateTimeOffset Created { get; } = new(2024, 1, 15, 10, 30, 0, TimeSpan.Zero);

    [TestMethod]
    [Requirement("FR-SCN-300")]
    [DataRow(CommentsPlacement.None, null, 960f, 540f)]
    [DataRow(CommentsPlacement.Right, null, 1140f, 540f)]
    [DataRow(CommentsPlacement.Bottom, null, 960f, 702f)]
    [DataRow(CommentsPlacement.Right, 100, 1060f, 540f)]
    [DataRow(CommentsPlacement.Bottom, 100, 960f, 640f)]
    public void TheArea_ExtendsThePage(CommentsPlacement placement, int? extent, float width, float height)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var area = new CommentsAreaOptions(extent is { } points ? Length.FromPoints(points) : null);

        ScenePage page = scene.BuildSlide(0, Options(placement, area));

        Assert.AreEqual(new SizeF(width, height), page.DisplayList.PageSize);
    }

    [TestMethod]
    [Requirement("FR-SCN-300")]
    public void LayoutPages_HaveNoArea()
    {
        using var scene = new TestSceneEnvironment(slides: 1);

        ScenePage page = scene.Build(scene.Presentation.Layouts[0], Options(CommentsPlacement.Right));

        Assert.AreEqual(new SizeF(960, 540), page.DisplayList.PageSize);
    }

    [TestMethod]
    [Requirement("FR-SCN-303")]
    public void Entries_HaveNumberAuthorDateTextAndReplies()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Slide slide = scene.Presentation.Slides[0];
        CommentAuthor ada = scene.Presentation.CommentAuthors.Add("Ada", "A");
        Comment first = Add(slide, ada, "First", 10, 20);
        _ = Add(slide, ada, "Second\nline", 10, 40);
        _ = Add(slide, ada, "Third", 10, 60);
        _ = first.AddReply(ada, "Answer", Created);

        TestSceneEnvironment.AssertSnapshot(
            scene.BuildSlide(0, Options(CommentsPlacement.Right, new CommentsAreaOptions(MarkersOnSlide: false)) with { Time = scene.Clock }), "ThreeComments");
    }

    /// <summary>Every comment has a badge, so that the filled paths besides the area count the shown ones.</summary>
    [TestMethod]
    [Requirement("FR-SCN-303")]
    [DataRow(CommentsPlacement.Right)]
    [DataRow(CommentsPlacement.Bottom)]
    public void WhatDoesNotFit_IsCounted(CommentsPlacement placement)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        CommentAuthor ada = scene.Presentation.CommentAuthors.Add("Ada", "A");
        for (int i = 0; i < 40; i++)
        {
            _ = Add(scene.Presentation.Slides[0], ada, "Remark", 10, i);
        }

        ScenePage page = scene.BuildSlide(0, Options(placement, new CommentsAreaOptions(MarkersOnSlide: false)));

        string text = TestSceneEnvironment.Text(page);
        int shown = page.Commands(Opcode.FillPath).Length - 1;
        Assert.IsGreaterThan(2, shown);
        Assert.IsLessThan(40, shown);
        Assert.Contains($"text \"+ {40 - shown} more\"", text);
    }

    /// <summary>The lines of a comment that is higher than the area are cut, and it counts as hidden.</summary>
    [TestMethod]
    [Requirement("FR-SCN-303")]
    public void ALongFirstComment_IsCutAtALine()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        CommentAuthor ada = scene.Presentation.CommentAuthors.Add("Ada", "A");
        _ = Add(scene.Presentation.Slides[0], ada, string.Join('\n', Enumerable.Repeat("Remark", 100)), 0, 0);

        string text = TestSceneEnvironment.Text(scene.BuildSlide(0, Options(CommentsPlacement.Right)));

        Assert.IsGreaterThan(20, text.Split("text \"Remark\"").Length - 1);
        Assert.Contains("text \"+ 1 more\"", text);
    }

    [TestMethod]
    [Requirement("FR-SCN-303")]
    public void Dates_AreInTheLanguageAndTimeZone()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        scene.Presentation.DefaultTextStyle.GetOrCreateLevel(0).DefaultRunProperties.Language = "de-DE";
        var clock = new TestClock(Created);
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(14), "test", "test"));
        _ = Add(scene.Presentation.Slides[0], scene.Presentation.CommentAuthors.Add("Ada", "A"), "Text", 0, 0);

        string text = TestSceneEnvironment.Text(scene.BuildSlide(0, Options(CommentsPlacement.Right) with { Time = clock }));

        Assert.Contains("16.01.2024 00:30", text);
    }

    [TestMethod]
    [Requirement("FR-SCN-305")]
    public void TheArea_IsAnArtifactWithItsBackground()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var area = new CommentsAreaOptions(Background: ColorSpec.FromSrgb(255, 0, 0));

        ScenePage page = scene.BuildSlide(0, Options(CommentsPlacement.Right, area));

        Assert.HasCount(1, page.Commands(Opcode.BeginArtifact));
        Assert.HasCount(1, page.Commands(Opcode.FillPath));
        string text = TestSceneEnvironment.Text(page);
        Assert.Contains("M 960 0 L 1140 0 L 1140 540 L 960 540 Z", text);
        Assert.Contains("rgba(1 0 0 1)", text);
    }

    internal static RenderOptions Options(CommentsPlacement placement, CommentsAreaOptions? area = null)
    {
        return new RenderOptions { PageLayout = new SlidePageLayout { Comments = placement, CommentsArea = area ?? new CommentsAreaOptions() } };
    }

    internal static Comment Add(Slide slide, CommentAuthor author, string text, double x, double y)
    {
        return slide.Comments.Add(author, text, new CommentOptions { Created = Created, Position = new Point2D(Length.FromPoints(x), Length.FromPoints(y)) });
    }
}
