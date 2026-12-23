// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Reflection;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Samples.Tests;

/// <summary>The decks that the text samples write are valid against the published schemas (T11.27.02; FR-TXT-141, FR-TST-194).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-TXT-141")]
public sealed class TextSampleTests
{
    [TestMethod]
    [DataRow("BulletsAndNumbering")]
    [DataRow("FieldsAndFooters")]
    [DataRow("FormattingPreservingReplace")]
    public void Deck_IsValid(string sample)
    {
        SchemaSets schemas = SchemaAssert.RequireSchemas();
        using var folder = new TestTempDirectory();
        string deck = Path.Combine(folder.Path, "deck.pptx");

        _ = Assembly.Load(sample).EntryPoint!.Invoke(null, [new[] { deck }]);

        SchemaAssert.Valid(File.ReadAllBytes(deck), schemas, sample);
    }
}
