// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.RichText;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;

[TestClass]
[Requirement("FR-TXT-434")]
public sealed class FormattingMaintenanceOperationTests
{
    [TestMethod]
    public void CopyFormatMatchesTheTypedCall()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "copyFormat", "source": "@B/text/para:0@0..7", "targets": [ "@B/text/para:1@0..5" ] } ] }""",
            static deck =>
            {
                TextBody body = TextOps.Body(deck);
                body.Paragraphs[1].GetRange(0, 5).CopyFormatFrom(body.Paragraphs[0].GetRange(0, 7));
            });
    }

    [TestMethod]
    public void CopyFormatWithIncludeParagraph_AlsoCopiesTheParagraphProperties()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "copyFormat", "source": "@B/text/para:0@0..7", "targets": [ "@B/text/para:1@0..5" ], "includeParagraph": true } ] }""",
            static deck =>
            {
                TextBody body = TextOps.Body(deck);
                body.Paragraphs[1].GetRange(0, 5).CopyFormatFrom(body.Paragraphs[0].GetRange(0, 7), includeParagraph: true);
                Assert.AreEqual(TextAlignment.Center, body.Paragraphs[1].Properties.Alignment);
            });
    }

    [TestMethod]
    public void MaterializeFormattingMatchesTheTypedCall()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "materializeFormatting", "target": "@B" } ] }""",
            static deck => TextOps.Body(deck).Materialize());
    }

    [TestMethod]
    public void RemoveRedundantFormattingMatchesTheTypedCall()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "removeRedundantFormatting", "target": "@B" } ] }""",
            static deck => Assert.IsGreaterThan(0, TextOps.ShapeOf(deck, "B").RemoveRedundantFormatting()));
    }

    [TestMethod]
    [Requirement("FR-TXT-436")]
    [DataRow("@B/text", 0, -1, DisplayName = "text")]
    [DataRow("@B/text/para:0", 0, 12, DisplayName = "paragraph")]
    [DataRow("@B/text/para:0/run:1", 8, 4, DisplayName = "run")]
    [DataRow("@B/text/para:0@2..9", 2, 7, DisplayName = "range of a paragraph")]
    [DataRow("@B/text@2..16", 2, 14, DisplayName = "range over two paragraphs")]
    public void SetHyperlinkOnText_MatchesTheTypedCall(string target, int start, int length)
    {
        const string Url = "https://example.com/";
        _ = TextOps.Same(
            "{ \"ops\": [ { \"op\": \"setHyperlink\", \"target\": \"" + target + "\", \"event\": \"click\", \"link\": { \"url\": \"" + Url + "\" } } ] }",
            deck =>
            {
                TextBody body = TextOps.Body(deck);
                body.GetRange(start, length < 0 ? AgentText.GetText(body).Length : length).SetHyperlink(Hyperlink.ToUrl(Url));
            });
    }

    [TestMethod]
    [Requirement("FR-TXT-436")]
    public void SetHyperlinkOnARange_SplitsTheRuns_AndNullRemovesIt()
    {
        Presentation deck = TextOps.Deck();
        const string Target = "\"op\": \"setHyperlink\", \"target\": \"@B/text/para:0@2..9\", \"event\": \"click\"";

        _ = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ { " + Target + ", \"link\": { \"action\": \"nextSlide\" } } ] }"));

        Run[] runs = [.. TextOps.Body(deck).Paragraphs[0].Items.OfType<Run>()];
        Assert.AreEqual("Re|venue |g|rew", string.Join('|', runs.Select(static run => run.Text)));
        CollectionAssert.AreEqual(new[] { null, Hyperlink.NextSlide, Hyperlink.NextSlide, null }, runs.Select(static run => run.Properties.ClickHyperlink).ToArray());
        Assert.IsTrue(runs[0].Properties.Bold);
        Assert.IsTrue(runs[1].Properties.Bold, "A split run keeps its formatting.");
        Assert.IsTrue(runs[2].Properties.Italic);

        _ = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ { " + Target + ", \"link\": null } ] }"));

        Assert.IsTrue(TextOps.Body(deck).Paragraphs[0].Items.OfType<Run>().All(static run => run.Properties.ClickHyperlink is null));
    }
}
