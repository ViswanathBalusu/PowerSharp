// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Formatting;

namespace PowerSharp.Tests.Agent.Schemas;

/// <summary><c>formatting-presets.json</c> names the presets that the operations take, as the preset tables do (T10.18.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-417")]
public sealed class FormattingPresetCatalogTests
{
    [TestMethod]
    public void TheCatalog_NamesThePresetsOfTheTables()
    {
        using JsonDocument catalog = Catalog();

        CollectionAssert.AreEqual(QuickEffectPresets.Names.ToArray(), Names(catalog, "quickEffects"));
        CollectionAssert.AreEqual(RecolorPresets.Names.ToArray(), Names(catalog, "recolor"));
        CollectionAssert.AreEqual(QuickThreeDPresets.Names.ToArray(), Names(catalog, "quick3D"));
    }

    [TestMethod]
    public void TheSchemaOfSetImageEffects_ListsTheRecolorPresets()
    {
        using JsonDocument catalog = Catalog();
        Assert.IsTrue(AgentSchemas.TryGetText("operations/setImageEffects", out string? schema));

        foreach (string name in Names(catalog, "recolor"))
        {
            StringAssert.Contains(schema, name, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    [Requirement("FR-FMT-189")]
    public void TheSchemaOfSet3D_ListsTheQuickPresets()
    {
        using JsonDocument catalog = Catalog();
        Assert.IsTrue(AgentSchemas.TryGetText("operations/set3D", out string? schema));

        foreach (string name in Names(catalog, "quick3D"))
        {
            StringAssert.Contains(schema, name, StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void EveryName_IsAcceptedByItsOperation()
    {
        using JsonDocument catalog = Catalog();
        Presentation deck = FormatOps.Deck();

        string[] effects = [.. Names(catalog, "quickEffects").Select(static name => "{ \"op\": \"setEffects\", \"targets\": [ \"@S\" ], \"effects\": \"" + name + "\" }")];
        string[] recolors = [.. Names(catalog, "recolor").Select(static name => "{ \"op\": \"setImageEffects\", \"targets\": [ \"@P\" ], \"preset\": \"" + name + "\" }")];
        string[] solids = [.. Names(catalog, "quick3D").Select(static name => "{ \"op\": \"set3D\", \"targets\": [ \"@S\" ], \"preset\": \"" + name + "\" }")];
        ApplyResult result = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch(string.Join(", ", effects.Concat(recolors).Concat(solids))));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }

    private static JsonDocument Catalog()
    {
        using Stream stream = typeof(Presentation).Assembly.GetManifestResourceStream("PowerSharp.Agent.Schemas.formatting-presets.json")!;
        return JsonDocument.Parse(stream);
    }

    private static string[] Names(JsonDocument catalog, string member)
    {
        return [.. catalog.RootElement.GetProperty(member).EnumerateArray().Select(static name => name.GetString()!)];
    }
}
