# E13 — Tables

- Status: todo
- Milestones: M1, M2
- Priority: P0
- Spec: [13-tables.md](../spec/13-tables.md)
- Depends on: E09, E10, E12, E21, E38
- Goal: Tables read, write, inherit their style formatting, edit, lay out and render exactly as PowerPoint does, including all 74 built-in styles, and agents can build and fix tables through operations, `DeckView` fields and lint.

## Scope

The table model and PPTX mapping (`a:tbl` and the table styles part), the team-authored catalog of 74 built-in styles, style regions and precedence, effective cell formatting and border conflicts, creation and structural editing (insert, delete, merge, split, distribute, bulk text formatting), row-height growth and frame updates, the auto-layout Enhancement, the table part of scene construction, and the table AI surface. Text bodies inside cells are E11; text layout is E12; fill and line records are E10; the graphic-frame shell is E09; PPT and ODP tables are E22 and E23.

E11 and E24 consume this epic (E11 attaches text bodies to table cells and depends on S13.01; E24 composes table scenes), so they are not listed in the epic's `Depends on`; the E13 items that need them depend on their stories directly (S11.01, S11.03, S24.01, S24.03).

## Exit criteria

1. Every P0 requirement of chapter 13 sections 4, 5, 7, 8 and 12 is implemented with tests passing on Tier 1 RIDs.
2. All 74 built-in styles pass TR-TBL-002, and row growth passes TR-TBL-005.
3. The table round-trip corpus has no semantic diffs, and tables created by PowerSharp open in PowerPoint without repair.
4. Every table operation has a published schema and tests; every lint rule has fixtures.

## Stories

### S13.01 — Table model and PPTX mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S09.01, S09.02, S10.01, S10.02, S21.01, S21.02
- Spec: IR-TBL-001..004, IR-TBL-007, FR-TBL-001..007, FR-TBL-010, FR-TBL-020..022, FR-TBL-029, FR-TBL-040..046, SR-TBL-001..010, SR-TBL-020..023, SR-TBL-040
- Story: As a document-generation developer, I want to create and read tables with merged cells and full cell formatting, so that generated decks contain data grids that survive a round trip.
- Acceptance criteria:
  1. A 5 × 4 table built through the model API opens in PowerPoint without repair.
  2. All corpus tables round-trip with no semantic XML diff.
  3. Damaged grids load with repairs reported as `PS1301` and `PS1302`.

#### T13.01.01 — Table, column, row and cell model types

- Status: done
- Estimate: M
- Depends on: T09.01.08
- Spec: IR-TBL-001, IR-TBL-002, IR-TBL-003, IR-TBL-007, FR-TBL-001, FR-TBL-002, FR-TBL-003
- Files: src/PowerSharp/Tables/Table.cs, src/PowerSharp/Tables/TableColumn.cs, src/PowerSharp/Tables/TableRow.cs, src/PowerSharp/Tables/TableCell.cs, src/PowerSharp/Tables/TableOptions.cs, src/PowerSharp/PublicAPI.Unshipped.txt
- Done when: The types of chapter 13 §3.3 exist with the grid invariant (one cell per grid position), index validation throwing `ArgumentOutOfRangeException`, and baselined public API; the cell text-body slot is attached by E11 and, until it is, each cell keeps its `a:txBody` as a preserved payload.
- Tests: tests/PowerSharp.Tests/Tables/TableModelTests.cs covers creation, indexing, option flags and the grid invariant.

#### T13.01.02 — Merge representation and invariants

- Status: done
- Estimate: S
- Depends on: T13.01.01
- Spec: FR-TBL-020, FR-TBL-021, FR-TBL-029
- Files: src/PowerSharp/Tables/MergeMap.cs, src/PowerSharp/Tables/TableRange.cs
- Done when: Spans and continuation flags are kept consistent by an internal merge map; `GetMergeArea` answers for any position; continuation cells keep their own formatting.
- Tests: tests/PowerSharp.Tests/Tables/MergeMapTests.cs covers 1 × n, n × 1 and n × m areas and lookups from every covered position.

#### T13.01.03 — Cell format model

- Status: done
- Estimate: S
- Depends on: T13.01.01, T10.02.01
- Spec: FR-TBL-040, FR-TBL-041, FR-TBL-042, FR-TBL-043, FR-TBL-044, FR-TBL-045, FR-TBL-046, IR-TBL-004
- Files: src/PowerSharp/Tables/CellFormat.cs, src/PowerSharp/Tables/Cell3D.cs, src/PowerSharp/Tables/HorizontalOverflow.cs
- Done when: `CellFormat` holds nullable margins, anchor, anchor centring, vertical type, overflow, six borders, fill (group fill rejected) and cell 3D, reusing the chapter 10 fill, line and 3D records and the chapter 11 text types, with effective defaults documented.
- Tests: tests/PowerSharp.Tests/Tables/CellFormatTests.cs.

#### T13.01.04 — Table reader

- Status: done
- Estimate: M
- Depends on: T13.01.02, T09.02.03
- Spec: SR-TBL-001, SR-TBL-002, SR-TBL-003, SR-TBL-004, SR-TBL-006, SR-TBL-007, SR-TBL-008, FR-TBL-005, FR-TBL-006, FR-TBL-007, FR-TBL-010
- Files: src/PowerSharp/Formats/Pptx/Tables/TableReader.cs
- Done when: The table URI handler registered with the shape-tree reader maps `a:tblPr`, the grid with `a16:colId`, rows with `a16:rowId`, cells with spans, flags and `id`; it hands `a:txBody` to the text-body reader registered by E11 when present and otherwise keeps it as a preserved payload; cells without a text body get a minimal one with `PS1307`; unknown extensions are preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Tables/TableReaderTests.cs covers every attribute and child with fixtures.

#### T13.01.05 — Cell properties reader and writer

- Status: done
- Estimate: S
- Depends on: T13.01.03, T10.02.03, T10.01.05
- Spec: SR-TBL-020, SR-TBL-021, SR-TBL-022, SR-TBL-023
- Files: src/PowerSharp/Formats/Pptx/Tables/CellPropertiesMapping.cs
- Done when: All `a:tcPr` attributes and children map both ways using the line and fill mappers of E10, with defaults omitted unless read and empty `a:tcPr` preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Tables/CellPropertiesMappingTests.cs.

#### T13.01.06 — Table writer

- Status: done
- Estimate: M
- Depends on: T13.01.04, T13.01.05, T09.02.07
- Spec: SR-TBL-009, SR-TBL-010, SR-TBL-040
- Files: src/PowerSharp/Formats/Pptx/Tables/TableWriter.cs
- Done when: Tables are written in schema order with one `a:tc` per grid column, spans on origins, continuation flags, a text body with at least one paragraph in every cell (through the E11 writer when registered, else the preserved or minimal payload), frame width equal to the column sum, and `noGrp` locks on new tables.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Tables/TableWriterTests.cs compares XML and checks read-write-read identity.

#### T13.01.07 — Grid and merge repair

- Status: done
- Estimate: S
- Depends on: T13.01.04, T05.01.01
- Spec: FR-TBL-022
- Files: src/PowerSharp/Formats/Pptx/Tables/TableGridRepair.cs
- Done when: Chapter 13 §6.1 repairs row cell counts, spans and inconsistent or overlapping merges with `PS1301` and `PS1302`, preserving extra cells outside the model.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Tables/TableGridRepairTests.cs with one fixture per repair case (TR-TBL-006).

#### T13.01.08 — Table style references and the built-in GUID table

- Status: done
- Estimate: S
- Depends on: T13.01.04
- Spec: FR-TBL-004, SR-TBL-005, IR-TBL-005
- Files: src/PowerSharp/Tables/TableStyleReference.cs, src/PowerSharp/Tables/BuiltInTableStyle.cs, src/PowerSharp/Tables/BuiltInTableStyleIds.data.cs
- Done when: `BuiltInTableStyle` has 74 members with GUIDs and display names recorded from PowerPoint-created files; `a:tableStyleId` maps to built-in or ID references case-insensitively and is written braced in upper case.
- Tests: tests/PowerSharp.Tests/Tables/TableStyleReferenceTests.cs checks the 74 GUIDs are unique and round-trip.

### S13.02 — Table styles part and style model

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.01, S08.03
- Spec: FR-TBL-009, FR-TBL-063, FR-TBL-065..068, SR-TBL-030..039
- Story: As a template author, I want custom and inline table styles read, edited and written, so that branded tables survive and can be created programmatically.
- Acceptance criteria:
  1. Every table styles part in the corpus round-trips with no semantic diff.
  2. Unknown style references render unstyled with `PS1303`.

#### T13.02.01 — Table style model and collection

- Status: done
- Estimate: M
- Depends on: T13.01.08, T10.01.01
- Spec: FR-TBL-009, FR-TBL-065
- Files: src/PowerSharp/Tables/TableStyle.cs, src/PowerSharp/Tables/TableStyleCollection.cs, src/PowerSharp/Tables/TableStylePart.cs
- Done when: Styles with background and 13 region parts, text and cell styles and styled references exist; the collection supports find, custom creation (from scratch or copied), part editing and removal of unreferenced styles.
- Tests: tests/PowerSharp.Tests/Tables/TableStyleCollectionTests.cs.

#### T13.02.02 — Table styles part reader

- Status: done
- Estimate: M
- Depends on: T13.02.01, S21.01
- Spec: SR-TBL-030, SR-TBL-031, SR-TBL-032, SR-TBL-033, SR-TBL-034, SR-TBL-035, SR-TBL-036
- Files: src/PowerSharp/Formats/Pptx/Tables/TableStylesPartReader.cs
- Done when: The part maps its default ID and every style element, including font, fill, line and effect references.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Tables/TableStylesPartReaderTests.cs.

#### T13.02.03 — Table styles part writer

- Status: done
- Estimate: S
- Depends on: T13.02.02, S21.02
- Spec: SR-TBL-031, SR-TBL-038, SR-TBL-039
- Files: src/PowerSharp/Formats/Pptx/Tables/TableStylesPartWriter.cs
- Done when: The part is written in schema order, created with `def` when absent, and new custom styles get deterministic GUIDs.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Tables/TableStylesPartWriterTests.cs.

#### T13.02.04 — Inline styles

- Status: done
- Estimate: S
- Depends on: T13.02.02
- Spec: FR-TBL-066, SR-TBL-037
- Files: src/PowerSharp/Formats/Pptx/Tables/TableReader.cs, src/PowerSharp/Formats/Pptx/Tables/TableWriter.cs
- Done when: `a:tableStyle` inside `a:tblPr` maps to `InlineTableStyleReference` and back.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Tables/InlineTableStyleTests.cs.

#### T13.02.05 — Style resolution and defaults

- Status: done
- Estimate: S
- Depends on: T13.02.01, S08.03
- Spec: FR-TBL-063, FR-TBL-067, FR-TBL-068
- Files: src/PowerSharp/Tables/TableStyleResolver.cs
- Done when: References resolve to inline, part or built-in definitions; unknown GUIDs resolve to no style with `PS1303`; the default style follows the part's `def`, else Medium Style 2 – Accent 1; style-matrix references resolve through chapter 08.
- Tests: tests/PowerSharp.Tests/Tables/TableStyleResolverTests.cs.

### S13.03 — Built-in table style catalog

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.02, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: IR-TBL-005, FR-TBL-060..062, FR-TBL-064
- Story: As a user of built-in styles, I want all 74 PowerPoint table styles available with faithful definitions, so that tables look the same in PowerSharp renders and in PowerPoint even when files omit the definitions.
- Acceptance criteria:
  1. Every built-in style has a complete team-authored definition with theme-relative colors.
  2. Saving writes the definitions of referenced built-in styles into the table styles part.

#### T13.03.01 — Catalog structure

- Status: done
- Estimate: S
- Depends on: T13.01.08, T13.02.01
- Spec: IR-TBL-005, FR-TBL-060
- Files: src/PowerSharp/Tables/BuiltInTableStyleCatalog.cs
- Done when: The catalog maps each `BuiltInTableStyle` to an immutable `TableStyle` definition loaded from generated data, with lookups by GUID and name.
- Tests: tests/PowerSharp.Tests/Tables/BuiltInTableStyleCatalogTests.cs checks lookups and completeness.

#### T13.03.02 — Reference capture procedure

- Status: done
- Estimate: M
- Depends on: T13.01.08
- Spec: FR-TBL-060
- Files: corpus/tables/builtin-styles/README.md, corpus/tables/builtin-styles/New-StyleDeck.ps1, corpus/tables/builtin-styles/styles.txt, corpus/tables/builtin-styles/provenance.json, tools/TableStyleCapture/TableStyleCapture.cs, tools/TableStyleCapture/TableStyleCatalogGenerator.cs
- Done when: A team-made deck applies every built-in style in PowerPoint; a tool extracts the definitions PowerPoint writes into the table styles part and generates `BuiltInTableStyles.g.cs`; the procedure and provenance are documented.
- Tests: tests/PowerSharp.Tools.Tests/TableStyleCaptureToolTests.cs runs the tool on a two-style sample with golden output.

#### T13.03.03 — Light styles

- Status: done
- Estimate: S
- Depends on: T13.03.02
- Spec: FR-TBL-060, FR-TBL-061
- Files: src/PowerSharp/Tables/Generated/BuiltInTableStyles.g.cs
- Done when: The 21 Light Style 1–3 definitions (plain and six accents each) are generated with theme-relative colors and reviewed.
- Tests: tests/PowerSharp.Tests/Tables/BuiltInLightStyleTests.cs checks theme references only (no literal colors except black and white where PowerPoint uses them).

#### T13.03.04 — Medium styles

- Status: done
- Estimate: S
- Depends on: T13.03.02
- Spec: FR-TBL-060, FR-TBL-061
- Files: src/PowerSharp/Tables/Generated/BuiltInTableStyles.g.cs
- Done when: The 28 Medium Style 1–4 definitions are generated and reviewed.
- Tests: tests/PowerSharp.Tests/Tables/BuiltInMediumStyleTests.cs.

#### T13.03.05 — Dark, themed and no-style styles

- Status: done
- Estimate: S
- Depends on: T13.03.02
- Spec: FR-TBL-060, FR-TBL-061
- Files: src/PowerSharp/Tables/Generated/BuiltInTableStyles.g.cs
- Done when: The 11 dark, 12 themed and 2 no-style definitions are generated and reviewed.
- Tests: tests/PowerSharp.Tests/Tables/BuiltInDarkThemedStyleTests.cs.

#### T13.03.06 — Catalog fallback and write-through

- Status: done
- Estimate: S
- Depends on: T13.03.01, T13.02.03
- Spec: FR-TBL-062, FR-TBL-064
- Files: src/PowerSharp/Tables/TableStyleResolver.cs, src/PowerSharp/Formats/Pptx/Tables/TableStylesPartWriter.cs
- Done when: Built-in GUIDs missing from the part resolve to catalog definitions with `PS1305`; on save every referenced built-in style is written into the part.
- Tests: tests/PowerSharp.Tests/Tables/BuiltInFallbackTests.cs.

### S13.04 — Effective cell formatting

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.02, S10.05, S01.06
- Spec: IR-TBL-006, FR-TBL-080..089
- Story: As an editing developer and AI agent, I want each cell's effective fill, borders, margins and text style with their source region, so that I can read and change tables the way PowerPoint shows them.
- Acceptance criteria:
  1. Effective formatting matches PowerPoint on the built-in style fixtures for every option combination.
  2. Shared-edge and merge-area borders follow chapter 13 §6.4.

#### T13.04.01 — Region classification

- Status: done
- Estimate: S
- Depends on: T13.01.02
- Spec: FR-TBL-080, FR-TBL-089
- Files: src/PowerSharp/Tables/Effective/RegionClassifier.cs
- Done when: Cells get their regions per chapter 13 §6.2 including band offsets, corner cells, merge origins and right-to-left logical columns.
- Tests: tests/PowerSharp.Tests/Tables/Effective/RegionClassifierTests.cs enumerates all 128 flag combinations on a 5 × 5 table.

#### T13.04.02 — Precedence merge of style parts

- Status: done
- Estimate: S
- Depends on: T13.04.01, T13.02.05
- Spec: FR-TBL-081
- Files: src/PowerSharp/Tables/Effective/StylePartMerger.cs
- Done when: Properties resolve per chapter 13 §6.3 with per-property overriding and direct formatting on top.
- Tests: tests/PowerSharp.Tests/Tables/Effective/StylePartMergerTests.cs.

#### T13.04.03 — Effective fills and table background

- Status: done
- Estimate: S
- Depends on: T13.04.02, T10.05.02
- Spec: FR-TBL-082
- Files: src/PowerSharp/Tables/Effective/CellFillResolver.cs
- Done when: Cell fills resolve direct, then regions, then none; the table background combines the style's `tblBg` and the `a:tblPr` fill.
- Tests: tests/PowerSharp.Tests/Tables/Effective/CellFillResolverTests.cs.

#### T13.04.04 — Border resolution

- Status: done
- Estimate: M
- Depends on: T13.04.02
- Spec: FR-TBL-083, FR-TBL-086
- Files: src/PowerSharp/Tables/Effective/BorderResolver.cs
- Done when: Outer, inside, diagonal and shared-edge borders resolve per chapter 13 §6.4, merge areas use boundary cells and origin diagonals, and lines without fill mean no border.
- Tests: tests/PowerSharp.Tests/Tables/Effective/BorderResolverTests.cs covers each rule with direct, style and mixed cases.

#### T13.04.05 — Cell text-box defaults

- Status: done
- Estimate: XS
- Depends on: T13.01.03
- Spec: FR-TBL-084
- Files: src/PowerSharp/Tables/Effective/CellBoxResolver.cs
- Done when: Margins, anchor, anchor centring, vertical type and overflow resolve from the cell, else the built-in defaults.
- Tests: tests/PowerSharp.Tests/Tables/Effective/CellBoxResolverTests.cs.

#### T13.04.06 — Table-style text contribution

- Status: done
- Estimate: S
- Depends on: T13.04.02, S11.03
- Spec: FR-TBL-085
- Files: src/PowerSharp/Tables/Effective/TableTextStyleProvider.cs
- Done when: Bold, italic, font and color from region text styles are exposed as one level provider plugged into the chapter 11 run chain.
- Tests: tests/PowerSharp.Tests/Tables/Effective/TableTextStyleProviderTests.cs checks header-row bold and white text for Medium Style 2.

#### T13.04.07 — Region format API and caching

- Status: done
- Estimate: S
- Depends on: T13.04.03, T13.04.04, T01.06.02
- Spec: FR-TBL-087, FR-TBL-088, IR-TBL-006
- Files: src/PowerSharp/Tables/Effective/TableFormatCache.cs, src/PowerSharp/Tables/Table.Effective.cs
- Done when: `GetEffectiveCellFormat`, `GetEffectiveRegionFormat` and `GetEffectiveTableFormat` return source-annotated snapshots cached per table and invalidated by table, style or theme changes.
- Tests: tests/PowerSharp.Tests/Tables/Effective/TableFormatCacheTests.cs.

### S13.05 — Table editing: creation, text and structure

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.01, S13.03, S11.01
- Spec: FR-TBL-005, FR-TBL-100..112, FR-TBL-047
- Story: As a document-generation developer, I want to create tables and add, remove, clone and resize rows and columns with PowerPoint's formatting propagation, so that data tables grow naturally.
- Acceptance criteria:
  1. Results of each structural edit match PowerPoint on the editing fixtures (TR-TBL-004).
  2. Every mutation keeps the grid and merge invariants and increments the version once.

#### T13.05.01 — AddTable defaults

- Status: done
- Estimate: S
- Depends on: T13.01.06, T13.03.06
- Spec: FR-TBL-100
- Files: src/PowerSharp/Tables/TableFactory.cs, src/PowerSharp/Shapes/ShapeCollection.Tables.cs
- Done when: `AddTable` and `InsertTable` build tables per chapter 13 §6.11 (widths, 370,840 EMU rows, flags, default style, empty cell bodies with language, name and locks).
- Tests: tests/PowerSharp.Tests/Tables/AddTableTests.cs compares the generated XML with a PowerPoint-created 3 × 3 table.

#### T13.05.02 — Cell text helpers and bulk formatting

- Status: done
- Estimate: S
- Depends on: T13.01.01, S11.01, T13.19.01
- Spec: FR-TBL-101, FR-TBL-108, FR-TBL-047
- Files: src/PowerSharp/Tables/Table.Text.cs
- Done when: `SetText(row, column, text)` keeps the first run's formatting, `ApplyTextFormat` applies run, paragraph and body properties to a range, and transparency helpers set cell fill transparency as an alpha transform on the fill color.
- Tests: tests/PowerSharp.Tests/Tables/TableTextTests.cs.

#### T13.05.03 — Insert rows and columns

- Status: done
- Estimate: M
- Depends on: T13.01.02
- Spec: FR-TBL-102, FR-TBL-103, FR-TBL-104
- Files: src/PowerSharp/Tables/Table.Insert.cs
- Done when: Inserts copy heights or widths, cell formatting and text defaults from the source per chapter 13 §6.8, extend crossing merges, widen the table, and optionally keep the table width.
- Tests: tests/PowerSharp.Tests/Tables/TableInsertTests.cs with merges crossing the insertion point.

#### T13.05.04 — Delete rows and columns

- Status: done
- Estimate: M
- Depends on: T13.01.02
- Spec: FR-TBL-105, FR-TBL-106
- Files: src/PowerSharp/Tables/Table.Delete.cs
- Done when: Deletes shrink crossing areas, move origins with their text and formatting, honour `WholeMergeAreas`, narrow the table, and reject deleting everything.
- Tests: tests/PowerSharp.Tests/Tables/TableDeleteTests.cs.

#### T13.05.05 — Distribute, clone and resize

- Status: done
- Estimate: S
- Depends on: T13.05.03
- Spec: FR-TBL-107, FR-TBL-109, FR-TBL-112
- Files: src/PowerSharp/Tables/Table.Resize.cs, src/PowerSharp/Tables/Table.Clone.cs
- Done when: Distribution equalizes sizes keeping their sum; row and column clones copy content and formatting; size setters never move the frame offset.
- Tests: tests/PowerSharp.Tests/Tables/TableResizeTests.cs.

#### T13.05.06 — Style changes and direct-format clearing

- Status: done
- Estimate: XS
- Depends on: T13.02.05
- Spec: FR-TBL-110, FR-TBL-111
- Files: src/PowerSharp/Tables/Table.Style.cs
- Done when: Changing the style keeps direct formatting; `ClearDirectFormatting(range)` removes it; every table mutation increments the version once.
- Tests: tests/PowerSharp.Tests/Tables/TableStyleChangeTests.cs.

#### T13.05.07 — Identifiers for new rows and columns

- Status: done
- Estimate: XS
- Depends on: T13.05.03
- Spec: FR-TBL-005
- Files: src/PowerSharp/Tables/TableIdAllocator.cs
- Done when: New rows and columns get identifiers derived deterministically from the presentation seed and the table's maximum identifier.
- Tests: tests/PowerSharp.Tests/Tables/TableIdAllocatorTests.cs checks determinism and uniqueness.

### S13.06 — Merge and split

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.01
- Spec: FR-TBL-023..028, FR-TBL-048
- Story: As a slide author, I want to merge and split cells like PowerPoint, so that complex table layouts are possible.
- Acceptance criteria:
  1. Merge and split results match PowerPoint on the editing fixtures.
  2. Partial overlaps fail unless splitting is allowed.

#### T13.06.01 — MergeCells

- Status: done
- Estimate: S
- Depends on: T13.01.02
- Spec: FR-TBL-023, FR-TBL-025
- Files: src/PowerSharp/Tables/Table.Merge.cs
- Done when: Rectangular ranges merge per chapter 13 §6.6 steps 1, 2 and 4, absorbing contained areas and failing or splitting on partial overlaps.
- Tests: tests/PowerSharp.Tests/Tables/TableMergeTests.cs.

#### T13.06.02 — Text concatenation on merge

- Status: done
- Estimate: S
- Depends on: T13.06.01
- Spec: FR-TBL-024
- Files: src/PowerSharp/Tables/Table.Merge.cs
- Done when: Non-empty cell texts append to the origin in row-major order unless `KeepOrigin`, and continuation bodies reset keeping their end-of-paragraph properties.
- Tests: tests/PowerSharp.Tests/Tables/MergeTextTests.cs compares with PowerPoint results.

#### T13.06.03 — SplitCell by counts

- Status: done
- Estimate: M
- Depends on: T13.06.01
- Spec: FR-TBL-026
- Files: src/PowerSharp/Tables/Table.Split.cs
- Done when: Areas split into even sub-areas, or grid lines are inserted with span growth in other rows and columns, per chapter 13 §6.7.
- Tests: tests/PowerSharp.Tests/Tables/TableSplitTests.cs covers splitting a single cell into 3 × 2 and a 4 × 2 area into 2 × 2.

#### T13.06.04 — SplitCellAt by offset

- Status: done
- Estimate: S
- Depends on: T13.06.03
- Spec: FR-TBL-027
- Files: src/PowerSharp/Tables/Table.Split.cs
- Done when: A single grid line is inserted at a horizontal or vertical offset inside a cell.
- Tests: tests/PowerSharp.Tests/Tables/SplitAtOffsetTests.cs.

#### T13.06.05 — Unmerge and formatting on areas

- Status: done
- Estimate: S
- Depends on: T13.06.01, T13.04.04
- Spec: FR-TBL-028, FR-TBL-048
- Files: src/PowerSharp/Tables/Table.Merge.cs, src/PowerSharp/Tables/CellFormat.Areas.cs
- Done when: Unmerging keeps text in the origin with defaults in the new cells; formatting set on an area applies to the origin and keeps edge borders consistent on continuation cells.
- Tests: tests/PowerSharp.Tests/Tables/UnmergeTests.cs.

### S13.07 — Table layout

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S13.04, S12.05
- Spec: FR-TBL-008, FR-TBL-130..135
- Story: As a rendering developer, I want rows to grow with their content and tables to report their real size, so that renders match PowerPoint and lint can detect overflow.
- Acceptance criteria:
  1. Grown row heights match PowerPoint within 1 pt on the layout corpus (TR-TBL-005).
  2. Saves with layout services update row heights and the frame extent.

#### T13.07.01 — Layout skeleton and right-to-left order

- Status: done
- Estimate: S
- Depends on: T13.04.05
- Spec: FR-TBL-130, FR-TBL-134
- Files: src/PowerSharp.Rendering/Tables/TableLayoutEngine.cs, src/PowerSharp.Rendering/Tables/TableLayout.cs
- Done when: Column offsets come from grid widths (frame mismatch reported `PS1304`), right-to-left tables mirror column positions, and the engine returns `TableLayout`.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/TableLayoutEngineTests.cs.

#### T13.07.02 — Cell text measurement

- Status: done
- Estimate: M
- Depends on: T13.07.01, S12.05
- Spec: FR-TBL-132
- Files: src/PowerSharp.Rendering/Tables/CellTextMeasurer.cs
- Done when: Cell text is laid out by the paragraph layout engine in the spanned width minus margins, with empty cells measured as one line of their end-of-paragraph properties.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/CellTextMeasurerTests.cs.

#### T13.07.03 — Row growth

- Status: done
- Estimate: M
- Depends on: T13.07.02
- Spec: FR-TBL-131
- Files: src/PowerSharp.Rendering/Tables/RowHeightSolver.cs
- Done when: Effective heights follow chapter 13 §6.9 including spanning cells processed by last row and vertical text.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/RowHeightSolverTests.cs.

#### T13.07.04 — Cell bounds and overflow flags

- Status: done
- Estimate: S
- Depends on: T13.07.03
- Spec: FR-TBL-008, FR-TBL-135
- Files: src/PowerSharp.Rendering/Tables/TableLayout.cs, src/PowerSharp/Tables/TableCell.Bounds.cs
- Done when: Per-cell bounds, text bounds and overflow flags are exposed, and `TableCell.GetBounds` returns them when a layout service is available.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/CellBoundsTests.cs.

#### T13.07.05 — Save-time row and frame update

- Status: done
- Estimate: S
- Depends on: T13.07.03, T01.09.03
- Spec: FR-TBL-133
- Files: src/PowerSharp.Rendering/Tables/TableFitService.cs, src/PowerSharp/Formats/Pptx/Tables/TableWriter.cs
- Done when: With the layout service the writer updates grown row heights and the frame extent; without it declared values are kept and `PS1306` is reported once per save.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/TableFitServiceTests.cs.

### S13.08 — Table auto-layout

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S13.07
- Spec: FR-TBL-150..153, TR-TBL-014
- Story: As an AI agent filling tables with data, I want columns sized to their content and text shrunk to fit the slide, so that generated tables are readable without manual tuning.
- Acceptance criteria:
  1. Auto-fit is deterministic and produces no overflowing cells when the minimum widths fit.
  2. Remaining overflows are reported.

#### T13.08.01 — Content width measurement

- Status: done
- Estimate: S
- Depends on: T13.07.02
- Spec: FR-TBL-150
- Files: src/PowerSharp.Rendering/Tables/AutoFit/ContentWidthMeasurer.cs
- Done when: Minimum and maximum content widths per cell and per column (with spanning distribution) are computed.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/AutoFit/ContentWidthMeasurerTests.cs.

#### T13.08.02 — Width allocation

- Status: done
- Estimate: S
- Depends on: T13.08.01
- Spec: FR-TBL-150, FR-TBL-152, TR-TBL-014
- Files: src/PowerSharp.Rendering/Tables/AutoFit/ColumnWidthAllocator.cs
- Done when: The three cases of chapter 13 §6.10 allocate widths deterministically with EMU rounding and overflow reports.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/AutoFit/ColumnWidthAllocatorTests.cs.

#### T13.08.03 — Shrink text to fit

- Status: done
- Estimate: S
- Depends on: T13.08.02
- Spec: FR-TBL-151, TR-TBL-014
- Files: src/PowerSharp.Rendering/Tables/AutoFit/TextShrinker.cs
- Done when: Run sizes scale uniformly in 5% steps down to the minimum until the table fits the target height; the final scale is reported.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/AutoFit/TextShrinkerTests.cs.

#### T13.08.04 — Fit on creation

- Status: done
- Estimate: XS
- Depends on: T13.08.03, T13.05.01
- Spec: FR-TBL-153
- Files: src/PowerSharp/Tables/AddTableOptions.cs, src/PowerSharp/Tables/TableFactory.cs
- Done when: `AddTable` accepts a fit mode that runs auto-layout after data is filled when the rendering services are registered.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/AutoFit/FitOnCreateTests.cs.

### S13.09 — Table rendering contribution

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S13.07, S10.07, S10.08, S24.01, S24.03
- Spec: RR-TBL-001..015
- Story: As a rendering developer, I want tables turned into display lists with PowerPoint's fills, borders and text placement, so that tables look right in every output.
- Acceptance criteria:
  1. Display-list snapshots exist for every border, text and merge case.
  2. Tables carry structure tags for accessible PDF and HTML.

#### T13.09.01 — Frame, background and effects

- Status: done
- Estimate: S
- Depends on: T13.07.01, T24.07.01
- Spec: RR-TBL-001, RR-TBL-002, RR-TBL-004
- Files: src/PowerSharp.Rendering/Scene/Tables/TableSceneBuilder.cs
- Done when: Tables render at the frame offset without rotation, background first, in the drawing order of RR-TBL-002, with table effects on the composite layer.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Tables/TableSceneBuilderTests.cs.

#### T13.09.02 — Cell fills and transparency

- Status: done
- Estimate: S
- Depends on: T13.09.01, T13.04.03
- Spec: RR-TBL-003, RR-TBL-014
- Files: src/PowerSharp.Rendering/Scene/Tables/CellFillPainter.cs
- Done when: Fills cover cells and areas exactly without gaps or overlaps and semi-transparent fills composite over the background.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Tables/CellFillPainterTests.cs.

#### T13.09.03 — Borders, corners and diagonals

- Status: done
- Estimate: M
- Depends on: T13.09.01, T13.04.04
- Spec: RR-TBL-005, RR-TBL-006, RR-TBL-007
- Files: src/PowerSharp.Rendering/Scene/Tables/BorderPainter.cs
- Done when: Each edge is stroked once with its resolved line, corners extend by half the crossing width, and diagonals span cells and areas.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Tables/BorderPainterTests.cs.

#### T13.09.04 — Cell text placement and clipping

- Status: done
- Estimate: M
- Depends on: T13.07.04, S24.03
- Spec: RR-TBL-008, RR-TBL-009, RR-TBL-010, RR-TBL-011
- Files: src/PowerSharp.Rendering/Scene/Tables/CellTextPlacer.cs
- Done when: Text is anchored per the effective anchor and centring, clipped for `clip` overflow, vertical text follows the text rules, and geometry uses effective row heights.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Tables/CellTextPlacerTests.cs.

#### T13.09.05 — Right-to-left tables and cell 3D

- Status: done
- Estimate: S
- Depends on: T13.09.04, T10.14.02, T10.14.03
- Spec: RR-TBL-012, RR-TBL-013
- Files: src/PowerSharp.Rendering/Scene/Tables/TableSceneBuilder.cs
- Done when: Right-to-left tables render mirrored and cell 3D uses the level A bevel approximation.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Tables/RtlAndCell3DTests.cs.

#### T13.09.06 — Structure tags

- Status: done
- Estimate: S
- Depends on: T13.09.04
- Spec: RR-TBL-015
- Files: src/PowerSharp.Rendering/Scene/Structure/TableStructureTagger.cs
- Done when: `Table`, `TR`, `TH` and `TD` tags wrap table content with header cells as `TH` when the header-row flag is set, including spans as attributes.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/Tables/TableStructureTaggerTests.cs.

#### T13.09.07 — Display-list snapshot suite

- Status: done
- Estimate: S
- Depends on: T13.09.03, T13.09.05
- Spec: TR-TBL-007
- Files: tests/PowerSharp.Rendering.Tests/Scene/Tables/TableSnapshotTests.cs
- Done when: Snapshots cover borders, conflicts, corners, diagonals, anchors, vertical text, clipping, transparency and right-to-left tables.
- Tests: The snapshot test itself.

### S13.10 — AI operations: create and content

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.05, S10.16, S38.01, S38.03
- Spec: FR-TBL-400..402, FR-TBL-410..413, TR-TBL-008
- Story: As an AI agent, I want to create tables from data and change their rows, columns and cell values through operations, so that I can build data slides reliably.
- Acceptance criteria:
  1. Each operation passes valid-apply, error, dry-run and rollback tests.
  2. Guards reject stale cell targets with `PSA3802`.

#### T13.10.01 — CellValue and CellFormatSpec

- Status: done
- Estimate: S
- Depends on: T10.16.02, T10.16.03, T38.16.01
- Spec: FR-TBL-401
- Files: src/PowerSharp/Agent/Operations/Tables/CellValueJson.cs, src/PowerSharp/Agent/Operations/Tables/CellFormatSpecJson.cs
- Done when: Both value types parse every form of chapter 13 §12.3 through source-generated converters.
- Tests: tests/PowerSharp.Tests/Agent/Operations/CellValueJsonTests.cs.

#### T13.10.02 — Table error catalog

- Status: done
- Estimate: XS
- Depends on: S38.03, T38.16.01
- Spec: FR-TBL-402
- Files: src/PowerSharp/Agent/Operations/Tables/TableOperationErrors.cs, docs/agents/codes/PSA13xx.md
- Done when: `PSA1301`–`PSA1311` exist with hints and catalog entries.
- Tests: tests/PowerSharp.Tests/Agent/Operations/TableErrorCatalogTests.cs.

#### T13.10.03 — addTable

- Status: done
- Estimate: M
- Depends on: T13.10.01, T13.05.01, T38.16.01
- Spec: FR-TBL-410, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/AddTableOperation.cs
- Done when: Tables are created from counts or headers and data with style, options, widths and fit (reporting `PSA1311` without layout services).
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/AddTableOperationTests.cs.

#### T13.10.04 — setCells

- Status: done
- Estimate: S
- Depends on: T13.10.01, T13.05.02, T38.16.01
- Spec: FR-TBL-411, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/SetCellsOperation.cs
- Done when: Rectangular blocks write text, paragraphs and formats with `expectText` guards and optional growth.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/SetCellsOperationTests.cs.

#### T13.10.05 — insertRows and insertColumns

- Status: done
- Estimate: S
- Depends on: T13.05.03, T38.16.01
- Spec: FR-TBL-412, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/InsertRowsOperation.cs, src/PowerSharp/Agent/Operations/Tables/InsertColumnsOperation.cs
- Done when: Inserts with format sources, widths, keep-width and initial values work with validation.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/InsertOperationTests.cs.

#### T13.10.06 — deleteRows and deleteColumns

- Status: done
- Estimate: S
- Depends on: T13.05.04, T38.16.01
- Spec: FR-TBL-413, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/DeleteRowsOperation.cs, src/PowerSharp/Agent/Operations/Tables/DeleteColumnsOperation.cs
- Done when: Deletes with `wholeMergeAreas` work and deleting everything returns `PSA1304`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/DeleteOperationTests.cs.

### S13.11 — AI operations: merge, style and format

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.10, S13.06, S13.04
- Spec: FR-TBL-414..419, TR-TBL-008
- Story: As an AI agent, I want to merge, split, restyle and format table cells and sizes through operations, so that I can polish tables found by lint.
- Acceptance criteria:
  1. Each operation passes valid-apply, error, dry-run and rollback tests.

#### T13.11.01 — mergeCells

- Status: done
- Estimate: S
- Depends on: T13.06.02, T38.16.01
- Spec: FR-TBL-414, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/MergeCellsOperation.cs
- Done when: Ranges or from/to refs merge with `allowSplitting` and text modes, returning the origin ref.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/MergeCellsOperationTests.cs.

#### T13.11.02 — splitCell

- Status: done
- Estimate: S
- Depends on: T13.06.03, T38.16.01
- Spec: FR-TBL-415, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/SplitCellOperation.cs
- Done when: Cells split by counts and return new refs, with `PSA1306` and `PSA1307`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/SplitCellOperationTests.cs.

#### T13.11.03 — setTableStyle

- Status: done
- Estimate: S
- Depends on: T13.05.06, T13.03.01, T38.16.01
- Spec: FR-TBL-416, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/SetTableStyleOperation.cs
- Done when: Styles set by name or GUID with any option subset; unknown names return `PSA1305` with nearest built-in names.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/SetTableStyleOperationTests.cs.

#### T13.11.04 — setCellFormat

- Status: done
- Estimate: M
- Depends on: T13.10.01, T13.06.05, T38.16.01
- Spec: FR-TBL-417, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/SetCellFormatOperation.cs
- Done when: Formats apply to cells and ranges with `outer`, `all` and inside borders expanded to the right edges.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/SetCellFormatOperationTests.cs.

#### T13.11.05 — setColumnWidth and setRowHeight

- Status: done
- Estimate: S
- Depends on: T13.05.05, T38.16.01
- Spec: FR-TBL-418, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/SetColumnWidthOperation.cs, src/PowerSharp/Agent/Operations/Tables/SetRowHeightOperation.cs
- Done when: Sizes set or equalize for indexes, ranges or `"all"` with range validation.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/SizeOperationTests.cs.

#### T13.11.06 — setTableBackground

- Status: done
- Estimate: XS
- Depends on: T10.16.02, T10.16.04, T38.16.01
- Spec: FR-TBL-419, TR-TBL-008
- Files: src/PowerSharp/Agent/Operations/Tables/SetTableBackgroundOperation.cs
- Done when: The table-level fill and effects are set or cleared.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Tables/SetTableBackgroundOperationTests.cs.

### S13.12 — DeckView table fields

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.04, S38.02
- Spec: FR-TBL-303, FR-TBL-430..432, TR-TBL-009
- Story: As an AI agent, I want tables described as row arrays with merges, sizes and styles, so that I can read and edit table content precisely.
- Acceptance criteria:
  1. Snapshot tests cover the table fields of every detail level (TR-TBL-009).

#### T13.12.01 — Content fields

- Status: done
- Estimate: S
- Depends on: S38.02, T13.19.01
- Spec: FR-TBL-430, FR-TBL-303, TR-TBL-009
- Files: src/PowerSharp/Agent/Views/TableViewContributor.cs
- Done when: Tables emit row arrays of escaped cell text with `null` continuations and merge lists, with cell refs resolvable.
- Tests: tests/PowerSharp.Tests/Agent/Views/TableDescriberTests.cs.

#### T13.12.02 — Layout, Style and Full fields

- Status: done
- Estimate: S
- Depends on: T13.12.01, T13.04.07
- Spec: FR-TBL-431, TR-TBL-009
- Files: src/PowerSharp/Agent/Views/TableViewContributor.cs
- Done when: Sizes, overflow flags, style summaries and full-level details are emitted per chapter 13 §12.1.
- Tests: tests/PowerSharp.Tests/Agent/Views/TableDescriberLevelsTests.cs.

#### T13.12.03 — Truncation by rows

- Status: done
- Estimate: XS
- Depends on: T13.12.01
- Spec: FR-TBL-432
- Files: src/PowerSharp/Agent/Views/TableViewContributor.cs
- Done when: Budgeted descriptions cut tables by whole rows and mark them truncated.
- Tests: tests/PowerSharp.Tests/Agent/Views/TableTruncationTests.cs.

### S13.13 — Table lint and auto-fit operation

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S13.12, S13.08, S38.04
- Spec: FR-TBL-420, FR-TBL-440, TR-TBL-010, TR-TBL-008
- Story: As an AI agent, I want lint findings about empty, overflowing and badly structured tables with fixes such as auto-fit, so that tables end up readable and accessible.
- Acceptance criteria:
  1. PSL1301–PSL1308 run with configurable thresholds.
  2. Applying each suggested fix clears its finding.

#### T13.13.01 — Core table rules

- Status: done
- Estimate: S
- Depends on: S38.04
- Spec: FR-TBL-440
- Files: src/PowerSharp/Agent/Lint/Tables/CoreTableRules.cs
- Done when: PSL1301, PSL1302, PSL1305, PSL1306 and PSL1308 report with their suggestions.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Tables/CoreTableRulesTests.cs.

#### T13.13.02 — Rendering table rules

- Status: done
- Estimate: S
- Depends on: T13.07.04, S38.04
- Spec: FR-TBL-440
- Files: src/PowerSharp.Rendering/Agent/Lint/Tables/TableLayoutRules.cs
- Done when: PSL1303, PSL1304 and PSL1307 report using the table layout with `autoFitTable` suggestions.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/Tables/RenderingTableRulesTests.cs.

#### T13.13.03 — autoFitTable operation

- Status: done
- Estimate: S
- Depends on: T13.08.03, T13.10.02
- Spec: FR-TBL-420, TR-TBL-008
- Files: src/PowerSharp.Rendering/Agents/Operations/AutoFitTableOperation.cs
- Done when: The operation runs auto-layout in the requested mode and reports remaining overflows; without rendering services it returns `PSA1311`.
- Tests: tests/PowerSharp.Rendering.Tests/Agents/Operations/AutoFitTableOperationTests.cs.

#### T13.13.04 — Fixture verification

- Status: done
- Estimate: S
- Depends on: T13.13.01, T13.13.02, T13.13.03
- Spec: TR-TBL-010
- Files: tests/PowerSharp.Rendering.Tests/Agent/Lint/Tables/TableLintFixVerificationTests.cs, tests/PowerSharp.Tests/Agent/Lint/Tables/CoreTableRulesTests.cs
- Done when: Every rule's suggested operations clear its positive fixture.
- Tests: The verification test itself.

### S13.14 — Limits, diagnostics and fuzzing

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.01, S13.02, S05.01, S05.02, S36.06
- Spec: FR-TBL-300..302, TR-TBL-011
- Story: As a server operator, I want table parsing bounded and fuzzed, so that hostile tables cannot exhaust memory or crash conversions.
- Acceptance criteria:
  1. Every limit of chapter 13 §8 is enforced with the stated outcome.
  2. Fuzz targets run nightly without crash, hang or unbounded allocation.

#### T13.14.01 — Table limits

- Status: done
- Estimate: S
- Depends on: S05.02, T13.01.04
- Spec: FR-TBL-300, FR-TBL-302
- Files: src/PowerSharp/Tables/TableLimits.cs
- Done when: The three limits exist with defaults and outcomes on read and in operations; layout and auto-fit honour cancellation.
- Tests: tests/PowerSharp.Tests/Tables/TableLimitTests.cs.

#### T13.14.02 — Diagnostic registration

- Status: done
- Estimate: XS
- Depends on: T05.01.01
- Spec: FR-TBL-301
- Files: src/PowerSharp/Tables/TableDiagnostics.cs, docs/diagnostics/PS13xx.md
- Done when: `PS1301`–`PS1307` are registered with severities and remediation text.
- Tests: tests/PowerSharp.Tests/Tables/TableDiagnosticsTests.cs.

#### T13.14.03 — Fuzz targets

- Status: done
- Estimate: S
- Depends on: S36.06, T13.02.02
- Spec: TR-TBL-011
- Files: fuzz/PowerSharp.Fuzz/Targets/TableTarget.cs, fuzz/PowerSharp.Fuzz/Targets/TableStylesTarget.cs, fuzz/seeds/tables/
- Done when: Structure-aware fuzzing of table XML (grids, spans, flags) and table styles parts runs within budgets.
- Tests: The fuzz harness smoke run in CI.

### S13.15 — Round-trip and editing conformance

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.05, S13.06, T36.02.04, T36.02.06, T36.02.07, T36.02.09, S36.03, S36.05
- Spec: TR-TBL-001, TR-TBL-003, TR-TBL-004, TR-TBL-006, TR-TBL-012
- Story: As the project owner, I want tables proven lossless and edits proven PowerPoint-compatible on a corpus, so that G1 holds for tables.
- Acceptance criteria:
  1. The table corpus round-trips with no semantic diff and validates against the schemas.
  2. Editing results match PowerPoint-produced files.

#### T13.15.01 — Table corpus

- Status: done
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-TBL-001, TR-TBL-006
- Files: corpus/tables/manifest.json, corpus/tables/README.md
- Done when: Licensed files cover every merge shape, inline and custom styles, all `a:tcPr` content, identifiers, extensions and damaged grids, tagged in the manifest.
- Tests: tests/PowerSharp.Conformance/Tables/TableCorpusManifestTests.cs.

#### T13.15.02 — Round-trip assertions

- Status: done
- Estimate: S
- Depends on: T13.15.01, S36.03
- Spec: TR-TBL-001
- Files: tests/PowerSharp.Conformance/Tables/TableRoundTripTests.cs
- Done when: Every corpus table round-trips with no semantic diff.
- Tests: The conformance test itself.

#### T13.15.03 — Schema validation

- Status: done
- Estimate: XS
- Depends on: T13.15.02, S36.05
- Spec: TR-TBL-012
- Files: tests/PowerSharp.Conformance/Tables/TableSchemaTests.cs
- Done when: Written tables and table styles parts validate against the schemas.
- Tests: The conformance test itself.

#### T13.15.04 — Editing conformance

- Status: done
- Estimate: M
- Depends on: T13.15.01
- Spec: TR-TBL-004, TR-TBL-003
- Files: tests/PowerSharp.Conformance/Tables/TableEditingConformanceTests.cs, corpus/tables/editing/
- Done when: For each editing fixture (insert, delete, merge, split, distribute) the PowerSharp result matches the file PowerPoint produced for the same command, and effective formats match recorded values.
- Tests: The conformance test itself.

### S13.16 — Visual tests

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S13.09, S13.03, S36.04
- Spec: RR-TBL-016, TR-TBL-002, TR-TBL-005, TR-TBL-007
- Story: As the project owner, I want table renders compared with PowerPoint for every built-in style and layout case, so that G3 holds for tables.
- Acceptance criteria:
  1. All 74 styles match PowerPoint with each single flag and all flags by the criterion of spec 13 (below the TR-TBL table), and the suite finds a wrong font, size, weight, color, position, fill, border and flag. Known limit of the pictures: one white border that is 1.25 pt too thick on a pale fill is not found; the check of all border widths in the display list against the definition of the style finds it.
  2. Row heights match PowerPoint within 1 pt.

#### T13.16.01 — Built-in style reference deck

- Status: done
- Estimate: M
- Depends on: T13.03.02
- Spec: TR-TBL-002
- Files: corpus/visual/tables/New-TableDecks.ps1, corpus/visual/tables/README.md (decks and renders in the corpus store, feature:table-render-styles)
- Done when: A team-made deck shows every built-in style with each single flag and all flags, with PowerPoint reference renders.
- Tests: tests/PowerSharp.Rendering.Tests/Tables/Visual/BuiltInStyleReferenceManifestTests.cs.

#### T13.16.02 — Built-in style visual suite

- Status: done
- Estimate: S
- Depends on: T13.16.01, T13.09.07
- Spec: RR-TBL-016, TR-TBL-002
- Files: tests/PowerSharp.Rendering.Tests/Tables/Visual/BuiltInStyleVisualTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Tables/BuiltInStyleBorderWidthTests.cs (decks in the corpus store, feature:table-render-styles and feature:table-render-chrome)
- Done when: Every style variant meets the criterion of spec 13 for fills and borders and for text; each spoiled deck is found; failures produce diff images and point to region precedence when bands or headers differ.
- Tests: The visual test itself.

#### T13.16.03 — Row height comparison

- Status: done
- Estimate: S
- Depends on: T13.07.03
- Spec: TR-TBL-005
- Files: tests/PowerSharp.Rendering.Tests/Tables/Visual/RowHeightComparisonTests.cs (deck in the corpus store, feature:table-row-growth)
- Done when: Grown row heights match PowerPoint within 1 pt for long text, spans, vertical text and empty rows.
- Tests: The comparison test itself.

#### T13.16.04 — Border and text visual suite

- Status: done
- Estimate: S
- Depends on: T13.09.07
- Spec: TR-TBL-007
- Files: tests/PowerSharp.Rendering.Tests/Tables/Visual/BorderTextVisualTests.cs, corpus/visual/tables/New-TextlessTwin.ps1 (decks in the corpus store, feature:table-render-borders-text and feature:table-render-borders-notext)
- Done when: Border, diagonal, anchor, vertical-text, clipping, transparency and right-to-left slides meet the criterion of spec 13; each spoiled deck is found.
- Tests: The visual test itself.

### S13.17 — Performance

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S13.07, T13.09.02, T13.09.07
- Spec: NFR-TBL-001..006, TR-TBL-013
- Story: As a server developer, I want large tables read, resolved, laid out and rendered within budget, so that data-heavy decks convert quickly.
- Acceptance criteria:
  1. NFR-TBL-001..006 pass in the benchmark suite with trend storage.

#### T13.17.01 — Model and mapping benchmarks

- Status: todo
- Estimate: S
- Depends on: T13.01.06
- Spec: NFR-TBL-001, NFR-TBL-004, TR-TBL-013
- Files: benchmarks/PowerSharp.Benchmarks/Tables/TableMappingBenchmarks.cs
- Done when: Reading, writing and structural edits of a 100 × 20 table are measured with budget assertions.
- Tests: The benchmark job output.

#### T13.17.02 — Effective format and layout benchmarks

- Status: todo
- Estimate: S
- Depends on: T13.07.03
- Spec: NFR-TBL-002, NFR-TBL-003, TR-TBL-013
- Files: benchmarks/PowerSharp.Benchmarks/Tables/TableLayoutBenchmarks.cs
- Done when: Effective formatting of all cells and layout of a 100 × 20 table are measured.
- Tests: The benchmark job output.

#### T13.17.03 — Scene benchmark and concurrency test

- Status: todo
- Estimate: S
- Depends on: T13.09.07
- Spec: NFR-TBL-005, NFR-TBL-006, TR-TBL-013
- Files: benchmarks/PowerSharp.Benchmarks/Tables/TableSceneBenchmarks.cs, tests/PowerSharp.Rendering.Tests/Tables/TableConcurrencyTests.cs
- Done when: Scene construction of a 20 × 10 table is measured, and eight threads resolving and laying out one unmodified table agree.
- Tests: The benchmark job output and the concurrency test.

### S13.18 — Documentation and samples

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S13.11, S13.09
- Spec: IR-TBL-008, FR-TBL-100, FR-TBL-400, FR-AIX-092
- Story: As a new user, I want guides and samples for tables, styles and table operations, so that I can build data slides quickly.
- Acceptance criteria:
  1. Every public table type has XML documentation citing its ECMA-376 element.
  2. Samples build and run in CI.

#### T13.18.01 — API documentation remarks

- Status: done
- Estimate: S
- Depends on: T13.05.06
- Spec: IR-TBL-008
- Files: src/PowerSharp/Tables/**/*.cs
- Done when: Every public table member has a summary and standards remarks.
- Tests: A documentation analyzer check in CI fails on missing summaries in the tables namespace.

#### T13.18.02 — Tables guide

- Status: done
- Estimate: S
- Depends on: T13.18.01
- Spec: FR-TBL-100
- Files: docs/guides/tables.md, tests/PowerSharp.Rendering.Tests/Docs/TablesGuideSnippets.cs
- Done when: The guide covers creation, styles and regions, merges, row growth and auto-fit with compiling examples.
- Tests: Code snippets are extracted and compiled by the docs build.

#### T13.18.03 — Samples

- Status: done
- Estimate: S
- Depends on: T13.18.02
- Spec: FR-TBL-100
- Files: samples/Tables/DataTableSample/Program.cs
- Done when: A sample builds a styled data table with merged headers, inserts rows from data and auto-fits it, writing PPTX and PNG in CI.
- Tests: CI runs the sample and validates the output with the round-trip harness.

#### T13.18.04 — Agent documentation

- Status: done
- Estimate: XS
- Depends on: T13.11.06
- Spec: FR-TBL-400, FR-AIX-092
- Files: docs/agents/operations/tables.md
- Done when: Every table operation, value type, error code and lint rule is documented for agents with examples and included in `llms-full.txt`.
- Tests: The docs build checks that every operation schema has a documentation section.

### S13.19 — Text of table cells

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S13.01, S11.01
- Spec: FR-TXT-009, FR-TBL-101
- Story: As a developer or agent, I want the text of a cell as a member of the cell, so that tables can be read and edited like other text.
- Acceptance criteria:
  1. The text of a loaded table is in the model, not in preserved XML.

#### T13.19.01 — Text body of table cells

- Status: done
- Estimate: S
- Depends on: T13.01.04, T13.01.06, T11.01.08, T09.28.02
- Spec: FR-TXT-009, FR-TBL-101, FR-TBL-430
- Files: src/PowerSharp/Tables/TableCell.TextBody.cs, src/PowerSharp/Formats/Pptx/Tables/TableReader.cs, src/PowerSharp/Formats/Pptx/Tables/TableWriter.cs, src/PowerSharp/Agent/Refs/CoreStepResolvers.cs
- Done when: `TextBody` and `EnsureTextBody` exist with undo and clone, `a:txBody` maps both ways, and the ref step to the text of a cell resolves.
- Tests: tests/PowerSharp.Tests/Tables/TableCellTextBodyTests.cs.
