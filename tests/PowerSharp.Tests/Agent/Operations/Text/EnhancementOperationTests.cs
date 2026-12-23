// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;

/// <summary>The operations <c>tagLanguages</c> and <c>applyTypography</c> (T11.22.03).</summary>
[TestClass]
[Requirement("FR-TXT-435")]
public sealed class EnhancementOperationTests
{
    private const string Write = """{ "op": "setText", "target": "@B", "text": "\"Tell him 'no'\" -- wait..." }""";

    [TestMethod]
    public void ApplyTypography_DoesWhatTheTypedCallDoes()
    {
        ApplyResult result = TextOps.Same(
            "{ \"ops\": [ " + Write + """, { "op": "applyTypography", "target": "@B", "quotes": true, "ellipsis": true } ] }""",
            static deck =>
            {
                TextOps.Body(deck).SetText("\"Tell him 'no'\" -- wait...");
                _ = TextOps.Body(deck).ApplyTypography(new TypographyOptions { Quotes = true, Ellipsis = true });
            });

        JsonElement data = result.Operations[1].Data!.Value;
        Assert.AreEqual(5, data.GetProperty("total").GetInt32());
        Assert.AreEqual("""{"quote":4,"ellipsis":1}""", data.GetProperty("counts").GetRawText());
        JsonElement first = data.GetProperty("changes")[1];
        Assert.AreEqual("quote", first.GetProperty("category").GetString());
        Assert.AreEqual("'", first.GetProperty("before").GetString());
        Assert.AreEqual("\u2018", first.GetProperty("after").GetString());
        StringAssert.EndsWith(first.GetProperty("ref").GetString(), "@10..11");
        Assert.HasCount(1, result.Operations[1].Changed);
    }

    [TestMethod]
    public void ApplyTypography_WithoutACategory_ChangesNothing()
    {
        ApplyResult result = TextOps.Same("{ \"ops\": [ " + Write + """, { "op": "applyTypography", "target": "@B" } ] }""", static deck => TextOps.Body(deck).SetText("\"Tell him 'no'\" -- wait..."));

        Assert.IsEmpty(result.Operations[1].Changed);
        Assert.AreEqual(0, result.Operations[1].Data!.Value.GetProperty("total").GetInt32());
    }

    [TestMethod]
    public void TagLanguages_LeavesTheLanguagesOfTheDocument()
    {
        using Presentation deck = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "tagLanguages", "target": "@B", "map": { "Latn": "de-DE" } } ] }"""));

        Assert.IsEmpty(result.Operations[0].Changed);
        Assert.AreEqual("""{"tagged":0,"undecided":0}""", result.Operations[0].Data!.Value.GetRawText());
    }

    [TestMethod]
    public void TagLanguages_TagsWhatHasNone()
    {
        using Presentation deck = TextOps.Deck();
        TextBody body = TextOps.Body(deck);
        body.SetText("\u041F\u0440\u0438\u0432\u0435\u0442");
        ((Run)body.Paragraphs[0].Items[0]).Properties.Language = null;
        PowerSharp.Tests.RichText.LanguageTaggerTests.ClearLanguages(deck);

        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "tagLanguages", "target": "@B", "map": { "Cyrl": "uk-UA" } } ] }"""));

        Assert.AreEqual("uk-UA", ((Run)body.Paragraphs[0].Items[0]).Properties.Language);
        Assert.HasCount(1, result.Operations[0].Changed);
    }

    [TestMethod]
    public void WrongMaps_AreRefused()
    {
        _ = TextOps.Error("""{ "ops": [ { "op": "tagLanguages", "target": "@B", "map": { "Latn": "not a tag" } } ] }""", "PSA1106", "/map/Latn");
        _ = TextOps.Error("""{ "ops": [ { "op": "tagLanguages", "target": "@B", "map": { "Latin": "de-DE" } } ] }""", PsaCodes.ValueOutOfRange, "/map");
    }

    [TestMethod]
    public void LockedText_IsRefusedUnlessPassedOver()
    {
        string code = TextOps.Error("""{ "ops": [ { "op": "applyTypography", "target": "@L", "quotes": true } ] }""", "PSA0905").Code;
        Assert.AreEqual("PSA0905", code);
        using Presentation deck = TextOps.Deck();
        Assert.AreEqual(ApplyStatus.Applied, TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "applyTypography", "target": "@L", "quotes": true, "overrideLocks": true } ] }""")).Status);
    }
}
