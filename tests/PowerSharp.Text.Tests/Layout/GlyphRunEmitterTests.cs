// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Tests.Layout.Snapshots;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>The glyph runs of a layout (T12.12.06, RR-LYT-001, RR-LYT-007, RR-LYT-011).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GlyphRunEmitterTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefgh", 500), (" ", 250), ("\u05D0\u05D1\u05D2", 400));

    [TestMethod]
    [Requirement("RR-LYT-001")]
    [Requirement("RR-LYT-012")]
    public void StylesAndDirectionsSplitRuns_AndMatchTheSnapshot()
    {
        LayoutRunStyle plain = Style("Latin") with { StyleKey = 1 };
        LayoutRunStyle marked = plain with { StyleKey = 2, Underline = UnderlineStyle.Single, Strike = StrikeStyle.Single, HighlightKey = 0, BaselineShift = 0.3f };

        TextLayout layout = Layout(Paragraph(null, ("ab ", plain), ("cd", marked), (" \u05D0\u05D1", plain)));

        CollectionAssert.AreEqual(new List<int> { 1, 2, 1, 1 }, layout.GlyphRuns.Select(static r => r.Style.StyleKey).ToList());
        CollectionAssert.AreEqual(
            new List<TextDecorationKind> { TextDecorationKind.Highlight, TextDecorationKind.Underline, TextDecorationKind.Strikethrough },
            layout.GetDecorations().Select(static d => d.Kind).ToList());
        LayoutSnapshotHarness.Match(layout);
    }

    [TestMethod]
    [Requirement("RR-LYT-002")]
    public void Positions_AreAccumulatedInDouble()
    {
        // 0.1 pt of spacing added 2000 times drifts in single precision.
        string text = new('a', 2000);

        TextLayout layout = Layout(Paragraph(null, (text, Style("Latin") with { SpacingPt = 0.1f })), width: 100000);

        PointF last = layout.GlyphRuns[0].Run.GetGlyphOrigin(1999);
        Assert.AreEqual(1999 * (5d + 0.1f), last.X, 1e-2);
    }

    [TestMethod]
    [Requirement("RR-LYT-011")]
    public void AClusterWithoutAFace_DrawsNotdefAndReportsPs1204()
    {
        var sink = new CollectingDiagnosticsSink();
        using var provider = FontProvider.Create(Options(s_font), sink);

        TextLayout layout = TextLayoutEngine.Layout(Input(Paragraph(null, ("a\u4E00", Style("Latin"))), 100), provider);

        Assert.IsTrue(layout.GlyphRuns.SelectMany(static r => r.Run.GlyphIds.ToArray()).Contains(0u));
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS1204"));
    }

    private static TextLayout Layout(LayoutParagraph paragraph, float width = 200)
    {
        using FontProvider provider = Provider(s_font);
        return TextLayoutEngine.Layout(Input(paragraph, width), provider);
    }

    private static TextLayoutInput Input(LayoutParagraph paragraph, float width)
    {
        return new TextLayoutInput
        {
            TextRectangle = new SizeF(width, 100),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 },
            Paragraphs = [paragraph],
        };
    }

    private static FontOptions Options(byte[] font)
    {
        var options = new FontOptions();
        return options with { Sources = options.Sources with { MemoryFonts = [font], IncludeSystemFonts = false } };
    }
}
