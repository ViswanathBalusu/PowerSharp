// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Localization;

/// <summary>The text of <see cref="PseudoLocalizer"/> (T40.20.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-142")]
public sealed class PseudoLocalizerTests
{
    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    [TestMethod]
    [DataRow("Hello", 1.4, "[Ĥéļļö~~]")]
    [DataRow("Hello", 1.0, "[Ĥéļļö]")]
    [DataRow("Hello", 3.0, "[Ĥéļļö~~~~~~~~~~]")]
    [DataRow("aa aaaa", 2.0, "[åå~~ åååå~~~~~]")]
    [DataRow("Hello ", 1.5, "[Ĥéļļö~~~ ]")]
    [DataRow("né!", 2.0, "[ñé~~!~]")]
    public void Text_GetsAccentsPaddingAndBrackets(string text, double factor, string expected)
    {
        Assert.AreEqual(expected, PseudoLocalizer.Transform(text, factor));
    }

    [TestMethod]
    [DataRow(1.0)]
    [DataRow(1.1)]
    [DataRow(1.4)]
    [DataRow(2.35)]
    [DataRow(3.0)]
    public void Text_HasTheFactorTimesItsLength(double factor)
    {
        for (int length = 1; length <= 60; length++)
        {
            string text = string.Concat(Enumerable.Range(0, length).Select(static i => i % 6 == 5 && i < 55 ? ' ' : 'e'));
            int expected = (int)Math.Ceiling((decimal)length * (decimal)factor);

            Assert.AreEqual(expected + 2, PseudoLocalizer.Transform(text, factor).Length, "Length " + length.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void EveryLetter_HasALookAlikeOfItsOwn()
    {
        string mapped = PseudoLocalizer.Transform(Letters, 1)[1..^1];

        Assert.AreEqual(Letters.Length, mapped.Length);
        Assert.HasCount(Letters.Length, mapped.Distinct().ToArray());
        for (int i = 0; i < Letters.Length; i++)
        {
            Assert.IsGreaterThan('\u007F', mapped[i]);
            Assert.AreEqual(char.IsUpper(Letters[i]), char.IsUpper(mapped[i]), Letters[i].ToString());

            // Those that are letters with a mark have the letter below it.
            char bare = mapped[i].ToString().Normalize(NormalizationForm.FormD)[0];
            Assert.IsTrue(bare == Letters[i] || bare == mapped[i] || Letters[i] is 'Q' or 'q', mapped[i].ToString());
        }
    }

    [TestMethod]
    [DataRow("Dear {{customer.name}}, hello", "{{customer.name}}")]
    [DataRow("Page {0} of {1:N2}", "{0}|{1:N2}")]
    [DataRow("Total {2,-8:C}", "{2,-8:C}")]
    [DataRow("{{#each items}}Item{{/each}}", "{{#each items}}|{{/each}}")]
    public void Tokens_StayAsTheyAre(string text, string tokens)
    {
        string result = PseudoLocalizer.Transform(text);

        Assert.IsTrue(tokens.Split('|').All(result.Contains), result);
        Assert.DoesNotContain("{~", result);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("2026")]
    [DataRow("{{title}}")]
    [DataRow("{0} – {1}")]
    public void WhatHasNoText_IsNotChanged(string text)
    {
        Assert.AreEqual(text, PseudoLocalizer.Transform(text));
    }

    [TestMethod]
    [DataRow("{abc}", "[{åƀç~}~]")]
    [DataRow("{{open", "[{{öþéñ~~~]")]
    [DataRow("a {0", "[å {0~~]")]
    public void BracesThatAreNoToken_AreText(string text, string expected)
    {
        Assert.AreEqual(expected, PseudoLocalizer.Transform(text));
    }

    [TestMethod]
    public void CharactersOutsideTheBasicPlane_AreNotCut()
    {
        string result = PseudoLocalizer.Transform("𠀀𠀁", 2);

        Assert.AreEqual("𠀀𠀁~~", result[1..^1]);
    }

    [TestMethod]
    [DataRow(0.99)]
    [DataRow(3.01)]
    [DataRow(double.NaN)]
    public void AFactorOutOfRange_IsRefused(double factor)
    {
        using var presentation = Presentation.Create();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PseudoLocalizer.Transform("a", factor));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PseudoLocalizer.Apply(presentation, factor));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PseudoLocalizer.CreateCopy(presentation, factor));
    }

    // The brackets stand around the paragraph, each run gets its own padding, and a token that the formatting cuts is still one.
    [TestMethod]
    public void AParagraph_KeepsItsRunsFieldsAndBreaks()
    {
        using Presentation presentation = Deck(out AutoShape shape);
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        paragraph.Text = "Hello";
        paragraph.Runs.Single().Properties.Bold = true;
        _ = paragraph.AppendRun(" {{na", new RunProperties { Italic = true });
        _ = paragraph.AppendRun("me}} ");
        _ = paragraph.AppendLineBreak();
        TextField field = paragraph.AppendField(FieldType.SlideNumber);
        field.CachedText = "one";
        _ = paragraph.AppendRun("World");

        Assert.AreEqual(1, PseudoLocalizer.Apply(presentation));

        CollectionAssert.AreEqual((string[])["[Ĥéļļö~~", " {{na", "me}} ", "Ŵöŕļð~~]"], paragraph.Runs.Select(static run => run.Text).ToArray());
        Assert.IsTrue(paragraph.Runs.First().Properties.Bold);
        Assert.IsTrue(paragraph.Runs.ElementAt(1).Properties.Italic);
        Assert.IsInstanceOfType<LineBreak>(paragraph.Items[3]);
        Assert.AreEqual("one", ((TextField)paragraph.Items[4]).CachedText);
    }

    [TestMethod]
    public void ACopy_HasTheRefsOfTheDeck_AndTheDeckStays()
    {
        using Presentation presentation = Deck(out AutoShape shape);
        shape.TextBody!.SetText("One\nTwo");
        Table table = presentation.Slides[0].Shapes.Shapes.AddTable(1, 2, new Rect2D(Length.FromPoints(10), Length.FromPoints(200), Length.FromPoints(300), Length.FromPoints(60)));
        table[0, 1].EnsureTextBody().SetText("Cell");
        long version = presentation.Version;

        using Presentation first = PseudoLocalizer.CreateCopy(presentation);
        using Presentation second = PseudoLocalizer.CreateCopy(presentation);

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual("One\nTwo", AgentText.GetText(shape.TextBody!));
        AutoShape copied = first.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(item => item.Id == shape.Id);
        Assert.AreEqual(presentation.Slides[0].Id, first.Slides[0].Id);
        Assert.AreEqual("[Öñé~~]\n[Ţŵö~~]", AgentText.GetText(copied.TextBody!));
        Assert.AreEqual("[Çéļļ~~]", first.Slides[0].Shapes.Shapes.OfType<Table>().Single()[0, 1].TextBody!.GetPlainText());
        Assert.AreEqual(AgentText.GetText(copied.TextBody!), AgentText.GetText(second.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(item => item.Id == shape.Id).TextBody!));
    }

    private static Presentation Deck(out AutoShape shape)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        shape = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(200), Length.FromPoints(50)), "Text");
        return presentation;
    }
}
