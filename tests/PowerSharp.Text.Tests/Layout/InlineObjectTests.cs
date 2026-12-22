// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>Inline objects such as equations in the lines of text (T12.05.08, FR-LYT-207). At 10 pt a letter is 5 pt wide.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InlineObjectTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefgh", 500), (" ", 250), ("\u05D0\u05D1", 500));

    [TestMethod]
    [Requirement("FR-LYT-207")]
    public void Object_StandsOnTheBaselineBetweenTheText()
    {
        TextLayout layout = Layout(Body(new InlineObjectMetrics(30, 20, 5)), 200);

        PositionedInlineObject placed = layout.InlineObjects.Single();
        Assert.AreEqual((7, 0, 0), (placed.ObjectId, placed.ParagraphIndex, placed.LineIndex));
        Assert.AreEqual(10f, placed.Bounds.X, 1e-4f);
        Assert.AreEqual(30f, placed.Bounds.Width);
        Assert.AreEqual(25f, placed.Bounds.Height, 1e-4f);
        Assert.AreEqual(layout.Lines[0].BaselinePt, placed.Bounds.Y + 20, 1e-3f);
        Assert.AreEqual(40f, layout.GlyphRuns[1].Run.Origin.X, 1e-4f);
        Assert.AreEqual(layout.GlyphRuns[0].Run.Origin.Y, placed.BaselinePt);
    }

    [TestMethod]
    [Requirement("FR-LYT-207")]
    public void Object_MakesItsLineHigher_AndStaysInsideIt()
    {
        TextLayout low = Layout(Body(new InlineObjectMetrics(30, 4, 1)), 200);
        TextLayout high = Layout(Body(new InlineObjectMetrics(30, 60, 25)), 200);

        // 12 pt is the height of a line of 10 pt text.
        Assert.AreEqual(12f, low.Lines[0].Bounds.Height, 1e-4f);
        Assert.IsGreaterThanOrEqualTo(85f, high.Lines[0].Bounds.Height);
        Assert.IsGreaterThanOrEqualTo(-1e-3f, high.InlineObjects[0].Bounds.Top);
        Assert.IsLessThanOrEqualTo(high.Lines[0].Bounds.Bottom + 1e-3f, high.InlineObjects[0].Bounds.Bottom);
    }

    [TestMethod]
    [Requirement("FR-LYT-207")]
    public void Object_IsNeverDivided()
    {
        // "ab" and the object need 40 pt.
        TextLayout layout = Layout(Body(new InlineObjectMetrics(30, 8, 2)), 35);
        TextLayout narrow = Layout(Body(new InlineObjectMetrics(300, 8, 2)), 35);

        Assert.AreEqual(1, layout.InlineObjects.Single().LineIndex);
        Assert.AreEqual(0f, layout.InlineObjects.Single().Bounds.X);
        Assert.AreEqual(300f, narrow.InlineObjects.Single().Bounds.Width);
    }

    [TestMethod]
    [Requirement("FR-LYT-207")]
    public void Object_ScalesWithTheAutofit()
    {
        TextLayoutInput input = Body(new InlineObjectMetrics(30, 20, 5));
        TextLayout layout = Layout(input with { Box = input.Box with { Autofit = new LayoutAutofit(LayoutAutofitKind.Normal, FontScale: 0.5f) } }, 200);

        PositionedInlineObject placed = layout.InlineObjects.Single();
        Assert.AreEqual(0.5f, placed.Scale);
        Assert.AreEqual(new SizeF(15, 12.5f), placed.Bounds.Size);
        Assert.AreEqual(5f, placed.Bounds.X, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-207")]
    [Requirement("FR-LYT-206")]
    public void Object_InRightToLeftText_StandsLeftOfTheTextBeforeIt()
    {
        LayoutRunStyle style = Style("Latin");
        LayoutInline[] inlines = [new LayoutInline.Text("\u05D0\u05D1", style, 0, 2), new LayoutInline.Object(new InlineObjectMetrics(30, 8, 2), 7, style, 2)];
        var paragraph = new LayoutParagraph(new LayoutParagraphStyle { RightToLeft = true, Alignment = LayoutAlignment.Right }, inlines, style, null, 0);

        TextLayout layout = Layout(Input(paragraph), 200);

        Assert.AreEqual(160f, layout.InlineObjects.Single().Bounds.X, 1e-3f);
        Assert.AreEqual(190f, layout.GlyphRuns.Single().Run.Origin.X, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-207")]
    public void HitTest_FindsTheObjectAsOneCharacter()
    {
        TextLayout layout = Layout(Body(new InlineObjectMetrics(30, 8, 2)), 200);

        TextHitTestResult hit = layout.HitTest(new PointF(35, 5));

        Assert.AreEqual((2, 1, true), (hit.Start, hit.Length, hit.IsTrailing));
        Assert.AreEqual(new RectangleF(10, 0, 30, layout.Lines[0].Bounds.Height), layout.GetRangeRectangles(0, 2, 1).Single());
    }

    private static TextLayoutInput Body(InlineObjectMetrics metrics)
    {
        LayoutRunStyle style = Style("Latin");
        LayoutInline[] inlines = [new LayoutInline.Text("ab", style, 0, 2), new LayoutInline.Object(metrics, 7, style, 2), new LayoutInline.Text("cd", style, 3, 2)];
        return Input(new LayoutParagraph(new LayoutParagraphStyle(), inlines, style, null, 0));
    }

    private static TextLayoutInput Input(LayoutParagraph paragraph)
    {
        return new TextLayoutInput { TextRectangle = default, Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 }, Paragraphs = [paragraph] };
    }

    private static TextLayout Layout(TextLayoutInput input, float width)
    {
        using FontProvider provider = Provider(s_font);
        return TextLayoutEngine.Layout(input with { TextRectangle = new SizeF(width, 500) }, provider);
    }
}
