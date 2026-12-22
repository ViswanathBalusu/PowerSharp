// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests.Text;

/// <summary>Right-to-left and vertical runs (T28.06.02, FR-XPS-064), against the glyph placement that the raster backend draws from.</summary>
[TestClass]
public sealed class BidiGlyphsLayoutTests
{
    [TestMethod]
    public void RightToLeftRun_PlacesEveryGlyphWhereTheRasterBackendDoes()
    {
        const float Em = 20f;
        GlyphRun run = XpsTestExport.Run(
            "ABC", [3u, 2u, 1u], [15f, 12.5f, 12f], Em, level: 1, offsets: [default, new PointF(1f, 2f), default]);

        XElement glyphs = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, run)).One("Glyphs");

        Assert.AreEqual("1", (string?)glyphs.Attribute("BidiLevel"));
        Assert.AreEqual("ABC", (string?)glyphs.Attribute("UnicodeString"));
        var expected = new Matrix3x2[3];
        GlyphRunGeometry.CopyGlyphTransforms(run, run.SyntheticStyle, expected);
        double pen = Number((string)glyphs.Attribute("OriginX")!);
        string[] indices = ((string)glyphs.Attribute("Indices")!).Split(';');
        for (int i = 0; i < indices.Length; i++)
        {
            // Logical order: the last glyph in visual order comes first. The advances of A, B and C are 600, 600 and 700 units.
            string[] fields = indices[i].Split(',');
            uint id = uint.Parse(fields[0], CultureInfo.InvariantCulture);
            double nominal = id == 3 ? 70d : 60d;
            double advance = fields.Length > 1 && fields[1].Length != 0 ? Number(fields[1]) : nominal;
            double u = fields.Length > 2 && fields[2].Length != 0 ? Number(fields[2]) : 0d;
            double v = fields.Length > 3 ? Number(fields[3]) : 0d;
            int visual = 2 - i;
            Assert.AreEqual(expected[visual].M31, pen - ((nominal + u) * Em / 100d), 0.01, "x of glyph " + id);
            Assert.AreEqual(expected[visual].M32, 200d - (v * Em / 100d), 0.01, "y of glyph " + id);
            pen -= advance * Em / 100d;
        }
    }

    [TestMethod]
    public void VerticalRun_IsOneElementPerGlyphWithTheTransformOfTheRasterBackend()
    {
        GlyphRun run = XpsTestExport.Run("AB", [1u, 2u], [20f, 20f], orientation: GlyphOrientation.Vertical);

        XElement[] glyphs = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(builder, run)).All("Glyphs");

        Assert.AreEqual(2, glyphs.Length);
        var expected = new Matrix3x2[2];
        GlyphRunGeometry.CopyGlyphTransforms(run, run.SyntheticStyle, expected);
        for (int i = 0; i < glyphs.Length; i++)
        {
            double[] m = [.. ((string)glyphs[i].Attribute("RenderTransform")!).Split(',').Select(Number)];
            Assert.AreEqual(expected[i].M31, m[4], 0.01);
            Assert.AreEqual(expected[i].M32, m[5], 0.01);
            Assert.AreEqual(expected[i].M11 / run.EmSize, m[0], 0.001);
            Assert.AreEqual(expected[i].M12 / run.EmSize, m[1], 0.001);
            Assert.AreEqual("0", (string?)glyphs[i].Attribute("OriginX"));
        }

        Assert.AreEqual("AB", string.Concat(glyphs.Select(g => (string)g.Attribute("UnicodeString")!)));
    }

    private static double Number(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }
}
