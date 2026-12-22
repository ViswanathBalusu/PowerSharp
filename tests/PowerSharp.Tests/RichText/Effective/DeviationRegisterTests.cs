// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Tests.RichText.Effective.TextDeck;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>One test for each row of the deviation register (T11.03.05, spec 11 section 6.9). The values were measured with PowerPoint 2019, 16.0 build 20625.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-145")]
public sealed class DeviationRegisterTests
{
    [TestMethod]
    public void Row1_KerningIsOff_WithoutAThresholdAndAtZero()
    {
        var deck = new TextDeck();
        Run run = RunOf(Add(deck.Slide));
        Assert.AreEqual(Length.Zero, run.GetEffective().KerningMinSize);
        Assert.IsFalse(OfficeDeviations.IsKerned(Points(18), Length.Zero));
        Assert.IsTrue(OfficeDeviations.IsKerned(Points(12), Points(12)));
        Assert.IsFalse(OfficeDeviations.IsKerned(Points(11), Points(12)));
    }

    [TestMethod]
    [DataRow("", false)]
    [DataRow(" ", true)]
    public void Row2_OnlyAnEmptyParagraph_ShowsNoBullet(string text, bool visible)
    {
        var deck = new TextDeck();
        Paragraph paragraph = Add(deck.Slide, text: text).TextBody!.Paragraphs[0];
        paragraph.Properties.Bullet = new Bullet.Character("-");
        Assert.AreEqual(visible, paragraph.GetEffectiveBullet().IsVisible);
    }

    [TestMethod]
    public void Row3_AHyperlink_HasTheThemeColorAndAlwaysALine_ButItsBulletKeepsTheRunColor()
    {
        var deck = new TextDeck();
        Paragraph paragraph = Add(deck.Slide).TextBody!.Paragraphs[0];
        Run run = paragraph.Runs.Single();
        run.Properties.ClickHyperlink = Hyperlink.NextSlide;
        run.Properties.Underline = TextUnderline.None;
        SetFill(run.Properties, Solid("0A0000"));
        EffectiveRunProperties effective = run.GetEffective();

        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Hyperlink), ((SolidFill)OfficeDeviations.GetHyperlinkFill(effective.ClickHyperlink!, effective.Fill)).Color);
        Assert.AreSame(effective.Fill, OfficeDeviations.GetHyperlinkFill(Hyperlink.NextSlide with { ColorSource = HyperlinkColorSource.Text }, effective.Fill));
        Assert.AreEqual(TextUnderline.Single, OfficeDeviations.HyperlinkUnderline);
        Assert.AreEqual(Rgb(10), paragraph.GetEffectiveBullet().Color);
    }

    [TestMethod]
    public void Row4_TheDefaultRunPropertiesOfAParagraph_StandBetweenTheRunAndTheListStyle()
    {
        var deck = new TextDeck();
        AutoShape shape = Add(deck.Slide);
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        Run run = paragraph.Runs.Single();
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        shape.TextBody.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(11);
        paragraph.Properties.DefaultRunProperties.Size = Points(10);
        paragraph.Properties.DefaultRunProperties.Bold = true;
        paragraph.Properties.DefaultRunProperties.ClickHyperlink = Hyperlink.NextSlide;
        run.Properties.Bold = false;

        Assert.AreEqual((Points(10), false), (run.GetEffective().Size, run.GetEffective().Bold));
        Assert.AreEqual((Points(10), true), (field.GetEffective().Size, field.GetEffective().Bold));
        Assert.AreEqual((Points(10), true), (paragraph.GetEffectiveEndProperties().Size, paragraph.GetEffectiveEndProperties().Bold));
        Assert.AreEqual((Points(10), true), (paragraph.GetEffective().DefaultRun.Size, paragraph.GetEffective().DefaultRun.Bold));

        // PowerPoint does not make the text a link.
        Assert.IsNull(run.GetEffective().ClickHyperlink);
        Assert.AreEqual(1, run.GetEffective().Explain(RunProperty.ClickHyperlink).Steps.Count(step => step.State == EffectiveStepState.Ignored));
    }

    [TestMethod]
    public void Row5_TheDefaultLevelOfAListStyle_IsIgnored()
    {
        var deck = new TextDeck();
        AutoShape shape = Add(deck.Slide);
        foreach (ListStyle style in new[] { shape.TextBody!.ListStyle, deck.DefaultStyle })
        {
            style.GetOrCreateDefaultLevel().DefaultRunProperties.Size = Points(12);
            style.GetOrCreateDefaultLevel().Alignment = TextAlignment.Center;
        }

        Assert.AreEqual(Points(18), RunOf(shape).GetEffective().Size);
        Assert.AreEqual(TextAlignment.Left, shape.TextBody.Paragraphs[0].GetEffective().Alignment);
    }

    // The mapper keeps a:lstStyle as raw XML until T11.04.01, so a:defPPr of a file is written back but not yet editable; a:pPr/a:defRPr is both.
    [TestMethod]
    public void Rows4And5_AreWrittenBack()
    {
        const string Xml = "<a:bodyPr/><a:lstStyle><a:defPPr algn=\"ctr\"><a:defRPr sz=\"1200\"/></a:defPPr></a:lstStyle>"
            + "<a:p><a:pPr><a:defRPr sz=\"1000\"/></a:pPr><a:r><a:rPr lang=\"en-US\"/><a:t>abc</a:t></a:r></a:p>";
        TextBody body = TextBodyXml.Read(Xml);
        Paragraph paragraph = body.Paragraphs[0];

        Assert.AreEqual(Points(10), paragraph.Runs.Single().GetEffective().Size);
        StringAssert.Contains(TextBodyXml.Write(body), Xml);

        paragraph.Properties.DefaultRunProperties.Size = Points(11);
        Assert.AreEqual(Points(11), paragraph.Runs.Single().GetEffective().Size);
        StringAssert.Contains(TextBodyXml.Write(body), Xml.Replace("1000", "1100", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Row5_AnExplanation_NamesTheIgnoredDeclaration()
    {
        var deck = new TextDeck();
        AutoShape shape = Add(deck.Slide);
        ParagraphProperties ignored = shape.TextBody!.ListStyle.GetOrCreateDefaultLevel();
        ignored.DefaultRunProperties.Size = Points(12);
        ignored.Alignment = TextAlignment.Center;

        EffectiveExplanation explanation = RunOf(shape).GetEffective().Explain(RunProperty.Size);
        EffectiveExplanationStep step = explanation.Steps.Single(step => step.State == EffectiveStepState.Ignored);

        Assert.AreEqual((SourceLevel.ListStyle, Points(12), false), (step.Level, (Length)step.Value!, step.IsEffective));
        Assert.AreEqual((SourceLevel.BuiltInDefault, Points(18)), (explanation.Source, (Length)explanation.Value!));
        StringAssert.Contains(TextExplanationJson.Serialize(explanation), "\"value\":\"12pt\",\"ignored\":true");
        StringAssert.Contains(explanation.ToString(), "(ignored)");
        Assert.AreEqual(1, shape.TextBody.Paragraphs[0].GetEffective().Explain(ParagraphProperty.Alignment).Steps.Count(found => found.State == EffectiveStepState.Ignored));
    }

    // Row 6, the position of the font reference, is covered level by level in ThemeFontResolverTests.
    [TestMethod]
    public void Row6_TheFontReference_StandsAfterTheMasterPlaceholder()
    {
        var deck = new TextDeck();
        SourceLevel[] levels = [.. RunOf(Add(deck.Slide)).GetEffective().Explain(RunProperty.Latin).Steps.Select(step => step.Level)];
        CollectionAssert.AreEqual(
            new[]
            {
                SourceLevel.Declared, SourceLevel.Declared, SourceLevel.ListStyle, SourceLevel.ListStyle, SourceLevel.Layout, SourceLevel.Master, SourceLevel.ShapeStyle, SourceLevel.MasterTextStyle,
                SourceLevel.PresentationDefault, SourceLevel.BuiltInDefault,
            },
            levels);
    }

    [TestMethod]
    [DataRow(null, false, TextAlignment.Left)]
    [DataRow(null, true, TextAlignment.Right)]
    [DataRow(TextAlignment.Left, true, TextAlignment.Left)]
    [DataRow(TextAlignment.Right, true, TextAlignment.Right)]
    public void Row7_ADeclaredAlignmentIsAbsolute_AndAMissingOneFollowsTheDirection(TextAlignment? declared, bool rightToLeft, TextAlignment expected)
    {
        var deck = new TextDeck();
        Paragraph paragraph = Add(deck.Slide).TextBody!.Paragraphs[0];
        paragraph.Properties.Alignment = declared;
        paragraph.Properties.RightToLeft = rightToLeft;
        Assert.AreEqual(expected, paragraph.GetEffective().Alignment);
    }

    [TestMethod]
    public void HangingPunctuation_IsOnByDefault()
    {
        var deck = new TextDeck();
        Assert.IsTrue(Add(deck.Slide).TextBody!.Paragraphs[0].GetEffective().HangingPunctuation);
    }
}
