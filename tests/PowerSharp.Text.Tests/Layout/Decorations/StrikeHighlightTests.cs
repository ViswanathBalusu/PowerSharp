// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout.Decorations;

/// <summary>
/// Strikethrough and highlight (T12.12.02, FR-LYT-292, FR-LYT-297). The test font has <c>yStrikeoutPosition</c> 520 and
/// <c>yStrikeoutSize</c> 50 in an em of 1000, and a Windows ascent and descent of 1900 and 450.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StrikeHighlightTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("a", 500), (" ", 250));

    /// <summary>Letters of 50 points around a space of 25.</summary>
    [TestMethod]
    [Requirement("FR-SCN-502")]
    public void ClusterBoxes_AreThePlacesOfTheCharacters()
    {
        TextLayout layout = Layout(("a a", Style("Latin", size: 100)));

        TextClusterBox[] expected = [new(0, 1, 0, 50), new(1, 1, 50, 75), new(2, 1, 75, 125)];
        CollectionAssert.AreEqual(expected, layout.GetClusterBoxes(0).ToArray());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetClusterBoxes(1));
    }

    [TestMethod]
    [Requirement("FR-LYT-292")]
    [DataRow(StrikeStyle.Single, 1, 52f, 47f)]
    [DataRow(StrikeStyle.Double, 2, 57f, 42f)]
    public void Strike_UsesOs2_AndDoubleIsAroundTheSingleLine(StrikeStyle strike, int lines, float above, float below)
    {
        TextLayout layout = Layout(("aa", Style("Latin", size: 100) with { Strike = strike }));

        TextDecoration decoration = layout.GetDecorations()[0];

        float baseline = layout.Lines[0].BaselinePt;
        Assert.AreEqual(TextDecorationKind.Strikethrough, decoration.Kind);
        Assert.AreEqual(lines, decoration.Outline.SubpathCount);
        Assert.AreEqual(baseline - above, decoration.Outline.Bounds.Top, 1e-3f);
        Assert.AreEqual(baseline - below, decoration.Outline.Bounds.Bottom, 1e-3f);
        Assert.AreEqual(100f, decoration.Outline.Bounds.Width, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-297")]
    public void Highlight_MergesNeighboursOfOneColor()
    {
        LayoutRunStyle first = Style("Latin") with { HighlightKey = 0, StyleKey = 1 };

        IReadOnlyList<TextDecoration> one = Layout(("aa", first), ("aa", first with { StyleKey = 2 }), ("aa", Style("Latin"))).GetDecorations();
        IReadOnlyList<TextDecoration> two = Layout(("aa", first), ("aa", first with { HighlightKey = 1 })).GetDecorations();

        Assert.HasCount(1, one);
        Assert.AreEqual(1, one[0].StyleKey);
        Assert.AreEqual(20f, one[0].Outline.Bounds.Width, 1e-3f);
        Assert.HasCount(2, two);
    }

    [TestMethod]
    [Requirement("FR-LYT-297")]
    public void Highlight_EndsAtTheDescent_OrCoversTheLineBox()
    {
        TextLayout layout = Layout(("aa", Style("Latin") with { HighlightKey = 0 }));
        LayoutLine line = layout.Lines[0];

        RectangleF powerPoint = layout.GetDecorations()[0].Outline.Bounds;
        RectangleF box = layout.GetDecorations(LayoutCompatibility.Typographic)[0].Outline.Bounds;

        Assert.AreEqual(line.BaselinePt + line.DescentPt, powerPoint.Bottom, 1e-3f);
        Assert.AreEqual(23.5f, powerPoint.Height, 1e-3f);
        Assert.AreEqual((line.Bounds.Top, line.Bounds.Height), (box.Top, box.Height));
    }

    // A letter of the test font is 5 points wide, a space 2.5, the text area 20 with insets of 10. PowerPoint 16.0 build 20625 highlights the spaces at which a line wraps, up to the edge of the shape (T11.24.01).
    [TestMethod]
    [Requirement("FR-LYT-297")]
    [DataRow("aa bb", LayoutAlignment.Left, 0f, 12.5f, DisplayName = "left")]
    [DataRow("aa bb", LayoutAlignment.Right, 10f, 22.5f, DisplayName = "right")]
    [DataRow("aa          bb", LayoutAlignment.Left, 0f, 30f, DisplayName = "to the edge of the shape")]
    [DataRow("aa \vbb", LayoutAlignment.Left, 0f, 10f, DisplayName = "not before a line break")]
    [DataRow("aa  ", LayoutAlignment.Left, 0f, 10f, DisplayName = "not at the end of the paragraph")]
    public void Highlight_CoversTheSpacesAtWhichTheLineWraps(string text, LayoutAlignment alignment, float left, float right)
    {
        TextLayout layout = Wrap(text, alignment, Style("Latin") with { HighlightKey = 0, Underline = UnderlineStyle.Single });

        TextDecoration highlight = layout.GetDecorations().First(static decoration => decoration.Kind == TextDecorationKind.Highlight);
        TextDecoration underline = layout.GetDecorations().First(static decoration => decoration.Kind == TextDecorationKind.Underline);

        Assert.AreEqual(left, highlight.Outline.Bounds.Left, 1e-3f);
        Assert.AreEqual(right, highlight.Outline.Bounds.Right, 1e-3f);
        Assert.AreEqual(10f, underline.Outline.Bounds.Width, 1e-3f);
    }

    private static TextLayout Wrap(string text, LayoutAlignment alignment, LayoutRunStyle style)
    {
        using FontProvider provider = Provider(s_font);
        string[] parts = text.Split('\v');
        (string, LayoutRunStyle)[] runs = parts.Length == 1 ? [(text, style)] : [(parts[0], style), ("\v", style), (parts[1], style)];
        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(40, 500),
            Box = new TextBoxSettings { InsetLeftPt = 10, InsetTopPt = 0, InsetRightPt = 10, InsetBottomPt = 0 },
            Paragraphs = [Paragraph(new LayoutParagraphStyle { Alignment = alignment }, runs)],
        };
        return TextLayoutEngine.Layout(input, provider);
    }

    private static TextLayout Layout(params (string Text, LayoutRunStyle Style)[] runs)
    {
        using FontProvider provider = Provider(s_font);
        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(1000, 500),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 },
            Paragraphs = [Paragraph(null, runs)],
        };
        return TextLayoutEngine.Layout(input, provider);
    }
}
