// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;
/// <summary>The operations <c>setLanguage</c> and <c>setTextStyle</c> (FR-TXT-432, FR-TXT-433).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-432")]
[Requirement("FR-TXT-433")]
public sealed class LanguageAndStyleOperationTests
{
    [TestMethod]
    [DataRow("@B/text@3..12", 3, 9)]
    [DataRow("@B/text/para:0@0..7", 0, 7)]
    [DataRow("@B/text", 0, 31)]
    [DataRow("@B", 0, 31)]
    public void Language_SavesTheBytesOfTheTypedCall(string target, int start, int length)
    {
        _ = TextOps.Same(
            "{ \"ops\": [ { \"op\": \"setLanguage\", \"target\": \"" + target + "\", \"language\": \"de-DE\", \"alternateLanguage\": \"ja-JP\", \"noProof\": true } ] }",
            deck =>
            {
                TextBody body = TextOps.Body(deck);
                body.GetRange(start, Math.Min(length, AgentText.GetLength(body) - start)).SetLanguage("de-DE", "ja-JP");
                body.GetRange(start, Math.Min(length, AgentText.GetLength(body) - start)).SetNoProof();
            });
    }

    [TestMethod]
    public void ASlideAndTheDeck_ChangeEveryText()
    {
        Presentation deck = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "setLanguage", "target": "@S", "language": "fr-FR", "overrideLocks": true } ] }"""));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        Assert.AreEqual("fr-FR", TextOps.Body(deck).Paragraphs[1].Properties(0).Language);
        Assert.AreEqual("fr-FR", TextOps.Body(deck, "L").Paragraphs[0].Properties(0).Language);

        deck = TextOps.Deck();
        result = TextOps.Kit.Engine.ApplyJson(deck, """{ "ops": [ { "op": "setLanguage", "target": "deck", "language": "fr-FR", "overrideLocks": true } ] }""");
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        Assert.AreEqual("fr-FR", TextOps.Body(deck).Paragraphs[2].Properties(1).Language);
    }

    [TestMethod]
    public void WrongLanguages_SayWhatToDo()
    {
        _ = TextOps.Error("""{ "ops": [ { "op": "setLanguage", "target": "@B", "language": "german language" } ] }""", "PSA1106", "/language");
        _ = TextOps.Error("""{ "ops": [ { "op": "setLanguage", "target": "@B" } ] }""", "PSA3805", "/language");
        _ = TextOps.Error("""{ "ops": [ { "op": "setLanguage", "target": "@B", "alternateLanguage": "ja-JP" } ] }""", "PSA3805", "/language");
        _ = TextOps.Error("""{ "ops": [ { "op": "setLanguage", "target": "@S", "language": "de-DE" } ] }""", "PSA0905", "/target");
        _ = TextOps.Error("""{ "ops": [ { "op": "setLanguage", "target": "@B/text@0..999", "language": "de-DE" } ] }""", "PSA1102", "/target");
    }

    [TestMethod]
    [DataRow("title")]
    [DataRow("body")]
    [DataRow("other")]
    public void AMasterStyle_SavesTheBytesOfTheTypedCall(string style)
    {
        _ = TextOps.Same(
            "{ \"ops\": [ { \"op\": \"setTextStyle\", \"target\": \"@M\", \"style\": \"" + style + "\", \"level\": 2, \"paragraph\": { \"alignment\": \"center\" }, \"run\": { \"size\": 20, \"bold\": true, \"color\": \"#445566\" } } ] }",
            deck =>
            {
                SlideMaster master = deck.Masters[0];
                ListStyle target = style == "title" ? master.TitleStyle : style == "body" ? master.BodyStyle : master.OtherStyle;
                ParagraphProperties level = target.GetOrCreateLevel(1);
                level.Alignment = TextAlignment.Center;
                level.DefaultRunProperties.Size = Length.FromPoints(20);
                level.DefaultRunProperties.Bold = true;
                level.DefaultRunProperties.Fill = new SolidFill(ColorSpec.FromSrgb(0x44, 0x55, 0x66));
            });
    }

    [TestMethod]
    public void TheDeckAndAShape_HaveOneStyle()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "setTextStyle", "target": "deck", "style": "default", "level": "default", "run": { "language": "de-DE" } } ] }""",
            static deck => deck.DefaultTextStyle.GetOrCreateDefaultLevel().DefaultRunProperties.Language = "de-DE");
        _ = TextOps.Same(
            """{ "ops": [ { "op": "setTextStyle", "target": "@B", "level": 1, "paragraph": { "marginLeft": "1in" } } ] }""",
            static deck => TextOps.Body(deck).ListStyle.GetOrCreateLevel(0).MarginLeft = new Length(914_400));
    }

    [TestMethod]
    public void WrongStyles_SayWhatToDo()
    {
        OpError master = TextOps.Error("""{ "ops": [ { "op": "setTextStyle", "target": "@M", "style": "notes", "level": 1, "run": { "bold": true } } ] }""", "PSA1109", "/style");
        Assert.AreEqual("title body other", string.Join(' ', master.Expected));
        _ = TextOps.Error("""{ "ops": [ { "op": "setTextStyle", "target": "deck", "level": 1, "run": { "bold": true } } ] }""", "PSA1109", "/style");
        _ = TextOps.Error("""{ "ops": [ { "op": "setTextStyle", "target": "@B", "style": "body", "level": 1, "run": { "bold": true } } ] }""", "PSA1109", "/style");
        _ = TextOps.Error("""{ "ops": [ { "op": "setTextStyle", "target": "@B", "level": 1 } ] }""", "PSA3805");
        _ = TextOps.TypedError("""{ "ops": [ { "op": "setTextStyle", "target": "@B", "level": 1, "paragraph": { "level": 2 } } ] }""", "PSA3805");
    }
}
