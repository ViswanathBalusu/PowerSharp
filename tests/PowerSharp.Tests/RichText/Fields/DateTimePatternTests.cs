// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Fields;

/// <summary>
/// T11.07.02 and T11.07.03: the date and time patterns by language. The expected texts are what PowerPoint 16.0 build 20625 wrote on 2026-12-22 at 03:06:32
/// (docs/research/field-patterns). Where PowerPoint wrote another calendar or native digits, the Gregorian value with ASCII digits is expected (spec 11 open question 4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-164")]
public sealed class DateTimePatternTests
{
    private static readonly DateTime s_observed = new(2026, 12, 22, 3, 6, 32);

    // Where the text of the library differs from that of PowerPoint only because the names come from Unicode CLDR (S11.07, criterion 2).
    private static readonly Dictionary<(string Tag, int Format), string> s_cldrNames = new()
    {
        [("pt-BR", 5)] = "22-dez.-26",
        [("pt-BR", 7)] = "dez.-26",
        [("pt-PT", 5)] = "22-dez.-26",
        [("pt-PT", 7)] = "dez.-26",
        [("sv-SE", 5)] = "22 dec. -26",
        [("fi-FI", 2)] = "tiistaina 22. joulukuu 2026",
        [("fi-FI", 5)] = "22-joulu-26",
        [("fi-FI", 7)] = "joulu-26",
        [("ru-RU", 5)] = "22-дек.-26",
        [("ru-RU", 7)] = "дек.-26",
        [("uk-UA", 5)] = "22-груд.-26",
        [("uk-UA", 7)] = "груд.-26",
        [("hi-IN", 9)] = "म\u0902गलवार, 22 दिस\u0902बर 2026",
        [("hi-IN", 10)] = "22-दिस\u0902बर-2026",
        [("hi-IN", 11)] = "दिस\u0902बर-26",
        [("vi-VN", 2)] = "Thứ Ba, 22 tháng 12 2026",
        [("vi-VN", 3)] = "22 tháng 12 2026",
        [("vi-VN", 5)] = "22-thg 12-26",
        [("vi-VN", 6)] = "22-tháng 12-26",
        [("vi-VN", 7)] = "thg 12-26",
    };

    [TestMethod]
    [DataRow("en-US",
        "12/22/2026", "Tuesday, December 22, 2026", "22 December 2026", "December 22, 2026", "22-Dec-26", "December 26", "Dec-26", "12/22/2026 3:06 AM", "12/22/2026 3:06:32 AM", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("en-GB",
        "22/12/2026", "Tuesday, 22 December 2026", "22 December, 2026", "22 December 2026", "22-Dec-26", "December 26", "Dec-26", "22/12/2026 03:06", "22/12/2026 03:06:32", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("en-AU",
        "22/12/2026", "Tuesday, 22 December 2026", "22 December, 2026", "22 December 2026", "22-Dec-26", "December 26", "Dec-26", "22/12/2026 3:06 AM", "22/12/2026 3:06:32 AM", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("en-CA",
        "2026-12-22", "Tuesday, December 22, 2026", "22 December 2026", "December 22, 2026", "26-Dec-22", "December 26", "Dec-26", "2026-12-22 3:06 AM", "2026-12-22 3:06:32 AM", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("de-DE",
        "22.12.2026", "Dienstag, 22. Dezember 2026", "22/12/26", "22. Dezember 2026", "26-12-22", "Dezember 26", "Dez-26", "22.12.2026 03:06", "22.12.2026 03:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("de-CH",
        "22.12.2026", "Dienstag, 22. Dezember 2026", "22/12/26", "22. Dezember 2026", "26-12-22", "Dezember 26", "Dez-26", "22.12.2026 03:06", "22.12.2026 03:06:32", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("fr-FR",
        "22/12/2026", "mardi 22 décembre 2026", "22.12.26", "22 décembre 2026", "22-déc.-26", "décembre 26", "déc.-26", "22/12/2026 03:06", "22/12/2026 03:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("fr-CA",
        "2026-12-22", "mardi, 22 décembre 2026", "26/12/22", "22 décembre 2026", "26-déc.-22", "décembre 26", "déc.-26", "2026-12-22 03:06", "2026-12-22 03:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("es-ES",
        "22/12/2026", "martes, 22 de diciembre de 2026", "22.12.26", "22 de diciembre de 2026", "22-dic.-26", "diciembre de 2026", "dic.-26", "22/12/2026 3:06", "22/12/2026 3:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("es-MX",
        "22/12/2026", "martes, 22 de diciembre de 2026", "22.12.26", "22 de diciembre de 2026", "22-dic.-26", "diciembre de 2026", "dic.-26", "22/12/2026 03:06 a. m.", "22/12/2026 03:06:32 a. m.", "03:06", "03:06:32", "3:06 a. m.", "3:06:32 a. m.")]
    [DataRow("it-IT",
        "22/12/2026", "martedì 22 dicembre 2026", "dic. ’26", "22 dicembre 2026", "22-12.-26", "dicembre ’26", "dic-26", "22/12/2026 03:06", "22/12/2026 03:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("pt-BR",
        "22/12/2026", "terça-feira, 22 de dezembro de 2026", "22.12.26", "22 de dezembro de 2026", "22-dez-26", "dezembro de 26", "dez-26", "22/12/2026 03:06", "22/12/2026 03:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("pt-PT",
        "22/12/2026", "terça-feira, 22 de dezembro de 2026", "22.12.26", "22 de dezembro de 2026", "22-dez-26", "dezembro de 26", "dez-26", "22/12/2026 03:06", "22/12/2026 03:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("nl-NL",
        "22-12-2026", "dinsdag 22 december 2026", "22/12/26", "22 december 2026", "22-dec-26", "december ’26", "dec-26", "22-12-2026 03:06", "22-12-2026 03:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("sv-SE",
        "2026-12-22", "tisdag den 22 december 2026", "26-12-22", "22 december 2026", "22 dec -26", "december 2026", "den 22 december 2026", "2026-12-22 03:06", "26-12-22 03:06", "03:06", "03:06:32", "3.06 ", "3.06")]
    [DataRow("da-DK",
        "22-12-2026", "22. december 2026", "22.12.2026", "26-12-22", "december 2026", "22.12.2026", "22/12 2026", "22-12-2026 03:06", "22-12-2026 03:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("nb-NO",
        "22.12.2026", "tirsdag 22. desember 2026", "2026.12.22", "22. desember 2026", "22. des. 2026", "desember 26", "22. des.", "22.12.2026 03:06", "22.12.2026 03:06:32", "03:06", "03:06:32", "3:06 a.m.", "3:06:32 a.m.")]
    [DataRow("fi-FI",
        "22.12.2026", "tiistai 22. joulukuu 2026", "22/12/26", "22. joulukuu 2026", "22-jouluk-26", "joulukuu 26", "jouluk-26", "22.12.2026 3.06", "22.12.2026 3.06.32", "03.06", "03.06.32", "3.06 ap.", "3.06.32 ap.")]
    [DataRow("pl-PL",
        "22.12.2026", "wtorek, 22 grudnia 2026", "22/12/26", "22 grudnia 2026", "22-gru-26", "grudzień 26", "gru-26", "22.12.2026 03:06", "22.12.2026 03:06:32", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("cs-CZ",
        "22.12.2026", "úterý 22. prosince 2026", "22/12/26", "22. prosince 2026", "22-pro-26", "prosinec ’26", "pro-26", "22.12.2026 3:06", "22.12.2026 3:06:32", "03:06", "03:06:32", "3:06 dop.", "3:06:32 dop.")]
    [DataRow("sk-SK",
        "22. 12. 2026", "utorok 22. decembra 2026", "22/12/26", "22. decembra 2026", "22-dec-26", "december 26", "dec-26", "22. 12. 2026 3:06", "22. 12. 2026 3:06:32", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("hu-HU",
        "2026. 12. 22.", "2026. december 22., kedd", "’26 dec.", "2026. december 22.", "26-dec.-22", "’26 december", "dec.-26", "2026. 12. 22. 3:06", "2026. 12. 22. 3:06:32", "03:06", "03:06:32", "de. 3:06", "de. 3:06:32")]
    [DataRow("ro-RO",
        "22.12.2026", "marți, 22 decembrie 2026", "22/12/26", "22 decembrie 2026", "22-dec.-26", "decembrie 26", "dec.-26", "22.12.2026 03:06", "22.12.2026 03:06:32", "03:06", "03:06:32", "3:06 a.m.", "3:06:32 a.m.")]
    [DataRow("bg-BG",
        "22.12.2026 г.", "вторник, 22 декември 2026 г.", "22/12/26", "22 декември 2026 г.", "22-дек-26", "декември 26 г", "дек-26", "22.12.2026 г. 3:06", "22.12.2026 г. 3:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("el-GR",
        "22/12/2026", "Τρίτη, 22 Δεκεμβρίου 2026", "22.12.26", "22 Δεκεμβρίου 2026", "22-Δεκ-26", "Δεκέμβριος 26", "Δεκ-26", "22/12/2026 3:06 πμ", "22/12/2026 3:06:32 πμ", "03:06", "03:06:32", "3:06 πμ", "3:06:32 πμ")]
    [DataRow("tr-TR",
        "22.12.2026", "22 Aralık 2026 Salı", "22/12/26", "22 Aralık 2026", "22-Ara-26", "Aralık 26", "Ara-26", "22.12.2026 03:06", "22.12.2026 03:06:32", "03:06", "03:06:32", "3:06 ÖÖ", "3:06:32 ÖÖ")]
    [DataRow("ru-RU",
        "22.12.2026", "вторник, 22 декабря 2026 г.", "22/12/26", "22 декабря 2026 г.", "22-дек-26", "декабрь 26", "дек-26", "22.12.2026 3:06", "22.12.2026 3:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("uk-UA",
        "22.12.2026", "вівторок, 22 грудня 2026 р.", "22/12/26", "22 грудня 2026 р.", "22-гру-26", "грудень 26 р", "гру-26", "22.12.2026 3:06", "22.12.2026 3:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("hr-HR",
        "22.12.2026.", "utorak, 22. prosinca 2026.", "22/12/26", "22. prosinca 2026.", "22-pro.-26", "prosinca 26", "pro.-26", "22.12.2026. 3:06", "22.12.2026. 3:06:32", "03:06", "03:06:32", "3:06 ", "3:06:32 ")]
    [DataRow("sl-SI",
        "22. 12. 2026", "torek, 22. december 2026", "22/12/26", "22. december 2026", "22-dec.-26", "december 26", "dec.-26", "22. 12. 2026 03:06", "22. 12. 2026 03:06:32", "03:06", "03:06:32", "3:06 dop.", "3:06:32 dop.")]
    [DataRow("et-EE",
        "22.12.2026", "teisipäev, 22. detsember 2026", "22/12/26", "22. detsember 2026", "22-dets-26", "detsember 26", "dets-26", "22.12.2026 03:06", "22.12.2026 03:06:32", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("lv-LV",
        "22.12.2026", "otrdiena, 2026. gada 22. decembris", "22/12/26", "2026. gada 22. decembris", "22-dec.-26", "26 decembris", "dec.-26", "22.12.2026 03:06", "22.12.2026 03:06:32", "03:06", "03:06:32", "3:06 priekšp.", "3:06:32 priekšp.")]
    [DataRow("lt-LT",
        "2026-12-22", "2026 m. gruodžio 22 d., antradienis", "26/12/22", "2026 m. gruodžio 22 d.", "26-gruod.-22", "26 m. gruodis", "gruod.-26", "2026-12-22 03:06", "2026-12-22 03:06:32", "03:06", "03:06:32", "3:06 priešpiet", "3:06:32 priešpiet")]
    [DataRow("ca-ES",
        "22/12/2026", "dimarts, 22 desembre de 2026", "22.12.26", "22 desembre de 2026", "22-des.-26", "desembre de 26", "des.-26", "22/12/2026 3:06", "22/12/2026 3:06:32", "03:06", "03:06:32", "3:06 a.\u202fm.", "3:06:32 a.\u202fm.")]
    public void EuropeanLanguages_WriteTheRecordedTexts(string tag, params string[] recorded)
    {
        AssertRecorded(tag, recorded);
    }

    [TestMethod]
    [DataRow("ja-JP",
        "12/22/2026", "Tuesday, December 22, 2026", "2026年12月22日", "2026年12月22日", "22-Dec-26", "2026年12月", "2026年12月22日", "26/12/22 3時6分", "26/12/22 3時6分32秒", "03:06", "03:06:32", "3時6分", "3時6分32秒")]
    [DataRow("zh-CN",
        "12/22/2026", "2026年12月22日", "2026年12月22日星期二", "2026年12月22日星期二", "22-Dec-26", "2026年12月", "Dec-26", "2026年12月22日3时6分", "12/22/2026 3:06:32 AM", "03:06", "03:06:32", "上午3时6分", "上午3时6分32秒")]
    [DataRow("zh-TW",
        "12/22/2026", "2026年12月22日", "2026年12月22日", "2026年12月22日星期二", "22-Dec-26", "2026年12月22日星期二", "2026年12月22日星期二", "2026年12月22日", "2026年12月22日星期二", "03:06", "03:06:32", "3:06 AM", "3:06:32 AM")]
    [DataRow("ko-KR",
        "12/22/2026", "2026년 12월 22일 화요일", "2026년 12월 22일", "2026년 12월 22일", "22-Dec-26", "2026년 12월", "2026년 12월", "12/22/2026 3:06 AM", "12/22/2026 3:06:32 AM", "03:06", "03:06:32", "오전 3시 6분", "오전 3시 6분 32초")]
    [DataRow("he-IL",
        "22/דצמבר/2026", "יום\u00a0שלישי 22 דצמבר 2026", "22 דצמבר 2026", "22.דצמבר.2026", "22/דצמבר/2026 03:06", "22-דצמבר-2026", "22/דצמבר/2026 03:06:32", "22 דצמבר 26", "22 דצמבר, 2026", "דצמבר 26", "יום\u00a0שלישי 22 דצמבר 2026", "22/12/2026 03:06", "22.12.2026")]
    [DataRow("ar-SA",
        "22/12/2026", "الثلاثاء، 22 ديسمبر، 2026", "22 ديسمبر، 2026", "22/12/26", "2026-12-22", "22-ديسمبر-26", "22 ديسمبر 2026", "22 كانون\u00a0الأول، 26", "22 كانون\u00a0الأول 2026", "الثلاثاء، 22 كانون\u00a0الأول، 2026", "كانون\u00a0الأول-26", "22/12/2026 03:06 ص", "22-كانون\u00a0الأول-26")]
    [DataRow("hi-IN",
        "म\u0902गलवार, 22 दिस\u0902बर 2026", "22 दिस\u0902बर 2026", "22/12/2026", "22-दिस\u0902बर-2026", "22 दिस\u0902बर. 2026", "22/12/26 3:06", "3:06 प\u0942र\u094dवाह\u094dन", "22/12/26", "म\u0902गलवार, 22 दिसम\u094dबर 2026", "22-दिसम\u094dबर-2026", "दिसम\u094dबर-26", "22/12/26 3:06", "3:06:32 प\u0942र\u094dवाह\u094dन")]
    [DataRow("th-TH",
        "22/12/26", "ว\u0e31นอ\u0e31งคารท\u0e35\u0e48 22 ธ\u0e31นวาคม พ.ศ. 2026", "22 ธ\u0e31นวาคม 2026", "22 ธ.ค. 26", "ธ\u0e31นวาคม 26", "22/12/26 03:06 น.", "22/12/26 03:06:32 น.", "22/12/26", "ว\u0e31นอ\u0e31งคารท\u0e35\u0e48 22 ธ\u0e31นวาคม พ.ศ. 2026", "22 ธ\u0e31นวาคม 2026", "22 ธ.ค. 26", "22/12/26 03:06 น.", "22/12/2026 03:06:32 น.")]
    [DataRow("vi-VN",
        "22/12/2026", "Thư\u0301 Ba, 22 Tha\u0301ng Mươ\u0300i Hai 2026", "22 Tha\u0301ng Mươ\u0300i Hai 2026", "22/12/26", "22-Thg12-26", "22-Tha\u0301ng Mươ\u0300i Hai-26", "Thg12-26", "22/12/2026 3:06 SA", "22/12/2026 3:06:32 SA", "3:06 SA", "3:06:32 SA", "03:06", "03:06:32")]
    [DataRow("id-ID",
        "22/12/2026", "Selasa, 22 Desember 2026", "22.12.26", "22 Desember 2026", "22-Des-26", "Desember 26", "Des-26", "22/12/2026 03.06", "22/12/2026 03.06.32", "03.06", "03.06.32", "3.06 AM", "3.06.32 AM")]
    public void AsianRightToLeftAndIndicLanguages_WriteTheRecordedTexts(string tag, params string[] recorded)
    {
        AssertRecorded(tag, recorded);
    }

    [TestMethod]
    [DataRow("de-DE", "de-AT")]
    [DataRow("es-ES", "es-AR")]
    [DataRow("zh-CN", "zh-HK")]
    [DataRow("en-US", "fa-IR")]
    public void ATagWithoutAnEntry_UsesTheLanguageThenEnglish(string expected, string tag)
    {
        Assert.AreSame(FieldDateTimePatterns.Default.Find(expected), FieldDateTimePatterns.Default.Find(tag));
    }

    [TestMethod]
    public void EveryLanguageOfTheNameTables_HasItsOwnPatterns()
    {
        foreach (CalendarNameSet names in CalendarNames.All)
        {
            Assert.AreEqual(names.Tag, FieldDateTimePatterns.Default.Find(names.Tag).Names.Tag);
        }

        Assert.HasCount(44, CalendarNames.All);
    }

    // PowerPoint and CLDR differ in no-break spaces and in the composition of accents; neither is visible.
    private static string Plain(string text)
    {
        return text.Normalize(NormalizationForm.FormC).Replace('\u00a0', ' ').Replace('\u202f', ' ');
    }

    private static void AssertRecorded(string tag, string[] recorded)
    {
        Assert.HasCount(13, recorded);
        var wrong = new StringBuilder();
        for (int format = 1; format <= recorded.Length; format++)
        {
            string expected = s_cldrNames.GetValueOrDefault((tag, format)) ?? recorded[format - 1];
            string actual = DateTimeFieldFormatter.Format(FieldType.DateTimeFormat(format), s_observed, tag);
            if (Plain(expected) != Plain(actual))
            {
                _ = wrong.Append(tag).Append('|').Append(format).Append('|').Append(actual).Append('|').Append(expected).Append('\n');
            }
        }

        Assert.AreEqual(string.Empty, wrong.ToString());
    }
}
