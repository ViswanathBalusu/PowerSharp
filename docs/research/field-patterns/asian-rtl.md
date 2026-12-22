# Date field patterns: Asian, right-to-left and Indic languages

Recorded for T11.07.02 and T11.07.03 (FR-TXT-164). Source: a presentation that the team made with PowerPoint and filled with one `a:fld` of every date type per language
(`a:rPr lang`), then opened again with PowerPoint, which evaluates the fields; the text of each shape was read through the object model.

- Tool: Microsoft PowerPoint 16.0 build 20625, 32-bit, Office Home & Business 2019 (retail), Windows 11.
- Instant: 2026-12-22 03:06:32 local time (a Tuesday). `datetime` and `datetimeFigureOut` wrote the same text as `datetime1` in every language.
- Observed: order, separators, literals, name forms, year digits and the padding of hours, minutes and seconds.
- Not observable on that instant, taken from Unicode CLDR 49.0.0: the padding of the day and the month (widths of the CLDR `dateFormats`) and every PM designator.
- A trailing space in a text is where PowerPoint writes an empty designator; it is stored as a literal space with a 12-hour clock, which is inferred and not observed.
- In the Stored column `L` is a month name that stands alone and `TT` the English AM or PM.

## Calendar and digit questions (spec 11 open question 4)

PowerPoint did not keep to the Gregorian calendar with ASCII digits for these, on this machine with its United States system locale:

- `he-IL` datetime1 to datetime7: the Hebrew calendar in Hebrew letters.
- `ar-SA` datetime1 to datetime7: the Hijri calendar; datetime8 to datetime11 and datetime13 write the Levantine month names of the Gregorian calendar.
- `hi-IN` datetime1 to datetime7: the Indian national (Saka) calendar, partly with Devanagari digits; datetime8, datetime12 and datetime13 use Devanagari digits.
- `th-TH`: the Buddhist year in every date; datetime8 to datetime13 use Thai digits.
- `ko-KR` datetime3 and datetime7: the Dangi year.
- `ja-JP` datetime3, datetime6 and datetime7: the era year; datetime7 in Japanese numerals.
- `zh-TW` datetime6 to datetime9: Chinese numerals.

Not observed: other system locales, `fa-IR`, and whether an `altLang` or a calendar setting changes any of this.

## ja-JP

English names in datetime2, 5. Another calendar or native digits in datetime3, 6, 7, stored as Gregorian with ASCII digits.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `12/22/2026` | `M/d/yyyy` |
| `datetime2` | `Tuesday, December 22, 2026` | `dddd, MMMM d, yyyy` |
| `datetime3` | `令和8年12月22日` | `yyyy年M月d日` |
| `datetime4` | `2026年12月22日` | `yyyy年M月d日` |
| `datetime5` | `22-Dec-26` | `d-MMM-yy` |
| `datetime6` | `令和8年12月` | `yyyy年M月` |
| `datetime7` | `令和八年十二月二十二日` | `yyyy年M月d日` |
| `datetime8` | `26/12/22 3時6分` | `yy/MM/dd H時m分` |
| `datetime9` | `26/12/22 3時6分32秒` | `yy/MM/dd H時m分ss秒` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3時6分` | `H時m分` |
| `datetime13` | `3時6分32秒` | `H時m分ss秒` |

## zh-CN

English names in datetime5, 7, 9.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `12/22/2026` | `M/d/yyyy` |
| `datetime2` | `2026年12月22日` | `yyyy年M月d日` |
| `datetime3` | `2026年12月22日星期二` | `yyyy年M月d日dddd` |
| `datetime4` | `2026年12月22日星期二` | `yyyy年M月d日dddd` |
| `datetime5` | `22-Dec-26` | `d-MMM-yy` |
| `datetime6` | `2026年12月` | `yyyy年M月` |
| `datetime7` | `Dec-26` | `LLL-yy` |
| `datetime8` | `2026年12月22日3时6分` | `yyyy年M月d日H时m分` |
| `datetime9` | `12/22/2026 3:06:32 AM` | `M/d/yyyy h:mm:ss tt` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `上午3时6分` | `tth时m分` |
| `datetime13` | `上午3时6分32秒` | `tth时m分ss秒` |

## zh-TW

English names in datetime5, 12, 13. Another calendar or native digits in datetime4, 6, 7, 8, 9, stored as Gregorian with ASCII digits.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `12/22/2026` | `M/d/yyyy` |
| `datetime2` | `2026年12月22日` | `yyyy年M月d日` |
| `datetime3` | `2026年12月22日` | `yyyy年M月d日` |
| `datetime4` | `2026年12月22日星期二` | `yyyy年M月d日dddd` |
| `datetime5` | `22-Dec-26` | `d-MMM-yy` |
| `datetime6` | `二○二六年十二月二十二日星期二` | `yyyy年M月d日dddd` |
| `datetime7` | `二○二六年十二月二十二日星期二` | `yyyy年M月d日dddd` |
| `datetime8` | `二○二六年十二月二十二日` | `yyyy年M月d日` |
| `datetime9` | `二○二六年十二月二十二日星期二` | `yyyy年M月d日dddd` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm tt` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss tt` |

## ko-KR

English names in datetime5, 8, 9. Another calendar or native digits in datetime3, 7, stored as Gregorian with ASCII digits.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `12/22/2026` | `M/d/yyyy` |
| `datetime2` | `2026년 12월 22일 화요일` | `yyyy년 M월 d일 dddd` |
| `datetime3` | `단기 4359년 12월 22일` | `yyyy년 M월 d일` |
| `datetime4` | `2026년 12월 22일` | `yyyy년 M월 d일` |
| `datetime5` | `22-Dec-26` | `d-MMM-yy` |
| `datetime6` | `2026년 12월` | `yyyy년 M월` |
| `datetime7` | `단기 4359년 12월` | `yyyy년 M월` |
| `datetime8` | `12/22/2026 3:06 AM` | `M/d/yyyy h:mm tt` |
| `datetime9` | `12/22/2026 3:06:32 AM` | `M/d/yyyy h:mm:ss tt` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `오전 3시 6분` | `tt h시 m분` |
| `datetime13` | `오전 3시 6분 32초` | `tt h시 m분 ss초` |

## he-IL

Another calendar or native digits in datetime1, 2, 3, 4, 5, 6, 7, stored as Gregorian with ASCII digits.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `י"ב/טבת/תשפ"ז` | `d/MMMM/yyyy` |
| `datetime2` | `יום שלישי י"ב טבת תשפ"ז` | `dddd d MMMM yyyy` |
| `datetime3` | `י"ב טבת תשפ"ז` | `d MMMM yyyy` |
| `datetime4` | `י"ב.טבת.תשפ"ז` | `d.MMMM.yyyy` |
| `datetime5` | `י"ב/טבת/תשפ"ז 03:06` | `d/MMMM/yyyy HH:mm` |
| `datetime6` | `י"ב-טבת-תשפ"ז` | `d-MMMM-yyyy` |
| `datetime7` | `י"ב/טבת/תשפ"ז 03:06:32` | `d/MMMM/yyyy HH:mm:ss` |
| `datetime8` | `22 דצמבר 26` | `d MMMM yy` |
| `datetime9` | `22 דצמבר, 2026` | `d MMMM, yyyy` |
| `datetime10` | `דצמבר 26` | `LLLL yy` |
| `datetime11` | `יום שלישי 22 דצמבר 2026` | `dddd d MMMM yyyy` |
| `datetime12` | `22/12/2026 03:06` | `d/M/yyyy HH:mm` |
| `datetime13` | `22.12.2026` | `d.M.yyyy` |

## ar-SA

Another calendar or native digits in datetime1, 2, 3, 4, 5, 6, 7, stored as Gregorian with ASCII digits.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `13/07/1448` | `d/MM/yyyy` |
| `datetime2` | `الثلاثاء، 13 رجب، 1448` | `dddd، d MMMM، yyyy` |
| `datetime3` | `13 رجب، 1448` | `d MMMM، yyyy` |
| `datetime4` | `13/07/48` | `d/MM/yy` |
| `datetime5` | `1448-07-13` | `yyyy-MM-d` |
| `datetime6` | `13-رجب-48` | `d-MMMM-yy` |
| `datetime7` | `13 رجب 1448` | `d MMMM yyyy` |
| `datetime8` | `22 كانون الأول، 26` | `d كانون الأول، yy` |
| `datetime9` | `22 كانون الأول 2026` | `d كانون الأول yyyy` |
| `datetime10` | `الثلاثاء، 22 كانون الأول، 2026` | `dddd، d كانون الأول، yyyy` |
| `datetime11` | `كانون الأول-26` | `كانون الأول-yy` |
| `datetime12` | `22/12/2026 03:06 ص` | `d/M/yyyy hh:mm tt` |
| `datetime13` | `22-كانون الأول-26` | `d-كانون الأول-yy` |

## hi-IN

AM `पूर्वाह्न` observed, PM `pm` from CLDR. Another calendar or native digits in datetime1, 2, 3, 4, 5, 6, 7, 8, 11, 12, 13, stored as Gregorian with ASCII digits. CLDR names differ from the observed ones in datetime9, 10, 11.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `मंगलवार, 1 पौसा 1948` | `dddd, d MMMM yyyy` |
| `datetime2` | `01 पौसा 1948` | `dd MMMM yyyy` |
| `datetime3` | `०१/१०/१९४८` | `dd/MM/yyyy` |
| `datetime4` | `1-पौसा-1948` | `d-MMMM-yyyy` |
| `datetime5` | `०१ पौसा. १९४८` | `dd MMMM. yyyy` |
| `datetime6` | `०१/१०/४८ ३:०६` | `dd/MM/yy H:mm` |
| `datetime7` | `३:०६ पूर्वाह्न` | `h:mm tt` |
| `datetime8` | `२२/१२/२६` | `d/M/yy` |
| `datetime9` | `मंगलवार, 22 दिसम्बर 2026` | `dddd, d MMMM yyyy` |
| `datetime10` | `22-दिसम्बर-2026` | `d-MMMM-yyyy` |
| `datetime11` | `दिसम्बर-२६` | `MMMM-yy` |
| `datetime12` | `२२/१२/२६ ३:०६` | `d/M/yy H:mm` |
| `datetime13` | `३:०६:३२ पूर्वाह्न` | `h:mm:ss tt` |

## th-TH

Another calendar or native digits in datetime1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, stored as Gregorian with ASCII digits.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/69` | `d/M/yy` |
| `datetime2` | `วันอังคารที่ 22 ธันวาคม พ.ศ. 2569` | `ddddที่ d MMMM พ.ศ. yyyy` |
| `datetime3` | `22 ธันวาคม 2569` | `d MMMM yyyy` |
| `datetime4` | `22 ธ.ค. 69` | `d MMM yy` |
| `datetime5` | `ธันวาคม 69` | `LLLL yy` |
| `datetime6` | `22/12/69 03:06 น.` | `d/M/yy HH:mm น.` |
| `datetime7` | `22/12/69 03:06:32 น.` | `d/M/yy HH:mm:ss น.` |
| `datetime8` | `๒๒/๑๒/๖๙` | `d/M/yy` |
| `datetime9` | `วันอังคารที่ ๒๒ ธันวาคม พ.ศ. ๒๕๖๙` | `ddddที่ d MMMM พ.ศ. yyyy` |
| `datetime10` | `๒๒ ธันวาคม ๒๕๖๙` | `d MMMM yyyy` |
| `datetime11` | `๒๒ ธ.ค. ๖๙` | `d MMM yy` |
| `datetime12` | `๒๒/๑๒/๖๙ ๐๓:๐๖ น.` | `d/M/yy HH:mm น.` |
| `datetime13` | `๒๒/๑๒/๒๕๖๙ ๐๓:๐๖:๓๒ น.` | `d/M/yyyy HH:mm:ss น.` |

## vi-VN

CLDR names differ from the observed ones in datetime2, 3, 5, 6, 7.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `d/M/yyyy` |
| `datetime2` | `Thứ Ba, 22 Tháng Mười Hai 2026` | `dddd, d MMMM yyyy` |
| `datetime3` | `22 Tháng Mười Hai 2026` | `d MMMM yyyy` |
| `datetime4` | `22/12/26` | `d/M/yy` |
| `datetime5` | `22-Thg12-26` | `d-MMM-yy` |
| `datetime6` | `22-Tháng Mười Hai-26` | `d-MMMM-yy` |
| `datetime7` | `Thg12-26` | `MMM-yy` |
| `datetime8` | `22/12/2026 3:06 SA` | `d/M/yyyy h:mm tt` |
| `datetime9` | `22/12/2026 3:06:32 SA` | `d/M/yyyy h:mm:ss tt` |
| `datetime10` | `3:06 SA` | `h:mm tt` |
| `datetime11` | `3:06:32 SA` | `h:mm:ss tt` |
| `datetime12` | `03:06` | `HH:mm` |
| `datetime13` | `03:06:32` | `HH:mm:ss` |

## id-ID

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `d/M/yyyy` |
| `datetime2` | `Selasa, 22 Desember 2026` | `dddd, d MMMM yyyy` |
| `datetime3` | `22.12.26` | `d.M.yy` |
| `datetime4` | `22 Desember 2026` | `d MMMM yyyy` |
| `datetime5` | `22-Des-26` | `d-MMM-yy` |
| `datetime6` | `Desember 26` | `LLLL yy` |
| `datetime7` | `Des-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 03.06` | `d/M/yyyy HH.mm` |
| `datetime9` | `22/12/2026 03.06.32` | `d/M/yyyy HH.mm.ss` |
| `datetime10` | `03.06` | `HH.mm` |
| `datetime11` | `03.06.32` | `HH.mm.ss` |
| `datetime12` | `3.06 AM` | `h.mm tt` |
| `datetime13` | `3.06.32 AM` | `h.mm.ss tt` |
