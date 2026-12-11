// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode;

/// <summary>
/// Spot checks of the tables that tools/UnicodeGen generates into src/PowerSharp.Text/Unicode/Generated (T12.07.02). They
/// prove that the compiled lookups read the arrays the way the generator laid them out; tests/PowerSharp.Tools.Tests
/// (TrieBuilderTests) compares every property for every code point against the UCD.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-100")]
public sealed class UnicodeTablesTests
{
    [TestMethod]
    public void UnicodeVersion_IsTheVersionOfTheGeneratedTables()
    {
        Assert.AreEqual("17.0.0", UnicodeTables.UnicodeVersion);
    }

    [TestMethod]
    [Requirement("NFR-LYT-011")]
    public void TableBytes_StayWithinTheBudget()
    {
        Assert.IsLessThanOrEqualTo(600 * 1024, UnicodeTables.TableBytes);
    }

    [TestMethod]
    public void LatinCapitalA_HasItsProperties()
    {
        Assert.AreEqual(UcdGeneralCategory.UppercaseLetter, UnicodeTables.GetGeneralCategory('A'));
        Assert.AreEqual(UcdScript.Latin, UnicodeTables.GetScript('A'));
        Assert.AreEqual(UcdBidiClass.LeftToRight, UnicodeTables.GetBidiClass('A'));
        Assert.AreEqual(UcdLineBreak.Alphabetic, UnicodeTables.GetLineBreak('A'));
        Assert.AreEqual(UcdEastAsianWidth.Narrow, UnicodeTables.GetEastAsianWidth('A'));
        Assert.AreEqual(UcdWordBreak.ALetter, UnicodeTables.GetWordBreak('A'));
        Assert.AreEqual(UcdGraphemeClusterBreak.Other, UnicodeTables.GetGraphemeClusterBreak('A'));
        Assert.AreEqual(UcdVerticalOrientation.Rotated, UnicodeTables.GetVerticalOrientation('A'));
        Assert.AreEqual(UcdJoiningType.NonJoining, UnicodeTables.GetJoiningType('A'));
        Assert.AreEqual(0, UnicodeTables.GetCanonicalCombiningClass('A'));
        Assert.IsFalse(UnicodeTables.IsExtendedPictographic('A'));
        CollectionAssert.AreEqual(new[] { UcdScript.Latin }, UnicodeTables.GetScriptExtensions('A').ToArray());
    }

    [TestMethod]
    public void HebrewAndArabicLetters_AreRightToLeft()
    {
        Assert.AreEqual(UcdBidiClass.RightToLeft, UnicodeTables.GetBidiClass(0x05D0));
        Assert.AreEqual(UcdScript.Hebrew, UnicodeTables.GetScript(0x05D0));
        Assert.AreEqual(UcdGeneralCategory.OtherLetter, UnicodeTables.GetGeneralCategory(0x05D0));
        Assert.AreEqual(UcdBidiClass.ArabicLetter, UnicodeTables.GetBidiClass(0x0627));
        Assert.AreEqual(UcdJoiningType.RightJoining, UnicodeTables.GetJoiningType(0x0627));
        Assert.AreEqual(UcdJoiningGroup.Alef, UnicodeTables.GetJoiningGroup(0x0627));
    }

    [TestMethod]
    public void Emoji_HaveTheirEmojiProperties()
    {
        Assert.IsTrue(UnicodeTables.IsExtendedPictographic(0x1F600));
        Assert.IsTrue(UnicodeTables.IsEmoji(0x1F600));
        Assert.IsTrue(UnicodeTables.IsEmojiPresentation(0x1F600));
        Assert.AreEqual(UcdEastAsianWidth.Wide, UnicodeTables.GetEastAsianWidth(0x1F600));
        Assert.IsTrue(UnicodeTables.IsEmojiModifier(0x1F3FB));
        Assert.AreEqual(UcdLineBreak.EModifier, UnicodeTables.GetLineBreak(0x1F3FB));
        Assert.IsTrue(UnicodeTables.IsEmojiModifierBase(0x1F44D));
        Assert.IsTrue(UnicodeTables.IsRegionalIndicator(0x1F1E6));
        Assert.AreEqual(UcdGraphemeClusterBreak.RegionalIndicator, UnicodeTables.GetGraphemeClusterBreak(0x1F1E6));
        Assert.IsTrue(UnicodeTables.IsEmojiComponent(0x200D));
        Assert.IsFalse(UnicodeTables.IsEmoji('A'));
    }

    [TestMethod]
    public void MarksAndIndicCharacters_HaveTheirShapingProperties()
    {
        Assert.AreEqual(230, UnicodeTables.GetCanonicalCombiningClass(0x0301));
        Assert.AreEqual(UcdGeneralCategory.NonspacingMark, UnicodeTables.GetGeneralCategory(0x0301));
        Assert.AreEqual(UcdBidiClass.NonspacingMark, UnicodeTables.GetBidiClass(0x0301));
        Assert.AreEqual(UcdGraphemeClusterBreak.Extend, UnicodeTables.GetGraphemeClusterBreak(0x0301));
        Assert.AreEqual(UcdIndicConjunctBreak.Extend, UnicodeTables.GetIndicConjunctBreak(0x0301));
        Assert.AreEqual(9, UnicodeTables.GetCanonicalCombiningClass(0x094D));
        Assert.AreEqual(UcdIndicConjunctBreak.Linker, UnicodeTables.GetIndicConjunctBreak(0x094D));
        Assert.AreEqual(UcdIndicSyllabicCategory.Virama, UnicodeTables.GetIndicSyllabicCategory(0x094D));
        Assert.AreEqual(UcdIndicSyllabicCategory.Consonant, UnicodeTables.GetIndicSyllabicCategory(0x0915));
        Assert.AreEqual(UcdIndicConjunctBreak.Consonant, UnicodeTables.GetIndicConjunctBreak(0x0915));
        Assert.AreEqual(UcdScript.Devanagari, UnicodeTables.GetScript(0x0915));
        Assert.AreEqual(UcdIndicPositionalCategory.Left, UnicodeTables.GetIndicPositionalCategory(0x093F));
        Assert.IsTrue(UnicodeTables.IsFullCompositionExclusion(0x0958));
        Assert.AreEqual(UcdHangulSyllableType.LeadingJamo, UnicodeTables.GetHangulSyllableType(0x1100));
        Assert.AreEqual(UcdHangulSyllableType.LVSyllable, UnicodeTables.GetHangulSyllableType(0xAC00));
    }

    [TestMethod]
    public void HanAndIgnorables_HaveTheirProperties()
    {
        Assert.AreEqual(UcdScript.Han, UnicodeTables.GetScript(0x4E00));
        Assert.AreEqual(UcdEastAsianWidth.Wide, UnicodeTables.GetEastAsianWidth(0x4E00));
        Assert.AreEqual(UcdVerticalOrientation.Upright, UnicodeTables.GetVerticalOrientation(0x4E00));
        Assert.AreEqual(UcdLineBreak.Ideographic, UnicodeTables.GetLineBreak(0x4E00));
        Assert.IsTrue(UnicodeTables.IsDefaultIgnorableCodePoint(0x200B));
        Assert.AreEqual(UcdLineBreak.ZWSpace, UnicodeTables.GetLineBreak(0x200B));
        Assert.AreEqual(UcdBidiClass.BoundaryNeutral, UnicodeTables.GetBidiClass(0x200B));
        Assert.AreEqual(UcdGeneralCategory.Format, UnicodeTables.GetGeneralCategory(0xE0001));
        Assert.AreEqual(UcdGeneralCategory.Unassigned, UnicodeTables.GetGeneralCategory(0x10FFFF));
        Assert.AreEqual(UcdGeneralCategory.Unassigned, UnicodeTables.GetGeneralCategory(0x50000));
    }

    [TestMethod]
    public void Brackets_HavePairsAndMirrors()
    {
        Assert.AreEqual(UcdBidiPairedBracketType.Open, UnicodeTables.GetBidiPairedBracketType('('));
        Assert.AreEqual(UcdBidiPairedBracketType.Close, UnicodeTables.GetBidiPairedBracketType(')'));
        Assert.AreEqual(UcdBidiPairedBracketType.None, UnicodeTables.GetBidiPairedBracketType('<'));
        Assert.IsTrue(UnicodeTables.IsBidiMirrored('('));
        Assert.IsTrue(UnicodeTables.TryGetBidiMirroringGlyph('(', out int mirror));
        Assert.AreEqual(')', mirror);
        Assert.IsTrue(UnicodeTables.TryGetBidiPairedBracket(')', out int pair));
        Assert.AreEqual('(', pair);
        Assert.IsTrue(UnicodeTables.TryGetBidiMirroringGlyph('<', out int greater));
        Assert.AreEqual('>', greater);
        Assert.IsFalse(UnicodeTables.TryGetBidiPairedBracket('<', out int none));
        Assert.AreEqual('<', none);
        Assert.IsFalse(UnicodeTables.TryGetBidiMirroringGlyph('A', out _));
    }

    [TestMethod]
    public void ScriptExtensions_ListEveryScriptOfSharedCharacters()
    {
        Assert.AreEqual(UcdScript.Common, UnicodeTables.GetScript(0x3001));
        CollectionAssert.IsSubsetOf(new[] { UcdScript.Han, UcdScript.Hiragana }, UnicodeTables.GetScriptExtensions(0x3001).ToArray());
        CollectionAssert.IsSubsetOf(new[] { UcdScript.Arabic, UcdScript.Syriac }, UnicodeTables.GetScriptExtensions(0x0640).ToArray());
        CollectionAssert.IsSubsetOf(new[] { UcdScript.Arabic, UcdScript.Thaana }, UnicodeTables.GetScriptExtensions(0x0660).ToArray());
        CollectionAssert.AreEqual(new[] { UcdScript.Hebrew }, UnicodeTables.GetScriptExtensions(0x05D0).ToArray());
    }

    [TestMethod]
    public void Lookups_OutsideTheCodeSpace_Throw()
    {
        Assert.ThrowsExactly<IndexOutOfRangeException>(() => UnicodeTables.GetGeneralCategory(0x110000));
        Assert.ThrowsExactly<IndexOutOfRangeException>(() => UnicodeTables.GetBidiClass(-1));
    }
}
