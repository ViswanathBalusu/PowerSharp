// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>Compound lines and inset alignment (T24.02.07, FR-SCN-102, FR-SCN-103, RR-SCN-003). Lines are 9 points wide.</summary>
[TestClass]
public sealed class CompoundLineTests
{
    private const float Width = 9;

    /// <summary>A box of 100 × 60 that runs clockwise from its top left corner.</summary>
    private static readonly Path s_box = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(100, 0)).LineTo(new(100, 60)).LineTo(new(0, 60)).Close().ToPath();

    private static readonly Path s_line = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(100, 0)).ToPath();

    /// <summary>The bands from the outside in, as distances outside of the box; the ratios 1:1:1, 3:1:1, 1:1:3 and 1:1:2:1:1 were measured.</summary>
    [TestMethod]
    [DataRow(CompoundLine.Double, new[] { 4.5f, 1.5f, -1.5f, -4.5f })]
    [DataRow(CompoundLine.ThickThin, new[] { 4.5f, -0.9f, -2.7f, -4.5f })]
    [DataRow(CompoundLine.ThinThick, new[] { 4.5f, 2.7f, 0.9f, -4.5f })]
    [DataRow(CompoundLine.Triple, new[] { 4.5f, 3f, 1.5f, -1.5f, -3f, -4.5f })]
    public void Expand_Box_SplitsTheWidth(CompoundLine compound, float[] edges)
    {
        Path[] bands = CompoundLineExpander.Expand(s_box, new StrokeStyle(Width, join: StrokeJoin.Miter), compound);

        Assert.HasCount(edges.Length / 2, bands);
        for (int i = 0; i < bands.Length; i++)
        {
            float outer = edges[2 * i];
            float inner = edges[(2 * i) + 1];
            RectangleF bounds = bands[i].Bounds;
            Assert.AreEqual(-outer, bounds.X, 1e-3f);
            Assert.AreEqual(100 + (2 * outer), bounds.Width, 1e-3f);
            Assert.AreEqual(60 + (2 * outer), bounds.Height, 1e-3f);

            // Along the middle of the left side, and across the whole box: a ring has no inside.
            Assert.IsTrue(IsInside(bands[i], new Vector2(-outer + 0.05f, 30)));
            Assert.IsTrue(IsInside(bands[i], new Vector2(-inner - 0.05f, 30)));
            Assert.IsFalse(IsInside(bands[i], new Vector2(-inner + 0.05f, 30)));
            Assert.IsFalse(IsInside(bands[i], new Vector2(50, 30)));
        }
    }

    /// <summary>The thick band of <c>thickThin</c> lies on the left of the direction, which is above a line that runs to the right.</summary>
    [TestMethod]
    [DataRow(StrokeCap.Flat, 0)]
    [DataRow(StrokeCap.Square, 4.5)]
    public void Expand_OpenLine_HasTheThickBandOnTheLeft(StrokeCap cap, double extension)
    {
        Path[] bands = CompoundLineExpander.Expand(s_line, new StrokeStyle(Width, cap), CompoundLine.ThickThin);

        AssertBounds((float)-extension, -4.5f, (float)(100 + extension), 0.9f, bands[0].Bounds);
        AssertBounds((float)-extension, 2.7f, (float)(100 + extension), 4.5f, bands[1].Bounds);
    }

    /// <summary>PowerPoint fills round caps across all bands.</summary>
    [TestMethod]
    public void Expand_RoundCaps_AreFilledAcrossTheBands()
    {
        Path[] bands = CompoundLineExpander.Expand(s_line, new StrokeStyle(Width, StrokeCap.Round), CompoundLine.Double);

        AssertBounds(-4.5f, -4.5f, 104.5f, 4.5f, bands[0].Bounds);
        Assert.IsTrue(IsInside(bands[0], new Vector2(-2, 0)));
        Assert.IsTrue(IsInside(bands[0], new Vector2(102, 0)));
        Assert.IsFalse(IsInside(bands[0], new Vector2(50, 0)));
    }

    [TestMethod]
    public void Expand_Dashes_ApplyToEveryBand()
    {
        Path[] bands = CompoundLineExpander.Expand(s_line, new StrokeStyle(Width, dashArray: [30, 20]), CompoundLine.Double);

        foreach (Path band in bands)
        {
            Assert.AreEqual(2, band.SubpathCount);
            Assert.AreEqual(80f, band.Bounds.X + band.Bounds.Width, 1e-3f);
        }
    }

    [TestMethod]
    public void Line_InsetEllipse_StrokesTwiceTheWidthInsideAnAntialiasedClip()
    {
        ScenePage page = Draw(PresetShape.Ellipse, CompoundLine.Single);

        PushClipView clip = page.Commands(Opcode.PushClip).Single().AsPushClip();
        StrokePathView stroke = page.Commands(Opcode.StrokePath).Single().AsStrokePath();
        Assert.IsTrue(clip.Antialias);
        Assert.AreEqual(ShapeOutline.FillRule, clip.FillRule);
        Assert.AreEqual(clip.Path, stroke.Path);
        Assert.AreEqual(18f, page.DisplayList.Resources.Strokes[stroke.Stroke].Width);
    }

    /// <summary>The arc runs clockwise from the top (50, 0) to the right (100, 25); the line lies on its right, which is inside.</summary>
    [TestMethod]
    public void Line_InsetArc_LiesInsideWithoutAClip()
    {
        ScenePage page = Draw(PresetShape.Arc, CompoundLine.Single);

        Assert.IsEmpty(page.Commands(Opcode.PushClip));
        FillPathView fill = page.Commands(Opcode.FillPath).Single().AsFillPath();
        RectangleF bounds = page.DisplayList.Resources.Paths[fill.Path].Bounds;
        Assert.AreEqual(FillRule.NonZero, fill.FillRule);
        Assert.AreEqual(50f, bounds.X, 0.15f);
        Assert.AreEqual(0f, bounds.Y, 0.03f);
        Assert.AreEqual(100f, bounds.X + bounds.Width, 0.03f);
        Assert.AreEqual(25f, bounds.Y + bounds.Height, 0.6f);
        Assert.IsTrue(IsInside(page.DisplayList.Resources.Paths[fill.Path], new Vector2(51, 8)));
        Assert.IsFalse(IsInside(page.DisplayList.Resources.Paths[fill.Path], new Vector2(51, 10)));
    }

    [TestMethod]
    public void Line_InsetDoubleBox_KeepsItsBandsInside()
    {
        ScenePage page = Draw(PresetShape.Rectangle, CompoundLine.Double);

        float[] lefts = [.. page.Commands(Opcode.FillPath).Select(fill => page.DisplayList.Resources.Paths[fill.AsFillPath().Path].Bounds.X)];
        Assert.HasCount(2, lefts);
        Assert.AreEqual(0f, lefts[0], 1e-3f);
        Assert.AreEqual(6f, lefts[1], 1e-3f);
    }

    private static ScenePage Draw(PresetShape preset, CompoundLine compound)
    {
        return StrokeStyleMapperTests.Draw(
            new LineProperties(Length.FromPoints(Width), compound: compound, alignment: PenAlignment.Inset, fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), join: LineJoin.Miter()),
            preset: preset);
    }

    private static void AssertBounds(float left, float top, float right, float bottom, RectangleF bounds)
    {
        Assert.AreEqual(left, bounds.X, 0.03f);
        Assert.AreEqual(top, bounds.Y, 0.03f);
        Assert.AreEqual(right, bounds.X + bounds.Width, 0.2f);
        Assert.AreEqual(bottom, bounds.Y + bounds.Height, 0.2f);
    }

    /// <summary>Counts the windings of the straight and curved edges, which are flattened, around a point.</summary>
    private static bool IsInside(Path path, Vector2 point)
    {
        var points = new System.Buffers.ArrayBufferWriter<Vector2>();
        var subpaths = new System.Buffers.ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, 0.01f, points, subpaths);
        int winding = 0;
        foreach (FlatSubpath subpath in subpaths.WrittenSpan)
        {
            ReadOnlySpan<Vector2> ring = points.WrittenSpan.Slice(subpath.Start, subpath.Count);
            Vector2 a = ring[^1];
            foreach (Vector2 b in ring)
            {
                if (a.Y <= point.Y != b.Y <= point.Y && a.X + ((point.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X)) > point.X)
                {
                    winding += b.Y > a.Y ? 1 : -1;
                }

                a = b;
            }
        }

        return winding != 0;
    }
}
