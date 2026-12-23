// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Tests.Formats.Pptx.Objects;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;

[TestClass]
[Requirement("FR-TXT-430")]
public sealed class SearchOperationMatrixTests
{
    private const string Invalid = """{ "op": "setLanguage", "target": "@B", "language": "not a tag" }""";

    private static readonly Dictionary<string, (string Valid, (string Json, string Code)[] Errors)> s_matrix = new(StringComparer.Ordinal)
    {
        ["replaceText"] = (
            """{ "op": "replaceText", "target": "@B", "find": "grew", "replace": "rose" }""",
            [
                ("""{ "op": "replaceText", "target": "@B", "find": "(", "replace": "x", "regex": true }""", "PSA1104"),
                ("""{ "op": "replaceText", "target": "@B", "find": "e", "replace": "x", "maxReplacements": 1 }""", "PSA1111"),
                ("""{ "op": "replaceText", "target": "@B", "find": "e", "replace": "\u0001" }""", "PSA1101"),
                ("""{ "op": "replaceText", "target": "@B", "find": "e", "replace": "x", "scopes": [ "pages" ] }""", "PSA3806"),
                ("""{ "op": "replaceText", "target": "@B", "find": "e", "replace": "x", "maxReplacements": 0 }""", "PSA3806"),
                ("""{ "op": "replaceText", "target": "@B/text/para:9", "find": "e", "replace": "x" }""", "PSA3803"),
                ("""{ "op": "replaceText", "target": "@L", "find": "Locked", "replace": "x" }""", "PSA0905"),
            ]),
        ["highlightText"] = (
            """{ "op": "highlightText", "target": "@B", "find": "grew", "color": "#FFFF00" }""",
            [
                ("""{ "op": "highlightText", "target": "@B", "find": "(", "regex": true }""", "PSA1104"),
                ("""{ "op": "highlightText", "target": "@L", "find": "Locked" }""", "PSA0905"),
            ]),
        ["normalizeRuns"] = (
            """{ "op": "normalizeRuns", "target": "@B", "ignore": [ "language", "noProof" ] }""",
            [
                ("""{ "op": "normalizeRuns", "target": "@B", "ignore": [ "colour" ] }""", "PSA3806"),
                ("""{ "op": "normalizeRuns", "target": "@L" }""", "PSA0905"),
            ]),
    };

    public static IEnumerable<object[]> Names => s_matrix.Keys.Select(static name => new object[] { name });

    public static IEnumerable<object[]> Errors => s_matrix.SelectMany(static pair => pair.Value.Errors.Select(static error => new object[] { error.Json, error.Code }));

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Applies_AndItsDryRunSaysTheSame(string name)
    {
        _ = TextOps.Kit.WithSnapshot(static deck => Convert.ToBase64String(ObjectDecks.Save(deck)))
            .DryRunEqualsRealRun(static () => TextOps.Touch(TextOps.Deck()), [.. Read(s_matrix[name].Valid)]);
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
