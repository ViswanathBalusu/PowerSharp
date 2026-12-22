// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Images;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images.Compression;

/// <summary>The pixels that pictures need (T14.17.01, spec 14 section 6.5.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-130")]
[Requirement("FR-IMG-131")]
public sealed class RequiredSizeTests
{
    [TestMethod]
    public void OfFrame_CountsTheVisiblePartOfTheImage()
    {
        using var deck = new CompressionDeck();
        PictureFrame frame = deck.Picture(deck.Add(CompressionDeck.Png(10, 10)), 4 * CompressionDeck.Inch, 2 * CompressionDeck.Inch);
        var quarterEachSide = new RelativeRect(new Ratio(25_000), Ratio.Zero, new Ratio(25_000), Ratio.Zero);
        var padded = new RelativeRect(new Ratio(-50_000), Ratio.Zero, new Ratio(-50_000), Ratio.Zero);

        Assert.AreEqual((600L, 300L), RequiredSize.OfFrame(frame, RelativeRect.None, 150));
        Assert.AreEqual((1200L, 300L), RequiredSize.OfFrame(frame, quarterEachSide, 150));
        Assert.AreEqual((300L, 300L), RequiredSize.OfFrame(frame, padded, 150));
    }

    [TestMethod]
    public void Target_KeepsTheAspectAndRoundsUp()
    {
        Assert.AreEqual((600, 450), RequiredSize.Target(2000, 1500, (600, 300), 1.0));
        Assert.AreEqual((400, 300), RequiredSize.Target(2000, 1500, (100, 300), 1.0));
        Assert.AreEqual((334, 334), RequiredSize.Target(1000, 1000, (334, 1), 1.0));
        Assert.IsNull(RequiredSize.Target(600, 450, (600, 300), 1.0));
        Assert.IsNull(RequiredSize.Target(2000, 1500, (600, 300), 4.0), "600 of 2000 pixels times 4 is not below 1.");
    }

    [TestMethod]
    public void Plan_ScalesASharedImageToTheLargestUse()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(1200, 600));
        _ = deck.Picture(image, 1 * CompressionDeck.Inch, CompressionDeck.Inch / 2);
        _ = deck.Picture(image, 4 * CompressionDeck.Inch, 2 * CompressionDeck.Inch);

        IReadOnlyList<ImageChange> changes = CompressionPlanner.Plan(
            deck.Presentation, new PictureCompressionOptions(PictureResolution.Ppi96), new ImageProcessingService(), scope: null, default);

        NewImage smaller = changes.Single().Replacement!;
        Assert.AreEqual((384, 192), (smaller.Width, smaller.Height));
    }

    [TestMethod]
    public void Plan_LeavesAnImageThatAnUnselectedPictureShows()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 800));
        PictureFrame selected = deck.Picture(image, CompressionDeck.Inch, CompressionDeck.Inch);
        _ = deck.Picture(image, CompressionDeck.Inch, CompressionDeck.Inch);

        Assert.IsEmpty(CompressionPlanner.Plan(deck.Presentation, new PictureCompressionOptions(), new ImageProcessingService(), [selected], default));
    }
}
