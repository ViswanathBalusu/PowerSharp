// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>T28.05.02: luminosity masks become alpha masks or raster islands.</summary>
[TestClass]
public sealed class LuminosityMaskConverterTests
{
    [TestMethod]
    [Requirement("FR-XPS-052")]
    public void RadialGradient_HasLuminosityTimesAlphaAsItsAlpha()
    {
        XpsExported result = Masked(static mask => XpsTestExport.Fill(mask, new RadialGradientPaint(
            new PointF(150f, 125f), 0f, new PointF(150f, 125f), 60f, XpsTestExport.Stops(new ColorF(1f, 0f, 0f, 1f), new ColorF(1f, 1f, 1f, 0.5f)))));

        // Red has the luminosity 0.30, half-transparent white 1 x 0.5.
        string[] stops = [.. result.All("GradientStop").Select(static stop => (string)stop.Attribute("Color")!)];
        Assert.AreEqual("#4D000000,#80000000", string.Join(",", stops));
        Assert.AreEqual(0, result.Result.Statistics.RasterIslands);
    }

    [TestMethod]
    [Requirement("FR-XPS-052")]
    public void MaskOfTwoFills_IsARasterIslandAndSaysSo()
    {
        XpsExported result = Masked(static mask =>
        {
            XpsTestExport.Fill(mask, new SolidPaint(new ColorF(1f, 1f, 1f, 1f)));
            XpsTestExport.Fill(mask, XpsTestExport.Red(), 120f, 110f, 20f, 20f);
        });

        Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
        Assert.IsTrue(result.Result.Summary.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2808"));
    }

    private static XpsExported Masked(System.Action<DisplayListBuilder> draw)
    {
        return XpsTestExport.Run((builder, _) =>
        {
            DisplayListBuilder mask = builder.BeginSubList();
            draw(mask);
            builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(mask.EndSubList())));
            XpsTestExport.Fill(builder, XpsTestExport.Red());
            builder.PopLayer();
        });
    }
}
