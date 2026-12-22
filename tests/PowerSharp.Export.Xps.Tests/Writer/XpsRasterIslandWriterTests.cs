// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>Raster islands (T28.05.03, FR-XPS-044, FR-XPS-052 to FR-XPS-057).</summary>
[TestClass]
public sealed class XpsRasterIslandWriterTests
{
    // At 72 DPI one point is one pixel.
    private static readonly XpsExportOptions s_points = new() { Thumbnail = null, Images = new XpsImageOptions { RasterIslandDpi = 72f } };

    [TestMethod]
    public void Capabilities_AreDeclared()
    {
        Assert.IsTrue(XpsBackendCapabilities.Value.HasFlag(BackendCapabilities.TextAsGlyphs | BackendCapabilities.ImageTiling));
    }

    [TestMethod]
    public void EffectLayer_IsOneAlphaIslandThatCoversTheShadow()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, _) =>
            {
                builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new OuterShadowEffect(new ColorF(0f, 0f, 0f, 1f), 0f, 10f, 0f))));
                XpsTestExport.Fill(builder, XpsTestExport.Red());
                builder.PopLayer();
            },
            s_points);

        Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
        byte[] png = result.ImageParts().Single();
        (int width, int height, _) = Header(png);
        Assert.IsTrue(width >= 110 && height >= 50, "The shadow 10 points to the right is inside the island.");
        Assert.IsTrue(HasAlpha(png), "An effect island keeps its alpha.");
        Assert.AreEqual(1, result.All("ImageBrush").Length);
    }

    [TestMethod]
    public void BlendLayer_IsAnOpaqueIslandWithItsBackdrop()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, _) =>
            {
                XpsTestExport.Fill(builder, XpsTestExport.Red());
                builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
                XpsTestExport.Fill(builder, XpsTestExport.Red(), x: 150f);
                builder.PopLayer();
            },
            s_points);

        Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
        Assert.IsFalse(HasAlpha(result.ImageParts().Single()));
    }

    [TestMethod]
    public void EqualIslands_ShareOnePart()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, _) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new SoftEdgeEffect(3f))));
                    XpsTestExport.Fill(builder, XpsTestExport.Red(), y: 100f + (200f * i));
                    builder.PopLayer();
                }
            },
            s_points);

        Assert.AreEqual(2, result.Result.Statistics.RasterIslands);
        Assert.AreEqual(1, result.ImageParts().Length);
    }

    [TestMethod]
    public void TextInAnIsland_IsWrittenAsTransparentGlyphs()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, _) =>
            {
                builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new SoftEdgeEffect(1f))));
                XpsTestExport.Draw(builder, XpsTestExport.Run("AB", [1u, 2u], [12f, 12f]));
                builder.PopLayer();
            },
            s_points);

        Assert.AreEqual("#00000000", (string?)result.One("Glyphs").Attribute("Fill"));
        Assert.AreEqual("AB", (string?)result.One("Glyphs").Attribute("UnicodeString"));
    }

    [TestMethod]
    public void SweepGradient_IsAnIsland()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, _) => XpsTestExport.Fill(builder, new SweepGradientPaint(
                new PointF(150f, 125f), 0f, 360f, XpsTestExport.Stops(new ColorF(1f, 0f, 0f, 1f), new ColorF(0f, 0f, 1f, 1f)))),
            s_points);

        Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
        Assert.AreEqual(5000L, result.Result.Statistics.RasterIslandPixels);
    }

    [TestMethod]
    public void IslandOverThePixelLimit_IsReducedAndReportsPs2802()
    {
        var options = new XpsExportOptions
        {
            Thumbnail = null,
            Runtime = new() { Limits = Primitives.Limits.ResourceLimits.Server with { MaxRasterIslandPixels = 10_000 } },
        };

        XpsExported result = XpsTestExport.Run(
            (builder, _) =>
            {
                builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new SoftEdgeEffect(1f))));
                XpsTestExport.Fill(builder, XpsTestExport.Red());
                builder.PopLayer();
            },
            options);

        Assert.IsTrue(result.Result.Statistics.RasterIslandPixels <= 10_000);
        Assert.IsTrue(result.Result.Summary.Diagnostics.Any(d => d.Code.ToString() == "PS2802"));
    }

    [TestMethod]
    public void PatternOfAVectorImage_IsAnIsland()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, presentation) =>
            {
                ImageId tile = builder.AddImage(XpsTestExport.Vector(builder, presentation));
                XpsTestExport.Fill(builder, PatternPaint.FromImage(tile, new RectangleF(0f, 0f, 10f, 10f)));
            },
            s_points);

        Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
    }

    [TestMethod]
    public void PatternOfAnImageWithEffects_IsAnIsland()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, presentation) =>
            {
                byte[] data = XpsTestExport.Picture(8, 8, jpeg: false, 96d);
                PresentationImage stored = presentation.Images.Add(data);
                ImageId tile = builder.AddImage(ImageResource.CreateRaster(
                    stored.Id, PowerSharp.Graphics.Images.ImageFormat.Png, new PowerSharp.Graphics.Geometry.Size2I(8, 8), effects: ImageEffectChain.Create(new GrayscaleEffect())));
                XpsTestExport.Fill(builder, PatternPaint.FromImage(tile, new RectangleF(0f, 0f, 10f, 10f)));
            },
            s_points);

        Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
    }

    // RGBA, grey with alpha, or a tRNS chunk.
    private static bool HasAlpha(byte[] png)
    {
        return png[25] is 4 or 6 || png.AsSpan().IndexOf("tRNS"u8) >= 0;
    }

    private static (int Width, int Height, byte ColorType) Header(byte[] png)
    {
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)), png[25]);
    }
}
