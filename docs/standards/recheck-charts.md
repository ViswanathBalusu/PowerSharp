# Rechecking the chart standards

Do this when [MS-ODRAWXML], [MS-OI29500] or [MS-XLSX] publishes a new revision (TR-CHM-024). The revision that was checked is the one in [the standards index](README.md); the newest edition is normative (ADR-0008).

1. Read the change tracking section of the new revision and keep the entries about charts, `cx:` parts, formulas and workbooks.
2. Extension URIs: compare every URI of the table in spec 16 section 5.9 with the `ext` elements of the new revision; add new ones to the table and keep unknown ones untouched.
3. Defaults and deviations: check every row of spec 16 section 5.14 against [MS-OI29500]; where PowerPoint differs from the text, confirm it in PowerPoint and follow PowerPoint.
4. Future functions: compare the list of spec 16 section 6.11.8 with the future-function list of [MS-XLSX]; a new prefixed function needs its `_xlfn.` or `_xlws.` form in the parser and writer.
5. Run the chart, spreadsheet and Pptx chart tests.
6. Record the new revision and date in [the standards index](README.md), and in `tests/PowerSharp.Tests/Charts/StandardsRevisionTests.cs`.