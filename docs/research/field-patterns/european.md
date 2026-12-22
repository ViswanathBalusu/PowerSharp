# Date field patterns: European and other Latin-script languages

Recorded for T11.07.02 and T11.07.03 (FR-TXT-164). Source: a presentation that the team made with PowerPoint and filled with one `a:fld` of every date type per language
(`a:rPr lang`), then opened again with PowerPoint, which evaluates the fields; the text of each shape was read through the object model.

- Tool: Microsoft PowerPoint 16.0 build 20625, 32-bit, Office Home & Business 2019 (retail), Windows 11.
- Instant: 2026-12-22 03:06:32 local time (a Tuesday). `datetime` and `datetimeFigureOut` wrote the same text as `datetime1` in every language.
- Observed: order, separators, literals, name forms, year digits and the padding of hours, minutes and seconds.
- Not observable on that instant, taken from Unicode CLDR 49.0.0: the padding of the day and the month (widths of the CLDR `dateFormats`) and every PM designator.
- A trailing space in a text is where PowerPoint writes an empty designator; it is stored as a literal space with a 12-hour clock, which is inferred and not observed.
- In the Stored column `L` is a month name that stands alone and `TT` the English AM or PM.

## en-US

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `12/22/2026` | `M/d/yyyy` |
| `datetime2` | `Tuesday, December 22, 2026` | `dddd, MMMM d, yyyy` |
| `datetime3` | `22 December 2026` | `d MMMM yyyy` |
| `datetime4` | `December 22, 2026` | `MMMM d, yyyy` |
| `datetime5` | `22-Dec-26` | `d-MMM-yy` |
| `datetime6` | `December 26` | `LLLL yy` |
| `datetime7` | `Dec-26` | `LLL-yy` |
| `datetime8` | `12/22/2026 3:06 AM` | `M/d/yyyy h:mm tt` |
| `datetime9` | `12/22/2026 3:06:32 AM` | `M/d/yyyy h:mm:ss tt` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm tt` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss tt` |

## en-GB

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `dd/MM/yyyy` |
| `datetime2` | `Tuesday, 22 December 2026` | `dddd, d MMMM yyyy` |
| `datetime3` | `22 December, 2026` | `d MMMM, yyyy` |
| `datetime4` | `22 December 2026` | `d MMMM yyyy` |
| `datetime5` | `22-Dec-26` | `d-MMM-yy` |
| `datetime6` | `December 26` | `LLLL yy` |
| `datetime7` | `Dec-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 03:06` | `dd/MM/yyyy HH:mm` |
| `datetime9` | `22/12/2026 03:06:32` | `dd/MM/yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm TT` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss TT` |

## en-AU

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `d/M/yyyy` |
| `datetime2` | `Tuesday, 22 December 2026` | `dddd, d MMMM yyyy` |
| `datetime3` | `22 December, 2026` | `d MMMM, yyyy` |
| `datetime4` | `22 December 2026` | `d MMMM yyyy` |
| `datetime5` | `22-Dec-26` | `d-MMM-yy` |
| `datetime6` | `December 26` | `LLLL yy` |
| `datetime7` | `Dec-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 3:06 AM` | `d/M/yyyy h:mm TT` |
| `datetime9` | `22/12/2026 3:06:32 AM` | `d/M/yyyy h:mm:ss TT` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm TT` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss TT` |

## en-CA

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `2026-12-22` | `yyyy-MM-dd` |
| `datetime2` | `Tuesday, December 22, 2026` | `dddd, MMMM d, yyyy` |
| `datetime3` | `22 December 2026` | `d MMMM yyyy` |
| `datetime4` | `December 22, 2026` | `MMMM d, yyyy` |
| `datetime5` | `26-Dec-22` | `yy-MMM-d` |
| `datetime6` | `December 26` | `LLLL yy` |
| `datetime7` | `Dec-26` | `LLL-yy` |
| `datetime8` | `2026-12-22 3:06 AM` | `yyyy-MM-dd h:mm TT` |
| `datetime9` | `2026-12-22 3:06:32 AM` | `yyyy-MM-dd h:mm:ss TT` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm TT` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss TT` |

## de-DE

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `Dienstag, 22. Dezember 2026` | `dddd, d. MMMM yyyy` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22. Dezember 2026` | `d. MMMM yyyy` |
| `datetime5` | `26-12-22` | `yy-MM-dd` |
| `datetime6` | `Dezember 26` | `LLLL yy` |
| `datetime7` | `Dez-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 03:06` | `dd.MM.yyyy HH:mm` |
| `datetime9` | `22.12.2026 03:06:32` | `dd.MM.yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## de-CH

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `Dienstag, 22. Dezember 2026` | `dddd, d. MMMM yyyy` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22. Dezember 2026` | `d. MMMM yyyy` |
| `datetime5` | `26-12-22` | `yy-MM-dd` |
| `datetime6` | `Dezember 26` | `LLLL yy` |
| `datetime7` | `Dez-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 03:06` | `dd.MM.yyyy HH:mm` |
| `datetime9` | `22.12.2026 03:06:32` | `dd.MM.yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm tt` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss tt` |

## fr-FR

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `dd/MM/yyyy` |
| `datetime2` | `mardi 22 décembre 2026` | `dddd d MMMM yyyy` |
| `datetime3` | `22.12.26` | `dd.MM.yy` |
| `datetime4` | `22 décembre 2026` | `d MMMM yyyy` |
| `datetime5` | `22-déc.-26` | `d-MMM-yy` |
| `datetime6` | `décembre 26` | `LLLL yy` |
| `datetime7` | `déc.-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 03:06` | `dd/MM/yyyy HH:mm` |
| `datetime9` | `22/12/2026 03:06:32` | `dd/MM/yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## fr-CA

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `2026-12-22` | `yyyy-MM-dd` |
| `datetime2` | `mardi, 22 décembre 2026` | `dddd, d MMMM yyyy` |
| `datetime3` | `26/12/22` | `yy/MM/dd` |
| `datetime4` | `22 décembre 2026` | `d MMMM yyyy` |
| `datetime5` | `26-déc.-22` | `yy-MMM-d` |
| `datetime6` | `décembre 26` | `LLLL yy` |
| `datetime7` | `déc.-26` | `LLL-yy` |
| `datetime8` | `2026-12-22 03:06` | `yyyy-MM-dd HH:mm` |
| `datetime9` | `2026-12-22 03:06:32` | `yyyy-MM-dd HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## es-ES

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `d/M/yyyy` |
| `datetime2` | `martes, 22 de diciembre de 2026` | `dddd, d 'de' MMMM 'de' yyyy` |
| `datetime3` | `22.12.26` | `d.M.yy` |
| `datetime4` | `22 de diciembre de 2026` | `d 'de' MMMM 'de' yyyy` |
| `datetime5` | `22-dic.-26` | `d-MMM.-yy` |
| `datetime6` | `diciembre de 2026` | `LLLL 'de' yyyy` |
| `datetime7` | `dic.-26` | `LLL.-yy` |
| `datetime8` | `22/12/2026 3:06` | `d/M/yyyy H:mm` |
| `datetime9` | `22/12/2026 3:06:32` | `d/M/yyyy H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## es-MX

AM `a. m.` observed, PM `p.m.` from CLDR.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `dd/MM/yyyy` |
| `datetime2` | `martes, 22 de diciembre de 2026` | `dddd, d 'de' MMMM 'de' yyyy` |
| `datetime3` | `22.12.26` | `dd.MM.yy` |
| `datetime4` | `22 de diciembre de 2026` | `d 'de' MMMM 'de' yyyy` |
| `datetime5` | `22-dic.-26` | `d-MMM.-yy` |
| `datetime6` | `diciembre de 2026` | `LLLL 'de' yyyy` |
| `datetime7` | `dic.-26` | `LLL.-yy` |
| `datetime8` | `22/12/2026 03:06 a. m.` | `dd/MM/yyyy hh:mm tt` |
| `datetime9` | `22/12/2026 03:06:32 a. m.` | `dd/MM/yyyy hh:mm:ss tt` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 a. m.` | `h:mm tt` |
| `datetime13` | `3:06:32 a. m.` | `h:mm:ss tt` |

## it-IT

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `dd/MM/yyyy` |
| `datetime2` | `martedì 22 dicembre 2026` | `dddd d MMMM yyyy` |
| `datetime3` | `dic. ’26` | `LLL. ’yy` |
| `datetime4` | `22 dicembre 2026` | `d MMMM yyyy` |
| `datetime5` | `22-12.-26` | `dd-MM.-yy` |
| `datetime6` | `dicembre ’26` | `LLLL ’yy` |
| `datetime7` | `dic-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 03:06` | `dd/MM/yyyy HH:mm` |
| `datetime9` | `22/12/2026 03:06:32` | `dd/MM/yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## pt-BR

CLDR names differ from the observed ones in datetime5, 7.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `dd/MM/yyyy` |
| `datetime2` | `terça-feira, 22 de dezembro de 2026` | `dddd, d 'de' MMMM 'de' yyyy` |
| `datetime3` | `22.12.26` | `dd.MM.yy` |
| `datetime4` | `22 de dezembro de 2026` | `d 'de' MMMM 'de' yyyy` |
| `datetime5` | `22-dez-26` | `d-LLL-yy` |
| `datetime6` | `dezembro de 26` | `LLLL 'de' yy` |
| `datetime7` | `dez-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 03:06` | `dd/MM/yyyy HH:mm` |
| `datetime9` | `22/12/2026 03:06:32` | `dd/MM/yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## pt-PT

CLDR names differ from the observed ones in datetime5, 7.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `dd/MM/yyyy` |
| `datetime2` | `terça-feira, 22 de dezembro de 2026` | `dddd, d 'de' MMMM 'de' yyyy` |
| `datetime3` | `22.12.26` | `dd.MM.yy` |
| `datetime4` | `22 de dezembro de 2026` | `d 'de' MMMM 'de' yyyy` |
| `datetime5` | `22-dez-26` | `dd-LLL-yy` |
| `datetime6` | `dezembro de 26` | `LLLL 'de' yy` |
| `datetime7` | `dez-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 03:06` | `dd/MM/yyyy HH:mm` |
| `datetime9` | `22/12/2026 03:06:32` | `dd/MM/yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## nl-NL

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22-12-2026` | `dd-MM-yyyy` |
| `datetime2` | `dinsdag 22 december 2026` | `dddd d MMMM yyyy` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22 december 2026` | `d MMMM yyyy` |
| `datetime5` | `22-dec-26` | `d-MMM-yy` |
| `datetime6` | `december ’26` | `LLLL ’yy` |
| `datetime7` | `dec-26` | `LLL-yy` |
| `datetime8` | `22-12-2026 03:06` | `dd-MM-yyyy HH:mm` |
| `datetime9` | `22-12-2026 03:06:32` | `dd-MM-yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## sv-SE

CLDR names differ from the observed ones in datetime5.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `2026-12-22` | `yyyy-MM-dd` |
| `datetime2` | `tisdag den 22 december 2026` | `dddd 'den' d MMMM yyyy` |
| `datetime3` | `26-12-22` | `yy-MM-dd` |
| `datetime4` | `22 december 2026` | `d MMMM yyyy` |
| `datetime5` | `22 dec -26` | `d MMM -yy` |
| `datetime6` | `december 2026` | `LLLL yyyy` |
| `datetime7` | `den 22 december 2026` | `'den' d MMMM yyyy` |
| `datetime8` | `2026-12-22 03:06` | `yyyy-MM-dd HH:mm` |
| `datetime9` | `26-12-22 03:06` | `yy-MM-dd HH:mm` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3.06 ` | `h.mm ` |
| `datetime13` | `3.06` | `H.mm` |

## da-DK

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22-12-2026` | `dd-MM-yyyy` |
| `datetime2` | `22. december 2026` | `d. MMMM yyyy` |
| `datetime3` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime4` | `26-12-22` | `yy-MM-dd` |
| `datetime5` | `december 2026` | `LLLL yyyy` |
| `datetime6` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime7` | `22/12 2026` | `dd/MM yyyy` |
| `datetime8` | `22-12-2026 03:06` | `dd-MM-yyyy HH:mm` |
| `datetime9` | `22-12-2026 03:06:32` | `dd-MM-yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## nb-NO

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `tirsdag 22. desember 2026` | `dddd d. MMMM yyyy` |
| `datetime3` | `2026.12.22` | `yyyy.MM.dd` |
| `datetime4` | `22. desember 2026` | `d. MMMM yyyy` |
| `datetime5` | `22. des. 2026` | `d. MMM yyyy` |
| `datetime6` | `desember 26` | `LLLL yy` |
| `datetime7` | `22. des.` | `d. MMM` |
| `datetime8` | `22.12.2026 03:06` | `dd.MM.yyyy HH:mm` |
| `datetime9` | `22.12.2026 03:06:32` | `dd.MM.yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 a.m.` | `h:mm tt` |
| `datetime13` | `3:06:32 a.m.` | `h:mm:ss tt` |

## fi-FI

CLDR names differ from the observed ones in datetime2, 5, 7.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `d.M.yyyy` |
| `datetime2` | `tiistai 22. joulukuu 2026` | `dddd d. LLLL yyyy` |
| `datetime3` | `22/12/26` | `d/M/yy` |
| `datetime4` | `22. joulukuu 2026` | `d. LLLL yyyy` |
| `datetime5` | `22-jouluk-26` | `d-LLL-yy` |
| `datetime6` | `joulukuu 26` | `LLLL yy` |
| `datetime7` | `jouluk-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 3.06` | `d.M.yyyy H.mm` |
| `datetime9` | `22.12.2026 3.06.32` | `d.M.yyyy H.mm.ss` |
| `datetime10` | `03.06` | `HH.mm` |
| `datetime11` | `03.06.32` | `HH.mm.ss` |
| `datetime12` | `3.06 ap.` | `h.mm tt` |
| `datetime13` | `3.06.32 ap.` | `h.mm.ss tt` |

## pl-PL

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `d.MM.yyyy` |
| `datetime2` | `wtorek, 22 grudnia 2026` | `dddd, d MMMM yyyy` |
| `datetime3` | `22/12/26` | `d/MM/yy` |
| `datetime4` | `22 grudnia 2026` | `d MMMM yyyy` |
| `datetime5` | `22-gru-26` | `d-MMM-yy` |
| `datetime6` | `grudzień 26` | `LLLL yy` |
| `datetime7` | `gru-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 03:06` | `d.MM.yyyy HH:mm` |
| `datetime9` | `22.12.2026 03:06:32` | `d.MM.yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm tt` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss tt` |

## cs-CZ

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `úterý 22. prosince 2026` | `dddd d. MMMM yyyy` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22. prosince 2026` | `d. MMMM yyyy` |
| `datetime5` | `22-pro-26` | `d-MMM-yy` |
| `datetime6` | `prosinec ’26` | `LLLL ’yy` |
| `datetime7` | `pro-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 3:06` | `dd.MM.yyyy H:mm` |
| `datetime9` | `22.12.2026 3:06:32` | `dd.MM.yyyy H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 dop.` | `h:mm tt` |
| `datetime13` | `3:06:32 dop.` | `h:mm:ss tt` |

## sk-SK

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22. 12. 2026` | `d. M. yyyy` |
| `datetime2` | `utorok 22. decembra 2026` | `dddd d. MMMM yyyy` |
| `datetime3` | `22/12/26` | `d/M/yy` |
| `datetime4` | `22. decembra 2026` | `d. MMMM yyyy` |
| `datetime5` | `22-dec-26` | `d-MMM-yy` |
| `datetime6` | `december 26` | `LLLL yy` |
| `datetime7` | `dec-26` | `LLL-yy` |
| `datetime8` | `22. 12. 2026 3:06` | `d. M. yyyy H:mm` |
| `datetime9` | `22. 12. 2026 3:06:32` | `d. M. yyyy H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm tt` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss tt` |

## hu-HU

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `2026. 12. 22.` | `yyyy. MM. dd.` |
| `datetime2` | `2026. december 22., kedd` | `yyyy. MMMM d., dddd` |
| `datetime3` | `’26 dec.` | `’yy LLL` |
| `datetime4` | `2026. december 22.` | `yyyy. MMMM d.` |
| `datetime5` | `26-dec.-22` | `yy-MMM-d` |
| `datetime6` | `’26 december` | `’yy LLLL` |
| `datetime7` | `dec.-26` | `LLL-yy` |
| `datetime8` | `2026. 12. 22. 3:06` | `yyyy. MM. dd. H:mm` |
| `datetime9` | `2026. 12. 22. 3:06:32` | `yyyy. MM. dd. H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `de. 3:06` | `tt h:mm` |
| `datetime13` | `de. 3:06:32` | `tt h:mm:ss` |

## ro-RO

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `marți, 22 decembrie 2026` | `dddd, d MMMM yyyy` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22 decembrie 2026` | `d MMMM yyyy` |
| `datetime5` | `22-dec.-26` | `d-MMM-yy` |
| `datetime6` | `decembrie 26` | `LLLL yy` |
| `datetime7` | `dec.-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 03:06` | `dd.MM.yyyy HH:mm` |
| `datetime9` | `22.12.2026 03:06:32` | `dd.MM.yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 a.m.` | `h:mm tt` |
| `datetime13` | `3:06:32 a.m.` | `h:mm:ss tt` |

## bg-BG

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026 г.` | `d.MM.yyyy г.` |
| `datetime2` | `вторник, 22 декември 2026 г.` | `dddd, d MMMM yyyy г.` |
| `datetime3` | `22/12/26` | `d/MM/yy` |
| `datetime4` | `22 декември 2026 г.` | `d MMMM yyyy г.` |
| `datetime5` | `22-дек-26` | `d-MMM-yy` |
| `datetime6` | `декември 26 г` | `LLLL yy г` |
| `datetime7` | `дек-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 г. 3:06` | `d.MM.yyyy г. H:mm` |
| `datetime9` | `22.12.2026 г. 3:06:32` | `d.MM.yyyy г. H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## el-GR

AM `πμ` observed, PM `μ.μ.` from CLDR.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `d/M/yyyy` |
| `datetime2` | `Τρίτη, 22 Δεκεμβρίου 2026` | `dddd, d MMMM yyyy` |
| `datetime3` | `22.12.26` | `d.M.yy` |
| `datetime4` | `22 Δεκεμβρίου 2026` | `d MMMM yyyy` |
| `datetime5` | `22-Δεκ-26` | `d-MMM-yy` |
| `datetime6` | `Δεκέμβριος 26` | `LLLL yy` |
| `datetime7` | `Δεκ-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 3:06 πμ` | `d/M/yyyy h:mm tt` |
| `datetime9` | `22/12/2026 3:06:32 πμ` | `d/M/yyyy h:mm:ss tt` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 πμ` | `h:mm tt` |
| `datetime13` | `3:06:32 πμ` | `h:mm:ss tt` |

## tr-TR

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `d.MM.yyyy` |
| `datetime2` | `22 Aralık 2026 Salı` | `d MMMM yyyy dddd` |
| `datetime3` | `22/12/26` | `d/MM/yy` |
| `datetime4` | `22 Aralık 2026` | `d MMMM yyyy` |
| `datetime5` | `22-Ara-26` | `d-MMM-yy` |
| `datetime6` | `Aralık 26` | `LLLL yy` |
| `datetime7` | `Ara-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 03:06` | `d.MM.yyyy HH:mm` |
| `datetime9` | `22.12.2026 03:06:32` | `d.MM.yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ÖÖ` | `h:mm tt` |
| `datetime13` | `3:06:32 ÖÖ` | `h:mm:ss tt` |

## ru-RU

CLDR names differ from the observed ones in datetime5, 7.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `вторник, 22 декабря 2026 г.` | `dddd, d MMMM yyyy г.` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22 декабря 2026 г.` | `d MMMM yyyy г.` |
| `datetime5` | `22-дек-26` | `d-LLL-yy` |
| `datetime6` | `декабрь 26` | `LLLL yy` |
| `datetime7` | `дек-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 3:06` | `dd.MM.yyyy H:mm` |
| `datetime9` | `22.12.2026 3:06:32` | `dd.MM.yyyy H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## uk-UA

CLDR names differ from the observed ones in datetime5, 7.

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `вівторок, 22 грудня 2026 р.` | `dddd, d MMMM yyyy р.` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22 грудня 2026 р.` | `d MMMM yyyy р.` |
| `datetime5` | `22-гру-26` | `d-LLL-yy` |
| `datetime6` | `грудень 26 р` | `LLLL yy р` |
| `datetime7` | `гру-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 3:06` | `dd.MM.yyyy H:mm` |
| `datetime9` | `22.12.2026 3:06:32` | `dd.MM.yyyy H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## hr-HR

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026.` | `dd.MM.yyyy.` |
| `datetime2` | `utorak, 22. prosinca 2026.` | `dddd, d. MMMM yyyy.` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22. prosinca 2026.` | `d. MMMM yyyy.` |
| `datetime5` | `22-pro.-26` | `d-MMM.-yy` |
| `datetime6` | `prosinca 26` | `MMMM yy` |
| `datetime7` | `pro.-26` | `LLL.-yy` |
| `datetime8` | `22.12.2026. 3:06` | `dd.MM.yyyy. H:mm` |
| `datetime9` | `22.12.2026. 3:06:32` | `dd.MM.yyyy. H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 ` | `h:mm ` |
| `datetime13` | `3:06:32 ` | `h:mm:ss ` |

## sl-SI

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22. 12. 2026` | `d. M. yyyy` |
| `datetime2` | `torek, 22. december 2026` | `dddd, d. MMMM yyyy` |
| `datetime3` | `22/12/26` | `d/M/yy` |
| `datetime4` | `22. december 2026` | `d. MMMM yyyy` |
| `datetime5` | `22-dec.-26` | `d-MMM-yy` |
| `datetime6` | `december 26` | `LLLL yy` |
| `datetime7` | `dec.-26` | `LLL-yy` |
| `datetime8` | `22. 12. 2026 03:06` | `d. M. yyyy HH:mm` |
| `datetime9` | `22. 12. 2026 03:06:32` | `d. M. yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 dop.` | `h:mm tt` |
| `datetime13` | `3:06:32 dop.` | `h:mm:ss tt` |

## et-EE

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `teisipäev, 22. detsember 2026` | `dddd, d. MMMM yyyy` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `22. detsember 2026` | `d. MMMM yyyy` |
| `datetime5` | `22-dets-26` | `d-MMM-yy` |
| `datetime6` | `detsember 26` | `LLLL yy` |
| `datetime7` | `dets-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 03:06` | `dd.MM.yyyy HH:mm` |
| `datetime9` | `22.12.2026 03:06:32` | `dd.MM.yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 AM` | `h:mm tt` |
| `datetime13` | `3:06:32 AM` | `h:mm:ss tt` |

## lv-LV

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22.12.2026` | `dd.MM.yyyy` |
| `datetime2` | `otrdiena, 2026. gada 22. decembris` | `dddd, yyyy. 'gada' d. MMMM` |
| `datetime3` | `22/12/26` | `dd/MM/yy` |
| `datetime4` | `2026. gada 22. decembris` | `yyyy. 'gada' d. MMMM` |
| `datetime5` | `22-dec.-26` | `d-MMM-yy` |
| `datetime6` | `26 decembris` | `yy LLLL` |
| `datetime7` | `dec.-26` | `LLL-yy` |
| `datetime8` | `22.12.2026 03:06` | `dd.MM.yyyy HH:mm` |
| `datetime9` | `22.12.2026 03:06:32` | `dd.MM.yyyy HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 priekšp.` | `h:mm tt` |
| `datetime13` | `3:06:32 priekšp.` | `h:mm:ss tt` |

## lt-LT

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `2026-12-22` | `yyyy-MM-dd` |
| `datetime2` | `2026 m. gruodžio 22 d., antradienis` | `yyyy 'm'. MMMM d 'd'., dddd` |
| `datetime3` | `26/12/22` | `yy/MM/dd` |
| `datetime4` | `2026 m. gruodžio 22 d.` | `yyyy 'm'. MMMM d 'd'.` |
| `datetime5` | `26-gruod.-22` | `yy-MMM-dd` |
| `datetime6` | `26 m. gruodis` | `yy 'm'. LLLL` |
| `datetime7` | `gruod.-26` | `LLL-yy` |
| `datetime8` | `2026-12-22 03:06` | `yyyy-MM-dd HH:mm` |
| `datetime9` | `2026-12-22 03:06:32` | `yyyy-MM-dd HH:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 priešpiet` | `h:mm tt` |
| `datetime13` | `3:06:32 priešpiet` | `h:mm:ss tt` |

## ca-ES

| Field | PowerPoint wrote | Stored pattern |
|---|---|---|
| `datetime1` | `22/12/2026` | `d/M/yyyy` |
| `datetime2` | `dimarts, 22 desembre de 2026` | `dddd, d LLLL 'de' yyyy` |
| `datetime3` | `22.12.26` | `d.M.yy` |
| `datetime4` | `22 desembre de 2026` | `d LLLL 'de' yyyy` |
| `datetime5` | `22-des.-26` | `d-LLL-yy` |
| `datetime6` | `desembre de 26` | `LLLL 'de' yy` |
| `datetime7` | `des.-26` | `LLL-yy` |
| `datetime8` | `22/12/2026 3:06` | `d/M/yyyy H:mm` |
| `datetime9` | `22/12/2026 3:06:32` | `d/M/yyyy H:mm:ss` |
| `datetime10` | `03:06` | `HH:mm` |
| `datetime11` | `03:06:32` | `HH:mm:ss` |
| `datetime12` | `3:06 a. m.` | `h:mm tt` |
| `datetime13` | `3:06:32 a. m.` | `h:mm:ss tt` |
