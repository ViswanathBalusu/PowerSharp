// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Shaping;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles.EmfPlus;

/// <summary>
/// DrawString records (T14.18.01). The expected boxes are those of the dark pixels of a rendering of GDI+ with the Noto Sans file of the test
/// fonts: 20 pixels high, in the rectangle (50, 20, width, height), anti-aliased, on a bitmap of 96 pixels per inch.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-458")]
public sealed class DrawStringTests
{
    private const uint RightToLeft = 0x1;
    private const uint Vertical = 0x2;
    private const uint Trailing = 0x800;
    private const uint NoWrap = 0x1000;
    private const uint LineLimit = 0x2000;
    private const uint NoClip = 0x4000;
    private const string Long = "Hello wide wonderful world of metafiles";

    private static MetafileSampler Draw(
        string text, float width = 200, float height = 100, uint flags = 0, uint align = 0, uint lineAlign = 0, uint hotkey = 0, float first = 0, float[]? tabs = null)
    {
        tabs ??= [];
        var builder = new EmfPlusTests.Builder { Emf = new EmfBuilder(300, 200) };
        _ = builder.Start()
            .Object(0x600, 20f, 2, 0, 0, "Noto Sans".Length, "Noto Sans")
            .Object(0x701, flags, 0, align, lineAlign, 0, 0, first, hotkey, 1f / 6f, 1f / 6f, 1.03f, 0, tabs.Length, 0, tabs)
            .Record(0x401C, 0x8000, 0xFF000000, 1, text.Length, 50f, 20f, width, height, text);
        var image = new MetafileSampler(builder.ToArray(), withFonts: true);
        CollectionAssert.DoesNotContain(image.Codes, "PS1409");
        CollectionAssert.DoesNotContain(image.Codes, "PS1408");
        return image;
    }

    // The bounds of the outlines of all glyphs, and the number of baselines (of columns in vertical text).
    private static (RectangleF Ink, int Lines) Measure(MetafileSampler image)
    {
        float left = float.MaxValue;
        float top = float.MaxValue;
        float right = float.MinValue;
        float bottom = float.MinValue;
        var lines = new HashSet<int>();
        foreach ((GlyphRun run, Matrix3x2 matrix) in image.Runs)
        {
            RectangleF box = PathTransform.Transform(GlyphRunGeometry.GetOutline(run, SyntheticStyle.None), matrix).Bounds;
            if (box.Width > 0)
            {
                _ = lines.Add((int)MathF.Round(Math.Abs(matrix.M11) > 0.5f ? matrix.M32 : matrix.M31));
                left = Math.Min(left, box.Left);
                top = Math.Min(top, box.Top);
                right = Math.Max(right, box.Right);
                bottom = Math.Max(bottom, box.Bottom);
            }
        }

        return (RectangleF.FromEdges(left, top, right, bottom), lines.Count);
    }

    private static void AssertInk(RectangleF actual, int left, int top, int right, int bottom)
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"{actual.Left:F1},{actual.Top:F1},{actual.Right:F1},{actual.Bottom:F1} for {left},{top},{right},{bottom}");
        const float Tolerance = 1.6f;
        Assert.IsTrue(
            Math.Abs(actual.Left - left) <= Tolerance && Math.Abs(actual.Top - top) <= Tolerance
            && Math.Abs(actual.Right - right) <= Tolerance && Math.Abs(actual.Bottom - bottom) <= Tolerance,
            text);
    }

    [TestMethod]
    [DataRow(0u, 0u, 55, 26, 102, 41)]
    [DataRow(1u, 0u, 127, 26, 174, 41)]
    [DataRow(2u, 0u, 199, 26, 245, 41)]
    [DataRow(0u, 1u, 55, 61, 102, 77)]
    [DataRow(0u, 2u, 55, 96, 102, 112)]
    public void Alignment(uint align, uint lineAlign, int left, int top, int right, int bottom)
    {
        using MetafileSampler image = Draw("Hello", align: align, lineAlign: lineAlign);
        AssertInk(Measure(image).Ink, left, top, right, bottom);
    }

    [TestMethod]
    public void Wrapping_BreaksBetweenWords()
    {
        using MetafileSampler image = Draw(Long, 150, 150);
        (RectangleF ink, int lines) = Measure(image);
        Assert.AreEqual(4, lines);
        AssertInk(ink, 54, 26, 153, 123);
    }

    [TestMethod]
    public void NoWrap_KeepsOneLine_AndClipsToTheRectangle()
    {
        using MetafileSampler image = Draw(Long, 150, 150, NoWrap);
        (RectangleF ink, int lines) = Measure(image);
        Assert.AreEqual(1, lines);
        Assert.IsTrue(ink.Right > 300);
        StringAssert.Contains(DisplayListTextWriter.ToText(image.Image.Content), "Clip", StringComparison.Ordinal);
    }

    [TestMethod]
    public void NoClip_LeavesTheRectangle()
    {
        using MetafileSampler image = Draw(Long, 150, 150, NoWrap | NoClip);
        Assert.IsFalse(DisplayListTextWriter.ToText(image.Image.Content).Contains("Clip", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(0u, 2)]
    [DataRow(LineLimit, 1)]
    public void LineLimit_LeavesOutTheLineThatDoesNotFit(uint flags, int expected)
    {
        using MetafileSampler image = Draw(Long, 150, 41, flags);
        Assert.AreEqual(expected, Measure(image).Lines);
    }

    [TestMethod]
    [DataRow(0u, 132, 245)]
    [DataRow(2u, 55, 167)]
    public void RightToLeft_StartsAtTheRight(uint align, int left, int right)
    {
        using MetafileSampler image = Draw("Hello world.", flags: RightToLeft, align: align);
        AssertInk(Measure(image).Ink, left, 26, right, 42);
    }

    [TestMethod]
    [DataRow(0u, 58, 25, 74, 72)]
    [DataRow(2u, 228, 109, 244, 155)]
    public void Vertical_TurnsTheLines(uint align, int left, int top, int right, int bottom)
    {
        using MetafileSampler image = Draw("Hello", 200, 140, Vertical, align, align);
        AssertInk(Measure(image).Ink, left, top, right, bottom);
    }

    [TestMethod]
    public void Vertical_ColumnsFollowToTheRight()
    {
        using MetafileSampler image = Draw("Hello wide world", 200, 80, Vertical);
        (RectangleF ink, int lines) = Measure(image);
        Assert.AreEqual(3, lines);
        AssertInk(ink, 58, 24, 128, 76);
    }

    [TestMethod]
    public void TabStops_AreDistancesAfterTheFirstOffset()
    {
        using MetafileSampler three = Draw("A\tB\tC", tabs: [60f, 50f]);
        AssertInk(Measure(three).Ink, 54, 27, 175, 42);
        using MetafileSampler offset = Draw("A\tB", first: 30f, tabs: [60f]);
        AssertInk(Measure(offset).Ink, 54, 27, 155, 42);
        using MetafileSampler none = Draw("A\tB\tC");
        AssertInk(Measure(none).Ink, 54, 27, 92, 42);
    }

    [TestMethod]
    [DataRow(0u, 152, false)]
    [DataRow(1u, 122, true)]
    [DataRow(2u, 122, false)]
    public void HotkeyPrefix(uint hotkey, int right, bool underlined)
    {
        using MetafileSampler image = Draw("&File && x", hotkey: hotkey);
        Assert.AreEqual(right, Measure(image).Ink.Right, 1.6f);
        Assert.AreEqual(underlined ? "000000" : "FFFFFF", image.At(58, 44));
    }

    [TestMethod]
    public void NewLines_AndBottomAlignment()
    {
        using MetafileSampler image = Draw("Hg\r\nHg\nHg", lineAlign: 2);
        (RectangleF ink, int lines) = Measure(image);
        Assert.AreEqual(3, lines);
        AssertInk(ink, 55, 43, 79, 117);
    }

    [TestMethod]
    [DataRow(0u, 199, 245)]
    [DataRow(Trailing, 182, 229)]
    public void TrailingSpaces_CountOnlyWithTheFlag(uint flags, int left, int right)
    {
        using MetafileSampler image = Draw("Hello   ", flags: flags, align: 2);
        AssertInk(Measure(image).Ink, left, 26, right, 41);
    }

    [TestMethod]
    public void AWordLongerThanALine_IsCutBetweenCharacters()
    {
        using MetafileSampler image = Draw("Supercalifragilisticexpialidocious", 100, 150);
        (RectangleF ink, int lines) = Measure(image);
        Assert.AreEqual(4, lines);
        AssertInk(ink, 54, 26, 140, 123);
    }

    [TestMethod]
    public void DamagedRecords_AreReported()
    {
        var builder = new EmfPlusTests.Builder();
        _ = builder.Start().Object(0x600, 20f, 2, 0, 0, 1, "a").Record(0x401C, 0x8000, 0xFF000000, 1, 1000, 0f, 0f, 50f, 50f, "a");
        using var image = new MetafileSampler(builder.ToArray(), withFonts: true);
        CollectionAssert.Contains(image.Codes, "PS1408");
    }
}
