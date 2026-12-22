# Default theme "PowerSharp" — proposal for review

**Status:** proposal; the owner has not reviewed it. It implements the defaults that pending decisions D-027 (typefaces) and D-028 (one theme, light and dark) state.
**One place to change it:** `src/PowerSharp/Resources/Themes/PowerSharp.theme.xml`. The code repeats none of its values, and the tests check the rules below, not the values.

## What to decide

| # | Question | Proposed | Easy alternatives |
|---|---|---|---|
| 1 | Do the colors suit PowerSharp? | Cool ink and white, six muted accents led by a blue | Swap any hex value; the tests say at once whether contrast and distance still hold |
| 2 | Typeface (D-027) | Arial for headings and body | Any other family: two `a:latin` elements |
| 3 | One theme with a dark variant (D-028) | Yes | More themes later: one more XML file and its name |
| 4 | Fills and shadows | Flat first, a light gradient second, a stronger one third | Make all three flat |

The review renders show every layout in light and dark.

## Colors

| Slot | Use | Light | Contrast on white | Dark | Contrast on ink |
|---|---|---|---|---|---|
| dk1 | ink: text, or the dark background | `1C2230` | 15.9 | `12161F` | – |
| lt1 | paper: background, or the light text | `FFFFFF` | – | `F5F7FA` | 16.9 |
| dk2 | second text, or dark panels | `2F4266` | 10.0 | `223049` | – |
| lt2 | panels, or second light text | `EEF1F6` | – | `D5DCE8` | 13.1 |
| accent1 | blue, the lead color | `2D5BB0` | 6.5 | `7FA8F0` | 7.6 |
| accent2 | burnt orange | `B4531F` | 5.0 | `EE9462` | 7.8 |
| accent3 | sea green | `1E7F70` | 4.9 | `55BFA9` | 8.1 |
| accent4 | violet | `7B4BA6` | 6.2 | `BC93E6` | 7.3 |
| accent5 | ochre | `8C6D0F` | 4.9 | `D9B648` | 9.3 |
| accent6 | raspberry | `B2355F` | 5.9 | `F0809F` | 7.2 |
| hlink | links | `2456B8` | 6.8 | `9CBDF7` | 9.5 |
| folHlink | visited links | `6B4A94` | 6.9 | `CDB1EE` | 9.6 |

| Rule (spec 08 FR-THM-181, FR-THM-182) | Needed | Light | Dark |
|---|---|---|---|
| dk1 against lt1 | 7 | 15.9 | 16.9 |
| dk2 against lt2 | 4.5 | 8.9 | 9.6 |
| Weakest accent on the background | 3 | 4.9 | 7.2 |
| Two closest accents (CIEDE2000) | 15 | 17.8 (blue, violet) | 19.1 (blue, violet) |

Every light accent also carries white text at 4.5 or better, which the spec does not ask for. The dark accents need dark text on them.

## Fonts

Latin headings and body: **Arial**. Scripts, the same for headings and body:

| Script | Typeface | Script | Typeface |
|---|---|---|---|
| Japanese | Meiryo | Arabic, Hebrew | Arial |
| Korean | Malgun Gothic | Thai | Leelawadee UI |
| Simplified Chinese | Microsoft YaHei | Devanagari, Bengali, Tamil, Telugu | Nirmala UI |
| Traditional Chinese | Microsoft JhengHei | | |

These are families that Windows supplies; nothing is embedded. Where one is absent, font substitution applies.

## Shape styles

Every entry takes the color of the shape (`phClr`).

| | 1 subtle | 2 moderate | 3 intense |
|---|---|---|---|
| Fill | flat | light gradient, top to bottom | gradient to a darker shade, diagonal |
| Line | 0.7 pt | 1.25 pt | 2.25 pt |
| Effect | none | faint shadow | clear shadow |
| Background | flat | barely visible gradient | diagonal gradient |

## Authorship

The PowerSharp team chose and wrote every value for this project. No color, font scheme, format style or name was copied from an Office theme, a third-party theme or a product file (ADR-0006, FR-THM-180). The font names are only references to installed fonts.
