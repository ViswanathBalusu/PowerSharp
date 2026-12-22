// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tests.RichText.Effective;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

[TestClass]
[Requirement("FR-TXT-071")]
public sealed class DefaultIndentTests
{
    [TestMethod]
    [DataRow(0, 228_600L)]
    [DataRow(2, 1_143_000L)]
    public void BulletedParagraph_GetsTheHangingIndentOfItsLevel(int level, long margin)
    {
        Paragraph paragraph = Bulleted(level);

        paragraph.ApplyDefaultIndents();

        Assert.AreEqual(new Length(margin), paragraph.Properties.MarginLeft);
        Assert.AreEqual(new Length(-228_600), paragraph.Properties.Indent);
    }

    [TestMethod]
    public void ParagraphWithoutBullet_IsLeftAlone()
    {
        Paragraph paragraph = TextDeck.Add(new TextDeck().Slide).TextBody!.Paragraphs[0];
        paragraph.Properties.Bullet = new Bullet.None();

        paragraph.ApplyDefaultIndents();

        Assert.IsNull(paragraph.Properties.MarginLeft);
        Assert.IsNull(paragraph.Properties.Indent);
    }

    [TestMethod]
    public void ValueDeclaredInTheChain_IsNotOverridden()
    {
        Paragraph paragraph = Bulleted(0);
        paragraph.Body!.ListStyle.GetOrCreateLevel(0).MarginLeft = new Length(100);

        paragraph.ApplyDefaultIndents();

        Assert.IsNull(paragraph.Properties.MarginLeft);
        Assert.AreEqual(new Length(-228_600), paragraph.Properties.Indent);
    }

    private static Paragraph Bulleted(int level)
    {
        Paragraph paragraph = TextDeck.Add(new TextDeck().Slide).TextBody!.Paragraphs[0];
        paragraph.Level = level;
        paragraph.Properties.Bullet = new Bullet.Character("*");
        return paragraph;
    }
}
