// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diffing;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diff;

/// <summary>Tests of the JSON of a deck diff (T40.02.01, FR-ENH-004): the round trip, what is refused, and the schema.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-004")]
public sealed class DeckDiffJsonTests
{
    [TestMethod]
    public void EveryFixture_ComesBackEqual()
    {
        foreach (DiffFixture fixture in DiffFixtureBuilder.All)
        {
            DeckDiff diff = fixture.Diff();
            string json = diff.ToJson();
            var read = DeckDiff.FromJson(json);

            Assert.AreEqual(diff, read, fixture.Name);
            Assert.AreEqual(json, read.ToJson(), fixture.Name);
        }
    }

    [TestMethod]
    public void AValueThatIsNotSet_IsNotAMissingValue()
    {
        using var none = JsonDocument.Parse("null");
        var slide = ElementRef.Parse("slide:257");
        var diff = new DeckDiff([DiffChange.Added(DiffElementKind.Slide, slide), DiffChange.Added(DiffElementKind.Slide, slide, none.RootElement)]);

        var read = DeckDiff.FromJson(diff.ToJson());

        Assert.IsNull(read.Changes[0].AfterValue);
        Assert.AreEqual(JsonValueKind.Null, read.Changes[1].AfterValue!.Value.ValueKind);
        Assert.AreEqual(diff, read);
    }

    [TestMethod]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("""{"changes":[{"kind":"grown","element":"slide","afterRef":"slide:1"}]}""")]
    [DataRow("""{"changes":[{"kind":"added","element":"slide","afterRef":"no ref"}]}""")]
    [DataRow("""{"changes":[{"kind":"changed","element":"slide","afterRef":"slide:1"}]}""")]
    [DataRow("""{"changes":[],"slides":[{"position":0,"afterRef":"slide:1"}]}""")]
    public void WhatIsNoDiff_IsRefused(string json)
    {
        _ = Assert.ThrowsExactly<JsonException>(() => _ = DeckDiff.FromJson(json));
    }

    [TestMethod]
    public void TheSchema_IsInTheCatalogWithAVersion()
    {
        Assert.IsTrue(AgentSchemas.TryGetText(DeckDiffContract.SchemaName, out string? text));
        using var schema = JsonDocument.Parse(text);
        Assert.Contains("/deck-diff/1.0/", schema.RootElement.GetProperty("$id").GetString()!);
    }
}
