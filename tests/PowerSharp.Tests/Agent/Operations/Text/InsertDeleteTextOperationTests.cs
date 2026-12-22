// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;
/// <summary>The operations <c>insertText</c> and <c>deleteText</c> (FR-TXT-421).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-421")]
public sealed class InsertDeleteTextOperationTests
{
    [TestMethod]
    [DataRow("para:0@7..7", " (net)", 0, 7)]
    [DataRow("para:1@10..10", " again", 1, 10)]
    public void InsertText_SavesTheBytesOfTheTypedCall(string place, string text, int paragraph, int offset)
    {
        ApplyResult result = TextOps.Same(
            "{ \"ops\": [ { \"op\": \"insertText\", \"target\": \"@B/text/" + place + "\", \"text\": \"" + text + "\" } ] }",
            deck => TextOps.Body(deck).Paragraphs[paragraph].GetRange(offset, 0).SetText(text));

        StringAssert.EndsWith(result.Operations[0].Changed[^1].ToString(), FormattableString.Invariant($"para:{paragraph}@{offset}..{offset + 6}"), StringComparison.Ordinal);
    }

    [TestMethod]
    public void InsertText_FormatsWhatItInserts()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "insertText", "target": "@B/text@12..12", "text": "!", "format": { "size": 30, "font": "Arial" } } ] }""",
            static deck =>
            {
                TextOps.Body(deck).GetRange(12, 0).SetText("!");
                TextOps.Body(deck).GetRange(12, 1).ApplyRunFormat(new RunFormatPatch { Size = Length.FromPoints(30), Latin = new TextFont("Arial") });
            });
    }

    [TestMethod]
    [DataRow("@B/text/para:0@0..8", 0, 8)]
    [DataRow("@B/text@5..16", 5, 11)]
    public void DeleteText_SavesTheBytesOfTheTypedCall(string target, int start, int length)
    {
        _ = TextOps.Same("{ \"ops\": [ { \"op\": \"deleteText\", \"target\": \"" + target + "\" } ] }", deck => TextOps.Body(deck).GetRange(start, length).Delete());
    }

    [TestMethod]
    public void WrongOffsets_GetTheRangeAndTheText()
    {
        OpError outside = TextOps.Error("""{ "ops": [ { "op": "insertText", "target": "@B/text/para:1@99..99", "text": "a" } ] }""", "PSA1102", "/target");
        Assert.AreEqual("0..10", outside.Expected.Single());
        Assert.AreEqual("Costs fell", outside.Found);

        OpError split = TextOps.Error("""{ "ops": [ { "op": "deleteText", "target": "@B/text/para:2@0..6" } ] }""", "PSA1103", "/target");
        Assert.AreEqual("5 7", string.Join(' ', split.Expected));

        _ = TextOps.Error("""{ "ops": [ { "op": "insertText", "target": "@B/text/para:1", "text": "a" } ] }""", "PSA1102");
        _ = TextOps.Error("""{ "ops": [ { "op": "deleteText", "target": "@B/text/para:1" } ] }""", "PSA1102");
        _ = TextOps.Error("""{ "ops": [ { "op": "deleteText", "target": "@B/text/para:1@2..2" } ] }""", "PSA1102");
        _ = TextOps.Error("""{ "ops": [ { "op": "deleteText", "target": "@B/text/para:1@0..5", "expectText": "Sales" } ] }""", "PSA3802");
        _ = TextOps.Error("""{ "ops": [ { "op": "insertText", "target": "@B/text/para:1@0..0", "text": "" } ] }""", "PSA3806");
    }
}
