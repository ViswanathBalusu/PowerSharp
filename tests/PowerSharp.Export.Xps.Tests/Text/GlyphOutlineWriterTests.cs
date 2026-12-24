// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Tests.Text;

/// <summary>Glyph outlines (T28.06.04, FR-XPS-075, FR-XPS-076). Color glyphs are in <see cref="ColorGlyphExportTests"/>.</summary>
[TestClass]
public sealed class GlyphOutlineWriterTests
{
    private const string Transparent = "#00000000";

    [TestMethod]
    public void GlyphZero_IsDrawnAsAnOutlineAndNeverReferenced()
    {
        XpsExported result = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, XpsTestExport.Run("A?B", [1u, 0u, 2u], [12f, 10f, 12f])));

        AssertNoGlyphZero(result);
        Assert.AreEqual(1, result.All("Path").Length);

        // The text of the glyph stays, invisible, where the glyph is.
        XElement[] glyphs = result.All("Glyphs");
        Assert.AreEqual("A|?|B", string.Join('|', glyphs.Select(Text)));
        Assert.AreEqual("#FF0000|#00000000|#FF0000", string.Join('|', glyphs.Select(g => (string?)g.Attribute("Fill"))));
        Assert.AreEqual("112", (string?)glyphs[1].Attribute("OriginX"));
        Assert.AreEqual("1,50", (string?)glyphs[1].Attribute("Indices"));
    }

    [TestMethod]
    [Requirement("FR-XPS-075")]
    public void GlyphZeroOfARightToLeftRun_KeepsItsPlaceAndText()
    {
        // Visual order: the last character is leftmost.
        XpsExported result = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, XpsTestExport.Run("\u05D0\u05D1\u05D2", [1u, 0u, 2u], [12f, 10f, 12f], level: 1)));

        AssertNoGlyphZero(result);
        XElement[] glyphs = result.All("Glyphs");
        Assert.AreEqual("\u05D0|\u05D1|\u05D2", string.Join('|', glyphs.Select(Text)));
        Assert.AreEqual("134|122|112", string.Join('|', glyphs.Select(g => (string?)g.Attribute("OriginX"))));
        Assert.IsTrue(glyphs.All(g => (string?)g.Attribute("BidiLevel") == "1"));
        AssertOutline(result, 113f, 186f, 121f, 200f);
    }

    [TestMethod]
    [Requirement("FR-XPS-075")]
    public void GlyphZeroOfAVerticalRun_KeepsItsPlaceAndText()
    {
        GlyphRun run = XpsTestExport.Run("A?B", [1u, 0u, 2u], [20f, 20f, 20f], orientation: GlyphOrientation.Vertical);
        XpsExported result = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, run));

        AssertNoGlyphZero(result);
        XElement[] glyphs = result.All("Glyphs");
        Assert.AreEqual("A|?|B", string.Join('|', glyphs.Select(Text)));
        Assert.AreEqual("220", (string?)glyphs[1].Attribute("OriginY"));
        RectangleF box = PathTransform.Transform(run.Face.GetOutline(0), GlyphRunGeometry.GetGlyphTransforms(run)[1]).Bounds;
        AssertOutline(result, box.Left, box.Top, box.Right, box.Bottom);
    }

    /// <summary>A run of nothing but glyph 0 has its text in the fallback font of the page; without one the outlines are all there is.</summary>
    [TestMethod]
    [Requirement("FR-XPS-075")]
    [DataRow(true)]
    [DataRow(false)]
    public void OnlyGlyphZero_UsesTheFallbackFont(bool hasSpace)
    {
        FontFace face = hasSpace
            ? XpsTestExport.Face()
            : FontFace.Load(ColorTestFont.Create(), new FontLoadOptions())[0];
        XpsExported result = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, XpsTestExport.Run("xyz", [0u, 0u, 0u], [10f, 10f, 10f], face: face)));

        // Glyph 0 of the font without a space is blank.
        Assert.AreEqual(hasSpace ? 3 : 0, result.All("Path").Length);
        AssertNoGlyphZero(result);
        Assert.AreEqual(hasSpace ? "xyz" : string.Empty, string.Join('|', result.All("Glyphs").Select(Text)));
    }

    /// <summary>The simulation of the consumer does not reach the outline, so it is made bold here.</summary>
    [TestMethod]
    [Requirement("FR-XPS-066")]
    [Requirement("FR-XPS-075")]
    public void GlyphZeroOfABoldRun_IsBoldInEitherMode()
    {
        var bold = new SyntheticStyle(0.1f, 0f);
        GlyphRun run = XpsTestExport.Run("?", [0u], [10f], style: bold);
        XpsExported simulated = XpsTestExport.Run(
            (builder, _) => XpsTestExport.Draw(builder, run),
            new XpsExportOptions { Thumbnail = null, Fonts = new XpsFontOptions { SyntheticBold = XpsSyntheticBold.StyleSimulation } });
        XpsExported stroked = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, run));

        RectangleF box = GlyphRunGeometry.GetOutline(run).Bounds;
        AssertOutline(simulated, box.Left, box.Top, box.Right, box.Bottom);
        Assert.AreEqual("|2", string.Join('|', stroked.All("Path").Select(p => (string?)p.Attribute("StrokeThickness"))));
    }

    [TestMethod]
    [Requirement("FR-XPS-075")]
    public void GlyphZeroWithAGradient_IsPartOfOneOutline()
    {
        var gradient = new LinearGradientPaint(new PointF(100f, 0f), new PointF(134f, 0f), XpsTestExport.Stops(new ColorF(1f, 0f, 0f, 1f), new ColorF(0f, 0f, 1f, 1f)));
        XpsExported result = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, XpsTestExport.Run("A?B", [1u, 0u, 2u], [12f, 10f, 12f]), gradient));

        Assert.AreEqual(1, result.All("Path").Length);
        Assert.AreEqual("A?B", string.Concat(result.All("Glyphs").Select(Text)));
        Assert.IsTrue(result.All("Glyphs").All(g => (string?)g.Attribute("Fill") == Transparent));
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

    /// <summary>The clip is the union of the outlines of the run wherever its glyphs are: right to left, slanted, bold, vertical, and glyph 0.</summary>
    [TestMethod]
    [Requirement("FR-XPS-076")]
    [DataRow(0, 0f, 0f, GlyphOrientation.Horizontal)]
    [DataRow(1, 0f, 0f, GlyphOrientation.Horizontal)]
    [DataRow(0, 0.05f, 0.3f, GlyphOrientation.Horizontal)]
    [DataRow(0, 0f, 0f, GlyphOrientation.Vertical)]
    public void GlyphClip_IsTheOutlineOfTheRun(int level, float bold, float angle, GlyphOrientation orientation)
    {
        GlyphRun run = XpsTestExport.Run("A?B", [1u, 0u, 2u], [12f, 10f, 12f], level: level, style: new SyntheticStyle(bold, angle), orientation: orientation);
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            builder.PushClipGlyphs(builder.AddGlyphRun(run));
            XpsTestExport.Fill(builder, XpsTestExport.Red(), 0f, 0f, 400f, 400f);
            builder.PopClip();
        });

        XElement canvas = result.All("Canvas").Single(c => c.Attribute("Clip") is not null);
        Assert.AreEqual(XpsGeometryWriter.Write(GlyphRunGeometry.GetOutline(run), FillRule.NonZero), (string?)canvas.Attribute("Clip"));
    }

    /// <summary>Nothing shows through a run without outlines: a space, or no glyph at all.</summary>
    [TestMethod]
    [Requirement("FR-XPS-076")]
    [DataRow(" ")]
    [DataRow("")]
    public void GlyphClipWithoutOutlines_HidesItsContent(string text)
    {
        GlyphRun run = text.Length == 0 ? XpsTestExport.Run("", [], []) : XpsTestExport.Run(text, [5u], [6f]);
        XpsExported result = XpsTestExport.Run((builder, _) =>
        {
            builder.PushClipGlyphs(builder.AddGlyphRun(run));
            XpsTestExport.Fill(builder, XpsTestExport.Red());
            XpsTestExport.Draw(builder, XpsTestExport.Run("A", [1u], [12f]));
            builder.PopClip();
            XpsTestExport.Fill(builder, new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        });

        Assert.AreEqual("#0000FF", (string?)result.One("Path").Attribute("Fill"));
        Assert.AreEqual(0, result.All("Glyphs").Length);
    }

    /// <summary>Text that a picture fills: the picture in the clip of the glyphs, and the unpainted run after it as transparent text.</summary>
    [TestMethod]
    [Requirement("FR-XPS-076")]
    public void PictureFilledText_IsAnImageInAGlyphClip()
    {
        byte[] picture = XpsTestExport.Picture(8, 8, jpeg: false, 96d);
        XpsExported result = XpsTestExport.Run((builder, presentation) =>
        {
            GlyphRunId run = builder.AddGlyphRun(XpsTestExport.Run("AB", [1u, 2u], [12f, 12f]));
            builder.PushTransform(Matrix3x2.CreateRotation(0.5f));
            builder.PushClipGlyphs(run);
            builder.DrawImage(builder.AddImage(XpsTestExport.Image(presentation, picture, 8, 8, jpeg: false, 96f)), new Matrix3x2(30f, 0f, 0f, 30f, 100f, 180f), new RectangleF(0f, 0f, 1f, 1f));
            builder.PopClip();
            builder.DrawGlyphRun(run);
            builder.PopTransform();
        });

        XElement clip = result.All("Canvas").Single(c => c.Attribute("Clip") is not null);
        Assert.IsNull(clip.Attribute("RenderTransform"));
        Assert.IsNotNull(clip.Parent!.Attribute("RenderTransform"));
        Assert.AreEqual(1, clip.Descendants().Count(e => e.Name.LocalName == "ImageBrush"));
        var glyphs = (XElement)clip.NextNode!;
        Assert.AreEqual("Glyphs", glyphs.Name.LocalName);
        Assert.AreEqual(Transparent, (string?)glyphs.Attribute("Fill"));
        Assert.AreEqual("AB", Text(glyphs));
    }

    private static string? Text(XElement glyphs)
    {
        return (string?)glyphs.Attribute("UnicodeString");
    }

    private static void AssertNoGlyphZero(XpsExported result)
    {
        foreach (XElement glyphs in result.All("Glyphs"))
        {
            Assert.IsFalse(((string)glyphs.Attribute("Indices")!).Split(';').Any(static glyph => glyph.Split(',')[0].Split(')')[^1] == "0"));
        }
    }

    // The box on the page of the only path, whose space is one canvas.
    private static void AssertOutline(XpsExported result, float left, float top, float right, float bottom)
    {
        XElement path = result.One("Path");
        float[] m = [.. ((string)path.Parent!.Attribute("RenderTransform")!).Split(',').Select(static v => float.Parse(v, CultureInfo.InvariantCulture))];
        Vector2[] points = [.. ((string)path.Attribute("Data")!).Split(' ').Where(static t => t.Contains(',', StringComparison.Ordinal)).Select(point =>
        {
            float[] xy = [.. point.Split(',').Select(static v => float.Parse(v, CultureInfo.InvariantCulture))];
            return Vector2.Transform(new Vector2(xy[0], xy[1]), new Matrix3x2(m[0], m[1], m[2], m[3], m[4], m[5]));
        })];
        Assert.AreEqual(left, points.Min(static p => p.X), 0.02f);
        Assert.AreEqual(top, points.Min(static p => p.Y), 0.02f);
        Assert.AreEqual(right, points.Max(static p => p.X), 0.02f);
        Assert.AreEqual(bottom, points.Max(static p => p.Y), 0.02f);
    }
}
