// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>Replacing tags by values without losing formatting (T40.07.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-040")]
[Requirement("FR-ENH-050")]
[Requirement("FR-ENH-051")]
public sealed class TokenReplacerTests
{
    private static string Bound(string json, params (string Text, double Size)[] runs)
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddRuns(deck, runs);
        _ = BindingDecks.Bind(deck, json);
        return BindingDecks.RunsOf(box);
    }

    [TestMethod]
    public void TheValueTakesTheFormattingOfTheRunWhereTheTagStarts()
    {
        Assert.AreEqual("Dear Ada:10|, hi:30", Bound("""{ "name": "Ada" }""", ("Dear {", 10), ("{na", 20), ("me}}, hi", 30)));
    }

    [TestMethod]
    public void RunsThatHeldOnlyAPartOfATag_GoAway()
    {
        Assert.AreEqual("Ada:10", Bound("""{ "name": "Ada" }""", ("{", 10), ("{name", 20), ("}}", 30)));
    }

    [TestMethod]
    public void AdjacentTags_EachTakeTheirOwnRun()
    {
        Assert.AreEqual("1:10|2:20", Bound("""{ "a": 1, "b": 2 }""", ("{{a}}", 10), ("{{b}}", 20)));
    }

    [TestMethod]
    [DataRow("one\\ntwo")]
    [DataRow("one\\r\\ntwo")]
    [DataRow("one\\rtwo")]
    [DataRow("one\\u2028two")]
    [DataRow("one\\u2029two")]
    [DataRow("one\\u000btwo")]
    public void ALineBreakInAValue_IsALineBreakWithTheSameFormatting(string value)
    {
        Assert.AreEqual("a one:10|\\:10|two z:10|!:20", Bound("{ \"v\": \"" + value + "\" }", ("a {{v}} z", 10), ("!", 20)));
    }

    [TestMethod]
    public void LineBreaksAtTheEdges_MakeNoEmptyRuns()
    {
        Assert.AreEqual("\\:10|x:10|\\:10", Bound("""{ "v": "\nx\n" }""", ("{{v}}", 10)));
    }

    [TestMethod]
    public void SpacesOfAValue_Stay()
    {
        Assert.AreEqual("[  x  ]:10", Bound("""{ "v": "  x  " }""", ("[{{v}}]", 10)));
    }

    [TestMethod]
    public void CharactersThatXmlDoesNotAllow_AreReplaced()
    {
        Assert.AreEqual("a\uFFFDb\tc\U0001F600:10", Bound("""{ "v": "a\u0001b\tc\ud83d\ude00" }""", ("{{v}}", 10)));
    }

    [TestMethod]
    public void AnEmptyValue_RemovesTheRunAndKeepsTheParagraph()
    {
        Assert.AreEqual("a:20", Bound("""{ "v": "", "n": null }""", ("{{v}}{{n}}", 10), ("a", 20)));
        Assert.AreEqual(string.Empty, Bound("""{ "v": "" }""", ("{{v}}", 10)));
    }

    [TestMethod]
    public void AnEscapedTag_IsText()
    {
        Assert.AreEqual("{{v}} is 1:10", Bound("""{ "v": 1 }""", ("\\{{v}} is {{v}}", 10)));
    }

    [TestMethod]
    public void OtherParagraphsAndItems_StayTheSameObjects()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "Plain", "{{a}}");
        Paragraph plain = box.TextBody!.Paragraphs[0];
        Paragraph bound = box.TextBody.Paragraphs[1];
        InlineItem run = plain.Items[0];
        bound.InsertItem(0, new TextField(FieldType.SlideNumber));
        InlineItem field = bound.Items[0];
        InlineItem tag = bound.Items[1];

        _ = BindingDecks.Bind(deck, """{ "a": "x" }""");

        Assert.AreSame(plain, box.TextBody.Paragraphs[0]);
        Assert.AreSame(run, plain.Items[0]);
        Assert.AreSame(bound, box.TextBody.Paragraphs[1]);
        Assert.AreSame(field, bound.Items[0]);
        Assert.AreSame(tag, bound.Items[1]);
        Assert.AreEqual("Plain/#x", BindingDecks.TextOf(box));
    }
}
