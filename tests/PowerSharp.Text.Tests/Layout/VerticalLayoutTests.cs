// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// The directions of text (T12.09.04, FR-LYT-246). The rules were measured in PowerPoint 16.0 build 20625. The text is an ideograph, a letter and a
/// digit at 10 pt; the font has an ascent of 1.9 and a descent of 0.45 em, an ideograph that stands upright advances by 22 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class VerticalLayoutTests
{
    private const string Han = "\u6F22";
    private const string Text = Han + "a1";

    // A line is 12 pt high with 9.702 pt above the baseline; the cell of a stacked character is 7/6 x 23.5 pt high.
    private const float Baseline = 12f * 1.9f / 2.35f;
    private const float Cell = 7f / 6 * 23.5f;

    private static readonly byte[] s_font = Font("Latin", null, ("ab1", 500), (Han, 1000), (" ", 250));

    [TestMethod]
    [Requirement("FR-LYT-246")]
    [DataRow(LayoutVerticalType.Vertical, 100 - Baseline, 0f, 0f, 1f)]
    [DataRow(LayoutVerticalType.Vertical270, Baseline, 200f, 0f, -1f)]
    public void RotatedText_LiesAlongTheLine(LayoutVerticalType type, float x, float y, float directionX, float directionY)
    {
        TextLayout layout = Lay(type, Text);

        Assert.IsTrue(layout.GlyphRuns.All(static r => !r.IsUpright));
        Check(new Vector2(x, y), ToPage(layout, layout.GlyphRuns[0], 0));
        Check(new Vector2(x, y + (10 * directionY)), ToPage(layout, layout.GlyphRuns[1], 0));
        Check(new Vector2(directionX, directionY), Vector2.TransformNormal(Vector2.UnitX, layout.FrameTransform));
        Assert.AreEqual(new RectangleF(0, 0, 20, 12), layout.Lines[0].Bounds);
    }

    [TestMethod]
    [Requirement("FR-LYT-246")]
    [DataRow(LayoutVerticalType.EastAsianVertical, 94f, 94f - 7.25f)]
    [DataRow(LayoutVerticalType.MongolianVertical, 6f, 6f - 7.25f)]
    // PowerPoint centers the 19 and 4.5 pt that the font has above and below its baseline on the column: (19 - 4.5) / 2 = 7.25.
    public void EastAsianText_StandsUprightAndLatinLies(LayoutVerticalType type, float center, float baseline)
    {
        TextLayout layout = Lay(type, Text);

        PositionedGlyphRun ideograph = layout.GlyphRuns[0];
        PositionedGlyphRun latin = layout.GlyphRuns[1];
        Assert.AreEqual((Han, true), (ideograph.Run.SourceText, ideograph.IsUpright));
        Assert.AreEqual(("a1", false), (latin.Run.SourceText, latin.IsUpright));
        Check(new Vector2(center, 0), Vector2.Transform(new Vector2(ideograph.Run.Origin.X, ideograph.Run.Origin.Y), layout.FrameTransform));
        Check(new Vector2(baseline, 22), ToPage(layout, latin, 0));
        Assert.AreEqual(32f, layout.Lines[0].Bounds.Width, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-246")]
    [DataRow(LayoutVerticalType.WordArtVertical, Cell / 2)]
    [DataRow(LayoutVerticalType.WordArtVerticalRtl, 100 - (Cell / 2))]
    public void StackedText_HasOneCharacterBelowTheOther(LayoutVerticalType type, float center)
    {
        TextLayout layout = Lay(type, Text);

        (float Width, float Top)[] expected = [(10, 0), (5, Cell), (5, 2 * Cell)];
        Vector2[] origins = layout.GlyphRuns.SelectMany(r => Enumerable.Range(0, r.Run.GlyphCount).Select(i => ToPage(layout, r, i))).ToArray();
        Assert.HasCount(3, origins);
        for (int i = 0; i < 3; i++)
        {
            // Centered by its advance, with the baseline at the bottom of the cell but for the descent.
            Check(new Vector2(center - (expected[i].Width / 2), expected[i].Top + Cell - 4.5f), origins[i]);
        }

        Assert.IsTrue(layout.GlyphRuns.All(static r => r.IsUpright));
        Assert.AreEqual(3 * Cell, layout.Lines[0].Bounds.Width, 1e-3f);
        Assert.AreEqual(Cell, layout.Lines[0].Bounds.Height, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-246")]
    [DataRow(LayoutVerticalType.Vertical, LayoutAnchor.Top, "88-100 66-78")]
    [DataRow(LayoutVerticalType.EastAsianVertical, LayoutAnchor.Top, "88-100 66-78")]
    [DataRow(LayoutVerticalType.EastAsianVertical, LayoutAnchor.Bottom, "22-34 0-12")]
    [DataRow(LayoutVerticalType.Vertical270, LayoutAnchor.Top, "0-12 22-34")]
    [DataRow(LayoutVerticalType.MongolianVertical, LayoutAnchor.Top, "0-12 12-24")]
    [DataRow(LayoutVerticalType.MongolianVertical, LayoutAnchor.Center, "33-45 45-57")]
    [DataRow(LayoutVerticalType.MongolianVertical, LayoutAnchor.Bottom, "66-78 78-90")]
    public void Lines_StackFromTheSideOfTheFirstOne(LayoutVerticalType type, LayoutAnchor anchor, string expected)
    {
        // 10 pt before the second paragraph. In Mongolian text it is at the right of its line, behind the text and not between the lines.
        TextLayout layout = LayOut(s_font, 100, 200, NoInsets with { VerticalType = type, Anchor = anchor }, Paragraphs(new LayoutParagraphStyle { SpaceBefore = new LayoutSpacing(IsPoints: true, 10) }, "a", "b"));

        Assert.AreEqual(expected, string.Join(' ', layout.Lines.Select(line => Range(layout, line.Bounds))));
    }

    [TestMethod]
    [Requirement("FR-LYT-246")]
    public void Insets_StayOnTheirSidesOfTheShape()
    {
        var box = new TextBoxSettings { InsetLeftPt = 10, InsetTopPt = 6, InsetRightPt = 14, InsetBottomPt = 8 };

        Check(new Vector2(86, 6), Origin(LayoutVerticalType.Vertical));
        Check(new Vector2(10, 192), Origin(LayoutVerticalType.Vertical270));
        Assert.AreEqual(186f, LayOut(s_font, 100, 200, box with { VerticalType = LayoutVerticalType.Vertical }, Paragraphs(null, "a")).Columns[0].Bounds.Width);

        Vector2 Origin(LayoutVerticalType type)
        {
            return LayOut(s_font, 100, 200, box with { VerticalType = type }, Paragraphs(null, "a")).FrameTransform.Translation;
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-246")]
    public void StackedText_WrapsWordsAndSpacesCharacters()
    {
        // Two cells and a space fit into 90 pt.
        TextLayout layout = LayOut(s_font, 100, 90, NoInsets with { VerticalType = LayoutVerticalType.WordArtVertical }, Paragraph(null, ("ab ab", Style("Latin") with { SpacingPt = 2 })));

        Assert.HasCount(2, layout.Lines);
        Assert.AreEqual((2 * Cell) + 4, layout.Lines[0].Bounds.Width, 1e-3f);
        Assert.AreEqual(0f, Left(layout, 0), 2e-3f);
        Assert.AreEqual(Cell, Left(layout, 1), 2e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-246")]
    [DataRow(LayoutVerticalType.MongolianVertical, 5f, 0)]
    [DataRow(LayoutVerticalType.MongolianVertical, 20f, 1)]
    [DataRow(LayoutVerticalType.MongolianVertical, 90f, 2)]
    [DataRow(LayoutVerticalType.EastAsianVertical, 95f, 0)]
    [DataRow(LayoutVerticalType.EastAsianVertical, 80f, 1)]
    [DataRow(LayoutVerticalType.EastAsianVertical, 5f, 2)]
    public void HitTest_FindsTheLine(LayoutVerticalType type, float x, int line)
    {
        TextLayout layout = LayOut(s_font, 100, 200, NoInsets with { VerticalType = type }, Paragraphs(null, "a", "b", "a"));

        Assert.IsTrue(Matrix3x2.Invert(layout.FrameTransform, out Matrix3x2 inverse));
        var point = Vector2.Transform(new Vector2(x, 2), inverse);
        Assert.AreEqual(line, layout.HitTest(new PointF(point.X, point.Y)).LineIndex);
    }

    /// <summary>
    /// PowerPoint draws the underline at the right side of the column, as far out as the font is high, and the strikethrough of upright and turned
    /// characters together on the center line.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-246")]
    [DataRow(LayoutVerticalType.EastAsianVertical, 94f)]
    [DataRow(LayoutVerticalType.MongolianVertical, 6f)]
    [DataRow(LayoutVerticalType.WordArtVertical, Cell / 2)]
    public void Underline_IsOnTheRightSide(LayoutVerticalType type, float center)
    {
        RectangleF bounds = GetDecoration(type, Style("Latin", language: "ja-JP") with { Underline = UnderlineStyle.Single });

        Assert.AreEqual(center + (23.5f / 2), bounds.Right, 2e-3f);
        Assert.IsGreaterThan(center + 10, bounds.Left);
        Assert.AreEqual(0f, bounds.Top, 2e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-246")]
    [DataRow(LayoutVerticalType.EastAsianVertical, 94f)]
    [DataRow(LayoutVerticalType.MongolianVertical, 6f)]
    public void Strikethrough_IsOnTheCenterLine(LayoutVerticalType type, float center)
    {
        RectangleF bounds = GetDecoration(type, Style("Latin", language: "ja-JP") with { Strike = StrikeStyle.Single });

        Assert.AreEqual(center, (bounds.Left + bounds.Right) / 2, 2e-3f);
        Assert.IsGreaterThan(20f, bounds.Height);
    }

    /// <summary>Every stacked character has a line of its own across the column, as wide as the character.</summary>
    [TestMethod]
    [Requirement("FR-LYT-246")]
    public void Strikethrough_OfStackedTextIsAcross()
    {
        TextLayout layout = LayOut(s_font, 100, 200, NoInsets with { VerticalType = LayoutVerticalType.WordArtVertical }, Paragraph(null, (Text, Style("Latin") with { Strike = StrikeStyle.Single })));

        var lines = new List<RectangleF>();
        foreach (TextDecoration decoration in layout.GetDecorations())
        {
            foreach (Subpath line in decoration.Outline.EnumerateSubpaths())
            {
                lines.Add(OnPage(layout, line.Points));
            }
        }

        Assert.AreEqual("10 5 5", string.Join(" ", lines.Select(static line => Math.Round(line.Width, 2).ToString(CultureInfo.InvariantCulture))));
        Assert.IsTrue(lines.All(static line => Math.Abs(((line.Left + line.Right) / 2) - (Cell / 2)) < 2e-3f && line.Height < 3));
        Assert.AreEqual(Cell, lines[1].Top - lines[0].Top, 2e-3f);
    }

    private static RectangleF GetDecoration(LayoutVerticalType type, LayoutRunStyle style)
    {
        TextLayout layout = LayOut(s_font, 100, 200, NoInsets with { VerticalType = type }, Paragraph(null, (Text, style)));
        Vector2[] points = [.. layout.GetDecorations().SelectMany(static decoration => decoration.Outline.Points.ToArray())];
        return OnPage(layout, points);
    }

    private static RectangleF OnPage(TextLayout layout, ReadOnlySpan<Vector2> points)
    {
        Vector2 from = new(float.PositiveInfinity);
        Vector2 to = new(float.NegativeInfinity);
        foreach (Vector2 point in points)
        {
            var place = Vector2.Transform(point, layout.FrameTransform);
            from = Vector2.Min(from, place);
            to = Vector2.Max(to, place);
        }

        return RectangleF.FromEdges(from.X, from.Y, to.X, to.Y);
    }

    private static TextLayout Lay(LayoutVerticalType type, string text)
    {
        return LayOut(s_font, 100, 200, NoInsets with { VerticalType = type }, Paragraph(null, (text, Style("Latin", language: "ja-JP"))));
    }

    /// <summary>Gets the origin of a glyph on the shape: that of the run, the advances before the glyph and its offset.</summary>
    private static Vector2 ToPage(TextLayout layout, PositionedGlyphRun run, int glyph)
    {
        float pen = run.Run.Positions.Advances.ToArray()[..glyph].Sum();
        PointF offset = run.Run.Positions.Offsets.IsEmpty ? default : run.Run.Positions.Offsets[glyph];
        return Vector2.Transform(new Vector2(run.Run.Origin.X + pen + offset.X, run.Run.Origin.Y + offset.Y), layout.FrameTransform);
    }

    private static float Left(TextLayout layout, int line)
    {
        RectangleF bounds = layout.Lines[line].Bounds;
        return Vector2.Transform(new Vector2(bounds.X, bounds.Bottom), layout.FrameTransform).X;
    }

    private static string Range(TextLayout layout, RectangleF bounds)
    {
        float a = Vector2.Transform(new Vector2(bounds.Left, bounds.Top), layout.FrameTransform).X;
        float b = Vector2.Transform(new Vector2(bounds.Right, bounds.Bottom), layout.FrameTransform).X;
        return FormattableString.Invariant($"{MathF.Round(Math.Min(a, b), 3)}-{MathF.Round(Math.Max(a, b), 3)}");
    }

    private static void Check(Vector2 expected, Vector2 actual)
    {
        Assert.AreEqual(expected.X, actual.X, 2e-3f, $"{actual}");
        Assert.AreEqual(expected.Y, actual.Y, 2e-3f, $"{actual}");
    }
}
