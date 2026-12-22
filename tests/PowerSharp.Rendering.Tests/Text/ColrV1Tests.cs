// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using static PowerSharp.Testing.Fonts.ColorTestFont;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>The paints of <c>COLR</c> version 1 in pixels (T12.16.02, FR-LYT-335). Glyph 2 is the left half of the square and glyph 3 the lower half.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColrV1Tests
{
    private static readonly (int, int, int) s_white = (255, 255, 255);
    private static readonly (int, int, int) s_red = (255, 0, 0);
    private static readonly (int, int, int) s_green = (0, 255, 0);

    /// <summary>The source is the red left half, the backdrop the green lower half: what each operator keeps in the four quarters.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    [DataRow(0, "....", DisplayName = "clear")]
    [DataRow(1, "R.R.", DisplayName = "source")]
    [DataRow(2, "..GG", DisplayName = "destination")]
    [DataRow(3, "R.RG", DisplayName = "source over")]
    [DataRow(4, "R.GG", DisplayName = "destination over")]
    [DataRow(5, "..R.", DisplayName = "source in")]
    [DataRow(6, "..G.", DisplayName = "destination in")]
    [DataRow(7, "R...", DisplayName = "source out")]
    [DataRow(8, "...G", DisplayName = "destination out")]
    [DataRow(9, "..RG", DisplayName = "source atop")]
    [DataRow(10, "R.G.", DisplayName = "destination atop")]
    [DataRow(11, "R..G", DisplayName = "xor")]
    [DataRow(12, "R.YG", DisplayName = "plus")]
    [DataRow(13, "R.YG", DisplayName = "screen")]
    [DataRow(23, "R.KG", DisplayName = "multiply")]
    public void Composite_KeepsTheQuartersOfItsOperator(int mode, string expected)
    {
        using ColorGlyphScene scene = Draw(Composite(Glyph(2, Solid(0)), mode, Glyph(3, Solid(1))));

        string actual = string.Concat(new[] { (25, 75), (75, 75), (25, 25), (75, 25) }.Select(point => scene.At(point.Item1, point.Item2) switch
        {
            (255, 255, 255) => ".",
            (255, 0, 0) => "R",
            (0, 255, 0) => "G",
            (255, 255, 0) => "Y",
            (0, 0, 0) => "K",
            var other => other.ToString(),
        }));

        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void LinearGradient_RunsUpwards()
    {
        using ColorGlyphScene scene = Draw(Glyph(1, Gradient(4, [0, 0, 0, 1000, 1000, 0], 0, (0, 0), (1, 1))));

        (int red, int green, int blue) = scene.At(50, 25);
        Assert.AreEqual(0.75 * 255, red, 3);
        Assert.AreEqual(0.25 * 255, green, 3);
        Assert.AreEqual(0, blue);
    }

    /// <summary>The circle is green at its center and red at radius 40; it does not repeat.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void RadialGradient_HasItsCenterInFontUnits()
    {
        using ColorGlyphScene scene = Draw(Glyph(1, Gradient(6, [500, 300, 0, 500, 300, 400], 0, (0, 1), (1, 0))));

        Assert.IsGreaterThan(240, scene.At(50, 30).G);
        Assert.AreEqual(127, scene.At(70, 30).R, 5);
        Assert.AreEqual(s_red, scene.At(50, 80));
    }

    /// <summary>The colors turn counter-clockwise from the right: a quarter of the way is at the top.</summary>
    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void SweepGradient_TurnsCounterClockwise()
    {
        using ColorGlyphScene scene = Draw(Glyph(1, Gradient(8, [500, 500, F2Dot14(-1), F2Dot14(1)], 0, (0, 0), (0.25, 0), (0.25, 1), (0.5, 1), (0.5, 2), (1, 2))));

        Assert.AreEqual(s_red, scene.At(80, 80));
        Assert.AreEqual(s_green, scene.At(20, 80));
        Assert.AreEqual((0, 0, 255), scene.At(50, 20));
    }

    [TestMethod]
    [Requirement("FR-LYT-335")]
    public void TransformAndClipBox_AreAppliedToTheGlyph()
    {
        byte[] colr = ColrV1([(4, Transform(24, [8192], Transform(14, [0, -1000], Glyph(2, Solid(0)))))], clips: [[4, 0, 0, 1000, 250]]);
        using var scene = new ColorGlyphScene(ColorGlyphScene.Blank, [("COLR", colr), ("CPAL", Palette)]);

        // The left half, moved down by its height and turned by 90 degrees, is the lower half of the square; the clip box keeps its lower half.
        Assert.AreEqual(s_red, scene.At(90, 10));
        Assert.AreEqual(s_red, scene.At(10, 20));
        Assert.AreEqual(s_white, scene.At(50, 35));
    }

    private static ColorGlyphScene Draw(byte[] paint)
    {
        return new ColorGlyphScene(ColorGlyphScene.Blank, [("COLR", ColrV1([(4, paint)])), ("CPAL", Palette)]);
    }
}
