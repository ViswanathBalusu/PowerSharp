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
