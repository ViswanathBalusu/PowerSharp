// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Bullets and numbers at the start of paragraphs.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-315")]
public sealed class BulletDetectorTests
{
    [TestMethod]
    [DataRow("\u2022")]
    [DataRow("\u25E6")]
    [DataRow("\u25AA")]
    [DataRow("\u2713")]
    [DataRow("-", DisplayName = "a dash with a wide gap")]
    [DataRow("\u2013", DisplayName = "an en dash with a wide gap")]
    public void ABullet_IsAFormat(string bullet)
    {
        using TextPage page = List((0, bullet, "first item"), (0, bullet, "second item"));

        TextParagraph[] paragraphs = [.. page.Blocks().Single().Paragraphs];

        Assert.AreEqual("first item|second item", Texts(paragraphs));
        Assert.IsTrue(paragraphs.All(paragraph => paragraph is { Level: 0, Margin: 20, Indent: -20 } && paragraph.Marker?.Character == bullet));
    }

    [TestMethod]
    [DataRow("1.", "2.", AutoNumberScheme.ArabicPeriod, 1)]
    [DataRow("1)", "2)", AutoNumberScheme.ArabicParenR, 1)]
    [DataRow("(1)", "(2)", AutoNumberScheme.ArabicParenBoth, 1)]
    [DataRow("7.", "8.", AutoNumberScheme.ArabicPeriod, 7)]
    [DataRow("a.", "b.", AutoNumberScheme.AlphaLcPeriod, 1)]
    [DataRow("C)", "D)", AutoNumberScheme.AlphaUcParenR, 3)]
    [DataRow("(h)", "(i)", AutoNumberScheme.AlphaLcParenBoth, 8)]
    [DataRow("i.", "ii.", AutoNumberScheme.RomanLcPeriod, 1)]
    [DataRow("IV.", "V.", AutoNumberScheme.RomanUcPeriod, 4)]
    [DataRow("ix)", "x)", AutoNumberScheme.RomanLcParenR, 9)]
    public void ANumber_IsAFormat(string first, string second, AutoNumberScheme scheme, int start)
    {
        using TextPage page = List((0, first, "first item"), (0, second, "second item"));

        TextParagraph[] paragraphs = [.. page.Blocks().Single().Paragraphs];

        Assert.AreEqual("first item|second item", Texts(paragraphs));
        Assert.IsTrue(paragraphs.All(paragraph => paragraph.Marker is { Character: null } marker && marker.Scheme == scheme && marker.StartAt == start));
    }

    [TestMethod]
    [DataRow("2019. was a year", "and more")]
    [DataRow("A. Smith wrote", "this book")]
    [DataRow("etc. is no number", "at all")]
    [DataRow("- he said", "and left")]
    [DataRow("mix) no", "number")]
    [DataRow("o say can you", "see")]
    public void OtherText_StaysText(string first, string second)
    {
        using TextPage page = new TextPage().Lines(50, 100, 10, 12, first, second);

        Assert.IsTrue(page.Blocks().SelectMany(static block => block.Paragraphs).All(static paragraph => paragraph.Marker is null));
    }

    [TestMethod]
    public void NestedItems_HaveLevels()
    {
        using TextPage page = List((0, "1.", "one"), (20, "a.", "one a"), (20, "b.", "one b"), (40, "\u2022", "deep"), (0, "2.", "two"), (20, "a.", "two a"), (20, "b.", "two b"));

        TextParagraph[] paragraphs = [.. page.Blocks().Single().Paragraphs];

        Assert.AreEqual("0 1 1 2 0 1 1", string.Join(' ', paragraphs.Select(static paragraph => paragraph.Level)));
        Assert.AreEqual("1 1 1 0 1 1 1", string.Join(' ', paragraphs.Select(static paragraph => paragraph.Marker!.StartAt)));
        Assert.AreEqual("20 40 40 60 20 40 40", string.Join(' ', paragraphs.Select(static paragraph => paragraph.Margin)));
    }

    [TestMethod]
    public void AnItemOfTwoLines_IsOneParagraph()
    {
        using TextPage page = new TextPage()
            .Text(50, 100, 10, "\u2022").Text(70, 100, 10, "an item whose text goes on")
            .Text(70, 112, 10, "in a second line under it,")
            .Text(50, 124, 10, "\u2022").Text(70, 124, 10, "and another item");

        TextParagraph[] paragraphs = [.. page.Blocks().Single().Paragraphs];

        Assert.AreEqual("an item whose text goes on in a second line under it,|and another item", Texts(paragraphs));
        Assert.AreEqual((20.0, -20.0), (paragraphs[0].Margin, paragraphs[0].Indent));
    }

    [TestMethod]
    public void AListAfterText_CountsOn()
    {
        using TextPage page = List((0, "1.", "one"), (0, "2.", "two")).Text(50, 124, 10, "Something in between.").Text(50, 136, 10, "3.").Text(70, 136, 10, "three").Text(50, 148, 10, "4.").Text(70, 148, 10, "four");

        Assert.AreEqual("1 1  3 3", string.Join(' ', page.Blocks().Single().Paragraphs.Select(static paragraph => paragraph.Marker?.StartAt)));
    }

    [TestMethod]
    public void ACharacterOfASymbolFont_KeepsItsFont()
    {
        using TextPage page = new TextPage().Font("W", "Wingdings").Text(50, 100, 10, "\uF0A7", "W").Text(70, 100, 10, "an item");

        ListMarker marker = page.Blocks().Single().Paragraphs.Single().Marker!;

        Assert.AreEqual("\u00A7", marker.Character);
        Assert.AreEqual("Wingdings", marker.Glyph.Mark.Font.Names.Family);
    }

    [TestMethod]
    public void WithoutDetection_TheTextStays()
    {
        using TextPage page = List((0, "\u2022", "first"), (0, "\u2022", "second"));

        Assert.AreEqual("\u2022 first|\u2022 second", Texts(page.Blocks(detectBullets: false).Single().Paragraphs));
    }

    private static TextPage List(params (double Indent, string Marker, string Text)[] items)
    {
        var page = new TextPage();
        for (int i = 0; i < items.Length; i++)
        {
            _ = page.Text(50 + items[i].Indent, 100 + (12 * i), 10, items[i].Marker).Text(70 + items[i].Indent, 100 + (12 * i), 10, items[i].Text);
        }

        return page;
    }

    private static string Texts(IEnumerable<TextParagraph> paragraphs)
    {
        var attributes = new RunAttributes(null);
        return string.Join('|', paragraphs.Select(paragraph => string.Concat(attributes.CreateRuns(paragraph).Select(static run => run.Text))));
    }
}
