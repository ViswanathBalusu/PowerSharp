// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests.Images;

/// <summary><c>DrawImage</c> (T28.08.02, FR-XPS-080, FR-XPS-086).</summary>
[TestClass]
public sealed class XpsImagePlacementTests
{
    [TestMethod]
    public void DrawImage_IsAUnitSquareWithTheImageMatrixAndTheSourceRectangleAsViewbox()
    {
        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(40, 20, jpeg: false, 96d), 40, 20, jpeg: false, 96f)),
            new Matrix3x2(200f, 0f, 0f, 100f, 30f, 40f),
            new RectangleF(0.25f, 0.5f, 0.5f, 0.25f),
            opacity: 0.5f));

        XElement path = result.One("Path");
        XElement brush = result.One("ImageBrush");
        Assert.AreEqual("M0,0 L1,0 1,1 0,1 Z", (string?)path.Attribute("Data"));
        Assert.AreEqual("200,0,0,100,30,40", (string?)path.Attribute("RenderTransform"));
        Assert.AreEqual("10,10,20,5", (string?)brush.Attribute("Viewbox"));
        Assert.AreEqual("0,0,1,1", (string?)brush.Attribute("Viewport"));
        Assert.AreEqual("0.5", (string?)brush.Attribute("Opacity"));
        Assert.AreEqual("None", (string?)brush.Attribute("TileMode"));
    }

    [TestMethod]
    public void DrawImage_ThatIsInvisible_WritesNothing()
    {
        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(4, 4, jpeg: false, 96d), 4, 4, jpeg: false, 96f)),
            Matrix3x2.CreateScale(10f, 10f),
            new RectangleF(0f, 0f, 1f, 1f),
            opacity: 0f));

        Assert.AreEqual(0, result.All("Path").Length);
        Assert.AreEqual(0, result.ImageParts().Length);
    }
}
