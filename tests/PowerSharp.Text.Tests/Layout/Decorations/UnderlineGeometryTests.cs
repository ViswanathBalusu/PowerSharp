// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Text.Tests.Layout.Decorations;

/// <summary>
/// Underlines (T12.12.01, FR-LYT-290, FR-LYT-291). The expected patterns, in multiples of the thickness, are those that PowerPoint 16.0
/// build 20625 wrote into PDF for Arial at 200 pt. The test font has <c>underlinePosition</c> -150 and <c>underlineThickness</c> 75 in an
/// em of 1000.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class UnderlineGeometryTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("a", 500), (" ", 250));

    // Position 10, thickness 4, from 0 to 100 on the baseline 0.
    [TestMethod]
    [Requirement("FR-LYT-291")]
    [DataRow(UnderlineStyle.Words, 1, 100f, 10f, 14f)]
    [DataRow(UnderlineStyle.Single, 1, 100f, 10f, 14f)]
    [DataRow(UnderlineStyle.Double, 2, 100f, 6f, 14f)]
    [DataRow(UnderlineStyle.Heavy, 1, 100f, 6f, 12f)]
    [DataRow(UnderlineStyle.Dotted, 13, 100f, 10f, 14f)]
    [DataRow(UnderlineStyle.DottedHeavy, 13, 100f, 6f, 12f)]
    [DataRow(UnderlineStyle.Dash, 5, 92f, 10f, 14f)]
    [DataRow(UnderlineStyle.DashHeavy, 5, 92f, 6f, 12f)]
    [DataRow(UnderlineStyle.DashLong, 3, 100f, 10f, 14f)]
    [DataRow(UnderlineStyle.DashLongHeavy, 3, 100f, 6f, 12f)]
    [DataRow(UnderlineStyle.DotDash, 7, 100f, 10f, 14f)]
    [DataRow(UnderlineStyle.DotDashHeavy, 7, 100f, 6f, 12f)]
    [DataRow(UnderlineStyle.DotDotDash, 7, 100f, 10f, 14f)]
    [DataRow(UnderlineStyle.DotDotDashHeavy, 7, 100f, 6f, 12f)]
    [DataRow(UnderlineStyle.Wavy, 1, 112f, 8f, 16f)]
    [DataRow(UnderlineStyle.WavyHeavy, 1, 108f, 8f, 16f)]
    [DataRow(UnderlineStyle.WavyDouble, 2, 104f, 6f, 14f)]
    public void EachStyle_HasItsPattern(UnderlineStyle style, int contours, float right, float top, float bottom)
    {
        var path = new PathBuilder();

        UnderlineGeometry.Add(path, style, 0, 100, 0, new UnderlineMetrics(10, 4));

        var outline = path.ToPath();
        RectangleF bounds = outline.Bounds;
        Assert.AreEqual(contours, outline.SubpathCount);
        Assert.AreEqual(0f, bounds.Left, 1e-3f);
        Assert.AreEqual(right, bounds.Right, 1e-3f);
        Assert.AreEqual(top, bounds.Top, 1e-3f);
        Assert.AreEqual(bottom, bounds.Bottom, 1e-3f);
        Assert.AreEqual(style is not (UnderlineStyle.Wavy or UnderlineStyle.WavyDouble), outline.Verbs.ToArray().Contains(PathVerb.Close), "Thin waves are open lines.");
    }

    /// <summary>PowerPoint draws thin waves one pixel wide at every resolution, so they are lines and not areas.</summary>
    [TestMethod]
    [Requirement("FR-LYT-291")]
    [DataRow(UnderlineStyle.Wavy, true)]
    [DataRow(UnderlineStyle.WavyDouble, true)]
    [DataRow(UnderlineStyle.WavyHeavy, false)]
    [DataRow(UnderlineStyle.Single, false)]
    public void OnlyThinWavesAreHairlines(UnderlineStyle style, bool expected)
    {
        TextLayout layout = Layout(("aa", Style("Latin") with { Underline = style }));

        Assert.AreEqual(expected, layout.GetDecorations().Single().IsHairline);
    }

    [TestMethod]
    [Requirement("FR-LYT-290")]
    public void PositionAndThicknessComeFromPost()
    {
        using FontProvider provider = Provider(s_font);
        FontFace face = Itemizer(provider).Itemize(Paragraph(null, ("a", Style("Latin")))).Items[0].Face!;

        var metrics = UnderlineMetrics.Get(face, default, 100);

        Assert.AreEqual(15d, metrics.PositionPt, 1e-9);
        Assert.AreEqual(7.5, metrics.ThicknessPt, 1e-9);
    }

    [TestMethod]
    [Requirement("FR-LYT-291")]
    public void NeighboursOfOtherSizesShareTheWeightedPlace()
    {
        // Two letters of 100 pt are 100 pt wide and two of 40 pt 40 pt: the position is (100 * 15 + 40 * 6) / 140.
        LayoutRunStyle large = Style("Latin", size: 100) with { Underline = UnderlineStyle.Single, StyleKey = 1 };
        LayoutRunStyle small = large with { SizePt = 40, StyleKey = 2 };

        TextLayout layout = Layout(("aa", large), ("aa", small));

        IReadOnlyList<TextDecoration> underlines = layout.GetDecorations();
        float baseline = layout.Lines[0].BaselinePt;
        Assert.HasCount(2, underlines);
        Assert.IsTrue(underlines.All(u => Math.Abs(u.Outline.Bounds.Top - baseline - (1740f / 140)) < 1e-3f));
        Assert.IsTrue(underlines.All(static u => Math.Abs(u.Outline.Bounds.Height - (870f / 140)) < 1e-3f));

        IReadOnlyList<TextDecoration> apart = layout.GetDecorations(LayoutCompatibility.Typographic);
        Assert.AreEqual(baseline + 15, apart[0].Outline.Bounds.Top, 1e-3f);
        Assert.AreEqual(baseline + 6, apart[1].Outline.Bounds.Top, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-291")]
    public void SubscriptIsLoweredAndSmaller_SuperscriptIsNot()
    {
        LayoutRunStyle style = Style("Latin", size: 90) with { Underline = UnderlineStyle.Single };

        TextLayout up = Layout(("aa", style with { BaselineShift = 0.3f }));
        TextLayout down = Layout(("aa", style with { BaselineShift = -0.25f }));

        Assert.AreEqual(up.Lines[0].BaselinePt + 13.5f, up.GetDecorations()[0].Outline.Bounds.Top, 1e-3f);
        Assert.AreEqual(down.Lines[0].BaselinePt + 22.5f + 9f, down.GetDecorations()[0].Outline.Bounds.Top, 1e-3f);
        Assert.AreEqual(4.5f, down.GetDecorations()[0].Outline.Bounds.Height, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-290")]
    public void Words_SkipsWhiteSpace()
    {
        TextLayout layout = Layout(("aa a", Style("Latin") with { Underline = UnderlineStyle.Words }));

        TextDecoration underline = layout.GetDecorations()[0];

        Assert.AreEqual(2, underline.Outline.SubpathCount);
        Assert.AreEqual(17.5f, underline.Outline.Bounds.Width, 1e-3f);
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
