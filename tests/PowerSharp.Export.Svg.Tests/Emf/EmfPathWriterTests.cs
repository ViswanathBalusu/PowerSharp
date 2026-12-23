// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>Paths, fills and strokes of both record sets (T29.14.01, FR-SVG-117 to FR-SVG-120). What they look like is in <see cref="EmfSceneTests"/>.</summary>
[TestClass]
public sealed class EmfPathWriterTests
{
    [TestMethod]
    public void PathObject_HasThePointsAndTheirKinds()
    {
        // A quadratic curve is a cubic one with control points two thirds of the way to its control point.
        var path = new PathBuilder().MoveTo(new Vector2(0f, 0f)).QuadTo(new Vector2(30f, 60f), new Vector2(60f, 0f)).LineTo(new Vector2(60f, 90f)).Close()
            .MoveTo(new Vector2(5f, 5f)).LineTo(new Vector2(6f, 7f)).ToPath();
        byte[] data = EmfPathWriter.ToObject(path)!;
        Assert.AreEqual(0xDBC01002u, BinaryPrimitives.ReadUInt32LittleEndian(data));
        Assert.AreEqual(7, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)));
        Assert.AreEqual(0, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8)));
        float[] expected = [0f, 0f, 20f, 40f, 40f, 40f, 60f, 0f, 60f, 90f, 5f, 5f, 6f, 7f];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(12 + (4 * i))), 1e-4f);
        }

        // Start, three of a curve, a line that closes the figure; then an open line; one byte fills the last four.
        Assert.AreEqual("00030303810001" + "00", Convert.ToHexString(data.AsSpan(12 + 56)));
    }

    [TestMethod]
    public void Gdi_HasAPathBracket()
    {
        using var scene = new EmfScene(white: false);
        scene.Fill(new PathBuilder().MoveTo(new Vector2(1.03f, 2f)).LineTo(new Vector2(50f, 2f)).CubicTo(new Vector2(60f, 10f), new Vector2(60f, 20f), new Vector2(50f, 30f)).Close().ToPath(), 0x112233);
        EmfFile file = scene.Write(EmfMode.GdiOnly);
        int start = file.Order.IndexOf(59);

        // BEGINPATH, MOVETOEX, POLYLINETO, POLYBEZIERTO, CLOSEFIGURE, ENDPATH, the brush, FILLPATH.
        EmfFile.AreEqual([59, 27, 6, 5, 61, 60, 39, 37, 62], file.Order.GetRange(start, 9));
        EmfFileRecord move = file.OfType(27).Single();
        Assert.AreEqual(21, move.I32(0));
        Assert.AreEqual(40, move.I32(4));

        // BS_SOLID and the color as 0x00BBGGRR.
        EmfFileRecord brush = file.OfType(39).Single();
        Assert.AreEqual(0u, brush.U32(4));
        Assert.AreEqual(0x332211u, brush.U32(8));
    }

    [TestMethod]
    public void NonzeroFill_HasNoOverlapInEmfPlus()
    {
        // Two squares of the same direction that overlap: EMF+ fills by the even-odd rule, so it gets their union.
        Path both = Squares(10f, 40f);
        using var scene = new EmfScene(white: false);
        scene.Fill(both, 0xFF0000);
        EmfFile file = scene.Write();
        EmfFileRecord path = file.OfType(0x4008).Single();
        Assert.AreEqual(8u, path.U32(4));
        Assert.AreEqual(2u, file.OfType(19).Last().U32(0));

        // Without an overlap the path stays as it is.
        using var apart = new EmfScene(white: false);
        apart.Fill(Squares(10f, 10f), 0xFF0000, rule: FillRule.EvenOdd);
        Assert.AreEqual(1u, apart.Write().OfType(19).Last().U32(0));
    }

    [TestMethod]
    public void Alpha_IsInTheColorAndAPictureForGdi()
    {
        using var scene = new EmfScene(white: false);
        scene.Fill(EmfScene.Rectangle(10f, 10f, 40f, 40f), 0x102030, 0.5f);
        EmfFile file = scene.Write();
        Assert.AreEqual(0x80102030u, file.OfType(0x4014).Single().U32(0));
        Assert.AreEqual(0, file.Count(62));
        Assert.AreEqual(1, file.Count(114));
        Assert.AreEqual(1, file.Count(67));
    }

    [TestMethod]
    [DataRow(StrokeCap.Flat, false, 1, 1)]
    [DataRow(StrokeCap.Round, false, 0, 0)]
    [DataRow(StrokeCap.Square, false, 0, 0)]
    [DataRow(StrokeCap.Flat, true, 0, 0)]
    public void DashedStroke_IsAPenOrItsOutline(StrokeCap cap, bool closed, int plusPens, int gdiPens)
    {
        using var scene = new EmfScene(white: false);
        PathBuilder path = new PathBuilder().MoveTo(new Vector2(10f, 10f)).LineTo(new Vector2(90f, 10f)).LineTo(new Vector2(90f, 60f));
        scene.Stroke((closed ? path.Close() : path).ToPath(), new StrokeStyle(2f, cap, dashArray: [8f, 4f]), 0xFF0000);
        EmfFile file = scene.Write();
        Assert.AreEqual(plusPens, file.Count(0x4015));
        Assert.AreEqual(1 - plusPens, file.Count(0x4014));
        Assert.AreEqual(gdiPens, file.Count(64));
        Assert.AreEqual(1 - gdiPens, file.Count(62));
    }

    [TestMethod]
    public void Pens_HaveTheirWidthCapsAndJoins()
    {
        using var scene = new EmfScene(white: false);
        var line = new PathBuilder().MoveTo(new Vector2(10f, 10f)).LineTo(new Vector2(90f, 10f)).LineTo(new Vector2(90f, 60f)).ToPath();
        scene.Stroke(line, new StrokeStyle(2.5f, StrokeCap.Square, StrokeJoin.Bevel), 0x102030);
        scene.Stroke(line, StrokeStyle.Hairline, 0x102030);
        EmfFile file = scene.Write();

        // PS_GEOMETRIC | PS_ENDCAP_SQUARE | PS_JOIN_BEVEL with 50 units; then a cosmetic pen.
        EmfFileRecord[] pens = [.. file.OfType(95)];
        Assert.AreEqual(0x11100u, pens[0].U32(20));
        Assert.AreEqual(50u, pens[0].U32(24));
        Assert.AreEqual(0x302010u, pens[0].U32(32));
        Assert.AreEqual(0u, pens[1].U32(20) & 0x10000);

        // Version, type; the fields that are there, the unit, the width, both caps, the join.
        EmfFileRecord[] objects = [.. file.OfType(0x4008).Where(r => (r.Flags >> 8) == 2)];
        Assert.AreEqual(2.5f, objects[0].F32(16));
        EmfFile.AreEqual([1, 1, 1], new[] { objects[0].I32(20), objects[0].I32(24), objects[0].I32(28) });
        Assert.AreEqual(0f, objects[1].F32(16));
    }

    [TestMethod]
    public void LongPath_IsCutForGdi()
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(0f, 0f));
        for (int i = 1; i <= 3000; i++)
        {
            _ = builder.LineTo(new Vector2(i % 200, i / 30f));
        }

        using var scene = new EmfScene(white: false);
        scene.Stroke(builder.ToPath(), new StrokeStyle(1f), 0xFF0000);
        EmfFile.AreEqual([1359, 1359, 282], scene.Write().OfType(6).Select(r => r.U32(16)).ToArray());
    }

    // Two squares of the same direction: one at 10 with a side, and one from 30 to 70.
    private static Path Squares(float at, float side)
    {
        var builder = new PathBuilder();
        foreach ((float x, float size) in new[] { (at, side), (30f, 40f) })
        {
            _ = builder.MoveTo(new Vector2(x, x)).LineTo(new Vector2(x + size, x)).LineTo(new Vector2(x + size, x + size)).LineTo(new Vector2(x, x + size)).Close();
        }

        return builder.ToPath();
    }
}
