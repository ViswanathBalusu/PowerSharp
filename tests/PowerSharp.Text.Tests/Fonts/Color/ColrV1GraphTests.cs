// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Color;
using static PowerSharp.Testing.Fonts.ColorTestFont;

namespace PowerSharp.Text.Tests.Fonts.Color;

/// <summary>The paint graphs of <c>COLR</c> version 1 as drawing commands (T12.16.02, FR-LYT-335, FR-LYT-431).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColrV1GraphTests
{
    private static readonly ColorF s_text = new(0, 0, 0, 1);

    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void Version1_IsPreferredAndMultipliesAlpha()
    {
        ColorGlyph glyph = Read(Glyph(2, Solid(3, 0.5)));

        Assert.AreEqual(ColorGlyphFormats.ColrV1, glyph.Format);
        (RectangleF box, ColorF color) = ColrV0Tests.Fills(glyph.Content).Single();
        Assert.AreEqual(new RectangleF(0, 0, 500, 1000), box);
        Assert.AreEqual(new ColorF(1, 1, 1, 64 / 255f), color);
    }

    /// <summary>A side with one alpha in an outline is a clip and a group opacity, so that outputs keep vectors.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void InsideASolidPaint_IsAClipAndAnOpacity()
    {
        byte[] left = Glyph(2, Solid(0));

        CollectionAssert.AreEqual(new[] { Opcode.PushClip, Opcode.FillPath, Opcode.PopClip }, Opcodes(Read(Composite(left, 5, Glyph(3, Solid(1))))));
        CollectionAssert.AreEqual(new[] { Opcode.PushClip, Opcode.FillPath, Opcode.PopClip }, Opcodes(Read(Composite(Glyph(3, Solid(1)), 6, left))));

        ColorGlyph faint = Read(Composite(left, 5, Solid(1, 0.5)));
        CollectionAssert.AreEqual(new[] { Opcode.PushLayer, Opcode.FillPath, Opcode.PopLayer }, Opcodes(faint));
        Assert.AreEqual(0.5f, faint.Content.Commands[0].AsPushLayer(faint.Content.Payloads).Parameters.Opacity);
        Assert.IsEmpty(Opcodes(Read(Composite(left, 5, Solid(1, 0)))));
    }

    /// <summary>One axis. In its middle the alpha is 1 - 0.5 / 2 and the move 100 + 400 / 2; the vertical move has no entry.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    [DataRow(0, 1, 100)]
    [DataRow(8192, 0.75, 300)]
    [DataRow(16384, 0.5, 500)]
    public void Variations_MoveTheValuesOfThePaints(int weight, double alpha, double left)
    {
        byte[] fvar = [.. U16(1, 0, 16, 2, 1, 20, 0, 8), .. "wght"u8, .. U32(0, 0, 100 * 65536), .. U16(0, 256)];
        byte[] store = [.. U16(1), .. U32(12), .. U16(1), .. U32(22), .. U16(1, 1, 0, 16384, 16384), .. U16(2, 1, 1, 0, -8192, 400)];
        byte[] solid = [3, .. U16(0, 16384), .. U32(0)];
        byte[] move = [15, .. U24(12), .. U16(100, 0), .. U32(1), .. Glyph(2, solid)];
        FontFace face = FontFace.Load(Create(("COLR", ColrV1([(4, move)], variations: store)), ("CPAL", Palette), ("fvar", fvar)))[0];

        ColorGlyph glyph = face.GetColorGlyph(4, s_text, VariationCoordinates.FromNormalized([weight]))!;

        Command command = glyph.Content.Commands.ToArray().First(static command => command.Opcode == Opcode.PushTransform);
        Assert.AreEqual(left, command.AsPushTransform(glyph.Content.Payloads).Transform.M31, 0.01);
        (_, ColorF color) = ColrV0Tests.Fills(glyph.Content).Single();
        Assert.AreEqual(alpha, color.A, 0.005);
    }

    /// <summary>p2 is not perpendicular: the end is the projection of p1 on the line through p0 that is perpendicular to p0–p2.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void LinearGradient_EndsOnThePerpendicular()
    {
        var paint = (LinearGradientPaint)Paint(Glyph(1, Gradient(4, [0, 0, 1000, 0, 1000, 1000], 2, (0, 0), (1, 1))));

        Assert.AreEqual((0f, 0f), (paint.Start.X, paint.Start.Y));
        Assert.AreEqual((500f, -500f), (paint.End.X, paint.End.Y));
        Assert.AreEqual((ExtendMode.Reflect, AlphaInterpolation.Premultiplied), (paint.Extend, paint.AlphaInterpolation));
    }

    /// <summary>Stops at 0.25 and 1.5 of a line of 1000 units: the paint runs from 250 to 1500.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void StopsOutsideTheLine_MoveItsEnds()
    {
        var paint = (LinearGradientPaint)Paint(Glyph(1, Gradient(4, [0, 0, 1000, 0, 0, 1000], 0, (1.5, 1), (0.25, 0))));

        Assert.AreEqual((250f, 1500f), (paint.Start.X, paint.End.X));
        Assert.AreEqual((0f, 1f), (paint.Stops.AsSpan()[0].Offset, paint.Stops.AsSpan()[1].Offset));
        Assert.AreEqual(new ColorF(1, 0, 0, 1), paint.Stops.AsSpan()[0].Color);
    }

    /// <summary>The radius grows from 100 to 300 on the line; at the stop −1 it would be −100, so the paint starts at −0.5, where it is 0.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void RadialGradient_IsCutWhereTheRadiusIsZero()
    {
        var paint = (RadialGradientPaint)Paint(Glyph(1, Gradient(6, [500, 500, 100, 500, 500, 300], 0, (-1, 0), (0, 2), (1, 1))));

        Assert.AreEqual(0f, paint.FocalRadius, 0.01f);
        Assert.AreEqual(300f, paint.Radius, 0.01f);
        GradientStop[] stops = paint.Stops.AsSpan().ToArray();
        Assert.HasCount(3, stops);
        Assert.AreEqual(1 / 3f, stops[1].Offset, 1e-4f);
        Assert.AreEqual(new ColorF(0.5f, 0, 0.5f, 1), stops[0].Color);
    }

    /// <summary>A repeated line of period 2 (radius 400) from −100 to 300 is the same as the one from 300 to 700.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void RepeatedRadialGradient_MovesByWholePeriods()
    {
        var paint = (RadialGradientPaint)Paint(Glyph(1, Gradient(6, [500, 500, 100, 500, 500, 300], 1, (-1, 0), (1, 1))));

        Assert.AreEqual((300f, 700f), (paint.FocalRadius, paint.Radius));
    }

    /// <summary>The stored angles are biased by 180 degrees: −0.5 is 90 degrees and 0.5 is 270 degrees.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void SweepGradient_AddsTheBias()
    {
        var paint = (SweepGradientPaint)Paint(Glyph(1, Gradient(8, [500, 500, F2Dot14(-0.5), F2Dot14(0.5)], 0, (0, 0), (1, 1))));

        Assert.AreEqual(Math.PI / 2, paint.StartAngle, 1e-5);
        Assert.AreEqual(Math.PI * 1.5, paint.EndAngle, 1e-5);
    }

    [TestMethod]
    [Requirement("FR-LYT-335")]
    [DataRow(14, new[] { 10, 20 }, 110f, 220f, DisplayName = "translate")]
    [DataRow(16, new[] { 32767, 8192 }, 199.99f, 100f, DisplayName = "scale")]
    [DataRow(18, new[] { 8192, 8192, 100, 0 }, 100f, 100f, DisplayName = "scale around a center")]
    [DataRow(20, new[] { 8192 }, 50f, 100f, DisplayName = "uniform scale")]
    [DataRow(22, new[] { 8192, 0, 200 }, 50f, 200f, DisplayName = "uniform scale around a center")]
    [DataRow(24, new[] { 8192 }, -200f, 100f, DisplayName = "rotate 90 degrees")]
    [DataRow(26, new[] { 8192, 100, 0 }, -100f, 0f, DisplayName = "rotate around a center")]
    [DataRow(28, new[] { 4096, 0 }, -100f, 200f, DisplayName = "skew x by 45 degrees")]
    [DataRow(28, new[] { 0, 4096 }, 100f, 300f, DisplayName = "skew y by 45 degrees")]
    [DataRow(30, new[] { 4096, 0, 0, 200 }, 100f, 200f, DisplayName = "skew around a center")]
    public void Transforms_MapThePoint100And200(int format, int[] fields, float x, float y)
    {
        ColorGlyph glyph = Read(Transform(format, fields, Glyph(1, Solid(0))));

        Command command = glyph.Content.Commands[0];
        Assert.AreEqual(Opcode.PushTransform, command.Opcode);
        var point = Vector2.Transform(new Vector2(100, 200), command.AsPushTransform(glyph.Content.Payloads).Transform);
        Assert.AreEqual(x, point.X, 0.02f);
        Assert.AreEqual(y, point.Y, 0.02f);
    }

    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void FillInsideATransform_MovesThePaintOnly()
    {
        ColorGlyph glyph = Read(Glyph(1, Affine([2, 0, 0, 1, 50, 60], Gradient(4, [0, 0, 100, 0, 0, 100], 0, (0, 0), (1, 1)))));

        Assert.AreEqual(1, glyph.Content.CommandCount);
        Assert.AreEqual(new Matrix3x2(2, 0, 0, 1, 50, 60), ((LinearGradientPaint)Paint(glyph)).Transform);
    }

    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void Composites_UseALayerOnlyWhereTheyNeedTheBackdrop()
    {
        byte[] left = Glyph(2, Solid(0));
        byte[] lower = Glyph(3, Solid(1));

        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.FillPath }, Opcodes(Read(Composite(left, 3, lower))));
        CollectionAssert.AreEqual(new[] { Opcode.FillPath }, Opcodes(Read(Composite(left, 1, lower))));
        Assert.IsEmpty(Opcodes(Read(Composite(left, 0, lower))));
        CollectionAssert.AreEqual(
            new[] { Opcode.PushLayer, Opcode.FillPath, Opcode.PushLayer, Opcode.FillPath, Opcode.PopLayer, Opcode.PopLayer },
            Opcodes(Read(Composite(left, 7, lower))));
    }

    /// <summary>A fill without bounds is drawn only when something limits it, and then covers that.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void UnboundedGlyph_NeedsAClipBox()
    {
        FontFace open = ColrV0Tests.Load(out RecordingDiagnosticsSink sink, ColrV1([(4, Solid(0))]));
        Assert.IsNull(open.GetColorGlyph(4, s_text));
        CollectionAssert.AreEqual(new List<string> { "PS1202" }, sink.Codes.ToList());

        FontFace clipped = ColrV0Tests.Load(out sink, ColrV1([(4, Solid(0))], clips: [[4, 10, 20, 110, 220]]));
        ColorGlyph glyph = clipped.GetColorGlyph(4, s_text)!;
        Assert.AreEqual(new RectangleF(10, 20, 100, 200), glyph.Bounds);
        Assert.AreEqual(new RectangleF(10, 20, 100, 200), ColrV0Tests.Fills(glyph.Content).Single().Box);
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void LayersAndColorGlyphs_AreFollowed()
    {
        FontFace face = ColrV0Tests.Load(out RecordingDiagnosticsSink sink, ColrV1([(4, Layers(2, 1)), (5, ColrGlyph(4))], [Solid(3), Glyph(1, Solid(0)), Glyph(2, Solid(1))]));

        ColorF[] colors = [.. ColrV0Tests.Fills(face.GetColorGlyph(5, s_text)!.Content).Select(static fill => fill.Color)];

        CollectionAssert.AreEqual(new ColorF[] { new(1, 0, 0, 1), new(0, 1, 0, 1) }, colors);
        sink.AssertNone();
    }

    /// <summary>A layer that contains the glyph itself is left out; the other layer is drawn.</summary>
    [TestMethod]
    [Requirement("FR-LYT-431")]
    public void Cycle_IsLeftOut()
    {
        FontFace face = ColrV0Tests.Load(out RecordingDiagnosticsSink sink, ColrV1([(4, Layers(2, 0))], [ColrGlyph(4), Glyph(2, Solid(1))]));

        Assert.AreEqual(new ColorF(0, 1, 0, 1), ColrV0Tests.Fills(face.GetColorGlyph(4, s_text)!.Content).Single().Color);
        CollectionAssert.AreEqual(new List<string> { "PS1202" }, sink.Codes.ToList());
    }

    /// <summary>32 nested paints are drawn, 33 are not.</summary>
    [TestMethod]
    [Requirement("FR-LYT-431")]
    [DataRow(30, 1)]
    [DataRow(31, 0)]
    public void Nesting_IsLimited(int transforms, int fills)
    {
        byte[] paint = Glyph(1, Solid(0));
        for (int i = 0; i < transforms; i++)
        {
            paint = Transform(14, [1, 0], paint);
        }

        Assert.HasCount(fills, ColrV0Tests.Fills(Read(paint).Content));
    }

    /// <summary>Each of 20 layers draws the next one 200 times: 200^19 paints without a limit.</summary>
    [TestMethod]
    [Requirement("FR-LYT-431")]
    public void FanOut_IsLimited()
    {
        // The layer list has 200 references to every level: the layers of level n start at 200 n.
        List<byte[]> layers = [];
        for (int level = 0; level < 15; level++)
        {
            for (int i = 0; i < 200; i++)
            {
                layers.Add(level == 14 ? Glyph(1, Solid(0)) : Layers(200, 200 * (level + 1)));
            }
        }

        FontFace face = ColrV0Tests.Load(out RecordingDiagnosticsSink sink, ColrV1([(4, Layers(200, 0))], [.. layers]));
        var clock = Stopwatch.StartNew();

        ColorGlyph glyph = face.GetColorGlyph(4, s_text)!;

        Assert.IsLessThanOrEqualTo(16_384, glyph.Content.CommandCount);
        Assert.IsLessThan(TimeSpan.FromSeconds(5), clock.Elapsed);
        CollectionAssert.AreEqual(new List<string> { "PS1202" }, sink.Codes.ToList());
    }

    /// <summary>Every shorter table and every table with one changed byte is read without an exception.</summary>
    [TestMethod]
    [Requirement("FR-LYT-431")]
    public void DamagedTables_DoNotThrow()
    {
        byte[] colr = ColrV1(
            [(4, Composite(Glyph(1, Gradient(6, [500, 500, 100, 500, 500, 300], 1, (-1, 0), (1, 1))), 5, Layers(2, 0))), (5, ColrGlyph(4))],
            [Glyph(2, Affine([1, 0, 0, 1, 0, 0], Gradient(8, [500, 500, 0, 9000], 2, (0, 0), (1, 1)))), Transform(24, [5000], Glyph(3, Gradient(4, [0, 0, 9, 9, 9, 0], 0, (0, 0), (1, 1))))],
            [[4, 0, 0, 900, 900]]);
        for (int i = 0; i < colr.Length; i++)
        {
            foreach (byte flip in new byte[] { 0, 1, 0x80, 0xFF })
            {
                byte[] changed = [.. colr];
                changed[i] ^= flip;
                FontFace face = FontFace.Load(ColorTestFont.Create(("COLR", flip == 0 ? changed[..i] : changed), ("CPAL", Palette)))[0];
                _ = face.GetColorGlyph(4, s_text);
                _ = face.GetColorGlyph(5, s_text);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void NotoColorEmoji_DrawsTheGrinningFace()
    {
        byte[] font = TestFontFiles.Get("Noto Color Emoji").ReadAllBytes();
        var sink = new RecordingDiagnosticsSink();
        FontFace face = FontFace.Load(font, new FontLoadOptions { Diagnostics = sink })[0];
        int drawn = 0;
        for (int codePoint = 0x1F600; codePoint < 0x1F650; codePoint++)
        {
            if (face.TryGetGlyph(codePoint, out ushort glyph) && face.GetColorGlyph(glyph, s_text) is { } color)
            {
                Assert.IsGreaterThan(2, color.Content.CommandCount);
                drawn++;
            }
        }

        Assert.AreEqual(80, drawn);
        sink.AssertNone();
    }

    private static ColorGlyph Read(byte[] paint)
    {
        return ColrV0Tests.Load(out _, ColrV1([(4, paint)])).GetColorGlyph(4, s_text)!;
    }

    private static Paint Paint(byte[] paint)
    {
        return Paint(Read(paint));
    }

    private static Paint Paint(ColorGlyph glyph)
    {
        DisplayList list = glyph.Content;
        return list.Resources.Paints[list.Commands.ToArray().Single(static command => command.Opcode == Opcode.FillPath).AsFillPath().Paint];
    }

    private static Opcode[] Opcodes(ColorGlyph glyph)
    {
        return [.. glyph.Content.Commands.ToArray().Select(static command => command.Opcode)];
    }
}
