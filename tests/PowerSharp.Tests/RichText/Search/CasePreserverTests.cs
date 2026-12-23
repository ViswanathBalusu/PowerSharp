// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[Requirement("FR-TXT-248")]
public sealed class CasePreserverTests
{
    [TestMethod]
    [DataRow("OLD NAME", "new name", "NEW NAME")]
    [DataRow("old name", "New Name", "new name")]
    [DataRow("Old name", "new name", "New name")]
    [DataRow("Old Name", "new name", "New Name")]
    [DataRow("oLd", "new", "new")]
    [DataRow("iPhone", "Device", "Device")]
    [DataRow("12", "New", "New")]
    public void TheCaseOfTheMatchIsFollowed(string match, string replacement, string expected)
    {
        Assert.AreEqual(expected, CasePreserver.Apply(match, replacement));
    }

    [TestMethod]
    public void ReplaceTextFollowsTheCaseOnlyWhenAsked()
    {
        using Presentation deck = LoadDeck(P(R("Cat CAT cat")));

        _ = deck.ReplaceText("cat", "dog", replaceOptions: new ReplaceOptions { PreserveCase = true });

        Assert.AreEqual("Dog DOG dog", BodyOf(deck).Paragraphs[0].Text);
    }
}
