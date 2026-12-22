// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The labels of every automatic numbering scheme against what PowerPoint 2019 (16.0 build 20625) draws for them (T11.06.04). The deck
/// team-authored/numbering-labels has one slide for each scheme, in the order of the values of <c>Bullet.Style</c>, and one paragraph
/// for each value of TR-TXT-005. The expected strings are the text of PowerPoint's EMF export; its Arabic glyphs and the Wingdings
/// circled digits are written as the Unicode characters that they show.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-TXT-005")]
public sealed class NumberingLabelReferenceTests
{
    private static readonly int[] s_values = [1, 2, 9, 10, 20, 21, 26, 27, 49, 50, 51, 99, 100, 3999, 4000, 32767];

    [TestMethod]
    [DataRow(AutoNumberScheme.AlphaLcPeriod, new[] { "a.", "b.", "i.", "j.", "t.", "u.", "z.", "aa.", "ww.", "xx.", "yy.", "uuuu.", "vvvv.", "uuuu.", "vvvv.", "g." })]
    [DataRow(AutoNumberScheme.AlphaUcPeriod, new[] { "A.", "B.", "I.", "J.", "T.", "U.", "Z.", "AA.", "WW.", "XX.", "YY.", "UUUU.", "VVVV.", "UUUU.", "VVVV.", "G." })]
    [DataRow(AutoNumberScheme.ArabicParenR, new[] { "1)", "2)", "9)", "10)", "20)", "21)", "26)", "27)", "49)", "50)", "51)", "99)", "100)", "3999)", "4000)", "32767)" })]
    [DataRow(AutoNumberScheme.ArabicPeriod, new[] { "1.", "2.", "9.", "10.", "20.", "21.", "26.", "27.", "49.", "50.", "51.", "99.", "100.", "3999.", "4000.", "32767." })]
    [DataRow(AutoNumberScheme.RomanLcParenBoth, new[] { "(i)", "(ii)", "(ix)", "(x)", "(xx)", "(xxi)", "(xxvi)", "(xxvii)", "(xlix)", "(l)", "(li)", "(xcix)", "(c)", "(mmmcmxcix)", "(mmmm)", "(mmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmdcclxvii)" })]
    [DataRow(AutoNumberScheme.RomanLcParenR, new[] { "i)", "ii)", "ix)", "x)", "xx)", "xxi)", "xxvi)", "xxvii)", "xlix)", "l)", "li)", "xcix)", "c)", "mmmcmxcix)", "mmmm)", "mmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmdcclxvii)" })]
    [DataRow(AutoNumberScheme.RomanLcPeriod, new[] { "i.", "ii.", "ix.", "x.", "xx.", "xxi.", "xxvi.", "xxvii.", "xlix.", "l.", "li.", "xcix.", "c.", "mmmcmxcix.", "mmmm.", "mmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmmdcclxvii." })]
    [DataRow(AutoNumberScheme.RomanUcPeriod, new[] { "I.", "II.", "IX.", "X.", "XX.", "XXI.", "XXVI.", "XXVII.", "XLIX.", "L.", "LI.", "XCIX.", "C.", "MMMCMXCIX.", "MMMM.", "MMMMMMMMMMMMMMMMMMMMMMMMMMMMMMMMDCCLXVII." })]
    [DataRow(AutoNumberScheme.AlphaLcParenBoth, new[] { "(a)", "(b)", "(i)", "(j)", "(t)", "(u)", "(z)", "(aa)", "(ww)", "(xx)", "(yy)", "(uuuu)", "(vvvv)", "(uuuu)", "(vvvv)", "(g)" })]
    [DataRow(AutoNumberScheme.AlphaLcParenR, new[] { "a)", "b)", "i)", "j)", "t)", "u)", "z)", "aa)", "ww)", "xx)", "yy)", "uuuu)", "vvvv)", "uuuu)", "vvvv)", "g)" })]
    [DataRow(AutoNumberScheme.AlphaUcParenBoth, new[] { "(A)", "(B)", "(I)", "(J)", "(T)", "(U)", "(Z)", "(AA)", "(WW)", "(XX)", "(YY)", "(UUUU)", "(VVVV)", "(UUUU)", "(VVVV)", "(G)" })]
    [DataRow(AutoNumberScheme.AlphaUcParenR, new[] { "A)", "B)", "I)", "J)", "T)", "U)", "Z)", "AA)", "WW)", "XX)", "YY)", "UUUU)", "VVVV)", "UUUU)", "VVVV)", "G)" })]
    [DataRow(AutoNumberScheme.ArabicParenBoth, new[] { "(1)", "(2)", "(9)", "(10)", "(20)", "(21)", "(26)", "(27)", "(49)", "(50)", "(51)", "(99)", "(100)", "(3999)", "(4000)", "(32767)" })]
    [DataRow(AutoNumberScheme.ArabicPlain, new[] { "1", "2", "9", "10", "20", "21", "26", "27", "49", "50", "51", "99", "100", "3999", "4000", "32767" })]
    [DataRow(AutoNumberScheme.RomanUcParenBoth, new[] { "(I)", "(II)", "(IX)", "(X)", "(XX)", "(XXI)", "(XXVI)", "(XXVII)", "(XLIX)", "(L)", "(LI)", "(XCIX)", "(C)", "(MMMCMXCIX)", "(MMMM)", "(MMMMMMMMMMMMMMMMMMMMMMMMMMMMMMMMDCCLXVII)" })]
    [DataRow(AutoNumberScheme.RomanUcParenR, new[] { "I)", "II)", "IX)", "X)", "XX)", "XXI)", "XXVI)", "XXVII)", "XLIX)", "L)", "LI)", "XCIX)", "C)", "MMMCMXCIX)", "MMMM)", "MMMMMMMMMMMMMMMMMMMMMMMMMMMMMMMMDCCLXVII)" })]
    [DataRow(AutoNumberScheme.Ea1ChsPlain, new[] { "一", "二", "九", "十", "二十", "二十一", "二十六", "二十七", "四十九", "五十", "五十一", "九十九", "一○○", "三九九九", "四○○○", "三二七六七" })]
    [DataRow(AutoNumberScheme.Ea1ChsPeriod, new[] { "一.", "二.", "九.", "十.", "二十.", "二十一.", "二十六.", "二十七.", "四十九.", "五十.", "五十一.", "九十九.", "一○○.", "三九九九.", "四○○○.", "三二七六七." })]
    [DataRow(AutoNumberScheme.CircleNumDbPlain, new[] { "①", "②", "⑨", "⑩", "⑳", "21", "26", "27", "49", "50", "51", "99", "100", "3999", "4000", "32767" })]
    [DataRow(AutoNumberScheme.CircleNumWdWhitePlain, new[] { "➀", "➁", "➈", "➉", "➉", "➀", "➅", "➆", "➈", "➉", "➀", "➈", "➉", "➈", "➉", "➆" })]
    [DataRow(AutoNumberScheme.CircleNumWdBlackPlain, new[] { "❶", "❷", "❾", "❿", "❿", "❶", "❻", "❼", "❾", "❿", "❶", "❾", "❿", "❾", "❿", "❼" })]
    [DataRow(AutoNumberScheme.Ea1ChtPlain, new[] { "一", "二", "九", "十", "二○", "二一", "二六", "二七", "四九", "五○", "五一", "九九", "一○○", "三九九九", "四○○○", "三二七六七" })]
    [DataRow(AutoNumberScheme.Ea1ChtPeriod, new[] { "一.", "二.", "九.", "十.", "二○.", "二一.", "二六.", "二七.", "四九.", "五○.", "五一.", "九九.", "一○○.", "三九九九.", "四○○○.", "三二七六七." })]
    [DataRow(AutoNumberScheme.Arabic2Minus, new[] { "أ-", "ب-", "ط-", "ي-", "ر-", "ش-", "ض-", "غ-", "شش-", "تت-", "ثث-", "سسسس-", "عععع-", "ثثث-", "خخخ-", "ززززززززز-" })]
    [DataRow(AutoNumberScheme.Arabic1Minus, new[] { "أ-", "ب-", "ذ-", "ر-", "ف-", "ق-", "ه-", "و-", "قق-", "كك-", "لل-", "ضضضض-", "طططط-", "للل-", "ممم-", "خخخخخخخخخ-" })]
    [DataRow(AutoNumberScheme.Hebrew2Minus, new[] { "א-", "ב-", "ט-", "י-", "ר-", "ש-", "תד-", "תה-", "תתה-", "תתו-", "תתז-", "תתתתכ-", "תתתתל-", "תתתמ-", "תתתנ-", "תתתתתתתתתתכ-" })]
    [DataRow(AutoNumberScheme.Ea1JpnKorPlain, new[] { "一", "二", "九", "一○", "二○", "二一", "二六", "二七", "四九", "五○", "五一", "九九", "一○○", "三九九九", "四○○○", "三二七六七" })]
    [DataRow(AutoNumberScheme.Ea1JpnKorPeriod, new[] { "一.", "二.", "九.", "一○.", "二○.", "二一.", "二六.", "二七.", "四九.", "五○.", "五一.", "九九.", "一○○.", "三九九九.", "四○○○.", "三二七六七." })]
    [DataRow(AutoNumberScheme.ArabicDbPlain, new[] { "１", "２", "９", "１０", "２０", "２１", "２６", "２７", "４９", "５０", "５１", "９９", "１００", "３９９９", "４０００", "３２７６７" })]
    [DataRow(AutoNumberScheme.ArabicDbPeriod, new[] { "１．", "２．", "９．", "１０．", "２０．", "２１．", "２６．", "２７．", "４９．", "５０．", "５１．", "９９．", "１００．", "３９９９．", "４０００．", "３２７６７．" })]
    [DataRow(AutoNumberScheme.ThaiAlphaPeriod, new[] { "ก.", "ข.", "ฌ.", "ญ.", "ท.", "ธ.", "ฝ.", "พ.", "ซซ.", "ฌฌ.", "ญญ.", "ดดด.", "ตตต.", "ดดด.", "ตตต.", "ช." })]
    [DataRow(AutoNumberScheme.ThaiAlphaParenR, new[] { "ก)", "ข)", "ฌ)", "ญ)", "ท)", "ธ)", "ฝ)", "พ)", "ซซ)", "ฌฌ)", "ญญ)", "ดดด)", "ตตต)", "ดดด)", "ตตต)", "ช)" })]
    [DataRow(AutoNumberScheme.ThaiAlphaParenBoth, new[] { "(ก)", "(ข)", "(ฌ)", "(ญ)", "(ท)", "(ธ)", "(ฝ)", "(พ)", "(ซซ)", "(ฌฌ)", "(ญญ)", "(ดดด)", "(ตตต)", "(ดดด)", "(ตตต)", "(ช)" })]
    [DataRow(AutoNumberScheme.ThaiNumPeriod, new[] { "๑.", "๒.", "๙.", "๑๐.", "๒๐.", "๒๑.", "๒๖.", "๒๗.", "๔๙.", "๕๐.", "๕๑.", "๙๙.", "๑๐๐.", "๓๙๙๙.", "๔๐๐๐.", "๓๒๗๖๗." })]
    [DataRow(AutoNumberScheme.ThaiNumParenR, new[] { "๑)", "๒)", "๙)", "๑๐)", "๒๐)", "๒๑)", "๒๖)", "๒๗)", "๔๙)", "๕๐)", "๕๑)", "๙๙)", "๑๐๐)", "๓๙๙๙)", "๔๐๐๐)", "๓๒๗๖๗)" })]
    [DataRow(AutoNumberScheme.ThaiNumParenBoth, new[] { "(๑)", "(๒)", "(๙)", "(๑๐)", "(๒๐)", "(๒๑)", "(๒๖)", "(๒๗)", "(๔๙)", "(๕๐)", "(๕๑)", "(๙๙)", "(๑๐๐)", "(๓๙๙๙)", "(๔๐๐๐)", "(๓๒๗๖๗)" })]
    [DataRow(AutoNumberScheme.HindiAlphaPeriod, new[] { "अ.", "आ.", "ऍ.", "ऎ.", "ईई.", "उउ.", "ऎऎ.", "एए.", "अअअअ.", "आआआआ.", "इइइइ.", "इइइइइइइ.", "ईईईईईईई.", "इइइइइइइ.", "ईईईईईईई.", "ऋ." })]
    [DataRow(AutoNumberScheme.HindiNumPeriod, new[] { "१.", "२.", "९.", "१०.", "२०.", "२१.", "२६.", "२७.", "४९.", "५०.", "५१.", "९९.", "१००.", "३९९९.", "४०००.", "३२७६७." })]
    [DataRow(AutoNumberScheme.Ea1JpnChsDbPeriod, new[] { "一．", "二．", "九．", "一○．", "二○．", "二一．", "二六．", "二七．", "四九．", "五○．", "五一．", "九九．", "一○○．", "三九九九．", "四○○○．", "三二七六七．" })]
    [DataRow(AutoNumberScheme.HindiNumParenR, new[] { "१)", "२)", "९)", "१०)", "२०)", "२१)", "२६)", "२७)", "४९)", "५०)", "५१)", "९९)", "१००)", "३९९९)", "४०००)", "३२७६७)" })]
    [DataRow(AutoNumberScheme.HindiAlpha1Period, new[] { "क.", "ख.", "झ.", "ञ.", "न.", "प.", "य.", "र.", "णण.", "तत.", "थथ.", "शशश.", "षषष.", "शशश.", "षषष.", "छ." })]
    public void Labels_AreThoseOfPowerPoint(AutoNumberScheme scheme, string[] expected)
    {
        using Presentation presentation = NumberingReferenceDeck.Load("numbering-labels");
        Slide? slide = presentation.Slides.SingleOrDefault(
            candidate => NumberingReferenceDeck.Paragraphs(candidate)[0].GetEffectiveBullet().Scheme == scheme);

        Assert.IsNotNull(slide);
        IReadOnlyList<Paragraph> paragraphs = NumberingReferenceDeck.Paragraphs(slide);
        CollectionAssert.AreEqual(s_values, paragraphs.Select(static paragraph => paragraph.GetEffectiveBullet().StartAt).ToArray());

        CollectionAssert.AreEqual(expected, paragraphs.Select(static paragraph => paragraph.GetEffectiveBullet().Label).ToArray());
    }
}
