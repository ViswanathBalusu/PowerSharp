// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Text;

namespace PowerSharp.Tests.Agent.Operations.Fonts;

/// <summary>The operation <c>replaceFont</c> (T12.19.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-452")]
[Requirement("FR-LYT-395")]
public sealed class ReplaceFontOperationTests
{
    private const string Set = """{ "op": "formatText", "target": "@B/text/para:0", "normalize": false, "format": { "font": "Old One" } }, { "op": "formatText", "target": "@B/text/para:1", "normalize": false, "format": { "font": "Old One" } }""";

    [TestMethod]
    public void WholeDeck_MatchesTheTypedCall()
    {
        _ = TextOps.Same(
            "{ \"ops\": [ " + Set + """, { "op": "replaceFont", "from": "old one", "to": "New One" } ] }""",
            static deck =>
            {
                Name(deck, "Old One");
                Assert.IsGreaterThan(0, deck.Fonts.ReplaceFont("Old One", "New One"));
            });
    }

    [TestMethod]
    public void AScope_LeavesTheRest()
    {
        Presentation deck = TextOps.Deck();
        Name(deck, "Old One");

        ApplyResult result = Apply(deck, """{ "op": "replaceFont", "from": "Old One", "to": "New One", "target": "@B/text/para:1" }""");

        Assert.AreEqual("Old One, New One", string.Join(", ", TextOps.Body(deck).Paragraphs.Take(2).Select(static p => p.Items.OfType<Run>().First().Properties.Latin!.Typeface)));
        Assert.HasCount(1, result.Operations[0].Changed);
        Assert.IsEmpty(result.Operations[0].Diagnostics);
    }

    [TestMethod]
    public void OtherSlots_AreNotWritten()
    {
        Presentation deck = TextOps.Deck();
        Name(deck, "Old One");

        ApplyResult result = Apply(deck, """{ "op": "replaceFont", "from": "Old One", "to": "New One", "slots": [ "eastAsian", "symbol" ] }""");

        Assert.AreEqual("Old One", TextOps.Body(deck).Paragraphs[0].Items.OfType<Run>().First().Properties.Latin!.Typeface);
        Assert.AreEqual("PSA1204", result.Operations[0].Diagnostics.Single().Code);
    }

    [TestMethod]
    public void TheTheme_IsWrittenOnlyWhenAsked()
    {
        Presentation deck = TextOps.Deck();
        string theme = deck.Masters[0].Theme.Fonts.Minor.Latin.Typeface;
        string operation = "{ \"op\": \"replaceFont\", \"from\": \"" + theme + "\", \"to\": \"New One\"";

        _ = Apply(deck, operation + " }");
        Assert.AreEqual(theme, deck.Masters[0].Theme.Fonts.Minor.Latin.Typeface);

        ApplyResult result = Apply(deck, operation + ", \"includeTheme\": true }");
        Assert.AreEqual("New One", deck.Masters[0].Theme.Fonts.Minor.Latin.Typeface);
        Assert.IsTrue(result.Operations[0].Changed.Any(static reference => reference.ToString().StartsWith("master:", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void LockedText_IsRefused()
    {
        Presentation deck = TextOps.Deck();
        TextOps.Body(deck, "L").Paragraphs[0].Items.OfType<Run>().First().Properties.Latin = new TextFont("Old One");

        ApplyResult refused = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "replaceFont", "from": "Old One", "to": "New One" } ] }"""));
        Assert.AreEqual("PSA0905", refused.Errors.Single().Code);

        _ = Apply(deck, """{ "op": "replaceFont", "from": "Old One", "to": "New One", "overrideLocks": true }""");
        Assert.AreEqual("New One", TextOps.Body(deck, "L").Paragraphs[0].Items.OfType<Run>().First().Properties.Latin!.Typeface);
    }

    private static void Name(Presentation deck, string typeface)
    {
        foreach (Paragraph paragraph in TextOps.Body(deck).Paragraphs.Take(2))
        {
            paragraph.GetRange(0, PowerSharp.RichText.AgentText.GetLength(paragraph)).ApplyRunFormat(new RunFormatPatch { Latin = new TextFont(typeface) });
        }
    }

    private static ApplyResult Apply(Presentation deck, string operation)
    {
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ " + operation + " ] }"));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        return result;
    }
}
