// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>Opacity and layers (T28.05.01, FR-XPS-050 to FR-XPS-052, SR-XPS-012).</summary>
[TestClass]
public sealed class XpsOpacityWriterTests
{
    [TestMethod]
    public void Layer_OfOneSolidFill_PutsItsOpacityIntoTheBrushAlpha()
    {
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            builder.PushLayer(new LayerParams(0.5f));
            XpsTestExport.Fill(builder, XpsTestExport.Red());
            builder.PopLayer();
        });

        Assert.AreEqual("#80FF0000", (string?)result.One("Path").Attribute("Fill"));
        Assert.IsFalse(result.Page.Descendants().Attributes("Opacity").Any());
    }

    [TestMethod]
    public void Layer_OfOneGlyphRun_PutsItsOpacityIntoTheBrushAlpha()
    {
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            builder.PushLayer(new LayerParams(0.5f));
            XpsTestExport.Draw(builder, XpsTestExport.Run("A", [1u], [12f]));
            builder.PopLayer();
        });

        Assert.AreEqual("#80FF0000", (string?)result.One("Glyphs").Attribute("Fill"));
        Assert.IsFalse(result.Page.Descendants().Attributes("Opacity").Any());
    }

    [TestMethod]
    public void Layer_OfOneImage_MultipliesTheOpacityOfItsBrush()
    {
        XpsExported result = XpsTestExport.Run((builder, presentation) =>
        {
            ImageId image = builder.AddImage(XpsTestExport.Image(presentation, XpsTestExport.Picture(4, 4, jpeg: false, 96d), 4, 4, jpeg: false, 96f));
            builder.PushLayer(new LayerParams(0.5f));
            builder.DrawImage(image, Matrix3x2.CreateScale(100f, 100f), new RectangleF(0f, 0f, 1f, 1f), opacity: 0.5f);
            builder.PopLayer();
        });

        Assert.AreEqual("0.25", (string?)result.One("ImageBrush").Attribute("Opacity"));
        Assert.IsFalse(result.Page.Descendants().Attributes("Opacity").Any(a => a.Parent!.Name.LocalName == "Canvas"));
    }

    [TestMethod]
    public void Layer_OfTwoFills_IsACanvasWithGroupOpacity()
    {
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            builder.PushLayer(new LayerParams(0.5f));
            XpsTestExport.Fill(builder, XpsTestExport.Red());
            XpsTestExport.Fill(builder, XpsTestExport.Red(), x: 150f);
            builder.PopLayer();
        });

        XElement canvas = result.All("Canvas").Single(c => c.Attribute("Opacity") is not null);
        Assert.AreEqual("0.5", (string?)canvas.Attribute("Opacity"));
        Assert.IsTrue(result.All("Path").All(p => (string?)p.Attribute("Fill") == "#FF0000"));
        Assert.AreEqual(0, result.Result.Statistics.RasterIslands);
    }

    [TestMethod]
    public void AlphaMask_IsAVisualBrushOpacityMask()
    {
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            DisplayListBuilder mask = builder.BeginSubList();
            XpsTestExport.Fill(mask, XpsTestExport.Red(0.5f));
            builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(mask.EndSubList())));
            XpsTestExport.Fill(builder, XpsTestExport.Red());
            builder.PopLayer();
        });

        Assert.AreEqual(1, result.All("VisualBrush").Length);
        Assert.IsTrue(result.Markup.Contains("Canvas.OpacityMask", System.StringComparison.Ordinal));
        Assert.AreEqual(0, result.Result.Statistics.RasterIslands);
    }

    [TestMethod]
    public void LuminosityMaskOfALinearGradient_BecomesAlphaStops()
    {
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            DisplayListBuilder mask = builder.BeginSubList();
            XpsTestExport.Fill(mask, new LinearGradientPaint(
                new PointF(100f, 100f), new PointF(200f, 100f), XpsTestExport.Stops(new ColorF(1f, 1f, 1f, 1f), new ColorF(0f, 0f, 0f, 1f))));
            builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(mask.EndSubList())));
            XpsTestExport.Fill(builder, XpsTestExport.Red());
            builder.PopLayer();
        });

        // White masks fully, black not at all: luminance times alpha, on black stops.
        string[] stops = [.. result.All("GradientStop").Select(s => (string)s.Attribute("Color")!)];
        Assert.AreEqual("#000000,#00000000", string.Join(",", stops));
        Assert.AreEqual(0, result.Result.Statistics.RasterIslands);
    }
}
