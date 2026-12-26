// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Queries;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextBodyQueryTests
{
    [TestMethod]
    [Requirement("FR-LOW-102")]
    public void GetTextBodies_RecursesGroupsAndHonoursTheQuery()
    {
        (_, Slide slide) = QueryDeck.Blank();
        AutoShape first = QueryDeck.Text(slide, "one", 0, 0);
        GroupShape group = TraversalDeck.AddGroup(slide, "g");
        AutoShape child = QueryDeck.Text(group.Shapes, "two", 0, 0);
        AutoShape empty = QueryDeck.Text(slide, "x", 0, 0);
        empty.TextBody!.SetText(string.Empty);
        empty.Placeholder = new Placeholder(PlaceholderType.Body, 1);
        Table table = QueryDeck.AddTable(slide, 1, 2);
        table[0, 0].EnsureTextBody().SetText("a");
        table[0, 1].EnsureTextBody().SetText("b");

        TextBody[] defaults = [first.TextBody!, child.TextBody!, table[0, 0].TextBody!, table[0, 1].TextBody!];
        CollectionAssert.AreEqual(defaults, slide.GetTextBodies().ToArray());
        CollectionAssert.AreEqual(
            new[] { first.TextBody!, child.TextBody!, empty.TextBody! },
            slide.GetTextBodies(new TextBodyQuery { IncludeTableCells = false, IncludeEmptyPlaceholders = true }).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LOW-102")]
    public void GetTextBodies_HasTheNodesOfADiagram_UnlessTheQueryLeavesThemOut()
    {
        (Presentation presentation, Slide slide) = QueryDeck.Blank();
        AutoShape box = QueryDeck.Text(slide, "box", 0, 0);
        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(
            new Rect2D(Length.Zero, Length.Zero, Length.FromInches(4), Length.FromInches(3)), SmartArtLayout.BasicBlockList,
            new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("Plan") { Children = [new SmartArtNodeSpec("Scope")] }, new SmartArtNodeSpec("Build")] });
        TextBody[] nodes = [.. frame.Diagram.GetAllNodes().Select(static node => node.Text)];

        CollectionAssert.AreEqual((TextBody[])[box.TextBody!, .. nodes], slide.GetTextBodies().ToArray());
        CollectionAssert.AreEqual(new[] { box.TextBody! }, slide.GetTextBodies(new TextBodyQuery { IncludeSmartArtNodes = false }).ToArray());
        Assert.HasCount(4, presentation.GetTextBodies(includeMasters: false));
        CollectionAssert.AreEqual(new[] { nodes[1] }, slide.FindTextBodies("Scope", includePlaceholderPrompts: false).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LOW-103")]
    public void GetTextBodies_OfThePresentation_AddsLayoutsAndMastersOnRequest()
    {
        (Presentation presentation, Slide slide) = QueryDeck.Blank();
        AutoShape onSlide = QueryDeck.Text(slide, "s", 0, 0);
        AutoShape onLayout = QueryDeck.Text(slide.Layout!, "layout text", 0, 0);
        AutoShape onMaster = QueryDeck.Text(presentation.Masters[0], "master text", 0, 0);

        CollectionAssert.AreEqual(new[] { onSlide.TextBody! }, presentation.GetTextBodies(includeMasters: false).ToArray());
        List<TextBody> all = [.. presentation.GetTextBodies(includeMasters: true)];
        Assert.AreSame(onSlide.TextBody, all[0]);
        Assert.IsGreaterThanOrEqualTo(1, all.IndexOf(onLayout.TextBody!));
        Assert.IsGreaterThan(all.IndexOf(onLayout.TextBody!), all.IndexOf(onMaster.TextBody!));
    }

    [TestMethod]
    [Requirement("FR-LOW-104")]
    public void FindTextBodies_SearchesPromptsOnlyWhenAsked()
    {
        (_, Slide slide) = QueryDeck.Blank();
        AutoShape hit = QueryDeck.Text(slide, "Needle here", 0, 0);
        QueryDeck.Text(slide, "needle", 0, 0);
        AutoShape prompt = QueryDeck.Text(slide.Layout!, "Click to add Needle", 0, 0);
        prompt.Placeholder = new Placeholder(PlaceholderType.Body, 7);

        CollectionAssert.AreEqual(new[] { hit.TextBody! }, slide.FindTextBodies("Needle", includePlaceholderPrompts: false).ToArray());
        CollectionAssert.AreEqual(
            new[] { hit.TextBody!, prompt.TextBody! },
            slide.FindTextBodies("Needle", includePlaceholderPrompts: true).ToArray());
    }
}
