// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.Effective.TextDeck;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>The look of hyperlinked text (T11.08.03, spec 11 section 6.10).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-194")]
public sealed class HyperlinkAppearanceTests
{
    private static Run Linked(HyperlinkColorSource source)
    {
        var deck = new TextDeck();
        Run run = RunOf(Add(deck.Slide));
        SetFill(run.Properties, Solid("0A0000"));
        run.Properties.Underline = TextUnderline.None;
        run.Properties.ClickHyperlink = Hyperlink.NextSlide with { ColorSource = source };
        return run;
    }

    private static ColorSpec ColorOf(EffectiveRunProperties values)
    {
        return ((SolidFill)values.Fill).Color;
    }

    [TestMethod]
    public void ThemeColorSource_TakesTheHyperlinkColorAndALine()
    {
        EffectiveRunProperties values = Linked(HyperlinkColorSource.Theme).GetEffective();

        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Hyperlink), ColorOf(values));
        Assert.AreEqual(TextUnderline.Single, values.Underline);
    }

    [TestMethod]
    public void TextColorSource_KeepsTheRunColor_AndStillHasALine()
    {
        EffectiveRunProperties values = Linked(HyperlinkColorSource.Text).GetEffective();

        Assert.AreEqual(Rgb(10), ColorOf(values));
        Assert.AreEqual(TextUnderline.Single, values.Underline);
    }

    [TestMethod]
    public void AHoverLinkAlone_LooksLikeALink()
    {
        var deck = new TextDeck();
        Run run = RunOf(Add(deck.Slide));
        SetFill(run.Properties, Solid("0A0000"));
        run.Properties.HoverHyperlink = Hyperlink.NextSlide;
        EffectiveRunProperties values = run.GetEffective();

        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Hyperlink), ((SolidFill)values.Fill).Color);
        Assert.AreEqual(TextUnderline.Single, values.Underline);
        Assert.AreSame(run.Properties, values.Explain(RunProperty.Underline).SourceNode);
    }

    [TestMethod]
    public void AField_IsStyled_ALineBreakAndTheParagraphEndAreNot()
    {
        var deck = new TextDeck();
        Paragraph paragraph = Add(deck.Slide).TextBody!.Paragraphs[0];
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        LineBreak lineBreak = paragraph.AppendLineBreak();
        field.Properties.ClickHyperlink = Hyperlink.NextSlide;
        lineBreak.Properties.ClickHyperlink = Hyperlink.NextSlide;
        paragraph.EndProperties.ClickHyperlink = Hyperlink.NextSlide;

        Assert.AreEqual(TextUnderline.Single, field.GetEffective().Underline);
        Assert.AreEqual(TextUnderline.None, lineBreak.GetEffective().Underline);
        Assert.AreEqual(TextUnderline.None, paragraph.GetEffectiveEndProperties().Underline);
    }

    [TestMethod]
    public void Explain_ShowsTheLinkAsEffective_AndTheDeclaredValueAsIgnored()
    {
        EffectiveRunProperties values = Linked(HyperlinkColorSource.Theme).GetEffective();

        EffectiveExplanation underline = values.Explain(RunProperty.Underline);
        Assert.AreEqual(TextUnderline.Single, underline.Value);
        Assert.AreEqual(SourceLevel.Declared, underline.Source);
        Assert.IsTrue(underline.Steps.Any(static step => step.State == EffectiveStepState.Ignored && TextUnderline.None.Equals(step.Value)));
        Assert.AreEqual(values.Fill, values.Explain(RunProperty.Fill).Value);
        Assert.AreEqual(1, underline.Steps.Count(static step => step.IsEffective));
    }
}
