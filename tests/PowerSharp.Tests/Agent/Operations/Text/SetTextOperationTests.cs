// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.RichText;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;
/// <summary>The operation <c>setText</c> (FR-TXT-420).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-420")]
public sealed class SetTextOperationTests
{
    [TestMethod]
    [DataRow("""{ "ops": [ { "op": "setText", "target": "@B", "text": "One\nTwo\u000blines" } ] }""", TextSetMode.KeepFormatting)]
    [DataRow("""{ "ops": [ { "op": "setText", "target": "@B/text", "text": "One\nTwo\u000blines", "keepFormatting": false } ] }""", TextSetMode.ClearFormatting)]
    public void Text_SavesTheBytesOfSetText(string json, TextSetMode mode)
    {
        ApplyResult result = TextOps.Same(json, deck => TextOps.Body(deck).SetText("One\nTwo\vlines", mode));

        Assert.HasCount(1, result.Operations[0].Changed);
    }

    [TestMethod]
    public void Markdown_SavesTheBytesOfSetMarkdown()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "setText", "target": "@B", "markdown": "Intro **bold**\n\n- one\n  - two\n1. three" } ] }""",
            static deck => TextOps.Body(deck).SetMarkdown("Intro **bold**\n\n- one\n  - two\n1. three"));
    }

    [TestMethod]
    public void AShapeWithoutText_GetsABody()
    {
        _ = TextOps.Same("""{ "ops": [ { "op": "setText", "target": "@E", "text": "New" } ] }""", static deck => ((AutoShape)TextOps.ShapeOf(deck, "E")).EnsureTextBody().SetText("New"));
    }

    [TestMethod]
    public void OneParagraph_IsReplacedInPlace()
    {
        _ = TextOps.Same("""{ "ops": [ { "op": "setText", "target": "@B/text/para:1", "text": "Costs rose" } ] }""", static deck => TextOps.Body(deck).Paragraphs[1].Text = "Costs rose");
    }

    [TestMethod]
    public void OneParagraph_BecomesSeveral()
    {
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(TextOps.Deck(), TextOps.Json("""{ "ops": [ { "op": "setText", "target": "@B/text/para:0", "text": "A\nB" } ] }"""));

        Assert.AreEqual(TextOps.Json("@B/text/para:1"), result.Operations[0].Created.Single().ToString());
    }

    [TestMethod]
    public void Paragraphs_SetLevelBulletAlignmentAndRuns()
    {
        Presentation deck = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""
            { "ops": [ { "op": "setText", "target": "@B", "paragraphs": [
              { "text": "Head", "alignment": "right" },
              { "runs": [ { "text": "red", "color": "#FF0000", "bold": false }, { "text": " link", "link": { "url": "https://example.com/" } } ], "level": 2, "bullet": { "kind": "number", "startAt": 3 } }
            ] } ] }
            """));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        TextBody body = TextOps.Body(deck);
        Assert.HasCount(2, body.Paragraphs);
        Assert.AreEqual(TextAlignment.Right, body.Paragraphs[0].Properties.Alignment);
        Assert.AreEqual(Length.FromPoints(24), body.Paragraphs[0].Properties(0).Size);
        Assert.IsTrue(body.Paragraphs[0].Properties(0).Bold!.Value);
        Paragraph second = body.Paragraphs[1];
        Assert.AreEqual(2, second.Properties.Level);
        Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3), second.Properties.Bullet);
        Assert.AreEqual(Length.FromPoints(18), second.Properties(0).Size);
        Assert.IsFalse(second.Properties(0).Bold!.Value);
        Assert.IsNotNull(second.Properties(0).Fill);
        Assert.IsNotNull(second.Properties(1).ClickHyperlink);
        Assert.AreEqual("red link", AgentText.GetText(second));
    }

    [TestMethod]
    public void ATypedOperation_IsTheJsonOne()
    {
        var operation = new SetTextOperation
        {
            Target = TextOps.Json("@B"),
            Paragraphs =
            [
                new TextParagraphJson { Text = "Head" },
                new TextParagraphJson { Runs = [new TextRunJson { Text = "Go", Link = new TextLinkJson { Action = "nextSlide" } }], Bullet = new BulletJson { Kind = BulletKindJson.Number } },
            ],
        };
        Presentation typed = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.Apply(typed, [operation]);
        Presentation json = TextOps.Deck();
        _ = TextOps.Kit.Engine.ApplyJson(json, TextOps.Json("""
            { "ops": [ { "op": "setText", "target": "@B", "paragraphs": [ { "text": "Head" }, { "runs": [ { "text": "Go", "link": { "action": "nextSlide" } } ], "bullet": { "kind": "number" } } ] } ] }
            """));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        CollectionAssert.AreEqual(Formats.Pptx.Objects.ObjectDecks.Save(json), Formats.Pptx.Objects.ObjectDecks.Save(typed));
    }

    [TestMethod]
    public void ACell_TakesText()
    {
        (Presentation deck, PowerSharp.Tables.Table table) = Tables.TableOps.Deck();
        string cell = ElementRef.Of(table).ToString() + "/cell:r1c1";
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"setText\", \"target\": \"" + cell + "\", \"text\": \"42\" } ] }");

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual("42", AgentText.GetText(table[1, 1].TextBody!));
    }

    [TestMethod]
    public void WrongRequests_SayWhatToDo()
    {
        _ = TextOps.Error("""{ "ops": [ { "op": "setText", "target": "@B" } ] }""", "PSA3805", "/text");
        _ = TextOps.Error("""{ "ops": [ { "op": "setText", "target": "@B", "text": "a", "markdown": "b" } ] }""", "PSA3805", "/text");
        _ = TextOps.Error("""{ "ops": [ { "op": "setText", "target": "@B", "text": "a\u0001b" } ] }""", "PSA1101", "/text");
        _ = TextOps.Error("""{ "ops": [ { "op": "setText", "target": "@S", "text": "a" } ] }""", "PSA3804", "/target");
        _ = TextOps.Error("""{ "ops": [ { "op": "setText", "target": "@B/text@0..3", "text": "a" } ] }""", "PSA3804", "/target");
        _ = TextOps.Error("""{ "ops": [ { "op": "setText", "target": "@B", "text": "a", "expectText": "Profit" } ] }""", "PSA3802", "/expectText");
        _ = TextOps.Error("""{ "ops": [ { "op": "setText", "target": "@B", "paragraphs": [ { "text": "a", "level": 9 } ] } ] }""", "PSA3806", "/level");
        OpError locked = TextOps.Error("""{ "ops": [ { "op": "setText", "target": "@L", "text": "a" } ] }""", "PSA0905");
        StringAssert.Contains(locked.Hint, "overrideLocks", StringComparison.Ordinal);
    }

    [TestMethod]
    public void OverrideLocks_ChangesALockedText()
    {
        _ = TextOps.Same("""{ "ops": [ { "op": "setText", "target": "@L", "text": "a", "overrideLocks": true } ] }""", static deck => TextOps.Body(deck, "L").SetText("a"));
    }
}
