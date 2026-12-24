// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideSelectionTests
{
    [TestMethod]
    [Requirement("FR-LOW-022")]
    [DataRow("1-3,5,8-", "1 2 3 5 8 9 10", "1-3,5,8-")]
    [DataRow(" 5 , 1 - 2 ", "1 2 5", "5,1-2")]
    [DataRow("3,3,2-3", "2 3", "3,3,2-3")]
    [DataRow("10-", "10", "10-")]
    [DataRow("4-4", "4", "4")]
    public void Parse_TakesListsAndOpenRanges_InTheOrderOfTheDeck(string text, string positions, string canonical)
    {
        var selection = SlideSelection.Parse(text);

        Assert.AreEqual(positions, string.Join(' ', selection.Resolve(10)));
        Assert.AreEqual(canonical, selection.ToString());
        Assert.AreEqual(selection, SlideSelection.Parse(canonical));
    }

    [TestMethod]
    [Requirement("FR-LOW-022")]
    [DataRow("")]
    [DataRow(",")]
    [DataRow("1,")]
    [DataRow("0")]
    [DataRow("-3")]
    [DataRow("3-1")]
    [DataRow("1-2-3")]
    [DataRow("a")]
    [DataRow("99999999999")]
    public void Parse_RefusesOtherText(string text)
    {
        _ = Assert.ThrowsExactly<FormatException>(() => SlideSelection.Parse(text));
    }

    [TestMethod]
    [Requirement("FR-LOW-022")]
    [DataRow("4")]
    [DataRow("2-4")]
    [DataRow("4-")]
    public void ASlideOutsideTheDeck_IsRefused(string text)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SlideSelection.Parse(text).Resolve(3));
    }

    [TestMethod]
    [Requirement("FR-LOW-022")]
    public void TheOtherWaysToMakeOne()
    {
        Assert.IsTrue(default(SlideSelection).IsAll);
        Assert.AreEqual("1 2 3", string.Join(' ', SlideSelection.All.Resolve(3)));
        Assert.AreEqual("1 3", string.Join(' ', SlideSelection.Numbers(3, 1).Resolve(3)));
        Assert.AreEqual(SlideSelection.Parse("2-"), SlideSelection.Range(2, null));
        Assert.AreEqual(SlideSelection.Numbers(2), SlideSelection.Range(2, 2));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => SlideSelection.Numbers());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => SlideSelection.Numbers(0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => SlideSelection.Range(2, 1));
    }
}
