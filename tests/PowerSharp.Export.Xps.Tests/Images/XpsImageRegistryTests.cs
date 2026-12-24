// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests.Images;

/// <summary>Image parts (T28.08.01, FR-XPS-081 to FR-XPS-084, FR-XPS-087).</summary>
[TestClass]
public sealed class XpsImageRegistryTests
{
    private static readonly RectangleF s_whole = new(0f, 0f, 1f, 1f);

    [TestMethod]
    public void Jpeg_PassesThroughAndItsViewboxComesFromItsDensity()
    {
        // 100 x 50 pixels at 72 DPI are 100 * 96 / 72 by 50 * 96 / 72 units.
        byte[] data = XpsTestExport.Picture(100, 50, jpeg: true, 72d);

        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Image(presentation, data, 100, 50, jpeg: true, 72f)), Matrix3x2.CreateScale(200f, 100f), s_whole));

        CollectionAssert.AreEqual(data, result.ImageParts().Single());
        Assert.AreEqual("0,0,133.3333,66.6667", (string?)result.One("ImageBrush").Attribute("Viewbox"));
        Assert.AreEqual(1, result.Result.Statistics.ImagesPassedThrough);
    }

    [TestMethod]
    public void Png_IsEncodedAt96DpiAndItsViewboxIsItsPixels()
    {
        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(40, 20, jpeg: false, 144d), 40, 20, jpeg: false, 144f)),
            Matrix3x2.CreateScale(40f, 20f),
            s_whole));

        byte[] png = result.ImageParts().Single();
        int phys = png.AsSpan().IndexOf("pHYs"u8);
        Assert.AreEqual(3780, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(phys + 4)));
        Assert.AreEqual("0,0,40,20", (string?)result.One("ImageBrush").Attribute("Viewbox"));
    }

    [TestMethod]
    public void Image_AboveTheSufficientResolutionIsReduced()
    {
        // 400 pixels across 100 points are 288 DPI; at 72 DPI 100 pixels suffice.
        var options = new XpsExportOptions { Thumbnail = null, Images = new XpsImageOptions { SufficientResolution = 72f } };

        XpsExported result = XpsTestExport.Run(
            (builder, presentation) => builder.DrawImage(
                builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(400, 200, jpeg: false, 96d), 400, 200, jpeg: false, 96f)),
                Matrix3x2.CreateScale(100f, 50f),
                s_whole),
            options);

        byte[] png = result.ImageParts().Single();
        Assert.AreEqual((100, 50), (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20))));
    }

    [TestMethod]
    public void EqualImages_ShareOnePart()
    {
        XpsExported result = XpsTestExport.Run((builder, presentation) =>
        {
            ImageId image = builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(8, 8, jpeg: false, 96d), 8, 8, jpeg: false, 96f));
            builder.DrawImage(image, Matrix3x2.CreateScale(10f, 10f), s_whole);
            builder.DrawImage(image, Matrix3x2.CreateScale(20f, 20f), s_whole);
        });

        Assert.AreEqual(1, result.ImageParts().Length);
        Assert.AreEqual(1, result.Result.Statistics.Images);
    }

    [TestMethod]
    public void CmykJpeg_IsNotPassedThrough()
    {
        byte[] data = XpsTestExport.Picture(16, 16, jpeg: true, 96d);

        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Image(presentation, data, 16, 16, jpeg: true, 96f, ImageColorSpace.Cmyk)), Matrix3x2.CreateScale(16f, 16f), s_whole));

        Assert.AreEqual(0, result.Result.Statistics.ImagesPassedThrough);
        CollectionAssert.AreNotEqual(data, result.ImageParts().Single());
    }

    [TestMethod]
    [DataRow(false, DisplayName = "bytes that no decoder reads")]
    [DataRow(true, DisplayName = "bytes that are not in the store of the deck")]
    public void UndecodablePicture_IsDrawnAsThePlaceholder(bool otherDeck)
    {
        using Presentation other = XpsTestPackage.Deck(1);

        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Image(otherDeck ? other : presentation, [1, 2, 3, 4], 8, 8, jpeg: false, 96f, add: new AddImageOptions { ValidateHeader = false })),
            Matrix3x2.CreateScale(16f, 16f),
            s_whole));

        Assert.AreEqual(1, result.ImageParts().Length);
    }
}
