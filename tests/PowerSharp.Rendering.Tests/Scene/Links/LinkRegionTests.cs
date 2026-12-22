// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Links;

/// <summary>The link regions in the display list (T24.15.02, FR-SCN-400, spec 24 section 6.16).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LinkRegionTests
{
    private const float Tolerance = 0.01f;

    [TestMethod]
    [Requirement("FR-SCN-400")]
    public void AShape_IsItsOutlineWithTargetTipAndMarker()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "a", 30, 40);
        box.ClickAction = Hyperlink.ToUrl("https://example.com/") with { Tooltip = "tip" };

        LinkRegion link = LinkRegions.Of(scene.BuildSlide(0).DisplayList).Single();

        Assert.AreEqual(LinkTarget.ToUri("https://example.com/", "tip"), link.Target);
        Assert.AreEqual(new LinkQuad(new(30, 40), new(130, 40), new(130, 90), new(30, 90)), link.GetQuads().Single());
        StringAssert.EndsWith(link.ElementRef, "/shape:" + box.Id, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-SCN-400")]
    public void ATurnedEllipse_IsItsOutlineAndOneTurnedQuad()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, TestSceneEnvironment.Box(0, 0, 100, 50));
        shape.Transform = new DeclaredTransform(null, null, Angle.FromDegrees(90), null, null);
        shape.ClickAction = Hyperlink.NextSlide;

        LinkRegion link = LinkRegions.Of(scene.BuildSlide(0).DisplayList).Single();

        // Turned around (50, 25), the top left corner lies at the top right.
        Assert.IsTrue(link.Region.Verbs.Length > 5);
        Vector2 corner = link.GetQuads().Single().TopLeft;
        Assert.AreEqual(75, corner.X, Tolerance);
        Assert.AreEqual(-25, corner.Y, Tolerance);
    }

    /// <summary>The link of a group lies below those of its children, whose own links come later.</summary>
    [TestMethod]
    [Requirement("RR-SCN-015")]
    public void AGroup_ComesBeforeItsChildren()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeTree tree = scene.Presentation.Slides[0].Shapes;
        ShapeCollection shapes = tree.Shapes;
        AutoShape child = TestSceneEnvironment.AddBox(shapes, "a");
        AutoShape other = TestSceneEnvironment.AddBox(shapes, "b", 200, 100);
        GroupShape group = tree.Group([child, other]);
        group.ClickAction = Hyperlink.FirstSlide;
        child.ClickAction = Hyperlink.LastSlide;

        LinkTarget[] targets = [.. LinkRegions.Of(scene.BuildSlide(0).DisplayList).Select(static link => link.Target)];

        CollectionAssert.AreEqual(new[] { LinkTarget.ToAction(NamedAction.FirstPage), LinkTarget.ToAction(NamedAction.LastPage) }, targets);
    }

    /// <summary>A hyperlink on two lines has a region on each, which share one target object; two hyperlinks with one address do not.</summary>
    [TestMethod]
    [Requirement("FR-SCN-147")]
    public void WrappedText_HasARegionForEachLine()
    {
        using TestSceneEnvironment scene = NewTextScene(out AutoShape shape);
        TextBody body = shape.TextBody!;
        var url = Hyperlink.ToUrl("https://example.com/");
        _ = body.Paragraphs[0].AppendRun("before ", Format());
        _ = body.Paragraphs[0].AppendRun("some words that need more than one line of this narrow box", Format(url));
        _ = body.AddParagraph().AppendRun("again", Format(url));
        ScenePage page = scene.BuildSlide(0);

        IReadOnlyList<LinkRegion> links = LinkRegions.Of(page.DisplayList);

        Assert.IsGreaterThan(2, links.Count);
        Assert.IsTrue(links.Take(links.Count - 1).All(link => ReferenceEquals(link.Target, links[0].Target)));
        Assert.AreNotSame(links[0].Target, links[^1].Target);
        Assert.AreEqual(links[0].Target, links[^1].Target);
        float[] tops = [.. links.Select(static link => link.GetQuads().Single().TopLeft.Y)];
        CollectionAssert.AreEqual(tops.Order().Distinct().ToArray(), tops);
        Assert.IsGreaterThan(links[1].GetQuads()[0].TopLeft.X, links[0].GetQuads()[0].TopLeft.X);
    }

    [TestMethod]
    [Requirement("FR-SCN-400")]
    public void CellsAndWordArt_HaveLinks()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [50]);
        TableTestDeck.Write(table[0, 1], "cell");
        table[0, 1].TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.NextSlide;
        Assert.HasCount(1, LinkRegions.Of(TableDrawing.Build(deck).DisplayList));

        using TestSceneEnvironment scene = NewTextScene(out AutoShape shape);
        _ = shape.TextBody!.Paragraphs[0].AppendRun("Bent", Format(Hyperlink.NextSlide));
        shape.TextBody.Properties.Warp = new TextWarp(TextWarpPreset.Plain);

        LinkQuad quad = LinkRegions.Of(scene.BuildSlide(0).DisplayList).Single().GetQuads().Single();

        // The text is stretched to the box at (100, 50) of 100 x 200 points.
        Assert.IsTrue(quad.TopLeft.X >= 99 && quad.BottomRight.X <= 201 && quad.BottomRight.X - quad.TopLeft.X > 90, quad.ToString());
    }

    /// <summary>A layout is drawn from a list that slides share; its links lie on each slide.</summary>
    [TestMethod]
    [Requirement("FR-SCN-401")]
    public void SharedLayouts_KeepTheLinksOfTheOutput()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        TestSceneEnvironment.AddBox(scene.Presentation.Layouts[0].Shapes.Shapes, "home").ClickAction = Hyperlink.ToSlide(scene.Presentation.Slides[2]);
        using RenderSession session = scene.NewSession();
        IReadOnlyList<PageRef> all = session.GetPages(PageSelection.AllSlides);

        int? alone = GetTarget(session.BuildPage(all[0]));
        int?[] some = [.. session.BuildPages([all[1], all[2]], 1, default).Select(GetTarget)];
        ScenePage[] without = [.. session.BuildPages([all[0], all[1]], 1, default)];

        Assert.AreEqual(2, alone);
        CollectionAssert.AreEqual(new int?[] { 1, 1 }, some);
        foreach (ScenePage page in without)
        {
            Assert.IsEmpty(LinkRegions.Of(page.DisplayList));
            Assert.AreEqual("PS2406", page.DroppedLinks.Single().Reason.Code.ToString());
        }

        static int? GetTarget(ScenePage page)
        {
            return LinkRegions.Of(page.DisplayList).Single().Target.PageIndex;
        }
    }

    /// <summary>The slide of a notes page keeps its links, in the place where it is drawn, and jumps lead to notes pages.</summary>
    [TestMethod]
    [Requirement("FR-SCN-401")]
    public void NotesPages_HaveTheLinksOfTheSlideAndTheNotes()
    {
        using var scene = new TestSceneEnvironment(slides: 2) { Fonts = TestFonts.Provider };
        Slide slide = scene.Presentation.Slides[0];
        TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a").ClickAction = Hyperlink.ToSlide(scene.Presentation.Slides[1]);
        TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "beside", -300).ClickAction = Hyperlink.NextSlide;
        slide.EnsureNotes().Text = "note";
        slide.EnsureNotes().NotesText!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/");
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new NotesPageLayout() });

        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
        IReadOnlyList<LinkRegion> links = LinkRegions.Of(page.DisplayList);

        CollectionAssert.AreEquivalent(new[] { LinkTarget.ToPage(1), LinkTarget.ToUri("https://example.com/") }, links.Select(static link => link.Target).ToArray());
        LinkQuad onSlide = links.Single(static link => link.Target.Kind == LinkTargetKind.Page).GetQuads().Single();
        // The place of the slide on the notes master: 960 x 540 points at 0.4875.
        RectangleF image = new(36, 66, 468, 263.25f);
        float scale = image.Width / (float)scene.Presentation.SlideSize.Width.ToPoints();
        Assert.AreEqual(image.X, onSlide.TopLeft.X, Tolerance);
        Assert.AreEqual(image.Y, onSlide.TopLeft.Y, Tolerance);
        Assert.AreEqual(100 * scale, onSlide.BottomRight.X - onSlide.TopLeft.X, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-SCN-402")]
    public void UnsafeLinks_AreReportedAndNotInTheList()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "a");
        box.ClickAction = Hyperlink.RunMacro("m");

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(0, page.DisplayList.Resources.LinkCount);
        scene.Sink.AssertCodes("PS2407");
    }

    [TestMethod]
    public void WithoutEmitLinks_NothingIsWritten()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "a").ClickAction = Hyperlink.RunMacro("m");

        ScenePage page = scene.BuildSlide(0, new RenderOptions { EmitLinks = false });

        Assert.IsEmpty(page.Commands(Opcode.Link).ToArray());
        scene.Sink.AssertCodes();
    }

    [TestMethod]
    public void AFrame_IsOneQuadAndPiecesAreSeveral()
    {
        RectangleF outer = new(0, 0, 10, 10);
        var target = LinkTarget.ToPage(0);

        var frame = new LinkRegion(target, LinkRegionEmitter.GetPath([outer, new RectangleF(2, 2, 6, 6)]), Matrix3x2.Identity, null);
        var pieces = new LinkRegion(target, LinkRegionEmitter.GetPath([new RectangleF(0, 0, 3, 10), new RectangleF(5, 0, 3, 10)]), Matrix3x2.Identity, null);

        Assert.AreEqual(new LinkQuad(new(0, 0), new(10, 0), new(10, 10), new(0, 10)), frame.GetQuads().Single());
        Assert.AreEqual("0 5", string.Join(' ', pieces.GetQuads().Select(static quad => quad.TopLeft.X)));
    }

    private static TestSceneEnvironment NewTextScene(out AutoShape shape)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 100, 200), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        return scene;
    }

    private static RunProperties Format(Hyperlink? link = null)
    {
        return new RunProperties { Language = "en-US", Size = Length.FromPoints(12), Latin = new TextFont(TestFonts.DefaultRegularFamily), ClickHyperlink = link };
    }
}
