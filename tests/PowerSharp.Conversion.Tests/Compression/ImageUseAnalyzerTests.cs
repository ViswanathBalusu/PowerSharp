// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Compression;

/// <summary>The uses of images and the pixels that they need (T34.04.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImageUseAnalyzerTests
{
    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void Picture_NeedsItsSizeTimesTheResolution()
    {
        using Presentation deck = CompressionDecks.Create();
        _ = CompressionDecks.Add(deck.Slides[0], Image(deck), CompressionDecks.Inches(1, 1, 2, 1.5));

        Assert.AreEqual((200, 150), Needed(deck));
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void Crop_RaisesWhatTheWholeImageNeeds()
    {
        using Presentation deck = CompressionDecks.Create();
        _ = CompressionDecks.Add(deck.Slides[0], Image(deck), CompressionDecks.Inches(1, 1, 2, 2), CompressionDecks.Crop(25, 0, 25, 60));

        // Half of the width is seen on 200 pixels, and 40 % of the height.
        Assert.AreEqual((400, 500), Needed(deck));
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void FillRectangle_TakesItsMarginsOff()
    {
        using Presentation deck = CompressionDecks.Create();
        PresentationImage image = Image(deck);
        AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, CompressionDecks.Inches(0, 0, 4, 4));
        shape.Format.Fill = new PictureFill(new Blip(image.Reference), mode: new StretchMode(CompressionDecks.Crop(25, 0, 25, -50)));

        Assert.AreEqual((200, 600), Needed(deck));
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void Group_ScalesItsPictures()
    {
        using Presentation deck = CompressionDecks.Create();
        PictureFrame picture = CompressionDecks.Add(deck.Slides[0], Image(deck), CompressionDecks.Inches(0, 0, 1, 1));
        Shape other = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, CompressionDecks.Inches(1, 1, 1, 1));
        GroupShape group = deck.Slides[0].Shapes.Group([picture, other]);
        Assert.AreEqual((100, 100), Needed(deck));

        // The space of the children stays as it was: they are shown three times as large.
        group.Transform = group.Transform! with { Extent = new Size2D(new Length(6 * CompressionDecks.Inch), new Length(6 * CompressionDecks.Inch)) };
        if (group.Transform!.ChildExtent!.Value.Width.Emu != 2 * CompressionDecks.Inch)
        {
            group.Transform = group.Transform with { ChildExtent = new Size2D(new Length(2 * CompressionDecks.Inch), new Length(2 * CompressionDecks.Inch)) };
        }

        Assert.AreEqual((300, 300), Needed(deck));
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void Background_NeedsTheSizeOfTheSlide()
    {
        using Presentation deck = CompressionDecks.Create();
        deck.Slides[0].Background.Properties = new BackgroundProperties(new PictureFill(new Blip(Image(deck).Reference), mode: new StretchMode(null)));

        Assert.AreEqual(
            ((int)Math.Ceiling(deck.SlideSize.Width.Emu / 9144.0), (int)Math.Ceiling(deck.SlideSize.Height.Emu / 9144.0)),
            Needed(deck));
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void Tiles_ShowThePixelsOfTheImage_SoNothingIsKnown()
    {
        using Presentation deck = CompressionDecks.Create();
        AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, CompressionDecks.Inches(0, 0, 4, 4));
        shape.Format.Fill = new PictureFill(
            new Blip(Image(deck).Reference), mode: new TileMode(default, default, new Ratio(Ratio.UnitsPerWhole), new Ratio(Ratio.UnitsPerWhole), default, default));

        Assert.IsNull(Needed(deck));
    }

    [TestMethod]
    [Requirement("FR-LOW-062")]
    public void Image_WithSeveralUses_HasThemAll()
    {
        using Presentation deck = CompressionDecks.Create();
        PresentationImage image = Image(deck);
        Slide second = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        _ = CompressionDecks.Add(deck.Slides[0], image, CompressionDecks.Inches(0, 0, 1, 1));
        _ = CompressionDecks.Add(second, image, CompressionDecks.Inches(0, 0, 3, 2));
        _ = CompressionDecks.Add(second, deck.Images.Add(CompressionDecks.Png(9, 9)), CompressionDecks.Inches(0, 0, 1, 1));

        IReadOnlyList<AnalyzedImage> images = ImageUseAnalyzer.Analyze(deck);

        Assert.HasCount(2, images);
        Assert.AreSame(image, images[0].Image);
        CollectionAssert.AreEqual(new long[] { 100, 300 }, images[0].Uses.Select(static use => ImageUseAnalyzer.NeededPixels(use, ImageUseAnalyzer.CropOf(use), 100)!.Value.Width).ToArray());
    }

    private static PresentationImage Image(Presentation deck)
    {
        return deck.Images.Add(CompressionDecks.Png(10, 10));
    }

    private static (int Width, int Height)? Needed(Presentation deck)
    {
        AnalyzedImage image = Assert.ContainsSingle(ImageUseAnalyzer.Analyze(deck));
        ImageUse use = Assert.ContainsSingle(image.Uses);
        return ImageUseAnalyzer.NeededPixels(use, ImageUseAnalyzer.CropOf(use), 100) is { } size ? ((int)size.Width, (int)size.Height) : null;
    }
}
