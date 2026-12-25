// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;
/// <summary>The operations that insert, delete, move, split and join paragraphs (FR-TXT-425).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-425")]
public sealed class ParagraphOperationTests
{
    [TestMethod]
    [DataRow(null)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void Insert_SavesTheBytesOfTheTypedCall(int? index)
    {
        ApplyResult result = TextOps.Same(
            "{ \"ops\": [ { \"op\": \"insertParagraph\", \"target\": \"@B/text\", \"text\": \"New\"" + (index is null ? "" : FormattableString.Invariant($", \"index\": {index}")) + " } ] }",
            deck => TextOps.Body(deck).InsertParagraph(index ?? 3, "New"));

        Assert.AreEqual(TextOps.Json(FormattableString.Invariant($"@B/text/para:{index ?? 3}")), result.Operations[0].Created.Single().ToString());
    }

    [TestMethod]
    public void Insert_TakesTheFormatOfTheNamedParagraph()
    {
        Presentation deck = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""
            { "ops": [
              { "op": "insertParagraph", "target": "@B/text", "text": "a", "copyFormatFrom": 1 },
              { "op": "insertParagraph", "target": "@B/text", "text": "b", "copyFormatFrom": "none", "level": 3, "bullet": { "kind": "none" } },
              { "op": "insertParagraph", "target": "@B/text", "markdown": "- c\n- d", "index": 0, "copyFormatFrom": "next" }
            ] }
            """));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        TextBody body = TextOps.Body(deck);
        Assert.AreEqual("c|d|Revenue grew|Costs fell|Page 12|a|b", string.Join('|', body.Paragraphs.Select(AgentText.GetText)));
        Assert.AreEqual(1, body.Paragraphs[5].Properties.Level);
        Assert.AreEqual(3, body.Paragraphs[6].Properties.Level);
        Assert.AreEqual(new Bullet.None(), body.Paragraphs[6].Properties.Bullet);
        Assert.IsNull(body.Paragraphs[6].Properties(0).Size);
        Assert.HasCount(2, result.Operations[2].Created);
    }

    [TestMethod]
    public void MoveSplitAndMerge_SaveTheBytesOfTheTypedCalls()
    {
        _ = TextOps.Same("""{ "ops": [ { "op": "moveParagraph", "target": "@B/text/para:2", "toIndex": 0 } ] }""", static deck => TextOps.Body(deck).MoveParagraph(2, 0));
        _ = TextOps.Same("""{ "ops": [ { "op": "splitParagraph", "target": "@B/text/para:0@8..8" } ] }""", static deck => TextOps.Body(deck).Paragraphs[0].SplitAt(8));
        _ = TextOps.Same("""{ "ops": [ { "op": "mergeParagraphs", "target": "@B/text/para:0" } ] }""", static deck => TextOps.Body(deck).Paragraphs[0].MergeWithNext());
    }

    [TestMethod]
    public void Delete_UsesTheIndexesBeforeTheOperation()
    {
        ApplyResult result = TextOps.Same(
            """{ "ops": [ { "op": "deleteParagraph", "targets": [ "@B/text/para:0", "@B/text/para:1" ] } ] }""",
            static deck =>
            {
                TextOps.Body(deck).RemoveParagraphAt(0);
                TextOps.Body(deck).RemoveParagraphAt(0);
            });

        Assert.HasCount(2, result.Operations[0].Deleted);
        Assert.IsEmpty(result.Operations[0].Diagnostics);
    }

    [TestMethod]
    public void DeletingEveryParagraph_LeavesOneAndWarns()
    {
        ApplyResult result = TextOps.Same(
            """{ "ops": [ { "op": "deleteParagraph", "targets": [ "@B/text/para:0", "@B/text/para:1", "@B/text/para:2" ] } ] }""",
            static deck =>
            {
                for (int i = 0; i < 3; i++)
                {
                    TextOps.Body(deck).RemoveParagraphAt(0);
                }
            });

        Assert.AreEqual("PSA1113", result.Operations[0].Diagnostics.Single().Code);
    }

    [TestMethod]
    public void WrongRequests_SayWhatToDo()
    {
        _ = TextOps.Error("""{ "ops": [ { "op": "insertParagraph", "target": "@B/text" } ] }""", "PSA3805");
        _ = TextOps.Error("""{ "ops": [ { "op": "insertParagraph", "target": "@B/text", "text": "a\nb" } ] }""", "PSA1101");
        _ = TextOps.Error("""{ "ops": [ { "op": "insertParagraph", "target": "@B/text", "text": "a", "index": 4 } ] }""", "PSA3806", "/index");
        _ = TextOps.Error("""{ "ops": [ { "op": "insertParagraph", "target": "@B/text", "text": "a", "bullet": { "kind": "none", "char": "-" } } ] }""", "PSA1107", "/bullet/char");
        _ = TextOps.Error("""{ "ops": [ { "op": "deleteParagraph", "target": "@B/text/para:7" } ] }""", "PSA3803");
        _ = TextOps.Error("""{ "ops": [ { "op": "moveParagraph", "target": "@B/text/para:0", "toIndex": 3 } ] }""", "PSA3806", "/toIndex");
        OpError last = TextOps.Error("""{ "ops": [ { "op": "mergeParagraphs", "target": "@B/text/para:2" } ] }""", "PSA3806");
        StringAssert.Contains(last.Hint, "para:1", StringComparison.Ordinal);
        _ = TextOps.Error("""{ "ops": [ { "op": "splitParagraph", "target": "@B/text/para:2@6..6" } ] }""", "PSA1103");
        _ = TextOps.Error("""{ "ops": [ { "op": "splitParagraph", "target": "@B/text@3..3" } ] }""", "PSA3804");
    }
}
