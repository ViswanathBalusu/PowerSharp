// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.Accessibility;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Accessibility;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-030")]
[Requirement("FR-AIS-170")]
public sealed class AltTextCandidatesTests
{
    [TestMethod]
    public void Find_TakesPicturesChartsAndDrawings_ThatHaveNoText()
    {
        using Presentation deck = FakeModel.Deck(2);
        Slide slide = deck.Slides[1];
        slide.AddText("Far away", x: 9, y: 6);
        slide.AddText("Close by", x: 1, y: 3.1);
        Shape picture = AltTextDecks.AddPicture(slide);
        AltTextDecks.AddPicture(slide).AltText = "Has a text";
        AltTextDecks.AddPicture(slide).IsDecorative = true;
        Shape chart = AltTextDecks.AddChart(slide);

        IReadOnlyList<AltTextCandidate> found = AltTextCandidates.Find(deck, CancellationToken.None);
        CollectionAssert.AreEqual(new[] { picture, chart }, found.Select(static item => item.Shape).ToArray());
        Assert.AreEqual("picture", found[0].Kind);
        Assert.AreEqual("chart", found[1].Kind);
        Assert.AreEqual("Close by\nFar away", found[0].NearbyText);
    }

    [TestMethod]
    public void Find_GivesTheTitle_AndNotAgainAsNearbyText()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        Shape title = slide.Shapes.Descendants().First(static shape => shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle);
        ((AutoShape)title).EnsureTextBody().SetText("Our sales");
        slide.AddText(new string('x', 5_000));
        _ = AltTextDecks.AddPicture(slide);

        AltTextCandidate found = AltTextCandidates.Find(deck, CancellationToken.None).Single();
        Assert.AreEqual("Our sales", found.SlideTitle);
        Assert.DoesNotContain("Our sales", found.NearbyText);
        Assert.IsLessThan(1_000, found.NearbyText.Length);
    }

    [TestMethod]
    public void RenderCrop_ShowsTheElementOnly()
    {
        using Presentation deck = FakeModel.Deck();
        _ = AltTextDecks.AddPicture(deck.Slides[0]);
        VisionImage crop = AltTextCandidates.Find(deck, CancellationToken.None).Single().RenderCrop(CancellationToken.None);
        VisionImage slide = deck.Slides[0].RenderForVision(new VisionRenderOptions { Marks = false });
        Assert.IsLessThan(slide.Region.Width, crop.Region.Width);
        Assert.AreEqual("image/png", crop.MediaType);
    }
}

/// <summary>Elements without a text.</summary>
internal static class AltTextDecks
{
    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    public static Shape AddPicture(Slide slide, double x = 1)
    {
        return slide.Shapes.Shapes.AddPicture(slide.Presentation!.Images.Add(s_png).Reference, Frame(x));
    }

    public static Shape AddChart(Slide slide)
    {
        return slide.Shapes.Shapes.AddChart(Charts.ChartType.ClusteredColumn, Frame(6));
    }

    private static Rect2D Frame(double x)
    {
        return new Rect2D(Length.FromInches(x), Length.FromInches(1), Length.FromInches(2), Length.FromInches(2));
    }
}
