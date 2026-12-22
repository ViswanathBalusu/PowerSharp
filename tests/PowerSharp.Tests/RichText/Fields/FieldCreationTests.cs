// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText.Fields;

/// <summary>T11.05.04: creating fields (spec 11 FR-TXT-011, FR-TXT-170 and FR-TXT-171).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-011")]
[Requirement("FR-TXT-170")]
[Requirement("FR-TXT-171")]
public sealed class FieldCreationTests
{
    [TestMethod]
    public void AppendField_CopiesTheFormatInFront_AndShowsTheSlideNumber()
    {
        using Presentation deck = LoadDeck(P(R("p. ", "b=\"1\"")));

        TextField field = BodyOf(deck).Paragraphs[0].AppendField(FieldType.SlideNumber);

        Assert.AreEqual("1", field.CachedText);
        Assert.IsTrue(field.Properties.Bold);
        Assert.AreNotEqual(Guid.Empty, field.Id);
        Assert.AreEqual("p. 1", AgentText.GetText(BodyOf(deck)));
    }

    [TestMethod]
    public void TwoDecksWithTheSameSeed_GiveTheSameIds_AndAreOneChange()
    {
        using Presentation first = LoadDeck(P(R("a")));
        using Presentation second = LoadDeck(P(R("a")));
        long version = first.Version;

        TextField one = BodyOf(first).Paragraphs[0].AppendField(FieldType.SlideNumber);
        TextField two = BodyOf(second).GetRange(1, 0).InsertField(FieldType.SlideNumber);

        Assert.AreEqual(version + 1, first.Version);
        Assert.AreEqual(one.Id, two.Id);
    }

    [TestMethod]
    public void InsertField_InsideARun_SplitsIt()
    {
        TextBody body = Read(P(R("abcd", "i=\"1\"")));

        TextField field = body.GetRange(2, 0).InsertField(new FieldType("custom"));

        Assert.AreEqual(string.Empty, field.CachedText);
        Assert.IsTrue(field.Properties.Italic);
        Assert.AreSame(field, body.Paragraphs[0].Items[1]);
        Assert.AreEqual("abcd", AgentText.GetText(body));
        Assert.HasCount(3, body.Paragraphs[0].Items);
    }

    [TestMethod]
    public void InsertField_OverARange_ReplacesItWithItsFormat()
    {
        using Presentation deck = LoadDeck(P(R("a "), R("XX", "b=\"1\""), R(" b")));

        TextField field = BodyOf(deck).GetRange(2, 2).InsertField(FieldType.SlideNumber);

        Assert.IsTrue(field.Properties.Bold);
        Assert.AreEqual("a 1 b", AgentText.GetText(BodyOf(deck)));
        using Presentation saved = SaveAndLoad(deck);
        Assert.AreEqual("a 1 b", AgentText.GetText(BodyOf(saved)));
    }

    [TestMethod]
    public void AFieldIsAtomic()
    {
        using Presentation deck = LoadDeck(P(R("ab")));
        TextBody body = BodyOf(deck);
        TextField field = body.Paragraphs[0].AppendField(FieldType.SlideNumber);
        field.CachedText = "123";

        _ = Assert.ThrowsExactly<ArgumentException>(() => body.GetRange(3, 0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => body.Paragraphs[0].GetRange(0, 4));
        _ = Assert.ThrowsExactly<ArgumentException>(() => body.Paragraphs[0].SplitAt(4));
    }
}
