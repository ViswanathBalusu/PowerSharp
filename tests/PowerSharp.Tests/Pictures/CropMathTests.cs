// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.09.01: the crops of spec 14 sections 6.4.1 and 6.4.2, computed by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-110")]
[Requirement("FR-IMG-111")]
[Requirement("FR-IMG-112")]
[Requirement("TR-IMG-015")]
public sealed class CropMathTests
{
    [TestMethod]
    [DataRow(400, 200, 0.5, 0.5, 25_000, 0, 25_000, 0)]
    [DataRow(400, 200, 0.0, 0.0, 0, 0, 50_000, 0)]
    [DataRow(400, 200, 1.0, 1.0, 50_000, 0, 0, 0)]
    [DataRow(400, 200, 0.3, 0.5, 5_000, 0, 45_000, 0)]
    [DataRow(200, 600, 0.5, 0.5, 0, 33_333, 0, 33_333)]
    [DataRow(200, 600, 0.5, 1.0, 0, 66_667, 0, 0)]
    [DataRow(300, 300, 0.5, 0.5, 0, 0, 0, 0)]
    public void CropToFill_ASquareFrame(int width, int height, double fx, double fy, int left, int top, int right, int bottom)
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(width, height), PictureDeck.Box(0, 0, 1_000_000, 1_000_000), PictureFit.Stretch);
        frame.Fill = frame.Fill with { Mode = new TileMode(Length.Zero, Length.Zero, Ratio.One, Ratio.One, default, default) };

        frame.CropToFill(new FocalPoint(fx, fy));

        Assert.AreEqual((left, top, right, bottom), PictureDeck.CropOf(frame));
        Assert.AreEqual(new StretchMode(RelativeRect.None), frame.Fill.Mode);
    }

    [TestMethod]
    [DataRow(400, 200, 0, -50_000, 0, -50_000)]
    [DataRow(200, 800, -150_000, 0, -150_000, 0)]
    [DataRow(300, 300, 0, 0, 0, 0)]
    public void CropToFit_ASquareFrame(int width, int height, int left, int top, int right, int bottom)
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(width, height), PictureDeck.Box(0, 0, 1_000_000, 1_000_000), PictureFit.Stretch);

        frame.CropToFit();

        Assert.AreEqual((left, top, right, bottom), PictureDeck.CropOf(frame));
    }

    [TestMethod]
    public void SetCrop_AcceptsPaddingAndRefusesAnEmptyRegion()
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(10, 10));
        var padded = new CropInsets(new Ratio(-100_000), Ratio.Zero, new Ratio(99_999), new Ratio(20_000));

        frame.SetCrop(padded);

        Assert.AreEqual(padded.ToRelativeRect(), frame.Fill.SourceRect);
        long version = deck.Presentation.Version;
        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.SetCrop(new CropInsets(new Ratio(50_000), Ratio.Zero, new Ratio(50_000), Ratio.Zero)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.SetCrop(new CropInsets(Ratio.Zero, new Ratio(-100_001), Ratio.Zero, Ratio.Zero)));
        Assert.AreEqual(version, deck.Presentation.Version);
        frame.SetCrop(CropInsets.None);
        Assert.IsNull(frame.Fill.SourceRect);
    }

    [TestMethod]
    public void CropToFill_WithoutAnImage_IsRefused()
    {
        var frame = new PictureFrame();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => frame.CropToFill());
    }
}
