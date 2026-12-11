// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>
/// Tests of locale tags and the culture tables (T16.24.08, FR-CHM-370, FR-CHM-372, spec 16 section 6.13.12). The tag <c>[$-LCID]</c> selects the
/// month and day names and the AM and PM designators of a section from the LCID table; the system tags <c>[$-F800]</c> and <c>[$-F400]</c>
/// expand to the long date and long time patterns of the context culture. The expected names are those of Unicode CLDR 49 for the 22 languages of
/// the table, written out here (stand-alone month and day names, abbreviated names, AM and PM designators); the long dates, long times and the
/// genitive month names are derived from the same CLDR patterns by hand. No expected text comes from a <see cref="CultureInfo"/>: the run
/// uses <c>InvariantGlobalization</c> (FR-TST-008), and the test that compares the tables with the host's culture data needs the
/// InvariantGlobalizationOff configuration.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LocaleTagTests
{
    // 15 March 2023, a Wednesday; 1 January 2023 is the serial 44927 and a Sunday.
    private const double March15 = 45000;
    private const double Sunday20230101 = 44927;

    // The serial of the 15th of each month of 2023 is 44927 + the days before the month + 14.
    private static readonly int[] s_monthStart = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];

    // Language tag, LCID, 12 full months, 12 abbreviated months, 7 full days, 7 abbreviated days (Sunday first), AM, PM. The text is escaped as in the data of the tables.
    private static readonly string[] s_names =
    [
        "cs-CZ|0x0405|leden|únor|březen|duben|květen|červen|červenec|srpen|září|říjen|listopad|prosinec|led|úno|bře|dub|kvě|čvn|čvc|srp|zář|říj|lis|pro|neděle|pondělí|úterý|středa|čtvrtek|pátek|sobota|ne|po|út|st|čt|pá|so|dop.|odp.",
        "da-DK|0x0406|januar|februar|marts|april|maj|juni|juli|august|september|oktober|november|december|jan.|feb.|mar.|apr.|maj|jun.|jul.|aug.|sep.|okt.|nov.|dec.|søndag|mandag|tirsdag|onsdag|torsdag|fredag|lørdag|søn.|man.|tirs.|ons.|tors.|fre.|lør.|AM|PM",
        "de-DE|0x0407|Januar|Februar|März|April|Mai|Juni|Juli|August|September|Oktober|November|Dezember|Jan|Feb|Mär|Apr|Mai|Jun|Jul|Aug|Sep|Okt|Nov|Dez|Sonntag|Montag|Dienstag|Mittwoch|Donnerstag|Freitag|Samstag|So|Mo|Di|Mi|Do|Fr|Sa|AM|PM",
        "en-GB|0x0809|January|February|March|April|May|June|July|August|September|October|November|December|Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sept|Oct|Nov|Dec|Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sun|Mon|Tue|Wed|Thu|Fri|Sat|am|pm",
        "en-US|0x0409|January|February|March|April|May|June|July|August|September|October|November|December|Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec|Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sun|Mon|Tue|Wed|Thu|Fri|Sat|AM|PM",
        "es-ES|0x0C0A|enero|febrero|marzo|abril|mayo|junio|julio|agosto|septiembre|octubre|noviembre|diciembre|ene|feb|mar|abr|may|jun|jul|ago|sept|oct|nov|dic|domingo|lunes|martes|miércoles|jueves|viernes|sábado|dom|lun|mar|mié|jue|vie|sáb|a.\u202Fm.|p.\u202Fm.",
        "fi-FI|0x040B|tammikuu|helmikuu|maaliskuu|huhtikuu|toukokuu|kesäkuu|heinäkuu|elokuu|syyskuu|lokakuu|marraskuu|joulukuu|tammi|helmi|maalis|huhti|touko|kesä|heinä|elo|syys|loka|marras|joulu|sunnuntai|maanantai|tiistai|keskiviikko|torstai|perjantai|lauantai|su|ma|ti|ke|to|pe|la|ap.|ip.",
        "fr-FR|0x040C|janvier|février|mars|avril|mai|juin|juillet|août|septembre|octobre|novembre|décembre|janv.|févr.|mars|avr.|mai|juin|juil.|août|sept.|oct.|nov.|déc.|dimanche|lundi|mardi|mercredi|jeudi|vendredi|samedi|dim.|lun.|mar.|mer.|jeu.|ven.|sam.|AM|PM",
        "it-IT|0x0410|gennaio|febbraio|marzo|aprile|maggio|giugno|luglio|agosto|settembre|ottobre|novembre|dicembre|gen|feb|mar|apr|mag|giu|lug|ago|set|ott|nov|dic|domenica|lunedì|martedì|mercoledì|giovedì|venerdì|sabato|dom|lun|mar|mer|gio|ven|sab|AM|PM",
        "ja-JP|0x0411|1月|2月|3月|4月|5月|6月|7月|8月|9月|10月|11月|12月|1月|2月|3月|4月|5月|6月|7月|8月|9月|10月|11月|12月|日曜日|月曜日|火曜日|水曜日|木曜日|金曜日|土曜日|日|月|火|水|木|金|土|午前|午後",
        "ko-KR|0x0412|1월|2월|3월|4월|5월|6월|7월|8월|9월|10월|11월|12월|1월|2월|3월|4월|5월|6월|7월|8월|9월|10월|11월|12월|일요일|월요일|화요일|수요일|목요일|금요일|토요일|일|월|화|수|목|금|토|오전|오후",
        "nb-NO|0x0414|januar|februar|mars|april|mai|juni|juli|august|september|oktober|november|desember|jan|feb|mar|apr|mai|jun|jul|aug|sep|okt|nov|des|søndag|mandag|tirsdag|onsdag|torsdag|fredag|lørdag|søn.|man.|tir.|ons.|tor.|fre.|lør.|a.m.|p.m.",
        "nl-NL|0x0413|januari|februari|maart|april|mei|juni|juli|augustus|september|oktober|november|december|jan|feb|mrt|apr|mei|jun|jul|aug|sep|okt|nov|dec|zondag|maandag|dinsdag|woensdag|donderdag|vrijdag|zaterdag|zo|ma|di|wo|do|vr|za|a.m.|p.m.",
        "pl-PL|0x0415|styczeń|luty|marzec|kwiecień|maj|czerwiec|lipiec|sierpień|wrzesień|październik|listopad|grudzień|sty|lut|mar|kwi|maj|cze|lip|sie|wrz|paź|lis|gru|niedziela|poniedziałek|wtorek|środa|czwartek|piątek|sobota|niedz.|pon.|wt.|śr.|czw.|pt.|sob.|AM|PM",
        "pt-BR|0x0416|janeiro|fevereiro|março|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro|jan.|fev.|mar.|abr.|mai.|jun.|jul.|ago.|set.|out.|nov.|dez.|domingo|segunda-feira|terça-feira|quarta-feira|quinta-feira|sexta-feira|sábado|dom.|seg.|ter.|qua.|qui.|sex.|sáb.|AM|PM",
        "pt-PT|0x0816|janeiro|fevereiro|março|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro|jan.|fev.|mar.|abr.|mai.|jun.|jul.|ago.|set.|out.|nov.|dez.|domingo|segunda-feira|terça-feira|quarta-feira|quinta-feira|sexta-feira|sábado|domingo|segunda|terça|quarta|quinta|sexta|sábado|a.m.|p.m.",
        "ru-RU|0x0419|январь|февраль|март|апрель|май|июнь|июль|август|сентябрь|октябрь|ноябрь|декабрь|янв.|февр.|март|апр.|май|июнь|июль|авг.|сент.|окт.|нояб.|дек.|воскресенье|понедельник|вторник|среда|четверг|пятница|суббота|вс|пн|вт|ср|чт|пт|сб|AM|PM",
        "sv-SE|0x041D|januari|februari|mars|april|maj|juni|juli|augusti|september|oktober|november|december|jan.|feb.|mars|apr.|maj|juni|juli|aug.|sep.|okt.|nov.|dec.|söndag|måndag|tisdag|onsdag|torsdag|fredag|lördag|sön|mån|tis|ons|tors|fre|lör|fm|em",
        "tr-TR|0x041F|Ocak|Şubat|Mart|Nisan|Mayıs|Haziran|Temmuz|Ağustos|Eylül|Ekim|Kasım|Aralık|Oca|Şub|Mar|Nis|May|Haz|Tem|Ağu|Eyl|Eki|Kas|Ara|Pazar|Pazartesi|Salı|Çarşamba|Perşembe|Cuma|Cumartesi|Paz|Pzt|Sal|Çar|Per|Cum|Cmt|ÖÖ|ÖS",
        "uk-UA|0x0422|січень|лютий|березень|квітень|травень|червень|липень|серпень|вересень|жовтень|листопад|грудень|січ.|лют.|бер.|квіт.|трав.|черв.|лип.|серп.|вер.|жовт.|лист.|груд.|неділя|понеділок|вівторок|середа|четвер|пʼятниця|субота|нд|пн|вт|ср|чт|пт|сб|дп|пп",
        "zh-CN|0x0804|一月|二月|三月|四月|五月|六月|七月|八月|九月|十月|十一月|十二月|1月|2月|3月|4月|5月|6月|7月|8月|9月|10月|11月|12月|星期日|星期一|星期二|星期三|星期四|星期五|星期六|周日|周一|周二|周三|周四|周五|周六|上午|下午",
        "zh-TW|0x0404|1月|2月|3月|4月|5月|6月|7月|8月|9月|10月|11月|12月|1月|2月|3月|4月|5月|6月|7月|8月|9月|10月|11月|12月|星期日|星期一|星期二|星期三|星期四|星期五|星期六|週日|週一|週二|週三|週四|週五|週六|上午|下午",
    ];

    // Language tag, the long date of 2023-03-15 18:00:00 as [$-F800] shows it with that culture as the context, the long time [$-F400] shows at 18:00:00 and at 06:00:00.
    private static readonly string[][] s_longPatterns =
    [
        ["en-US", "Wednesday, March 15, 2023", "6:00:00 PM", "6:00:00 AM"],
        ["en-GB", "Wednesday, 15 March 2023", "18:00:00", "06:00:00"],
        ["de-DE", "Mittwoch, 15. März 2023", "18:00:00", "06:00:00"],
        ["fr-FR", "mercredi 15 mars 2023", "18:00:00", "06:00:00"],
        ["es-ES", "miércoles, 15 de marzo de 2023", "18:00:00", "6:00:00"],
        ["it-IT", "mercoledì 15 marzo 2023", "18:00:00", "06:00:00"],
        ["pt-BR", "quarta-feira, 15 de março de 2023", "18:00:00", "06:00:00"],
        ["pt-PT", "quarta-feira, 15 de março de 2023", "18:00:00", "06:00:00"],
        ["nl-NL", "woensdag 15 maart 2023", "18:00:00", "06:00:00"],
        ["sv-SE", "onsdag 15 mars 2023", "18:00:00", "06:00:00"],
        ["fi-FI", "keskiviikko 15. maaliskuuta 2023", "18.00.00", "6.00.00"],
        ["pl-PL", "środa, 15 marca 2023", "18:00:00", "06:00:00"],
        ["cs-CZ", "středa 15. března 2023", "18:00:00", "6:00:00"],
        ["ru-RU", "среда, 15 марта 2023 г.", "18:00:00", "06:00:00"],
        ["uk-UA", "середа, 15 березня 2023 р.", "18:00:00", "06:00:00"],
        ["tr-TR", "15 Mart 2023 Çarşamba", "18:00:00", "06:00:00"],
        ["ja-JP", "2023年3月15日水曜日", "18:00:00", "6:00:00"],
        ["zh-CN", "2023年3月15日星期三", "18:00:00", "06:00:00"],
        ["zh-TW", "2023年3月15日 星期三", "下午6:00:00", "上午6:00:00"],
        ["ko-KR", "2023년 3월 15일 수요일", "오후 6:00:00", "오전 6:00:00"],
        ["da-DK", "onsdag den 15. marts 2023", "18.00.00", "06.00.00"],
        ["nb-NO", "onsdag 15. mars 2023", "18:00:00", "06:00:00"],
    ];

    public TestContext TestContext { get; set; } = null!;

    private static string Format(string code, double value, NumberFormatCulture? culture = null, DateSystem system = DateSystem.Excel1900)
    {
        var context = new NumberFormatContext(culture ?? NumberFormatCulture.Invariant, system);
        return NumberFormatter.Format(value, NumberFormatCode.Parse(code), context).Text;
    }

    // ---- The LCID table and the lookups (FR-CHM-372) ----

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void LcidTable_IsTheTableOfSection61312()
    {
        // The table of section 6.13.12 as written there: tag and LCID.
        (string Tag, int Lcid)[] table =
        [
            ("en-US", 0x0409), ("en-GB", 0x0809), ("de-DE", 0x0407), ("fr-FR", 0x040C), ("es-ES", 0x0C0A), ("it-IT", 0x0410),
            ("pt-BR", 0x0416), ("pt-PT", 0x0816), ("nl-NL", 0x0413), ("sv-SE", 0x041D), ("fi-FI", 0x040B), ("pl-PL", 0x0415),
            ("cs-CZ", 0x0405), ("ru-RU", 0x0419), ("uk-UA", 0x0422), ("tr-TR", 0x041F), ("ja-JP", 0x0411), ("zh-CN", 0x0804),
            ("zh-TW", 0x0404), ("ko-KR", 0x0412), ("da-DK", 0x0406), ("nb-NO", 0x0414),
        ];

        Assert.HasCount(22, table);
        Assert.AreEqual(22, CultureTables.Count);
        Assert.HasCount(22, s_names);
        foreach ((string tag, int lcid) in table)
        {
            var byTag = NumberFormatCulture.FromLanguageTag(tag);
            var byLcid = NumberFormatCulture.FromLcid(lcid);
            Assert.AreSame(byTag, byLcid, tag);
            Assert.AreEqual(lcid, CultureTables.GetLcid(CultureTables.IndexOfTag(tag)), tag);
            Assert.AreEqual(1, s_names.Count(row => row.StartsWith(tag + "|0x" + lcid.ToString("X4", CultureInfo.InvariantCulture) + "|", StringComparison.Ordinal)), tag);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    [DataRow("en-US", "en-US")]
    [DataRow("EN-us", "en-US")]
    [DataRow("de-de", "de-DE")]
    [DataRow("de", "de-DE")]
    [DataRow("DE", "de-DE")]
    [DataRow("en", "en-US")]
    [DataRow("pt", "pt-BR")]
    [DataRow("pt-pt", "pt-PT")]
    [DataRow("zh", "zh-CN")]
    [DataRow("zh-Hans", "zh-CN")]
    [DataRow("zh-hant", "zh-TW")]
    [DataRow("zh-Hans-CN", "zh-CN")]
    [DataRow("zh-Hant-TW", "zh-TW")]
    [DataRow("nb", "nb-NO")]
    [DataRow("no", "nb-NO")]
    [DataRow("ja", "ja-JP")]
    [DataRow("ko", "ko-KR")]
    [DataRow("uk", "uk-UA")]
    [DataRow("da", "da-DK")]
    [DataRow("sv", "sv-SE")]
    [DataRow("fi", "fi-FI")]
    [DataRow("de-Latn", "de-DE")]
    public void FromLanguageTag_AcceptsTheTagsOfTheTable(string input, string expectedTag)
    {
        Assert.AreSame(NumberFormatCulture.FromLanguageTag(expectedTag), NumberFormatCulture.FromLanguageTag(input));
        Assert.AreNotSame(NumberFormatCulture.Invariant, NumberFormatCulture.FromLanguageTag(input));
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("xx")]
    [DataRow("xx-YY")]
    [DataRow("en-AU")]
    [DataRow("en-CA")]
    [DataRow("de-AT")]
    [DataRow("fr-CA")]
    [DataRow("es-MX")]
    [DataRow("pt-AO")]
    [DataRow("zh-HK")]
    [DataRow("zh-Hant-HK")]
    [DataRow("zh-Latn")]
    [DataRow("sr-Latn")]
    [DataRow("en_US")]
    [DataRow("en-US-u-ca-gregory")]
    [DataRow("de-DE-1996")]
    [DataRow("e")]
    [DataRow("english")]
    [DataRow("de-")]
    [DataRow("-DE")]
    [DataRow("Invariant")]
    public void FromLanguageTag_ReturnsInvariantForAnyOtherTag(string tag)
    {
        Assert.AreSame(NumberFormatCulture.Invariant, NumberFormatCulture.FromLanguageTag(tag));
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void FromLanguageTag_RejectsNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => NumberFormatCulture.FromLanguageTag(null!));
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    [DataRow(0x0407, "de-DE")]
    [DataRow(0x00010407, "de-DE")]
    [DataRow(0x01010409, "en-US")]
    [DataRow(0x7FFF0411, "ja-JP")]
    [DataRow(unchecked((int)0xF0410412), "ko-KR")]
    public void FromLcid_IgnoresTheBitsAboveTheLow16(int lcid, string tag)
    {
        Assert.AreSame(NumberFormatCulture.FromLanguageTag(tag), NumberFormatCulture.FromLcid(lcid));
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(0x0007)]
    [DataRow(0x1009)]
    [DataRow(0x0C09)]
    [DataRow(0x0C0B)]
    [DataRow(0x04070000)]
    [DataRow(0xF800)]
    [DataRow(0xF400)]
    [DataRow(0x7F)]
    public void FromLcid_ReturnsInvariantForAnUnlistedLcid(int lcid)
    {
        Assert.AreSame(NumberFormatCulture.Invariant, NumberFormatCulture.FromLcid(lcid));
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void EnglishUnitedStates_EqualsInvariant()
    {
        // The en-US table is the Invariant culture of section 6.13.12, including the culture codes of the built-in formats.
        var us = NumberFormatCulture.FromLanguageTag("en-US");
        Assert.AreEqual(NumberFormatCulture.Invariant, us);
        Assert.AreEqual(NumberFormatCulture.Invariant.GetHashCode(), us.GetHashCode());
        Assert.AreEqual("m/d/yyyy", us.ShortDatePattern);
        Assert.AreEqual("dddd, mmmm d, yyyy", us.LongDatePattern);
        Assert.AreEqual("h:mm:ss AM/PM", us.LongTimePattern);
        Assert.AreEqual("$#,##0_);($#,##0)", BuiltInNumberFormats.GetCode(5, us));
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void TheTables_AreSharedAndImmutable()
    {
        var first = NumberFormatCulture.FromLanguageTag("fr-FR");
        Assert.AreSame(first, NumberFormatCulture.FromLanguageTag("fr-FR"));
        Assert.AreSame(first, NumberFormatCulture.FromLcid(0x040C));
        Assert.AreEqual("janvier", first.MonthNames[0]);

        // A copy changes only the copy.
        NumberFormatCulture changed = first with { CurrencySymbol = "FF" };
        Assert.AreEqual("FF", changed.CurrencySymbol);
        Assert.AreEqual("€", first.CurrencySymbol);
        Assert.AreNotEqual(first, changed);
        Assert.AreEqual("janvier", changed.MonthNames[0]);
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void TheTables_AreSafeForConcurrentFirstUse()
    {
        var results = new NumberFormatCulture[64];
        Parallel.For(0, results.Length, i => results[i] = NumberFormatCulture.FromLanguageTag(i % 2 == 0 ? "ru-RU" : "RU"));
        foreach (NumberFormatCulture culture in results)
        {
            Assert.AreSame(results[0], culture);
        }
    }

    // ---- The data of the tables ----

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void EachTable_HoldsSeparatorsCurrencyAndPatterns()
    {
        // (tag, decimal, group, currency symbol, short date, long date, long time) of the CLDR data, as format tokens.
        (string Tag, string Decimal, string Group, string Symbol, string Short, string Long, string Time)[] expected =
        [
            ("en-US", ".", ",", "$", "m/d/yyyy", "dddd, mmmm d, yyyy", "h:mm:ss AM/PM"),
            ("en-GB", ".", ",", "£", "dd/mm/yyyy", "dddd, d mmmm yyyy", "hh:mm:ss"),
            ("de-DE", ",", ".", "€", "dd\".\"mm\".\"yyyy", "dddd, d\". \"mmmm yyyy", "hh:mm:ss"),
            ("fr-FR", ",", " ", "€", "dd/mm/yyyy", "dddd d mmmm yyyy", "hh:mm:ss"),
            ("ru-RU", ",", " ", "₽", "dd\".\"mm\".\"yyyy", "dddd, d mmmm yyyy\" г.\"", "hh:mm:ss"),
            ("ja-JP", ".", ",", "￥", "yyyy/mm/dd", "yyyy\"年\"m\"月\"d\"日\"dddd", "h:mm:ss"),
            ("zh-CN", ".", ",", "¥", "yyyy/m/d", "yyyy\"年\"m\"月\"d\"日\"dddd", "hh:mm:ss"),
            ("ko-KR", ".", ",", "₩", "yyyy\". \"m\". \"d\".\"", "yyyy\"년 \"mmmm d\"일 \"dddd", "AM/PM h:mm:ss"),
            ("sv-SE", ",", " ", "kr", "yyyy-mm-dd", "dddd d mmmm yyyy", "hh:mm:ss"),
            ("tr-TR", ",", ".", "₺", "d\".\"mm\".\"yyyy", "d mmmm yyyy dddd", "hh:mm:ss"),
        ];

        foreach ((string tag, string dec, string group, string symbol, string shortDate, string longDate, string time) in expected)
        {
            var culture = NumberFormatCulture.FromLanguageTag(tag);
            Assert.AreEqual(dec, culture.DecimalSeparator, tag);
            Assert.AreEqual(group, culture.GroupSeparator, tag);
            Assert.AreEqual(symbol, culture.CurrencySymbol, tag);
            Assert.AreEqual(shortDate, culture.ShortDatePattern, tag);
            Assert.AreEqual(longDate, culture.LongDatePattern, tag);
            Assert.AreEqual(time, culture.LongTimePattern, tag);
            Assert.AreEqual(shortDate, BuiltInNumberFormats.GetCode(14, culture), tag);
            Assert.AreEqual(shortDate + " h:mm", BuiltInNumberFormats.GetCode(22, culture), tag);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void TheCultureCodes_FollowTheCurrencyPatternsOfTheLanguage()
    {
        // CLDR "standard" currency patterns: de, fr and sv "#,##0.00 ¤", en-GB and ja "¤#,##0.00", nl "¤ #,##0.00;¤ -#,##0.00", pt-BR "¤ #,##0.00".
        Assert.AreEqual("#,##0 \"€\";-#,##0 \"€\"", BuiltInNumberFormats.GetCode(5, NumberFormatCulture.FromLanguageTag("de-DE")));
        Assert.AreEqual("#,##0.00 \"€\";[Red]-#,##0.00 \"€\"", BuiltInNumberFormats.GetCode(8, NumberFormatCulture.FromLanguageTag("fr-FR")));
        Assert.AreEqual("\"£\"#,##0.00;-\"£\"#,##0.00", BuiltInNumberFormats.GetCode(7, NumberFormatCulture.FromLanguageTag("en-GB")));
        Assert.AreEqual("\"€\" #,##0.00;\"€\" -#,##0.00", BuiltInNumberFormats.GetCode(7, NumberFormatCulture.FromLanguageTag("nl-NL")));
        Assert.AreEqual("\"R$\" #,##0;-\"R$\" #,##0", BuiltInNumberFormats.GetCode(5, NumberFormatCulture.FromLanguageTag("pt-BR")));
        Assert.AreEqual("\"￥\"#,##0;-\"￥\"#,##0", BuiltInNumberFormats.GetCode(5, NumberFormatCulture.FromLanguageTag("ja-JP")));
        Assert.AreEqual("_-* #,##0 \"€\"_-;-* #,##0 \"€\"_-;_-* \"-\" \"€\"_-;_-@_-", BuiltInNumberFormats.GetCode(42, NumberFormatCulture.FromLanguageTag("de-DE")));

        // Every table defines the codes of IDs 5 to 8, 14, 22 and 41 to 44, and no East Asian or Thai code (the tables carry no source for IDs 27 to 36 and 50 to 81).
        int[] ids = [5, 6, 7, 8, 14, 22, 41, 42, 43, 44];
        for (int i = 0; i < CultureTables.Count; i++)
        {
            string tag = CultureTables.GetTag(i);
            NumberFormatCulture culture = CultureTables.Get(i);
            foreach (int id in ids)
            {
                string? text = BuiltInNumberFormats.GetCode(id, culture);
                Assert.IsNotNull(text, tag + " ID " + id.ToString(CultureInfo.InvariantCulture));
                var code = NumberFormatCode.Parse(text);
                Assert.IsEmpty(code.Errors, tag + " ID " + id.ToString(CultureInfo.InvariantCulture) + ": " + code.Text);
            }

            Assert.IsNull(BuiltInNumberFormats.GetCode(27, culture), tag);
            Assert.IsNull(BuiltInNumberFormats.GetCode(50, culture), tag);
        }
    }

    // ---- [$-LCID] selects the names of a section (FR-CHM-370) ----

    [TestMethod]
    [Requirement("FR-CHM-370")]
    [Requirement("FR-CHM-372")]
    public void LocaleTag_SelectsTheNamesOfEveryLanguageOfTheTable()
    {
        int pairs = 0;
        foreach (string row in s_names)
        {
            string[] f = row.Split('|');
            string tag = f[0];
            string lcid = f[1][2..].TrimStart('0');
            Assert.HasCount(42, f, tag);

            for (int month = 0; month < 12; month++)
            {
                double serial = Sunday20230101 + s_monthStart[month] + 14;
                Assert.AreEqual(f[2 + month], Format("[$-" + lcid + "]mmmm", serial), tag + " mmmm " + (month + 1).ToString(CultureInfo.InvariantCulture));
                Assert.AreEqual(f[14 + month], Format("[$-" + lcid + "]mmm", serial), tag + " mmm " + (month + 1).ToString(CultureInfo.InvariantCulture));
                pairs += 2;
            }

            for (int day = 0; day < 7; day++)
            {
                double serial = Sunday20230101 + day;
                Assert.AreEqual(f[26 + day], Format("[$-" + lcid + "]dddd", serial), tag + " dddd " + day.ToString(CultureInfo.InvariantCulture));
                Assert.AreEqual(f[33 + day], Format("[$-" + lcid + "]ddd", serial), tag + " ddd " + day.ToString(CultureInfo.InvariantCulture));
                pairs += 2;
            }

            Assert.AreEqual(f[40], Format("[$-" + lcid + "]AM/PM", 0.25), tag + " AM");
            Assert.AreEqual(f[41], Format("[$-" + lcid + "]AM/PM", 0.75), tag + " PM");
            pairs += 2;
        }

        // 22 languages with 12 + 12 + 7 + 7 + 2 pairs each, of which a month of a genitive language is not checked here (the next test).
        Assert.AreEqual(22 * 40, pairs);
        Assert.IsGreaterThanOrEqualTo(300, pairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void LocaleTag_FormsGiveTheSameNames()
    {
        // High bits above the low 16 are ignored, leading zeros do not matter, and the first listed tag of a section wins.
        string[] forms =
        [
            "[$-407]dddd, mmmm d", "[$-0407]dddd, mmmm d", "[$-10407]dddd, mmmm d", "[$-1010407]dddd, mmmm d", "[$-F0407]dddd, mmmm d",
            "[$-407]dddd, mmmm d;@", "[$-407]dddd, mmmm d;[$-407]dddd", "[$-407]dddd, [$-409]mmmm d", "dddd, [$-407]mmmm d", "[$-407]dddd, [$-1009]mmmm d",
            "[$-1009][$-407]dddd, mmmm d", "[$-407]dddd, mmmm d;[$-409]dddd",
        ];

        foreach (string form in forms)
        {
            Assert.AreEqual("Mittwoch, März 15", Format(form, March15), form);
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void CurrencyTag_InsertsTheSymbolAndSelectsTheNames()
    {
        Assert.AreEqual("€1,234.50", Format("[$€-407]#,##0.00", 1234.5));
        Assert.AreEqual("EUR5", Format("[$EUR-407]0", 5));
        Assert.AreEqual("USD5", Format("[$USD]0", 5));
        Assert.AreEqual("kr5.00", Format("[$kr-41D]#,##0.00", 5));

        // The symbol of a date section is a literal at the place of the tag; the names come from the LCID.
        Assert.AreEqual("€Mittwoch", Format("[$€-407]dddd", March15));
        Assert.AreEqual("€ Mittwoch", Format("[$€-407] dddd", March15));
        Assert.AreEqual("Mittwoch €", Format("[$-407]dddd\\ [$€]", March15));
        Assert.AreEqual("EUR Mittwoch März", Format("[$EUR-407] dddd mmmm", March15));
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void LocaleTag_OverridesTheNamesOfTheContextCulture()
    {
        var german = NumberFormatCulture.FromLanguageTag("de-DE");
        var japanese = NumberFormatCulture.FromLanguageTag("ja-JP");

        // The table lists the LCID, so the section uses its names, whatever the context is.
        Assert.AreEqual("March", Format("[$-409]mmmm", March15, german));
        Assert.AreEqual("3月", Format("[$-411]mmmm", March15, german));
        Assert.AreEqual("mars", Format("[$-40C]mmmm", March15, japanese));
        Assert.AreEqual("3月", Format("[$-411]mmmm", March15));

        // No tag, a tag without an LCID, or an LCID the table does not list (rule 5) uses the names of the context.
        Assert.AreEqual("März", Format("mmmm", March15, german));
        Assert.AreEqual("März", Format("[$-1009]mmmm", March15, german));
        Assert.AreEqual("März", Format("[$-C09]mmmm", March15, german));
        Assert.AreEqual("March", Format("[$-1009]mmmm", March15));
        Assert.AreEqual("EURMärz", Format("[$EUR]mmmm", March15, german));
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void LocaleTag_AffectsOnlyItsOwnSection()
    {
        // The positive section is German, the negative section French and the zero section has no tag (the context culture, Invariant).
        // A negative number in a date section shows as General, so the names are tested through the positive and the conditional sections.
        const string Code = "[>=1][$-407]mmmm;[<0][$-40C]mmmm;mmmm";
        Assert.AreEqual("März", Format(Code, March15));
        Assert.AreEqual("January", Format(Code, 0.5));
        Assert.AreEqual("mars-mercredi", Format("[$-40C]mmmm\"-\"[$-409]dddd", March15));
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void LocaleTag_KeepsTheSeparatorsOfTheContext()
    {
        // The tag selects names, not separators (section 6.13.12, rule 3): the decimal separator of the seconds is the context's.
        var german = NumberFormatCulture.FromLanguageTag("de-DE");
        double halfSecond = 0.25 + (0.5 / 86400);
        Assert.AreEqual("6:00:00.5", Format("[$-407]h:mm:ss.0", halfSecond));
        Assert.AreEqual("6:00:00,5", Format("[$-409]h:mm:ss.0", halfSecond, german));
        Assert.AreEqual("1,234.5", Format("[$-407]#,##0.0", 1234.5));
        Assert.AreEqual("1.234,5", Format("[$-409]#,##0.0", 1234.5, german));
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void LocaleTag_UsesTheDesignatorsOfTheLanguage()
    {
        Assert.AreEqual("6 午前", Format("[$-411]h AM/PM", 0.25));
        Assert.AreEqual("6 午後", Format("[$-411]h AM/PM", 0.75));
        Assert.AreEqual("6 AM", Format("[$-409]h AM/PM", 0.25));
        Assert.AreEqual("6 오전", Format("[$-412]h AM/PM", 0.25));
        Assert.AreEqual("6 ÖS", Format("[$-41F]h AM/PM", 0.75));

        // A/P and am/pm are Latin letters in every language; only AM/PM shows the designator.
        Assert.AreEqual("6 A", Format("[$-411]h A/P", 0.25));
        Assert.AreEqual("6 pm", Format("[$-411]h am/pm", 0.75));
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void MonthWithANumericDay_UsesTheGenitiveOfTheLanguagesThatHaveIt()
    {
        // ru, pl, cs, uk and fi have names for a date with a numeric day (15 марта) that differ from the stand-alone names (март).
        Assert.AreEqual("15 марта 2023", Format("[$-419]d mmmm yyyy", March15));
        Assert.AreEqual("март", Format("[$-419]mmmm", March15));
        Assert.AreEqual("март 2023", Format("[$-419]mmmm yyyy", March15));
        Assert.AreEqual("15 marca", Format("[$-415]dd mmmm", March15));
        Assert.AreEqual("marzec", Format("[$-415]mmmm", March15));
        Assert.AreEqual("15. března", Format("[$-405]d. mmmm", March15));
        Assert.AreEqual("березня 15", Format("[$-422]mmmm d", March15));
        Assert.AreEqual("15. maaliskuuta", Format("[$-40B]d. mmmm", March15));
        Assert.AreEqual("maaliskuu", Format("[$-40B]mmmm", March15));

        // Only a day number counts, not the weekday name; the abbreviations stay stand-alone and the first letter follows the chosen name.
        Assert.AreEqual("среда март", Format("[$-419]dddd mmmm", March15));
        Assert.AreEqual("м", Format("[$-419]mmmmm", March15));
        Assert.AreEqual("15 м", Format("[$-419]d mmmmm", March15));
        Assert.AreEqual("15 март", Format("[$-419]d mmm", March15));

        // Languages without such forms are the same with and without a day.
        Assert.AreEqual("15. März", Format("[$-407]d. mmmm", March15));
        Assert.AreEqual("15 mars", Format("[$-40C]d mmmm", March15));
        Assert.AreEqual("15 March", Format("d mmmm", March15));
    }

    // ---- The system tags [$-F800] and [$-F400] (FR-CHM-370) ----

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void SystemTags_ExpandToTheLongPatternsOfEveryLanguage()
    {
        int pairs = 0;
        foreach (string[] row in s_longPatterns)
        {
            string tag = row[0];
            var culture = NumberFormatCulture.FromLanguageTag(tag);
            double evening = March15 + 0.75;
            double morning = March15 + 0.25;
            foreach (string date in new[] { "[$-F800]", "[$-f800]", "[$-x-sysdate]", "[$-X-SYSDATE]", "[$-F800]dddd\\,\\ mmmm\\ dd\\,\\ yyyy", "[$-F800]General" })
            {
                Assert.AreEqual(row[1], Format(date, evening, culture), tag + " " + date);
                pairs++;
            }

            foreach (string time in new[] { "[$-F400]", "[$-f400]", "[$-x-systime]", "[$-X-SYSTIME]", "[$-F400]h:mm:ss", "[$-F400]0.00" })
            {
                Assert.AreEqual(row[2], Format(time, evening, culture), tag + " " + time);
                Assert.AreEqual(row[3], Format(time, morning, culture), tag + " " + time + " morning");
                pairs += 2;
            }
        }

        Assert.AreEqual(22 * 18, pairs);
        Assert.IsGreaterThanOrEqualTo(300, pairs);
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void SystemTags_UseThePatternsOfTheContextNotTheTagsLanguage()
    {
        var german = NumberFormatCulture.FromLanguageTag("de-DE");

        // The system tag has no language: the context culture gives the pattern; an LCID tag in front still selects the names.
        Assert.AreEqual("Mittwoch, 15. März 2023", Format("[$-F800]", March15, german));
        Assert.AreEqual("Wednesday, March 15, 2023", Format("[$-F800]", March15));
        Assert.AreEqual("Wednesday, 15. March 2023", Format("[$-409][$-F800]", March15, german));
        Assert.AreEqual("Mittwoch, 15. März 2023", Format("[$-407][$-F800]", March15, german));
        Assert.AreEqual("mercredi, 15. mars 2023", Format("[$-40C][$-F800]", March15, german));
        Assert.AreEqual("Wednesday, March 15, 2023", Format("[$-409][$-F800]", March15));
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void SystemTags_ReplaceTheRestOfTheirSection()
    {
        // Tokens before the tag stay; the tag and everything after it become the pattern (section 6.13.12, rule 6).
        Assert.AreEqual("Date: Wednesday, March 15, 2023", Format("\"Date: \"[$-F800]", March15));
        Assert.AreEqual("Wednesday, March 15, 2023", Format("[$-F800]yyyy-mm-dd\" tail\"", March15));
        Assert.AreEqual("Wednesday, March 15, 2023", Format("[$-F800][$-F400]", March15));
        Assert.AreEqual("12:00:00 AM", Format("[$-F400][$-F800]", 0));
        Assert.AreEqual("Wednesday, March 15, 2023", Format("[$-F800];\"neg\"", March15));
        Assert.AreEqual("neg", Format("[$-F800];\"neg\"", -1));
        Assert.AreEqual("3/15/2023", Format("m/d/yyyy;[$-F800]", March15));
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void SystemTags_KeepTheColorAndConditionOfTheirSection()
    {
        var context = new NumberFormatContext(NumberFormatCulture.Invariant);
        FormattedValue red = NumberFormatter.Format(March15, NumberFormatCode.Parse("[Red][$-F800]"), context);
        Assert.AreEqual("Wednesday, March 15, 2023", red.Text);
        Assert.AreEqual(new NumberFormatColor(3), red.Color);
        Assert.IsFalse(red.Overflow);

        var conditional = NumberFormatCode.Parse("[>40000][$-F800];[$-F400]");
        Assert.AreEqual("Wednesday, March 15, 2023", NumberFormatter.Format(March15, conditional, context).Text);
        Assert.AreEqual("12:00:00 PM", NumberFormatter.Format(0.5, conditional, context).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    [Requirement("FR-CHM-365")]
    public void SystemTags_FollowTheRulesOfDateSections()
    {
        // A serial the date system cannot show formats as General with Overflow set, like any date section (section 6.13.9, step 1).
        var context = new NumberFormatContext(NumberFormatCulture.Invariant);
        FormattedValue negative = NumberFormatter.Format(-1, NumberFormatCode.Parse("[$-F800]"), context);
        Assert.AreEqual("-1", negative.Text);
        Assert.IsTrue(negative.Overflow);
        FormattedValue large = NumberFormatter.Format(2_958_466, NumberFormatCode.Parse("[$-F400]"), context);
        Assert.AreEqual("2958466", large.Text);
        Assert.IsTrue(large.Overflow);
        Assert.AreEqual("Friday, December 31, 9999", Format("[$-F800]", 2_958_465.5));

        // The 1904 system: serial 0 is 1904-01-01, a Friday.
        Assert.AreEqual("Friday, January 1, 1904", Format("[$-F800]", 0, system: DateSystem.Excel1904));
        Assert.AreEqual("Saturday, January 0, 1900", Format("[$-F800]", 0));
        Assert.AreEqual("6:00:00 AM", Format("[$-F400]", 0.25));
        Assert.AreEqual("3:00:00 PM", Format("[$-F400]", 45000.625));

        // Text values use the text section only; a system tag emits nothing there.
        Assert.AreEqual("abc", NumberFormatter.FormatText("abc", NumberFormatCode.Parse("[$-F800];;;@"), context).Text);
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void SystemTags_ExpandThePatternsOfACustomCulture()
    {
        NumberFormatCulture custom = NumberFormatCulture.Invariant with { LongDatePattern = "yyyy-mm-dd", LongTimePattern = "hh:mm" };
        Assert.AreEqual("2023-03-15", Format("[$-F800]", March15, custom));
        Assert.AreEqual("18:00", Format("[$-F400]", March15 + 0.75, custom));

        // A pattern that is not a plain date or time section, or has a system tag itself, gives the default long date or time; of two sections the first is used.
        foreach (string pattern in new[] { "0.00", "[$-F800]", "[$-x-sysdate]", "General", "\"text\"", "[", string.Empty, "@", "#,##0" })
        {
            NumberFormatCulture odd = NumberFormatCulture.Invariant with { LongDatePattern = pattern, LongTimePattern = pattern };
            Assert.AreEqual("Wednesday, March 15, 2023", Format("[$-F800]", March15 + 0.75, odd), pattern);
            Assert.AreEqual("6:00:00 PM", Format("[$-F400]", March15 + 0.75, odd), pattern);
        }

        NumberFormatCulture twoSections = NumberFormatCulture.Invariant with { LongDatePattern = "yyyy;mm", LongTimePattern = "hh;mm" };
        Assert.AreEqual("2023", Format("[$-F800]", March15, twoSections));
        Assert.AreEqual("18", Format("[$-F400]", March15 + 0.75, twoSections));

        // The names of the culture apply to the expansion.
        NumberFormatCulture german = NumberFormatCulture.FromLanguageTag("de-DE") with { LongDatePattern = "dddd, d. mmmm yyyy" };
        Assert.AreEqual("Mittwoch, 15. März 2023", Format("[$-F800]", March15, german));
        Assert.AreEqual("Mittwoch, 15. März 2023", Format("[$-F800]", March15, german));
    }

    [TestMethod]
    [Requirement("FR-CHM-370")]
    public void SystemTags_AreEquivalentToTheirExpansion()
    {
        // The result of [$-F800] is the result of writing the long pattern of the culture as the code, for every language.
        double[] serials = [0.0, 1.0, 59.0, 60.0, 61.0, March15, March15 + 0.999999, 36526.5, 2_958_465.999];
        for (int i = 0; i < CultureTables.Count; i++)
        {
            NumberFormatCulture culture = CultureTables.Get(i);
            foreach (double serial in serials)
            {
                string at = " " + CultureTables.GetTag(i) + " " + serial.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual(Format(culture.LongDatePattern, serial, culture), Format("[$-F800]", serial, culture), "date" + at);
                Assert.AreEqual(Format(culture.LongTimePattern, serial, culture), Format("[$-F400]", serial, culture), "time" + at);
            }
        }
    }

    // ---- Globalization (FR-TST-008) ----

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void TheTables_DoNotDependOnTheCurrentCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo originalUi = CultureInfo.CurrentUICulture;
        try
        {
            // With InvariantGlobalization on only the invariant culture exists; with it off the tables must still not follow the thread.
            CultureInfo other = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("tr-TR");
            CultureInfo.CurrentCulture = other;
            CultureInfo.CurrentUICulture = other;
            Assert.AreEqual("März", Format("[$-407]mmmm", March15));
            Assert.AreEqual("Wednesday, March 15, 2023", Format("[$-F800]", March15));
            Assert.AreEqual("15 Mart 2023 Çarşamba", Format("[$-F800]", March15, NumberFormatCulture.FromLanguageTag("tr")));
            Assert.AreEqual("1.234,5", Format("#,##0.0", 1234.5, NumberFormatCulture.FromLanguageTag("de")));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void TheTables_FormatNamesWithoutCultureData()
    {
        // The default test run uses InvariantGlobalization (FR-TST-008), so a result here proves that no ICU or NLS data is read.
        TestContext.WriteLine("InvariantGlobalization: " + TestGlobalization.IsInvariant.ToString());
        Assert.AreEqual("Sonntag, 1. Januar 2023", Format("[$-F800]", Sunday20230101, NumberFormatCulture.FromLcid(0x407)));
        Assert.AreEqual("2023年1月1日日曜日", Format("[$-F800]", Sunday20230101, NumberFormatCulture.FromLcid(0x411)));
        Assert.AreEqual("воскресенье, 1 января 2023 г.", Format("[$-F800]", Sunday20230101, NumberFormatCulture.FromLcid(0x419)));
        Assert.AreEqual("domingo, 1 de enero de 2023", Format("[$-F800]", Sunday20230101, NumberFormatCulture.FromLcid(0x0C0A)));
    }

    [TestMethod]
    [Requirement("FR-CHM-372")]
    public void TheTables_AgreeWithTheHostCultureDataForDecimalSeparatorsAndDayNames()
    {
        // The comparison needs the real culture data of the host (the InvariantGlobalizationOff configuration). Day names and decimal separators
        // agree between CLDR and the ICU or NLS data of the host; month names are not compared, because the host's MonthNames may be genitive forms.
        TestGlobalization.RequireCultureData();
        int compared = 0;
        for (int i = 0; i < CultureTables.Count; i++)
        {
            string tag = CultureTables.GetTag(i);
            var host = CultureInfo.GetCultureInfo(tag);
            NumberFormatCulture table = CultureTables.Get(i);
            Assert.AreEqual(host.NumberFormat.NumberDecimalSeparator, table.DecimalSeparator, tag + " decimal");
            if (tag == "fi-FI")
            {
                // CLDR 49 gives the nominative day names (sunnuntai); older host data may have the forms of a date (sunnuntaina).
                continue;
            }

            for (int day = 0; day < 7; day++)
            {
                Assert.AreEqual(host.DateTimeFormat.GetDayName((DayOfWeek)day), table.DayNames[day], tag + " day " + day.ToString(CultureInfo.InvariantCulture));
                compared++;
            }
        }

        Assert.IsGreaterThan(100, compared);
    }
}
