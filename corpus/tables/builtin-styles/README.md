# Built-in table styles

The deck from which `src/PowerSharp/Tables/Generated/BuiltInTableStyles.g.cs` is made (T13.03.02, FR-TBL-060).

`New-StyleDeck.ps1` makes it in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation; ours is of 2026-12-22. It has 74 slides, each with a table of five rows and columns in one built-in style. PowerPoint writes the definition of every style that a table uses into `ppt/tableStyles.xml`. The deck is not in git: the corpus store holds it as `team-authored/table-builtin-styles` with the manual tag `feature:fixture-table-styles` (docs/testing/corpus.md). License MIT, author PowerSharp team, personal information removed. `provenance.json` has its record.

## Where the identifiers come from

`styles.txt` has the GUID and the name of each style. The GUIDs are those of the list in [MS-OE376], Part 4 section 5.1.6.10, `tableStyleId`. The names are what `Table.Style.Name` of PowerPoint gave after `Table.ApplyStyle` with the GUID; the script stops when one differs.

## Making the catalog

1. Close PowerPoint and run `New-StyleDeck.ps1 -Output <deck.pptx>`.
2. Run `dotnet run tools/TableStyleCapture/TableStyleCapture.cs -- <deck.pptx>`. The tool stops at content that it does not know. With `--check` it compares the committed file and writes nothing.
3. Review the differences, then run the tests `BuiltIn*StyleTests` and `BuiltInTableStyleConformanceTests`. The latter compares every definition with the deck.

## Observations

- The 74 definitions are 22 patterns; the others differ in accent colors only.
- All colors are theme colors. The only literal is black, `a:prstClr` or `a:scrgbClr`, inside `a:fontRef`; the text color after it applies.
- Themed styles take fills, lines and effects from the style matrix of the theme (`a:fillRef`, `a:lnRef`, `a:effectRef`).
- `Shapes.AddTable` without a place gives a table of two thirds of the width of the slide, on slides of 960 x 540, 720 x 540, 500 x 700 and 1000 x 400 points alike, with rows of 29.2 points.