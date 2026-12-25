// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;
/// <summary>The operation <c>setBullets</c> (FR-TXT-426).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-426")]
public sealed class SetBulletsOperationTests
{
    [TestMethod]
    public void EveryGroup_SavesTheBytesOfTheTypedCall()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "setBullets", "target": "@B", "bullet": { "kind": "character", "char": "–", "font": "Arial", "color": "#112233", "size": { "percent": 75 } } } ] }""",
            static deck => TextOps.Body(deck).ApplyParagraphFormat(new ParagraphFormatPatch
            {
                Bullet = new Bullet.Character("–"),
                BulletFont = new BulletTypeface.Explicit(new TextFont("Arial")),
                BulletColor = new BulletColor.Explicit(ColorSpec.FromSrgb(0x11, 0x22, 0x33)),
                BulletSize = new BulletSize.Percent(Ratio.FromPercent(75)),
            }));
        _ = TextOps.Same(
            """{ "ops": [ { "op": "setBullets", "target": "@B", "bullet": { "kind": "number", "scheme": "romanUcPeriod", "startAt": 4, "font": "followText", "color": "followText", "size": "followText" } } ] }""",
            static deck => TextOps.Body(deck).ApplyParagraphFormat(new ParagraphFormatPatch
            {
                Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod, 4),
                BulletFont = new BulletTypeface.FollowText(),
                BulletColor = new BulletColor.FollowText(),
                BulletSize = new BulletSize.FollowText(),
            }));
        _ = TextOps.Same(
            """{ "ops": [ { "op": "setBullets", "target": "@B/text/para:1", "bullet": { "kind": "none" } } ] }""",
            static deck => TextOps.Body(deck).Paragraphs[1].Properties.Bullet = new Bullet.None());
    }

    [TestMethod]
    public void APicture_IsAddedToTheDeck()
    {
        string uri = "data:image/png;base64," + Convert.ToBase64String(Formats.Pptx.Objects.ObjectDecks.Png);
        _ = TextOps.Same(
            "{ \"ops\": [ { \"op\": \"setBullets\", \"target\": \"@B/text/para:0\", \"bullet\": { \"kind\": \"picture\", \"image\": { \"dataUri\": \"" + uri + "\" }, \"size\": { \"points\": 12 } } } ] }",
            static deck =>
            {
                ParagraphProperties properties = TextOps.Body(deck).Paragraphs[0].Properties;
                properties.Bullet = new Bullet.Picture(deck.Images.Add(Formats.Pptx.Objects.ObjectDecks.Png).Reference);
                properties.BulletSize = new BulletSize.Points(Length.FromPoints(12));
            });
    }

    [TestMethod]
    [DataRow("""{ "kind": "number", "char": "-" }""", "PSA1107", "/bullet/char")]
    [DataRow("""{ "kind": "character", "scheme": "arabicPeriod" }""", "PSA1107", "/bullet/scheme")]
    [DataRow("""{ "kind": "character", "startAt": 2 }""", "PSA1107", "/bullet/startAt")]
    [DataRow("""{ "kind": "none", "color": "accent1" }""", "PSA1107", "/bullet/color")]
    [DataRow("""{ "kind": "picture" }""", "PSA1107", "/bullet/image")]
    [DataRow("""{ "kind": "number", "scheme": "arabic" }""", "PSA3806", "/bullet/scheme")]
    [DataRow("""{ "kind": "character", "size": { "percent": 24 } }""", null, "/bullet/size")]
    public void WrongBullets_AreRefused(string bullet, string? code, string path)
    {
        string json = "{ \"ops\": [ { \"op\": \"setBullets\", \"target\": \"@B\", \"bullet\": " + bullet + " } ] }";
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(TextOps.Deck(), TextOps.Json(json));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        StringAssert.Contains(result.Errors[0].JsonPointer, path, StringComparison.Ordinal);
        if (code is not null)
        {
            Assert.AreEqual(code, result.Errors[0].Code);
        }
    }
}
