# Shaping expectations

What an implementation of OpenType shaping that is independent of PowerSharp makes of texts in many scripts (T12.22.03 to T12.22.05, TR-LYT-004). `ShapingExpectationTests` compares `TextShaper` with every row and prints the glyphs that differ.

## Format

Each `.tsv` file is UTF-8 text. Lines that start with `#` are comments. The other lines have eight fields, separated by tabs:

| Field | Content |
|---|---|
| Font | The name of the font in the public corpus (`public-web/` of `corpus/manifest`) |
| Script | The ISO 15924 code |
| Language | The BCP 47 tag, or `-` |
| Direction | `ltr`, `rtl` or `ttb` |
| Settings | `-`, or a comma-separated list: `-liga` (no optional ligatures), `-kern`, `+smcp`, `axis=value` of a variable font |
| Text | The code points in hexadecimal; or `before \| text \| after` when text around the item matters |
| Expected | The glyphs in visual order, joined by `\|`: `glyph=cluster@dx,dy+ax,ay` in font units. A zero offset and a zero vertical advance are left out. Clusters are UTF-16 indexes in the text |
| Note | What the row is about |

## Where the expectations are from

`tools/ShapingExpectations/FillExpectations.cs` runs `hb-shape` of HarfBuzz 14.2.1, a program outside the repository, for each row and writes the field Expected. Nothing in it uses PowerSharp, and no expectation is copied from the output of PowerSharp. HarfBuzz gives clusters of characters; the tool joins them to the grapheme clusters of UAX #29, which PowerSharp promises (FR-LYT-149). To add rows, leave the field Expected empty and run the tool.

When the two disagree, the specifications decide who is right: OpenType, the Unicode Standard and spec 12. A defect of PowerSharp is fixed. A difference that spec 12 wants is listed in `known-differences.txt` under its reason; the runner fails when a listed row holds again.

One difference is not listed row by row: PowerSharp keeps an invisible glyph for a variation selector that chose a glyph, and HarfBuzz drops it. The runner leaves these glyphs out on both sides.
