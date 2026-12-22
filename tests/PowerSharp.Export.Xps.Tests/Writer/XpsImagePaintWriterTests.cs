// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>Image paints (T28.04.04, FR-XPS-046, SR-XPS-022).</summary>
[TestClass]
public sealed class XpsImagePaintWriterTests
{
    [TestMethod]
    [DataRow(ImageTileMode.None, "None")]
    [DataRow(ImageTileMode.Tile, "Tile")]
    [DataRow(ImageTileMode.FlipX, "FlipX")]
    [DataRow(ImageTileMode.FlipY, "FlipY")]
    [DataRow(ImageTileMode.FlipXY, "FlipXY")]
    public void TileMode_IsWrittenWithTheNaturalViewbox(ImageTileMode mode, string expected)
    {
        XElement brush = Brush(mode, ImageAlignment.TopLeft, 1f, Matrix3x2.Identity);

        Assert.AreEqual(expected, (string?)brush.Attribute("TileMode"));
        Assert.AreEqual("0,0,20,10", (string?)brush.Attribute("Viewbox"));
        Assert.AreEqual("Absolute", (string?)brush.Attribute("ViewboxUnits"));
    }

    [TestMethod]
    [DataRow(ImageAlignment.TopLeft, "10,20,40,20")]
    [DataRow(ImageAlignment.Top, "40,20,40,20")]
    [DataRow(ImageAlignment.Center, "40,50,40,20")]
    [DataRow(ImageAlignment.BottomRight, "70,80,40,20")]
    public void Viewport_IsTheScaledImageAtItsAlignmentInTheGeometry(ImageAlignment alignment, string expected)
    {
        // The geometry is 100 x 80 at (10, 20) and the image 20 x 10 units, twice as large.
        XElement brush = Brush(ImageTileMode.Tile, alignment, 2f, Matrix3x2.Identity);

        Assert.AreEqual(expected, (string?)brush.Attribute("Viewport"));
        Assert.IsNull(brush.Attribute("Transform"));
    }

    [TestMethod]
    public void Transform_IsWrittenAndTheAlignmentFollowsIt()
    {
        XElement brush = Brush(ImageTileMode.Tile, ImageAlignment.TopLeft, 1f, Matrix3x2.CreateTranslation(5f, 7f));

        Assert.AreEqual("1,0,0,1,5,7", (string?)brush.Attribute("Transform"));
        Assert.AreEqual("5,13,20,10", (string?)brush.Attribute("Viewport"));
    }

    private static XElement Brush(ImageTileMode mode, ImageAlignment alignment, float scale, Matrix3x2 transform)
    {
        return XpsTestExport.Run((builder, presentation) =>
        {
            ImageId image = builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(20, 10, jpeg: false, 96d), 20, 10, jpeg: false, 96f));
            XpsTestExport.Fill(builder, new ImagePaint(image, mode, alignment, scale, scale, transform), 10f, 20f, 100f, 80f);
        }).One("ImageBrush");
    }
}
