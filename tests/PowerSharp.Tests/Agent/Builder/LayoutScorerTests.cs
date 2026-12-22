// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>The choice of layouts (T38.08.03). The expected scores are worked out by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-181")]
public sealed class LayoutScorerTests
{
    private static readonly LayoutNeed s_title = new(PieceRole.Title, [10]);

    [TestMethod]
    public void TheHint_ComesBeforeCoverage()
    {
        // The second layout has a placeholder for each piece and none left, but the first has the hint.
        TemplateView view = View(
            Layout("Hint", SlideKind.Bullets, Slot(PlaceholderType.Title), Slot(PlaceholderType.Object), Slot(PlaceholderType.Object)),
            Layout("Exact", SlideKind.Closing, Slot(PlaceholderType.Title), Slot(PlaceholderType.Object)));
        List<LayoutChoice> ranked = LayoutScorer.Rank(view, SlideKind.Bullets, [s_title, new LayoutNeed(PieceRole.Text, [10])]);

        Assert.AreEqual("Hint, Exact", Names(ranked));
        Assert.IsTrue(ranked[0].Score.HintMatch);
        Assert.AreEqual(0.667, ranked[0].Score.Coverage);
        Assert.AreEqual(1, ranked[1].Score.Coverage);
    }

    [TestMethod]
    public void WithoutAHint_CoverageThenCapacityThenOrderDecide()
    {
        // 100 characters on 5 lines: 20 a line. Two paragraphs of 41 characters need 3 lines each: 5 of 6. The large one has 10 lines.
        TemplateView view = View(
            Layout("Spare", SlideKind.Table, Slot(PlaceholderType.Title), Slot(PlaceholderType.Object, 200, 10), Slot(PlaceholderType.Picture)),
            Layout("Small", SlideKind.Table, Slot(PlaceholderType.Title), Slot(PlaceholderType.Object, 100, 5)),
            Layout("Large", SlideKind.Table, Slot(PlaceholderType.Title), Slot(PlaceholderType.Object, 200, 10)),
            Layout("Large again", SlideKind.Table, Slot(PlaceholderType.Title), Slot(PlaceholderType.Object, 200, 10)));
        List<LayoutChoice> ranked = LayoutScorer.Rank(view, SlideKind.Bullets, [s_title, new LayoutNeed(PieceRole.Text, [41, 41])]);

        Assert.AreEqual("Large, Large again, Small, Spare", Names(ranked));
        Assert.AreEqual(0.833, ranked[2].Score.CapacityFit);
    }

    [TestMethod]
    public void ALayoutThatLosesContent_ComesLast()
    {
        TemplateView view = View(
            Layout("Title only", SlideKind.Table, Slot(PlaceholderType.Title)),
            Layout("Content", SlideKind.Bullets, Slot(PlaceholderType.Title), Slot(PlaceholderType.Object)));
        List<LayoutChoice> ranked = LayoutScorer.Rank(view, SlideKind.Table, [s_title, new LayoutNeed(PieceRole.Table, [])]);

        Assert.AreEqual("Content, Title only", Names(ranked));
        Assert.IsFalse(ranked[1].HoldsAll);
    }

    [TestMethod]
    public void Pieces_TakeThePlaceholderThatIsMadeForThem()
    {
        TemplateView view = View(Layout("Mixed", SlideKind.Picture, Slot(PlaceholderType.Object), Slot(PlaceholderType.Picture), Slot(PlaceholderType.Body), Slot(PlaceholderType.CenteredTitle), Slot(PlaceholderType.Footer)));
        LayoutChoice choice = LayoutScorer.Rank(view, SlideKind.Picture, [s_title, new LayoutNeed(PieceRole.Heading, [5], true), new LayoutNeed(PieceRole.Text, [5]), new LayoutNeed(PieceRole.Picture, [])]).Single();

        Assert.AreEqual("3 2 0 1", string.Join(' ', choice.Slots));
        Assert.AreEqual(1, choice.Score.Coverage);
    }

    [TestMethod]
    public void AnOptionalPiece_TakesNoPlaceFromTheOthers()
    {
        TemplateView view = View(Layout("One text", SlideKind.Bullets, Slot(PlaceholderType.Title), Slot(PlaceholderType.Body)));
        LayoutChoice choice = LayoutScorer.Rank(view, SlideKind.Bullets, [s_title, new LayoutNeed(PieceRole.Heading, [5], true), new LayoutNeed(PieceRole.Text, [5])]).Single();

        Assert.AreEqual("0  1", string.Join(' ', choice.Slots));
        Assert.IsTrue(choice.HoldsAll);
    }

    [TestMethod]
    public void AClosingSlide_TakesTheTitleLayout()
    {
        TemplateView view = View(Layout("Title only", SlideKind.Closing, Slot(PlaceholderType.Title)), Layout("Title", SlideKind.Title, Slot(PlaceholderType.CenteredTitle), Slot(PlaceholderType.Subtitle)));
        Assert.AreEqual("Title", LayoutScorer.Rank(view, SlideKind.Closing, [s_title])[0].Score.Name);
    }

    [TestMethod]
    public void VerticalText_IsTheLastChoice()
    {
        TemplateLayout vertical = Layout("Vertical", SlideKind.Bullets, Slot(PlaceholderType.Title), Slot(PlaceholderType.Body, 900, 30)) with { Type = SlideLayoutType.VerticalText };
        TemplateView view = View(vertical, Layout("Content", SlideKind.Table, Slot(PlaceholderType.Title), Slot(PlaceholderType.Object, 20, 1), Slot(PlaceholderType.Object)));
        Assert.AreEqual("Content, Vertical", Names(LayoutScorer.Rank(view, SlideKind.Bullets, [s_title, new LayoutNeed(PieceRole.Text, [200])])));
    }

    private static string Names(List<LayoutChoice> ranked)
    {
        return string.Join(", ", ranked.Select(static choice => choice.Score.Name));
    }

    private static TemplateView View(params TemplateLayout[] layouts)
    {
        using var presentation = Presentation.Create();
        return presentation.DescribeTemplate() with { Layouts = layouts };
    }

    private static TemplateLayout Layout(string name, SlideKind hint, params TemplatePlaceholder[] placeholders)
    {
        return new TemplateLayout { Ref = ElementRef.Parse("layout:1"), Name = name, Type = SlideLayoutType.Custom, Hint = hint, Placeholders = placeholders };
    }

    private static TemplatePlaceholder Slot(PlaceholderType role, int? characters = null, int? lines = null)
    {
        return new TemplatePlaceholder
        {
            Role = role,
            Index = 0,
            Bounds = new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(100), Length.FromPoints(100)),
            CapacityCharacters = characters,
            CapacityLines = lines,
        };
    }
}
