// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Localization;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;

namespace PowerSharp.Tests.Localization.Rtl;

/// <summary>Places, flips, groups and connectors of a mirrored slide (T40.21.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-143")]
public sealed class GeometryMirrorTests
{
    [TestMethod]
    public void AShape_GoesToTheMirroredPlace()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 50, 200, 80));

        deck.MirrorForRtl();

        ShapeFrame frame = box.GetEffectiveFrame().Value;
        Assert.AreEqual(660, frame.X.ToPoints(), 1e-9);
        Assert.AreEqual(50, frame.Y.ToPoints(), 1e-9);
        Assert.AreEqual(200, frame.Width.ToPoints(), 1e-9);
        Assert.IsFalse(frame.FlipHorizontal);
    }

    [TestMethod]
    [DataRow(PresetShape.RightArrow, true)]
    [DataRow(PresetShape.Chevron, true)]
    [DataRow(PresetShape.WedgeRectangleCallout, true)]
    [DataRow(PresetShape.Rectangle, false)]
    [DataRow(PresetShape.Ellipse, false)]
    [DataRow(PresetShape.UpArrow, false)]
    [DataRow(PresetShape.Diamond, false)]
    [DataRow(PresetShape.MathNotEqual, false)]
    [DataRow(PresetShape.ActionButtonHelp, false)]
    public void AShapeThatPointsToASide_IsFlipped(PresetShape preset, bool flipped)
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(preset, RtlDecks.Points(100, 50, 200, 80));

        deck.MirrorForRtl();

        Assert.AreEqual(flipped, shape.GetEffectiveFrame().Value.FlipHorizontal);
        Assert.AreEqual(660, RtlDecks.X(shape), 1e-9);
    }

    [TestMethod]
    public void ATurnedShape_TurnsTheOtherWay()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 50, 200, 80));
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(30) };

        deck.MirrorForRtl();

        Assert.AreEqual(330, shape.GetEffectiveFrame().Value.Rotation.Degrees, 1e-9);
    }

    [TestMethod]
    public void MirroringTwice_GivesThePlacesBack()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        AutoShape arrow = slide.Shapes.Shapes.AddAutoShape(PresetShape.RightArrow, RtlDecks.Points(100, 50, 200, 80));
        arrow.Transform = arrow.Transform! with { Rotation = Angle.FromDegrees(30) };
        ShapeFrame before = arrow.GetEffectiveFrame().Value;

        deck.MirrorForRtl();
        deck.MirrorForRtl();

        Assert.AreEqual(before, arrow.GetEffectiveFrame().Value);
    }

    [TestMethod]
    public void APicture_KeepsItsOrientationUnlessAsked()
    {
        foreach (bool mirror in new[] { false, true })
        {
            Slide slide = RtlDecks.NewSlide();
            using Presentation deck = slide.Presentation!;
            PictureFrame picture = BrandDeckBuilder.Picture(deck, RtlDecks.Points(100, 50, 200, 80));
            slide.Shapes.Shapes.Add(picture);

            deck.MirrorForRtl(new RtlMirrorOptions { MirrorPictures = mirror });

            Assert.AreEqual(660, RtlDecks.X(picture), 1e-9);
            Assert.AreEqual(mirror, picture.GetEffectiveFrame().Value.FlipHorizontal);
        }
    }

    [TestMethod]
    public void ALogoOfTheBrandKit_IsNeverFlipped()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        PictureFrame logo = BrandDeckBuilder.Picture(deck, RtlDecks.Points(100, 50, 200, 80));
        slide.Shapes.Shapes.Add(logo);

        deck.MirrorForRtl(new RtlMirrorOptions { MirrorPictures = true, BrandKit = new BrandKit([], [], Length.Zero, Length.Zero, [BrandDeckBuilder.Logo()], []) });

        Assert.AreEqual(660, RtlDecks.X(logo), 1e-9);
        Assert.IsFalse(logo.GetEffectiveFrame().Value.FlipHorizontal);
    }

    [TestMethod]
    public void AKeptShape_OnlyMoves()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        AutoShape arrow = slide.Shapes.Shapes.AddAutoShape(PresetShape.RightArrow, RtlDecks.Points(100, 50, 200, 80), "Play");

        deck.MirrorForRtl(new RtlMirrorOptions { KeepUnmirrored = [ElementRef.Of(arrow)] });

        Assert.AreEqual(660, RtlDecks.X(arrow), 1e-9);
        Assert.IsFalse(arrow.GetEffectiveFrame().Value.FlipHorizontal);
        Assert.IsNull(arrow.TextBody!.Paragraphs[0].Properties.RightToLeft);
    }

    [TestMethod]
    public void AGroup_MirrorsItsShapesInItsFrame()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        AutoShape first = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 50, 50, 50));
        AutoShape arrow = slide.Shapes.Shapes.AddAutoShape(PresetShape.RightArrow, RtlDecks.Points(200, 50, 100, 50));
        GroupShape group = slide.Shapes.Group([first, arrow]);

        deck.MirrorForRtl();

        Assert.AreEqual(660, RtlDecks.X(group), 1e-9);
        Assert.AreEqual(200, group.GetEffectiveFrame().Value.Width.ToPoints(), 1e-9);

        // In the space of the children, which still begins at 100: the box is at the right end now.
        Assert.AreEqual(250, RtlDecks.X(first), 1e-9);
        Assert.AreEqual(100, RtlDecks.X(arrow), 1e-9);
        Assert.IsTrue(arrow.GetEffectiveFrame().Value.FlipHorizontal);
    }

    [TestMethod]
    public void AConnector_IsMirroredAndItsEndsChangeSites()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        AutoShape a = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 50, 100, 60));
        AutoShape b = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(400, 200, 100, 60));

        // The sites of a rectangle are top, left, bottom and right.
        Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(a, 3), ConnectorEndpoint.To(b, 1));
        ShapeFrame before = connector.GetEffectiveFrame().Value;
        ConnectorUpdate update = deck.ConnectorUpdate;

        deck.MirrorForRtl();

        ShapeFrame after = connector.GetEffectiveFrame().Value;
        Assert.AreEqual(960 - (before.X + before.Width).ToPoints(), after.X.ToPoints(), 1e-9);
        Assert.AreEqual(before.Y, after.Y);
        Assert.AreNotEqual(before.FlipHorizontal, after.FlipHorizontal);
        Assert.AreEqual(1, connector.Start!.Value.SiteIndex);
        Assert.AreEqual(3, connector.End!.Value.SiteIndex);
        Assert.AreEqual(update, deck.ConnectorUpdate);
    }

    [TestMethod]
    public void AVerticalEnd_KeepsItsSite()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        AutoShape a = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 50, 100, 60));
        AutoShape b = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 200, 100, 60));
        Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(a, 2), ConnectorEndpoint.To(b, 0));

        deck.MirrorForRtl();

        Assert.AreEqual(2, connector.Start!.Value.SiteIndex);
        Assert.AreEqual(0, connector.End!.Value.SiteIndex);
        Assert.AreEqual(810, RtlDecks.X(connector), 1e-9);
    }

    [TestMethod]
    public void APlaceholderWithoutAPlace_FollowsItsLayoutOrGetsAPlace()
    {
        foreach (bool whole in new[] { true, false })
        {
            using var deck = Presentation.Create();
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[1]);
            Shape body = slide.Shapes.Shapes.First(static shape => shape.Placeholder is not null);
            Assert.IsNull(body.DeclaredTransform?.Offset);
            ShapeFrame before = body.GetEffectiveFrame().Value;
            double layout = LayoutX(deck);

            deck.MirrorForRtl(whole ? null : new RtlMirrorOptions { Slides = [slide] });

            Assert.AreEqual(960 - (before.X + before.Width).ToPoints(), RtlDecks.X(body), 1e-6);
            Assert.AreEqual(whole, body.DeclaredTransform?.Offset is null);
            if (!whole)
            {
                Assert.AreEqual(layout, LayoutX(deck), 1e-9);
            }
        }

        static double LayoutX(Presentation deck)
        {
            return RtlDecks.X(deck.Masters[0].Layouts[1].Shapes.Shapes[0]);
        }
    }

    [TestMethod]
    public void OnlyTheGivenSlides_AreMirrored()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        Slide other = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        AutoShape one = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 50, 200, 80));
        AutoShape two = other.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, RtlDecks.Points(100, 50, 200, 80));

        deck.MirrorForRtl(new RtlMirrorOptions { Slides = [slide] });

        Assert.AreEqual(660, RtlDecks.X(one), 1e-9);
        Assert.AreEqual(100, RtlDecks.X(two), 1e-9);
    }

    [TestMethod]
    public void ASlideOfAnotherDeck_IsRefused()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        using var other = Presentation.Create();

        _ = Assert.ThrowsExactly<ArgumentException>(() => other.MirrorForRtl(new RtlMirrorOptions { Slides = [slide] }));
    }
}
