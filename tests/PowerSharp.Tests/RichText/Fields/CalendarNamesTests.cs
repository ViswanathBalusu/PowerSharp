// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Fields;

/// <summary>The generated month and day names (T11.07.01, spec 11 section 6.4.3, FR-TXT-164).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-164")]
public sealed class CalendarNamesTests
{
    private const string Tags = "en-US en-GB en-AU en-CA de-DE de-CH fr-FR fr-CA es-ES es-MX it-IT pt-BR pt-PT nl-NL sv-SE da-DK nb-NO fi-FI pl-PL cs-CZ sk-SK "
        + "hu-HU ro-RO bg-BG el-GR tr-TR ru-RU uk-UA he-IL ar-SA hi-IN th-TH vi-VN id-ID ja-JP zh-CN zh-TW ko-KR hr-HR sl-SI et-EE lv-LV lt-LT ca-ES";

    [TestMethod]
    public void EveryLanguageOfTheSpec_HasAllNames()
    {
        Assert.AreEqual(Tags, string.Join(' ', CalendarNames.All.Select(static set => set.Tag)));
        foreach (CalendarNameSet set in CalendarNames.All)
        {
            foreach (IReadOnlyList<string> months in new[] { set.Months, set.AbbreviatedMonths, set.StandAloneMonths, set.AbbreviatedStandAloneMonths })
            {
                Assert.HasCount(12, months, set.Tag);
                Assert.IsFalse(months.Any(string.IsNullOrWhiteSpace), set.Tag);
            }

            Assert.HasCount(7, set.Days, set.Tag);
            Assert.HasCount(7, set.AbbreviatedDays, set.Tag);
            Assert.IsFalse(set.Days.Concat(set.AbbreviatedDays).Append(set.Am).Append(set.Pm).Any(string.IsNullOrWhiteSpace), set.Tag);
        }
    }

    [TestMethod]
    [DataRow("de-DE", "März", "März", "Sonntag")]
    [DataRow("ja-JP", "3月", "3月", "日曜日")]
    [DataRow("ar-SA", "مارس", "مارس", "الأحد")]
    [DataRow("ru-RU", "марта", "март", "воскресенье")]
    public void Names_ByLanguage(string tag, string march, string marchAlone, string sunday)
    {
        CalendarNameSet set = CalendarNames.All.Single(s => s.Tag == tag);

        Assert.AreEqual(march, set.Months[2]);
        Assert.AreEqual(marchAlone, set.StandAloneMonths[2]);
        Assert.AreEqual(sunday, set.Days[0]);
    }
}
