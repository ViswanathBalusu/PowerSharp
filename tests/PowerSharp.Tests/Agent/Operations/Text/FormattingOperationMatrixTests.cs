// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations.Text;

/// <summary>
/// Every formatting operation against the same checks (TR-TXT-014): it applies, its dry run says the same and changes nothing, a later error in the
/// batch rolls it back, and each of its validation errors has a code, a place and a hint.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TXT-014")]
public sealed class FormattingOperationMatrixTests
{
    private const string Invalid = """{ "op": "setLanguage", "target": "@B", "language": "no tag" }""";

    private static readonly Dictionary<string, (string Valid, (string Json, string Code)[] Errors)> s_matrix = new(StringComparer.Ordinal)
    {
        ["setParagraphFormat"] = (
            """{ "op": "setParagraphFormat", "target": "@B", "format": { "alignment": "right", "tabStops": [ { "position": "1in" } ] } }""",
            [
                ("""{ "op": "setParagraphFormat", "target": "@B/text/para:9", "format": { "level": 1 } }""", "PSA3803"),
                ("""{ "op": "setParagraphFormat", "target": "@S", "format": { "level": 1 } }""", "PSA3804"),
                ("""{ "op": "setParagraphFormat", "target": "@B/text@0..3", "format": { "level": 1 } }""", "PSA3804"),
                ("""{ "op": "setParagraphFormat", "target": "@B", "format": { } }""", "PSA3805"),
                ("""{ "op": "setParagraphFormat", "target": "@B", "format": { "level": 9 } }""", "PSA3806"),
                ("""{ "op": "setParagraphFormat", "target": "@B", "format": { "level": 1 }, "expectText": "Other" }""", "PSA3802"),
                ("""{ "op": "setParagraphFormat", "target": "@L", "format": { "level": 1 } }""", "PSA0905"),
                ("{ \"op\": \"setParagraphFormat\", \"target\": \"@B\", \"format\": { \"tabStops\": [ " + string.Join(", ", Enumerable.Repeat("{ \"position\": 1 }", 33)) + " ] } }", "PSA1108"),
            ]),
        ["setBullets"] = (
            """{ "op": "setBullets", "targets": [ "@B/text/para:0", "@B/text/para:1" ], "bullet": { "kind": "number" } }""",
            [
                ("""{ "op": "setBullets", "target": "@B/text/para:9", "bullet": { "kind": "none" } }""", "PSA3803"),
                ("""{ "op": "setBullets", "target": "@B", "bullet": { "kind": "none", "char": "-" } }""", "PSA1107"),
                ("""{ "op": "setBullets", "target": "@B", "bullet": { "kind": "number", "startAt": 0 } }""", "PSA3806"),
                ("""{ "op": "setBullets", "target": "@L", "bullet": { "kind": "none" } }""", "PSA0905"),
                ("""{ "op": "setBullets", "target": "@B", "targets": [ "@B" ], "bullet": { "kind": "none" } }""", "PSA3805"),
            ]),
        ["setTextBodyFormat"] = (
            """{ "op": "setTextBodyFormat", "target": "@E", "anchor": "center", "columns": 2 }""",
            [
                ("""{ "op": "setTextBodyFormat", "target": "@S", "columns": 2 }""", "PSA3804"),
                ("""{ "op": "setTextBodyFormat", "target": "@B" }""", "PSA3805"),
                ("""{ "op": "setTextBodyFormat", "target": "@B", "columns": 17 }""", "PSA3806"),
                ("""{ "op": "setTextBodyFormat", "target": "@L", "columns": 2 }""", "PSA0905"),
            ]),
        ["setAutofit"] = (
            """{ "op": "setAutofit", "target": "@B/text", "mode": "normal", "fontScale": 70 }""",
            [
                ("""{ "op": "setAutofit", "target": "@S", "mode": "none" }""", "PSA3804"),
                ("""{ "op": "setAutofit", "target": "@B", "mode": "none", "lineSpacingReduction": 10 }""", "PSA3805"),
                ("""{ "op": "setAutofit", "target": "@B", "mode": "normal", "fontScale": 101 }""", "PSA3806"),
                ("""{ "op": "setAutofit", "target": "@L", "mode": "none" }""", "PSA0905"),
            ]),
        ["formatText"] = (
            """{ "op": "formatText", "target": "@B/text/para:0@0..7", "format": { "italic": true, "superscript": true } }""",
            [
                ("""{ "op": "formatText", "target": "@B/text/para:9", "format": { "bold": true } }""", "PSA3803"),
                ("""{ "op": "formatText", "target": "@S", "format": { "bold": true } }""", "PSA3804"),
                ("""{ "op": "formatText", "target": "@B/text", "format": { } }""", "PSA3805"),
                ("""{ "op": "formatText", "target": "@B/text", "format": { "superscript": true, "baseline": 10 } }""", "PSA3805"),
                ("""{ "op": "formatText", "target": "@B/text", "format": { "size": 0.5 } }""", "PSA3806"),
                ("""{ "op": "formatText", "target": "@B/text@0..999", "format": { "bold": true } }""", "PSA1102"),
                ("""{ "op": "formatText", "target": "@B/text/para:2@0..6", "format": { "bold": true } }""", "PSA1103"),
                ("""{ "op": "formatText", "target": "@B/text", "format": { "language": "no tag" } }""", "PSA1106"),
                ("""{ "op": "formatText", "target": "@B/text", "format": { "bold": true }, "expectText": "Other" }""", "PSA3802"),
                ("""{ "op": "formatText", "target": "@L/text", "format": { "bold": true } }""", "PSA0905"),
            ]),
        ["copyFormat"] = (
            """{ "op": "copyFormat", "source": "@B/text/para:0@0..3", "targets": [ "@B/text/para:1@0..5" ] }""",
            [
                ("""{ "op": "copyFormat", "source": "@B/text/para:0@0..0", "targets": [ "@B/text/para:1@0..5" ] }""", "PSA1102"),
                ("""{ "op": "copyFormat", "source": "@B/text/para:0@0..3", "targets": [ "@B/text/para:1@0..999" ] }""", "PSA1102"),
                ("""{ "op": "copyFormat", "source": "@B/text/para:0@0..3", "targets": [ "@L/text@0..3" ] }""", "PSA0905"),
            ]),
        ["materializeFormatting"] = (
            """{ "op": "materializeFormatting", "target": "@B" }""",
            [
                ("""{ "op": "materializeFormatting", "target": "@B/text/para:9" }""", "PSA3803"),
                ("""{ "op": "materializeFormatting", "target": "@B/text@0..3" }""", "PSA3804"),
                ("""{ "op": "materializeFormatting", "target": "@L" }""", "PSA0905"),
            ]),
        ["removeRedundantFormatting"] = (
            """{ "op": "removeRedundantFormatting", "target": "@B" }""",
            [
                ("""{ "op": "removeRedundantFormatting", "target": "@B/text/para:9" }""", "PSA3803"),
                ("""{ "op": "removeRedundantFormatting", "target": "@L" }""", "PSA0905"),
            ]),
        ["setHyperlink"] = (
            """{ "op": "setHyperlink", "target": "@B/text/para:0@2..9", "event": "click", "link": { "url": "https://example.com/" } }""",
            [
                ("""{ "op": "setHyperlink", "target": "@B/text/para:9", "event": "click", "link": null }""", "PSA3803"),
                ("""{ "op": "setHyperlink", "target": "@S", "event": "click", "link": null }""", "PSA3804"),
                ("""{ "op": "setHyperlink", "target": "@B/text@0..999", "event": "click", "link": null }""", "PSA1102"),
                ("""{ "op": "setHyperlink", "target": "@B/text/para:2@0..6", "event": "click", "link": null }""", "PSA1103"),
                ("""{ "op": "setHyperlink", "target": "@B/text/para:0", "event": "click", "link": { "url": "javascript:x()" } }""", "PSA0723"),
                ("""{ "op": "setHyperlink", "target": "@B/text/para:0", "event": "click", "link": { "slide": "slide:999" } }""", "PSA0724"),
                ("""{ "op": "setHyperlink", "target": "@B/text/para:0", "event": "click", "link": { "action": "macro" } }""", "PSA0725"),
            ]),
        ["setLanguage"] = (
            """{ "op": "setLanguage", "target": "@B/text/para:0", "language": "de-DE" }""",
            [
                (Invalid, "PSA1106"),
                ("""{ "op": "setLanguage", "target": "@B" }""", "PSA3805"),
                ("""{ "op": "setLanguage", "target": "@B/text@0..999", "language": "de-DE" }""", "PSA1102"),
                ("""{ "op": "setLanguage", "target": "@B/text/para:2@0..6", "language": "de-DE" }""", "PSA1103"),
                ("""{ "op": "setLanguage", "target": "@L", "language": "de-DE" }""", "PSA0905"),
            ]),
        ["setTextStyle"] = (
            """{ "op": "setTextStyle", "target": "@M", "style": "body", "level": 1, "run": { "size": 22 } }""",
            [
                ("""{ "op": "setTextStyle", "target": "@M", "style": "default", "level": 1, "run": { "size": 22 } }""", "PSA1109"),
                ("""{ "op": "setTextStyle", "target": "@M", "style": "body", "level": 1 }""", "PSA3805"),
                ("""{ "op": "setTextStyle", "target": "@M", "style": "body", "level": 1, "run": { "size": 0.5 } }""", "PSA3806"),
                ("""{ "op": "setTextStyle", "target": "@M", "style": "body", "level": 1, "run": { "language": "no tag" } }""", "PSA1106"),
                ("""{ "op": "setTextStyle", "target": "@S", "level": 1, "run": { "size": 22 } }""", "PSA3804"),
            ]),
    };

    public static IEnumerable<object[]> Names => s_matrix.Keys.Select(static name => new object[] { name });

    public static IEnumerable<object[]> Errors => s_matrix.SelectMany(static pair => pair.Value.Errors.Select(static error => new object[] { error.Json, error.Code }));

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Applies_AndItsDryRunSaysTheSame(string name)
    {
        IReadOnlyList<DeckOperation> operations = Read(s_matrix[name].Valid);

        // A dry run marks the parts it touched as changed, so the decks are compared by what they save, with those parts marked already.
        _ = TextOps.Kit.WithSnapshot(static deck => Convert.ToBase64String(ObjectDecks.Save(deck))).DryRunEqualsRealRun(static () => TextOps.Touch(TextOps.Deck()), [.. operations]);
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void ALaterError_RollsItBack(string name)
    {
        Presentation deck = TextOps.Deck();
        long version = deck.Version;
        ApplyResult result = TextOps.Kit.Engine.Apply(deck, Read(s_matrix[name].Valid + ", " + Invalid));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA1106", result.Errors.Single().Code);
        Assert.AreEqual(version, deck.Version);

        // A rollback marks the slide as changed, so both decks are marked before their slides are compared.
        Assert.AreEqual(
            ObjectDecks.Text(ObjectDecks.Save(TextOps.Touch(TextOps.Deck())), ObjectDecks.Slide1),
            ObjectDecks.Text(ObjectDecks.Save(TextOps.Touch(deck)), ObjectDecks.Slide1));
    }

    [TestMethod]
    [DynamicData(nameof(Errors))]
    public void EachValidationError_HasACodeAPlaceAndAHint(string json, string code)
    {
        OpError error = TextOps.Error("{ \"ops\": [ " + json + " ] }", code);

        StringAssert.StartsWith(error.JsonPointer, "/ops/0", StringComparison.Ordinal);
    }

    private static IReadOnlyList<DeckOperation> Read(string operations)
    {
        return TextOps.Read("{ \"ops\": [ " + operations + " ] }");
    }
}
