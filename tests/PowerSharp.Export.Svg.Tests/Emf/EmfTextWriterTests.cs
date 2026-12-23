// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Export.Svg.Tests.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>Text as glyphs and as outlines (T29.14.04, FR-SVG-127, SR-SVG-044).</summary>
[TestClass]
public sealed class EmfTextWriterTests
{
    [TestMethod]
    public void Advances_DoNotAddUpRounding()
    {
        // 1.03 points are 20.6 units: the positions are 0, 21, 41, 62 and 82.
        var state = new EmfStateWriter(new EmfRecordWriter(), null, gdi: true);
        PointF[] origins = [new(0f, 0f), new(1.03f, 0f), new(2.06f, 0f), new(3.09f, 0f)];
        EmfFile.AreEqual([21, 20, 21, 20], EmfTextWriter.Advances(state, origins, 1.03));
    }

    [TestMethod]
    public void Glyphs_HaveTheFontAndThePositions()
    {
        EmfFile file = Write(SvgTextScene.Run(SvgTextScene.Face(italic: true, weight: 700), "AB", [1u, 2u]), true, out EmfExportResult result);
        Assert.IsEmpty(result.Summary.Diagnostics);
        Assert.AreEqual(0, file.Count(0x4014));
        Assert.AreEqual(0, file.Count(62));

        // 20 world units, italic, "Synth".
        EmfFileRecord font = file.OfType(0x4008).Single();
        Assert.AreEqual(6, font.Flags >> 8);
        Assert.AreEqual(20f, font.F32(4));
        Assert.AreEqual(0u, font.U32(8));
        Assert.AreEqual(2u, font.U32(12));
        Assert.AreEqual("Synth", Encoding.Unicode.GetString(font.Data, 24, 2 * font.I32(20)));

        // A color, glyph numbers, no matrix; two glyphs and their points.
        EmfFileRecord draw = file.OfType(0x4036).Single();
        Assert.AreEqual(0x8000, draw.Flags & 0x8000);
        EmfFile.AreEqual([0xFF000000u, 0u, 0u, 2u, 0x00020001u], Enumerable.Range(0, 5).Select(i => draw.U32(4 * i)).ToArray());
        EmfFile.AreEqual([100f, 50f, 110f, 50f], Enumerable.Range(5, 4).Select(i => draw.F32(4 * i)).ToArray());

        // The em size as a negative height, the weight, the name; ETO_GLYPH_INDEX.
        EmfFileRecord gdiFont = file.OfType(82).Single();
        Assert.AreEqual(-400, gdiFont.I32(4));
        Assert.AreEqual(700, gdiFont.I32(20));
        Assert.AreEqual((byte)1, gdiFont.Data[24]);
        Assert.AreEqual("Synth\0", Encoding.Unicode.GetString(gdiFont.Data, 32, 12));
        EmfFileRecord text = file.OfType(84).Single();
        Assert.AreEqual(2000, text.I32(28));
        Assert.AreEqual(1000, text.I32(32));
        Assert.AreEqual(2, text.I32(36));
        Assert.AreEqual(0x10u, text.U32(44));

        // The offsets count from the start of the record.
        Assert.AreEqual(0x00020001u, text.U32(text.I32(40) - 8));
        Assert.AreEqual(200, text.I32(text.I32(64) - 8));
    }

    [TestMethod]
    [DataRow("not installed")]
    [DataRow("glyph 0")]
    [DataRow("synthetic")]
    public void OtherText_IsOutlinesAndReported(string reason)
    {
        SyntheticStyle style = reason == "synthetic" ? new SyntheticStyle(0.5f, 0f) : default;
        GlyphRun run = SvgTextScene.Run(SvgTextScene.Face(), "AB", reason == "glyph 0" ? [1u, 0u] : [1u, 2u], style: style);
        EmfFile file = Write(run, reason != "not installed", out EmfExportResult result);
        Assert.AreEqual(0, file.Count(0x4036));
        Assert.AreEqual(0, file.Count(84));
        Assert.IsGreaterThan(0, file.Count(0x4014));
        Assert.IsGreaterThan(0, file.Count(62));
        Assert.AreEqual("PS2912", result.Summary.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void Outlines_AreTheDefaultAndLookTheSame()
    {
        using var scene = new EmfScene();
        PaintId black = scene.Builder.AddPaint(new SolidPaint(SvgTextScene.Black));
        scene.Builder.DrawGlyphRun(scene.Builder.AddGlyphRun(SvgTextScene.Run(SvgTextScene.Face(), "ABCD", [1u, 2u, 3u, 4u])), black);
        EmfFile file = scene.Write();
        Assert.AreEqual(0, file.Count(0x4036));
        Assert.IsGreaterThanOrEqualTo(0.98, scene.Compare(file, gdi: false, "text"));
        Assert.IsGreaterThanOrEqualTo(0.95, scene.Compare(file, gdi: true, "text"));
    }

    private static EmfFile Write(GlyphRun run, bool installed, out EmfExportResult result)
    {
        var builder = new DisplayListBuilder(new SizeF(200f, 120f));
        builder.DrawGlyphRun(builder.AddGlyphRun(run), builder.AddPaint(new SolidPaint(SvgTextScene.Black)));
        using var output = new MemoryStream();
        result = EmfDocumentWriter.WriteList(
            builder.Build(), output, EmfExportOptions.Default with { Text = EmfTextMode.Glyphs }, CancellationToken.None, isSystemFont: _ => installed);
        return new EmfFile(output.ToArray());
    }
}
