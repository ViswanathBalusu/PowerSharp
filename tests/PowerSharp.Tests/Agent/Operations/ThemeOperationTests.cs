// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of applyTheme, applyDesign, applyColorVariant and renameTheme (T08.08.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
[Requirement("FR-THM-201")]
public sealed class ThemeOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ApplyTheme_AndRename_AreAsTheTypedCalls()
    {
        string name = BuiltInThemes.Names[^1];
        _ = Same($$"""{ "op": "applyTheme", "theme": { "builtIn": "{{name}}" } }""", deck => deck.ApplyTheme(BuiltInThemes.Get(name)));
        _ = Same("""{ "op": "renameTheme", "master": "@M", "name": "Contoso" }""", static deck => deck.Masters[0].Theme.Name = "Contoso");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ApplyTheme_RefusesUnknownSourcesVariantsAndTargets()
    {
        _ = Error("""{ "op": "applyTheme", "theme": { "builtIn": "Nope" } }""", "PSA0802", "/builtIn");
        _ = Error("""{ "op": "applyTheme", "theme": {} }""", "PSA0801", "/theme");
        _ = Error("""{ "op": "applyTheme", "theme": { "blob": "0011223344556677" } }""", "PSA0801", "/blob");
        _ = Error("""{ "op": "applyTheme", "theme": { "builtIn": "PowerSharp" }, "variant": "Nope" }""", "PSA0806", "/variant");
        _ = Error("""{ "op": "applyTheme", "theme": { "builtIn": "PowerSharp" }, "masters": [ "@A" ] }""", "PSA3804", "/masters/0");
        _ = Error("""{ "op": "applyColorVariant", "variant": 9 }""", "PSA0806", "/variant");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ApplyColorVariant_TakesANameOrAnIndex()
    {
        foreach (string variant in (string[])["\"Alt\"", "1"])
        {
            using Presentation deck = Deck();
            ColorScheme alternative = deck.Masters[0].Theme.Colors.Clone();
            alternative.Name = "Alt";
            alternative[ThemeColorSlot.Accent1] = PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(1, 2, 3);
            _ = deck.Masters[0].Theme.ExtraColorSchemes.Add(alternative);

            ApplyResult result = Engine.ApplyJson(deck, $$"""{ "ops": [ { "op": "applyColorVariant", "variant": {{variant}} } ] }""");

            Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
            Assert.AreEqual(PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(1, 2, 3), deck.Masters[0].Theme.Colors[ThemeColorSlot.Accent1]);

            using Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(deck));
            Assert.IsNotNull(loaded.Masters[0].Theme.ExtraColorSchemes.FindByName("Alt"));
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ApplyDesign_TakesAnOpenDeck()
    {
        using Presentation deck = Deck();
        using var brand = Presentation.Create();
        brand.Masters[0].Theme.Name = "Brand";
        var options = new ApplyOptions { SourceDecks = new Dictionary<string, Presentation> { ["brand"] = brand } };

        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "applyDesign", "template": { "deck": "brand" } }"""), options);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.AreEqual("Brand", deck.Masters.Single().Theme.Name);
        Assert.IsNotEmpty(result.Operations[0].Created);
        Assert.IsNotEmpty(result.Operations[0].Deleted);
        _ = Error("""{ "op": "applyDesign", "template": { "deck": "none" } }""", "PSA0801", "/template");
    }
}
