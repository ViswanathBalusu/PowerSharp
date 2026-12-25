// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization.Rtl;

/// <summary>Direction, alignment, indents, insets and columns of mirrored text (T40.21.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-143")]
public sealed class TextMirrorTests
{
    [TestMethod]
    [DataRow(null, TextAlignment.Right)]
    [DataRow(TextAlignment.Left, TextAlignment.Right)]
    [DataRow(TextAlignment.Right, TextAlignment.Left)]
    [DataRow(TextAlignment.Center, TextAlignment.Center)]
    [DataRow(TextAlignment.Justify, TextAlignment.Justify)]
    public void AParagraph_RunsFromRightToLeftWithTheOppositeAlignment(TextAlignment? before, TextAlignment after)
    {
        TextBody body = Body("One");
        using Presentation deck = body.Owner!.FindAncestor<Slide>()!.Presentation!;
        body.Paragraphs[0].Properties.Alignment = before;

        deck.MirrorForRtl();

        EffectiveParagraphProperties effective = body.Paragraphs[0].GetEffective();
        Assert.IsTrue(effective.RightToLeft);
        Assert.AreEqual(after, effective.Alignment);
    }

    // The margin of a paragraph is measured from the side where its lines start, so with the direction the same numbers are at the right.
    [TestMethod]
    public void TheIndentOfABullet_IsMeasuredFromTheOtherSide()
    {
        TextBody body = Body("One");
        using Presentation deck = body.Owner!.FindAncestor<Slide>()!.Presentation!;
        ParagraphProperties properties = body.Paragraphs[0].Properties;
        properties.MarginLeft = Length.FromPoints(27);
        properties.Indent = Length.FromPoints(-27);

        deck.MirrorForRtl();

        Assert.IsTrue(properties.RightToLeft);
        Assert.AreEqual(Length.FromPoints(27), properties.MarginLeft);
        Assert.AreEqual(Length.FromPoints(-27), properties.Indent);
    }

    [TestMethod]
    public void InsetsAndColumns_ChangeSides()
    {
        TextBody body = Body("One");
        using Presentation deck = body.Owner!.FindAncestor<Slide>()!.Presentation!;
        body.Properties.InsetLeft = Length.FromPoints(20);
        body.Properties.InsetRight = Length.FromPoints(3);
        body.Properties.ColumnCount = 2;

        deck.MirrorForRtl();

        Assert.AreEqual(Length.FromPoints(3), body.Properties.InsetLeft);
        Assert.AreEqual(Length.FromPoints(20), body.Properties.InsetRight);
        Assert.IsTrue(body.Properties.RightToLeftColumns);
    }

    [TestMethod]
    public void TextInATableCell_FollowsTheSameRules()
    {
        Slide slide = RtlDecks.NewSlide();
        using Presentation deck = slide.Presentation!;
        Table table = slide.Shapes.Shapes.AddTableFromData([["Left", "Center"]], RtlDecks.Points(100, 50, 400, 40));
        table[0, 1].TextBody!.Paragraphs[0].Properties.Alignment = TextAlignment.Center;

        deck.MirrorForRtl();

        EffectiveParagraphProperties centered = table[0, 0].TextBody!.Paragraphs[0].GetEffective();
        EffectiveParagraphProperties left = table[0, 1].TextBody!.Paragraphs[0].GetEffective();
        Assert.IsTrue(centered.RightToLeft && left.RightToLeft);
        Assert.AreEqual(TextAlignment.Center, centered.Alignment);
        Assert.AreEqual(TextAlignment.Right, left.Alignment);
    }

    private static TextBody Body(string text)
    {
        return RtlDecks.NewSlide().Shapes.Shapes.AddTextBox(RtlDecks.Points(100, 50, 200, 80), text).TextBody!;
    }
}
