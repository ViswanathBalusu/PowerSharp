// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Reflow;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Reflow;

/// <summary>Shapes that are no placeholders on another slide size (T40.18.02, FR-ENH-121). The slides go from 960 by 720 to 1280 by 720 points and back.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-121")]
public sealed class ShapeReflowerTests
{
    private const string Pixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    private static readonly SlideSize s_narrow = new(Length.FromPoints(960), Length.FromPoints(720), SlideSizePreset.Custom);
    private static readonly SlideSize s_wide = new(Length.FromPoints(1280), Length.FromPoints(720), SlideSizePreset.Custom);

    // A box keeps its margin and grows with the room between two such margins: 1200 / 880 times for a margin of 40.
    [TestMethod]
    [DataRow(40, 440, 40, 600)]
    [DataRow(480, 440, 640, 600)]
    [DataRow(0, 960, 0, 1280)]
    [DataRow(400, 160, 533.33, 213.33)]
    public void Boxes_KeepTheirDistanceToTheNearerEdge(double x, double width, double newX, double newWidth)
    {
        using Presentation deck = Deck(out Slide slide);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(Box(x, 600, width, 80), "Text");

        ShapeReflower.Reflow(deck, s_wide);

        Assert.AreEqual(s_wide, deck.SlideSize);
        AssertFrame(box, newX, 600, newWidth, 80);
    }

    [TestMethod]
    public void Pictures_KeepTheirProportions_AndTheirCorner()
    {
        using Presentation deck = Deck(out Slide slide);
        PictureFrame logo = slide.Shapes.Shapes.AddPicture(deck.Images.Add(Convert.FromBase64String(Pixel)).Reference, Box(800, 20, 140, 60), PictureFit.Stretch);
        PictureFrame middle = slide.Shapes.Shapes.AddPicture(deck.Images.Add(Convert.FromBase64String(Pixel)).Reference, Box(430, 300, 100, 60), PictureFit.Stretch);

        ShapeReflower.Reflow(deck, s_wide);

        AssertFrame(logo, 1120, 20, 140, 60);
        AssertFrame(middle, 590, 300, 100, 60);
        Assert.AreEqual(CropInsets.None, CropOf(logo));
    }

    [TestMethod]
    public void APictureOverTheSlide_GoesOnCoveringIt_WithoutDistortion()
    {
        using Presentation deck = Deck(out Slide slide);
        PictureFrame cover = slide.Shapes.Shapes.AddPicture(deck.Images.Add(Convert.FromBase64String(Pixel)).Reference, Box(0, 0, 960, 720), PictureFit.Stretch);

        ShapeReflower.Reflow(deck, s_wide);

        AssertFrame(cover, 0, 0, 1280, 720);

        // The frame shows three quarters of the height that it showed.
        Assert.AreEqual(0.75, 1 - CropOf(cover).Top.ToFraction() - CropOf(cover).Bottom.ToFraction(), 0.001);
        Assert.AreEqual(0, CropOf(cover).Left.ToFraction(), 0.001);
    }

    // On a narrower slide a picture that does not fit any more gets smaller, and a circle stays one.
    [TestMethod]
    public void OnANarrowerSlide_ProportionsStay()
    {
        using Presentation deck = Deck(out Slide slide);
        deck.SetSlideSize(s_wide);
        PictureFrame wide = slide.Shapes.Shapes.AddPicture(deck.Images.Add(Convert.FromBase64String(Pixel)).Reference, Box(40, 100, 1200, 300), PictureFit.Stretch);
        AutoShape circle = slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, Box(1160, 20, 100, 100));

        ShapeReflower.Reflow(deck, s_narrow);

        AssertFrame(wide, 40, 100, 880, 220);
        Assert.AreEqual(circle.GetEffectiveFrame().Value.Extent.Width, circle.GetEffectiveFrame().Value.Extent.Height);
        AssertRight(circle, 960 - 20);
    }

    [TestMethod]
    public void AGroup_MovesAsAUnit()
    {
        using Presentation deck = Deck(out Slide slide);
        AutoShape first = slide.Shapes.Shapes.AddTextBox(Box(760, 600, 80, 40), "A");
        AutoShape second = slide.Shapes.Shapes.AddTextBox(Box(860, 640, 80, 40), "B");
        GroupShape group = slide.Shapes.Group([first, second]);
        DeclaredTransform? place = first.Transform;

        ShapeReflower.Reflow(deck, s_wide);

        AssertFrame(group, 1080, 600, 180, 80);
        Assert.AreEqual(place, first.Transform);
        Assert.AreEqual(group.DeclaredGroupTransform!.Extent, group.DeclaredGroupTransform.ChildExtent);
    }

    [TestMethod]
    [DataRow(ConnectorUpdate.FollowEndpoints)]
    [DataRow(ConnectorUpdate.None)]
    public void AConnector_StaysAtItsShapes(ConnectorUpdate update)
    {
        using Presentation deck = Deck(out Slide slide);
        AutoShape left = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(40, 300, 100, 60));
        AutoShape right = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(820, 300, 100, 60));
        Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(left, 3), ConnectorEndpoint.To(right, 1));
        deck.ConnectorUpdate = update;

        ShapeReflower.Reflow(deck, s_wide);

        ShapeFrame start = left.GetEffectiveFrame().Value;
        ShapeFrame end = right.GetEffectiveFrame().Value;
        ShapeFrame line = connector.GetEffectiveFrame().Value;
        Assert.AreEqual((start.Offset.X + start.Extent.Width).ToPoints(), line.Offset.X.ToPoints(), 0.01);
        Assert.AreEqual(end.Offset.X.ToPoints(), (line.Offset.X + line.Extent.Width).ToPoints(), 0.01);
        Assert.AreEqual(3, connector.Start!.Value.SiteIndex);
        Assert.AreEqual(update, deck.ConnectorUpdate);
    }

    /// <summary>A shape that is turned by a quarter keeps the distance of its visible side.</summary>
    [TestMethod]
    public void ATurnedPicture_StaysAtItsEdge()
    {
        using Presentation deck = Deck(out Slide slide);
        PictureFrame picture = slide.Shapes.Shapes.AddPicture(deck.Images.Add(Convert.FromBase64String(Pixel)).Reference, Box(780, 300, 200, 100), PictureFit.Stretch);

        // It is seen from 830 to 930 and from 250 to 450.
        picture.Transform = picture.Transform! with { Rotation = Angle.FromDegrees(90) };

        ShapeReflower.Reflow(deck, s_wide);

        AssertFrame(picture, 1100, 300, 200, 100);
    }

    [TestMethod]
    public void ShapesOfMasters_MoveToo_AndUndoTakesEverythingBack()
    {
        using Presentation deck = Deck(out Slide slide);
        PictureFrame logo = slide.Layout!.Master!.Shapes.Shapes.AddPicture(deck.Images.Add(Convert.FromBase64String(Pixel)).Reference, Box(900, 680, 40, 20), PictureFit.Stretch);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(Box(40, 600, 440, 80), "Text");
        PresentationHistory history = deck.EnableHistory(HistoryOptions.Default);

        ShapeReflower.Reflow(deck, s_wide);
        AssertFrame(logo, 1220, 680, 40, 20);
        Assert.HasCount(1, history.ChangeSets);
        _ = history.Undo();

        Assert.AreEqual(s_narrow, deck.SlideSize);
        AssertFrame(logo, 900, 680, 40, 20);
        AssertFrame(box, 40, 600, 440, 80);
    }

    private static Presentation Deck(out Slide slide)
    {
        var deck = Presentation.Create();
        deck.SetSlideSize(s_narrow);
        slide = deck.Slides.Add(deck.Layouts[^1]);
        return deck;
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    private static CropInsets CropOf(PictureFrame picture)
    {
        return CropInsets.FromRelativeRect(picture.Fill.SourceRect ?? RelativeRect.None);
    }

    private static void AssertRight(Shape shape, double right)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        Assert.AreEqual(right, (frame.Offset.X + frame.Extent.Width).ToPoints(), 0.01);
    }

    private static void AssertFrame(Shape shape, double x, double y, double width, double height)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        Assert.AreEqual(x, frame.Offset.X.ToPoints(), 0.01);
        Assert.AreEqual(y, frame.Offset.Y.ToPoints(), 0.01);
        Assert.AreEqual(width, frame.Extent.Width.ToPoints(), 0.01);
        Assert.AreEqual(height, frame.Extent.Height.ToPoints(), 0.01);
    }
}
