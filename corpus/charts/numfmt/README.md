# Number-format conformance pairs

Pairs of (format code, value, context, expected text) for the number-format engine of spec 16 section 6.13 and the date systems of section 6.14. They are the suite of TR-CHM-013 (at least 2,000 pairs across the categories below). The loader and the checks of the files are in `tests/PowerSharp.Tests/Spreadsheet/NumberFormats/` (`FormatPairs.cs`, `FormatPairsTests.cs`); the formatter tests of S16.24 (`RoundingAndGeneralTests`, `NumericFormatTests`, `ScientificAndFractionTests`, `DateTimeFormatTests`, `LocaleTagTests`) run the pairs of their categories.

## Files

One file per category, named `<category>.tsv`:

| File | Category | Spec |
|---|---|---|
| `numeric.tsv` | placeholders, grouping, scaling, percent, literals | 6.13.4 |
| `rounding.tsv` | 15-digit then half-away-from-zero rounding, negative zero | 6.13.8 |
| `sections.tsv` | section selection, text, boolean and error values | 6.13.3 |
| `conditions.tsv` | conditional sections, `Overflow` to General | 6.13.3 |
| `colors.tsv` | color tokens leave the text unchanged | 6.13.10 |
| `general-chart.tsv`, `general-cell.tsv` | General in the two modes | 6.13.7 |
| `scientific.tsv` | scientific notation | 6.13.5 |
| `fractions.tsv` | fractions | 6.13.6 |
| `dates-1900.tsv`, `dates-1904.tsv` | dates and times in the two date systems | 6.13.9, 6.14 |
| `elapsed.tsv` | `[h]`, `[m]`, `[s]` | 6.13.9 |
| `invalid.tsv` | invalid codes format as General | 6.13.1 |
| `text.tsv` | text sections and `@` | 6.13.1 |
| `locale.tsv` | locale and currency tags | 6.13.12 |
| `cells.tsv` | the codes that cells of worksheets have most often, in the General mode of cells (T31.26.06) | 6.13 |

## Format

UTF-8 text, LF or CRLF line ends. A line without a tab is a comment or blank (a character cannot mark comments, because codes start with `#` and `;`). The first line with tabs is the header:

```text
code<TAB>value<TAB>date_system<TAB>culture<TAB>mode<TAB>expected<TAB>source
```

Every later line has these seven fields separated by tabs. A field writes tab as `\t`, line feed as `\n`, carriage return as `\r` and a backslash as `\\`. Spaces are kept exactly, so expected texts such as `1,234 ` (from `_)`) keep their trailing space.

| Field | Content |
|---|---|
| `code` | The format code, as stored in a file (invariant token set). |
| `value` | `n:1234.5` (an invariant number, any form `double.Parse` accepts with an exponent; a bare number is accepted too), `t:text`, `b:TRUE` or `b:FALSE`, `e:#N/A` (an error literal). |
| `date_system` | `1900` or `1904`: the date system of the context. |
| `culture` | `Invariant`, or a language tag for pairs that need a culture table. |
| `mode` | `Chart` or `Cell`: the General mode of the context. |
| `expected` | The text Excel shows. For a value that cannot be shown (a date outside the date system, no matching conditional section) it is the value formatted as General. |
| `source` | Where the expected text comes from (see below). |

## Provenance and how to extend

The expected texts of the files in this directory were derived by hand by the team from ECMA-376-1:2016 section 18.8.31 (number formats) and the rules of spec 16 sections 6.13 and 6.14, which record observed Excel behaviour. The `source` field names the rule (for example `spec-16-6.13.4`). They are not copied from any third-party test suite.

The pairs of the engine's own categories are to be confirmed against Excel itself. For that, create a workbook that holds the cells of a file (value in column B, format code on the cell, the displayed text in column C), save it under `corpus/charts/numfmt/workbooks/` (not committed until the licence of the sample is recorded), export the displayed text of each cell, and replace the `source` of the pair with the workbook name and cell (`numfmt-numeric.xlsx!B7`). A pair whose Excel text differs from the spec text is a spec bug: fix the chapter in the same change (AGENTS.md, working loop step 5).

Rules for new pairs:

- Add them to the file of their category; add a file only for a new category.
- Keep each (code, value, date system, culture, mode) combination once per file; the check of `FormatPairsTests` rejects duplicates.
- Do not add a pair whose expected text is not certain. A wrong pair misleads the engine tasks that run it.
- A pair that depends on a decision still open in `docs/decisions.md` (the General thresholds of open question 13, for example) states it in its `source`.

## Measured with Excel

`excel/` holds pairs that were measured with Excel 16.0 build 20625 by automation (`Range.Text`), in the files of their categories; `differences/excel-16.tsv` holds the measured pairs that the formatter does not give. `NumberFormatConformanceTests` of `tests/PowerSharp.Conformance` reads both (T16.03.04); the tests of the formatter read the files of this directory only.
