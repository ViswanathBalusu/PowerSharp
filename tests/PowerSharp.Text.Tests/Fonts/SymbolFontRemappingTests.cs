// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The remapping table of the symbol fonts (T12.02.08, FR-LYT-072, chapter 12 section 6.6). The expected code points are read off the
/// published tables that the data file names: the glyph table of Unicode's L2/12-368 for Wingdings, Wingdings 2, Wingdings 3 and
/// Webdings (the glyph identifier w-1xxx is the character code in decimal, so w-1167 is 0xA7), and the Adobe Symbol table for Symbol.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SymbolFontRemappingTests
{
    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Table_HasTheFiveSymbolFontsOfSection66()
    {
        Assert.AreEqual("Symbol,Webdings,Wingdings,Wingdings 2,Wingdings 3", string.Join(",", SymbolFontRemapping.Families.Order(StringComparer.Ordinal)));
        foreach (string family in SymbolFontRemapping.Families)
        {
            Assert.IsTrue(SymbolFontRemapping.IsRemapped(family), family);
            Assert.IsTrue(SymbolFontRemapping.Count(family) > 150, family);
        }

        Assert.IsFalse(SymbolFontRemapping.IsRemapped("Calibri"));
        Assert.AreEqual(0, SymbolFontRemapping.Count("Calibri"));
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    [DataRow("Wingdings", 0xA7, 0x25AA)]
    [DataRow("Wingdings", 0xD8, 0x2B9A)]
    [DataRow("Wingdings", 0xFC, 0x2713)]
    [DataRow("Wingdings", 0x21, 0x1F589)]
    [DataRow("Wingdings", 0x6C, 0x26AB)]
    [DataRow("Wingdings", 0x6E, 0x25FC)]
    [DataRow("Wingdings", 0x9F, 0x2022)]
    [DataRow("Wingdings", 0x20, 0x20)]
    [DataRow("Wingdings 2", 0x21, 0x1F58A)]
    [DataRow("Wingdings 2", 0x52, 0x2611)]
    [DataRow("Wingdings 2", 0x54, 0x2612)]
    [DataRow("Wingdings 3", 0x21, 0x2B60)]
    [DataRow("Wingdings 3", 0x22, 0x2B62)]
    [DataRow("Webdings", 0x21, 0x1F577)]
    [DataRow("Webdings", 0x61, 0x2714)]
    [DataRow("Symbol", 0x61, 0x03B1)]
    [DataRow("Symbol", 0x22, 0x2200)]
    [DataRow("Symbol", 0xA0, 0x20AC)]
    [DataRow("Symbol", 0xB7, 0x2022)]
    [DataRow("Symbol", 0xE5, 0x2211)]
    [DataRow("Symbol", 0xE6, 0x239B)]
    [DataRow("Symbol", 0xFE, 0x23AD)]
    [DataRow("Symbol", 0x60, 0x203E)]
    [DataRow("Symbol", 0x30, 0x30)]
    public void TryMap_GivesThePublishedCodePoint(string family, int code, int expected)
    {
        Assert.IsTrue(SymbolFontRemapping.TryMap(family, code, out int plain), "The character code itself.");
        Assert.AreEqual(expected, plain);
        Assert.IsTrue(SymbolFontRemapping.TryMap(family, 0xF000 + code, out int privateUse), "The private-use form of the Windows symbol cmap.");
        Assert.AreEqual(expected, privateUse);
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void TryMap_ACharacterWithoutAnEntry_IsLeftAlone()
    {
        // Wingdings 0xFF (the Windows logo) was not proposed for encoding; U+0100, U+EFFF, U+F100 and U+001F are no symbol codes.
        Assert.IsFalse(SymbolFontRemapping.TryMap("Wingdings", 0xFF, out int mapped));
        Assert.AreEqual(0xFF, mapped);
        foreach (int codePoint in new[] { 0x1F, 0x100, 0xEFFF, 0xF100, 0xF01F, 0x1F600 })
        {
            Assert.IsFalse(SymbolFontRemapping.TryMap("Wingdings", codePoint, out mapped), codePoint.ToString("X"));
            Assert.AreEqual(codePoint, mapped);
        }

        Assert.IsFalse(SymbolFontRemapping.TryMap("Calibri", 0xA7, out mapped));
        Assert.AreEqual(0xA7, mapped);
        Assert.ThrowsExactly<ArgumentNullException>(() => SymbolFontRemapping.TryMap(null!, 0xA7, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void TryMap_FamilyNamesIgnoreCaseAndSurroundingSpaces()
    {
        Assert.IsTrue(SymbolFontRemapping.TryMap("  WINGDINGS 2 ", 0x21, out int mapped));
        Assert.AreEqual(0x1F58A, mapped);
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Map_ReplacesTheCharactersWithAnEntry_AndKeepsTheOthers()
    {
        // "§" is the small black square, "\u0100" stays, a high-plane result takes two UTF-16 units.
        Assert.AreEqual("\u25AA\u0100\U0001F589", SymbolFontRemapping.Map("Wingdings", "\u00A7\u0100!"));
        Assert.AreEqual("\u25AA\u25AA", SymbolFontRemapping.Map("Wingdings", "\uF0A7\u00A7"));
        Assert.IsNull(SymbolFontRemapping.Map("Wingdings", "\u0100\u00FF"), "No entry: the text is used as it is.");
        Assert.IsNull(SymbolFontRemapping.Map("Calibri", "\u00A7"));
        Assert.IsNull(SymbolFontRemapping.Map("Wingdings", default));
        Assert.IsNull(SymbolFontRemapping.Map("Wingdings", "\U0001F1E6"), "A surrogate pair in the text is never taken for symbol codes.");
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Table_EveryValueIsAUnicodeScalar_AndNoPrivateUseCharacterIsLeft()
    {
        foreach (string family in SymbolFontRemapping.Families)
        {
            for (int code = SymbolFontRemapping.FirstCode; code <= SymbolFontRemapping.LastCode; code++)
            {
                if (SymbolFontRemapping.TryMap(family, code, out int mapped))
                {
                    Assert.IsTrue(Rune.IsValid(mapped), family + " " + code.ToString("X"));
                    Assert.IsFalse(mapped is >= 0xE000 and <= 0xF8FF, family + " " + code.ToString("X") + " maps to the private-use area.");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Table_NoTwoCodesOfOneWingdingsOrWebdingsFontMapToTheSameCharacter()
    {
        // The published tables give each glyph of one of these fonts its own character (L2/12-368 section 2). The Symbol table is not
        // included: the serif and sans-serif registered, copyright and trade mark signs share a character.
        foreach (string family in new[] { "Wingdings", "Wingdings 2", "Wingdings 3", "Webdings" })
        {
            var seen = new Dictionary<int, int>();
            for (int code = SymbolFontRemapping.FirstCode; code <= SymbolFontRemapping.LastCode; code++)
            {
                if (SymbolFontRemapping.TryMap(family, code, out int mapped))
                {
                    Assert.IsTrue(seen.TryAdd(mapped, code), $"{family}: codes {seen.GetValueOrDefault(mapped):X} and {code:X} both map to U+{mapped:X4}.");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Parse_ReadsTheFormatOfTheDataFile_AndRejectsDamage()
    {
        string json = """{ "schema": 1, "sources": ["x"], "fonts": { "Test": { "21": "25AA", "FF": "1F600" } } }""";
        System.Collections.Frozen.FrozenDictionary<string, int[]> table = SymbolFontRemapping.Parse(Encoding.UTF8.GetBytes(json));

        Assert.AreEqual(1, table.Count);
        Assert.AreEqual(0x25AA, table["test"][0x21 - SymbolFontRemapping.FirstCode]);
        Assert.AreEqual(0x1F600, table["Test"][0xFF - SymbolFontRemapping.FirstCode]);

        foreach (string broken in new[]
        {
            string.Empty,
            "[]",
            """{ "fonts": { "T": { "21": "D800" } } }""",
            """{ "fonts": { "T": { "1F": "25AA" } } }""",
            """{ "fonts": { "T": { "100": "25AA" } } }""",
            """{ "fonts": { "T": { "21": "110000" } } }""",
            """{ "fonts": { "T": { "21": "zz" } } }""",
            """{ "fonts": { "T": { "21": "25AA" """,
        })
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => SymbolFontRemapping.Parse(Encoding.UTF8.GetBytes(broken)), broken);
        }
    }
}
