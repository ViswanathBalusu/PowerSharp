// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Synthesized small capitals and superscript and subscript (T12.12.03, FR-LYT-293, FR-LYT-294). PowerPoint 16.0 build 20625 raised
/// text of 72 pt by 21.5 pt for a baseline of 30% and drew it at two thirds of the size.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SmallCapsBaselineTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abAB", 500));

    [TestMethod]
    [Requirement("FR-LYT-293")]
    public void SmallCapsAreCapitalsAtFourFifths()
    {
        using FontProvider provider = Provider(s_font);

        ItemizedParagraph result = Itemizer(provider).Itemize(Paragraph(null, ("Ab", Style("Latin", size: 20) with { Caps = LayoutCaps.Small })));

        Assert.AreEqual("AB", result.Text);
        Assert.AreEqual("20 16", string.Join(" ", result.Items.Select(static i => i.GetEmSize(1).ToString(CultureInfo.InvariantCulture))));
    }

    [TestMethod]
    [Requirement("FR-LYT-293")]
    [Requirement("FR-LYT-192")]
    public void SynthesizedSmallCaps_KeepTheLowerCaseLettersInTheGlyphRun()
    {
        // As with a face that has smcp: a font that is replaced must not change the text that is searched and copied.
        byte[] font = Font("Latin", null, ("abAB SX", 500));
        LayoutRunStyle small = Style("Latin") with { Caps = LayoutCaps.Small };
        TextLayout layout = LayOut(font, 500, 500, NoInsets, Paragraph(null, ("Ab", small), ("ab", Style("Latin") with { Caps = LayoutCaps.All }), ("a\u00DFb ab", small)));

        Assert.AreEqual("A|b|AB|a\u00DFb|\u0020|ab", string.Join('|', layout.GlyphRuns.Select(static r => r.Run.SourceText)));

        // The two capitals S are one cluster, the sharp s.
        GlyphRun sharp = layout.GlyphRuns[3].Run;
        Assert.AreEqual("0:1 1:1 1:1 2:1", string.Join(' ', sharp.Clusters.ToArray().Select(static c => FormattableString.Invariant($"{c.Start}:{c.Length}"))));
        Assert.AreEqual((4, 3), (layout.GlyphRuns[3].Start, layout.GlyphRuns[3].Length));
    }

    [TestMethod]
    [Requirement("FR-LYT-294")]
    [DataRow(0.3f, 1f, 21.6f)]
    [DataRow(-0.25f, 1f, -18f)]
    [DataRow(0.3f, 0.5f, 10.8f)]
    public void TheBaselineMovesByTheFractionOfTheFullSize(float baseline, float scale, float rise)
    {
        using FontProvider provider = Provider(s_font);
        LayoutRunStyle style = Style("Latin", size: 72) with { BaselineShift = baseline };

        ItemizedParagraph result = Itemizer(provider).Itemize(Paragraph(null, ("a", style)));

        Assert.AreEqual(48f * scale, result.Items[0].GetEmSize(scale), 1e-3f);
        Assert.AreEqual(rise, BaselineShift.GetRisePt(style, scale), 1e-3f);
    }
}
