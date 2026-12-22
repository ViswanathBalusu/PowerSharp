// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Queries;
using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>The default slide is 12192000 by 6858000 EMU, so a row band is 137160 EMU high (spec 34 section 6.6).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-123")]
public sealed class ReadingOrderTests
{
    [TestMethod]
    public void TitleFirst_ThenRowsAndColumns()
    {
        (Presentation presentation, Slide slide) = QueryDeck.Blank();
        QueryDeck.Text(slide, "right 2", 6_000_000, 3_000_000);
        QueryDeck.Text(slide, "left 2", 1_000_000, 3_000_000);
        // Same band (band 8 starts at 1097280): the left one is lower but comes first.
        QueryDeck.Text(slide, "right 1", 6_000_000, 1_100_000);
        QueryDeck.Text(slide, "left 1", 1_000_000, 1_200_000);
        AutoShape title = QueryDeck.Text(slide, "title", 1_000_000, 6_000_000);
        title.Placeholder = new Placeholder(PlaceholderType.Title);

        Assert.AreEqual("title\nleft 1\nright 1\nleft 2\nright 2", Extract(presentation, TextArrangement.ReadingOrder));
        Assert.AreEqual("right 2\nleft 2\nright 1\nleft 1\ntitle", Extract(presentation, TextArrangement.DocumentOrder));
    }

    [TestMethod]
    public void RightToLeft_MirrorsByTheRightEdge()
    {
        (Presentation presentation, Slide slide) = QueryDeck.Blank();
        QueryDeck.Text(slide, "narrow", 4_000_000, 1_000_000, width: 1_000_000);
        QueryDeck.Text(slide, "wide", 1_000_000, 1_000_000, width: 7_000_000);
        AutoShape title = QueryDeck.Text(slide, "title", 0, 5_000_000);
        title.Placeholder = new Placeholder(PlaceholderType.CenteredTitle);

        Assert.AreEqual("title\nwide\nnarrow", Extract(presentation, TextArrangement.ReadingOrder));
        presentation.Settings.RightToLeft = true;
        Assert.AreEqual("title\nwide\nnarrow", Extract(presentation, TextArrangement.ReadingOrder));
        QueryDeck.Text(slide, "far right", 9_000_000, 1_000_000);
        Assert.AreEqual("title\nfar right\nwide\nnarrow", Extract(presentation, TextArrangement.ReadingOrder));
        presentation.Settings.RightToLeft = false;
        Assert.AreEqual("title\nwide\nnarrow\nfar right", Extract(presentation, TextArrangement.ReadingOrder));
    }

    [TestMethod]
    public void RotatedShapes_AndGroupChildren_ArePlacedByTheirSlideBounds()
    {
        (Presentation presentation, Slide slide) = QueryDeck.Blank();
        // 4000000 wide and 200000 high at top 2000000; turned a quarter it spans 100000 to 4100000 vertically.
        AutoShape turned = QueryDeck.Text(slide, "turned", 1_000_000, 2_000_000, 4_000_000, 200_000);
        turned.Transform = new DeclaredTransform(turned.Transform!.Offset, turned.Transform.Extent, Angle.FromDegrees(90), null, null);
        GroupShape group = TraversalDeck.AddGroup(slide, "g");
        QueryDeck.Text(group.Shapes, "low in group", 0, 5_000_000);
        QueryDeck.Text(group.Shapes, "high in group", 0, 0);
        group.RecalculateBounds();
        QueryDeck.Text(slide, "middle", 0, 1_000_000);

        Assert.AreEqual("high in group\nturned\nmiddle\nlow in group", Extract(presentation, TextArrangement.ReadingOrder));
    }

    private static string Extract(Presentation presentation, TextArrangement arrangement)
    {
        return PresentationText.Extract(presentation, new TextExtractionOptions(arrangement)).Slides[0].Text;
    }
}
