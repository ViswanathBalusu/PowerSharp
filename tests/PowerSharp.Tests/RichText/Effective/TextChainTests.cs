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

/// <summary>The levels of the run and paragraph chains (T11.03.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-130")]
[Requirement("FR-TXT-131")]
[Requirement("FR-TXT-132")]
[Requirement("FR-TXT-137")]
[Requirement("FR-TXT-143")]
[Requirement("FR-TXT-144")]
[Requirement("FR-TXT-133")]
public sealed class TextChainTests
{
    // Removes the strongest level step by step; the next one must take over with its own value and level.
    [TestMethod]
    public void EveryLevel_SuppliesSizeAndIndent_WhenTheStrongerOnesDeclareNothing()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, AutoShape master) = deck.AddPlaceholders();
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        paragraph.Level = 2;
        Run run = RunOf(shape);
        (ListStyle Style, SourceLevel Level)[] styles =
        [
            (shape.TextBody.ListStyle, SourceLevel.ListStyle),
            (layout.TextBody!.ListStyle, SourceLevel.Layout),
            (master.TextBody!.ListStyle, SourceLevel.Master),
            (deck.MasterStyles.Body, SourceLevel.MasterTextStyle),
        ];
        run.Properties.Size = Points(10);
        paragraph.Properties.Indent = Points(10);
        for (int i = 0; i < styles.Length; i++)
        {
            ParagraphProperties level = styles[i].Style.GetOrCreateLevel(2);
            level.DefaultRunProperties.Size = Points(11 + i);
            level.Indent = Points(11 + i);

            // A neighbouring level and the default level never count.
            styles[i].Style.GetOrCreateLevel(1).DefaultRunProperties.Size = Points(90);
            styles[i].Style.GetOrCreateDefaultLevel().DefaultRunProperties.Size = Points(91);
        }

        AssertSource(run, paragraph, 10, SourceLevel.Declared);
        run.Properties.Size = null;
        paragraph.Properties.Indent = null;
        for (int i = 0; i < styles.Length; i++)
        {
            AssertSource(run, paragraph, 11 + i, styles[i].Level);
            styles[i].Style.ClearLevel(2);
        }

        // The styles of the master are not attached to the presentation here, so clearing one changes no version.
        run.Properties.Bold = true;
        Assert.AreEqual(Points(18), run.GetEffective().Size);
        Assert.AreEqual(SourceLevel.BuiltInDefault, run.GetEffective().Explain(RunProperty.Size).Source);
    }

    [TestMethod]
    public void EveryRunProperty_IsInherited()
    {
        var deck = new TextDeck();
        (AutoShape shape, _, AutoShape master) = deck.AddPlaceholders();
        RunProperties level = master.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties;
        level.Size = Points(31);
        level.Bold = true;
        level.Italic = true;
        level.Underline = TextUnderline.Double;
        level.Strike = TextStrike.Single;
        level.Caps = TextCaps.Small;
        level.Spacing = Points(2);
        level.KerningMinSize = Points(12);
        level.Baseline = Ratio.FromPercent(30);
        level.Language = "de-DE";
        level.AlternateLanguage = "fr-FR";
        level.Latin = new TextFont("L");
        level.EastAsian = new TextFont("E");
        level.ComplexScript = new TextFont("C");
        level.Symbol = new TextFont("S");
        level.Highlight = Rgb(7);
        level.RightToLeft = true;
        level.Kumimoji = true;
        level.NormalizeHeight = true;
        level.NoProof = true;
        level.ClickHyperlink = Hyperlink.NextSlide;
        SetFill(level, Solid("112233"));
        SetFill(level, "<a:ln w=\"12700\"/>");
        SetFill(level, "<a:effectLst/>");

        EffectiveRunProperties run = RunOf(shape).GetEffective();

        Assert.AreEqual(Points(31), run.Size);
        Assert.IsTrue(run.Bold && run.Italic && run.RightToLeft && run.Kumimoji && run.NormalizeHeight && run.NoProof);
        Assert.AreEqual(TextUnderline.Double, run.Underline);
        Assert.AreEqual(TextStrike.Single, run.Strike);
        Assert.AreEqual(TextCaps.Small, run.Caps);
        Assert.AreEqual(Points(2), run.Spacing);
        Assert.AreEqual(Points(12), run.KerningMinSize);
        Assert.AreEqual(Ratio.FromPercent(30), run.Baseline);
        Assert.AreEqual("de-DE", run.Language);
        Assert.AreEqual("fr-FR", run.AlternateLanguage);
        Assert.AreEqual(new ResolvedTextFont("L", new TextFont("L"), null, SourceLevel.Master), run.Latin);
        Assert.AreEqual("E", run.EastAsian.Typeface);
        Assert.AreEqual("C", run.ComplexScript.Typeface);
        Assert.AreEqual("S", run.Symbol!.Typeface);
        Assert.AreEqual(Rgb(7), run.Highlight);
        Assert.AreEqual(ColorSpec.FromSrgb(0x11, 0x22, 0x33), ((SolidFill)run.Fill).Color);
        Assert.AreEqual(new Length(12_700), run.Outline!.Width);
        Assert.IsNotNull(run.Effects);
        Assert.IsNull(run.ClickHyperlink, "Hyperlinks are not inherited.");
        foreach (RunProperty property in Enum.GetValues<RunProperty>())
        {
            SourceLevel expected = property is RunProperty.UnderlineLine or RunProperty.UnderlineFill or RunProperty.ClickHyperlink or RunProperty.HoverHyperlink
                ? SourceLevel.BuiltInDefault
                : SourceLevel.Master;
            Assert.AreEqual(expected, run.Explain(property).Source, property.ToString());
        }
    }

    [TestMethod]
    public void EveryParagraphProperty_IsInherited()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, _) = deck.AddPlaceholders();
        ParagraphProperties level = layout.TextBody!.ListStyle.GetOrCreateLevel(0);
        level.MarginLeft = Points(1);
        level.MarginRight = Points(2);
        level.Indent = Points(-1);
        level.Alignment = TextAlignment.Center;
        level.DefaultTabSize = Points(40);
        level.RightToLeft = true;
        level.EastAsianLineBreak = false;
        level.LatinLineBreak = true;
        level.HangingPunctuation = false;
        level.FontAlignment = FontAlignment.Top;
        level.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90));
        level.SpaceBefore = TextSpacing.FromPoints(Points(5));
        level.SpaceAfter = TextSpacing.FromPoints(Points(6));
        level.SetTabStops([new TabStop(Points(9), TabAlignment.Right)]);
        level.Bullet = new Bullet.Character("-");
        level.BulletColor = new BulletColor.Explicit(Rgb(1));
        level.BulletSize = new BulletSize.Percent(Ratio.FromPercent(50));
        level.BulletFont = new BulletTypeface.Explicit(new TextFont("B"));

        EffectiveParagraphProperties paragraph = shape.TextBody!.Paragraphs[0].GetEffective();

        Assert.AreEqual(Points(1), paragraph.MarginLeft);
        Assert.AreEqual(Points(2), paragraph.MarginRight);
        Assert.AreEqual(Points(-1), paragraph.Indent);
        Assert.AreEqual(TextAlignment.Center, paragraph.Alignment);
        Assert.AreEqual(Points(40), paragraph.DefaultTabSize);
        Assert.IsTrue(paragraph.RightToLeft && paragraph.LatinLineBreak && !paragraph.EastAsianLineBreak && !paragraph.HangingPunctuation);
        Assert.AreEqual(FontAlignment.Top, paragraph.FontAlignment);
        Assert.AreEqual(Ratio.FromPercent(90), paragraph.LineSpacing.Percent);
        Assert.AreEqual(Points(5), paragraph.SpaceBefore.Points);
        Assert.AreEqual(Points(6), paragraph.SpaceAfter.Points);
        Assert.AreEqual(new TabStop(Points(9), TabAlignment.Right), paragraph.TabStops.Single());
        foreach (ParagraphProperty property in Enum.GetValues<ParagraphProperty>())
        {
            Assert.AreEqual(SourceLevel.Layout, paragraph.Explain(property).Source, property.ToString());
        }

        // The list is one value: a declared empty list hides the inherited stops.
        shape.TextBody.Paragraphs[0].Properties.SetTabStops([]);
        Assert.AreEqual(0, shape.TextBody.Paragraphs[0].GetEffective().TabStops.Count);
    }

    [TestMethod]
    public void AFill_IsTakenAsAWhole()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, _) = deck.AddPlaceholders();
        SetFill(layout.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties, Solid("00FF00"));
        Run run = RunOf(shape);
        Assert.IsInstanceOfType<SolidFill>(run.GetEffective().Fill);

        SetFill(run.Properties, "<a:noFill/>");

        Assert.IsInstanceOfType<NoFill>(run.GetEffective().Fill);
    }

    [TestMethod]
    [DataRow("<a:blipFill><a:blip r:embed=\"rId9\"/></a:blipFill>")]
    [DataRow("<a:solidFill/>")]
    public void AFillThatCannotBeRead_CountsAsNotDeclared(string xml)
    {
        var deck = new TextDeck();
        Run run = RunOf(Add(deck.Slide));
        SetFill(run.Properties, xml);

        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Text1), ((SolidFill)run.GetEffective().Fill).Color);
    }

    [TestMethod]
    public void FieldsBreaksAndTheParagraphEnd_UseTheRunChain()
    {
        var deck = new TextDeck();
        AutoShape shape = Add(deck.Slide);
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        LineBreak lineBreak = paragraph.AppendLineBreak();
        deck.DefaultStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(22);
        paragraph.EndProperties.Bold = true;
        lineBreak.Properties.Size = Points(7);

        Assert.AreEqual(Points(22), field.GetEffective().Size);
        Assert.AreEqual(Points(7), lineBreak.GetEffective().Size);
        Assert.AreEqual(Points(22), paragraph.GetEffectiveEndProperties().Size);
        Assert.IsTrue(paragraph.GetEffectiveEndProperties().Bold);
        Assert.AreEqual(Points(22), paragraph.GetEffective().DefaultRun.Size);
        Assert.IsFalse(paragraph.GetEffective().DefaultRun.Bold);
    }

    [TestMethod]
    public void TextOnALayoutAndAMaster_StartsAtItsOwnShape()
    {
        var deck = new TextDeck();
        (_, AutoShape layout, AutoShape master) = deck.AddPlaceholders();
        master.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(15);
        deck.MasterStyles.Body.GetOrCreateLevel(0).DefaultRunProperties.Italic = true;

        EffectiveRunProperties onLayout = RunOf(layout).GetEffective();
        EffectiveRunProperties onMaster = RunOf(master).GetEffective();

        Assert.AreEqual(SourceLevel.Master, onLayout.Explain(RunProperty.Size).Source);
        Assert.AreEqual(SourceLevel.ListStyle, onMaster.Explain(RunProperty.Size).Source);
        Assert.AreEqual(Points(15), onLayout.Size);
        Assert.AreEqual(Points(15), onMaster.Size);
        Assert.IsTrue(onLayout.Italic && onMaster.Italic);
    }

    [TestMethod]
    public void TheTableLevel_StandsBetweenTheListStyleAndTheMasterStyle()
    {
        var own = new ListStyle();
        var other = new ListStyle();
        other.GetOrCreateLevel(0).DefaultRunProperties.Bold = false;
        other.GetOrCreateLevel(0).DefaultRunProperties.Italic = true;
        other.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(19);
        var table = new TableTextLevel(true, null, TextFont.FromTheme(ThemeFontRef.MinorLatin), null, null, Rgb(5), null);
        var scope = new TextScope { OwnStyle = own, Table = table, MasterTextStyle = other };

        EffectiveRunProperties run = RunChains.Resolve(new TextQuery(scope, 0, null, null));

        Assert.IsTrue(run.Bold);
        Assert.IsTrue(run.Italic, "A member that the table style does not declare inherits.");
        Assert.AreEqual(Points(19), run.Size);
        Assert.AreEqual(ThemeFontRef.MinorLatin, run.Latin.ThemeReference);
        Assert.AreEqual(Rgb(5), ((SolidFill)run.Fill).Color);
        Assert.AreEqual(SourceLevel.ListStyle, run.Explain(RunProperty.Fill).Source);

        own.GetOrCreateLevel(0).DefaultRunProperties.Bold = false;
        Assert.IsFalse(RunChains.Resolve(new TextQuery(scope, 0, null, null)).Bold);
    }

    [TestMethod]
    public void DetachedText_HasTheDefaults()
    {
        EffectiveRunProperties run = new Run("a", new RunProperties { Bold = true }).GetEffective();

        Assert.IsTrue(run.Bold);
        Assert.AreEqual(Points(18), run.Size);
        Assert.AreEqual(string.Empty, run.Latin.Typeface);
    }

    private static void AssertSource(Run run, Paragraph paragraph, double points, SourceLevel level)
    {
        Assert.AreEqual(Points(points), run.GetEffective().Size, level.ToString());
        Assert.AreEqual(level, run.GetEffective().Explain(RunProperty.Size).Source);
        Assert.AreEqual(Points(points), paragraph.GetEffective().Indent, level.ToString());
        Assert.AreEqual(level, paragraph.GetEffective().Explain(ParagraphProperty.Indent).Source);
    }
}
