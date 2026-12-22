// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.09.05: inserting into empty placeholders (FR-IMG-119), as PowerPoint 16.0 build 20625 writes it apart from the ID and name, which the requirement keeps.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-119")]
public sealed class PlaceholderInsertionTests
{
    [TestMethod]
    public void InsertPicture_IntoAPicturePlaceholder_KeepsItsIdentityAndCrops()
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(100, 200, 600_000, 500_000));
        uint id = holder.Id;
        int index = holder.ZIndex;
        long version = deck.Presentation.Version;

        PictureFrame frame = deck.Shapes.InsertPicture(holder, deck.Image(400, 200));

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual(id, frame.Id);
        Assert.AreEqual("Holder 5", frame.Name);
        Assert.AreEqual(index, frame.ZIndex);
        Assert.AreEqual(new Placeholder(PlaceholderType.Picture, 1), frame.Placeholder);
        Assert.IsNull(frame.Transform);
        Assert.IsNull(frame.DeclaredGeometry);
        Assert.AreEqual((100L, 200L, 600_000L, 500_000L), PictureDeck.FrameOf(frame));
        Assert.AreEqual((20_000, 0, 20_000, 0), PictureDeck.CropOf(frame));
        Assert.AreEqual(new PictureLocks(NoGrouping: true, NoChangeAspect: true), frame.Locks);
        Assert.HasCount(1, deck.Shapes);
    }

    // Measured: the srcRect that PowerPoint 16.0 build 20625 writes into the placeholder of its "Picture with Caption" layout.
    [TestMethod]
    [DataRow(400, 200, 18_339, 0)]
    [DataRow(200, 400, 0, 30_260)]
    public void InsertPicture_CropsAsPowerPointDoes(int width, int height, int sides, int ends)
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(5_183_188, 987_425, 6_172_200, 4_873_625));

        PictureFrame frame = deck.Shapes.InsertPicture(holder, deck.Image(width, height));

        Assert.AreEqual((sides, ends, sides, ends), PictureDeck.CropOf(frame));
    }

    [TestMethod]
    [DataRow(PlaceholderType.Object)]
    [DataRow(PlaceholderType.Body)]
    public void InsertPicture_IntoAContentPlaceholder_ContainsTheImage(PlaceholderType type)
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(type, PictureDeck.Box(100, 200, 600_000, 500_000));

        PictureFrame frame = deck.Shapes.InsertPicture(holder, deck.Image(400, 200));

        Assert.AreEqual((100L, 100_200L, 600_000L, 300_000L), PictureDeck.FrameOf(frame));
        Assert.IsNull(frame.Fill.SourceRect);
    }

    // Measured with PowerPoint 16.0 build 20625 through Shapes.AddPicture on an empty content placeholder of 10515600 by 4351338 EMU:
    // the natural size, reduced only when the image does not fit, around the centre of the placeholder.
    [TestMethod]
    [DataRow(4, 4, 6_076_950L, 3_982_244L, 38_100L, 38_100L)]
    [DataRow(400, 200, 4_191_000L, 3_048_794L, 3_810_000L, 1_905_000L)]
    [DataRow(2000, 200, 838_200L, 3_475_514L, 10_515_600L, 1_051_560L)]
    [DataRow(200, 2000, 5_878_433L, 1_825_625L, 435_134L, 4_351_338L)]
    [DataRow(2000, 1500, 3_195_108L, 1_825_625L, 5_801_784L, 4_351_338L)]
    public void InsertPicture_IntoAContentPlaceholder_SizesAsPowerPointDoes(int width, int height, long x, long y, long cx, long cy)
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Object, PictureDeck.Box(838_200, 1_825_625, 10_515_600, 4_351_338));

        PictureFrame frame = deck.Shapes.InsertPicture(holder, deck.Image(width, height));

        (long left, long top, long across, long down) = PictureDeck.FrameOf(frame);
        // PowerPoint rounds through points with about 5 EMU a pixel more; the difference stays below a thousandth of an inch.
        Assert.IsLessThanOrEqualTo(300, Math.Abs(left - x));
        Assert.IsLessThanOrEqualTo(300, Math.Abs(top - y));
        Assert.IsLessThanOrEqualTo(300, Math.Abs(across - cx));
        Assert.IsLessThanOrEqualTo(300, Math.Abs(down - cy));
        Assert.IsNull(frame.Fill.SourceRect);
    }

    // Measured with PowerPoint 16.0 build 20625: Shapes.AddPicture on the empty picture placeholder of "Picture with Caption" with a JPEG of 400 by 200
    // pixels and each Exif orientation. Rotation in degrees; the crop is that of the stored pixels in the frame before it is turned.
    [TestMethod]
    [DataRow(1, 0, false, false, false)]
    [DataRow(2, 0, true, false, false)]
    [DataRow(3, 180, false, false, false)]
    [DataRow(4, 0, false, true, false)]
    [DataRow(5, 90, false, true, true)]
    [DataRow(6, 90, false, false, true)]
    [DataRow(7, 270, false, true, true)]
    [DataRow(8, 270, false, false, true)]
    public void InsertPicture_AnOrientedJpegIntoAPicturePlaceholder_StandsUpright(int orientation, int degrees, bool flipHorizontal, bool flipVertical, bool quarter)
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(5_183_188, 987_425, 6_172_200, 4_873_625));
        ImageReference image = deck.Presentation.Images.Add(PictureDeck.Jpeg(400, 200, (byte)orientation)).Reference;

        PictureFrame frame = deck.Shapes.InsertPicture(holder, image);

        Assert.AreEqual(quarter ? (5_832_475L, 338_138L, 4_873_625L, 6_172_200L) : (5_183_188L, 987_425L, 6_172_200L, 4_873_625L), PictureDeck.FrameOf(frame));
        Assert.AreEqual(quarter ? (30_260, 0, 30_260, 0) : (18_339, 0, 18_339, 0), PictureDeck.CropOf(frame));
        AssertTurn(frame, degrees, flipHorizontal, flipVertical);
        Assert.AreEqual(orientation == 1, frame.DeclaredTransform is null);
    }

    // Measured as above on the object placeholder of "Title and Content" (PowerPoint does not put a picture into a body placeholder; FR-IMG-119 asks
    // for the same rule there). PowerPoint rounds through points, so a turned frame differs by less than an eighth of a point.
    [TestMethod]
    [DataRow(PlaceholderType.Object, 400, 200, 1, 0, false, false, 4_191_000L, 3_048_794L, 3_810_000L, 1_905_000L)]
    [DataRow(PlaceholderType.Object, 400, 200, 6, 90, false, false, 4_191_000L, 3_049_587L, 3_810_000L, 1_905_000L)]
    [DataRow(PlaceholderType.Object, 2400, 1200, 1, 0, false, false, 1_744_662L, 1_825_625L, 8_702_676L, 4_351_338L)]
    [DataRow(PlaceholderType.Object, 2400, 1200, 2, 0, true, false, 1_744_662L, 1_825_625L, 8_702_676L, 4_351_338L)]
    [DataRow(PlaceholderType.Object, 2400, 1200, 3, 180, false, false, 1_744_662L, 1_825_625L, 8_702_676L, 4_351_338L)]
    [DataRow(PlaceholderType.Object, 2400, 1200, 4, 0, false, true, 1_744_662L, 1_825_625L, 8_702_676L, 4_351_338L)]
    [DataRow(PlaceholderType.Object, 2400, 1200, 5, 90, false, true, 3_919_538L, 2_913_856L, 4_352_925L, 2_176_462L)]
    [DataRow(PlaceholderType.Object, 2400, 1200, 6, 90, false, false, 3_919_538L, 2_913_856L, 4_352_925L, 2_176_462L)]
    [DataRow(PlaceholderType.Object, 2400, 1200, 7, 270, false, true, 3_919_538L, 2_913_856L, 4_352_925L, 2_176_462L)]
    [DataRow(PlaceholderType.Object, 2400, 1200, 8, 270, false, false, 3_919_538L, 2_913_856L, 4_352_925L, 2_176_462L)]
    [DataRow(PlaceholderType.Body, 2400, 1200, 6, 90, false, false, 3_919_538L, 2_913_856L, 4_352_925L, 2_176_462L)]
    public void InsertPicture_AnOrientedJpegIntoAContentPlaceholder_StandsUpright(
        PlaceholderType type, int width, int height, int orientation, int degrees, bool flipHorizontal, bool flipVertical, long x, long y, long cx, long cy)
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(type, PictureDeck.Box(838_200, 1_825_625, 10_515_600, 4_351_338));
        ImageReference image = deck.Presentation.Images.Add(PictureDeck.Jpeg(width, height, (byte)orientation)).Reference;

        PictureFrame frame = deck.Shapes.InsertPicture(holder, image);

        (long left, long top, long across, long down) = PictureDeck.FrameOf(frame);
        Assert.IsLessThanOrEqualTo(1_600, Math.Abs(left - x));
        Assert.IsLessThanOrEqualTo(1_600, Math.Abs(top - y));
        Assert.IsLessThanOrEqualTo(1_600, Math.Abs(across - cx));
        Assert.IsLessThanOrEqualTo(1_600, Math.Abs(down - cy));
        Assert.IsNull(frame.Fill.SourceRect);
        AssertTurn(frame, degrees, flipHorizontal, flipVertical);
    }

    // Measured as above with a placeholder turned by 30 degrees or flipped: an orientation replaces both, and a normal image keeps them.
    [TestMethod]
    [DataRow(1, 30, false)]
    [DataRow(2, 0, true)]
    [DataRow(6, 90, false)]
    public void InsertPicture_AnOrientationReplacesTheTurnOfThePlaceholder(int orientation, int degrees, bool flipHorizontal)
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(100, 200, 600_000, 500_000));
        holder.Transform = new DeclaredTransform(new Point2D(new Length(100), new Length(200)), new Size2D(new Length(600_000), new Length(500_000)), Angle.FromDegrees(30), null, null);
        ImageReference image = deck.Presentation.Images.Add(PictureDeck.Jpeg(400, 200, (byte)orientation)).Reference;

        PictureFrame frame = deck.Shapes.InsertPicture(holder, image);

        AssertTurn(frame, degrees, flipHorizontal, false);
    }

    private static void AssertTurn(PictureFrame frame, int degrees, bool flipHorizontal, bool flipVertical)
    {
        DeclaredTransform? transform = frame.DeclaredTransform;
        Assert.AreEqual(degrees, (int)Math.Round(transform?.Rotation?.Degrees ?? 0));
        Assert.AreEqual(flipHorizontal, transform?.FlipHorizontal ?? false);
        Assert.AreEqual(flipVertical, transform?.FlipVertical ?? false);
    }

    [TestMethod]
    public void InsertPicture_RefusesAFilledPlaceholderAndOtherShapes()
    {
        using var deck = PictureDeck.Create();
        AutoShape holder = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(0, 0, 10, 10));
        _ = holder.EnsureTextBody().Paragraphs[0].AppendRun("text");
        ImageReference image = deck.Image(4, 4);
        long version = deck.Presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Shapes.InsertPicture(holder, image));
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Shapes.InsertPicture(new AutoShape(), image));
        Assert.AreEqual(version, deck.Presentation.Version);
    }
}
