// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>Typographic signs (T11.22.02). The marks of the languages are the delimiters of Unicode CLDR 49.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-249")]
public sealed class TypographyFixerTests
{
    private static readonly TypographyOptions s_all = new() { Quotes = true, Dashes = true, Ellipsis = true, FrenchSpacing = true };

    [TestMethod]
    [DataRow("en-US", "\"Don't say 'never'\", she said.", "\u201CDon\u2019t say \u2018never\u2019\u201D, she said.")]
    [DataRow("en-US", "the dogs' bowl, '90s rock and 'tis", "the dogs\u2019 bowl, \u201990s rock and \u2019tis")]
    [DataRow("en-US", "A 6\" pipe, 5'10\" tall", "A 6\" pipe, 5'10\" tall")]
    [DataRow("en-US", "(\"quoted\") and \"\" -- \"a 5\"", "(\u201Cquoted\u201D) and \u201C\u201D \u2013 \u201Ca 5\u201D")]
    [DataRow("en-US", "1990--1995, wait... a---b ....", "1990\u20131995, wait\u2026 a---b ....")]
    [DataRow("en-US", "run --help, a --> b, <!-- c", "run --help, a --> b, <!-- c")]
    [DataRow("en-US", "Really? Yes: 10:30!", "Really? Yes: 10:30!")]
    [DataRow("de-DE", "\"Das ist 'gut'\", sagt sie.", "\u201EDas ist \u201Agut\u2018\u201C, sagt sie.")]
    [DataRow("de-CH", "Er sagt: \"Ja!\"", "Er sagt: \u201EJa!\u201C")]
    [DataRow("fr-FR", "\"Bonjour\", dit-il ; l'ami : \u00E7a va ?", "\u00AB\u202FBonjour\u202F\u00BB, dit-il\u202F; l\u2019ami\u202F: \u00E7a va\u202F?")]
    [DataRow("fr-FR", "Quoi?! \u00C0 10:30 sur https://example.com/?a=1 :-)", "Quoi\u202F?! \u00C0 10:30 sur https://example.com/?a=1 :-)")]
    [DataRow("fr-FR", "Oui\u00A0! Non\u202F!", "Oui\u202F! Non\u202F!")]
    [DataRow("fr-CH", "\"Le mot 'oui'\"", "\u00AB\u202FLe mot \u2039\u202Foui\u202F\u203A\u202F\u00BB")]
    [DataRow("sv-SE", "\"Hej\"", "\u201DHej\u201D")]
    [DataRow("pl-PL", "\"Tak\"", "\u201ETak\u201D")]
    [DataRow("ja-JP", "\u5F7C\u306F\"\u306F\u3044\"\u3068", "\u5F7C\u306F\u300C\u306F\u3044\u300D\u3068")]
    [DataRow("zh-TW", "\"\u597D\"", "\u300C\u597D\u300D")]
    [DataRow("zh-CN", "\"\u597D\"", "\u201C\u597D\u201D")]
    [DataRow("pt-PT", "\"Sim\"", "\u00ABSim\u00BB")]
    [DataRow("pt-BR", "\"Sim\"", "\u201CSim\u201D")]
    public void Text_GetsTheSignsOfItsLanguage(string language, string text, string expected)
    {
        using Presentation deck = Deck(out TextBody body, language, text);

        TypographyResult result = body.ApplyTypography(s_all);

        Assert.AreEqual(expected, body.Paragraphs[0].Text);
        Assert.AreEqual(text != expected, result.Changes.Count > 0);
        foreach (TypographyChange change in result.Changes)
        {
            Assert.AreEqual(change.After, expected.Substring(change.Offset, change.After.Length));
        }

        // What was corrected is left alone afterwards.
        Assert.IsEmpty(body.ApplyTypography(s_all).Changes);
        Assert.AreEqual(expected, body.Paragraphs[0].Text);
    }

    [TestMethod]
    public void OnlyTheAskedCategories_Change()
    {
        const string Text = "\"L'an\" -- oui... non !";
        foreach ((TypographyOptions options, string expected, TypographyCategory[] categories) in new (TypographyOptions, string, TypographyCategory[])[]
        {
            (TypographyOptions.Default, Text, []),
            (new() { Quotes = true }, "\u00ABL\u2019an\u00BB -- oui... non !", [TypographyCategory.Quote, TypographyCategory.Apostrophe, TypographyCategory.Quote]),
            (new() { Dashes = true }, "\"L'an\" \u2013 oui... non !", [TypographyCategory.Dash]),
            (new() { Ellipsis = true }, "\"L'an\" -- oui\u2026 non !", [TypographyCategory.Ellipsis]),
            (new() { FrenchSpacing = true }, "\"L'an\" -- oui... non\u202F!", [TypographyCategory.FrenchSpacing]),
        })
        {
            using Presentation deck = Deck(out TextBody body, "fr-FR", Text);

            TypographyResult result = body.ApplyTypography(options);

            Assert.AreEqual(expected, body.Paragraphs[0].Text);
            CollectionAssert.AreEqual(categories, result.Changes.Select(static change => change.Category).ToArray());
        }
    }

    [TestMethod]
    public void AQuotationOverRuns_KeepsTheFormats()
    {
        using Presentation deck = Deck(out TextBody body, "en-US", "He said \"");
        Paragraph paragraph = body.Paragraphs[0];
        paragraph.AppendRun("yes").Properties.Bold = true;
        paragraph.AppendRun("\" twice").Properties.Language = "en-US";

        TypographyResult result = deck.ApplyTypography(new TypographyOptions { Quotes = true });

        Assert.AreEqual("He said \u201C|yes|\u201D twice", string.Join("|", paragraph.Items.Cast<Run>().Select(static run => run.Text)));
        Assert.IsTrue(((Run)paragraph.Items[1]).Properties.Bold);
        CollectionAssert.AreEqual(new[] { (8, "\"", "\u201C"), (12, "\"", "\u201D") }, result.Changes.Select(static change => (change.Offset, change.Before, change.After)).ToArray());
    }

    [TestMethod]
    public void Fields_StayAsTheyAre()
    {
        using Presentation deck = Deck(out TextBody body, "en-US", "Page ");
        TextField field = body.Paragraphs[0].AppendField(FieldType.SlideNumber);
        field.CachedText = "\"1\"...";

        Assert.IsEmpty(body.ApplyTypography(s_all).Changes);
        Assert.AreEqual("\"1\"...", field.CachedText);
    }

    [TestMethod]
    public void ManySigns_TakeLinearTime()
    {
        using Presentation deck = Deck(out TextBody body, "fr-FR", string.Concat(Enumerable.Repeat("'a \"b -- c... !", 20_000)));

        Assert.IsGreaterThan(20_000, body.ApplyTypography(s_all).Changes.Count);
    }

    private static Presentation Deck(out TextBody body, string language, string text)
    {
        var deck = Presentation.Create();
        AutoShape box = deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddTextBox(default, text);
        body = box.TextBody!;
        ((Run)body.Paragraphs[0].Items[0]).Properties.Language = language;
        return deck;
    }
}
