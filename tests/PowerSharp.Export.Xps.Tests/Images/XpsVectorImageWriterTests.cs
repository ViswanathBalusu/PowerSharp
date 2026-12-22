// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests.Images;

/// <summary>Vector images as inline canvases (T28.08.03, FR-XPS-085). EMF and WMF rasterization waits for T14.05.</summary>
[TestClass]
public sealed class XpsVectorImageWriterTests
{
    [TestMethod]
    public void VectorImage_IsAnInlineCanvasOfItsContent()
    {
        // The content is 10 x 10 units; it goes onto the unit square and then onto 100 x 100 at (30, 40).
        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Vector(builder, presentation)), new Matrix3x2(100f, 0f, 0f, 100f, 30f, 40f), new RectangleF(0f, 0f, 1f, 1f)));

        // The first canvas is the page's own scale from points to units of 1/96 inch.
        XElement canvas = result.All("Canvas")[1];
        Assert.AreEqual("10,0,0,10,30,40", (string?)canvas.Attribute("RenderTransform"));
        Assert.AreEqual("#FF0000", (string?)result.One("Path").Attribute("Fill"));
        Assert.AreEqual(0, result.ImageParts().Length);
        Assert.AreEqual(0, result.Result.Statistics.RasterIslands);
    }

    [TestMethod]
    public void VectorImage_WithOpacity_IsOneGroup()
    {
        XpsExported result = XpsTestExport.Run((builder, presentation) => builder.DrawImage(
            builder.AddImage(XpsTestExport.Vector(builder, presentation)), Matrix3x2.CreateScale(100f, 100f), new RectangleF(0f, 0f, 1f, 1f), opacity: 0.5f));

        Assert.AreEqual(1, result.All("Canvas").Count(c => (string?)c.Attribute("Opacity") == "0.5"));
    }
}
