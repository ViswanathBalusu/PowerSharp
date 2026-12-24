// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.DeckAsCode;
using PowerSharp.Diffing;
using PowerSharp.Testing;

namespace PowerSharp.Tests.DeckAsCode;

/// <summary>The single-file variant (T40.05.01, T40.05.03), and the tool and the operation for it (T40.05.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-023")]
[Requirement("FR-ENH-024")]
[Requirement("FR-ENH-903")]
public sealed class SingleFileTests
{
    [TestMethod]
    [DataRow(SingleFileMedia.Inline)]
    [DataRow(SingleFileMedia.References)]
    public void ADocument_FollowsTheSchema_AndGivesTheSameDeck(SingleFileMedia media)
    {
        using Presentation deck = CodeFolder.NewDeck();

        SingleFileDeck file = DeckAsCodeExporter.ToSingleFile(deck, media);

        Assert.IsTrue(AgentSchemas.TryGetText(DeckAsCodeSchema.SchemaName, out string? schema));
        JsonSchemaValidationResult validation = JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(JsonElement.Parse(file.Json));
        Assert.IsTrue(validation.IsValid, string.Join('\n', validation.Violations));
        Assert.AreEqual(media == SingleFileMedia.Inline, file.Media.Count == 0);
        using Presentation again = DeckAsCodeImporter.FromSingleFile(file.Json, name => file.Media.TryGetValue(name, out ReadOnlyMemory<byte> content) ? content : null);
        DeckDiff diff = Presentation.Diff(deck, again);
        Assert.IsTrue(diff.IsEmpty, string.Join('\n', diff.Changes));
        Assert.AreEqual(file.Json, DeckAsCodeExporter.ToSingleFile(again, media).Json);
    }

    [TestMethod]
    public void MediaThatNobodyHas_AreAnError()
    {
        using Presentation deck = CodeFolder.NewDeck();
        SingleFileDeck file = DeckAsCodeExporter.ToSingleFile(deck, SingleFileMedia.References);

        DeckAsCodeException missing = Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(file.Json));
        DeckAsCodeException wrong = Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(file.Json, static _ => new byte[] { 1 }));

        Assert.StartsWith("/media/", missing.JsonPointer);
        Assert.IsNull(missing.File);
        Assert.Contains("SHA-256", wrong.Message);
    }

    [TestMethod]
    public void APathInThePages_IsRefused()
    {
        using Presentation deck = CodeFolder.NewDeck();
        string json = DeckAsCodeExporter.ToSingleFile(deck).Json.Replace("\"slides/0001-", "\"../slides/0001-", StringComparison.Ordinal);

        Assert.StartsWith("/pages/..~1slides", Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(json)).JsonPointer);
    }

    [TestMethod]
    public void TheTool_StaysInItsLimit()
    {
        using Presentation deck = CodeFolder.NewDeck();
        long version = deck.Version;
        int inline = Encoding.UTF8.GetByteCount(DeckAsCodeExporter.ToSingleFile(deck).Json);
        int named = Encoding.UTF8.GetByteCount(DeckAsCodeExporter.ToSingleFile(deck, SingleFileMedia.References).Json);

        ExportDeckAsCodeResult whole = ExportDeckAsCodeTool.Run(deck);
        ExportDeckAsCodeResult little = ExportDeckAsCodeTool.Run(deck, Math.Max(named, inline - 1));
        ExportDeckAsCodeResult none = ExportDeckAsCodeTool.Run(deck, 100);
        ExportDeckAsCodeResult wrong = ExportDeckAsCodeTool.Run(deck, 0);

        Assert.AreEqual(SingleFileMedia.Inline, whole.Media);
        Assert.AreEqual(inline <= named ? SingleFileMedia.Inline : SingleFileMedia.References, little.Media);
        Assert.AreEqual("PSA3806|/maxBytes", none.ErrorCode + "|" + none.JsonPointer);
        Assert.IsNull(none.Deck);
        Assert.AreEqual("PSA3806", wrong.ErrorCode);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    [Requirement("FR-ENH-904")]
    public void TheOperation_KeepsANewDeck_OrIsPsa4012()
    {
        using Presentation deck = CodeFolder.NewDeck();
        string json = DeckAsCodeExporter.ToSingleFile(deck).Json;
        Presentation? kept = null;

        NewDeckResult dry = ImportDeckAsCodeOperation.Run(json, Keep, dryRun: true);
        NewDeckResult invalid = ImportDeckAsCodeOperation.Run(json.Replace("\"hidden\": true", "\"hidden\": 1", StringComparison.Ordinal), Keep);
        NewDeckResult text = ImportDeckAsCodeOperation.Run("no json", Keep);
        NewDeckResult half = ImportDeckAsCodeOperation.Run(json.Replace("\"Opening\"", "\"\\ud800\"", StringComparison.Ordinal), Keep);
        Assert.IsNull(kept);
        NewDeckResult made = ImportDeckAsCodeOperation.Run(json, Keep);

        Assert.IsTrue(dry.ErrorCode is null && dry.Deck is null);
        Assert.AreEqual("PSA4012", invalid.ErrorCode);
        Assert.IsTrue(invalid.JsonPointer!.StartsWith("/document/pages/", StringComparison.Ordinal) && invalid.JsonPointer.EndsWith("/hidden", StringComparison.Ordinal), invalid.JsonPointer);
        Assert.AreEqual("PSA4012", half.ErrorCode, "One half of a character is no text.");
        Assert.AreEqual("PSA4012|/document", text.ErrorCode + "|" + text.JsonPointer);
        Assert.AreEqual("new", made.Deck);
        Assert.HasCount(deck.Slides.Count, made.Created);
        kept!.Dispose();

        string Keep(Presentation presentation)
        {
            kept = presentation;
            return "new";
        }
    }
}
