# Embedded fonts in PowerPoint

The manual check of TR-LYT-009 (T12.17.06): what PowerPoint does with the fonts that PowerSharp embeds. Repeat it for every release (D-010).

- Date: 2026-12-22. PowerPoint 16.0 build 20625, 32-bit, Office Home & Business 2019 retail, on Windows 11.
- Decks: `tools/corpus-decks/text/GenerateTextDecks.cs`, saved by PowerSharp. The first line of each is in a family that the machine does not have, the second in Arial.
- PowerPoint: `tools/corpus-decks/text/Export-TextDecks.ps1`, without a window.

| Deck | Font | Opens | `Fonts.Embedded` | Font of the first line in the PDF export |
|---|---|---|---|---|
| `embed-full` | TrueType, all characters | yes | yes | the embedded font |
| `embed-subset` | TrueType, used characters | yes | yes | the embedded font |
| `embed-cff` | CFF outlines, used characters | yes | yes | Calibri: **the embedded font is not used** |
| `embedded-font-full`, `embedded-font-subset` | a TrueType font of bars that the generator draws, all or used characters | yes | not read | the embedded font (the subset was looked at) |
| `control-none` | not embedded | yes | no | Calibri |
| the control deck with half of the XML of its slide | - | no: "The file or directory is corrupted and unreadable" | | |

## Findings

1. No deck needed a repair. PowerPoint opened every deck without an error, and the damaged one shows that the run notices an error.
2. PowerPoint draws with embedded TrueType fonts, whole and subset. When it saves a copy, the font part keeps every byte.
3. PowerPoint does not draw with an embedded font that has CFF outlines, although it lists the font as embedded. `TTLoadEmbeddedFont` of Windows accepts the same data, so the container is not the reason.
4. `Fonts.Embedded` only says that the deck has an entry for the font. The drawn glyphs have to be looked at.
5. `Slide.Export` draws a fallback font (Arial) in place of an embedded font when the deck has no window: also in a writable deck, after five seconds and when opened a second time. Renders of decks with embedded fonts are made through the PDF export. Decks with a window were not tried.

PowerPoint's copies of `embedded-font-full` and `embedded-font-subset` are corpus files of the group `team-authored`. The round trip of their font parts through PowerSharp is in `tests/PowerSharp.Conformance/Fonts/EmbeddedFontRoundTripTests.cs`.
