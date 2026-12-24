// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Tests.Formats.Ppt.Slides;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>East Asian line-break settings (T22.07.04, FR-PPT-112), written as [MS-PPT] sections 2.9.2 to 2.9.8 lay them out.</summary>
[TestClass]
public sealed class KinsokuMapperTests
{
    private const string Leading = "!%),.";
    private const string Following = "$(";

    [TestMethod]
    [DataRow(0u, false)]
    [DataRow(1u, true)]
    public void Load_LevelsWithoutLists(uint level, bool? strict)
    {
        using Presentation presentation = Deck(Container(level)).Load();

        Assert.IsNull(presentation.Kinsoku);
        Assert.AreEqual(strict, presentation.Settings.StrictFirstAndLastChars);
    }

    [TestMethod]
    public void Load_CustomLevel_HasTheLists()
    {
        using Presentation presentation = Deck(Container(2, PptRecords.CString(0, Leading), PptRecords.CString(1, Following))).Load();

        Assert.AreEqual(Leading, presentation.Kinsoku!.InvalidLineStartChars);
        Assert.AreEqual(Following, presentation.Kinsoku.InvalidLineEndChars);
        Assert.AreEqual("ja-JP", presentation.Kinsoku.Language);
    }

    [TestMethod]
    [DataRow(0x02u, "ko-KR")]
    [DataRow(0x08u, "zh-CN")]
    [DataRow(0x20u, "zh-TW")]
    [DataRow(0x80u, "ja-JP")]
    public void Load_Levels9_TakePrecedenceAndNameTheLanguage(uint levels, string language)
    {
        using Presentation presentation = WithLevels9(levels).Load();

        Assert.AreEqual(language, presentation.Kinsoku!.Language);
        Assert.AreEqual(Leading, presentation.Kinsoku.InvalidLineStartChars);
    }

    [TestMethod]
    [DataRow(0x02u, false)]
    [DataRow(0x42u, true)]
    [DataRow(0x80u, null)]
    public void Load_Levels9_SayWhetherJapaneseIsStrict(uint levels, bool? strict)
    {
        using Presentation presentation = WithLevels9(levels).Load();

        Assert.AreEqual(strict, presentation.Settings.StrictFirstAndLastChars);
    }

    [TestMethod]
    public void Load_WithoutTheAtom_DeclaresNothing()
    {
        using Presentation presentation = Deck(PptRecords.Container(0x0FC8, 2)).Load();

        Assert.IsNull(presentation.Settings.StrictFirstAndLastChars);
    }

    private static PptDeck WithLevels9(uint levels)
    {
        PptDeck deck = Deck(Container(0));
        byte[] kinsoku9 = PptRecords.Container(
            0x0FC8, 2, PptRecords.Atom(0x0FD2, PptRecords.U32(levels), 3), PptRecords.CString(0, Leading), PptRecords.CString(1, Following));
        deck.DocumentRecords.Add(PptRecords.Container(
            0x07D0,
            0,
            PptRecords.Container(
                0x1388, 0, PptRecords.Container(0x138A, 0, PptRecords.CString(0, "___PPT9"), PptRecords.Atom(0x138B, kinsoku9)))));
        return deck;
    }

    private static byte[] Container(uint level, params byte[][] lists)
    {
        return PptRecords.Container(0x0FC8, 2, [PptRecords.Atom(0x0FD2, PptRecords.U32(level), 3), .. lists]);
    }

    private static PptDeck Deck(byte[] kinsoku)
    {
        var deck = new PptDeck();
        deck.DocumentRecords.Add(PptRecords.Container(PptRecords.EnvironmentType, 0, kinsoku));
        return deck;
    }
}
