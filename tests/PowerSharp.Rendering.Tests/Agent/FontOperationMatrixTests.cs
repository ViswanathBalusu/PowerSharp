// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>Every font operation applied, refused, as a dry run and rolled back (T12.19.06, TR-LYT-015).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-455")]
[Requirement("TR-LYT-015")]
public sealed class FontOperationMatrixTests
{
    private const string Embed = """{ "op": "embedFont", "typeface": "Kept", "scope": "allCharacters" }""";

    private static readonly Dictionary<string, (string Valid, (string Json, string Code)[] Errors)> s_matrix = new(StringComparer.Ordinal)
    {
        ["replaceFont"] = (
            """{ "op": "replaceFont", "from": "Kept", "to": "Fit" }""",
            [
                ("""{ "op": "replaceFont", "from": " ", "to": "Fit" }""", "PSA3806"),
                ("""{ "op": "replaceFont", "from": "Kept", "to": "Fit", "slots": [ "greek" ] }""", "PSA3806"),
                ("""{ "op": "replaceFont", "from": "Kept", "to": "Fit", "target": "slide:999" }""", "PSA3803"),
            ]),
        ["embedFont"] = (
            """{ "op": "embedFont", "typeface": "Fit" }""",
            [
                ("""{ "op": "embedFont" }""", "PSA3805"),
                ("""{ "op": "embedFont", "typeface": "Kept", "data": "data:font/ttf;base64,AAAA" }""", "PSA3805"),
                ("""{ "op": "embedFont", "data": "data:font/ttf;base64,AAAA" }""", "PSA1201"),
                ("""{ "op": "embedFont", "data": "Kept.ttf" }""", "PSA1201"),
                ("""{ "op": "embedFont", "typeface": "Closed" }""", "PSA1202"),
                ("""{ "op": "embedFont", "typeface": "Kep" }""", "PSA1203"),
            ]),
        ["removeEmbeddedFont"] = ("""{ "op": "removeEmbeddedFont", "typeface": "Kept" }""", [("""{ "op": "removeEmbeddedFont", "typeface": "Fit" }""", "PSA1206")]),
        ["setFontEmbedding"] = ("""{ "op": "setFontEmbedding", "scope": "usedCharacters" }""", [("""{ "op": "setFontEmbedding" }""", "PSA3805")]),
        ["compressEmbeddedFonts"] = ("""{ "op": "compressEmbeddedFonts" }""", []),
        ["fitText"] = (
            """{ "op": "fitText", "target": "@Long", "mode": "shrinkFont", "minSize": "4pt" }""",
            [
                ("""{ "op": "fitText", "target": "@Long", "minSize": "4pt" }""", "PSA3805"),
                ("""{ "op": "fitText", "target": "@Long", "mode": "shrinkFont", "maxSize": "4pt" }""", "PSA3806"),
                ("""{ "op": "fitText", "target": "@S" }""", "PSA3804"),
                ("""{ "op": "fitText" }""", "PSA3805"),
            ]),
    };

    public static IEnumerable<object[]> Names => s_matrix.Keys.Select(static name => new object[] { name });

    public static IEnumerable<object[]> Errors => s_matrix.SelectMany(static pair => pair.Value.Errors.Select(static error => new object[] { error.Json, error.Code }));

    [TestMethod]
    public void EveryFontOperation_HasARow()
    {
        CollectionAssert.AreEquivalent(FontOperationModule.Instance.Operations.Select(static operation => operation.Name).ToArray(), s_matrix.Keys.ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void DryRun_ChangesNothingAndSaysTheSame(string name)
    {
        using FontOps dry = Prepare();
        using FontOps real = Prepare();
        byte[] before = EmbeddingTestFont.Save(dry.Presentation);

        // A save lays text out, so both decks are saved first.
        byte[] realBefore = EmbeddingTestFont.Save(real.Presentation);
        long version = dry.Presentation.Version;

        ApplyResult said = dry.Apply(s_matrix[name].Valid, dryRun: true);

        Assert.AreEqual(ApplyStatus.Applied, said.Status, string.Join("; ", said.Errors));
        Assert.AreEqual(version, dry.Presentation.Version);
        CollectionAssert.AreEqual(before, EmbeddingTestFont.Save(dry.Presentation));

        ApplyResult done = real.Applied(s_matrix[name].Valid);
        Assert.AreEqual(done.Operations[0].Data?.GetRawText(), said.Operations[0].Data?.GetRawText());
        CollectionAssert.AreEqual(done.Operations[0].Changed.ToArray(), said.Operations[0].Changed.ToArray());
        CollectionAssert.AreNotEqual(realBefore, EmbeddingTestFont.Save(real.Presentation), "The row changes nothing, so it proves nothing.");
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void ALaterError_RollsItBack(string name)
    {
        using FontOps deck = Prepare();
        byte[] before = EmbeddingTestFont.Save(deck.Presentation);
        long version = deck.Presentation.Version;

        ApplyResult result = deck.Apply(s_matrix[name].Valid + """, { "op": "removeEmbeddedFont", "typeface": "Nothing" }""");

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA1206", result.Errors.Single().Code);
        Assert.AreEqual(version, deck.Presentation.Version);
        CollectionAssert.AreEqual(before, EmbeddingTestFont.Save(deck.Presentation));
    }

    [TestMethod]
    [DynamicData(nameof(Errors))]
    public void EachError_HasACodeAndAHint(string json, string code)
    {
        using FontOps deck = Prepare();

        ApplyResult result = deck.Apply(json);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(code, result.Errors[0].Code, result.Errors[0].Message);
        Assert.IsFalse(string.IsNullOrEmpty(result.Errors[0].Hint));
    }

    [TestMethod]
    public void Hints_NameWhatThereIs()
    {
        using FontOps deck = Prepare();

        StringAssert.Contains(deck.Apply("""{ "op": "embedFont", "typeface": "Kep" }""").Errors[0].Hint, "Kept", StringComparison.Ordinal);
        StringAssert.Contains(deck.Apply("""{ "op": "removeEmbeddedFont", "typeface": "Fit" }""").Errors[0].Hint, "Kept", StringComparison.Ordinal);
        Assert.AreEqual("Restricted", deck.Apply("""{ "op": "embedFont", "typeface": "Closed" }""").Errors[0].Found);
        OperationDiagnostic unused = deck.Applied("""{ "op": "replaceFont", "from": "Nothing", "to": "Fit" }""").Operations[0].Diagnostics.Single(static d => d.Code == "PSA1204");
        StringAssert.Contains(unused.Hint, "Kept", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("""{ "op": "embedFont", "typeface": "Kept" }""")]
    [DataRow("""{ "op": "compressEmbeddedFonts" }""")]
    [DataRow("""{ "op": "fitText", "target": "@Long" }""")]
    public void WithoutTheLayoutServices_TheHintNamesThePackage(string json)
    {
        using FontOps deck = Prepare();

        OpError error = deck.Apply(json, layout: LayoutServices.None).Errors.Single();

        Assert.AreEqual("PSA1208", error.Code);
        StringAssert.Contains(error.Hint, "PowerSharp.Rendering", StringComparison.Ordinal);
    }

    [TestMethod]
    public void EveryCode_IsInTheCatalogAndOnItsPage()
    {
        string page = File.ReadAllText(Path.Combine(Root(), "docs", "agents", "codes", "PSA12xx.md"));
        Assert.HasCount(8, FontOperationErrors.Codes);
        foreach (string code in FontOperationErrors.Codes)
        {
            Assert.IsTrue(PsaCodes.TryGet(code, out CodeInfo? entry), code);
            StringAssert.Contains(page, "## " + code, StringComparison.Ordinal);
            StringAssert.Contains(page, "Remediation: " + entry.Remediation, StringComparison.Ordinal);
        }
    }

    // The whole font is embedded already, so that there is one to remove and to compress; embedFont embeds the other scope.
    private static FontOps Prepare()
    {
        var deck = new FontOps();
        Text.FitTestDeck.SetSize(deck.Long, 40);
        _ = deck.Applied(Embed);
        return deck;
    }

    private static string Root()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        if (directory is null)
        {
            Assert.Inconclusive("The repository root is not above the test binaries.");
        }

        return directory;
    }
}
