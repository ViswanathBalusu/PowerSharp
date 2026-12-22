// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Export.Xps.Tests.Text;

/// <summary>Glyph outlines (T28.06.04, FR-XPS-075, FR-XPS-076). Color glyphs wait for T12.16.01 and T12.16.02.</summary>
[TestClass]
public sealed class GlyphOutlineWriterTests
{
    [TestMethod]
    public void GlyphZero_IsDrawnAsAnOutlineAndNeverReferenced()
    {
        XpsExported result = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, XpsTestExport.Run("A?B", [1u, 0u, 2u], [12f, 10f, 12f])));

        string[] indices = [.. result.All("Glyphs").Select(g => (string)g.Attribute("Indices")!)];
        Assert.AreEqual(2, indices.Length);
        Assert.IsFalse(indices.Any(i => i.Split(';').Any(glyph => glyph.Split(',')[0] == "0")));
        Assert.AreEqual(1, result.All("Path").Length);
    }

    [TestMethod]
    public void StrokedRun_IsAPathWithTransparentGlyphsForItsText()
    {
        XpsExported result = XpsTestExport.Run((builder, _) => builder.DrawGlyphRun(
            builder.AddGlyphRun(XpsTestExport.Run("AB", [1u, 2u], [12f, 12f])),
            stroke: builder.AddStroke(new StrokeStyle(1f)),
            strokePaint: builder.AddPaint(XpsTestExport.Red())));

        Assert.AreEqual("#FF0000", (string?)result.One("Path").Attribute("Stroke"));
        Assert.AreEqual("#00000000", (string?)result.One("Glyphs").Attribute("Fill"));
        Assert.AreEqual("AB", (string?)result.One("Glyphs").Attribute("UnicodeString"));
    }

    [TestMethod]
    public void GlyphClip_IsACanvasClippedByTheOutlines()
    {
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            builder.PushClipGlyphs(builder.AddGlyphRun(XpsTestExport.Run("A", [1u], [12f])));
            XpsTestExport.Fill(builder, XpsTestExport.Red(), 90f, 170f, 40f, 40f);
            builder.PopClip();
        });

        XElement canvas = result.All("Canvas").Single(c => c.Attribute("Clip") is not null);
        string clip = (string)canvas.Attribute("Clip")!;
        StringAssert.StartsWith(clip, "F1 M ");
        Assert.AreEqual("#FF0000", (string?)canvas.Elements().Single().Attribute("Fill"));
    }
}
