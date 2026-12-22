// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Tests.RichText.Effective;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

[TestClass]
[Requirement("FR-TXT-321")]
[Requirement("FR-TXT-322")]
public sealed class PlainTextTests
{
    [TestMethod]
    public void Defaults_JoinParagraphsAndBreaksWithNewLines()
    {
        Assert.AreEqual("one\ntwo\n3\n", Sample().GetPlainText());
    }

    [TestMethod]
    public void Separators_AreTheOptionValues()
    {
        Assert.AreEqual("one|two+3|", Sample().GetPlainText(new PlainTextOptions { ParagraphSeparator = "|", LineBreak = "+" }));
    }

    [TestMethod]
    public void Bullets_AreLabelsAfterTwoSpacesPerLevel()
    {
        TextBody body = TextDeck.Add(new TextDeck().Slide, text: "one").TextBody!;
        body.Paragraphs[0].Properties.Bullet = new Bullet.Character("*");
        Paragraph second = body.AddParagraph("two");
        second.Level = 1;
        second.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanLcParenR, 4);
        Paragraph third = body.AddParagraph("three");
        third.Level = 1;
        Paragraph fourth = body.AddParagraph();
        fourth.Level = 2;
        Paragraph fifth = body.AddParagraph("five");
        fifth.Level = 0;
        fifth.Properties.Bullet = new Bullet.None();

        Assert.AreEqual(
            "* one\n  iv) two\n  v) three\n    \nfive",
            body.GetPlainText(new PlainTextOptions { IncludeBullets = true }));
        Assert.AreEqual("one\ntwo\nthree\n\nfive", body.GetPlainText());
    }

    [TestMethod]
    public void Math_IsLinearOrLeftOut()
    {
        TextBody body = TextDeck.Add(new TextDeck().Slide, text: "a ").TextBody!;
        var content = new MathZone();
        content.Add(new MathRun("x"));
        body.Paragraphs[0].InsertItem(1, MathItem.FromContent(content));

        Assert.AreEqual("a " + MathPlainText.GetPlainText(content), body.GetPlainText());
        Assert.AreEqual("a ", body.GetPlainText(new PlainTextOptions { Math = MathTextMode.None }));
        Assert.ThrowsExactly<InvalidOperationException>(() => body.GetPlainText(new PlainTextOptions { Math = MathTextMode.Latex }));
    }

    [TestMethod]
    public void EvaluatedFields_AreNotAvailableYet()
    {
        var options = new PlainTextOptions { Fields = FieldTextMode.Evaluated };

        Assert.ThrowsExactly<InvalidOperationException>(() => Sample().GetPlainText(options));
    }

    [TestMethod]
    public void InvalidOptions_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new PlainTextOptions { LineBreak = null! }.Validate());
        Assert.ThrowsExactly<ArgumentException>(() => new PlainTextOptions { Fields = (FieldTextMode)9 }.Validate());
        Assert.ThrowsExactly<ArgumentException>(() => new PlainTextOptions { Math = (MathTextMode)9 }.Validate());
    }

    private static TextBody Sample()
    {
        TextBody body = TextDeck.Add(new TextDeck().Slide, text: "one").TextBody!;
        Paragraph second = body.AddParagraph("two");
        second.AppendLineBreak();
        second.AppendField(FieldType.SlideNumber).CachedText = "3";
        body.AddParagraph();
        return body;
    }
}
