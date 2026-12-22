// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Testing.Fonts.ColorTestFont;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>Which form of a color glyph is drawn (T12.16.05, FR-LYT-338), and that its text stays in the page.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorGlyphSelectorTests
{
    private static readonly (string, byte[]) s_palette = ("CPAL", Palette);
    private static readonly (string, byte[]) s_version1 = ("COLR", ColrV1([(4, Glyph(1, Solid(0))), (5, Glyph(1, Solid(0)))]));
    private static readonly (string, byte[]) s_version0 = ("COLR", ColrV0((4, [(1, 1)]), (5, [(1, 1)])));
    private static readonly (string, byte[]) s_svg = Svg();

    [TestMethod]
    [Requirement("FR-LYT-338")]
    public void Order_IsColrThenSvgThenOutline()
    {
        Assert.AreEqual((255, 0, 0), Center(ColorGlyphScene.Square, s_version1, s_palette, s_svg));
        Assert.AreEqual((0, 255, 0), Center(ColorGlyphScene.Square, s_version0, s_palette, s_svg));
        Assert.AreEqual((0, 0, 255), Center(ColorGlyphScene.Square, s_svg));
        Assert.AreEqual((0, 0, 0), Center(ColorGlyphScene.Square));
    }

    /// <summary>Measured in PowerPoint 16: gradient and pattern fills, no fill and outlines turn emoji into one-color text; transparency does not count.</summary>
    [TestMethod]
    [Requirement("FR-LYT-338")]
    public void PowerPointMode_DependsOnFillAndOutline()
    {
        Fill blue = Fill.Solid(ColorSpec.FromSrgb(0, 0, 255));
        Fill gradient = Fill.LinearGradient(Angle.Zero, new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(0, 0, 255)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 255)));

        Assert.AreEqual((255, 0, 0), Center(ColorGlyphScene.Square, ColorGlyphMode.PowerPoint, run => run.Fill = blue));
        Assert.AreEqual((0, 0, 255), Center(ColorGlyphScene.Square, ColorGlyphMode.PowerPoint, run => run.Fill = gradient));
        Assert.AreEqual((0, 0, 255), Center(ColorGlyphScene.Square, ColorGlyphMode.PowerPoint, run =>
        {
            run.Fill = blue;
            run.Outline = LineProperties.Solid(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(1));
        }));
        Assert.AreEqual((255, 255, 255), Center(ColorGlyphScene.Square, ColorGlyphMode.PowerPoint, static run => run.Fill = Fill.None));

        // Without a one-color form there is nothing to fill.
        Assert.AreEqual((255, 0, 0), Center(ColorGlyphScene.Blank, ColorGlyphMode.PowerPoint, run => run.Fill = gradient));
        Assert.AreEqual((255, 0, 0), Center(ColorGlyphScene.Square, ColorGlyphMode.Always, run => run.Fill = gradient));
    }

    /// <summary>Measured in PowerPoint 16: a keycap has the color of the text.</summary>
    [TestMethod]
    [Requirement("FR-LYT-338")]
    public void Keycap_HasOneColor()
    {
        Assert.AreEqual((0, 0, 0), Center("1\uFE0F\u20E3", ColorGlyphMode.PowerPoint, static _ => { }));
        Assert.AreEqual((255, 0, 0), Center("1\uFE0F\u20E3", ColorGlyphMode.Always, static _ => { }));
    }

    [TestMethod]
    [Requirement("FR-LYT-338")]
    public void NeverMode_ReportsTheOutline()
    {
        using var scene = new ColorGlyphScene("A" + ColorGlyphScene.Square, [s_version1, s_palette], ColorGlyphMode.Never);

        Assert.AreEqual((0, 0, 0), scene.At(150, 50));
        Assert.AreEqual("PS1211", scene.Codes.Single());
        Assert.HasCount(1, scene.Runs);
    }

    /// <summary>The run is cut around the emoji; the text of the parts is the text of the run, and only the emoji have an invisible one.</summary>
    [TestMethod]
    [Requirement("FR-LYT-338")]
    public void MixedRun_KeepsItsTextAndPlaces()
    {
        string text = "AA" + ColorGlyphScene.Blank + ColorGlyphScene.Square + "A";
        using var scene = new ColorGlyphScene(text, [s_version1, s_palette]);

        Assert.AreEqual(text, string.Concat(Enumerable.Range(0, scene.Runs.Length).Select(i => scene.Run(i).SourceText)));
        Assert.AreEqual("True,False,True", string.Join(',', scene.Runs.Select(static run => run.FillPaint is not null)));
        (int, int, int) red = (255, 0, 0);
        Assert.AreEqual((0, 0, 0), scene.At(50, 50));
        Assert.AreEqual((0, 0, 0), scene.At(150, 50));
        Assert.AreEqual(red, scene.At(250, 50));
        Assert.AreEqual(red, scene.At(350, 50));
        Assert.AreEqual((0, 0, 0), scene.At(450, 50));
        Assert.AreEqual((255, 255, 255), scene.At(520, 50));
        Assert.HasCount(2, scene.Page.Commands(Opcode.DrawList));
        Assert.IsEmpty(scene.Codes);
    }

    private static (int, int, int) Center(string text, params (string, byte[])[] tables)
    {
        using var scene = new ColorGlyphScene(text, tables);
        return scene.At(50, 50);
    }

    private static (int, int, int) Center(string text, ColorGlyphMode mode, Action<RunProperties> format)
    {
        using var scene = new ColorGlyphScene(text, [s_version1, s_palette], mode, format);
        return scene.At(50, 50);
    }

    private static (string, byte[]) Svg()
    {
        byte[] document = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><rect id='glyph5' y='-1000' width='1000' height='1000' fill='blue'/></svg>");
        return ("SVG ", [.. U16(0), .. U32(10, 0), .. U16(1, 4, 5), .. U32(14, document.Length), .. document]);
    }
}
