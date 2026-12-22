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

/// <summary>The built-in defaults, the text options and the cache (T11.03.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-140")]
[Requirement("FR-TXT-142")]
public sealed class TextDefaultsTests
{
    [TestMethod]
    public void EveryRunDefault_IsThatOfTheSpec()
    {
        var deck = new TextDeck();
        EffectiveRunProperties run = RunOf(Add(deck.Slide)).GetEffective();

        Assert.AreEqual(Points(18), run.Size);
        Assert.IsFalse(run.Bold || run.Italic || run.Kumimoji || run.NormalizeHeight || run.NoProof || run.RightToLeft);
        Assert.AreEqual((TextUnderline.None, TextStrike.None, TextCaps.None), (run.Underline, run.Strike, run.Caps));
        Assert.AreEqual((Length.Zero, Length.Zero, Ratio.Zero), (run.Spacing, run.KerningMinSize, run.Baseline));
        Assert.AreEqual("en-US", run.Language);
        Assert.AreEqual(ThemeFontRef.MinorLatin, run.Latin.ThemeReference);
        Assert.AreEqual(ThemeFontRef.MinorEastAsian, run.EastAsian.ThemeReference);
        Assert.AreEqual(ThemeFontRef.MinorComplexScript, run.ComplexScript.ThemeReference);
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Text1), ((SolidFill)run.Fill).Color);
        Assert.IsInstanceOfType<UnderlineLine.FollowText>(run.UnderlineLine);
        Assert.IsInstanceOfType<UnderlineFill.FollowText>(run.UnderlineFill);
        foreach (object? none in new object?[] { run.Symbol, run.AlternateLanguage, run.Outline, run.Effects, run.Highlight, run.ClickHyperlink, run.HoverHyperlink })
        {
            Assert.IsNull(none);
        }
    }

    [TestMethod]
    public void EveryParagraphDefault_IsThatOfTheSpec()
    {
        var deck = new TextDeck();
        EffectiveParagraphProperties paragraph = Add(deck.Slide).TextBody!.Paragraphs[0].GetEffective();

        Assert.AreEqual((0, Length.Zero, Length.Zero, Length.Zero), (paragraph.Level, paragraph.MarginLeft, paragraph.MarginRight, paragraph.Indent));
        Assert.AreEqual((TextAlignment.Left, FontAlignment.Auto, new Length(914_400)), (paragraph.Alignment, paragraph.FontAlignment, paragraph.DefaultTabSize));
        Assert.IsTrue(paragraph.EastAsianLineBreak && paragraph.HangingPunctuation && !paragraph.LatinLineBreak && !paragraph.RightToLeft);
        Assert.AreEqual(TextSpacing.FromPercent(Ratio.FromPercent(100)), paragraph.LineSpacing);
        Assert.AreEqual(TextSpacing.FromPoints(Length.Zero), paragraph.SpaceBefore);
        Assert.AreEqual(TextSpacing.FromPoints(Length.Zero), paragraph.SpaceAfter);
        Assert.AreEqual(0, paragraph.TabStops.Count);
        Assert.AreEqual((BulletKind.None, false), (paragraph.Bullet.Kind, paragraph.Bullet.IsVisible));
        Assert.IsTrue(paragraph.Bullet.ColorFollowsText && paragraph.Bullet.FontFollowsText);
    }

    [TestMethod]
    public void TheDefaultLanguage_ComesFromTheOptions()
    {
        using var presentation = Presentation.Create(new CreateOptions { Text = new TextOptions { DefaultLanguage = "de-AT" } });
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);

        EffectiveRunProperties run = RunOf(Add(slide)).GetEffective();

        Assert.AreEqual("de-AT", run.Language);
        Assert.AreEqual(SourceLevel.BuiltInDefault, run.Explain(RunProperty.Language).Source);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("en_US")]
    public void ABadDefaultLanguage_IsRefused(string language)
    {
        var text = new TextOptions { DefaultLanguage = language };
        Assert.ThrowsExactly<ArgumentException>(text.Validate);
        Assert.ThrowsExactly<ArgumentException>(new CreateOptions { Text = text }.Validate);
        Assert.ThrowsExactly<ArgumentException>(new LoadOptions { Text = text }.Validate);
    }

    [TestMethod]
    public void ASnapshot_IsCachedUntilTheDeckChanges()
    {
        var deck = new TextDeck();
        AutoShape shape = Add(deck.Slide);
        Run run = RunOf(shape);
        EffectiveRunProperties before = run.GetEffective();
        Assert.AreSame(before, run.GetEffective());

        shape.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Size = Points(30);

        Assert.AreEqual(Points(18), before.Size);
        Assert.AreEqual(Points(30), run.GetEffective().Size);
    }

    [TestMethod]
    public void EightThreads_ReadTheSameValues()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, _) = deck.AddPlaceholders();
        for (int i = 0; i < 200; i++)
        {
            Paragraph paragraph = shape.TextBody!.AddParagraph("p");
            paragraph.Level = i % 9;
            paragraph.Properties.Bullet = new Bullet.Character("-");
        }

        for (int level = 0; level < 9; level++)
        {
            RunProperties run = layout.TextBody!.ListStyle.GetOrCreateLevel(level).DefaultRunProperties;
            run.Size = Points(10 + level);
            SetFill(run, Solid("0" + level.ToString(CultureInfo.InvariantCulture) + "0000"));
        }

        Check(shape.TextBody!, 10);
        for (int level = 0; level < 9; level++)
        {
            layout.TextBody!.ListStyle.GetLevel(level)!.DefaultRunProperties.Size = Points(20 + level);
        }

        Check(shape.TextBody!, 20);
    }

    private static void Check(TextBody body, int firstSize)
    {
        var results = new List<(EffectiveRunProperties, EffectiveParagraphProperties)>[8];
        using var start = new Barrier(results.Length);
        var threads = new Thread[results.Length];
        for (int t = 0; t < threads.Length; t++)
        {
            int index = t;
            threads[t] = new Thread(() =>
            {
                var read = new List<(EffectiveRunProperties, EffectiveParagraphProperties)>();
                start.SignalAndWait();
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    read.Add((paragraph.Runs.First().GetEffective(), paragraph.GetEffective()));
                }

                results[index] = read;
            });
            threads[t].Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            int level = body.Paragraphs[i].Level;
            Assert.AreEqual(Points(firstSize + level), results[0][i].Item1.Size);
            Assert.AreEqual(Rgb((byte)level), ((SolidFill)results[0][i].Item1.Fill).Color);
        }

        for (int t = 1; t < results.Length; t++)
        {
            CollectionAssert.AreEqual(results[0], results[t]);
        }
    }
}
