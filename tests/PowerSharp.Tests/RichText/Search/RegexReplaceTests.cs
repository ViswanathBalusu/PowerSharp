// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Equations;
using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[Requirement("FR-TXT-298")]
public sealed class RegexReplaceTests
{
    private const string Field = "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:t>7</a:t></a:fld>";

    private static readonly TextSearchOptions s_regex = new() { UseRegex = true };

    [TestMethod]
    [DataRow("$2 $1", "b a")]
    [DataRow("${first}!", "a!")]
    [DataRow("<$0>", "<a-b>")]
    [DataRow("$$1", "$1")]
    public void SubstitutionsAreExpanded(string replacement, string expected)
    {
        using Presentation deck = LoadDeck(P(R("a-b")));

        _ = deck.ReplaceText(@"(?<first>\w)-(\w)", replacement, s_regex);

        // Named groups are numbered after the unnamed ones.
        Assert.AreEqual(replacement == "$2 $1" ? "a b" : expected, BodyOf(deck).Paragraphs[0].Text);
    }

    [TestMethod]
    public void MatchesThatTouchAFieldAreSkipped()
    {
        using Presentation deck = LoadDeck(P(R("p. "), Field, R(" p. 7")));
        var options = new TextSearchOptions { IncludeFields = true };

        TextReplaceResult result = deck.ReplaceText("p. 7", "page", options);

        Assert.AreEqual((1, SkipReason.SpansField), (result.Replaced, result.Skipped.Single().Reason));
        Assert.AreEqual("p. 7 page", BodyOf(deck).Paragraphs[0].Text);
        Assert.AreEqual("slide:256/shape:2/text@0..4", result.Skipped[0].Match.Range.ToString());
    }

    [TestMethod]
    public void MathAndPreservedItemsAreSkippedByTheirReason()
    {
        using Presentation deck = LoadDeck(P(R("ab")));
        Paragraph paragraph = BodyOf(deck).Paragraphs[0];
        paragraph.InsertItem(1, new PreservedInline(Payload("urn:example:inline", "<x:marker xmlns:x=\"urn:example:inline\"/>", "marker", "x")));
        paragraph.AppendRun("cd");
        paragraph.InsertItem(paragraph.Items.Count, new MathItem(Payload("http://schemas.microsoft.com/office/drawing/2010/main", "<a14:m><m:oMath/></a14:m>", "m", "a14")));
        paragraph.AppendRun("e");

        TextReplaceResult result = deck.ReplaceText("b.c|d.e", "x", s_regex);

        CollectionAssert.AreEqual(new[] { SkipReason.SpansPreserved, SkipReason.SpansMath }, result.Skipped.Select(static skipped => skipped.Reason).ToArray());
        Assert.AreEqual(0, result.Replaced);
    }

    private static PreservedPayload Payload(string space, string xml, string name, string prefix)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), space, name, xml, prefix: prefix);
    }
}
