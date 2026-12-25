// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary><see cref="PictureFill.Cover"/>, <see cref="PictureFill.Contain"/> and <see cref="PictureFill.WithCrop"/> (T10.06.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-055")]
[Requirement("FR-FMT-057")]
[Requirement("FR-FMT-223")]
public sealed class PictureFillFittingTests
{
    // A PNG header: signature, IHDR and IEND.
    internal static byte[] Png(int width, int height)
    {
        byte[] bytes = new byte[45];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    // Image and box of 2:1, 1:2 and a square: the cropped or padded fractions follow from the two ratios.
    [TestMethod]
    [DataRow(200, 100, 100, 100, 0.5, 0.5, 25_000, 0, 25_000, 0)]
    [DataRow(200, 100, 100, 100, 0.0, 0.5, 0, 0, 50_000, 0)]
    [DataRow(200, 100, 100, 100, 1.0, 0.5, 50_000, 0, 0, 0)]
    [DataRow(100, 200, 100, 100, 0.5, 0.25, 0, 0, 0, 50_000)]
    [DataRow(100, 200, 200, 100, 0.5, 0.5, 0, 37_500, 0, 37_500)]
    [DataRow(200, 100, 100, 200, 0.5, 0.5, 37_500, 0, 37_500, 0)]
    public void Cover_CropsTheSidesThatDoNotFit_AroundTheFocus(int width, int height, int boxWidth, int boxHeight, double x, double y, int left, int top, int right, int bottom)
    {
        PresentationImage image = Presentation.Create().Images.Add(Png(width, height));

        var fill = PictureFill.Cover(image, new Size2D(new Length(boxWidth * 1000), new Length(boxHeight * 1000)), new FocalPoint(x, y));

        RelativeRect crop = fill.SourceRect!.Value;
        Assert.AreEqual((left, top, right, bottom), (crop.Left.Units, crop.Top.Units, crop.Right.Units, crop.Bottom.Units));
    }

    [TestMethod]
    [DataRow(200, 100, 100, 100, 0, -50_000)]
    [DataRow(100, 200, 100, 100, -50_000, 0)]
    [DataRow(200, 100, 100, 200, 0, -150_000)]
    [DataRow(100, 200, 200, 100, -150_000, 0)]
    public void Contain_PadsTwoSides(int width, int height, int boxWidth, int boxHeight, int side, int end)
    {
        PresentationImage image = Presentation.Create().Images.Add(Png(width, height));

        RelativeRect pad = PictureFill.Contain(image, new Size2D(new Length(boxWidth * 1000), new Length(boxHeight * 1000))).SourceRect!.Value;

        Assert.AreEqual((side, end, side, end), (pad.Left.Units, pad.Top.Units, pad.Right.Units, pad.Bottom.Units));
    }

    [TestMethod]
    public void TheSameBytes_AreOneImage_AndWithCropSetsTheFourRatios()
    {
        var deck = Presentation.Create();
        PresentationImage first = deck.Images.Add(Png(4, 4));
        PresentationImage second = deck.Images.Add(Png(4, 4));
        Assert.AreEqual(first.Id, second.Id);
        Assert.HasCount(1, deck.Images);

        PictureFill fill = Fill.Picture(first.Reference).WithCrop(new Ratio(1000), new Ratio(2000), new Ratio(-3000), new Ratio(4000));

        Assert.AreEqual(new RelativeRect(new Ratio(1000), new Ratio(2000), new Ratio(-3000), new Ratio(4000)), fill.SourceRect);
    }
}
