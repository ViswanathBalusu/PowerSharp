// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Xps.Tests.Text;

/// <summary>Synthetic oblique and bold (T28.06.03, FR-XPS-065, FR-XPS-066).</summary>
[TestClass]
public sealed class SyntheticStyleWriterTests
{
    [TestMethod]
    public void Oblique_IsASkewThatKeepsTheBaseline()
    {
        const float Angle = 0.25f;

        XpsExported result = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(
            builder, XpsTestExport.Run("A", [1u], [12f], style: new SyntheticStyle(0f, Angle))));

        // x' = x - tan(a) (y - 200), y' = y.
        double[] m = [.. ((string)result.One("Glyphs").Attribute("RenderTransform")!).Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture))];
        Assert.AreEqual(1d, m[0]);
        Assert.AreEqual(0d, m[1]);
        Assert.AreEqual(-Math.Tan(Angle), m[2], 1e-3);
        Assert.AreEqual(1d, m[3]);
        Assert.AreEqual(Math.Tan(Angle) * 200d, m[4], 1e-2);
        Assert.AreEqual(0d, m[5]);
    }

    [TestMethod]
    public void Bold_StrokesTheOutlinesAtTheBoldWidthInEms()
    {
        XpsExported result = XpsTestExport.Run((builder, _) => XpsTestExport.Draw(
            builder, XpsTestExport.Run("A", [1u], [12f], style: new SyntheticStyle(0.05f, 0f))));

        Assert.AreEqual("#FF0000", (string?)result.One("Glyphs").Attribute("Fill"));
        Assert.AreEqual("1", (string?)result.One("Path").Attribute("StrokeThickness"));
        Assert.AreEqual("Round", (string?)result.One("Path").Attribute("StrokeLineJoin"));
    }

    [TestMethod]
    public void Bold_WithTheSimulationOfTheConsumer_WritesNoStroke()
    {
        var options = new XpsExportOptions { Thumbnail = null, Fonts = new XpsFontOptions { SyntheticBold = XpsSyntheticBold.StyleSimulation } };

        XpsExported result = XpsTestExport.Run(
            (builder, _) => XpsTestExport.Draw(builder, XpsTestExport.Run("A", [1u], [12f], style: new SyntheticStyle(0.05f, 0f))), options);

        Assert.AreEqual("BoldSimulation", (string?)result.One("Glyphs").Attribute("StyleSimulations"));
        Assert.AreEqual(0, result.All("Path").Length);
    }
}
