// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>The operations on embedded fonts (T12.17.05); <see cref="FontOperationMatrixTests"/> has their errors, dry runs and rollbacks.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-453")]
public sealed class FontEmbeddingOperationTests
{
    [TestMethod]
    public void EmbedFont_EmbedsEveryInstalledStyle()
    {
        using var deck = new FontOps();

        ApplyResult result = deck.Applied("""{ "op": "embedFont", "typeface": "Kept" }""");

        EmbeddedFont font = deck.Presentation.Fonts.EmbeddedFonts.Single();
        Assert.IsNotNull(font.Regular);
        Assert.IsNotNull(font.Bold);
        Assert.AreEqual("""{"typeface":"Kept","styles":["regular","bold"],"subset":true}""", result.Operations[0].Data!.Value.GetRawText());
        Assert.IsTrue(deck.Presentation.Fonts.EmbedTrueTypeFonts);
        Assert.AreEqual("a", EmbeddingTestFont.GetCharacters(EmbeddingTestFont.GetParts(EmbeddingTestFont.Save(deck.Presentation))["ppt/fonts/font1.fntdata"])[..1]);
    }

    [TestMethod]
    public void EmbedFont_TakesAFile()
    {
        using var deck = new FontOps();

        _ = deck.Applied("{ \"op\": \"embedFont\", \"scope\": \"allCharacters\", \"data\": \"" + FontOps.Data(EmbeddingTestFont.Create("From File")) + "\" }");

        EmbeddedFont font = deck.Presentation.Fonts.EmbeddedFonts.Single();
        Assert.AreEqual(("From File", false), (font.Typeface, font.IsSubset));
        Assert.AreEqual(FontEmbeddingScope.AllCharacters, deck.Presentation.Fonts.EmbedScope);
    }

    [TestMethod]
    public void EmbedFont_RefusesAFileThatIsTooLarge()
    {
        using var deck = new FontOps();
        var operation = new EmbedFontOperation { Data = "data:font/ttf;base64," + new string('A', (FontEmbeddingOperations.MaxDataBytes / 3 * 4) + 8) };
        var context = new ValidationContext(deck.Presentation, 0) { Layout = deck.Services };

        FontEmbeddingOperations.Validate(operation, context);

        ValidationError error = context.Errors.Single();
        Assert.AreEqual("PSA1205", error.Code);
        StringAssert.Contains(error.Hint, "67108864", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void RemoveSetAndCompress_ChangeTheEmbeddedFonts()
    {
        using var deck = new FontOps();
        _ = deck.Applied("""{ "op": "embedFont", "typeface": "Kept", "scope": "allCharacters" }""");

        ApplyResult compressed = deck.Applied("""{ "op": "compressEmbeddedFonts" }""");
        Assert.AreEqual("""{"compressed":["Kept"],"kept":[]}""", compressed.Operations[0].Data!.Value.GetRawText());
        Assert.IsTrue(deck.Presentation.Fonts.EmbeddedFonts.Single().IsSubset);

        _ = deck.Applied("""{ "op": "setFontEmbedding", "embedTrueTypeFonts": false, "scope": "allCharacters" }""");
        Assert.AreEqual((false, FontEmbeddingScope.AllCharacters), (deck.Presentation.Fonts.EmbedTrueTypeFonts, deck.Presentation.Fonts.EmbedScope));

        _ = deck.Applied("""{ "op": "removeEmbeddedFont", "typeface": "kept" }""");
        Assert.IsEmpty(deck.Presentation.Fonts.EmbeddedFonts);
    }
}
