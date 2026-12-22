// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.09.04: <c>AddPicture</c> and its fit modes and Exif orientations (FR-IMG-118, spec 14 section 6.4.9).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-118")]
[Requirement("FR-IMG-121")]
public sealed class AddPictureTests
{
    private const long Px = PictureDeck.Px;

    [TestMethod]
    public void AddPicture_Natural_CentresOnTheSlideAsOneChange()
    {
        using var deck = PictureDeck.Create();
        ImageReference image = deck.Image(400, 200);
        long version = deck.Presentation.Version;

        PictureFrame frame = deck.Shapes.AddPicture(image);

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual(((12_192_000 - (400 * Px)) / 2, (6_858_000 - (200 * Px)) / 2, 400 * Px, 200 * Px), PictureDeck.FrameOf(frame));
        Assert.AreEqual(new PictureLocks(NoChangeAspect: true), frame.Locks);
        Assert.AreEqual("Picture " + (frame.Id - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), frame.Name);
        Assert.IsNull(frame.Fill.SourceRect);
    }

    [TestMethod]
    public void AddPicture_Natural_ScalesAnOversizedImageToTheSlide()
    {
        using var deck = PictureDeck.Create();

        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(4_000, 4_000));

        Assert.AreEqual((2_667_000L, 0L, 6_858_000L, 6_858_000L), PictureDeck.FrameOf(frame));
    }

    [TestMethod]
    [DataRow(PictureFit.Contain, 100L, 300L, 600L, 300L, 0)]
    [DataRow(PictureFit.Cover, 100L, 200L, 600L, 500L, 20_000)]
    [DataRow(PictureFit.Stretch, 100L, 200L, 600L, 500L, 0)]
    public void AddPicture_InBounds(PictureFit fit, long x, long y, long width, long height, int cut)
    {
        using var deck = PictureDeck.Create();

        PictureFrame frame = deck.Shapes.AddPicture(deck.Image(400, 200), PictureDeck.Box(100, 200, 600, 500), fit);

        // 600 by 500 is 1.2 and the image 2: the visible part is 0.6 of the width, 20% off each side.
        Assert.AreEqual((x, y, width, height), PictureDeck.FrameOf(frame));
        Assert.AreEqual((cut, 0, cut, 0), PictureDeck.CropOf(frame));
    }

    [TestMethod]
    [DataRow((byte)2, 0.0, true, false)]
    [DataRow((byte)3, 180.0, false, false)]
    [DataRow((byte)4, 0.0, false, true)]
    [DataRow((byte)5, 90.0, false, true)]
    [DataRow((byte)6, 90.0, false, false)]
    [DataRow((byte)7, 270.0, false, true)]
    [DataRow((byte)8, 270.0, false, false)]
    public void AddPicture_AnOrientedJpeg_IsTurnedByTheFrame(byte orientation, double degrees, bool flipH, bool flipV)
    {
        using var deck = PictureDeck.Create();
        ImageReference image = deck.Presentation.Images.Add(PictureDeck.Jpeg(400, 200, orientation)).Reference;

        PictureFrame frame = deck.Shapes.AddPicture(image, PictureDeck.Box(0, 0, 4_000_000, 4_000_000), PictureFit.Contain);

        DeclaredTransform transform = frame.Transform!;
        Assert.AreEqual(degrees, transform.Rotation?.Degrees ?? 0);
        Assert.AreEqual(flipH, transform.FlipHorizontal == true);
        Assert.AreEqual(flipV, transform.FlipVertical == true);

        // The box that shows is 4,000,000 wide or high; a quarter turn keeps the stored sides about the same centre.
        Assert.AreEqual((0L, 1_000_000L, 4_000_000L, 2_000_000L), PictureDeck.FrameOf(frame));
    }

    [TestMethod]
    public void AddPicture_Orientation6_Natural_MatchesPowerPoint()
    {
        // Measured: PowerPoint 16.0 build 20625 writes rot 5400000 with the stored sides about the centre of the turned box.
        using var deck = PictureDeck.Create();
        ImageReference image = deck.Presentation.Images.Add(PictureDeck.Jpeg(400, 200, 6)).Reference;

        PictureFrame frame = deck.Shapes.AddPicture(image);

        Assert.AreEqual(((12_192_000 - (400 * Px)) / 2, (6_858_000 - (200 * Px)) / 2, 400 * Px, 200 * Px), PictureDeck.FrameOf(frame));
        Assert.AreEqual(90.0, frame.Transform!.Rotation!.Value.Degrees);
    }

    [TestMethod]
    public void AddPicture_OrientationIgnoredOrReencoded()
    {
        using var deck = PictureDeck.Create();
        ImageReference image = deck.Presentation.Images.Add(PictureDeck.Jpeg(400, 200, 6)).Reference;

        PictureFrame ignored = deck.Shapes.AddPicture(image, options: new AddPictureOptions { Orientation = ImageOrientationMode.Ignore });
        int count = deck.Shapes.Count;
        _ = Assert.ThrowsExactly<InvalidOperationException>(
            () => deck.Shapes.AddPicture(image, options: new AddPictureOptions { Orientation = ImageOrientationMode.ReencodePixels }));
        PictureFrame recoded = deck.Shapes.AddPicture(
            image, options: new AddPictureOptions { Orientation = ImageOrientationMode.ReencodePixels, Transcoder = new Upright() });

        Assert.IsNull(ignored.Transform!.Rotation);
        Assert.AreEqual(count + 1, deck.Shapes.Count);
        Assert.IsNull(recoded.Transform!.Rotation);
        Assert.AreNotEqual(image, recoded.Image);
    }

    [TestMethod]
    public void AddPicture_RefusesAForeignImageAndNegativeBounds()
    {
        using var deck = PictureDeck.Create();
        using var other = PictureDeck.Create();
        long version = deck.Presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Shapes.AddPicture(other.Image(3, 3)));
        _ = Assert.Throws<ArgumentException>(() => deck.Shapes.AddPicture(deck.Image(3, 3), PictureDeck.Box(0, 0, -1, 1)));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    private sealed class Upright : IImageTranscoder
    {
        public ReadOnlyMemory<byte>? Transcode(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            return null;
        }

        public ReadOnlyMemory<byte>? Reorient(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            return PictureDeck.Png(200, 400);
        }
    }
}
