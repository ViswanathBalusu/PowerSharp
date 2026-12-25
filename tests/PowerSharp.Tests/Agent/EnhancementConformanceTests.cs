// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Formats;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>
/// Every entry of the enhancement catalog keeps the rules of spec 40 section 12 (T40.35.07): examples and results match their schemas, declared codes can happen, and nothing that is
/// refused, dry or rolled back changes a deck. A new entry fails here until it has fixtures.
/// </summary>
/// <remarks>The decks and the batches are those of <see cref="DryRunSaveTests"/>.</remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-015")]
[Requirement("FR-ENH-900")]
public sealed class EnhancementConformanceTests
{
    private const string Failing = """, { "op": "setRotation", "target": "slide:999/shape:1", "degrees": 1 }""";

    // Makes a template of the deck.
    private const string Tag = """{ "op": "setText", "target": "@A", "text": "{{#each name}}x{{/each}}" }, """;

    // Entries that nothing implements yet, or that belong to another package, whose tests hold them to the same rules.
    private static readonly Dictionary<string, string> s_elsewhere = new(StringComparer.Ordinal)
    {
        ["mergeDecks"] = "ConflictPolicyTests",
        ["importMarkdown"] = "PowerSharp.Import.Markdown.Tests",
        ["addProvenance"] = "PowerSharp.Provenance.Tests",
        ["readProvenance"] = "PowerSharp.Provenance.Tests",
        ["importDeckAsCode"] = "SingleFileTests",
        ["previewReflow"] = "PreviewReflowToolTests of PowerSharp.Rendering.Tests",
    };

    // Entries of another package that have a schema here, because all schemas are embedded in this assembly. The named tests match the result with it.
    private static readonly HashSet<string> s_schemaHere = new(StringComparer.Ordinal) { "previewReflow" };

    // The codes that an entry gives only with the services of another package, and the tests that show it.
    private static readonly Dictionary<string, string> s_laterCodes = new(StringComparer.Ordinal)
    {
        ["resizeSlides PSA4007"] = "The mode reflow needs the layout services of PowerSharp.Rendering: ReflowOperationTests of PowerSharp.Rendering.Tests.",
    };

    // The result of each tool for the deck of DryRunSaveTests, with the text that its output schema describes.
    private static readonly Dictionary<string, Func<Presentation, string?>> s_tools = new(StringComparer.Ordinal)
    {
        ["exportDeckAsCode"] = static deck => ExportDeckAsCodeTool.Run(deck).Deck?.Json,
        ["diffDecks"] = static deck =>
        {
            using Presentation before = DryRunSaveTests.Load();
            return DiffDecksTool.Run(before, deck).Report;
        },
        ["extractBindingSchema"] = static deck => ExtractBindingSchemaTool.Run("a", _ => deck).Schema,
        ["inspectDocument"] = static deck => InspectDocumentTool.Run(deck).Report,
        ["checkBrandKit"] = static deck => CheckBrandKitTool.Run(deck, JsonElement.Parse("""{ "allowedFonts": [ "No such font" ] }""")).Report,
        ["exportXliff"] = static deck => ExportXliffTool.Run(deck, "de").Xliff,
        ["scanSecurity"] = static deck => ScanSecurityTool.Run(deck).Report,
        ["exportOperationLog"] = static deck =>
        {
            using var logged = Presentation.Load(new MemoryStream(DryRunSaveTests.Saved(deck)), new LoadOptions { EnableOperationLog = true });
            _ = DryRunSaveTests.Apply(logged, DryRunSaveTests.Batches["setAltText"], dryRun: false);
            return ExportOperationLogTool.Run(logged).Log;
        },
        ["estimateRehearsal"] = static deck => EstimateRehearsalTool.Run(deck).Report,
        ["deriveBrandKit"] = static deck => DeriveBrandKitTool.Run("d", _ => deck).Kit,
        ["checkAccessibility"] = static deck => CheckAccessibilityTool.Run(deck).Report,
    };

    // What gives each declared code; the answer has the codes.
    private static readonly Dictionary<string, Func<Presentation, IEnumerable<string?>>> s_codes = new(StringComparer.Ordinal)
    {
        ["diffDecks PSA4010"] = static deck => [DiffDecksTool.RunByHandles("a", "b", handle => handle == "a" ? deck : null).ErrorCode],
        ["deriveBrandKit PSA4010"] = static deck => [DeriveBrandKitTool.Run("b", static _ => null).ErrorCode],
        ["checkBrandKit PSA4006"] = static deck => [CheckBrandKitTool.Run(deck, JsonElement.Parse("""{ "palette": [ "nope" ] }""")).ErrorCode],
        ["sanitizeDocument PSA4005"] = static deck => Errors(deck, """{ "op": "sanitizeDocument", "categories": [ "nope" ] }"""),
        ["applyBrandKit PSA4006"] = static deck => Errors(deck, """{ "op": "applyBrandKit", "kit": { "palette": [ "nope" ] } }"""),
        ["applyBrandKit PSA4013"] = static deck => Errors(deck, """{ "op": "setFill", "targets": [ "@A" ], "fill": "#00FF00" }, { "op": "applyBrandKit", "kit": { "palette": [ "#FF0000" ] } }"""),
        ["estimateRehearsal PSA3806"] = static deck => [EstimateRehearsalTool.Run(deck, 0).ErrorCode],
        ["fixContrast PSA2401"] = static deck => deck.Apply([new FixContrastOperation()]).Errors.Select(static error => (string?)error.Code),
        ["resizeSlides PSA3806"] = static deck => Errors(deck, """{ "op": "resizeSlides", "size": { "width": 914399, "height": "10in" }, "mode": "scale" }"""),
        ["pseudoLocalize PSA3806"] = static deck => Errors(deck, """{ "op": "pseudoLocalize", "asNewDeck": true }"""),
        ["mirrorForRtl PSA3806"] = static deck => Errors(deck, """{ "op": "mirrorForRtl", "targetLanguage": "en" }"""),
        ["bindTemplate PSA4002"] = static deck => Errors(deck, Tag + """{ "op": "bindTemplate", "data": { "name": [ 1, 2 ] }, "maxGeneratedParagraphs": 1 }"""),
        ["bindTemplate PSA4003"] = static deck => Errors(deck, Tag + """{ "op": "bindTemplate", "data": {}, "unresolved": "error" }"""),
        ["importXliff PSA4008"] = static deck => Errors(deck, """{ "op": "importXliff", "xliff": "<xliff/>" }"""),
        ["replayOperationLog PSA4001"] = static deck => Errors(deck, """{ "op": "setAltText", "target": "@A", "altText": "First" }, """ + DryRunSaveTests.Batches["replayOperationLog"]),
    };

    public static IEnumerable<string> Present => EnhancementCatalog.Entries.Select(static entry => entry.Name).Where(static name => !s_elsewhere.ContainsKey(name));

    public static IEnumerable<string> PresentTools => Present.Where(static name => Entry(name).IsReadOnlyTool);

    public static IEnumerable<string> PresentOperations => Present.Where(static name => !Entry(name).IsReadOnlyTool);

    [TestMethod]
    public void AnEntryElsewhere_IsNotInTheCoreYet()
    {
        foreach (string name in s_elsewhere.Keys)
        {
            EnhancementEntry entry = Entry(name);
            Assert.IsTrue(entry.InputSchema is null && entry.OutputSchema is null != s_schemaHere.Contains(name), name + " has a schema, so it needs fixtures here.");
            Assert.IsFalse(OperationRegistry.Core.TryGetDescriptor(name, out _), name + " is registered, so it needs fixtures here.");
        }
    }

    [TestMethod]
    [DynamicData(nameof(PresentOperations))]
    public void AnOperation_HasExamplesThatItsSchemaAccepts(string name)
    {
        Assert.IsTrue(AgentSchemas.TryGetText(Entry(name).InputSchema!, out string? text));
        var schema = JsonElement.Parse(text);
        var validator = JsonSchemaValidator.Create(schema);

        JsonElement[] examples = [.. schema.GetProperty("examples").EnumerateArray()];

        Assert.IsNotEmpty(examples);
        foreach (JsonElement example in examples)
        {
            Assert.AreEqual(name, example.GetProperty("op").GetString());
            Assert.IsTrue(validator.Validate(example).IsValid, example.GetRawText());
        }
    }

    [TestMethod]
    [DynamicData(nameof(PresentOperations))]
    [Timeout(TestTimeouts.Slow)]
    public void AnOperation_ChangesNothingWhenItIsDryOrTheBatchFails(string name)
    {
        string batch = DryRunSaveTests.Batches[name];
        using Presentation deck = DryRunSaveTests.Load();
        long version = deck.Version;

        ApplyResult dry = DryRunSaveTests.Apply(deck, batch, dryRun: true);
        ApplyResult failed = DryRunSaveTests.Apply(deck, batch + Failing, dryRun: false);

        Assert.AreEqual(ApplyStatus.Applied, dry.Status, string.Join("; ", dry.Errors));
        Assert.AreEqual(ApplyStatus.Rejected, failed.Status);
        Assert.AreEqual(version, deck.Version);
        using Presentation untouched = DryRunSaveTests.Load();
        CollectionAssert.AreEqual(DryRunSaveTests.Saved(untouched), DryRunSaveTests.Saved(deck));
    }

    [TestMethod]
    [DynamicData(nameof(PresentTools))]
    [Timeout(TestTimeouts.Slow)]
    public void ATool_GivesWhatItsSchemaSaysAndChangesNothing(string name)
    {
        Assert.IsTrue(s_tools.TryGetValue(name, out Func<Presentation, string?>? run), "Add a fixture for the tool " + name + ".");
        using Presentation deck = DryRunSaveTests.Load();
        long version = deck.Version;
        string? result = run(deck);

        Assert.IsFalse(string.IsNullOrEmpty(result));
        Assert.AreEqual(version, deck.Version);

        if (Entry(name).OutputSchema is not { } output)
        {
            return;
        }

        Assert.IsTrue(AgentSchemas.TryGetText(output, out string? schema));
        JsonSchemaValidationResult validation = JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(JsonElement.Parse(result));
        Assert.IsTrue(validation.IsValid, string.Join('\n', validation.Violations.Take(5)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryDeclaredCode_IsGivenByAFixture()
    {
        foreach (string name in Present)
        {
            foreach (string code in Entry(name).ErrorCodes)
            {
                string key = name + " " + code;
                if (s_laterCodes.ContainsKey(key))
                {
                    continue;
                }

                Assert.IsTrue(s_codes.TryGetValue(key, out Func<Presentation, IEnumerable<string?>>? fixture), "Add a fixture for " + key + ".");
                using Presentation deck = DryRunSaveTests.Load();
                CollectionAssert.Contains(fixture(deck).ToArray(), code, key);
            }
        }
    }

    private static EnhancementEntry Entry(string name)
    {
        return EnhancementCatalog.Entries.Single(entry => entry.Name == name);
    }

    // The codes of the errors and of the warnings of a batch.
    private static IEnumerable<string?> Errors(Presentation deck, string batch)
    {
        ApplyResult result = DryRunSaveTests.Apply(deck, batch, dryRun: false);
        return [.. result.Errors.Select(static error => error.Code), .. result.Operations.SelectMany(static operation => operation.Diagnostics).Select(static diagnostic => diagnostic.Code)];
    }
}
