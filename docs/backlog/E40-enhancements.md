# E40 — Enhancements beyond parity

- Status: todo
- Milestones: M2, M3, M4, M5, M6, M7
- Priority: P1
- Spec: [40-enhancements.md](../spec/40-enhancements.md)
- Depends on: E38, E21, E24, E27
- Goal: PowerSharp goes beyond the parity floor with the eighteen enhancements of chapter 40 (diff and merge, deck-as-code, template binding, Markdown to deck, inspector and sanitization, brand kits, slide-size reflow, localization, C2PA provenance and AI disclosure, SARIF, security scanning, accessibility remediation, template source generator, operation log, rehearsal estimates, agent skills, deployment profiles, render cache), each reachable through the typed API and through validated agent operations or read-only tools, with lint rules, limits, benchmarks and documentation.

## Scope

Every enhancement EN-01…EN-18 of spec 40: typed APIs, algorithms, serializations, the operations and read-only tools of spec 40 §12 on the E38 operations engine, their exposure through `PowerSharp.Ai` tool functions and the MCP server, the PSL40xx lint rules and PSA40xx error codes with catalog entries, SARIF output, resource limits and fuzz targets for every new parser, benchmarks for NFR-ENH-001..008, fixture suites for TR-ENH-001..019, and user documentation and samples.

Out of scope: the operations engine, lint engine, vision renderer and schema catalog themselves (E38), model-powered features such as alt-text generation and translation (E39), the PDF writer (E27), the Markdown exporter (E30), the LaTeX math converter (E19), the CLI host (E34), and slide-size scaling modes already specified by chapter 07 (E07 S07.13), which E40 extends.

## Exit criteria

1. Every P0 and P1 requirement of spec 40 is implemented and tested on Tier 1 RIDs; P2 items are done or explicitly deferred with a decision.
2. Every operation and read-only tool of spec 40 §12 has a JSON schema, a validator, tests for valid apply, each error code, dry run and rollback, and is exposed as an `AIFunction` and an MCP tool where FR-ENH-902 requires.
3. Every PSL40xx rule has positive and negative fixtures and verified suggested fixes; every PSA40xx and PSL40xx code has a catalog entry.
4. Lint, inspection, security and conformance findings write valid, deterministic SARIF 2.1.0.
5. Every new parser (binding expressions, Markdown, front matter, deck-as-code, XLIFF, JUMBF/CBOR/C2PA) enforces its limits and has a fuzz target running nightly.
6. NFR-ENH-001..008 are met on the reference runner.
7. Each enhancement has a guide and a runnable sample in the documentation.

## Stories

### S40.01 — Structural deck diff: matching and change detection

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S07.01, S09.01, S11.01, S38.01
- Spec: FR-ENH-001..003, FR-ENH-008, FR-ENH-010, FR-ENH-405, TR-ENH-001
- Story: As a reviewer or an agent, I want to know exactly which slides, shapes, text and properties changed between two decks, with refs into both, so that I can review edits and verify that an agent did only what it was asked.
- Acceptance criteria:
  1. Slides and shapes are matched by ID, then creation ID, then content similarity above the threshold.
  2. Changes to slides, shapes, text, tables, charts, media, notes, comments, sections, theme and properties are reported with refs from both decks.
  3. Text changes are word-level; formatting-only changes are listed separately and can be turned off.
  4. Diffing never modifies its inputs and gives the same result every run; beyond the limits it falls back to ID-only matching with a warning.

#### T40.01.01 — DeckDiff model and DiffOptions

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-001, FR-ENH-010
- Files: src/PowerSharp/Diff/DeckDiff.cs, src/PowerSharp/Diff/DiffChange.cs, src/PowerSharp/Diff/DiffChangeKind.cs, src/PowerSharp/Diff/DiffOptions.cs
- Done when: `DeckDiff` holds an ordered list of `DiffChange` (kind `Added`, `Removed`, `Moved`, `Changed`; element kind; before ref; after ref; property path; before and after values as `JsonElement`); `DiffOptions` selects scopes (slides, masters and layouts, theme, properties, notes, comments, media), similarity threshold (default 0.8), case and whitespace sensitivity and `IncludeFormatting`; both are immutable and validated.
- Tests: tests/PowerSharp.Tests/Diff/DeckDiffModelTests.cs (validation, equality, default options).

#### T40.01.02 — Slide matching

- Status: done
- Estimate: M
- Depends on: T40.01.01
- Spec: FR-ENH-002
- Files: src/PowerSharp/Diff/SlideMatcher.cs, src/PowerSharp/Diff/Similarity.cs, src/PowerSharp/Diff/HungarianAssignment.cs
- Done when: Slides match by `sldId`, then `p14:creationId`, then by the weighted similarity of spec 40 §6 (word 3-shingle Jaccard 0.5, geometry IoU 0.3, kind and style equality 0.2) with a Hungarian assignment over unmatched slides, accepting pairs at or above the threshold; unmatched slides become `Added` or `Removed`; matched slides whose relative order changed become `Moved`.
- Tests: tests/PowerSharp.Tests/Diff/SlideMatcherTests.cs (renumbered IDs matched by creation ID, a duplicated slide, a reorder, similarity just below and above the threshold, Hungarian result against a brute-force check on 6×6 matrices).

#### T40.01.03 — Shape matching within matched slides

- Status: done
- Estimate: M
- Depends on: T40.01.02, S09.06
- Spec: FR-ENH-002
- Files: src/PowerSharp/Diff/ShapeMatcher.cs
- Done when: Shapes of a matched slide pair match by `cNvPr@id`, then `a16:creationId`, then similarity, recursively inside groups; z-order changes are `Moved`; a shape moved between groups is one `Moved` change, not a remove plus add.
- Tests: tests/PowerSharp.Tests/Diff/ShapeMatcherTests.cs (ID match, creation-ID match after ID repair, similarity match, z-order move, move into a group).

#### T40.01.04 — Element change detectors

- Status: done
- Estimate: L
- Depends on: T40.01.03, S13.01, S07.03, S07.04, S07.05, S08.01
- Spec: FR-ENH-001, FR-ENH-010
- Files: src/PowerSharp/Diff/Detectors/IChangeDetector.cs, src/PowerSharp/Diff/Detectors/ShapeDetector.cs, src/PowerSharp/Diff/Detectors/TableDetector.cs, src/PowerSharp/Diff/Detectors/MediaDetector.cs, src/PowerSharp/Diff/Detectors/NotesCommentsDetector.cs, src/PowerSharp/Diff/Detectors/DeckLevelDetector.cs
- Done when: Detectors compare declared values of matched elements and emit `Changed` with property paths: shapes (geometry, bounds, rotation, fill, line, effects, alt text, hyperlinks), tables (cell text, merges, row and column counts, style), media (blob hash, playback), notes and comments (text, author, resolved state), sections (names, membership), theme (colors, fonts, effects) and document properties; formatting-only changes are emitted only with `IncludeFormatting`. Charts are compared by `ChartDetector` (type, title, legend, categories, and the name, values and bubble sizes of each series).
- Tests: tests/PowerSharp.Tests/Diff/DetectorTests.cs with one generated deck pair per detector and expected change lists.

#### T40.01.05 — Word-level text diff

- Status: done
- Estimate: M
- Depends on: T40.01.04
- Spec: FR-ENH-003
- Files: src/PowerSharp/Diff/TextDiff.cs, src/PowerSharp/Diff/WordTokenizer.cs
- Done when: Paragraph text is tokenized into words, whitespace and punctuation (each CJK, Hangul or Kana code point is its own token, since the core has no dictionary segmentation), diffed with Myers' algorithm, and reported as inserted, deleted and replaced word ranges with UTF-16 offsets usable in `@start..end` refs; run-formatting changes over unchanged text are reported as separate formatting changes.
- Tests: tests/PowerSharp.Tests/Diff/TextDiffTests.cs (insert, delete, replace, Japanese text, case-insensitive option, formatting-only change).

#### T40.01.06 — Diff engine: determinism, immutability and limits

- Status: done
- Estimate: S
- Depends on: T40.01.05, S05.02
- Spec: FR-ENH-008, FR-ENH-405
- Files: src/PowerSharp/Diff/DiffEngine.cs, src/PowerSharp/Diff/DiffLimits.cs, src/PowerSharp/PublicAPI.Unshipped.txt
- Done when: `Presentation.Diff(before, after, options)` orders changes by after-deck document order, then before-deck order, never mutates either input (their `Version` is unchanged), and beyond the limits of FR-ENH-405 falls back to ID-only matching and reports warning `PS4001` with the limit that was hit.
- Tests: tests/PowerSharp.Tests/Diff/DiffEngineTests.cs (two runs equal, input versions unchanged, a 3,000-slide synthetic deck triggers `PS4001`).

#### T40.01.07 — Diff fixture suite

- Status: done
- Estimate: M
- Depends on: T40.01.06, T36.01.01
- Spec: TR-ENH-001
- Files: tests/PowerSharp.Tests/Diff/Fixtures/DiffFixtureBuilder.cs, tests/PowerSharp.Tests/Diff/DiffFixtureTests.cs, tests/PowerSharp.Tests/Diff/Snapshots/*.json
- Done when: Deck pairs are generated in code for every change kind × element kind (add, remove, move and change of slides, shapes, text, tables, charts, media, notes, comments, sections, theme, properties) and their `DeckDiff` JSON is compared with committed snapshots.
- Tests: tests/PowerSharp.Tests/Diff/DiffFixtureTests.cs.

### S40.02 — Diff output: JSON, JSON Patch, Markdown summary and CLI

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S40.01, S38.02, S38.10
- Spec: FR-ENH-004, FR-ENH-009
- Story: As a pipeline author, I want diffs as JSON, as JSON Patch against `DeckView` documents and as a readable Markdown summary, so that tools, agents and people can each consume them.
- Acceptance criteria:
  1. `DeckDiff` serializes to JSON matching its published schema.
  2. Applying the JSON Patch to the before deck's `DeckView` `Full` JSON yields the after deck's.
  3. The Markdown summary needs no AI and is deterministic.

#### T40.02.01 — DeckDiff JSON contract and schema

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-004
- Files: src/PowerSharp/Diff/DeckDiffJson.cs, src/PowerSharp/Agent/Schemas/DeckDiffSchema.cs
- Done when: `DeckDiff.ToJson()` uses source-generated contracts; its schema is exported through the schema catalog of S38.10 with a versioned `$id`; JSON round-trips to an equal `DeckDiff`.
- Tests: tests/PowerSharp.Tests/Diff/DeckDiffJsonTests.cs (round trip, schema validation of fixture outputs).

#### T40.02.02 — JSON Patch against DeckView Full

- Status: done
- Priority: P2
- Estimate: M
- Depends on: T40.02.01
- Spec: FR-ENH-004
- Files: src/PowerSharp/Diff/DeckViewPatch.cs
- Done when: `DeckDiff.ToJsonPatch(beforeView, afterView)` emits RFC 6902 `add`, `remove`, `replace` and `move` operations with RFC 6901 pointers into `DeckView` `Full` documents, ordered so that sequential application is valid.
- Tests: tests/PowerSharp.Tests/Diff/DeckViewPatchTests.cs applies each fixture patch to the before view with a test-only patch applier and asserts equality with the after view.

#### T40.02.03 — Markdown change summary

- Status: done
- Estimate: S
- Depends on: T40.02.01
- Spec: FR-ENH-009
- Files: src/PowerSharp/Diff/DiffSummaryWriter.cs
- Done when: `DeckDiff.ToMarkdown()` writes a deterministic summary grouped by slide (title, then changes as bullets with refs), with counts per change kind at the top and deck-level changes last; document text is escaped so Markdown in slide text cannot alter the summary's structure.
- Tests: tests/PowerSharp.Tests/Diff/DiffSummaryTests.cs snapshots three fixture diffs, including slide text containing `#` and `|`.

#### T40.02.04 — CLI diff command

- Status: done
- Milestone: M6
- Estimate: S
- Depends on: T40.02.03, T34.10.04
- Spec: FR-ENH-004, FR-ENH-009
- Files: src/PowerSharp.Cli/Commands/DiffCommand.cs
- Done when: `powersharp diff <before> <after> [--json|--patch|--markdown] [--visual <dir>] [--threshold <n>]` writes the selected format to stdout and returns exit code 0 when the decks are equal and 1 when they differ.
- Tests: tests/PowerSharp.Cli.Tests/Commands/DiffCommandTests.cs (each format, exit codes).

### S40.03 — Visual deck diff

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S40.01, S38.05, S24.01, T03.02.08
- Spec: FR-ENH-005, RR-ENH-001
- Story: As a reviewer, I want changed slides rendered side by side with the changed regions highlighted and listed, so that I can see an agent's edits at a glance.
- Acceptance criteria:
  1. Changed regions come from element bounds in both renders, not from pixel heuristics alone.
  2. Highlights are a semi-transparent display-list overlay with a legend of changed refs.
  3. The output is a `VisionImage` with a `MarkMap` of the highlighted changes.

#### T40.03.01 — Changed-region computation

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-005
- Files: src/PowerSharp.Rendering/VisualDiff/ChangedRegions.cs
- Done when: For each changed slide pair, regions are the page-space bounds (from the display list's element index) of every changed ref in the before and after renders, merged when they overlap; text-range changes use the bounds of the affected lines from the layout.
- Tests: tests/PowerSharp.Rendering.Tests/VisualDiff/ChangedRegionsTests.cs (moved shape gives two regions, overlapping regions merge, text change maps to its line bounds).

#### T40.03.02 — Highlight overlay and legend

- Status: done
- Estimate: M
- Depends on: T40.03.01
- Spec: RR-ENH-001
- Files: src/PowerSharp.Rendering/VisualDiff/DiffOverlay.cs, src/PowerSharp.Rendering/VisualDiff/DiffLegend.cs
- Done when: Regions are drawn as a display-list layer of semi-transparent fills with outlines whose color and dash pattern encode the change kind (added, removed, changed, moved), so they remain distinguishable without color; a legend strip lists change kind, ref and short description per region with matching numbered badges.
- Tests: tests/PowerSharp.Rendering.Tests/VisualDiff/DiffOverlayTests.cs (display-list snapshot of the overlay for a fixture diff).

#### T40.03.03 — Side-by-side composition and vision output

- Status: done
- Estimate: S
- Depends on: T40.03.02
- Spec: FR-ENH-005
- Files: src/PowerSharp.Rendering/VisualDiff/VisualDiffRenderer.cs
- Done when: `RenderVisualDiff(diff, before, after, VisionRenderOptions)` renders each changed slide pair side by side (before left, after right, labels) through the before/after renderer of S38.05, respects the vision pixel budget, and returns `VisionImage`s with a `MarkMap` entry per highlighted region.
- Tests: tests/PowerSharp.Rendering.Tests/VisualDiff/VisualDiffRendererTests.cs (pixel budget respected, mark map bounds match overlay bounds).

#### T40.03.04 — Visual diff regression fixtures

- Status: done
- Estimate: S
- Depends on: T40.03.03, S36.04
- Spec: FR-ENH-005, RR-ENH-001
- Files: tests/PowerSharp.Rendering.Tests/VisualDiff/VisualDiffVisualTests.cs, tests/PowerSharp.Rendering.Tests/VisualDiff/Expected/
- Done when: Visual tests render the visual diff of four fixture pairs (text edit, shape move, picture replace, slide added) and compare them with committed expected images through the visual harness.
- Tests: tests/PowerSharp.Rendering.Tests/VisualDiff/VisualDiffVisualTests.cs.

### S40.04 — Three-way merge

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S40.01, S38.03, S07.14
- Spec: FR-ENH-006, FR-ENH-007, FR-ENH-008, FR-ENH-011, TR-ENH-001
- Story: As a team editing one deck in parallel (people or agents), I want a three-way merge that applies non-conflicting changes from both sides and reports conflicts, so that parallel edits do not overwrite each other.
- Acceptance criteria:
  1. Non-conflicting changes from both sides are applied at element granularity.
  2. Conflicts list base, ours and theirs values with refs.
  3. `Fail`, `PreferOurs`, `PreferTheirs` and `KeepBoth` behave as specified; colliding IDs are remapped.
  4. Inputs are never modified.

#### T40.04.01 — Merge model and options

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-006, FR-ENH-007
- Files: src/PowerSharp/Merge/MergeResult.cs, src/PowerSharp/Merge/MergeConflict.cs, src/PowerSharp/Merge/MergeOptions.cs
- Done when: `MergeOptions` selects the conflict policy (`Fail`, `PreferOurs`, `PreferTheirs`, `KeepBoth`) and the diff options; `MergeResult` holds the merged deck, the changes applied from each side and the conflicts (element, property path, base, ours and theirs values, refs in each deck).
- Tests: tests/PowerSharp.Tests/Merge/MergeModelTests.cs.

#### T40.04.02 — Change sets relative to the base

- Status: done
- Estimate: M
- Depends on: T40.04.01
- Spec: FR-ENH-006, FR-ENH-011
- Files: src/PowerSharp/Merge/ChangeSetBuilder.cs
- Done when: `Diff(base, ours)` and `Diff(base, theirs)` become change sets keyed by base element identity; slide moves, reorders and deletions are structural changes; two changes conflict when they touch the same property of the same base element with different values, or when one side deletes an element the other edits.
- Tests: tests/PowerSharp.Tests/Merge/ChangeSetTests.cs (independent edits, same-value edits that do not conflict, delete versus edit, move versus edit).

#### T40.04.03 — Applying non-conflicting changes

- Status: done
- Estimate: L
- Depends on: T40.04.02
- Spec: FR-ENH-006, FR-ENH-011, FR-ENH-008
- Files: src/PowerSharp/Merge/MergeApplier.cs, src/PowerSharp/Merge/IdRemapper.cs
- Done when: A copy of ours receives the non-conflicting changes of theirs, decided from the three values of each property (elements that theirs added are copied with the cross-presentation importer, so images, layouts and themes are remapped); the result is saved and compared with both sides, and a change that is missing in it becomes an unsupported conflict; IDs that collide between sides are reallocated and refs in the result are reported; a move on one side and an edit on the other both apply.
- Tests: tests/PowerSharp.Tests/Merge/MergeApplierTests.cs (slides added on both sides, shape edits on different properties, ID collision remapped, inputs unchanged).

#### T40.04.04 — Conflict policies

- Status: done
- Estimate: M
- Depends on: T40.04.03
- Spec: FR-ENH-007, FR-ENH-011
- Files: src/PowerSharp/Merge/ConflictResolver.cs
- Done when: `Fail` returns no merged deck and error `PSA4011` with the conflict list; `PreferOurs` and `PreferTheirs` take one side's value per conflict; `KeepBoth` keeps ours and inserts a copy of the conflicting shape or slide from theirs with the name suffix " (theirs)"; delete-versus-edit under `KeepBoth` keeps the edited element.
- Tests: tests/PowerSharp.Tests/Merge/ConflictPolicyTests.cs (each policy on a property conflict and on delete versus edit).

#### T40.04.05 — Merge fixture suite

- Status: done
- Estimate: M
- Depends on: T40.04.04
- Spec: TR-ENH-001
- Files: tests/PowerSharp.Tests/Merge/MergeFixtureTests.cs, tests/PowerSharp.Tests/Merge/Snapshots/*.json
- Done when: Generated base/ours/theirs triples cover every change kind and every conflict policy; merged decks are compared as `DeckView` `Full` snapshots and conflicts as JSON snapshots; merged decks pass the round-trip validator.
- Tests: tests/PowerSharp.Tests/Merge/MergeFixtureTests.cs.

### S40.05 — Deck-as-code

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S07.01, S21.03, S38.03, S38.10
- Spec: FR-ENH-020..025, FR-ENH-406, TR-ENH-002
- Story: As a team keeping decks in version control, I want a lossless, diff-friendly text representation of a deck, so that reviews show real changes and decks can be generated and edited as files.
- Acceptance criteria:
  1. Export writes the folder layout of FR-ENH-020 with stable key order and indentation; unchanged slides produce identical files.
  2. Import validates against the published schema, rejects unsafe paths and bounds sizes.
  3. The full M1 corpus round-trips losslessly through the text form.
  4. A single-file variant and CLI commands exist, and agents can export and import through tools.

#### T40.05.01 — Deck-as-code schema and contracts

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-023, FR-ENH-021
- Files: src/PowerSharp/DeckAsCode/Contracts/*.cs, src/PowerSharp/DeckAsCode/DeckCodeJson.cs, src/PowerSharp/Agent/Schemas/DeckAsCodeSchema.cs
- Done when: Source-generated contracts cover presentation-level data, slides, masters, layouts, themes, shapes with their names, bounds, geometry, solid fills, text and common run formatting; everything else is stored verbatim as markup in the document of its page; media are referenced by SHA-256; a `schemaVersion` field is required; the JSON schema is published through S38.10.
- Tests: tests/PowerSharp.Tests/DeckAsCode/ContractTests.cs (schema export, required fields, round trip of each contract type).

#### T40.05.02 — Folder exporter

- Status: done
- Estimate: M
- Depends on: T40.05.01
- Spec: FR-ENH-020, FR-ENH-022
- Files: src/PowerSharp/DeckAsCode/DeckAsCodeExporter.cs, src/PowerSharp/DeckAsCode/CanonicalJsonWriter.cs, fuzz/PowerSharp.Fuzz/Targets/DeckAsCodeTarget.cs
- Done when: Export writes `deck.json`, `slides/NNNN-<slideId>.json`, `masters/`, `layouts/`, `themes/` and `media/<sha256>.<ext>` with ordinal key order, two-space indentation, LF line endings and a final newline; a slide's file depends only on that slide and the parts it references, so unchanged slides serialize byte-identically after unrelated edits.
- Tests: tests/PowerSharp.Tests/DeckAsCode/ExporterTests.cs (layout, byte-identical files for untouched slides after editing another slide, media deduplication).

#### T40.05.03 — Single-file transport variant

- Status: done
- Estimate: S
- Depends on: T40.05.02
- Spec: FR-ENH-024
- Files: src/PowerSharp/DeckAsCode/SingleFileDeck.cs
- Done when: `DeckAsCodeExporter.ToSingleFile(presentation, SingleFileMedia)` writes one JSON document containing the folder content with media either inline (base64) or as blob references, selected by option; import accepts both forms.
- Tests: tests/PowerSharp.Tests/DeckAsCode/SingleFileTests.cs (both media modes round-trip to the same deck).

#### T40.05.04 — Importer with validation and path safety

- Status: done
- Estimate: M
- Depends on: T40.05.03, S05.02
- Spec: FR-ENH-021, FR-ENH-023, FR-ENH-406
- Files: src/PowerSharp/DeckAsCode/DeckAsCodeImporter.cs, src/PowerSharp/DeckAsCode/DeckAsCodeLimits.cs
- Done when: Import validates every document against the schema with the operations engine's validator before building any model, reports violations with file and JSON Pointer, rejects paths containing `..`, absolute paths, symlinks or names outside the layout, bounds file count and sizes (defaults 10,000 files, 64 MiB per JSON file), and restores preserved payloads verbatim.
- Tests: tests/PowerSharp.Tests/DeckAsCode/ImporterTests.cs (valid folder, schema violation with pointer, path escape, oversized file, symlink rejection on Linux).

#### T40.05.05 — Lossless corpus round trip

- Status: done
- Estimate: M
- Depends on: T40.05.04, S36.03
- Spec: FR-ENH-021, TR-ENH-002
- Files: tests/PowerSharp.Conformance/DeckAsCode/DeckAsCodeRoundTripTests.cs
- Done when: Every M1 corpus file exported, imported and saved as PPTX is semantically identical to saving the original, as judged by the round-trip harness of S36.03.
- Tests: tests/PowerSharp.Conformance/DeckAsCode/DeckAsCodeRoundTripTests.cs.

#### T40.05.06 — CLI commands and agent tools

- Status: done
- Estimate: S
- Depends on: T40.05.04, S34.08, T34.10.04
- Spec: FR-ENH-025, FR-ENH-903, FR-ENH-900
- Files: src/PowerSharp.Cli/Commands/CodeCommand.cs, src/PowerSharp/Agent/Tools/ExportDeckAsCodeTool.cs, src/PowerSharp/Agent/Operations/ImportDeckAsCodeOperation.cs
- Done when: `powersharp code export|import` work with `--single-file`; the read-only tool `exportDeckAsCode` returns the single-file variant within a size limit; `importDeckAsCode` creates a new deck and fails with `PSA4012` (with JSON Pointer) on schema violations.
- Tests: tests/PowerSharp.Cli.Tests/Commands/CodeCommandTests.cs and tests/PowerSharp.Tests/DeckAsCode/SingleFileTests.cs (valid apply, `PSA4012`, dry run).

### S40.06 — Binding expression language

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: T05.01.01
- Spec: FR-ENH-040, FR-ENH-042, FR-ENH-043, FR-ENH-046, FR-ENH-047
- Story: As a document-generation developer or an agent, I want a small, safe template language with paths, filters, loops and conditionals, so that templates stay ordinary PPTX files and data can never execute code.
- Acceptance criteria:
  1. The grammar covers `{{path}}`, filters, `#each`, `#if`, `else`, `@index`, `@first`, `@last` and `../`, and nothing else.
  2. Paths resolve against the current item first, then parent scopes.
  3. Filters format with `BindOptions.Culture` (default invariant) deterministically.
  4. Malformed expressions report position and reason.

#### T40.06.01 — Expression grammar and parser

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-040, FR-ENH-042, FR-ENH-043, FR-ENH-047
- Files: src/PowerSharp/Binding/Expressions/BindingLexer.cs, src/PowerSharp/Binding/Expressions/BindingParser.cs, src/PowerSharp/Binding/Expressions/BindingNode.cs, docs/binding/grammar.md
- Done when: The parser produces an AST of text, value (`{{path | filter(arg) | …}}`), `#each`, `#if`/`else` and close nodes from a string, with `\{{` as the literal escape; anything else inside braces is a syntax error with offset and expected token; the grammar document lists the complete language, which has no operators, calls or assignments.
- Tests: tests/PowerSharp.Tests/Binding/BindingParserTests.cs (every construct, nesting, escapes, unbalanced blocks, unknown keywords, offsets in errors).

#### T40.06.02 — Path resolution and scopes

- Status: done
- Estimate: S
- Depends on: T40.06.01
- Spec: FR-ENH-042
- Files: src/PowerSharp/Binding/Expressions/PathResolver.cs, src/PowerSharp/Binding/Expressions/BindingScope.cs
- Done when: Paths (`a.b[0].c`, quoted segments `a["x y"]`) resolve against a `JsonElement`; inside `#each` the current item is searched first, then parent scopes; `../` walks up one scope; `@index` (zero-based), `@first` and `@last` are available inside `#each`; missing values resolve to "unresolved" without throwing.
- Tests: tests/PowerSharp.Tests/Binding/PathResolverTests.cs (nested arrays, shadowing, `../`, loop variables, missing paths).

#### T40.06.03 — Formatting filters

- Status: review (ISO 4217 minor-unit table written from memory; check against the standard)
- Estimate: M
- Depends on: T40.06.02
- Spec: FR-ENH-046
- Files: src/PowerSharp/Binding/Expressions/BindingFilters.cs
- Done when: Filters `number(format)`, `percent(decimals)`, `currency(code)`, `date(format)`, `upper`, `lower` and `truncate(n)` format with `BindOptions.Culture` (invariant by default) using culture data only from the given `CultureInfo`; `date` parses ISO 8601 input; an unknown filter or a wrong argument type is a binding error with the token's position.
- Tests: tests/PowerSharp.Tests/Binding/BindingFilterTests.cs (each filter in invariant, de-DE and ja-JP cultures, truncation at a surrogate pair boundary, unknown filter).

#### T40.06.04 — Truthiness and conditionals

- Status: done
- Estimate: S
- Depends on: T40.06.02
- Spec: FR-ENH-043
- Files: src/PowerSharp/Binding/Expressions/Truthiness.cs
- Done when: `#if` is false for unresolved, `null`, `false`, `0`, the empty string and the empty array, true otherwise; `else` selects the alternative; truthiness is shared by text, shape and slide conditionals.
- Tests: tests/PowerSharp.Tests/Binding/TruthinessTests.cs (table of JSON values).

#### T40.06.05 — Expression safety tests

- Status: done
- Estimate: S
- Depends on: T40.06.02, T40.06.04
- Spec: FR-ENH-047
- Files: tests/PowerSharp.Tests/Binding/BindingSafetyTests.cs
- Done when: Tests show that data values containing `{{…}}` are inserted literally and never re-parsed, that templates containing code-like text (`{{ System.IO.File.Delete("x") }}`) are syntax errors, and that evaluation never reads the clock, environment, files or network (architecture test over the binding namespace's references).
- Tests: tests/PowerSharp.Tests/Binding/BindingSafetyTests.cs.

### S40.07 — Text and shape binding

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: T40.06.01, T40.06.02, T40.06.04, S11.01, S09.01
- Spec: FR-ENH-040, FR-ENH-041, FR-ENH-042, FR-ENH-043, FR-ENH-050, FR-ENH-051, SR-ENH-003
- Story: As a document-generation developer, I want tokens in text and binding keys on shapes replaced with data while keeping the template's formatting, so that generated decks look exactly like the template.
- Acceptance criteria:
  1. Replacements keep the formatting of the run where the token starts, also when the token is split across runs.
  2. Paragraph `#each` and `#if` blocks repeat or remove paragraphs.
  3. Shapes bind by `bind:path` in name or alt text and are removed by `bind:if` when false.
  4. Consumed tokens and markers are removed; unresolved paths follow the configured policy.

#### T40.07.01 — Token scanning across runs

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-051
- Files: src/PowerSharp/Binding/Text/ParagraphTokenScanner.cs
- Done when: For each paragraph the run texts are joined, tokens are located with the parser of S40.06, and each token is mapped back to (start run, start offset, end run, end offset), including tokens split by spell-check or formatting changes.
- Tests: tests/PowerSharp.Tests/Binding/TokenScannerTests.cs (token in one run, split across three runs, adjacent tokens, token next to a field run).

#### T40.07.02 — Token replacement preserving formatting

- Status: done
- Estimate: M
- Depends on: T40.07.01
- Spec: FR-ENH-040, FR-ENH-050, FR-ENH-051
- Files: src/PowerSharp/Binding/Text/TokenReplacer.cs
- Done when: The value is inserted into the run where the token starts with that run's formatting, token fragments in other runs are removed and emptied runs deleted, `\n` in values becomes a line break (`a:br`), and paragraphs are otherwise untouched.
- Tests: tests/PowerSharp.Tests/Binding/TokenReplacerTests.cs (formatting of the first run kept, fragments removed, multi-line value, value with leading spaces).

#### T40.07.03 — Paragraph blocks

- Status: done
- Estimate: M
- Depends on: T40.07.02
- Spec: FR-ENH-042, FR-ENH-043
- Files: src/PowerSharp/Binding/Text/ParagraphBlockExpander.cs
- Done when: `{{#each path}}`…`{{/each}}` and `{{#if path}}`…`{{else}}`…`{{/if}}` spanning whole paragraphs repeat or select the enclosed paragraphs (keeping levels, bullets and formatting) and remove the marker paragraphs; blocks inside one paragraph repeat or select the enclosed runs.
- Tests: tests/PowerSharp.Tests/Binding/ParagraphBlockTests.cs (paragraph loop with three items, empty array, nested loop, inline conditional, `else`).

#### T40.07.04 — Shape binding by name or alt-text key

- Status: done
- Estimate: S
- Depends on: T40.07.02, S07.02
- Spec: FR-ENH-041, SR-ENH-003
- Files: src/PowerSharp/Binding/Shapes/ShapeBinder.cs
- Done when: A shape or placeholder whose name or alt text contains `bind:path` gets its text replaced by the value using the formatting of its first run (or the placeholder's inherited formatting when empty); the marker is removed from the name or alt text in the output.
- Tests: tests/PowerSharp.Tests/Binding/ShapeBinderTests.cs (name key, alt-text key, empty placeholder, marker removed).

#### T40.07.05 — Shape conditionals

- Status: done
- Estimate: S
- Depends on: T40.07.04
- Spec: FR-ENH-043, SR-ENH-003
- Files: src/PowerSharp/Binding/Shapes/ShapeConditionals.cs
- Done when: A shape whose name or alt text contains `bind:if=path` (or `bind:if=!path`) is removed when the condition is false, including group children; the marker is removed when the shape stays.
- Tests: tests/PowerSharp.Tests/Binding/ShapeConditionalTests.cs (true, false, negation, inside a group).

#### T40.07.06 — Unresolved-path policy

- Status: done
- Estimate: S
- Depends on: T40.07.02
- Spec: FR-ENH-050
- Files: src/PowerSharp/Binding/UnresolvedPolicy.cs, src/PowerSharp/Binding/BindOptions.cs
- Done when: `BindOptions.Unresolved` is `Keep` (token left as written), `Blank` (removed) or `Error` (binding fails with `PSA4003` listing every unresolved path with its ref); paths marked required in the extracted schema always fail when missing.
- Tests: tests/PowerSharp.Tests/Binding/UnresolvedPolicyTests.cs (each policy, required path).

### S40.08 — Slide, table, image and chart binding

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S40.07, S13.01, S14.01, S07.14
- Spec: FR-ENH-042..045, FR-ENH-052, SR-ENH-003
- Story: As a document-generation developer, I want to repeat slides and table rows, bind pictures and fill charts from data, so that whole report decks come from one template and one JSON document.
- Acceptance criteria:
  1. A slide marked `bind:each=path` repeats per item with item scope; `bind:if` removes slides.
  2. Marked table rows repeat with their formatting.
  3. Pictures bind from data URIs or caller-resolved references with `contain`, `cover` or `stretch`.
  4. Charts bind categories and series and update the embedded workbook and caches.

#### T40.08.01 — Slide repetition

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-042, SR-ENH-003
- Files: src/PowerSharp/Binding/Slides/SlideRepeater.cs
- Done when: A slide containing a shape whose name or alt text has `bind:each=path` is cloned once per array item directly after itself (the template slide is replaced by the clones), each clone binds with the item as scope, the marker is removed (and a marker-only shape deleted), and created slides are reported with refs.
- Tests: tests/PowerSharp.Tests/Binding/SlideRepeaterTests.cs (three items, zero items removes the slide, nested text loops inside a repeated slide).

#### T40.08.02 — Slide conditionals

- Status: done
- Estimate: S
- Depends on: T40.08.01
- Spec: FR-ENH-043, SR-ENH-003
- Files: src/PowerSharp/Binding/Slides/SlideConditionals.cs
- Done when: A slide whose marker shape has `bind:if=path` is removed when the condition is false and kept with the marker removed otherwise; sections keep their remaining slides.
- Tests: tests/PowerSharp.Tests/Binding/SlideConditionalTests.cs.

#### T40.08.03 — Table-row repetition

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-042, FR-ENH-052
- Files: src/PowerSharp/Binding/Tables/TableRowRepeater.cs
- Done when: A table row whose first cell starts with `{{#each path}}` and whose last cell ends with `{{/each}}` is cloned per item with its height, cell formatting, borders and merges, bound with the item as scope; rows outside the block are unchanged; zero items remove the row.
- Tests: tests/PowerSharp.Tests/Binding/TableRowRepeaterTests.cs (three rows, zero rows, banded style kept, merged cells inside the template row).

#### T40.08.04 — Picture binding

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-044
- Files: src/PowerSharp/Binding/Pictures/PictureBinder.cs, src/PowerSharp/Binding/IBindingImageResolver.cs
- Done when: Pictures and picture placeholders with `bind:path` take a data URI (`data:image/png;base64,…`, PNG, JPEG, GIF, SVG) or a reference string passed to the caller's `IBindingImageResolver` (no file or network access otherwise); `fit` (`contain`, `cover`, `stretch`, from the marker or `BindOptions`) sets crop and size within the original frame.
- Tests: tests/PowerSharp.Tests/Binding/PictureBinderTests.cs (data URI, resolver reference, no resolver gives an unresolved result, each fit mode's crop values).

#### T40.08.05 — Chart binding

- Status: done
- Milestone: M4
- Estimate: M
- Depends on: T16.03.04, T16.03.05, T16.03.06
- Spec: FR-ENH-045
- Files: src/PowerSharp/Binding/Charts/ChartBinder.cs
- Done when: A chart with `bind:path` takes `{ "categories": […], "series": [{ "name": …, "values": […] }] }`, resizes the series and category ranges, writes values to the embedded workbook and refreshes the chart caches, keeping series formatting by index (new series reuse the last series' formatting).
- Tests: tests/PowerSharp.Tests/Binding/ChartBinderTests.cs (more and fewer categories and series, workbook cells, caches).

### S40.09 — Binding schema, results, limits and engine integration

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: T40.08.01, T40.08.02, T40.08.03, T40.08.04, S38.03
- Spec: FR-ENH-047..049, FR-ENH-053, FR-ENH-400, FR-ENH-903, FR-ENH-904, TR-ENH-003
- Story: As an agent generating data for a template, I want the template's data schema, a precise result report and bounded execution through the operations engine, so that I can produce valid data and verify the generated deck.
- Acceptance criteria:
  1. `ExtractBindingSchema` describes every path the template uses.
  2. `BindResult` lists unresolved paths, overflowed shapes and created slides with refs.
  3. Repetition and nesting are bounded and fail with `PSA4002`.
  4. `Bind` and the `bindTemplate` operation behave identically and work on a copy by default.

#### T40.09.01 — Binding-schema extraction

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-048
- Files: src/PowerSharp/Binding/BindingSchemaExtractor.cs
- Done when: `ExtractBindingSchema(template)` walks text tokens, shape, picture, chart, table and slide markers and emits a JSON Schema 2020-12 document: objects for dotted paths, arrays for `#each`, booleans or any for `#if`, numbers for numeric filters, strings with `format: date` for `date`, chart and picture shapes for their markers; paths used outside conditionals are `required`.
- Tests: tests/PowerSharp.Tests/Binding/BindingSchemaExtractorTests.cs (snapshot for a template using every construct; the fixture data validates against it).

#### T40.09.02 — BindResult

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-049
- Files: src/PowerSharp/Binding/BindResult.cs
- Done when: `BindResult` lists unresolved paths with refs, created and removed slides with refs, and overflowed shapes measured through `ITextFitService` when `SaveOptions.Layout` services are supplied (otherwise marked `notMeasured`).
- Tests: tests/PowerSharp.Tests/Binding/BindResultTests.cs (with a fake fit service reporting overflow; without services).

#### T40.09.03 — Binding limits

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-400, FR-ENH-047
- Files: src/PowerSharp/Binding/BindingLimits.cs
- Done when: Generated paragraphs (default 10,000), generated slides (default 1,000) and block nesting depth (default 16) are counted during binding and exceeding any fails with `PSA4002` naming the limit and the ref where it was hit, leaving the target unchanged.
- Tests: tests/PowerSharp.Tests/Binding/BindingLimitTests.cs (each limit with small configured values, target unchanged after failure).

#### T40.09.04 — Bind on the operations engine and the bindTemplate operation

- Status: done
- Estimate: M
- Depends on: T40.09.01, T40.09.02, T40.09.03, S38.11
- Spec: FR-ENH-053, FR-ENH-900, FR-ENH-903, FR-ENH-904
- Files: src/PowerSharp/Binding/TemplateBinder.cs, src/PowerSharp/Agent/Operations/BindTemplateOperation.cs, src/PowerSharp/Agent/Tools/ExtractBindingSchemaTool.cs
- Done when: `Presentation.Bind(data, options)` runs as one operations-engine transaction on a copy unless `InPlace` is set; `bindTemplate` (`data`, `culture`, limits, `asNewDeck`) validates and applies through the same code and returns created refs or, with `asNewDeck`, a `NewDeckResult` that leaves the version of the template deck unchanged; `extractBindingSchema` is a read-only tool returning the schema.
- Tests: tests/PowerSharp.Tests/Agent/BindTemplateOperationTests.cs (valid apply, `PSA4002`, `PSA4003`, dry run, rollback on failure, typed API and operation produce byte-identical output).

#### T40.09.05 — Binding fixture suite

- Status: todo
- Estimate: M
- Depends on: T40.09.04
- Spec: TR-ENH-003
- Files: tests/PowerSharp.Tests/Binding/Fixtures/BindingTemplateBuilder.cs, tests/PowerSharp.Tests/Binding/BindingFixtureTests.cs, tests/PowerSharp.Tests/Binding/Snapshots/
- Done when: Generated templates cover every construct, every filter, every limit and every error; outputs are compared as `DeckView` `Content` snapshots and saved decks pass the round-trip validator and open without repair in the manual PowerPoint check list.
- Tests: tests/PowerSharp.Tests/Binding/BindingFixtureTests.cs.

### S40.10 — CommonMark and GFM parser

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T01.01.01
- Spec: FR-ENH-060, FR-ENH-401, TR-ENH-004
- Story: As a content author or an agent producing Markdown, I want a fully conformant CommonMark 0.31.2 parser with the GitHub extensions, so that any Markdown I write becomes the same structure every time.
- Acceptance criteria:
  1. The parser passes every CommonMark 0.31.2 spec example and the GFM extension examples at parser level.
  2. The AST carries source line and column spans.
  3. Pathological inputs parse in linear time, and input size and nesting are bounded.

#### T40.10.01 — Markdown AST

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-060
- Files: src/PowerSharp.Import.Markdown/Syntax/MarkdownNode.cs, src/PowerSharp.Import.Markdown/Syntax/BlockNodes.cs, src/PowerSharp.Import.Markdown/Syntax/InlineNodes.cs, src/PowerSharp.Import.Markdown/Syntax/SourceSpan.cs
- Done when: Sealed node types exist for every CommonMark block and inline (document, block quote, list, list item, thematic break, ATX and setext heading, indented and fenced code, HTML block, link reference definition, paragraph, text, code span, emphasis, strong, link, image, autolink, raw HTML, soft and hard break) and the GFM nodes (table, table row and cell with alignment, strikethrough, task-list marker), each with a `SourceSpan` (start and end line and column).
- Tests: tests/PowerSharp.Import.Markdown.Tests/Syntax/AstTests.cs (construction, spans, visitor traversal order).

#### T40.10.02 — Block-structure parsing

- Status: done
- Estimate: L
- Depends on: T40.10.01
- Spec: FR-ENH-060
- Files: src/PowerSharp.Import.Markdown/Parsing/BlockParser.cs, src/PowerSharp.Import.Markdown/Parsing/LineReader.cs
- Done when: The first phase of the CommonMark parsing strategy (appendix "A parsing strategy") builds the block tree line by line: container continuation for block quotes and list items, lazy continuation lines, tab expansion to 4-column stops, all leaf blocks, list tightness, and link reference definitions collected for the inline phase.
- Tests: Spec examples of the block sections pass through the conformance runner of T40.10.05; tests/PowerSharp.Import.Markdown.Tests/Parsing/BlockParserTests.cs covers line ending variants (LF, CRLF, CR) and a BOM.

#### T40.10.03 — Inline parsing

- Status: done
- Estimate: L
- Depends on: T40.10.02
- Spec: FR-ENH-060
- Files: src/PowerSharp.Import.Markdown/Parsing/InlineParser.cs, src/PowerSharp.Import.Markdown/Parsing/DelimiterStack.cs, src/PowerSharp.Import.Markdown/Parsing/HtmlEntities.cs
- Done when: Inline parsing implements code spans, the delimiter-run algorithm for emphasis and strong emphasis, inline and reference links and images (full, collapsed, shortcut), autolinks, raw HTML, backslash escapes, entity and numeric character references (entity table generated from the WHATWG named-character-reference list, with its notice in `THIRD-PARTY-NOTICES.md`), and soft and hard breaks.
- Tests: Spec examples of the inline sections pass through the conformance runner of T40.10.05.

#### T40.10.04 — GFM extensions

- Status: done
- Estimate: M
- Depends on: T40.10.03
- Spec: FR-ENH-060
- Files: src/PowerSharp.Import.Markdown/Parsing/GfmTableParser.cs, src/PowerSharp.Import.Markdown/Parsing/GfmInlineExtensions.cs
- Done when: Tables (delimiter row, alignment, escaped pipes, rows with too few or too many cells), strikethrough (`~` and `~~`), task-list items and extended autolinks (www, URL and e-mail) follow the GitHub Flavored Markdown Spec.
- Tests: GFM extension examples pass through the conformance runner of T40.10.05.

#### T40.10.05 — Spec conformance runner

- Status: done
- Estimate: M
- Depends on: T40.10.04
- Spec: TR-ENH-004
- Files: tests/PowerSharp.Import.Markdown.Tests/Conformance/SpecExamples/commonmark-0.31.2.json, tests/PowerSharp.Import.Markdown.Tests/Conformance/SpecExamples/gfm-extensions.json, tests/PowerSharp.Import.Markdown.Tests/Conformance/TestHtmlRenderer.cs, tests/PowerSharp.Import.Markdown.Tests/Conformance/SpecExampleTests.cs, tests/PowerSharp.Import.Markdown.Tests/Conformance/LICENSE.md
- Done when: Every CommonMark 0.31.2 example and every GFM extension example (the test data's license and attribution recorded in `LICENSE.md`) is parsed and rendered with a test-only HTML renderer, normalized as the spec's test runner does, and compared with the expected HTML.
- Tests: tests/PowerSharp.Import.Markdown.Tests/Conformance/SpecExampleTests.cs reports every example by number; all pass.

#### T40.10.06 — Parser limits and pathological inputs

- Status: done
- Estimate: S
- Depends on: T40.10.03, S05.02
- Spec: FR-ENH-401
- Files: src/PowerSharp.Import.Markdown/MarkdownLimits.cs, tests/PowerSharp.Import.Markdown.Tests/Parsing/PathologicalInputTests.cs
- Done when: Input size (default 10 MiB), block nesting depth (default 64) and inline nesting depth are bounded with `ResourceLimitExceededException`; the pathological cases of the reference implementation's test suite (deep nesting, many unclosed brackets and emphasis delimiters, long backtick runs) parse in time linear in input size.
- Tests: tests/PowerSharp.Import.Markdown.Tests/Parsing/PathologicalInputTests.cs times each case at 10× and 100× size and asserts roughly linear growth (ratio below 20× for a 10× input increase).

### S40.11 — Markdown to deck

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S40.10, S38.08, S05.04
- Spec: FR-ENH-061..066, FR-ENH-401, FR-ENH-904
- Story: As a content author or an agent, I want to turn a Markdown document into a finished deck using a template, so that writing slides is as fast as writing a document.
- Acceptance criteria:
  1. Slides split on thematic breaks or level-1/level-2 headings, as configured.
  2. Front matter, comment directives, lists, tables, images, quotes, code and math map to the outline model and then to slides.
  3. Images load only through the resource resolver.
  4. The result includes a `BuildReport` with each outline item's source lines; parse failures report line and column.

#### T40.11.01 — Slide splitting

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-061
- Files: src/PowerSharp.Import.Markdown/Mapping/SlideSplitter.cs, src/PowerSharp.Import.Markdown/MarkdownImportOptions.cs
- Done when: `SplitOn` is `ThematicBreak`, `Heading1`, `Heading2` or `Auto` (thematic breaks when present, else level-2 headings with level-1 headings as section slides); content before the first boundary becomes the title slide.
- Tests: tests/PowerSharp.Import.Markdown.Tests/Mapping/SlideSplitterTests.cs (each mode, leading content, consecutive breaks producing no empty slide).

#### T40.11.02 — Front-matter parser

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-062
- Files: src/PowerSharp.Import.Markdown/FrontMatter/FrontMatterParser.cs
- Done when: A `---`-delimited block at the start is parsed with a minimal built-in parser supporting `key: value` lines with plain, single-quoted and double-quoted scalars, booleans and numbers for the keys `title`, `template`, `theme`, `size`, `footer` and `paginate`; unknown keys produce a warning; anchors, tags, flow collections and multiple documents are rejected with line numbers.
- Tests: tests/PowerSharp.Import.Markdown.Tests/FrontMatter/FrontMatterParserTests.cs (each key, quoting, unknown key warning, rejected constructs).

#### T40.11.03 — Mapping to DeckOutline

- Status: done
- Estimate: M
- Depends on: T40.11.01, T40.11.02
- Spec: FR-ENH-063, FR-ENH-401
- Files: src/PowerSharp.Import.Markdown/Mapping/OutlineMapper.cs, src/PowerSharp.Import.Markdown/Mapping/InlineMapper.cs
- Done when: Headings become titles, nested lists become bullets with levels, GFM tables become table content, images become picture content with alt text (sources resolved only through the caller's `IResourceResolver`; unresolved images are reported, never fetched), block quotes select the `quote` kind, fenced code becomes monospace text, and inline emphasis, strong, code and links map to the `DeckOutline` Markdown subset (which has no strikethrough: struck text stays plain); a level-1 heading that opens the document is the title slide.
- Tests: tests/PowerSharp.Import.Markdown.Tests/Mapping/OutlineMapperTests.cs with snapshot outlines for a fixture document per construct, and a test that a remote image URL without a resolver is reported.

#### T40.11.04 — Math blocks

- Status: done
- Milestone: M4
- Estimate: S
- Depends on: T40.11.03, S19.06
- Spec: FR-ENH-063
- Files: src/PowerSharp.Import.Markdown/Mapping/MathMapper.cs
- Done when: `$$…$$` blocks and `$…$` inline spans (when `EnableInlineMath` is set) convert to equations through the LaTeX converter of chapter 19; conversion errors keep the source as monospace text and add a warning with the source line.
- Tests: tests/PowerSharp.Import.Markdown.Tests/Mapping/MathMapperTests.cs (block, inline, invalid LaTeX fallback).

#### T40.11.05 — Comment directives

- Status: done
- Estimate: S
- Depends on: T40.11.03
- Spec: FR-ENH-064
- Files: src/PowerSharp.Import.Markdown/Mapping/DirectiveMapper.cs
- Done when: `<!-- notes: … -->` (multi-line allowed) becomes the slide's speaker notes and `<!-- layout: name -->` selects the named layout (unknown names warn and fall back to scoring); other HTML comments are ignored.
- Tests: tests/PowerSharp.Import.Markdown.Tests/Mapping/DirectiveMapperTests.cs.

#### T40.11.06 — Import API, BuildReport and the importMarkdown operation

- Status: done
- Estimate: M
- Depends on: T40.11.05, S38.03
- Spec: FR-ENH-066, FR-ENH-904, FR-ENH-900
- Files: src/PowerSharp.Import.Markdown/MarkdownImporter.cs, src/PowerSharp.Import.Markdown/MarkdownBuildReport.cs, src/PowerSharp.Import.Markdown/Agent/ImportMarkdownOperation.cs
- Done when: `MarkdownImporter.Import(markdown, template, options)` builds the deck with `DeckBuilder` and returns it with a `BuildReport` whose items carry their source line ranges; `importMarkdown` (`markdown`, `template`, `splitOn`) returns a new deck handle and fails with `PSA4004` with line and column on parse or limit failures.
- Tests: tests/PowerSharp.Import.Markdown.Tests/MarkdownImporterTests.cs (end-to-end deck snapshot as `DeckView` `Content`, report line ranges, `PSA4004`, determinism of two imports).

#### T40.11.07 — Syntax highlighting for fenced code

- Status: done
- Priority: P2
- Estimate: M
- Depends on: T40.11.03
- Spec: FR-ENH-063
- Files: src/PowerSharp.Import.Markdown/Highlighting/*.cs
- Done when: Team-authored lexers for C#, JSON, XML, Python, JavaScript and shell color keywords, strings, comments and numbers using theme accent colors when the fence's info string names one of them; other languages stay plain.
- Tests: tests/PowerSharp.Import.Markdown.Tests/Highlighting/HighlighterTests.cs (token classes per language, unknown language unchanged).

#### T40.11.08 — Markdown round trip

- Status: done
- Milestone: M6
- Priority: P2
- Estimate: M
- Depends on: T40.11.06, T30.20.05
- Spec: FR-ENH-065
- Files: tests/PowerSharp.Import.Markdown.Tests/RoundTrip/MarkdownRoundTripTests.cs
- Done when: Decks built from the fixture Markdown documents and exported with the Markdown exporter in `PowerSharpRoundTrip` mode re-import to decks whose `DeckView` `Content` equals the first import.
- Tests: tests/PowerSharp.Import.Markdown.Tests/RoundTrip/MarkdownRoundTripTests.cs.

### S40.12 — Document inspector

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S07.01, S07.04, S07.05, S21.03, S38.01
- Spec: FR-ENH-080, FR-ENH-081
- Story: As a compliance engineer, I want a report of hidden data, personal information, embedded and linked content and unused parts, so that I know what a deck reveals before it is shared.
- Acceptance criteria:
  1. Every category of FR-ENH-080 is detected.
  2. Each finding has a category, refs, a size or count and the sanitize option that removes it.
  3. Inspection reads no media payloads.

#### T40.12.01 — InspectionReport model and categories

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-080, FR-ENH-081
- Files: src/PowerSharp/Inspection/InspectionReport.cs, src/PowerSharp/Inspection/InspectionCategory.cs, src/PowerSharp/Inspection/InspectionFinding.cs, src/PowerSharp/Inspection/InspectionOptions.cs
- Done when: `InspectionCategory` lists every item of FR-ENH-080 plus `AiContentWithoutDisclosure` (S40.24); findings carry category, refs, part names, byte size or count, and the `SanitizeCategory` that removes them; `InspectionOptions` selects categories and thresholds.
- Tests: tests/PowerSharp.Tests/Inspection/InspectionModelTests.cs (every category maps to a sanitize category).

#### T40.12.02 — Content detectors

- Status: done
- Estimate: S
- Depends on: T40.12.01
- Spec: FR-ENH-080
- Files: src/PowerSharp/Inspection/Detectors/ContentDetectors.cs
- Done when: Comments (legacy and modern) with author counts, speaker notes with word counts, hidden slides and hidden shapes are reported with refs.
- Tests: tests/PowerSharp.Tests/Inspection/ContentDetectorTests.cs.

#### T40.12.03 — Geometry detectors

- Status: done
- Estimate: M
- Depends on: T40.12.01, S09.06, S10.05, S11.03
- Spec: FR-ENH-080
- Files: src/PowerSharp/Inspection/Detectors/GeometryDetectors.cs
- Done when: Off-slide content (effective bounds fully outside the slide), shapes covered by later opaque shapes (effective bounds contained in the union of opaque, solid-filled, unrotated shapes above them), and tiny or transparent text (effective size below 4 pt or text alpha below 10%, both configurable) are reported; partial coverage is not reported.
- Tests: tests/PowerSharp.Tests/Inspection/GeometryDetectorTests.cs (off-slide, fully covered, partly covered not reported, 2 pt text, 5% alpha text, rotated cover ignored).

#### T40.12.04 — Metadata detectors

- Status: done
- Estimate: S
- Depends on: T40.12.01
- Spec: FR-ENH-080
- Files: src/PowerSharp/Inspection/Detectors/MetadataDetectors.cs
- Done when: Personal document properties (author, last modified by, company, manager), custom properties, custom XML parts, the thumbnail part, and revision and creation IDs (`p14:creationId`, `a16:creationId`, revision info parts) are reported with counts.
- Tests: tests/PowerSharp.Tests/Inspection/MetadataDetectorTests.cs.

#### T40.12.05 — Package detectors

- Status: done
- Estimate: M
- Depends on: T40.12.01, S06.02
- Spec: FR-ENH-080
- Files: src/PowerSharp/Inspection/Detectors/PackageDetectors.cs
- Done when: Embedded files and OLE packages, external links and URLs (by relationship target mode), macros (VBA project part), recordings and timings, embedded fonts and sensitivity labels are reported with sizes taken from the package directory, without reading payload bytes.
- Tests: tests/PowerSharp.Tests/Inspection/PackageDetectorTests.cs with a byte-read counter asserting no payload reads.

#### T40.12.06 — Unused masters, layouts and media

- Status: done
- Estimate: S
- Depends on: T40.12.01
- Spec: FR-ENH-080
- Files: src/PowerSharp/Inspection/Detectors/UnusedPartsDetector.cs
- Done when: Masters with no used layout, layouts used by no slide, and media parts referenced by no element are reported with sizes; the default master and its first layout are never reported as unused.
- Tests: tests/PowerSharp.Tests/Inspection/UnusedPartsDetectorTests.cs.

#### T40.12.07 — Inspect API, the inspectDocument tool and seeded decks

- Status: done
- Estimate: M
- Depends on: T40.12.02, T40.12.03, T40.12.04, T40.12.05, T40.12.06
- Spec: FR-ENH-080, FR-ENH-081, FR-ENH-900, TR-ENH-005
- Files: src/PowerSharp/Inspection/DocumentInspector.cs, src/PowerSharp/Agent/Tools/InspectDocumentTool.cs, tests/PowerSharp.Tests/Inspection/Fixtures/SeededDeckBuilder.cs, tests/PowerSharp.Tests/Inspection/InspectorFixtureTests.cs
- Done when: `presentation.Inspect(options)` runs the selected detectors and returns findings sorted by category and ref; the read-only tool `inspectDocument` (`categories`) returns compact JSON; generated seeded decks contain every category, whose detector comes with T40.24.05, and the report matches committed snapshots.
- Tests: tests/PowerSharp.Tests/Inspection/InspectorFixtureTests.cs and tests/PowerSharp.Tests/Agent/InspectDocumentToolTests.cs.

### S40.13 — PII detection and redaction

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S40.12, S11.01
- Spec: FR-ENH-083..085, FR-ENH-901
- Story: As a compliance engineer, I want personal data found and redacted everywhere a deck stores text, without the detector ever echoing the values, so that decks can be shared and agents can work on them safely.
- Acceptance criteria:
  1. E-mail addresses, phone numbers, payment card numbers, IBANs, IP addresses and custom patterns are found in all text, including notes, comments, alt text, properties and chart data.
  2. Redaction keeps run formatting and also redacts cached copies.
  3. Findings and results returned to agents contain categories, counts and refs, never the matched values.

#### T40.13.01 — Text-source enumeration

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-083
- Files: src/PowerSharp/Privacy/TextSourceEnumerator.cs
- Done when: The enumerator yields (ref, text, offsets mapping to runs) for shape text, table cells, notes, comments, alt text and titles, hyperlink tooltips, document and custom properties, chart titles, labels and cached category and series values, and SmartArt node text.
- Tests: tests/PowerSharp.Tests/Privacy/TextSourceEnumeratorTests.cs (a deck with text in every source).

#### T40.13.02 — E-mail and IP detectors

- Status: done
- Estimate: S
- Depends on: T40.13.01
- Spec: FR-ENH-083
- Files: src/PowerSharp/Privacy/Detectors/EmailDetector.cs, src/PowerSharp/Privacy/Detectors/IpAddressDetector.cs
- Done when: E-mail addresses (practical RFC 5322 subset with IDN domains) and IPv4 and IPv6 addresses (validated by `IPAddress.TryParse` after candidate matching) are detected with UTF-16 ranges; version strings such as `1.2.3.4` inside words are not matched.
- Tests: tests/PowerSharp.Tests/Privacy/EmailIpDetectorTests.cs (positive and negative tables).

#### T40.13.03 — Phone, payment card and IBAN detectors

- Status: done
- Estimate: M
- Depends on: T40.13.01
- Spec: FR-ENH-083
- Files: src/PowerSharp/Privacy/Detectors/PhoneDetector.cs, src/PowerSharp/Privacy/Detectors/PaymentCardDetector.cs, src/PowerSharp/Privacy/Detectors/IbanDetector.cs, src/PowerSharp/Privacy/Detectors/IbanCountryLengths.cs
- Done when: Phone numbers in E.164 and the national formats of a configurable region list (default: US, GB, DE, FR, IN, JP, BR) are detected; card numbers of 13–19 digits with separators pass the Luhn check; IBANs pass the ISO 13616 mod-97 check and the team-compiled country-length table.
- Tests: tests/PowerSharp.Tests/Privacy/PhoneCardIbanDetectorTests.cs (valid and invalid examples per format, Luhn failures, wrong IBAN length).

#### T40.13.04 — Custom pattern detectors

- Status: done
- Estimate: S
- Depends on: T40.13.01
- Spec: FR-ENH-083
- Files: src/PowerSharp/Privacy/Detectors/CustomPatternDetector.cs
- Done when: Callers add named patterns that are compiled with `RegexOptions.NonBacktracking | CultureInvariant`, so matching is linear-time; patterns that the non-backtracking engine rejects fail at configuration time with the pattern name.
- Tests: tests/PowerSharp.Tests/Privacy/CustomPatternDetectorTests.cs (match, rejected construct, a catastrophic-backtracking pattern runs in linear time).

#### T40.13.05 — Redaction preserving formatting and cached copies

- Status: done
- Estimate: M
- Depends on: T40.13.02, T40.13.03, T40.13.04
- Spec: FR-ENH-084
- Files: src/PowerSharp/Privacy/Redactor.cs, src/PowerSharp/Privacy/RedactionOptions.cs
- Done when: Matches are replaced with the mask (default `█` repeated to the match length, or a fixed string) within each run so formatting is kept; SmartArt drawing parts (regenerated when the layout service is available, otherwise removed so PowerPoint regenerates them) and the thumbnail (removed) are redacted too. Chart caches and embedded workbook cells are redacted by T40.40.02 once the chart workbook exists.
- Tests: tests/PowerSharp.Tests/Privacy/RedactorTests.cs (match spanning two runs keeps both formats, SmartArt drawing removed without layout service, thumbnail removed).

#### T40.13.06 — Value-free reporting and the IPiiDetector plug-in

- Status: done
- Estimate: S
- Depends on: T40.13.05
- Spec: FR-ENH-085, FR-ENH-901
- Files: src/PowerSharp/Privacy/IPiiDetector.cs, src/PowerSharp/Privacy/PiiFindingSummary.cs
- Done when: Detection results expose category, count and refs only (the matched text is available solely through an explicit in-process `GetMatchedText` call that tools never use); `IPiiDetector` lets `PowerSharp.Ai` add model-based entity detection with the same reporting rules.
- Tests: tests/PowerSharp.Tests/Privacy/PiiReportingTests.cs serializes results to JSON and asserts no matched value appears; a fake `IPiiDetector` contributes findings.

### S40.14 — Sanitization

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S40.12, S40.13, S06.02, S21.02
- Spec: FR-ENH-082, FR-ENH-402, FR-ENH-905
- Story: As a compliance engineer or an agent, I want to remove exactly the selected categories of hidden data and get a report of every removal, so that the shared deck is clean and still valid.
- Acceptance criteria:
  1. Only selected categories are removed and every removal is reported.
  2. No dangling relationships or orphaned parts remain; the result passes the round-trip validator.
  3. `sanitizeDocument` supports dry run and is annotated destructive.

#### T40.14.01 — SanitizeOptions and SanitizeResult

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-082
- Files: src/PowerSharp/Sanitization/SanitizeOptions.cs, src/PowerSharp/Sanitization/SanitizeCategory.cs, src/PowerSharp/Sanitization/SanitizeResult.cs
- Done when: Options select categories (one per inspection category plus `PiiRedaction` with patterns and mask); results list each removal (category, refs, part names, bytes freed).
- Tests: tests/PowerSharp.Tests/Sanitization/SanitizeModelTests.cs.

#### T40.14.02 — Content removals

- Status: done
- Estimate: M
- Depends on: T40.14.01
- Spec: FR-ENH-082
- Files: src/PowerSharp/Sanitization/Removers/ContentRemovers.cs
- Done when: Comments with their authors list entries, speaker notes (notes slides removed), hidden slides, hidden shapes and off-slide content are removed through model operations that keep slide IDs of remaining slides and section membership valid.
- Tests: tests/PowerSharp.Tests/Sanitization/ContentRemoverTests.cs.

#### T40.14.03 — Metadata removals

- Status: done
- Estimate: S
- Depends on: T40.14.01
- Spec: FR-ENH-082
- Files: src/PowerSharp/Sanitization/Removers/MetadataRemovers.cs
- Done when: Personal properties are cleared, custom properties and custom XML parts removed, the thumbnail removed, and creation and revision IDs removed from elements and revision-info parts.
- Tests: tests/PowerSharp.Tests/Sanitization/MetadataRemoverTests.cs.

#### T40.14.04 — Package removals

- Status: done
- Estimate: M
- Depends on: T40.14.01
- Spec: FR-ENH-082
- Files: src/PowerSharp/Sanitization/Removers/PackageRemovers.cs
- Done when: Embedded files and OLE objects (replaced by their preview picture), external links (made internal or removed per option), macros (VBA project removed and the main part's content type switched from macro-enabled to its plain equivalent), recordings and timings, embedded fonts and unused masters, layouts and media are removed.
- Tests: tests/PowerSharp.Tests/Sanitization/PackageRemoverTests.cs (PPTM becomes PPTX content type, OLE replaced by picture, unused layout removed).

#### T40.14.05 — Referential integrity after sanitization

- Status: done
- Estimate: M
- Depends on: T40.14.02, T40.14.03, T40.14.04, S36.03
- Spec: FR-ENH-402
- Files: src/PowerSharp/Sanitization/IntegrityPass.cs
- Done when: After removals a pass drops relationships whose targets are gone, removes parts no longer reachable from the package root, updates `[Content_Types].xml`, and verifies that the saved package passes the round-trip validator; any failure is a bug that fails the sanitize call.
- Tests: tests/PowerSharp.Tests/Sanitization/IntegrityPassTests.cs runs every category on the seeded decks of T40.12.07 and validates each output with the round-trip harness.

#### T40.14.06 — Sanitize API and the sanitizeDocument operation

- Status: done
- Estimate: S
- Depends on: T40.14.05, S38.03
- Spec: FR-ENH-082, FR-ENH-900, FR-ENH-905
- Files: src/PowerSharp/Sanitization/Sanitizer.cs, src/PowerSharp/Agent/Operations/SanitizeDocumentOperation.cs
- Done when: `presentation.Sanitize(options)` runs in one transaction; `sanitizeDocument` (`categories`, `piiPatterns`, `mask`) fails with `PSA4005` for unknown categories, supports dry run (reporting what would be removed), is annotated destructive, and returns value-free results.
- Tests: tests/PowerSharp.Tests/Agent/SanitizeDocumentOperationTests.cs (valid apply, `PSA4005`, dry run leaves the deck unchanged, rollback).

#### T40.14.07 — Chart data of a sanitized deck

- Status: done
- Estimate: M
- Depends on: T40.14.06
- Spec: FR-ENH-912
- Files: src/PowerSharp/Charts/Data/ChartData.Workbooks.cs, src/PowerSharp/Sanitization/Removers/PackageRemovers.cs, src/PowerSharp/Sanitization/Removers/MetadataRemovers.cs
- Done when: `ChartData.RemoveWorkbook()` and `sanitizeDocument` with embedded objects or external links remove the embedded workbook or the external link of a chart; the chart keeps its cached values and looks the same; the saved package has neither the workbook nor the link nor the name of another workbook in a formula; the result says that the chart can no longer be edited through a workbook.
- Tests: tests/PowerSharp.Tests/Sanitization/ChartWorkbookRemovalTests.cs searches every part of the saved package.

### S40.15 — Brand kit model, JSON and derivation

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S08.01, S08.02, S07.02, S04.04
- Spec: FR-ENH-100, FR-ENH-101, FR-ENH-104
- Story: As a brand manager, I want a brand kit that captures allowed fonts, colors, sizes, grid, logos and title positions, derived from our template and stored as JSON, so that every deck can be checked against it.
- Acceptance criteria:
  1. `BrandKit` holds every element of FR-ENH-100 with a ΔE2000 tolerance (default 3.0).
  2. `DeriveBrandKit` builds a kit from a template's theme, layouts and master logos.
  3. Kits serialize to and from JSON with a published schema.

#### T40.15.01 — BrandKit model

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-100
- Files: src/PowerSharp/Brand/BrandKit.cs, src/PowerSharp/Brand/LogoRule.cs, src/PowerSharp/Brand/TitleRule.cs
- Done when: `BrandKit` holds allowed font families, palette (theme slots and extra colors) with ΔE2000 tolerance, minimum font size, grid spacing with snap tolerance, logo rules (image SHA-256, allowed positions and size ranges per layout) and title rules (bounds per layout name with tolerance), validated on construction.
- Tests: tests/PowerSharp.Tests/Brand/BrandKitTests.cs.

#### T40.15.02 — Brand-kit JSON and schema

- Status: done
- Estimate: S
- Depends on: T40.15.01, S38.10
- Spec: FR-ENH-104
- Files: src/PowerSharp/Brand/BrandKitJson.cs, src/PowerSharp/Agent/Schemas/BrandKitSchema.cs
- Done when: Kits serialize with source-generated contracts (colors as hex or theme slot names, lengths in points), the schema is published through S38.10, and invalid JSON reports the JSON Pointer of the first error.
- Tests: tests/PowerSharp.Tests/Brand/BrandKitJsonTests.cs (round trip, schema validity, error pointer).

#### T40.15.03 — Deriving a kit from a template

- Status: done
- Estimate: M
- Depends on: T40.15.01
- Spec: FR-ENH-101
- Files: src/PowerSharp/Brand/BrandKitDeriver.cs
- Done when: `DeriveBrandKit` takes the theme's major and minor fonts as allowed fonts, the twelve theme colors as the palette, the smallest default body size of the layouts as the minimum font size, a grid from the greatest common spacing of layout placeholder edges (rounded to 1 pt, at least 4 pt), pictures on masters and layouts as logo rules, and title placeholder bounds per layout as title rules.
- Tests: tests/PowerSharp.Tests/Brand/BrandKitDeriverTests.cs (snapshot of kits derived from three generated templates).

#### T40.15.04 — The deriveBrandKit tool

- Status: done
- Estimate: S
- Depends on: T40.15.02, T40.15.03, S38.03
- Spec: FR-ENH-903, FR-ENH-900
- Files: src/PowerSharp/Agent/Tools/DeriveBrandKitTool.cs
- Done when: The read-only tool `deriveBrandKit` (`template` handle) returns the kit JSON; invalid handles return `PSA4010`.
- Tests: tests/PowerSharp.Tests/Agent/DeriveBrandKitToolTests.cs.

### S40.16 — Brand lint and auto-fix

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S40.15, S38.04, S10.05, S11.03
- Spec: FR-ENH-102, FR-ENH-103, FR-ENH-910, TR-ENH-009
- Story: As a brand manager or an agent, I want brand violations reported with measured values and fixed automatically where the fix is mechanical, so that decks stay on brand without manual review.
- Acceptance criteria:
  1. PSL4001–PSL4005 report violations with refs, measured values and suggested operations, and run only when a kit is supplied.
  2. `checkBrandKit` accepts a kit or derives one from a template.
  3. `applyBrandKit` fixes fonts, colors, grid positions and titles and reports each change.

#### T40.16.01 — Font and palette rules (PSL4001, PSL4002)

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-102, FR-ENH-910
- Files: src/PowerSharp/Brand/Lint/FontFamilyRule.cs, src/PowerSharp/Brand/Lint/PaletteRule.cs
- Done when: PSL4001 reports runs whose effective font family is not allowed (latin, east Asian and complex-script slots checked separately); PSL4002 reports effective fill, line and text colors whose nearest palette ΔE2000 exceeds the tolerance, with the measured ΔE and the nearest color; both suggest `applyBrandKit` scoped to the refs.
- Tests: tests/PowerSharp.Tests/Brand/Lint/FontPaletteRuleTests.cs (positive and negative fixtures, theme-slot colors never flagged).

#### T40.16.02 — Logo, grid and title rules (PSL4003–PSL4005)

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-102, FR-ENH-910
- Files: src/PowerSharp/Brand/Lint/LogoRule.cs, src/PowerSharp/Brand/Lint/GridRule.cs, src/PowerSharp/Brand/Lint/TitlePositionRule.cs
- Done when: PSL4003 reports slides whose required logo (by image hash, including inherited master and layout pictures) is missing or outside allowed bounds; PSL4004 reports top-level shapes whose edges are off the grid by more than the tolerance (offset in points); PSL4005 reports title bounds differing from the kit's rule for the layout.
- Tests: tests/PowerSharp.Tests/Brand/Lint/LogoGridTitleRuleTests.cs.

#### T40.16.03 — The checkBrandKit tool

- Status: done
- Estimate: S
- Depends on: T40.16.01, T40.16.02, S38.03
- Spec: FR-ENH-102, FR-ENH-900, FR-ENH-906
- Files: src/PowerSharp/Agent/Tools/CheckBrandKitTool.cs
- Done when: The read-only tool `checkBrandKit` (`kit` JSON or `fromTemplate` handle, `format`) runs PSL4001–PSL4005 and returns findings as JSON or SARIF; an invalid kit fails with `PSA4006` and the JSON Pointer.
- Tests: tests/PowerSharp.Tests/Agent/CheckBrandKitToolTests.cs (valid kit, derived kit, `PSA4006`, SARIF format).

#### T40.16.04 — Auto-fix for fonts and colors

- Status: done
- Milestone: M4
- Priority: P2
- Estimate: M
- Depends on: T40.16.01
- Spec: FR-ENH-103
- Files: src/PowerSharp/Brand/Fix/FontFixer.cs, src/PowerSharp/Brand/Fix/ColorSnapper.cs
- Done when: Disallowed fonts are replaced with the allowed font of the same role (theme major for headings, minor for body); colors within tolerance snap to the nearest palette color (written as a theme-slot reference when the palette entry is a theme slot), and colors beyond tolerance are reported, not changed (spec 40 §6 palette snapping).
- Tests: tests/PowerSharp.Tests/Brand/Fix/FontColorFixTests.cs (applying the fix clears PSL4001 and PSL4002 on the fixtures).

#### T40.16.05 — Auto-fix for grid and titles and the applyBrandKit operation

- Status: done
- Milestone: M4
- Priority: P2
- Estimate: M
- Depends on: T40.16.02, T40.16.04
- Spec: FR-ENH-103, FR-ENH-900, FR-ENH-905
- Files: src/PowerSharp/Brand/Fix/GridSnapper.cs, src/PowerSharp/Brand/Fix/TitleRepositioner.cs, src/PowerSharp/Agent/Operations/ApplyBrandKitOperation.cs
- Done when: Shape edges within the snap tolerance move to the grid (keeping size where both edges snap consistently), titles move to the kit's bounds, and `applyBrandKit` (`kit` or `fromTemplate`, optional target refs) applies all fixes in one transaction, reporting each change, with dry run and destructive annotation.
- Tests: tests/PowerSharp.Tests/Agent/ApplyBrandKitOperationTests.cs (valid apply clears PSL4004 and PSL4005, dry run, rollback, `PSA4006`).

#### T40.16.06 — Brand fixtures

- Status: done
- Estimate: M
- Depends on: T40.16.03, T40.15.03
- Spec: TR-ENH-009
- Files: tests/PowerSharp.Tests/Brand/BrandFixtureTests.cs, tests/PowerSharp.Tests/Brand/Fixtures/BrandDeckBuilder.cs
- Done when: Generated decks give positive and negative cases for every brand rule; kits are derived from three generated templates and compared with snapshots; for each finding with a suggested operation, applying it clears the finding (once T40.16.05 exists the test covers `applyBrandKit`).
- Tests: tests/PowerSharp.Tests/Brand/BrandFixtureTests.cs.

### S40.17 — Slide-size change: scale, fit and stretch

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S07.13, S38.03
- Spec: FR-ENH-120
- Story: As a deck converter or an agent, I want to resize slides with scale, fit or stretch behaviour through one API and one operation, so that 4:3 decks become 16:9 decks the way I choose.
- Acceptance criteria:
  1. `Scale`, `Fit` and `Stretch` work on slides, layouts and masters; `Scale` and `Fit` reuse the chapter 07 scaling (maximize and ensure-fit).
  2. `Stretch` scales horizontally and vertically by different factors and scales text by the smaller factor.
  3. `resizeSlides` applies any mode atomically with dry run.

#### T40.17.01 — Resize modes facade

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-120
- Files: src/PowerSharp/Slides/SlideResizeMode.cs, src/PowerSharp/Slides/SlideResizer.cs
- Done when: `presentation.ResizeSlides(size, SlideResizeMode)` maps `Scale` to chapter 07's maximize scaling, `Fit` to ensure-fit scaling and delegates to the slide-size changer of S07.13; `Stretch` and `Reflow` dispatch to their implementations (`Reflow` to S40.18).
- Tests: tests/PowerSharp.Tests/Slides/SlideResizerTests.cs (each mode reaches the expected implementation; `Scale` and `Fit` equal the chapter 07 results).

#### T40.17.02 — Stretch mode

- Status: done
- Estimate: M
- Depends on: T40.17.01, S09.02, S11.01
- Spec: FR-ENH-120
- Files: src/PowerSharp/Slides/StretchResizer.cs
- Done when: Top-level shape offsets and extents on slides, layouts and masters scale by sx and sy independently (groups keep child coordinates and scale their own frame), font sizes, line widths and effect lengths scale by min(sx, sy) with chapter 07's rounding, table column widths scale by sx and row heights by sy, and picture crops are unchanged.
- Tests: tests/PowerSharp.Tests/Slides/SlideResizerTests.cs (4:3 to 16:9 exact transforms, line widths and effects).

#### T40.17.03 — The resizeSlides operation

- Status: done
- Estimate: S
- Depends on: T40.17.02
- Spec: FR-ENH-120, FR-ENH-900, FR-ENH-905
- Files: src/PowerSharp/Agent/Operations/ResizeSlidesOperation.cs
- Done when: `resizeSlides` (`size` as width and height lengths or a preset name, `mode` `scale`/`fit`/`stretch`/`reflow`) validates ranges, applies in one transaction, supports dry run, is annotated destructive, and returns changed refs; `reflow` is refused with `PSA3806` until T40.18.04.
- Tests: tests/PowerSharp.Tests/Agent/ResizeSlidesOperationTests.cs (each mode, invalid size `PSA3806`, dry run, rollback).

#### T40.17.04 — Resize fixtures

- Status: done
- Estimate: S
- Depends on: T40.17.03
- Spec: FR-ENH-120
- Files: tests/PowerSharp.Tests/Slides/ResizeFixtureTests.cs, tests/PowerSharp.Tests/Slides/Snapshots/
- Done when: Generated decks with text, tables, groups, pictures and connectors are resized in each mode and compared as `DeckView` `Layout` snapshots; outputs pass the round-trip validator. `reflow` gets its fixture with T40.18.04.
- Tests: tests/PowerSharp.Tests/Slides/ResizeFixtureTests.cs.

### S40.18 — Slide-size reflow and preview

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S40.17, S12.05, S24.01, S38.05
- Spec: FR-ENH-121, FR-ENH-122, RR-ENH-002, TR-ENH-016
- Story: As a deck converter or an agent, I want content re-laid out for a new slide size instead of scaled, and a preview before applying it, so that converted decks look designed rather than stretched.
- Acceptance criteria:
  1. Placeholders follow the resized layouts' placeholders; other shapes keep their position relative to the nearest edge; text re-flows with autofit.
  2. Shapes that cannot be placed are reported with `PSA4007`.
  3. `previewReflow` renders the proposed result without changing the deck.

#### T40.18.01 — Layout and placeholder re-anchoring

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-121
- Files: src/PowerSharp.Rendering/Reflow/LayoutReflower.cs
- Done when: Masters and layouts are resized by anchoring each placeholder to its nearest slide edges (distances to the nearest horizontal and vertical edges kept, sizes scaled proportionally only along the changed axis), and slide placeholders with inherited geometry follow their resized layout placeholders, while placeholders with their own geometry are mapped the same way.
- Tests: tests/PowerSharp.Rendering.Tests/Reflow/LayoutReflowerTests.cs (4:3 to 16:9 for title, content, two-content and picture layouts).

#### T40.18.02 — Non-placeholder shapes

- Status: done
- Estimate: M
- Depends on: T40.18.01
- Spec: FR-ENH-121
- Files: src/PowerSharp.Rendering/Reflow/ShapeReflower.cs
- Done when: Non-placeholder top-level shapes keep their distance to the nearest horizontal and vertical edges, groups move as units, connectors re-attach to their moved shapes, and pictures keep their aspect ratio.
- Tests: tests/PowerSharp.Rendering.Tests/Reflow/ShapeReflowerTests.cs.

#### T40.18.03 — Text re-flow and unplaced-shape report

- Status: done
- Estimate: M
- Depends on: T40.18.02
- Spec: FR-ENH-121
- Files: src/PowerSharp.Rendering/Reflow/ReflowPass.cs, src/PowerSharp.Rendering/Reflow/ReflowReport.cs
- Done when: After moving shapes, text bodies re-flow through the layout engine with normal autofit, and shapes that end up outside the slide or overlapping a placeholder by more than 10% of their area are reported in `ReflowReport` and as `PSA4007` warnings.
- Tests: tests/PowerSharp.Rendering.Tests/Reflow/ReflowPassTests.cs (overflowing text autofits, a shape forced off-slide is reported).

#### T40.18.04 — The previewReflow tool and reflow mode of resizeSlides

- Status: done
- Estimate: S
- Depends on: T40.18.03, T40.17.03
- Spec: FR-ENH-122, RR-ENH-002, FR-ENH-903
- Files: src/PowerSharp.Rendering/Agent/PreviewReflowTool.cs, src/PowerSharp/Agent/Operations/ResizeSlidesOperation.cs
- Done when: `previewReflow` (`size`, `mode`, `slides`) applies the resize to a clone, renders the requested slides through the normal scene pipeline as vision images with marks on moved shapes, and leaves the deck unchanged; `resizeSlides` accepts `reflow`, uses the same pass and reports `PSA4007` warnings for unplaced shapes.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/PreviewReflowToolTests.cs (deck version unchanged, marks on moved shapes).

#### T40.18.05 — Reflow visual fixtures

- Status: done
- Estimate: S
- Depends on: T40.18.04, S36.04
- Spec: TR-ENH-016
- Files: tests/PowerSharp.Rendering.Tests/Visual/Reflow/ReflowVisualTests.cs, tests/PowerSharp.Rendering.Tests/Visual/Reflow/Expected/
- Done when: Six fixture decks reflowed from 4:3 to 16:9 and back are compared with committed expected renders through the visual harness.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Reflow/ReflowVisualTests.cs.

### S40.19 — XLIFF 2.1 export and import

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S11.01, S11.02, S38.01, S06.02
- Spec: FR-ENH-140, FR-ENH-141, FR-ENH-144, FR-ENH-145, FR-ENH-404, FR-ENH-407, TR-ENH-008
- Story: As a localization manager, I want to send deck text to translation tools as XLIFF 2.1 and bring translations back with formatting intact, so that decks are translated with professional tools instead of copy and paste.
- Acceptance criteria:
  1. Export writes valid XLIFF 2.1 with stable unit IDs, inline codes for formatting, fields and breaks, and optional groups for notes, comments, alt text and chart text.
  2. Import maps translations back by unit ID, restores runs and language tags, and reports missing, extra or malformed units.
  3. DTDs and external entities are rejected; unit counts and inline nesting are bounded.

#### T40.19.01 — Segmentation and stable unit IDs

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-140, FR-ENH-145
- Files: src/PowerSharp/Localization/Xliff/XliffSegmenter.cs, src/PowerSharp/Localization/Xliff/XliffOptions.cs
- Done when: Units are created per paragraph (or per shape when `Granularity = Shape`) with IDs derived from slide ID, shape ID and paragraph index (`s257-sh4-p1`, table cells `s257-sh9-r0c2-p0`), so an unchanged deck yields the same IDs; notes, comments, alt text and chart text form optional `group` elements; empty and whitespace-only paragraphs are skipped.
- Tests: tests/PowerSharp.Tests/Localization/XliffSegmenterTests.cs (ID stability across two exports and after editing another slide, each granularity, optional groups).

#### T40.19.02 — Inline codes for runs, fields and breaks

- Status: done
- Estimate: M
- Depends on: T40.19.01
- Spec: FR-ENH-140
- Files: src/PowerSharp/Localization/Xliff/InlineCodeMapper.cs
- Done when: Runs whose formatting differs from the paragraph's first run become `<pc>` spans with `id` and a `dataRefStart` pointing to `originalData` that stores the run properties; fields (slide number, date) and line breaks become `<ph>` codes with `canDelete="no"`; hyperlinks become `<pc>` with the target in `originalData`.
- Tests: tests/PowerSharp.Tests/Localization/InlineCodeMapperTests.cs (bold span, nested span, field, line break, hyperlink).

#### T40.19.03 — XLIFF writer

- Status: done
- Estimate: S
- Depends on: T40.19.02
- Spec: FR-ENH-140
- Files: src/PowerSharp/Localization/Xliff/XliffWriter.cs
- Done when: `ExportXliff(stream, options)` writes `xliff` with `version="2.1"`, the core namespace, `srcLang` from the deck's dominant language tag (or the option) and optional `trgLang`, one `file` per deck, deterministic attribute order, UTF-8 without BOM.
- Tests: tests/PowerSharp.Tests/Localization/XliffWriterTests.cs (snapshot of a fixture deck's XLIFF; two exports byte-identical).

#### T40.19.04 — XLIFF reader with safe settings and limits

- Status: done
- Estimate: M
- Depends on: T40.19.03, S05.02
- Spec: FR-ENH-404, FR-ENH-407
- Files: src/PowerSharp/Localization/Xliff/XliffReader.cs, src/PowerSharp/Localization/Xliff/XliffLimits.cs
- Done when: The reader uses the safe XML reader factory (DTD processing prohibited, no resolver), rejects documents containing a DTD or external entity with `PSA4008`, bounds unit count (default 200,000) and inline-code nesting depth (default 32), and parses `source`, `target` and inline codes into an in-memory unit list.
- Tests: tests/PowerSharp.Tests/Localization/XliffReaderTests.cs (valid file, DTD rejected, external entity rejected, nesting limit, unit limit).

#### T40.19.05 — Mapping translations back

- Status: done
- Estimate: M
- Depends on: T40.19.04
- Spec: FR-ENH-141
- Files: src/PowerSharp/Localization/Xliff/XliffImporter.cs, src/PowerSharp/Localization/Xliff/XliffImportResult.cs
- Done when: `ImportXliff(stream, options)` matches units by ID, rebuilds runs from targets and inline codes (formatting restored from `originalData`), sets the language tag of changed runs to `trgLang`, sets right-to-left paragraph direction when the target language is RTL and `SetRtlDirection` is on, and reports missing targets, units not in the deck, and malformed or reordered codes as `PSA4008` entries without changing those paragraphs.
- Tests: tests/PowerSharp.Tests/Localization/XliffImporterTests.cs (round trip with pseudo targets, reordered `pc` spans, missing target, extra unit, deleted `ph` that may not be deleted).

#### T40.19.06 — XLIFF operations and schema validation

- Status: todo
- Estimate: S
- Depends on: T40.19.05, S38.03, S36.05
- Spec: FR-ENH-900, FR-ENH-905, TR-ENH-008
- Files: src/PowerSharp/Agent/Operations/ImportXliffOperation.cs, src/PowerSharp/Agent/Tools/ExportXliffTool.cs, tests/PowerSharp.Conformance/Localization/XliffSchemaTests.cs
- Done when: The read-only tool `exportXliff` (`language`, `granularity`) returns the XLIFF document; `importXliff` (`xliff`) applies translations in one transaction with dry run and destructive annotation and fails with `PSA4008` for malformed input; exported files from the fixture decks validate against the XLIFF 2.1 core schema through the S36.05 harness.
- Tests: tests/PowerSharp.Tests/Agent/XliffOperationTests.cs and tests/PowerSharp.Conformance/Localization/XliffSchemaTests.cs.

### S40.20 — Pseudo-localization and localization lint

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S40.19, S38.04, S12.05
- Spec: FR-ENH-142, FR-ENH-911
- Story: As a localization manager or an agent, I want to find layout risks before translation by pseudo-localizing a copy and linting it, so that translated decks do not overflow.
- Acceptance criteria:
  1. Pseudo-localization expands text by the configured factor with accented look-alikes and brackets, keeping fields and placeholders intact.
  2. PSL4010 reports overflow per shape on a pseudo-localized copy without changing the deck.
  3. PSL4011 reports manual line breaks inside sentences.

#### T40.20.01 — Pseudo-localization transform

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-142
- Files: src/PowerSharp/Localization/PseudoLocalizer.cs
- Done when: Per spec 40 §6, ASCII letters map to accented look-alikes, text is padded with `~` to the expansion factor (default 1.4, computed per run), wrapped in `[` `]` per paragraph, and fields, binding tokens and placeholders (`{{…}}`, `{0}`) are kept unchanged.
- Tests: tests/PowerSharp.Tests/Localization/PseudoLocalizerTests.cs (expansion length, mapping table, tokens untouched, deterministic output).

#### T40.20.02 — PSL4010 pseudo-localized overflow

- Status: done
- Estimate: M
- Depends on: T40.20.01, S38.12
- Spec: FR-ENH-142, FR-ENH-911
- Files: src/PowerSharp.Rendering/Localization/PseudoLocalizedOverflowRule.cs
- Done when: The rule pseudo-localizes a clone, lays it out with the same engine as the PSL3820 overflow rule, and reports each shape that would overflow with the amount in points and lines, refs into the original deck and `suggestedOps` (`setAutofit` normal, then `formatText` with a smaller size); the original deck's version is unchanged.
- Tests: tests/PowerSharp.Rendering.Tests/Localization/PseudoLocalizedOverflowRuleTests.cs (tight text box flagged, roomy one not, deck unchanged).

#### T40.20.03 — PSL4011 manual line breaks inside sentences

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-911
- Files: src/PowerSharp/Localization/ManualBreakRule.cs
- Done when: The rule reports line breaks (`a:br` and vertical tab) and paragraph breaks where the text before does not end with sentence-final punctuation and the text after starts with a lowercase letter or continues the sentence, with the ref and offset; bullet lists and titles of one line are not flagged.
- Tests: tests/PowerSharp.Tests/Localization/ManualBreakRuleTests.cs (positive and negative fixtures in English, German and French).

#### T40.20.04 — The pseudoLocalize operation

- Status: done
- Estimate: S
- Depends on: T40.20.01, S38.03
- Spec: FR-ENH-142, FR-ENH-900
- Files: src/PowerSharp/Agent/Operations/PseudoLocalizeOperation.cs
- Done when: `pseudoLocalize` (`factor`, `targets`, `asNewDeck`, default true) returns a pseudo-localized new deck as a `NewDeckResult` that leaves the version of the input deck unchanged, or changes the targets in place with dry run, and validates the factor range (1.0–3.0).
- Tests: tests/PowerSharp.Tests/Agent/PseudoLocalizeOperationTests.cs (new deck, in place, factor out of range `PSA3806`, dry run).

### S40.21 — RTL mirroring

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S09.02, S09.11, S13.01, S16.02
- Spec: FR-ENH-143, RR-ENH-002, TR-ENH-016
- Story: As a localization manager, I want slide geometry mirrored for right-to-left languages while logos and pictures stay readable, so that Arabic and Hebrew decks read naturally.
- Acceptance criteria:
  1. Positions, flips, connector routes, table column order and chart category axes mirror; pictures and logos keep their orientation unless flagged.
  2. Paragraph direction and alignment switch to RTL.
  3. `mirrorForRtl` can be previewed before it is applied.

#### T40.21.01 — Geometry mirroring

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-143
- Files: src/PowerSharp/Localization/Rtl/GeometryMirror.cs
- Done when: Top-level shapes move to x' = slideWidth − x − width; shapes whose geometry is directional (arrows, chevrons, callouts with pointers, freeforms) toggle `flipH`; pictures and shapes listed in `KeepUnmirrored` (default: pictures, logos from the brand kit) keep orientation; groups mirror their children within the group frame; connectors swap and re-route their end points.
- Tests: tests/PowerSharp.Tests/Localization/Rtl/GeometryMirrorTests.cs (positions, arrow flip, picture unchanged, group, connector).

#### T40.21.02 — Text direction and alignment

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-143
- Files: src/PowerSharp/Localization/Rtl/TextMirror.cs
- Done when: Paragraphs get right-to-left direction, left and right alignment swap (justified and centered unchanged), and bullet indents mirror; text in table cells follows the same rules.
- Tests: tests/PowerSharp.Tests/Localization/Rtl/TextMirrorTests.cs.

#### T40.21.03 — Tables and charts

- Status: done
- Estimate: M
- Depends on: T40.21.01
- Spec: FR-ENH-143
- Files: src/PowerSharp/Localization/Rtl/TableChartMirror.cs
- Done when: Table column order reverses (grid columns, cells and merges) or the table's right-to-left flag is set when `UseTableRtlFlag`; charts with a category axis reverse its orientation and move the value axis to the other side; pie, doughnut and radar charts are unchanged.
- Tests: tests/PowerSharp.Tests/Localization/Rtl/TableChartMirrorTests.cs (merged cells after reversal, bar and line charts, pie unchanged).

#### T40.21.04 — The mirrorForRtl operation and preview

- Status: done
- Estimate: S
- Depends on: T40.21.02, T40.21.03, S38.03, S38.05
- Spec: FR-ENH-143, RR-ENH-002, FR-ENH-900, FR-ENH-905
- Files: src/PowerSharp/Agent/Operations/MirrorForRtlOperation.cs
- Done when: `mirrorForRtl` (`targetLanguage`, `keepUnmirrored` refs, `slides`) applies all mirroring in one transaction, supports dry run (a preview through vision renders of a clone), is annotated destructive and returns changed refs.
- Tests: tests/PowerSharp.Tests/Agent/MirrorForRtlOperationTests.cs (apply, dry run leaves deck unchanged, keep-unmirrored ref honoured).

#### T40.21.05 — RTL visual fixtures

- Status: done
- Estimate: S
- Depends on: T40.21.04, S36.04
- Spec: TR-ENH-016
- Files: tests/PowerSharp.Rendering.Tests/Visual/Rtl/RtlMirrorVisualTests.cs, tests/PowerSharp.Rendering.Tests/Visual/Rtl/Expected/
- Done when: Five fixture decks with diagrams, tables, charts and pictures are mirrored and compared with committed expected renders.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Rtl/RtlMirrorVisualTests.cs.

### S40.22 — C2PA manifest creation and signing

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: T01.01.01
- Spec: FR-ENH-160, FR-ENH-166, FR-ENH-167, FR-ENH-403, TR-ENH-007
- Story: As a publisher of generated content, I want C2PA manifests created and signed with my own credentials, so that recipients can verify where exported content came from and how it was made.
- Acceptance criteria:
  1. Claims and assertions (actions, digital source type, ingredients, hash bindings) are built and encoded per C2PA 2.2 or later.
  2. Signatures are COSE_Sign1 through a caller-supplied signer; PowerSharp never sees, stores or logs private keys.
  3. Outputs verify with the C2PA reference tooling in CI.

#### T40.22.01 — JUMBF boxes

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-160
- Files: src/PowerSharp.Provenance/Jumbf/JumbfBox.cs, src/PowerSharp.Provenance/Jumbf/JumbfWriter.cs, src/PowerSharp.Provenance/Jumbf/JumbfReader.cs
- Done when: Superboxes, description boxes (type UUID, label, toggles) and content boxes (CBOR, JSON, embedded file) per ISO/IEC 19566-5 are written and read with big-endian lengths, extended lengths and bounds checks on every length.
- Tests: tests/PowerSharp.Provenance.Tests/Jumbf/JumbfTests.cs (round trip, nested superboxes, truncated input rejected).

#### T40.22.02 — CBOR encoding

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-160
- Files: src/PowerSharp.Provenance/Cbor/CborCodec.cs
- Done when: Claims and assertions encode with `System.Formats.Cbor` in canonical (deterministic) mode per RFC 8949 §4.2 (decision D-016; if the owner declines it, this task implements the same API as a minimal in-house CBOR writer and reader); decoding is bounded in depth and size.
- Tests: tests/PowerSharp.Provenance.Tests/Cbor/CborCodecTests.cs (deterministic map ordering, round trip, depth limit).

#### T40.22.03 — Manifest model: claims and assertions

- Status: done
- Estimate: M
- Depends on: T40.22.01, T40.22.02
- Spec: FR-ENH-160
- Files: src/PowerSharp.Provenance/Manifest/ProvenanceManifest.cs, src/PowerSharp.Provenance/Manifest/Claim.cs, src/PowerSharp.Provenance/Manifest/Assertions.cs, src/PowerSharp.Provenance/Manifest/ManifestStoreWriter.cs
- Done when: Claims (claim generator `PowerSharp/<version>`, instance ID derived deterministically from content hash and options, assertion references with hashes) and assertions (`c2pa.actions` with `c2pa.created` and `c2pa.edited` and their `digitalSourceType`, ingredients with their own manifests, `stds.schema-org.CreativeWork` author when supplied) are assembled into a manifest store in JUMBF.
- Tests: tests/PowerSharp.Provenance.Tests/Manifest/ManifestTests.cs (structure snapshot, deterministic bytes with a fixed `TimeProvider` and signer).

#### T40.22.04 — COSE signing through IProvenanceSigner

- Status: done
- Estimate: M
- Depends on: T40.22.03
- Spec: FR-ENH-166, FR-ENH-403
- Files: src/PowerSharp.Provenance/Signing/IProvenanceSigner.cs, src/PowerSharp.Provenance/Signing/CoseSign1.cs, src/PowerSharp.Provenance/Signing/X509ProvenanceSigner.cs
- Done when: The claim is signed as COSE_Sign1 (RFC 9052) with protected headers `alg` and `x5chain`; `IProvenanceSigner` exposes the certificate chain, the algorithm (ES256, ES384, ES512, PS256, PS384, PS512) and `Sign(ReadOnlySpan<byte>)`; `X509ProvenanceSigner` wraps a caller's `X509Certificate2` with a private key without copying or exporting it; no API accepts raw key bytes.
- Tests: tests/PowerSharp.Provenance.Tests/Signing/CoseSign1Tests.cs (signatures verify with the public key for each algorithm; an API-surface test finds no parameter of key-byte types).

#### T40.22.05 — Hard binding and timestamps

- Status: review (sigTst2 payload and final pad to check against the C2PA reference tool in T40.22.06)
- Estimate: M
- Depends on: T40.22.04
- Spec: FR-ENH-167
- Files: src/PowerSharp.Provenance/Binding/DataHashBinding.cs, src/PowerSharp.Provenance/Signing/ITimestampClient.cs
- Done when: A `c2pa.hash.data` assertion hashes the output bytes with SHA-256, excluding the byte range reserved for the manifest (two-pass write: reserve, hash, sign, fill); a caller-supplied `ITimestampClient` adds an RFC 3161 timestamp to the signature when configured; without one, no network access occurs.
- Tests: tests/PowerSharp.Provenance.Tests/Binding/DataHashBindingTests.cs (exclusion range correct, tampering one byte outside the range breaks verification).

#### T40.22.06 — Reference-tool verification in CI

- Status: todo
- Estimate: S
- Depends on: T40.23.01, T40.23.03
- Spec: TR-ENH-007
- Files: .github/workflows/nightly.yml, tests/PowerSharp.Conformance/Provenance/C2paToolTests.cs
- Done when: A nightly job installs a pinned release of the C2PA reference command-line tool, verifies the JPEG, PNG and sidecar outputs produced with a test certificate chain, and fails on any validation error.
- Tests: tests/PowerSharp.Conformance/Provenance/C2paToolTests.cs produces the outputs; the CI job verifies them (link recorded).

### S40.23 — Manifest embedding in outputs and PPTX

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: T40.22.04
- Spec: FR-ENH-161, FR-ENH-162, SR-ENH-001, SR-ENH-004
- Story: As a publisher, I want manifests embedded in the JPEG, PNG and PDF files PowerSharp exports, as sidecars for anything else, and stored in decks, so that provenance travels with the content.
- Acceptance criteria:
  1. JPEG (APP11 JUMBF), PNG (`caBX`) and PDF outputs embed manifests per C2PA; any output can get a `.c2pa` sidecar.
  2. PPTX stores the manifest store in the documented custom part and preserves it on round-trip; PowerPoint opens such files unchanged.
  3. `addProvenance` signs and attaches manifests through a configured credential.

#### T40.23.01 — JPEG and PNG embedding

- Status: done
- Estimate: M
- Depends on: S25.07
- Spec: FR-ENH-161
- Files: src/PowerSharp.Provenance/Embedding/JpegEmbedder.cs, src/PowerSharp.Provenance/Embedding/PngEmbedder.cs
- Done when: JPEG outputs carry the manifest store in APP11 segments (split across segments with JUMBF continuation when larger than 64 KiB) after the JFIF/EXIF segments; PNG outputs carry a `caBX` chunk before the first `IDAT`; the hard binding excludes exactly the embedded bytes.
- Tests: tests/PowerSharp.Provenance.Tests/Embedding/RasterEmbeddingTests.cs (segment splitting, chunk position, images still decode).

#### T40.23.02 — PDF embedding

- Status: review (code and tests are there; veraPDF has to validate PDF/A with a manifest)
- Estimate: M
- Depends on: T40.23.01, S27.14
- Spec: FR-ENH-161
- Files: src/PowerSharp.Conversion/ContentCredentials/PdfProvenance.cs, src/PowerSharp.Conversion/ContentCredentials/PdfProvenanceExtension.cs
- Done when: Through the PDF export extension hook of E27, the manifest store is added as an embedded file associated with the document (`AF`, `AFRelationship` per C2PA's PDF embedding), and the hard binding covers the PDF bytes excluding the reserved manifest range.
- Tests: tests/PowerSharp.Provenance.Tests/Embedding/PdfEmbeddingTests.cs (associated file present, PDF/A-4 profile still valid with the embedded file).

#### T40.23.03 — Sidecar manifests

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-161
- Files: src/PowerSharp.Provenance/Embedding/SidecarWriter.cs
- Done when: Any exported output can get a `<name>.c2pa` sidecar containing the manifest store with a hard binding over the whole output file.
- Tests: tests/PowerSharp.Provenance.Tests/Embedding/SidecarTests.cs.

#### T40.23.04 — PPTX provenance part

- Status: review (code and tests are there; PowerPoint has to open a signed deck. T40.23.06 moves the manifest to the place that the standard defines)
- Priority: P2
- Estimate: M
- Depends on: S21.02, S21.03
- Spec: FR-ENH-162, SR-ENH-001, SR-ENH-004
- Files: src/PowerSharp.Provenance/Pptx/ProvenancePart.cs, src/PowerSharp/Formats/Pptx/CustomParts/PowerSharpPartTypes.cs
- Done when: The manifest store is written to `/powersharp/provenance/manifest.c2pa` with content type `application/vnd.powersharp.c2pa+cbor` and a package-root relationship of type `http://schemas.powersharp.dev/2026/relationships/provenance` (decision D-014), preserved by the PPTX reader and writer, and decks without it open normally.
- Tests: tests/PowerSharp.Provenance.Tests/Pptx/ProvenancePartTests.cs (write, reload, round-trip preservation, deck without the part); a manual PowerPoint open check is recorded.

#### T40.23.05 — The addProvenance operation

- Status: done
- Estimate: S
- Depends on: T40.23.04, S38.03
- Spec: FR-ENH-900, FR-ENH-160
- Files: src/PowerSharp.Provenance/Agent/AddProvenanceOperation.cs, src/PowerSharp.Provenance/Agent/ProvenanceCredentials.cs, src/PowerSharp.Provenance/Agent/DeckSealer.cs, src/PowerSharp.Conversion/ContentCredentials/SealedOutput.cs
- Done when: `addProvenance` (`assertions`, `credential` handle registered by the host) attaches a signed manifest to the deck part and to subsequent exports; without a configured credential it fails with `PSA4009`; credentials are referenced by handle and never serialized; `PowerSharpTools.Create` wraps it as the other tools of T40.35.04.
- Tests: tests/PowerSharp.Provenance.Tests/Agent/AddProvenanceOperationTests.cs (valid apply with a test signer, `PSA4009`, dry run).

#### T40.23.06 — Manifests of PPTX where the standard puts them

- Status: todo
- Estimate: M
- Depends on: T40.23.04
- Spec: FR-ENH-162, FR-ENH-164
- Files: src/PowerSharp.Provenance/Pptx/ProvenancePart.cs, src/PowerSharp/Formats/Pptx/CustomParts/PowerSharpPartTypes.cs
- Done when: The manifest of a deck is written as C2PA defines it for ZIP-based formats (appendix A.6 of the newest edition: the entry `META-INF/content_credential.c2pa`, stored and not encrypted, bound by the hash of the collection), read and kept from there on a round trip, and still read from the custom part that earlier builds wrote. PowerPoint has to open such a deck without a repair; if it does not, the custom part stays the default and D-014 says so.
- Tests: tests/PowerSharp.Provenance.Tests/Pptx/ZipManifestTests.cs (writes, reads, changed and added entries), and a file for the PowerPoint check.

### S40.24 — Provenance verification and AI-disclosure marking

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: T40.22.04, T38.02.05, T38.02.08
- Spec: FR-ENH-163..165, FR-ENH-408, FR-ENH-908, FR-ENH-914, RR-ENH-003
- Story: As a compliance engineer, I want AI-generated content marked as such, manifests in imported images verified, and decks checked for missing disclosure, so that PowerSharp users can meet transparency obligations such as EU AI Act Article 50.
- Acceptance criteria:
  1. Images and slides produced or edited by `PowerSharp.Ai` carry IPTC digital source type metadata and an AI-generation record, and optionally visible disclosure text.
  2. Manifests in imported images are read and verified with bounded parsing; results appear in `DeckView` `Full` and inspection.
  3. PSL4020 reports AI-generated content without disclosure when a policy enables it.

#### T40.24.01 — Reading and verifying manifests in imported images

- Status: done
- Priority: P2
- Estimate: M
- Depends on: none
- Spec: FR-ENH-164, FR-ENH-408
- Files: src/PowerSharp.Provenance/Verification/ManifestReader.cs, src/PowerSharp.Provenance/Verification/ProvenanceVerifier.cs, src/PowerSharp.Provenance/Verification/VerificationResult.cs
- Done when: Manifests are extracted from JPEG APP11, PNG `caBX` and sidecars with bounded JUMBF nesting, CBOR depth and size (default 16 MiB); signatures verify against the `x5chain` with trust anchors supplied by the caller; the hard binding is checked; every malformed input yields an `Invalid` result with a reason, never an exception.
- Tests: tests/PowerSharp.Provenance.Tests/Verification/VerifierTests.cs (valid, tampered bytes, untrusted chain, truncated manifest, oversize manifest).

#### T40.24.02 — readProvenance and DeckView provenance summary

- Status: done
- Estimate: S
- Depends on: T40.24.01
- Spec: FR-ENH-164, FR-ENH-908, FR-ENH-900
- Files: src/PowerSharp.Provenance/Agent/ReadProvenanceTool.cs, src/PowerSharp.Provenance/Agent/ProvenanceDeckViewContributor.cs
- Done when: The read-only tool `readProvenance` returns the deck manifest and per-image verification results; `DeckView` `Full` includes a `provenance` summary (manifest present, validation state, AI-generated markers) through the view-contributor hook of S38.02.
- Tests: tests/PowerSharp.Provenance.Tests/Agent/ReadProvenanceToolTests.cs and a `DeckView` snapshot with a provenance summary.

#### T40.24.03 — AI-generation records

- Status: done
- Estimate: M
- Depends on: S14.01, T39.15.02
- Spec: FR-ENH-163
- Files: src/PowerSharp/Provenance/AiContentMarking.cs, src/PowerSharp/Provenance/DigitalSourceTypeWriter.cs, src/PowerSharp.Ai/Disclosure/ProvenanceDisclosureHook.cs
- Done when: `AiContentMarking.Mark(presentation, changeSet)` records, for each generated or edited image, slide and shape, the IPTC digital source type in image XMP (`trainedAlgorithmicMedia` for generated images, `compositeWithTrainedAlgorithmicMedia` for edits) and an AI-generation record (model ID and feature from the change set, time from `TimeProvider`, refs) in the deck's provenance data, without changing image pixels; `ProvenanceDisclosureHook` is the default implementation of E39's `IAiDisclosureHook` and calls it inside the feature's transaction.
- Tests: tests/PowerSharp.Tests/Provenance/AiContentMarkingTests.cs (XMP written for PNG and JPEG, records listed, pixels unchanged) and tests/PowerSharp.Ai.Tests/Disclosure/ProvenanceDisclosureHookTests.cs (hook marks every ref of a fake change set).

#### T40.24.04 — Visible disclosure text

- Status: done
- Estimate: S
- Depends on: T40.24.03
- Spec: FR-ENH-163, RR-ENH-003
- Files: src/PowerSharp/Provenance/DisclosureOptions.cs, src/PowerSharp/Provenance/DisclosureStamper.cs
- Done when: With `DisclosureOptions` enabled, slides containing AI-generated content get a text shape (default "Contains AI-generated content", bottom-right inside the slide, 8 pt, theme text color at 70% opacity, marked as an artifact for accessibility) that renders through the normal pipeline; the text and placement are configurable and the shape is identifiable for later removal.
- Tests: tests/PowerSharp.Tests/Provenance/DisclosureStamperTests.cs (shape properties, idempotent re-stamping); a visual fixture in tests/PowerSharp.Rendering.Tests/Visual/Provenance/.

#### T40.24.05 — PSL4020 and the inspection category

- Status: done
- Estimate: S
- Depends on: T40.24.03, S40.12, S38.04
- Spec: FR-ENH-165, FR-ENH-914
- Files: src/PowerSharp/Provenance/AiDisclosureRule.cs, src/PowerSharp/Inspection/Detectors/AiContentDetector.cs
- Done when: PSL4020 is off by default and, when a disclosure policy is set in `LintOptions`, reports slides with AI-generated content but no disclosure (visible text or manifest, as the policy requires) with a suggested operation that adds the disclosure; inspection reports the `AiContentWithoutDisclosure` category.
- Tests: tests/PowerSharp.Tests/Provenance/AiDisclosureRuleTests.cs (off by default, positive and negative fixtures, suggested fix clears the finding).

### S40.25 — SARIF 2.1.0 reports

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S38.04, S38.10
- Spec: FR-ENH-180..185, TR-ENH-006
- Story: As a CI pipeline owner, I want lint, inspection, security and conformance findings as SARIF, so that they show up in code-scanning dashboards and pull-request annotations like any other analyzer.
- Acceptance criteria:
  1. SARIF output validates against the SARIF 2.1.0 schema and is byte-identical for identical inputs.
  2. Rules carry metadata and help links from the code catalog; locations use element refs and part names.
  3. Suggested fixes appear as SARIF fixes; the CLI writes SARIF for lint, inspect, scan and validate.

#### T40.25.01 — Common finding abstraction

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-180
- Files: src/PowerSharp/Reporting/Finding.cs, src/PowerSharp/Reporting/FindingAdapters.cs
- Done when: `Finding` (rule ID, level, message, refs, part names, measured properties, suggested operations) has adapters from lint findings (E38), inspection findings, macro findings, diagnostics and conformance results, so one writer serves all of them. The adapter of the security findings comes with their type (T40.26.01).
- Tests: tests/PowerSharp.Tests/Reporting/FindingAdapterTests.cs.

#### T40.25.02 — SARIF writer: log, run, driver and rules

- Status: done
- Estimate: M
- Depends on: T40.25.01
- Spec: FR-ENH-180, FR-ENH-181, FR-ENH-183
- Files: src/PowerSharp/Reporting/Sarif/SarifWriter.cs, src/PowerSharp/Reporting/Sarif/SarifJsonContext.cs
- Done when: `findings.WriteSarif(stream, options)` writes `version` 2.1.0 and `$schema`, one run with `tool.driver` (name `PowerSharp`, version, `informationUri`, rules that produced results with `shortDescription`, `fullDescription`, `helpUri` and `defaultConfiguration.level` from the code catalog), with deterministic property order and results sorted by rule ID then location.
- Tests: tests/PowerSharp.Tests/Reporting/SarifWriterTests.cs (snapshot; two writes byte-identical).

#### T40.25.03 — Results and locations

- Status: done
- Estimate: M
- Depends on: T40.25.02
- Spec: FR-ENH-180, FR-ENH-184
- Files: src/PowerSharp/Reporting/Sarif/SarifLocations.cs
- Done when: Each result has `ruleId`, `level`, `message.text`, logical locations with the canonical ref as `fullyQualifiedName` and `kind` (`slide`, `shape`, `text`, `cell`, `chart`, `comment`), and a physical location with the part name relative to the `originalUriBaseIds` entry `DECK`; measured values go into the result's property bag.
- Tests: tests/PowerSharp.Tests/Reporting/SarifLocationTests.cs.

#### T40.25.04 — Fixes for suggested operations

- Status: done
- Priority: P2
- Estimate: S
- Depends on: T40.25.03
- Spec: FR-ENH-185
- Files: src/PowerSharp/Reporting/Sarif/SarifFixes.cs
- Done when: Findings with suggested operations produce `fixes` with a description and a property bag `powersharp.operations` holding the operation JSON, which applies unchanged through `Apply`.
- Tests: tests/PowerSharp.Tests/Reporting/SarifFixTests.cs (round trip of the operations from SARIF into `Apply`).

#### T40.25.05 — SARIF schema validation and determinism tests

- Status: todo
- Estimate: S
- Depends on: T40.25.03, S36.05
- Spec: FR-ENH-181, TR-ENH-006
- Files: tests/PowerSharp.Conformance/Reporting/SarifSchemaTests.cs
- Done when: SARIF output for lint, inspection and security fixtures validates against the official SARIF 2.1.0 JSON schema through the S36.05 harness in CI.
- Tests: tests/PowerSharp.Conformance/Reporting/SarifSchemaTests.cs.

#### T40.25.06 — CLI SARIF options

- Status: done
- Milestone: M6
- Estimate: S
- Depends on: T40.25.03, T34.10.04
- Spec: FR-ENH-182
- Files: src/PowerSharp.Cli/Commands/SarifOutput.cs, src/PowerSharp.Cli/Commands/LintCommand.cs
- Done when: `lint`, `inspect` and `validate` accept `--sarif <path>` and write SARIF in addition to their console output; the exit code reflects the highest level found (`error` → 1). `validate` writes one run for each input, and an input that could not be checked has `invocations` with `executionSuccessful: false`.
- Tests: tests/PowerSharp.Cli.Tests/Commands/SarifOptionTests.cs.

#### T40.25.07 — The scan command

- Status: done
- Milestone: M6
- Estimate: S
- Depends on: T40.25.06
- Spec: FR-ENH-182
- Files: src/PowerSharp.Cli/Commands/ScanCommand.cs
- Done when: `powersharp scan <input>` writes the security report of the deck as text or `--json`, accepts `--sarif <path>` like `lint`, `inspect` and `validate`, and returns 1 when a finding has the level `error`.
- Tests: tests/PowerSharp.Cli.Tests/Commands/ScanCommandTests.cs (a clean deck, a deck with findings, each format, exit codes).

### S40.26 — Security scanning

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S33.01, S06.02, S15.07, S15.09
- Spec: FR-ENH-200..203, FR-ENH-912, TR-ENH-010
- Story: As a security engineer, I want decks scanned statically for macros, executable payloads, active content and deceptive links, so that risky files are caught before anyone opens them in Office.
- Acceptance criteria:
  1. Every check of FR-ENH-200 is implemented without executing code, accessing the network or activating OLE objects.
  2. Each finding maps to a PSL4030–PSL4034 rule (or an inspection category) with a severity and a sanitize option.
  3. Seeded decks are flagged; benign look-alikes are not.

#### T40.26.01 — Scan API, report model and static-only guarantees

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-200, FR-ENH-201
- Files: src/PowerSharp/SecurityScanning/SecurityScanner.cs, src/PowerSharp/SecurityScanning/SecurityFinding.cs, src/PowerSharp/SecurityScanning/ScanOptions.cs, tests/PowerSharp.Architecture.Tests/SecurityScannerIsolationTests.cs
- Done when: `presentation.ScanSecurity(options)` runs the selected checks and returns findings with rule ID, severity, refs, part names and the sanitize category; `FindingAdapters` turns a security finding into a `Finding` (T40.25.01); an architecture test proves the scanning namespace references no process, networking, reflection-loading or COM APIs.
- Tests: tests/PowerSharp.Tests/SecurityScanning/ScannerTests.cs and the architecture test.

#### T40.26.02 — VBA checks

- Status: done
- Estimate: M
- Depends on: T40.26.01, S33.08
- Spec: FR-ENH-200, FR-ENH-203
- Files: src/PowerSharp/SecurityScanning/Checks/VbaChecks.cs
- Done when: From the static VBA report of chapter 33, auto-run entry points (`Auto_Open`, `AutoOpen`, `Auto_Close`, event handlers that run on open) yield PSL4030, and risky API patterns (`Shell`, `CreateObject("WScript.Shell")`, `URLDownloadToFile`, `Declare` statements, `CallByName`, `Environ`) are listed with module and line without the source text.
- Tests: tests/PowerSharp.Tests/SecurityScanning/VbaCheckTests.cs (fixture projects with and without auto-run).

#### T40.26.03 — OLE package inspection

- Status: done
- Estimate: M
- Depends on: T40.26.01, T32.12.02
- Spec: FR-ENH-200, FR-ENH-203
- Files: src/PowerSharp/SecurityScanning/Checks/OlePackageChecks.cs
- Done when: Embedded OLE packages (`Ole10Native` streams in CFB objects and package parts) are read up to their first 64 KiB to get the embedded file name and leading bytes; executables (PE `MZ`, ELF, Mach-O magic numbers) and scripts by extension (`.js`, `.jse`, `.vbs`, `.vbe`, `.wsf`, `.ps1`, `.bat`, `.cmd`, `.hta`, `.lnk`, `.scr`, `.msi`) yield PSL4031.
- Tests: tests/PowerSharp.Tests/SecurityScanning/OlePackageCheckTests.cs (each signature and extension, a renamed executable caught by signature, a benign PDF package not flagged).

#### T40.26.04 — ActiveX and external-link checks

- Status: done
- Estimate: S
- Depends on: T40.26.01
- Spec: FR-ENH-200
- Files: src/PowerSharp/SecurityScanning/Checks/ActiveContentChecks.cs
- Done when: ActiveX controls are listed with class IDs; external relationship targets (linked pictures, OLE links, media, hyperlinks) are listed with their schemes, and non-HTTPS schemes yield PSL4032.
- Tests: tests/PowerSharp.Tests/SecurityScanning/ActiveContentCheckTests.cs.

#### T40.26.05 — Hyperlink checks

- Status: done
- Estimate: S
- Depends on: T40.26.04
- Spec: FR-ENH-200
- Files: src/PowerSharp/SecurityScanning/Checks/HyperlinkChecks.cs
- Done when: `javascript:`, `vbscript:` and `file:` targets (case-insensitive, after trimming and percent-decoding) yield PSL4033; link text that looks like a URL or domain whose host (IDN-normalized with `IdnMapping`) differs from the target's host yields PSL4034.
- Tests: tests/PowerSharp.Tests/SecurityScanning/HyperlinkCheckTests.cs (obfuscated schemes, punycode look-alike domain, matching domains not flagged).

#### T40.26.06 — Embedded-font licensing and malformed or oversized parts

- Status: done
- Estimate: S
- Depends on: T40.26.01
- Spec: FR-ENH-200
- Files: src/PowerSharp/SecurityScanning/Checks/PackageHealthChecks.cs
- Done when: Embedded fonts with OS/2 `fsType` restricted-license embedding are reported; parts larger than the configured limit and parts whose reader reported repair or corruption diagnostics during load are reported with the diagnostic codes.
- Tests: tests/PowerSharp.Tests/SecurityScanning/PackageHealthCheckTests.cs.

#### T40.26.07 — Security lint rules and sanitize mapping

- Status: done
- Estimate: S
- Depends on: T40.26.02, T40.26.03, T40.26.05, S38.04
- Spec: FR-ENH-202, FR-ENH-912
- Files: src/PowerSharp/SecurityScanning/SecurityLintRules.cs
- Done when: PSL4030–PSL4034 are registered with the lint engine with their severities; each finding suggests `sanitizeDocument` with the matching category (`macros`, `oleExecutables`, `externalLinks`, `unsafeLinks`), and messages never contain script source or payload bytes.
- Tests: tests/PowerSharp.Tests/SecurityScanning/SecurityLintRuleTests.cs (each rule, suggested fix clears the finding, message content check).

#### T40.26.08 — The scanSecurity tool and seeded fixtures

- Status: done
- Estimate: M
- Depends on: T40.26.06, T40.26.07
- Spec: FR-ENH-900, FR-ENH-906, TR-ENH-010
- Files: src/PowerSharp/Agent/Tools/ScanSecurityTool.cs, tests/PowerSharp.Tests/SecurityScanning/Fixtures/SecurityDeckBuilder.cs, tests/PowerSharp.Tests/SecurityScanning/SecurityFixtureTests.cs
- Done when: The read-only tool `scanSecurity` (`categories`, `format`) returns JSON or SARIF; generated seeded decks cover every PSL4030–PSL4034 case and benign look-alikes (a macro-free PPTM, an HTTPS link with matching text, a renamed text file in an OLE package) that are not flagged.
- Tests: tests/PowerSharp.Tests/SecurityScanning/SecurityFixtureTests.cs and tests/PowerSharp.Tests/Agent/ScanSecurityToolTests.cs.

### S40.27 — Accessibility conformance report

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S38.04
- Spec: FR-ENH-220, FR-ENH-903, FR-ENH-906
- Story: As a compliance engineer, I want a per-criterion accessibility report against WCAG 2.2 and EN 301 549, so that I can document conformance for the European Accessibility Act and procurement.
- Acceptance criteria:
  1. Every relevant WCAG 2.2 success criterion and EN 301 549 clause gets pass, fail, not applicable or needs review.
  2. Each failure links to its lint findings and refs.
  3. The report is available as JSON, Markdown and SARIF and through the `checkAccessibility` tool.

#### T40.27.01 — Criterion catalog and rule mapping

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-220
- Files: src/PowerSharp/Accessibility/criteria.json, src/PowerSharp/Accessibility/CriterionCatalog.cs
- Done when: A team-authored catalog lists the WCAG 2.2 success criteria applicable to presentations and the matching EN 301 549 clause-10 (non-web documents) clauses, each mapped to the PSL rules that test it (for example 1.1.1 ← PSL3810, 1.3.1 ← PSL3812, 1.3.2 ← PSL3811, 1.4.3 ← PSL3823, 2.4.2 ← PSL3801, 2.4.4 ← PSL3813, 3.1.2 ← PSL3814) or marked `manual` when no automatic rule exists.
- Tests: tests/PowerSharp.Tests/Accessibility/CriterionCatalogTests.cs (every referenced rule exists in the code catalog; every criterion has a status rule).

#### T40.27.02 — Report generation

- Status: done
- Estimate: M
- Depends on: T40.27.01, S38.12
- Spec: FR-ENH-220
- Files: src/PowerSharp/Accessibility/AccessibilityReport.cs, src/PowerSharp/Accessibility/AccessibilityReporter.cs
- Done when: The reporter runs the mapped rules (layout rules when `PowerSharp.Rendering` services are supplied, otherwise those criteria are `needsReview`) and sets `fail` when any finding exists, `notApplicable` when the deck has no element the criterion applies to, `needsReview` for manual criteria, and `pass` otherwise.
- Tests: tests/PowerSharp.Tests/Accessibility/AccessibilityReporterTests.cs (fixture decks for each status).

#### T40.27.03 — Report formats

- Status: done
- Estimate: S
- Depends on: T40.27.02, T40.25.02, T40.25.03
- Spec: FR-ENH-220, FR-ENH-906
- Files: src/PowerSharp/Accessibility/AccessibilityReportWriters.cs
- Done when: Reports write as JSON (schema published), Markdown (a table per standard) and SARIF (via S40.25, with the criterion in each result's property bag).
- Tests: tests/PowerSharp.Tests/Accessibility/ReportWriterTests.cs (snapshots of each format).

#### T40.27.04 — The checkAccessibility tool

- Status: done
- Estimate: S
- Depends on: T40.27.03, S38.03
- Spec: FR-ENH-903, FR-ENH-900
- Files: src/PowerSharp/Agent/Tools/CheckAccessibilityTool.cs
- Done when: The read-only tool `checkAccessibility` (`standard` `wcag22` or `en301549`, `format`) returns the report.
- Tests: tests/PowerSharp.Tests/Agent/CheckAccessibilityToolTests.cs.

### S40.28 — Accessibility remediation operations

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S40.27, S38.03, S09.10, S13.01, S04.04
- Spec: FR-ENH-221..224, TR-ENH-011
- Story: As an author or an agent, I want mechanical accessibility problems fixed by operations (reading order, table headers, contrast, decorative marking), so that most decks become accessible without manual work.
- Acceptance criteria:
  1. `fixReadingOrder` computes a visual order and reorders the shape tree, reporting changes and anything it could not reorder.
  2. `fixTableHeaders` sets header rows on tables whose first row is visually distinct.
  3. `fixContrast` proposes and optionally applies the nearest theme or palette color meeting AA.
  4. `fixAltText` marks obviously decorative elements and reports the rest for `PowerSharp.Ai`.

#### T40.28.01 — Visual reading-order algorithm

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-221
- Files: src/PowerSharp/Accessibility/ReadingOrder.cs
- Done when: Per spec 40 §6, shapes cluster into rows by vertical overlap of at least 50% of the smaller height, rows order top-down, shapes within a row by x (reversed when the slide's dominant language is RTL), with the title placeholder first, and all other shapes by their place; groups order recursively.
- Tests: tests/PowerSharp.Tests/Accessibility/ReadingOrderTests.cs (two-column slide, RTL slide, title not first in z-order, nested group).

#### T40.28.02 — The fixReadingOrder operation

- Status: done
- Estimate: S
- Depends on: T40.28.01
- Spec: FR-ENH-221, FR-ENH-900
- Files: src/PowerSharp/Agent/Operations/FixReadingOrderOperation.cs
- Done when: `fixReadingOrder` (targets or whole deck) moves shapes in the shape tree to the computed order except where that would change the stacking of overlapping shapes, which are reported instead; the result lists moved and skipped refs and clears PSL3811 where all moves applied.
- Tests: tests/PowerSharp.Tests/Agent/FixReadingOrderOperationTests.cs (non-overlapping reorder, overlapping shapes skipped, dry run, rollback).

#### T40.28.03 — The fixTableHeaders operation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-222, FR-ENH-900
- Files: src/PowerSharp/Agent/Operations/FixTableHeadersOperation.cs, src/PowerSharp/Accessibility/HeaderRowDetector.cs
- Done when: A first row is visually distinct when its effective fill, bold state or font size differs from the body rows'; such tables get the header-row flag set; other tables are reported.
- Tests: tests/PowerSharp.Tests/Agent/FixTableHeadersOperationTests.cs (styled header detected, uniform table reported, flag clears PSL3812).

#### T40.28.04 — The fixContrast operation

- Status: done
- Estimate: M
- Depends on: S24.01, S38.12
- Spec: FR-ENH-223, FR-ENH-900
- Files: src/PowerSharp.Rendering/Accessibility/ContrastFixer.cs (the measurement, behind `IContrastProposer`), and the operation in src/PowerSharp with its neighbours
- Done when: For each PSL3823 finding, the effective background under the text (solid fill, gradient sampled at the text bounds, or a render sample for pictures) is computed, the nearest theme slot or palette color meeting 4.5:1 (3:1 for large text) is chosen with the contrast and CIEDE2000 helpers of chapter 04, and `fixContrast` (`targets`, `apply`) returns the proposal and applies it when requested.
- Tests: tests/PowerSharp.Rendering.Tests/Accessibility/ContrastFixerTests.cs (solid, gradient and picture backgrounds; applied fix clears PSL3823).

#### T40.28.05 — The fixAltText operation without AI

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-224, FR-ENH-900
- Files: src/PowerSharp/Agent/Operations/FixAltTextOperation.cs, src/PowerSharp/Accessibility/DecorativeClassifier.cs
- Done when: Lines, connectors, shapes without text or picture fill covering less than 2% of the slide, and full-slide background shapes behind all content are marked decorative; everything else without alt text is reported for `GenerateAltTextAsync` of chapter 39.
- Tests: tests/PowerSharp.Tests/Agent/FixAltTextOperationTests.cs (decorative cases, pictures reported, PSL3810 cleared for marked elements).

#### T40.28.06 — Remediation fixtures

- Status: done
- Estimate: S
- Depends on: T40.28.02, T40.28.03, T40.28.04, T40.28.05
- Spec: TR-ENH-011
- Files: tests/PowerSharp.Tests/Accessibility/RemediationFixtureTests.cs, tests/PowerSharp.Tests/Accessibility/Fixtures/AccessibilityDeckBuilder.cs
- Done when: Generated decks cover reading order, table headers, contrast and decorative marking; after each operation the expected results (shape order, flags, colors, decorative marks) are asserted and the accessibility report changes from `fail` to `pass` for the targeted criteria.
- Tests: tests/PowerSharp.Tests/Accessibility/RemediationFixtureTests.cs.

### S40.29 — Template source generator

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: T02.06.03, S07.02
- Spec: FR-ENH-240..242, TR-ENH-012
- Story: As a document-generation developer, I want typed C# classes generated from my template's layouts and placeholders at build time, so that template changes become compile errors instead of runtime surprises.
- Acceptance criteria:
  1. `.potx`/`.pptx` files declared as `AdditionalFiles` produce one class per layout with typed placeholder properties.
  2. Generated code is NativeAOT compatible and uses no reflection.
  3. A mismatch between generated types and the template at run time throws an exception naming the layout and placeholder.

#### T40.29.01 — Generator project and incremental pipeline

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-240
- Files: src/PowerSharp.Generators/TemplateGenerator.cs, src/PowerSharp.Generators/TemplateFileProvider.cs, src/PowerSharp.Generators/buildTransitive/PowerSharp.Generators.props
- Done when: An `IIncrementalGenerator` (targeting `netstandard2.0`) selects `AdditionalFiles` with metadata `PowerSharpTemplate="true"`, reads their bytes, and caches results by content hash so unchanged templates do not regenerate; the props file makes the metadata available in project files.
- Tests: tests/PowerSharp.Generators.Tests/IncrementalTests.cs (second run with an unchanged template reports cached steps through the Roslyn incremental-step tracking API).

#### T40.29.02 — Minimal layout reader in the generator

- Status: done
- Estimate: M
- Depends on: T40.29.01
- Spec: FR-ENH-240
- Files: src/PowerSharp.Generators/Reading/TemplateReader.cs, src/PowerSharp.Generators/Reading/LayoutInfo.cs
- Done when: Using `System.IO.Compression` and `XmlReader` with DTD processing prohibited, the reader follows the presentation's relationships to masters and layouts and extracts layout names and types and each placeholder's type, index and name, with bounded entry count and size; unreadable files produce a diagnostic instead of an exception.
- Tests: tests/PowerSharp.Generators.Tests/TemplateReaderTests.cs (generated sample templates, a corrupt file, a file with a DTD).

#### T40.29.03 — Code emission

- Status: done
- Estimate: M
- Depends on: T40.29.02
- Spec: FR-ENH-240, FR-ENH-241
- Files: src/PowerSharp.Generators/Emit/LayoutClassEmitter.cs, src/PowerSharp.Generators/Emit/IdentifierSanitizer.cs
- Done when: Each layout becomes a sealed class with an `AddSlide(Presentation)` method and one property per placeholder typed by role (text, picture, table, chart, other), with identifiers sanitized to valid C# names and de-duplicated; generated code uses only public PowerSharp APIs and contains no reflection.
- Tests: tests/PowerSharp.Generators.Tests/EmitterSnapshotTests.cs (generated source snapshots for three templates, names with spaces, digits and keywords).

#### T40.29.04 — Runtime template check

- Status: done
- Estimate: S
- Depends on: T40.29.03
- Spec: FR-ENH-242
- Files: src/PowerSharp/Templates/TemplateMismatchException.cs, src/PowerSharp.Generators/Emit/RuntimeCheckEmitter.cs
- Done when: Generated `AddSlide` finds the layout by name and type and each placeholder by type and index, and throws `TemplateMismatchException` naming the layout and the missing or changed placeholder when the template at run time differs.
- Tests: tests/PowerSharp.Generators.Tests/RuntimeCheckTests.cs (renamed layout, removed placeholder).

#### T40.29.05 — Generator diagnostics

- Status: done
- Estimate: S
- Depends on: T40.29.02
- Spec: FR-ENH-240
- Files: src/PowerSharp.Generators/Diagnostics/GeneratorDiagnostics.cs
- Done when: Diagnostics `PS4020` (template unreadable), `PS4021` (duplicate layout names after sanitizing), `PS4022` (placeholder name collision), `PS4023` (template larger than the limit) and `PS4024` (no layouts found) are reported with the file path.
- Tests: tests/PowerSharp.Generators.Tests/DiagnosticTests.cs (one fixture per diagnostic).

#### T40.29.06 — Snapshot and compile-and-run tests

- Status: done
- Estimate: M
- Depends on: T40.29.04, T40.29.05
- Spec: TR-ENH-012, FR-ENH-241
- Files: tests/PowerSharp.Generators.Tests/CompileAndRunTests.cs, samples/PowerSharp.Samples.TypedTemplate/
- Done when: A sample project with a template as an additional file compiles with the generator, publishes with NativeAOT without warnings, and creates a deck through the generated classes whose `DeckView` matches a snapshot.
- Tests: tests/PowerSharp.Generators.Tests/CompileAndRunTests.cs.

### S40.30 — Operation log, replay and audit

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S38.03, S38.06
- Spec: FR-ENH-260..263, SR-ENH-002, TR-ENH-013
- Story: As an auditor or an agent developer, I want every applied operation batch recorded with who did it and when, exportable and replayable, so that agent edits are auditable and reproducible.
- Acceptance criteria:
  1. With `EnableOperationLog`, each applied batch is recorded with timestamp, actor, versions and operations.
  2. Logs export and import as JSON Lines with a published schema.
  3. Replay re-applies a log at the matching version and fails with `PSA4001` otherwise unless rebase is allowed.

#### T40.30.01 — Recording hook and log entries

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-260
- Files: src/PowerSharp/OperationLog/OperationLogEntry.cs, src/PowerSharp/OperationLog/OperationLogRecorder.cs, src/PowerSharp/OperationLog/OperationLogOptions.cs
- Done when: When `EnableOperationLog` is set in `CreateOptions` or `LoadOptions`, the operations engine reports each applied batch (not dry runs or rejected batches) to the recorder, which stores timestamp from `TimeProvider`, caller-supplied actor, versions before and after, and the operations as JSON; typed API calls routed through the engine are logged the same way; `Presentation.OperationLog` exposes the entries.
- Tests: tests/PowerSharp.Tests/OperationLog/RecorderTests.cs (applied, rejected and dry-run batches, fixed `TimeProvider`, actor).

#### T40.30.02 — JSON Lines export and import

- Status: done
- Estimate: S
- Depends on: T40.30.01, S38.10
- Spec: FR-ENH-261
- Files: src/PowerSharp/OperationLog/OperationLogJsonl.cs, schemas/agent/operation-log-entry.schema.json
- Done when: Logs write one entry per line with source-generated contracts and read back to equal entries; the entry schema is published; malformed lines are reported with line numbers.
- Tests: tests/PowerSharp.Tests/OperationLog/JsonlTests.cs (round trip, malformed line, schema validity).

#### T40.30.03 — Replay with version checks and rebase

- Status: done
- Estimate: M
- Depends on: T40.30.02
- Spec: FR-ENH-262
- Files: src/PowerSharp/OperationLog/OperationLogReplayer.cs, src/PowerSharp/OperationLog/ReplayOptions.cs
- Done when: `Replay(log, options)` applies entries in order, requiring each entry's version-before to match the deck (`PSA4001` with the expected and found versions otherwise); with `AllowRebase`, entries apply through their guards (`expectText`, `expectValue`) regardless of version, and the result lists applied and conflicting entries.
- Tests: tests/PowerSharp.Tests/OperationLog/ReplayTests.cs (exact replay produces byte-identical saved output, version mismatch, rebase with one conflicting entry).

#### T40.30.04 — Log operations

- Status: done
- Estimate: S
- Depends on: T40.30.03
- Spec: FR-ENH-900, FR-ENH-905
- Files: src/PowerSharp/Agent/Tools/ExportOperationLogTool.cs, src/PowerSharp/Agent/Operations/ReplayOperationLogOperation.cs
- Done when: The read-only tool `exportOperationLog` (`range` of versions) returns JSON Lines; `replayOperationLog` (`log`, `allowRebase`) replays with dry run and destructive annotation.
- Tests: tests/PowerSharp.Tests/Agent/OperationLogToolTests.cs (export range, replay, `PSA4001`, dry run).

#### T40.30.05 — Embedded operation-log part

- Status: done
- Milestone: M4
- Priority: P2
- Estimate: S
- Depends on: T40.30.02, S21.02, S21.03
- Spec: FR-ENH-263, SR-ENH-002, SR-ENH-004
- Files: src/PowerSharp/OperationLog/EmbeddedOperationLogPart.cs
- Done when: With `EmbedOperationLog`, saving writes `/powersharp/oplog/log.jsonl` (`application/x-ndjson`) with a package-root relationship of type `http://schemas.powersharp.dev/2026/relationships/oplog`; loading restores the log; decks without the part are unaffected.
- Tests: tests/PowerSharp.Tests/OperationLog/EmbeddedLogTests.cs (save, reload, round-trip preservation).

#### T40.30.06 — Operation-log test suite

- Status: done
- Estimate: S
- Depends on: T40.30.04
- Spec: TR-ENH-013
- Files: tests/PowerSharp.Tests/OperationLog/OperationLogSuiteTests.cs
- Done when: Generated sessions of 50 random valid operations are logged, exported, imported and replayed onto the original deck with byte-identical saved output; version-mismatch and rebase cases and schema validation of every exported line are covered.
- Tests: tests/PowerSharp.Tests/OperationLog/OperationLogSuiteTests.cs.

#### T40.30.07 — Embedded log in inspection, sanitizing and redaction

- Status: done
- Milestone: M4
- Estimate: S
- Depends on: T40.30.05
- Spec: FR-ENH-263, FR-ENH-080, FR-ENH-082, FR-ENH-084
- Files: src/PowerSharp/Inspection/Detectors/PackageDetectors.cs, src/PowerSharp/Privacy/Redactor.cs
- Done when: `Inspect` reports an embedded operation log with its size, `Sanitize` removes it with a category of its own or that of the metadata, a redaction leaves neither the old texts nor the names of actors in it, and this holds for the log in memory that the next save would embed as well.
- Tests: tests/PowerSharp.Tests/Privacy/OperationLogPrivacyTests.cs (a deck whose log has an e-mail address that no slide shows any more; after each function no part of the saved package contains it).

### S40.31 — Rehearsal estimates and speaker aids

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S20.02, S20.03, S07.11
- Spec: FR-ENH-280, FR-ENH-281, TR-ENH-017
- Story: As a presenter, I want an estimate of how long each slide takes and feedback on my notes, so that I can fit my talk into its slot before rehearsing.
- Acceptance criteria:
  1. Per-slide time combines notes word count at a configurable rate, animation and transition durations, and media lengths.
  2. Notes readability metrics are reported as info findings.

#### T40.31.01 — Speaking-time model

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-280
- Files: src/PowerSharp/Rehearsal/SpeakingTimeModel.cs, src/PowerSharp/Rehearsal/RehearsalOptions.cs
- Done when: Speaking time is notes words ÷ words per minute (default 130); for CJK text the word count is the number of CJK code points ÷ 2 (configurable); slides without notes use a configurable minimum (default 0 s).
- Tests: tests/PowerSharp.Tests/Rehearsal/SpeakingTimeModelTests.cs.

#### T40.31.02 — Animation, transition and media durations

- Status: done
- Estimate: M
- Depends on: T40.31.01, S15.01, S15.06, S20.03
- Spec: FR-ENH-280
- Files: src/PowerSharp/Rehearsal/SlideTimeEstimator.cs
- Done when: Per slide, the main-sequence duration from timeline evaluation (click-triggered steps counted with zero wait), the transition duration, and the durations of auto-playing media (from media metadata; unknown durations reported) are added to speaking time; the result lists each component.
- Tests: tests/PowerSharp.Tests/Rehearsal/SlideTimeEstimatorTests.cs (fixture slides with known durations).

#### T40.31.03 — Notes readability findings

- Status: done
- Estimate: S
- Depends on: T40.31.01
- Spec: FR-ENH-281
- Files: src/PowerSharp/Rehearsal/NotesReadability.cs
- Done when: Info findings report average sentence length (warning threshold 25 words), longest sentence and words per slide (threshold 200) with refs to the notes.
- Tests: tests/PowerSharp.Tests/Rehearsal/NotesReadabilityTests.cs.

#### T40.31.04 — The estimateRehearsal tool and fixtures

- Status: done
- Estimate: S
- Depends on: T40.31.02, T40.31.03
- Spec: FR-ENH-900, TR-ENH-017
- Files: src/PowerSharp/Agent/Tools/EstimateRehearsalTool.cs, tests/PowerSharp.Tests/Rehearsal/RehearsalFixtureTests.cs
- Done when: The read-only tool `estimateRehearsal` (`wordsPerMinute`) returns per-slide and total estimates with components and readability findings; fixtures with known notes length, animation and media durations match expected totals.
- Tests: tests/PowerSharp.Tests/Rehearsal/RehearsalFixtureTests.cs and tests/PowerSharp.Tests/Agent/EstimateRehearsalToolTests.cs.

### S40.32 — Agent skills and instruction files

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S38.10, S39.01
- Spec: FR-ENH-300..302
- Story: As a developer using a coding agent, I want ready-made skills and instructions that teach the agent to use PowerSharp correctly, kept in sync with the API by CI, so that agents produce working code and valid operations the first time.
- Acceptance criteria:
  1. A skill folder (`SKILL.md` plus references), Copilot custom instructions and links to `llms.txt` ship in the repository and in `PowerSharp.Ai`.
  2. Task recipes contain operation JSON that validates against the published schemas.
  3. CI fails when an operation or public entry point is missing from, or stale in, the instruction files.

#### T40.32.01 — Skill folder

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-300
- Files: agents/skills/powersharp/SKILL.md, agents/skills/powersharp/references/operations.md, agents/skills/powersharp/references/refs-and-views.md, agents/skills/powersharp/references/lint-codes.md, agents/skills/powersharp/references/vision-loop.md, src/PowerSharp.Ai/Resources/Skills/
- Done when: `SKILL.md` describes when and how to use PowerSharp (describe, apply, lint, render for vision, export), the safe loop (dry run, guards, undo) and links the references; references are generated sections (operation list with parameters from the schemas, error and lint codes from the catalog) plus team-written guidance; the folder is embedded in `PowerSharp.Ai` as resources so hosts and the MCP server can serve it.
- Tests: tests/PowerSharp.Ai.Tests/Skills/SkillResourceTests.cs (resources present and identical to the repository files).

#### T40.32.02 — Copilot instructions and llms.txt links

- Status: done
- Estimate: S
- Depends on: T40.32.01
- Spec: FR-ENH-300
- Files: agents/copilot/powersharp.instructions.md, agents/README.md
- Done when: A GitHub Copilot custom-instructions file for repositories that use PowerSharp states the API rules (units as `Length`, options records, extension-method exporters), the agent loop and links to `llms.txt` and `llms-full.txt`; `agents/README.md` explains how to install each file.
- Tests: Manual review; the drift check of T40.32.04 covers the API names used.

#### T40.32.03 — Task recipes validated in CI

- Status: done
- Estimate: M
- Depends on: T40.32.01
- Spec: FR-ENH-302
- Files: agents/skills/powersharp/recipes/*.md, tests/PowerSharp.Tests/Agent/SkillRecipeTests.cs
- Done when: Recipes for creating a deck from an outline, editing with operations, fixing lint findings, translating through XLIFF and exporting contain fenced JSON blocks that the test extracts, validates against the published schemas and applies to a fixture deck without errors.
- Tests: tests/PowerSharp.Tests/Agent/SkillRecipeTests.cs.

#### T40.32.04 — Drift check

- Status: done
- Estimate: S
- Depends on: T40.32.02, T40.32.03
- Spec: FR-ENH-301
- Files: tests/PowerSharp.Tests/Agent/InstructionDriftTests.cs
- Done when: A test fails when an operation in the schema catalog is missing from the references, when the instruction files name an operation, parameter or public type that does not exist, or when the generated sections differ from regeneration.
- Tests: tests/PowerSharp.Tests/Agent/InstructionDriftTests.cs.

### S40.33 — Browser and serverless deployment profiles

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: S25.07, S27.01, T25.11.02
- Spec: FR-ENH-320..322, TR-ENH-019
- Story: As a web or cloud developer, I want working samples and measured profiles for running PowerSharp in the browser and in serverless containers, so that I can ship client-side conversion and fast-starting functions.
- Acceptance criteria:
  1. A Blazor WebAssembly sample loads a PPTX, renders a slide and exports PDF entirely client-side.
  2. A NativeAOT container sample converts PPTX to PDF with cold start under 300 ms on linux-x64.
  3. Trimming profiles document measured sizes for core, core plus rendering, and the full set.
  4. Both samples run in CI.

#### T40.33.01 — Blazor WebAssembly sample

- Status: in-progress (the sample works without Blazor; D-183)
- Estimate: M
- Depends on: none
- Spec: FR-ENH-320
- Files: samples/PowerSharp.Samples.BrowserWasm/
- Done when: The sample (no threads) lets the user pick a PPTX, shows slide thumbnails rendered with the managed backend, and downloads a PDF export, with no server round trip; fonts come from an embedded OFL font set.
- Tests: Covered by the CI job of T40.33.05.

#### T40.33.02 — Serverless NativeAOT container sample

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-ENH-321
- Files: samples/PowerSharp.Samples.Serverless/, samples/PowerSharp.Samples.Serverless/Dockerfile
- Done when: A NativeAOT console handler reads a PPTX from stdin or a mounted path and writes PDF; the container image is based on a Microsoft chiseled `runtime-deps` image; the binary publishes without AOT warnings.
- Tests: Covered by the cold-start measurement of T40.33.03.

#### T40.33.03 — Cold-start measurement

- Status: todo
- Estimate: S
- Depends on: T40.33.02, T35.02.03
- Spec: FR-ENH-321
- Files: benchmarks/PowerSharp.Startup/ServerlessColdStart/Program.cs
- Done when: The E35 cold-process runner starts the container's binary repeatedly on linux-x64 and measures time to ready (excluding conversion); the median is under 300 ms and is recorded in the trend store.
- Tests: The benchmark itself; result attached to the PR.

#### T40.33.04 — Trimming profiles documentation

- Status: todo
- Estimate: S
- Depends on: T02.09.04
- Spec: FR-ENH-322
- Files: docs/guides/deployment-profiles.md
- Done when: The guide documents the core, core plus rendering, and full feature-set profiles with measured NativeAOT and trimmed sizes from the E02 size measurements, the switches that reduce size, and the browser and serverless samples.
- Tests: Manual review; sizes cited match the latest nightly measurements.

#### T40.33.05 — Samples in CI

- Status: todo
- Estimate: S
- Depends on: T40.33.01, T40.33.03
- Spec: TR-ENH-019
- Files: .github/workflows/weekly.yml, samples/PowerSharp.Samples.BrowserWasm/e2e/run-headless.mjs
- Done when: The weekly workflow publishes the Blazor sample and drives it in headless Chromium (open a fixture PPTX, wait for thumbnails, trigger PDF export, check the downloaded PDF header), and runs the serverless cold-start measurement.
- Tests: A dispatched weekly run is green (link recorded).

### S40.34 — Content-addressed render cache

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S24.01, S25.07, T03.09.06
- Spec: FR-ENH-340..342, FR-ENH-409, TR-ENH-014
- Story: As an agent developer, I want unchanged slides served from a cache between agent iterations, so that render-check-fix loops stay fast on large decks.
- Acceptance criteria:
  1. Keys combine the display list's content hash, font-set identity, render options and PowerSharp version.
  2. Storage is pluggable and bounded; the default is in memory.
  3. Cache hits are byte-identical to fresh renders.

#### T40.34.01 — Cache key

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ENH-340, FR-ENH-409
- Files: src/PowerSharp.Rendering/Caching/RenderCacheKey.cs, src/PowerSharp.Rendering/Caching/SlideSceneMemo.cs
- Done when: The key is a 128-bit hash of the display list's content hash, the font provider's font-set identity, the canonical render options (size, DPI, format, quality, backend, marks) and the PowerSharp version; a per-session memo maps (slide, dependency version stamp) to the content hash so unchanged slides skip scene construction too.
- Tests: tests/PowerSharp.Rendering.Tests/Caching/RenderCacheKeyTests.cs (key changes with each input; unchanged slide reuses the memo after an edit elsewhere).

#### T40.34.02 — Cache store interface and memory store

- Status: done
- Estimate: S
- Depends on: T40.34.01
- Spec: FR-ENH-341, FR-ENH-409
- Files: src/PowerSharp.Rendering/Caching/IRenderCacheStore.cs, src/PowerSharp.Rendering/Caching/MemoryRenderCacheStore.cs
- Done when: `IRenderCacheStore` has async get and set of encoded image bytes by key; the memory store is thread-safe with LRU eviction under a byte budget (default 256 MiB) and exposes hit and miss counters on `Meter("PowerSharp")`.
- Tests: tests/PowerSharp.Rendering.Tests/Caching/MemoryStoreTests.cs (eviction order, budget, concurrency).

#### T40.34.03 — Integration with raster outputs and vision renders

- Status: done
- Estimate: M
- Depends on: T40.34.02, S38.05
- Spec: FR-ENH-340, FR-ENH-342
- Files: src/PowerSharp.Rendering/Caching/CachingRenderer.cs, src/PowerSharp.Rendering/RenderOptionsExtensions.cs
- Done when: `RenderToImage`, `RenderForVision` and contact sheets consult the cache when `RenderOptions.Cache` is set, store results after rendering, and return cached bytes that equal a fresh render; mark maps are cached alongside vision images.
- Tests: tests/PowerSharp.Rendering.Tests/Caching/CachingRendererTests.cs (hit returns identical bytes, miss renders, cache disabled path).

#### T40.34.04 — Distributed store sample

- Status: done
- Estimate: S
- Depends on: T40.34.02
- Spec: FR-ENH-341
- Files: samples/PowerSharp.Samples.DistributedRenderCache/
- Done when: A sample implements `IRenderCacheStore` over a caller's distributed cache abstraction (in the sample project only, so the library takes no new dependency) and shows sharing renders between two processes.
- Tests: tests/PowerSharp.Samples.Tests/DistributedRenderCacheSampleTests.cs runs the sample against an in-memory fake.

#### T40.34.05 — Render-cache tests

- Status: done
- Estimate: M
- Depends on: T40.34.03
- Spec: TR-ENH-014
- Files: tests/PowerSharp.Rendering.Tests/Caching/RenderCacheSuiteTests.cs
- Done when: Tests prove byte-identical hits on the visual corpus, invalidation by content edits, font-set changes, option changes and version changes, and that memory stays within the budget under a 1,000-slide workload.
- Tests: tests/PowerSharp.Rendering.Tests/Caching/RenderCacheSuiteTests.cs.

### S40.35 — AI surface infrastructure and MCP exposure

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S38.03, S38.10
- Spec: FR-ENH-900, FR-ENH-902, FR-ENH-904..906, TR-ENH-015
- Story: As an agent developer, I want every enhancement operation and tool registered with schemas and annotations and exposed as `AIFunction`s and MCP tools, so that agents can use diff, inspection, sanitization, binding, Markdown import and brand checks like any other PowerSharp capability.
- Acceptance criteria:
  1. Every operation and tool of spec 40 §12 is in the schema catalog with input and output schemas and read-only, destructive and idempotent annotations.
  2. Operations that create decks return new handles and leave inputs unchanged.
  3. Report tools offer JSON and SARIF.
  4. `PowerSharp.Ai` and the MCP server expose the tools required by FR-ENH-902.
  5. A conformance suite covers valid apply, every error code, dry run and rollback for each.

#### T40.35.01 — Registry of enhancement operations and tools

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-900, FR-ENH-905
- Files: src/PowerSharp/Agent/Enhancements/EnhancementCatalog.cs
- Done when: One explicit table (no reflection) lists each E40 operation and read-only tool with name, input and output contracts, annotations (read-only and idempotent for tools; destructive with dry run for `sanitizeDocument`, `mergeDecks`, `applyBrandKit`, `resizeSlides`, `mirrorForRtl`, `importXliff`, `replayOperationLog`) and error codes; the schema catalog of S38.10 exports their schemas. An entry gets its schemas with the task that implements it.
- Tests: tests/PowerSharp.Tests/Agent/EnhancementCatalogTests.cs (every §12 name present, annotations as required, schemas exported).

#### T40.35.02 — New-deck results

- Status: done
- Estimate: S
- Depends on: T40.35.01
- Spec: FR-ENH-904
- Files: src/PowerSharp/Agent/Enhancements/NewDeckResult.cs
- Done when: Operations that create decks (`mergeDecks`, `importMarkdown` and `importDeckAsCode`; `bindTemplate` follows in T40.09.04 and `pseudoLocalize` in T40.20.04) return a `NewDeckResult` (the new presentation, its report and created refs) that hosts turn into a handle; input decks keep their versions.
- Tests: tests/PowerSharp.Tests/Agent/NewDeckResultTests.cs (input versions unchanged for each creating operation).

#### T40.35.03 — Report format negotiation

- Status: done
- Estimate: S
- Depends on: T40.35.01, T40.25.02, T40.25.03
- Spec: FR-ENH-906
- Files: src/PowerSharp/Agent/Enhancements/ReportFormat.cs
- Done when: Report tools (`diffDecks`, `inspectDocument`, `scanSecurity`, `checkBrandKit`, `checkAccessibility`) accept `format: "json"` (default, compact with refs) or `"sarif"` (through S40.25), with the same findings in both.
- Tests: tests/PowerSharp.Tests/Agent/ReportFormatTests.cs (same finding count and refs in both formats).

#### T40.35.04 — AIFunction wrappers

- Status: done
- Estimate: M
- Depends on: T40.35.02, T40.35.03, S39.01
- Spec: FR-ENH-902, FR-ENH-903
- Files: src/PowerSharp.Ai/Tools/EnhancementTools.cs
- Done when: `PowerSharpTools.Create` includes AOT-safe `AIFunction` implementations for the E40 tools and operations with their schemas and annotations, following the E39 tool rules (approval handler for destructive tools, compact JSON results).
- Tests: tests/PowerSharp.Ai.Tests/Tools/EnhancementToolTests.cs with a scripted fake `IChatClient` invoking each tool.

#### T40.35.05 — MCP exposure

- Status: done
- Estimate: M
- Depends on: T40.35.04, S39.02
- Spec: FR-ENH-902
- Files: src/PowerSharp.Mcp/Tools/EnhancementMcpTools.cs
- Done when: The MCP server lists `diffDecks`, `inspectDocument`, `sanitizeDocument`, `bindTemplate`, `importMarkdown` and `checkBrandKit` with input and output schemas and MCP tool annotations, maps errors to MCP tool errors with PSA codes, and respects the sandbox for file inputs.
- Tests: tests/PowerSharp.Mcp.Tests/EnhancementToolConformanceTests.cs (tools/list contents, a call per tool, error mapping).

#### T40.35.06 — MCP exposure of scanSecurity

- Status: done
- Milestone: M5
- Estimate: S
- Depends on: T40.35.05, T40.26.08
- Spec: FR-ENH-902
- Files: src/PowerSharp.Mcp/Tools/EnhancementMcpTools.cs
- Done when: `scanSecurity` is listed and callable on the MCP server with JSON and SARIF formats.
- Tests: tests/PowerSharp.Mcp.Tests/EnhancementToolConformanceTests.cs (scanSecurity cases).

#### T40.35.07 — Operation and tool conformance suite

- Status: done
- Estimate: M
- Depends on: T40.35.01, T36.01.01
- Spec: TR-ENH-015, FR-ENH-900
- Files: tests/PowerSharp.Tests/Agent/EnhancementConformanceTests.cs
- Done when: A data-driven suite iterates over the catalog and, for each operation and tool, checks that its schema validates its documented examples, that each declared error code is produced by a fixture, and that destructive operations leave the deck unchanged on dry run and on rollback after an injected failure; entries without fixtures fail the suite.
- Tests: tests/PowerSharp.Tests/Agent/EnhancementConformanceTests.cs.

### S40.36 — Code catalog and lint fixture suite

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S38.04, S38.10, T05.01.01
- Spec: FR-ENH-907, FR-ENH-913, FR-ENH-901, TR-ENH-018
- Story: As an agent or a developer reading a finding, I want every PSA40xx, PSL40xx and PS40xx code documented with a remediation and every rule backed by fixtures, so that findings are actionable and rules do not regress.
- Acceptance criteria:
  1. Every PSA4001–PSA4012, PSL4001–PSL4044 and PS40xx code has a catalog entry with remediation text.
  2. Inspector rules PSL4040–PSL4044 exist and never echo PII values.
  3. Each PSL40xx rule has positive and negative fixtures, and its suggested fixes are verified.

#### T40.36.01 — Catalog entries for PSA40xx and PS40xx codes

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-907
- Files: eng/diagnostics/registry.json, docs/agents/codes/PSA40xx.md, docs/agents/codes/PS40xx.md
- Done when: Entries exist for PSA4001–PSA4012 and for diagnostics `PS4001` (diff limits, ID-only matching) and `PS4020`–`PS4024` (template generator), each with message template, cause, remediation paragraph and example; the code registry of E05 lists the PS codes.
- Tests: tests/PowerSharp.Tests/Agent/EnhancementCodeCatalogTests.cs (every code used in E40 sources has an entry).

#### T40.36.02 — Catalog entries for PSL40xx rules

- Status: done
- Estimate: S
- Depends on: T40.36.01
- Spec: FR-ENH-907
- Files: src/PowerSharp/Agent/Catalog/Enhancements.lint.json, docs/agents/codes/PSL40xx.md
- Done when: Entries exist for PSL4001–PSL4005, PSL4010, PSL4011, PSL4020, PSL4030–PSL4034 and PSL4040–PSL4044 with severity, thresholds, remediation and the suggested operation.
- Tests: tests/PowerSharp.Tests/Agent/EnhancementLintCatalogTests.cs.

#### T40.36.03 — Inspector lint rules PSL4040–PSL4044

- Status: done
- Estimate: M
- Depends on: S40.12, S40.13
- Spec: FR-ENH-913, FR-ENH-901
- Files: src/PowerSharp/Inspection/InspectionLintRules.cs
- Done when: PSL4040 (hidden slide or shape with content), PSL4041 (content outside the slide), PSL4042 (personal information in properties), PSL4043 (comments present) and PSL4044 (PII pattern detected, category and count only) are derived from inspection and PII results and suggest `sanitizeDocument` with the matching category.
- Tests: tests/PowerSharp.Tests/Inspection/InspectionLintRuleTests.cs (each rule, PSL4044 JSON contains no matched value, suggested fix clears the finding).

#### T40.36.04 — PSL40xx fixture harness

- Status: done
- Estimate: M
- Depends on: T40.36.02
- Spec: TR-ENH-018
- Files: tests/PowerSharp.Tests/Lint/Enhancements/Psl40FixtureHarness.cs, tests/PowerSharp.Tests/Lint/Enhancements/Psl40FixtureTests.cs
- Done when: A harness runs each PSL40xx rule over its positive and negative generated fixtures, applies the suggested operations of each positive finding and asserts the finding disappears; every rule in the catalog must have fixtures registered (rules from S40.16, S40.20, S40.24 and S40.26 register theirs when they land).
- Tests: tests/PowerSharp.Tests/Lint/Enhancements/Psl40FixtureTests.cs.

### S40.37 — Limits and hostile-input hardening

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S05.02, S36.06
- Spec: FR-ENH-400..409, FR-ENH-047
- Story: As a server operator, I want every enhancement parser and generator bounded and fuzzed, so that hostile templates, Markdown, XLIFF, deck-as-code folders or manifests cannot exhaust resources or crash the process.
- Acceptance criteria:
  1. All enhancement limits are configurable through one options record integrated with the resource limits of chapter 05.
  2. Fuzz targets exist for binding expressions, Markdown, XLIFF, deck-as-code and C2PA parsing and run nightly.
  3. No API accepts, stores or logs private keys.

#### T40.37.01 — EnhancementLimits options

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ENH-400, FR-ENH-401, FR-ENH-405..409
- Files: src/PowerSharp/Enhancements/EnhancementLimits.cs
- Done when: One `EnhancementLimits` record (composed into the chapter 05 limits options) holds the binding, Markdown, diff, deck-as-code, XLIFF, manifest and render-cache limits with the defaults of spec 40 §8, and each feature reads its limits from it.
- Tests: tests/PowerSharp.Tests/Enhancements/EnhancementLimitsTests.cs (defaults, validation, override flows to each feature).

#### T40.37.02 — Markdown fuzz target

- Status: done
- Estimate: S
- Depends on: T40.10.06, T40.11.06
- Spec: FR-ENH-401
- Files: fuzz/PowerSharp.Fuzz/Targets/MarkdownTargets.cs, fuzz/PowerSharp.Fuzz/Targets/MarkdownImportTarget.cs, fuzz/seeds/markdown/
- Done when: A target parses and imports arbitrary input, accepting only success, a `PSA4004` result or `ResourceLimitExceededException`; seeds are the spec examples and pathological cases.
- Tests: tests/PowerSharp.Import.Markdown.Tests/FuzzSmokeTests.cs runs 10,000 mutations in under 60 s.

#### T40.37.03 — Binding-expression fuzz target

- Status: done
- Estimate: S
- Depends on: T40.06.05
- Spec: FR-ENH-047, FR-ENH-400
- Files: fuzz/PowerSharp.Fuzz.Binding/BindingTarget.cs
- Done when: A target binds arbitrary template text and arbitrary JSON data to a small template, accepting only success, binding errors and `PSA4002`; memory per run stays below a fixed bound.
- Tests: tests/PowerSharp.Tests/Binding/FuzzSmokeTests.cs runs 10,000 mutations.

#### T40.37.04 — XLIFF fuzz target and entity-expansion tests

- Status: done
- Milestone: M4
- Estimate: S
- Depends on: T40.19.04
- Spec: FR-ENH-404, FR-ENH-407
- Files: fuzz/PowerSharp.Fuzz.Xliff/XliffTarget.cs, tests/PowerSharp.Tests/Localization/XliffHostileInputTests.cs
- Done when: A target imports arbitrary XLIFF into a fixture deck; tests cover billion-laughs, external entity, external DTD and deeply nested inline codes, all rejected without resource growth.
- Tests: tests/PowerSharp.Tests/Localization/XliffHostileInputTests.cs.

#### T40.37.05 — Deck-as-code fuzz target and path tests

- Status: done
- Milestone: M6
- Estimate: S
- Depends on: T40.05.04
- Spec: FR-ENH-406
- Files: fuzz/PowerSharp.Fuzz/Targets/DeckAsCodeTarget.cs, tests/PowerSharp.Tests/DeckAsCode/HostileFolderTests.cs
- Done when: A target imports arbitrary single-file documents; tests cover path traversal, absolute paths, symlinks, huge counts and huge files, all rejected before any model is built.
- Tests: tests/PowerSharp.Tests/DeckAsCode/HostileFolderTests.cs.

#### T40.37.06 — Manifest fuzz target

- Status: done
- Milestone: M6
- Estimate: S
- Depends on: T40.24.01
- Spec: FR-ENH-408
- Files: fuzz/PowerSharp.Fuzz.Provenance/ManifestTarget.cs
- Done when: A target reads arbitrary bytes as JUMBF, CBOR and embedded JPEG/PNG manifests and accepts only `Invalid` or `Valid` results; no exception escapes the API.
- Tests: tests/PowerSharp.Provenance.Tests/FuzzSmokeTests.cs runs 10,000 mutations.

#### T40.37.07 — Private-key handling review

- Status: done
- Milestone: M6
- Estimate: S
- Depends on: T40.22.04
- Spec: FR-ENH-403
- Files: docs/security/provenance-keys.md, tests/PowerSharp.Provenance.Tests/KeyHandlingTests.cs
- Done when: An API review records that no public member takes raw key bytes, PEM text or passwords, that signers are used only through `IProvenanceSigner`, and that diagnostics and telemetry never include key or certificate private material; tests scan the public API and capture all diagnostics of a signing run to assert this.
- Tests: tests/PowerSharp.Provenance.Tests/KeyHandlingTests.cs.

### S40.38 — Performance benchmarks

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-ENH-001..008
- Story: As a server developer, I want the enhancement features benchmarked against their budgets every night, so that agent loops and batch jobs stay fast.
- Acceptance criteria:
  1. A benchmark exists for each of NFR-ENH-001..008 in the E35 harness.
  2. Each meets its budget on the reference runner and feeds the nightly trend.

#### T40.38.01 — Diff benchmark

- Status: done
- Estimate: S
- Depends on: T40.01.06
- Spec: NFR-ENH-001
- Files: benchmarks/PowerSharp.Benchmarks/Enhancements/DiffBenchmarks.cs
- Done when: Diffing two generated 50-slide decks with 10% changed slides takes under 150 ms after warm-up, excluding rendering.
- Tests: The benchmark itself; results attached to the PR.

#### T40.38.02 — Bind benchmark

- Status: done
- Estimate: S
- Depends on: T40.09.04
- Spec: NFR-ENH-002
- Files: benchmarks/PowerSharp.Benchmarks/Enhancements/BindBenchmarks.cs
- Done when: Binding a generated 20-slide template with 500 tokens takes under 50 ms after warm-up, excluding layout services.
- Tests: The benchmark itself; results attached to the PR.

#### T40.38.03 — Inspect and sanitize benchmarks

- Status: done
- Estimate: S
- Depends on: T40.12.07, T40.14.06
- Spec: NFR-ENH-003, NFR-ENH-005
- Files: benchmarks/PowerSharp.Benchmarks/Enhancements/InspectSanitizeBenchmarks.cs
- Done when: Inspecting a 100-slide deck takes under 200 ms with zero media payload bytes read, and sanitizing it with every category takes under 500 ms excluding thumbnail regeneration.
- Tests: The benchmark itself; results attached to the PR.

#### T40.38.04 — Render-cache lookup benchmark

- Status: done
- Estimate: S
- Depends on: T40.34.03
- Spec: NFR-ENH-004
- Files: benchmarks/PowerSharp.Benchmarks/Enhancements/RenderCacheBenchmarks.cs
- Done when: A cache lookup for an unchanged slide (memo hit plus store hit) adds under 1 ms per slide.
- Tests: The benchmark itself; results attached to the PR.

#### T40.38.05 — Markdown import benchmark

- Status: done
- Estimate: S
- Depends on: T40.11.06
- Spec: NFR-ENH-006
- Files: benchmarks/PowerSharp.Benchmarks/Enhancements/MarkdownImportBenchmarks.cs
- Done when: Importing a generated 50-slide Markdown document takes under 100 ms excluding layout services and image decoding.
- Tests: The benchmark itself; results attached to the PR.

#### T40.38.06 — XLIFF export and security-scan benchmarks

- Status: done
- Milestone: M5
- Estimate: S
- Depends on: T40.19.03, T40.26.08
- Spec: NFR-ENH-007, NFR-ENH-008
- Files: benchmarks/PowerSharp.Benchmarks/Enhancements/XliffScanBenchmarks.cs
- Done when: XLIFF export of a 100-slide deck takes under 200 ms; `ScanSecurity` of a 100-slide deck takes under 300 ms and reads at most 64 KiB per embedded object.
- Tests: The benchmark itself; results attached to the PR.

### S40.39 — Documentation and samples

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: none
- Spec: FR-ENH-001, FR-ENH-040, FR-ENH-060, FR-ENH-080, FR-ENH-100, FR-ENH-160, FR-ENH-340
- Story: As a developer evaluating PowerSharp, I want a guide and a runnable sample for each enhancement, so that I can adopt the features beyond parity quickly.
- Acceptance criteria:
  1. Each enhancement has a guide under `docs/guides/` with typed-API and operation examples.
  2. Each guide links a sample that is part of the solution and runs in a test.

#### T40.39.01 — Diff, merge and visual-diff guide

- Status: done
- Estimate: S
- Depends on: T40.02.03, T40.03.03
- Spec: FR-ENH-001, FR-ENH-005
- Files: docs/guides/diff-and-merge.md, samples/PowerSharp.Samples.DeckDiff/
- Done when: The guide covers matching, outputs, the visual diff and (once S40.04 is done) merge policies; the sample diffs two decks and writes Markdown and a visual diff.
- Tests: tests/PowerSharp.Samples.Tests/DeckDiffSampleTests.cs runs the sample.

#### T40.39.02 — Template binding guide

- Status: done
- Estimate: S
- Depends on: T40.09.04
- Spec: FR-ENH-040, FR-ENH-048
- Files: docs/guides/template-binding.md, samples/PowerSharp.Samples.TemplateBinding/
- Done when: The guide documents the language, markers, filters, limits and schema extraction; the sample binds a report template from JSON.
- Tests: tests/PowerSharp.Samples.Tests/TemplateBindingSampleTests.cs.

#### T40.39.03 — Markdown, inspector, sanitization and accessibility guides

- Status: done
- Estimate: M
- Depends on: T40.11.06, T40.14.06, T40.28.06
- Spec: FR-ENH-060, FR-ENH-080, FR-ENH-220
- Files: docs/guides/markdown-to-deck.md, docs/guides/inspect-and-sanitize.md, docs/guides/accessibility.md, samples/PowerSharp.Samples.MarkdownToDeck/, samples/PowerSharp.Samples.Sanitize/
- Done when: Guides cover Markdown mapping and directives, inspection categories, PII redaction and sanitization, and the accessibility report and fix operations; samples import a Markdown file and sanitize a seeded deck.
- Tests: tests/PowerSharp.Samples.Tests/MarkdownSanitizeSampleTests.cs.

#### T40.39.04 — Brand kits, slide resizing and localization guides

- Status: todo
- Milestone: M4
- Estimate: S
- Depends on: T40.16.05, T40.18.04, T40.19.06
- Spec: FR-ENH-100, FR-ENH-120, FR-ENH-140
- Files: docs/guides/brand-kits.md, docs/guides/slide-size-and-reflow.md, docs/guides/localization.md, samples/PowerSharp.Samples.Localization/
- Done when: Guides cover kit derivation, lint and auto-fix, resize modes and reflow, XLIFF round trips, pseudo-localization and RTL mirroring; the sample exports XLIFF, applies pseudo targets and re-imports.
- Tests: tests/PowerSharp.Samples.Tests/LocalizationSampleTests.cs.

#### T40.39.05 — Provenance, AI disclosure and security-scanning guides

- Status: done
- Milestone: M6
- Estimate: S
- Depends on: T40.24.05, T40.26.08
- Spec: FR-ENH-160, FR-ENH-163, FR-ENH-200
- Files: docs/guides/provenance-and-ai-disclosure.md, docs/guides/security-scanning.md, samples/PowerSharp.Samples.Provenance/
- Done when: Guides cover signing with caller credentials, embedding, verification, AI marking and disclosure policies (with the EU AI Act Article 50 context), and security findings with SARIF in CI; the sample signs a PNG export with a test certificate.
- Tests: tests/PowerSharp.Samples.Tests/ProvenanceSampleTests.cs.

#### T40.39.06 — Deck-as-code, generator, operation-log, rehearsal and render-cache guides

- Status: done
- Milestone: M6
- Estimate: S
- Depends on: T40.05.06, T40.29.06, T40.30.06, T40.31.04, T40.34.05
- Spec: FR-ENH-020, FR-ENH-240, FR-ENH-260, FR-ENH-280, FR-ENH-340
- Files: docs/guides/deck-as-code.md, docs/guides/typed-templates.md, docs/guides/operation-log.md, docs/guides/rehearsal.md, docs/guides/render-cache.md
- Done when: Each guide explains the feature with typed-API and operation examples and links its sample or test.
- Tests: Manual review; code snippets compile through tests/PowerSharp.Samples.Tests/GuideCodeTests.cs.

### S40.40 — Chart support for deck diff and redaction

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S40.01, S40.13, S16.01, T16.03.04, T16.03.05, T16.03.06
- Spec: FR-ENH-001, FR-ENH-010, FR-ENH-084
- Story: As a reviewer comparing or redacting decks with charts, I want chart changes reported and chart data redacted, so that diffs and redacted copies cover chart content once the chart model exists.
- Acceptance criteria:
  1. A changed chart value, an added series and a type change appear in `DeckDiff` with chart ref steps as property paths.
  2. Redaction removes matches from chart caches and embedded workbook cells and leaves no unredacted copy in the package.

#### T40.40.01 — Chart change detector

- Status: done
- Estimate: M
- Depends on: T40.01.04, T16.17.05, T16.17.06, T16.17.07
- Spec: FR-ENH-001, FR-ENH-010
- Files: src/PowerSharp/Diff/Detectors/ChartDetector.cs, tests/PowerSharp.Tests/Diff/ChartDetectorTests.cs
- Done when: Matched charts are compared on chart type and family, categories, series names and values, titles, axes and legend, emitting `Changed` with chart ref steps (`chart/series:1/point:4`) as property paths; formatting-only chart changes follow `IncludeFormatting`.
- Tests: ChartDetectorTests uses generated deck pairs for a changed value, an added series, a renamed category, a type change and a formatting-only change.

#### T40.40.02 — Redaction of chart caches and embedded workbooks

- Status: done
- Estimate: S
- Depends on: T40.13.05, S16.23
- Spec: FR-ENH-084
- Files: src/PowerSharp/Privacy/ChartRedactor.cs, tests/PowerSharp.Tests/Privacy/ChartRedactorTests.cs
- Done when: Redaction applies the mask to chart string and number caches and to the matching cells of embedded workbooks (shared strings and inline strings), refreshes caches consistently and removes the chart image fallback when it would show redacted text.
- Tests: ChartRedactorTests checks a category name in the cache and the workbook, a series name used twice, and that no copy of the match remains in any part of the saved package.
