// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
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

    // Paints that XPS markup has no form for: every place that may hold one, on the page, in a sub-list and in a vector image.
    private static readonly Dictionary<string, Action<DisplayListBuilder>> s_paints = new(StringComparer.Ordinal)
    {
        ["rectangle gradient past its bounds"] = static b => XpsTestExport.Fill(b, Translucent()),
        ["rectangle gradient stroke past its bounds"] = static b => Stroke(b, Translucent(), new StrokeStyle(6f)),
        ["rectangle gradient hairline"] = static b => Stroke(b, new RectGradientPaint(new RectangleF(120f, 110f, 40f, 20f), new RectangleF(100f, 100f, 100f, 50f), Opaque()), new StrokeStyle(0f)),
        ["rectangle gradient text"] = static b => b.DrawGlyphRun(b.AddGlyphRun(XpsTestExport.Run("AB", [1u, 2u], [12f, 12f], y: 140f)), b.AddPaint(Translucent())),
        ["radial gradient with a focal circle"] = static b => XpsTestExport.Fill(b, Focal()),
        ["radial gradient stroke with a focal circle"] = static b => Stroke(b, Focal(), new StrokeStyle(6f)),
        ["shape gradient"] = static b => XpsTestExport.Fill(b, new ShapeGradientPaint(b.AddPath(XpsTestExport.Box(100f, 100f, 100f, 50f)), new RectangleF(140f, 120f, 20f, 10f), Opaque())),
        ["sweep gradient"] = static b => XpsTestExport.Fill(b, new SweepGradientPaint(new PointF(150f, 125f), 0f, 360f, Opaque())),
        ["tile without a size"] = static b =>
        {
            DisplayListBuilder tile = b.BeginSubList();
            XpsTestExport.Fill(tile, XpsTestExport.Red(), 0f, 0f, 1e-5f, 1f);
            XpsTestExport.Fill(b, PatternPaint.FromSubList(tile.EndSubList(), new RectangleF(0f, 0f, 1e-5f, 1f)));
        },
    };

    public static IEnumerable<string> PaintNames => s_paints.Keys;

    [TestMethod]
    [DynamicData(nameof(PaintNames))]
    public void PaintWithoutAForm_IsAnIslandWhereverItIsUsed(string name)
    {
        XpsExported onPage = XpsTestExport.Run((builder, _) => s_paints[name](builder), s_points);
        XpsExported inList = XpsTestExport.Run(
            (builder, _) =>
            {
                DisplayListBuilder content = builder.BeginSubList();
                s_paints[name](content);
                builder.DrawList(content.EndSubList(), Matrix3x2.Identity);
            },
            s_points);
        XpsExported inImage = XpsTestExport.Run(
            (builder, presentation) =>
            {
                DisplayListBuilder content = builder.BeginSubList();
                s_paints[name](content);
                PresentationImage stored = presentation.Images.Add(XpsTestExport.Picture(2, 2, jpeg: false, 96d));
                ImageId id = builder.AddImage(ImageResource.CreateVector(stored.Id, ImageFormat.Svg, content.EndSubList(), new SizeF(300f, 200f)));
                builder.DrawImage(id, new Matrix3x2(300f, 0f, 0f, 200f, 0f, 0f), new RectangleF(0f, 0f, 1f, 1f));
            },
            s_points);

        XpsExported inMask = XpsTestExport.Run(
            (builder, _) =>
            {
                DisplayListBuilder content = builder.BeginSubList();
                s_paints[name](content);
                builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(content.EndSubList())));
                XpsTestExport.Fill(builder, XpsTestExport.Red());
                builder.PopLayer();
            },
            s_points);

        foreach (XpsExported result in new[] { onPage, inList, inImage, inMask })
        {
            Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
            (int width, int height, _) = Header(result.ImageParts().Single());
            Assert.IsTrue(width > 1 && height > 1, "The island shows the paint.");
        }
    }

    [TestMethod]
    public void RectangleGradientInsideItsBounds_StaysVector()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, _) =>
            {
                XpsTestExport.Fill(builder, new RectGradientPaint(new RectangleF(120f, 110f, 40f, 20f), new RectangleF(100f, 100f, 100f, 50f), Opaque()));
                Stroke(builder, new RectGradientPaint(new RectangleF(120f, 110f, 40f, 20f), new RectangleF(90f, 90f, 120f, 70f), Opaque()), new StrokeStyle(4f));
            },
            s_points);

        Assert.AreEqual(0, result.Result.Statistics.RasterIslands);
    }

    [TestMethod]
    public void RectangleGradientOnMoreDashesThanAFileHolds_IsAnIsland()
    {
        XpsExported result = XpsTestExport.Run(
            (builder, _) => Stroke(
                builder,
                new RectGradientPaint(new RectangleF(120f, 110f, 40f, 20f), new RectangleF(90f, 90f, 120f, 70f), Opaque()),
                new StrokeStyle(4f, dashArray: [0.001f, 0.001f])),
            s_points);

        Assert.AreEqual(1, result.Result.Statistics.RasterIslands);
    }

    [TestMethod]
    public void Islands_AreChargedToTheBudgetOfTheExport()
    {
        var options = new XpsExportOptions
        {
            Thumbnail = null,
            Runtime = new() { Limits = Primitives.Limits.ResourceLimits.Server with { MemoryBudgetBytes = 100_000 } },
        };

        PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException exception = Assert.ThrowsExactly<PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException>(
            () => XpsTestExport.Run((builder, _) => XpsTestExport.Fill(builder, new SweepGradientPaint(new PointF(150f, 125f), 0f, 360f, Opaque())), options));

        Assert.AreEqual(Primitives.Limits.LimitIds.MemoryBudgetBytes, exception.LimitId);
    }

    private static GradientStops Opaque()
    {
        return XpsTestExport.Stops(new ColorF(1f, 0f, 0f, 1f), new ColorF(0f, 0f, 1f, 1f));
    }

    // The focus touches the left side of the bounds, and the painted shapes reach past that side.
    private static RectGradientPaint Translucent()
    {
        return new RectGradientPaint(new RectangleF(120f, 110f, 40f, 20f), new RectangleF(120f, 100f, 60f, 50f), XpsTestExport.Stops(new ColorF(1f, 0f, 0f, 0.5f), new ColorF(0f, 0f, 1f, 1f)));
    }

    private static RadialGradientPaint Focal()
    {
        return new RadialGradientPaint(new PointF(130f, 120f), 5f, new PointF(150f, 125f), 60f, Opaque());
    }

    private static void Stroke(DisplayListBuilder builder, Paint paint, StrokeStyle style)
    {
        builder.StrokePath(builder.AddPath(XpsTestExport.Box(100f, 100f, 100f, 50f)), builder.AddStroke(style), builder.AddPaint(paint));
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
