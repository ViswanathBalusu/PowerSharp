// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Tests.RichText.Effective;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Numbering;

[TestClass]
[Requirement("FR-TXT-067")]
public sealed class NumberingSequencerTests
{
    private const AutoNumberScheme Period = AutoNumberScheme.ArabicPeriod;

    [TestMethod]
    public void FlatList_CountsFromTheStartNumber()
    {
        AssertNumbers([5, 6, 7], Item(0, start: 5), Item(0, start: 5), Item(0, start: 5));
    }

    [TestMethod]
    public void NestedLevels_AndReturnToTheOuterLevel()
    {
        AssertNumbers([1, 1, 2, 2, 1], Item(0), Item(1), Item(1), Item(0), Item(1));
    }

    [TestMethod]
    public void SchemeAndStartChanges_BeginNewSequences()
    {
        AssertNumbers(
            [1, 2, 1, 1, 5, 6, 1],
            Item(0),
            Item(0),
            Item(0, AutoNumberScheme.ArabicParenR),
            Item(0),
            Item(0, start: 5),
            Item(0, start: 5),
            Item(0));
    }

    [TestMethod]
    public void VisibleParagraphsWithoutNumber_BreakTheirLevelAndDeeper()
    {
        AssertNumbers(
            [1, null, 1, null, 2, 1, null, 1],
            Item(0),
            Text(0),
            Item(0),
            Text(1),
            Item(0),
            Item(1),
            new Spec(0, new Bullet.Character("*"), "x"),
            Item(1));
    }

    [TestMethod]
    public void EmptyNumberedParagraphs_TakeNoNumber()
    {
        AssertNumbers([1, null, null, 2], Item(0), Item(0, text: ""), Item(0, text: ""), Item(0));
    }

    [TestMethod]
    public void EmptyNumberedParagraph_WithAnotherSchemeOrStart_RestartsItsLevel()
    {
        AssertNumbers([1, 2, null, 1], Item(0), Item(0), Item(0, AutoNumberScheme.ArabicParenR, text: ""), Item(0));
        AssertNumbers([1, 2, null, 1], Item(0), Item(0), Item(0, start: 5, text: ""), Item(0));
    }

    [TestMethod]
    public void EmptyNumberedParagraph_EndsTheDeeperSequences()
    {
        AssertNumbers([1, 1, 2, null, 1, 2], Item(0), Item(1), Item(1), Item(0, text: ""), Item(1), Item(0));
        AssertNumbers([1, 2, null, 3], Item(0), Item(0), Item(1, text: ""), Item(0));
    }

    [TestMethod]
    public void EmptyParagraphWithoutNumber_BreaksItsLevelAndDeeper()
    {
        AssertNumbers([1, null, 1], Item(0), Text(0, ""), Item(0));
        AssertNumbers([1, null, 2], Item(0), Text(1, ""), Item(0));
        AssertNumbers([1, 1, null, 1, 1], Item(0), Item(1), Text(0, ""), Item(1), Item(0));
    }

    [TestMethod]
    public void EffectiveBullet_HasTheNumberAndTheLabel()
    {
        TextBody body = Body(Item(0, AutoNumberScheme.RomanLcParenR, 3), Item(0, AutoNumberScheme.RomanLcParenR, 3), Text(0));

        EffectiveBullet bullet = body.Paragraphs[1].GetEffectiveBullet();

        Assert.AreEqual((4, "iv)"), (bullet.Number, bullet.Label));
        Assert.AreSame(bullet, body.Paragraphs[1].GetEffectiveBullet());
        Assert.AreEqual("iv)", body.Paragraphs[1].GetEffective().Bullet.Label);
        Assert.IsNull(body.Paragraphs[2].GetEffectiveBullet().Number);
    }

    [TestMethod]
    public void Numbers_FollowAChangeOfThePresentation()
    {
        TextBody body = Body(Item(0), Item(0));
        Assert.AreEqual(2, NumberingSequencer.GetNumber(body.Paragraphs[1]));

        body.Paragraphs[0].Properties.Bullet = new Bullet.AutoNumber(Period, 4);

        Assert.AreEqual(1, NumberingSequencer.GetNumber(body.Paragraphs[1]));
        Assert.AreEqual("4.", body.Paragraphs[0].GetEffectiveBullet().Label);
    }

    [TestMethod]
    public void ParagraphWithoutBodyOrNumber_HasNone()
    {
        Assert.IsNull(NumberingSequencer.GetNumber(new Paragraph()));
        Assert.IsNull(Body(Text(0)).Paragraphs[0].GetEffectiveBullet().Label);
    }

    private static Spec Item(int level, AutoNumberScheme scheme = Period, int start = 1, string text = "x")
    {
        return new Spec(level, new Bullet.AutoNumber(scheme, start), text);
    }

    private static Spec Text(int level, string text = "x")
    {
        return new Spec(level, new Bullet.None(), text);
    }

    private static TextBody Body(params Spec[] specs)
    {
        var deck = new TextDeck();
        TextBody body = TextDeck.Add(deck.Slide).TextBody!;
        body.Paragraphs[0].RemoveItemAt(0);
        for (int i = 0; i < specs.Length; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.InsertParagraph(i, new Paragraph());
            paragraph.Level = specs[i].Level;
            paragraph.Properties.Bullet = specs[i].Bullet;
            if (specs[i].Text.Length > 0)
            {
                paragraph.AppendRun(specs[i].Text);
            }
        }

        return body;
    }

    private static void AssertNumbers(int?[] expected, params Spec[] specs)
    {
        TextBody body = Body(specs);
        CollectionAssert.AreEqual(expected, body.Paragraphs.Select(NumberingSequencer.GetNumber).ToArray());
    }

    private sealed record Spec(int Level, Bullet Bullet, string Text);
}
