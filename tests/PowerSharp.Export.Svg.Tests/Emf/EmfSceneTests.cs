// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>Scenes for every construct, written and read back by both record sets: the similarity with the page is at least 0.98 by EMF+ and 0.95 by GDI (RR-SVG-010, FR-SVG-134).</summary>
[TestClass]
public sealed class EmfSceneTests
{
    private static readonly Dictionary<string, Action<EmfScene>> s_scenes = new(StringComparer.Ordinal)
    {
        ["solid"] = s =>
        {
            s.Fill(EmfScene.Rectangle(10.3f, 12.7f, 60f, 40f), 0x2060C0);
            s.Fill(EmfScene.Ellipse(80f, 10f, 90f, 60f), 0xC03020);
        },
        ["alpha"] = s =>
        {
            s.Fill(EmfScene.Rectangle(10f, 10f, 90f, 60f), 0x2060C0);
            s.Fill(EmfScene.Ellipse(50f, 30f, 100f, 70f), 0xC03020, 0.5f);
        },
        ["star-nonzero"] = s => s.Fill(Star(), 0x208040),
        ["star-evenodd"] = s => s.Fill(Star(), 0x208040, rule: FillRule.EvenOdd),
        ["quads"] = s => s.Fill(new PathBuilder().MoveTo(new Vector2(20f, 100f)).QuadTo(new Vector2(100f, -60f), new Vector2(180f, 100f)).Close().ToPath(), 0x604090),
        ["strokes"] = s =>
        {
            var line = new PathBuilder().MoveTo(new Vector2(20f, 30f)).LineTo(new Vector2(90f, 20f)).LineTo(new Vector2(40f, 70f)).ToPath();
            s.Stroke(line, new StrokeStyle(8f, StrokeCap.Round, StrokeJoin.Round), 0x2060C0);
            s.Builder.PushTransform(Matrix3x2.CreateTranslation(80f, 0f));
            s.Stroke(line, new StrokeStyle(8f, StrokeCap.Square, StrokeJoin.Miter), 0xC03020);
            s.Builder.PopTransform();
            s.Builder.PushTransform(Matrix3x2.CreateTranslation(20f, 45f));
            s.Stroke(line, new StrokeStyle(5f, StrokeCap.Flat, StrokeJoin.Bevel), 0x208040);
            s.Builder.PopTransform();
        },
        ["thin"] = s =>
        {
            for (int i = 0; i < 8; i++)
            {
                s.Stroke(EmfScene.Rectangle(10f + (i * 9f), 10f + (i * 5f), 60f, 40f), new StrokeStyle(0.25f + (0.25f * i)), 0x203040);
            }
        },
        ["dashes"] = s =>
        {
            for (int i = 0; i < 3; i++)
            {
                var cap = (StrokeCap)i;
                s.Stroke(new PathBuilder().MoveTo(new Vector2(15f, 25f + (30f * i))).LineTo(new Vector2(185f, 25f + (30f * i))).ToPath(), new StrokeStyle(6f, cap, dashArray: [18f, 12f, 6f, 12f], dashOffset: 5f * i), 0x203040);
            }

            s.Stroke(EmfScene.Rectangle(15f, 95f, 170f, 15f), new StrokeStyle(2f, dashArray: [6f, 4f]), 0xC03020);
        },
        ["stroke-alpha"] = s => s.Stroke(EmfScene.Ellipse(20f, 20f, 160f, 80f), new StrokeStyle(12f), 0xC03020, 0.4f),
        ["point"] = s => s.Stroke(new PathBuilder().MoveTo(new Vector2(60f, 60f)).LineTo(new Vector2(60f, 60f)).ToPath(), new StrokeStyle(30f, StrokeCap.Round), 0x2060C0),
        ["linear-pad"] = s => s.Fill(EmfScene.Rectangle(10f, 10f, 180f, 100f), new LinearGradientPaint(new PointF(60f, 30f), new PointF(140f, 80f), EmfScene.Stops((0f, 0xC03020), (0.4f, 0xF0E040), (1f, 0x2060C0)))),
        ["linear-reflect"] = s => s.Fill(EmfScene.Ellipse(10f, 10f, 180f, 100f), new LinearGradientPaint(new PointF(60f, 30f), new PointF(90f, 45f), EmfScene.Stops((0f, 0xC03020), (1f, 0x2060C0)), ExtendMode.Reflect)),
        ["linear-repeat"] = s => s.Fill(EmfScene.Ellipse(10f, 10f, 180f, 100f), new LinearGradientPaint(new PointF(60f, 30f), new PointF(90f, 45f), EmfScene.Stops((0f, 0xC03020), (1f, 0x2060C0)), ExtendMode.Repeat)),
        ["linear-turned"] = s => s.Fill(
            EmfScene.Rectangle(10f, 10f, 180f, 100f),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), EmfScene.Stops((0f, 0xFFFFFF), (1f, 0x2060C0)), transform: new Matrix3x2(80f, 40f, -20f, 70f, 50f, 20f))),
        ["linear-stroke"] = s => s.Stroke(EmfScene.Ellipse(25f, 25f, 150f, 70f), new StrokeStyle(14f), new LinearGradientPaint(new PointF(20f, 0f), new PointF(180f, 0f), EmfScene.Stops((0f, 0xC03020), (1f, 0x2060C0)))),
        ["radial"] = s => s.Fill(EmfScene.Rectangle(10f, 10f, 180f, 100f), new RadialGradientPaint(new PointF(100f, 60f), 0f, new PointF(100f, 60f), 45f, EmfScene.Stops((0f, 0xFFFFFF), (0.5f, 0xF0A040), (1f, 0x602080)))),
        ["radial-focal"] = s => s.Fill(EmfScene.Ellipse(10f, 10f, 180f, 100f), new RadialGradientPaint(new PointF(80f, 45f), 0f, new PointF(100f, 60f), 60f, EmfScene.Stops((0f, 0xFFFFFF), (1f, 0x2060C0)))),
        ["radial-ring"] = s => s.Fill(EmfScene.Rectangle(10f, 10f, 180f, 100f), new RadialGradientPaint(new PointF(100f, 60f), 15f, new PointF(100f, 60f), 55f, EmfScene.Stops((0f, 0xFFFFFF), (1f, 0x602080)))),
        ["rect"] = s => s.Fill(
            EmfScene.Rectangle(10f, 10f, 180f, 100f),
            new RectGradientPaint(new RectangleF(100f, 60f, 0f, 0f), new RectangleF(10f, 10f, 180f, 100f), EmfScene.Stops((0f, 0xFFFFFF), (1f, 0x2060C0)))),
        ["rect-focus"] = s => s.Fill(
            EmfScene.Ellipse(10f, 10f, 180f, 100f),
            new RectGradientPaint(new RectangleF(60f, 40f, 50f, 30f), new RectangleF(20f, 15f, 150f, 85f), EmfScene.Stops((0f, 0xFFFFFF), (0.5f, 0xF0A040), (1f, 0x2060C0)))),
        ["rect-corner"] = s => s.Fill(
            EmfScene.Rectangle(10f, 10f, 180f, 100f),
            new RectGradientPaint(new RectangleF(10f, 10f, 0f, 0f), new RectangleF(10f, 10f, 180f, 100f), EmfScene.Stops((0f, 0xFFFFFF), (1f, 0x2060C0)))),
        ["shape"] = s =>
        {
            Path star = Star();
            PathId id = s.Builder.AddPath(star);
            s.Builder.FillPath(id, s.Builder.AddPaint(new ShapeGradientPaint(id, new RectangleF(100f, 60f, 0f, 0f), EmfScene.Stops((0f, 0xFFFFFF), (1f, 0x2060C0)))));
        },
        ["pattern-preset"] = s =>
        {
            // A preset pattern has 8 by 8 cells on 6 points, which are not whole pixels at the resolution of the pictures (220 dpi).
            var tile = new DisplayListBuilder(new SizeF(6f, 6f));
            PaintId dark = tile.AddPaint(new SolidPaint(EmfScene.Color(0x203040)));
            for (int i = 0; i < 8; i++)
            {
                tile.FillPath(tile.AddPath(EmfScene.Rectangle(0.75f * i, 0.75f * i, 0.75f, 0.75f)), dark, FillRule.NonZero);
            }

            s.Fill(EmfScene.Rectangle(9f, 9f, 180f, 102f), PatternPaint.FromSubList(s.Builder.ImportSubList(tile.Build()), new RectangleF(0f, 0f, 6f, 6f), Matrix3x2.Identity));
        },
        ["pattern"] = s =>
        {
            var tile = new DisplayListBuilder(new SizeF(8f, 8f));
            tile.FillPath(tile.AddPath(EmfScene.Rectangle(0f, 0f, 4f, 4f)), tile.AddPaint(new SolidPaint(EmfScene.Color(0x2060C0))));
            tile.FillPath(tile.AddPath(EmfScene.Rectangle(4f, 4f, 4f, 4f)), tile.AddPaint(new SolidPaint(EmfScene.Color(0xC03020))));
            s.Fill(EmfScene.Ellipse(10f, 10f, 180f, 100f), PatternPaint.FromSubList(s.Builder.ImportSubList(tile.Build()), new RectangleF(0f, 0f, 8f, 8f), Matrix3x2.CreateRotation(0.3f)));
        },
        ["image-paint"] = s => s.Fill(EmfScene.Ellipse(10f, 10f, 180f, 100f), new ImagePaint(s.Builder.AddImage(s.Photo()), ImageTileMode.FlipXY, ImageAlignment.Center, 0.6f, 0.6f)),
        // A tile is 46.4 by 34.8 pixels at 192 pixels per inch: rounded to whole ones, the last repeat would be 3 pixels away. The picture has fewer pixels than the file keeps, so it is not reduced.
        ["image-paint-period"] = s => s.Fill(EmfScene.Rectangle(5f, 5f, 190f, 110f), new ImagePaint(s.Builder.AddImage(s.Photo(40, 30)), ImageTileMode.Tile, ImageAlignment.TopLeft, 0.58f, 0.58f)),
        ["image"] = s =>
        {
            ImageId id = s.Builder.AddImage(s.Photo());
            s.Builder.DrawImage(id, new Matrix3x2(80f, 0f, 0f, 60f, 10f, 10f), EmfScene.Whole);
            s.Builder.DrawImage(id, new Matrix3x2(70f, 25f, -20f, 50f, 115f, 15f), EmfScene.Whole);
        },
        ["image-crop"] = s => s.Builder.DrawImage(s.Builder.AddImage(s.Photo(crop: new RectangleF(0.25f, 0.2f, 0.5f, 0.6f))), new Matrix3x2(160f, 0f, 0f, 90f, 20f, 15f), new RectangleF(0f, 0f, 0.8f, 1f)),
        ["image-transparent"] = s =>
        {
            s.Fill(EmfScene.Rectangle(0f, 40f, 200f, 30f), 0x208040);
            ImageId id = s.Builder.AddImage(s.Photo(transparent: true));
            s.Builder.DrawImage(id, new Matrix3x2(80f, 0f, 0f, 100f, 10f, 10f), EmfScene.Whole);
            s.Builder.DrawImage(id, new Matrix3x2(80f, 0f, 0f, 100f, 110f, 10f), EmfScene.Whole, opacity: 0.4f);
        },
        ["clip"] = s =>
        {
            s.Builder.PushClip(s.Builder.AddPath(EmfScene.Ellipse(20f, 10f, 120f, 90f)));
            s.Builder.PushClip(s.Builder.AddPath(Star()), FillRule.EvenOdd);
            s.Fill(EmfScene.Rectangle(0f, 0f, 200f, 60f), 0x2060C0);
            s.Fill(EmfScene.Rectangle(0f, 60f, 200f, 60f), 0xC03020, 0.5f);
            s.Builder.PopClip();
            s.Builder.PopClip();
            s.Fill(EmfScene.Rectangle(150f, 80f, 40f, 30f), 0x203040);
        },
        ["layer-one"] = s =>
        {
            s.Fill(EmfScene.Rectangle(0f, 40f, 200f, 30f), 0x208040);
            using (s.Builder.Layer(new LayerParams(0.5f)))
            {
                s.Fill(EmfScene.Ellipse(20f, 10f, 160f, 100f), 0xC03020);
            }
        },
        ["layer-two"] = s =>
        {
            s.Fill(EmfScene.Rectangle(0f, 40f, 200f, 30f), 0x208040);
            using (s.Builder.Layer(new LayerParams(0.5f)))
            {
                s.Fill(EmfScene.Ellipse(20f, 10f, 100f, 100f), 0xC03020);
                s.Fill(EmfScene.Ellipse(80f, 10f, 100f, 100f), 0x2060C0);
            }
        },
        ["blend"] = s =>
        {
            s.Fill(EmfScene.Rectangle(0f, 40f, 200f, 30f), 0x60C080);
            using (s.Builder.Layer(new LayerParams(1f, BlendMode.Multiply)))
            {
                s.Fill(EmfScene.Ellipse(20f, 10f, 160f, 100f), 0xF0A040);
            }
        },
        ["scales"] = s =>
        {
            s.Builder.PushTransform(new Matrix3x2(1000f, 0f, 0f, 1000f, 10f, 10f));
            s.Fill(EmfScene.Ellipse(0.0101f, 0.0013f, 0.0607f, 0.0431f), 0x2060C0);
            s.Builder.PopTransform();
            s.Builder.PushTransform(new Matrix3x2(0.001f, 0f, 0f, 0.001f, 100f, 10f));
            s.Stroke(EmfScene.Ellipse(10_000f, 10_000f, 70_000f, 80_000f), new StrokeStyle(6000f), 0xC03020);
            s.Builder.PopTransform();
        },
    };

    public static IEnumerable<object[]> Scenes => s_scenes.Keys.Select(static k => new object[] { k });

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_LooksTheSameByBothRecordSets(string name)
    {
        using var scene = new EmfScene();
        s_scenes[name](scene);
        EmfFile file = scene.Write();
        double plus = scene.Compare(file, gdi: false, name);
        double gdi = scene.Compare(file, gdi: true, name);
        TestContext.WriteLine(FormattableString.Invariant($"{name}: EMF+ {plus:F4}, GDI {gdi:F4}, {file.Bytes.Length} bytes, {scene.Result!.RasterIslands} islands."));
        Assert.IsGreaterThanOrEqualTo(0.98, plus);
        Assert.IsGreaterThanOrEqualTo(0.95, gdi);
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_LooksTheSameWithOneRecordSet(string name)
    {
        using var scene = new EmfScene();
        s_scenes[name](scene);
        EmfFile plus = scene.Write(EmfMode.EmfPlusOnly);
        Assert.AreEqual(0, scene.Result!.GdiRecords);
        Assert.IsGreaterThanOrEqualTo(0.98, scene.Compare(plus, gdi: false));
        EmfFile gdi = scene.Write(EmfMode.GdiOnly);
        Assert.IsEmpty(gdi.Plus);
        Assert.IsGreaterThanOrEqualTo(0.95, scene.Compare(gdi, gdi: false, name + "-only"));
    }

    private static Path Star()
    {
        var builder = new PathBuilder();
        for (int i = 0; i < 5; i++)
        {
            (double sin, double cos) = Math.SinCos(Math.PI * ((0.8 * i) - 0.5));
            var point = new Vector2((float)(100 + (52 * cos)), (float)(62 + (52 * sin)));
            _ = i == 0 ? builder.MoveTo(point) : builder.LineTo(point);
        }

        return builder.Close().ToPath();
    }
}
